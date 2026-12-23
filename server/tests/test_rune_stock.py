from __future__ import annotations

import unittest
from pathlib import Path

from PIL import Image, ImageDraw

from dofus_ocr.rune_stock import TableGeometry, read_stocks

FIXTURES = Path(__file__).parent / "fixtures"
GEOMETRY = TableGeometry(min_x=-362, modif_x=8, span=370)
ROW_CENTERS = [57, 102, 147, 192, 237, 283, 328, 373, 418, 463, 509, 554, 599]
STOCKS = [
    (15722, 168, 2201),
    (6797, 367, 329),
    (3229, 218, 720),
    (2113, 135, 26),
    (133, 0, 0),
    (112, 0, 0),
    (37, 0, 0),
    (820, 66, 0),
    (1116, 0, 0),
    (157, 0, 0),
    (178, 0, 0),
    (19, 0, 0),
    (486, 46, 0),
]


class ReadStocksTests(unittest.TestCase):
    def setUp(self) -> None:
        self.image = Image.open(FIXTURES / "smithmagic_stocks.png").convert("RGB")

    def test_reads_every_stock_drawn_over_the_rune_icons(self) -> None:
        self.assertEqual(read_stocks(self.image, GEOMETRY, ROW_CENTERS), STOCKS)

    def test_reads_stocks_at_other_interface_sizes(self) -> None:
        for scale in (0.75, 1.25, 1.5, 2):
            with self.subTest(scale=scale):
                image = self.image.resize((round(self.image.width * scale), round(self.image.height * scale)), Image.LANCZOS)
                geometry = TableGeometry(min_x=GEOMETRY.min_x * scale, modif_x=GEOMETRY.modif_x * scale, span=GEOMETRY.span * scale)
                self.assertEqual(read_stocks(image, geometry, [center * scale for center in ROW_CENTERS]), STOCKS)

    def test_separates_columns_that_almost_touch(self) -> None:
        image = Image.open(FIXTURES / "smithmagic_tight_stocks.png").convert("RGB")
        for scale in (1, 1.28, 1.5, 2):
            with self.subTest(scale=scale):
                scaled = image.resize((round(image.width * scale), round(image.height * scale)), Image.LANCZOS)
                rows = read_stocks(scaled, TableGeometry(min_x=-281 * scale, modif_x=8 * scale, span=289 * scale), [46 * scale, 81 * scale, 186.5 * scale])
                self.assertEqual(rows, [(11042, 365, 197), (3790, 1114, 44), (2, 0, 0)])

    def test_keeps_columns_apart_when_the_headers_are_read_off_centre(self) -> None:
        image = Image.open(FIXTURES / "smithmagic_tight_stocks.png").convert("RGB")
        for shift in (-6, -4, 4, 6):
            with self.subTest(shift=shift):
                rows = read_stocks(image, TableGeometry(min_x=-281, modif_x=8 + shift, span=289), [46, 81, 186.5])
                self.assertEqual(rows, [(11042, 365, 197), (3790, 1114, 44), (2, 0, 0)])

    def test_leaves_a_number_with_a_hidden_first_digit_unread(self) -> None:
        ImageDraw.Draw(self.image).rectangle((106, 91, 116, 107), fill=(20, 20, 30))
        self.assertIsNone(read_stocks(self.image, GEOMETRY, [57, 102, 147])[1][0])

    def test_leaves_the_stocks_of_a_fading_forge_unread(self) -> None:
        for opacity, behind in ((0.8, 10), (0.8, 200), (0.65, 90), (0.4, 90)):
            with self.subTest(opacity=opacity, behind=behind):
                faded = Image.blend(Image.new("RGB", self.image.size, (behind,) * 3), self.image, opacity)
                self.assertEqual(set(read_stocks(faded, GEOMETRY, ROW_CENTERS)), {(None, None, None)})

    def test_leaves_a_row_cut_by_the_window_edge_unread(self) -> None:
        self.assertEqual(read_stocks(self.image, GEOMETRY, [self.image.height - 2]), [(None, None, None)])

    def test_leaves_a_number_with_a_hidden_digit_unread(self) -> None:
        ImageDraw.Draw(self.image).rectangle((117, 91, 123, 107), fill=(20, 20, 30))
        self.assertIsNone(read_stocks(self.image, GEOMETRY, [102])[0][0])


if __name__ == "__main__":
    unittest.main()
