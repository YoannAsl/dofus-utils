from __future__ import annotations

import subprocess
import unittest
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from unittest.mock import patch

from tempfile import TemporaryDirectory

from PIL import Image, ImageDraw, ImageFont

from dofus_ocr import windows_ocr
from dofus_ocr.windows_ocr import recognize_file, recognize_file_upscaled, run_powershell_ocr


class WindowsOcrTests(unittest.TestCase):
    def test_reads_json_from_output_file(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=0, stdout=None, stderr=None)

        def fake_run(args, **kwargs):
            output_path = Path(args[args.index("-OutputPath") + 1])
            output_path.write_text('{"text":"Rune Fo","lines":[]}', encoding="utf-8")
            return completed

        with patch("dofus_ocr.windows_ocr.subprocess.run", side_effect=fake_run):
            self.assertEqual(run_powershell_ocr(Path("capture.png"))["text"], "Rune Fo")

    def test_missing_output_file_reports_clear_error(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=0, stdout=None, stderr=None)

        with patch("dofus_ocr.windows_ocr.subprocess.run", return_value=completed):
            with self.assertRaisesRegex(RuntimeError, "returned no JSON output file"):
                run_powershell_ocr(Path("capture.png"))

    def test_invalid_stdout_reports_invalid_json(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=0, stdout="not json", stderr="")

        with patch("dofus_ocr.windows_ocr.subprocess.run", return_value=completed):
            with self.assertRaisesRegex(RuntimeError, "returned invalid JSON"):
                run_powershell_ocr(Path("capture.png"))

    def test_non_object_json_is_rejected(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=0, stdout="null", stderr="")

        with patch("dofus_ocr.windows_ocr.subprocess.run", return_value=completed):
            with self.assertRaisesRegex(RuntimeError, "not an object"):
                run_powershell_ocr(Path("capture.png"))

    def test_failed_process_handles_missing_streams(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=1, stdout=None, stderr=None)

        with patch("dofus_ocr.windows_ocr.subprocess.run", return_value=completed):
            with self.assertRaisesRegex(RuntimeError, "PowerShell exited with code 1"):
                run_powershell_ocr(Path("capture.png"))

    def test_upscaled_ocr_reports_boxes_in_source_pixels(self) -> None:
        seen_sizes = []

        def fake_ocr(image):
            seen_sizes.append(image.size)
            return {"lines": [{"text": "Lot", "words": [{"text": "Lot", "box": {"x": 20, "y": 40, "width": 10, "height": 6}}]}]}

        with TemporaryDirectory() as tmp:
            source = Path(tmp) / "popup.png"
            Image.new("RGB", (300, 200)).save(source)
            with patch("dofus_ocr.windows_ocr.recognize_image", side_effect=fake_ocr):
                payload = recognize_file_upscaled(source)

        self.assertEqual(seen_sizes, [(600, 400)])
        self.assertEqual(payload["lines"][0]["words"][0]["box"], {"x": 10, "y": 20, "width": 5, "height": 3})

    def test_upscale_is_skipped_when_it_would_exceed_the_ocr_size_limit(self) -> None:
        with TemporaryDirectory() as tmp:
            source = Path(tmp) / "screen.png"
            Image.new("RGB", (6000, 10)).save(source)
            with patch("dofus_ocr.windows_ocr.recognize_image", side_effect=lambda image: {"lines": [], "size": image.size}):
                payload = recognize_file_upscaled(source)

        self.assertEqual(payload["size"], (6000, 10))

    def test_files_go_through_powershell_without_winrt(self) -> None:
        with TemporaryDirectory() as tmp:
            source = Path(tmp) / "popup.png"
            Image.new("RGBA", (30, 20)).save(source)
            with patch("dofus_ocr.windows_ocr.OcrEngine", None), patch("dofus_ocr.windows_ocr.run_powershell_ocr", return_value={"text": "Rune Fo"}):
                self.assertEqual(recognize_file(source)["text"], "Rune Fo")

    @unittest.skipUnless(windows_ocr.in_process_available(), "winrt packages not installed")
    def test_overlapping_captures_are_all_read_without_powershell(self) -> None:
        with TemporaryDirectory() as tmp:
            source = Path(tmp) / "popup.png"
            image = Image.new("RGB", (400, 120), "white")
            ImageDraw.Draw(image).text((20, 30), "ACHETER", font=ImageFont.load_default(40), fill="black")
            image.save(source)
            with patch("dofus_ocr.windows_ocr.run_powershell_ocr", side_effect=AssertionError("PowerShell used")):
                with ThreadPoolExecutor(4) as pool:
                    texts = list(pool.map(lambda _: recognize_file(source)["text"], range(12)))

        self.assertEqual(texts, ["ACHETER"] * 12)


if __name__ == "__main__":
    unittest.main()
