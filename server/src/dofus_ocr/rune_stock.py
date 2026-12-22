from __future__ import annotations

from dataclasses import dataclass, replace
from statistics import median

from PIL import Image, ImageChops

GLYPH_WIDTH = 12
GLYPH_HEIGHT = 16
READ_DIGIT_HEIGHT = 36
MAX_UPSCALE = 5
WHITE_LEVEL = 170
MAX_GLYPH_DISTANCE = 0.3
MIN_GLYPH_MARGIN = 0.03
MAX_WORN_GLYPH_DISTANCE = 0.4
MIN_WORN_GLYPH_MARGIN = 0.08
FLAT_CELL_CONTRAST = 60
MIN_OPAQUE_CONTRAST = 215

DIGIT_HEIGHT = 0.0245
FIRST_DIGIT_X = (0.272, 0.394, 0.515)
CELL_LEFT = -0.015
CELL_RIGHT = 0.074
CELL_HALF_HEIGHT = 0.035
COLUMN_PITCH = 0.1215
COLUMN_TOLERANCE = 0.012
MAX_TABLE_SHIFT = 0.04
MAX_DIGIT_GAP = 0.018
MAX_START_OFFSET = 0.015
NEXT_COLUMN_REACH = 0.0175
TABLE_RIGHT = 0.64

GLYPHS = {
    "0": ("0006cfdc510000beffffeb100bffa66bef905ffa10008fe27ff200002ff9afc000001efcdfa000000affdf7000000affef7000000affefc000000afecfc000000ffc7ff300003ff94ffc00009ff41bffc77dff8000affffffb000007bfe95000", 0.84),
    "1": ("0007dffa000006ffffff0000afffffff0000beaaffff00001300efff00000000dfff00000000dfff00000000dfff00000000efff00000000efff00000000effe00000000dffe00000003efff30005ceefffffda6bfffffffffff5feaabaaabe7", 0.65),
    "2": ("002afffe700004effffffa005effcbdfff80afe50008ffd018500003efe100000005ffb00000001cff500000019ffa00000008ffd10000006efd40000004efc40000004efd30000003effa0000005dfffebaabb6effffffffffe9edcedcbade7", 0.73),
    "3": ("2efffffffff27ffffffffff2157659fff930000005ff500000000cf800000000bffa0000000bffff9000000efbcffe8000020003fff7000000004ffd000000000fff000000000fff7f900000affbdffe957cffd219fffffffa00004afffb4000", 0.71),
    "4": ("00000008f800000000dff800000004fff80000008ffff8000008fffff800004ffb3ff80000bff00ff80008ff400ff8004ff8000ff800fff0003ff800fffa88dfffa48fffffffffff058888affd840000000ff8000000001ff8000000000df400", 0.85),
    "5": ("02dfffffff810afffffffff21cfd755557412ff8000000005ff5000000008ffe888810008ffffffff9002aca8abeffc100000004eff9000000009ffe000000005fff000000006fffae500005eff9fffecccfffc24afffffff8000048fff91000", 0.70),
    "6": ("00003df500000001dff40000000aff600000001ff700000000afd400000004fffc9a81000dfffffffb204ffeb77affe3aff800004ffbeff000000ffffff000000cffdff000000efe8ff800003ff91cffc77aefc200affffffb200008ceec8000", 0.75),
    "7": ("6ffffffffff8efffffffffff5987767bfff900000003ffe200000009ff900000001eff30000000bffa00000007ffe30000000effa00000006fff30000000dffb00000006fff40000000cffa00000005ffe20000002fff500000003ee70000000", 0.67),
    "8": ("0015aeda610001affffffa101dfe8229efd17ff900008ff76ff600006ff72cfd2001cfc206dfd89dfd5001dffffffc100bffeaaeff818ffd3001bff8eff400003ffefff100000fffdff700005ffe6effa559eff604dffffffd400028dded8200", 0.72),
    "9": ("001adfeda10000bffffffb201cfe735aefd19ff200007ff7eff000000ffdfff000000fffeff000002ffc8ffb4227dff81afffddffff0028fffefff800006856fff500000003ffb000000008ff300000003efe00000001dff800000002ef80000", 0.75),
}

