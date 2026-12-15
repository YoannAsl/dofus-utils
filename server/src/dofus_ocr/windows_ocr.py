from __future__ import annotations

import asyncio
import json
import subprocess
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Lock

from PIL import Image

try:
    from winrt.windows.graphics.imaging import BitmapPixelFormat, SoftwareBitmap
    from winrt.windows.media.ocr import OcrEngine
except ImportError:
    OcrEngine = None

_engine = None
_one_recognition_at_a_time = Lock()

WINDOWS_OCR_MAX_IMAGE_SIDE = 10000
SMALL_UI_TEXT_UPSCALE_FACTOR = 2


def in_process_available() -> bool:
    return OcrEngine is not None


def recognize_image(image: Image.Image, grayscale: bool = False) -> dict:
    if OcrEngine is None:
        with TemporaryDirectory() as tmp:
            path = Path(tmp) / "capture.bmp"
            image.convert("RGB").save(path)
            return run_powershell_ocr(path)

    if grayscale:
        pixels, pixel_format = image.convert("L").tobytes(), BitmapPixelFormat.GRAY8
    else:
        pixels, pixel_format = image.convert("RGB").convert("RGBA").tobytes("raw", "BGRA"), BitmapPixelFormat.BGRA8
    bitmap = SoftwareBitmap.create_copy_from_buffer(pixels, pixel_format, image.width, image.height)
    with _one_recognition_at_a_time:
        result = asyncio.run(_recognize(bitmap))
    return {
        "text": result.text,
        "lines": [
            {
                "text": line.text,
                "words": [
                    {
                        "text": word.text,
                        "box": {
                            "x": word.bounding_rect.x,
                            "y": word.bounding_rect.y,
                            "width": word.bounding_rect.width,
                            "height": word.bounding_rect.height,
                        },
                    }
                    for word in line.words
                ],
            }
            for line in result.lines
        ],
    }


async def _recognize(bitmap):
    global _engine
    if _engine is None:
        _engine = OcrEngine.try_create_from_user_profile_languages()
        if _engine is None:
            raise RuntimeError("Windows OCR engine is not available for the current user profile language.")
    return await _engine.recognize_async(bitmap)


def _output_text(value: str | bytes | None) -> str:
    if value is None:
        return ""
    if isinstance(value, bytes):
        return value.decode("utf-8-sig", errors="replace").strip()
    return value.strip()


def recognize_file(image_path: str | Path) -> dict:
    with Image.open(image_path) as image:
        return recognize_image(image)


def recognize_file_upscaled(image_path: str | Path, factor: int = SMALL_UI_TEXT_UPSCALE_FACTOR) -> dict:
    with Image.open(image_path) as image:
        factor = min(factor, WINDOWS_OCR_MAX_IMAGE_SIDE // max(image.size))
        if factor <= 1:
            return recognize_image(image)
        upscaled = image.convert("RGB").resize((image.width * factor, image.height * factor), Image.LANCZOS)

    payload = recognize_image(upscaled)
    for line in payload.get("lines") or []:
        for word in line.get("words") or []:
            box = word.get("box") or {}
            for key in ("x", "y", "width", "height"):
                if key in box:
                    box[key] = box[key] / factor
    return payload


def run_powershell_ocr(image_path: str | Path) -> dict:
    script_path = Path(__file__).with_name("windows_ocr.ps1")
    image_path = Path(image_path).resolve()

    with TemporaryDirectory() as tmp:
        output_path = Path(tmp) / "windows-ocr.json"
        completed = subprocess.run(
            [
                "powershell.exe",
                "-NoProfile",
                "-ExecutionPolicy",
                "Bypass",
                "-File",
                str(script_path),
                "-ImagePath",
                str(image_path),
                "-OutputPath",
                str(output_path),
            ],
            capture_output=True,
            text=True,
            encoding="utf-8-sig",
            check=False,
        )

        if completed.returncode != 0:
            details = _output_text(completed.stderr) or _output_text(completed.stdout)
            if not details:
                details = f"PowerShell exited with code {completed.returncode}"
            raise RuntimeError(f"Windows OCR failed: {details}")

        json_text = _read_ocr_json_text(output_path, completed.stdout, completed.stderr)

    try:
        payload = json.loads(json_text)
    except (json.JSONDecodeError, TypeError) as exc:
        raise RuntimeError(f"Windows OCR returned invalid JSON: {json_text!r}") from exc

    if not isinstance(payload, dict):
        raise RuntimeError("Windows OCR returned JSON that is not an object")

    return payload


def _read_ocr_json_text(output_path: Path, stdout: str | bytes | None, stderr: str | bytes | None) -> str:
    if output_path.exists():
        text = _output_text(output_path.read_text(encoding="utf-8-sig"))
        if text:
            return text

    stdout_text = _output_text(stdout)
    if stdout_text:
        return stdout_text

    stderr_text = _output_text(stderr)
    details = f" stderr: {stderr_text}" if stderr_text else ""
    raise RuntimeError(f"Windows OCR returned no JSON output file.{details}")