_GLYPHS = [(digit, tuple(int(level, 16) * 17 for level in levels), aspect) for digit, (levels, aspect) in GLYPHS.items()]


@dataclass(frozen=True)
class TableGeometry:
    min_x: float
    modif_x: float
    span: float


@dataclass
class _Blob:
    x0: int
    y0: int
    x1: int
    y1: int
    pixels: list[tuple[int, int]]

    @property
    def width(self) -> int:
        return self.x1 - self.x0

    @property
    def height(self) -> int:
        return self.y1 - self.y0

    def overlaps_x(self, other: _Blob) -> bool:
        return min(self.x1, other.x1) - max(self.x0, other.x0) > 0.5 * min(self.width, other.width)

    def merged(self, other: _Blob) -> _Blob:
        return _Blob(min(self.x0, other.x0), min(self.y0, other.y0), max(self.x1, other.x1), max(self.y1, other.y1), self.pixels + other.pixels)


def read_stocks(image: Image.Image, geometry: TableGeometry, row_centers: list[float]) -> list[tuple[int | None, ...]]:
    if row_centers and _is_faded(image, geometry, row_centers):
        return [(None,) * len(FIRST_DIGIT_X) for _ in row_centers]
    aligned = _align_to_digits(image, geometry, row_centers)
    return [tuple(_read_cell(image, aligned, column, center) for column in range(len(FIRST_DIGIT_X))) for center in row_centers]


def _is_faded(image: Image.Image, geometry: TableGeometry, row_centers: list[float]) -> bool:
    span = geometry.span
    left = max(0, round(geometry.modif_x + (FIRST_DIGIT_X[0] + CELL_LEFT) * span))
    right = min(image.width, round(geometry.modif_x + TABLE_RIGHT * span))
    top = max(0, round(min(row_centers) - CELL_HALF_HEIGHT * span))
    bottom = min(image.height, round(max(row_centers) + CELL_HALF_HEIGHT * span))
    if left >= right or top >= bottom:
        return True
    darkest, brightest = _least_channel(image.crop((left, top, right, bottom))).getextrema()
    return brightest - darkest < MIN_OPAQUE_CONTRAST


def _least_channel(image: Image.Image) -> Image.Image:
    red, green, blue = image.convert("RGB").split()
    return ImageChops.darker(ImageChops.darker(red, green), blue)


def _align_to_digits(image: Image.Image, geometry: TableGeometry, row_centers: list[float]) -> TableGeometry:
    span = geometry.span
    digit_x = geometry.modif_x + FIRST_DIGIT_X[0] * span
    factor = _read_factor(span)
    shifts = []
    for center in row_centers:
        top, bottom = center - CELL_HALF_HEIGHT * span, center + CELL_HALF_HEIGHT * span
        left, right = round(digit_x - 1.5 * MAX_TABLE_SHIFT * span), round(digit_x + CELL_RIGHT * span)
        if top < 0 or bottom > image.height or left < 0 or right > image.width:
            continue
        strip = image.crop((left, round(top), right, round(bottom)))
        digits = _digits_on_line(strip.resize((strip.width * factor, strip.height * factor), Image.LANCZOS), span * factor)
        if digits:
            shifts.append(left + digits[0].x0 / factor - digit_x)
    if not shifts or abs(median(shifts)) > MAX_TABLE_SHIFT * span:
        return geometry
    return replace(geometry, modif_x=geometry.modif_x + median(shifts))


def _read_factor(span: float) -> int:
    return max(1, min(MAX_UPSCALE, round(READ_DIGIT_HEIGHT / (DIGIT_HEIGHT * span))))


def _read_cell(image: Image.Image, geometry: TableGeometry, column: int, center: float) -> int | None:
    span = geometry.span
    digit_x = geometry.modif_x + FIRST_DIGIT_X[column] * span
    top, bottom = center - CELL_HALF_HEIGHT * span, center + CELL_HALF_HEIGHT * span
    if top < 0 or bottom > image.height or digit_x + CELL_RIGHT * span > image.width:
        return None

    left = round(digit_x - COLUMN_TOLERANCE * span)
    number = image.crop((left, round(top), min(image.width, round(geometry.modif_x + TABLE_RIGHT * span)), round(bottom)))
    factor = _read_factor(span)
    next_column = digit_x + (COLUMN_PITCH - NEXT_COLUMN_REACH) * span - left
    digits = _digits_on_line(number.resize((number.width * factor, number.height * factor), Image.LANCZOS), span * factor)
    own = [digit for digit in digits if digit.x0 < next_column * factor]
    if own:
        if left + own[0].x0 / factor - digit_x > MAX_START_OFFSET * span:
            return None
        return _classify(own, MAX_DIGIT_GAP * span * factor)

    cell = image.crop((round(digit_x + CELL_LEFT * span), round(top), round(digit_x + CELL_RIGHT * span), round(bottom)))
    darkest, brightest = cell.convert("L").getextrema()
    return 0 if brightest - darkest < FLAT_CELL_CONTRAST else 1


def _digits_on_line(number: Image.Image, span: float) -> list[_Blob]:
    expected = DIGIT_HEIGHT * span
    blobs = _join_split_digits(_white_blobs(number), expected)
    digits = sorted((blob for blob in blobs if 0.75 * expected < blob.height < 1.35 * expected and 0.3 * expected < blob.width), key=lambda blob: blob.x0)
    return [blob for blob in digits if abs(blob.y0 - digits[0].y0) < 0.25 * expected]


def _white_blobs(image: Image.Image) -> list[_Blob]:
    levels = _least_channel(image)
    width = levels.width
    unseen = {index for index, level in enumerate(levels.tobytes()) if level >= WHITE_LEVEL and 0 < index % width < width - 1}
    blobs = []
    while unseen:
        stack = [unseen.pop()]
        found = []
        while stack:
            index = stack.pop()
            found.append((index % width, index // width))
            for neighbour in (index - 1, index + 1, index - width - 1, index - width, index - width + 1, index + width - 1, index + width, index + width + 1):
                if neighbour in unseen:
                    unseen.remove(neighbour)
                    stack.append(neighbour)
        xs = [x for x, _ in found]
        ys = [y for _, y in found]
        blobs.append(_Blob(min(xs), min(ys), max(xs) + 1, max(ys) + 1, found))
    return blobs


def _join_split_digits(blobs: list[_Blob], expected: float) -> list[_Blob]:
    whole = [blob for blob in blobs if blob.height > 0.75 * expected]
    pieces = sorted((blob for blob in blobs if blob.height <= 0.75 * expected), key=lambda blob: blob.y0)
    while pieces:
        piece = pieces.pop(0)
        other = next((blob for blob in pieces if piece.overlaps_x(blob) and piece.merged(blob).height < 1.2 * expected), None)
        if other is None:
            continue
        pieces.remove(other)
        joined = piece.merged(other)
        if joined.height > 0.75 * expected:
            whole.append(joined)
        else:
            pieces.insert(0, joined)
    return whole


def _classify(number: list[_Blob], max_gap: float) -> int | None:
    if any(after.x0 - before.x1 > max_gap for before, after in zip(number, number[1:])):
        return None
    digits = [_digit(blob) for blob in number]
    return None if None in digits else int("".join(digit for digit in digits if digit))


def _digit(blob: _Blob) -> str | None:
    mask = bytearray(blob.width * blob.height)
    for x, y in blob.pixels:
        mask[(y - blob.y0) * blob.width + x - blob.x0] = 255
    levels = Image.frombytes("L", (blob.width, blob.height), bytes(mask)).resize((GLYPH_WIDTH, GLYPH_HEIGHT), Image.BOX).tobytes()
    aspect = blob.width / blob.height
    scores = sorted(
        (sum(abs(a - b) for a, b in zip(levels, glyph)) / (255 * len(glyph)) + 0.5 * abs(aspect - glyph_aspect), digit)
        for digit, glyph, glyph_aspect in _GLYPHS
    )
    best, second = scores[0], scores[1]
    distance, margin = best[0], second[0] - best[0]
    clear = distance <= MAX_GLYPH_DISTANCE and margin >= MIN_GLYPH_MARGIN
    worn = distance <= MAX_WORN_GLYPH_DISTANCE and margin >= MIN_WORN_GLYPH_MARGIN
    return best[1] if clear or worn else None
