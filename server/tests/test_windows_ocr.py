from __future__ import annotations

import subprocess
import unittest
from pathlib import Path
from unittest.mock import patch

from tempfile import TemporaryDirectory

from PIL import Image

from dofus_ocr.windows_ocr import run_windows_ocr, run_windows_ocr_upscaled


class WindowsOcrTests(unittest.TestCase):
    def test_reads_json_from_output_file(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=0, stdout=None, stderr=None)

        def fake_run(args, **kwargs):
            output_path = Path(args[args.index("-OutputPath") + 1])
            output_path.write_text('{"text":"Rune Fo","lines":[]}', encoding="utf-8")
            return completed

        with patch("dofus_ocr.windows_ocr.subprocess.run", side_effect=fake_run):
            self.assertEqual(run_windows_ocr(Path("capture.png"))["text"], "Rune Fo")

    def test_missing_output_file_reports_clear_error(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=0, stdout=None, stderr=None)

        with patch("dofus_ocr.windows_ocr.subprocess.run", return_value=completed):
            with self.assertRaisesRegex(RuntimeError, "returned no JSON output file"):
                run_windows_ocr(Path("capture.png"))

    def test_invalid_stdout_reports_invalid_json(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=0, stdout="not json", stderr="")

        with patch("dofus_ocr.windows_ocr.subprocess.run", return_value=completed):
            with self.assertRaisesRegex(RuntimeError, "returned invalid JSON"):
                run_windows_ocr(Path("capture.png"))

    def test_non_object_json_is_rejected(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=0, stdout="null", stderr="")

        with patch("dofus_ocr.windows_ocr.subprocess.run", return_value=completed):
            with self.assertRaisesRegex(RuntimeError, "not an object"):
                run_windows_ocr(Path("capture.png"))

    def test_failed_process_handles_missing_streams(self) -> None:
        completed = subprocess.CompletedProcess(args=[], returncode=1, stdout=None, stderr=None)

        with patch("dofus_ocr.windows_ocr.subprocess.run", return_value=completed):
            with self.assertRaisesRegex(RuntimeError, "PowerShell exited with code 1"):
                run_windows_ocr(Path("capture.png"))

    def test_upscaled_ocr_reports_boxes_in_source_pixels(self) -> None:
        seen_sizes = []

        def fake_ocr(path):
            with Image.open(path) as image:
                seen_sizes.append(image.size)
            return {"lines": [{"text": "Lot", "words": [{"text": "Lot", "box": {"x": 20, "y": 40, "width": 10, "height": 6}}]}]}

        with TemporaryDirectory() as tmp:
            source = Path(tmp) / "popup.png"
            Image.new("RGB", (300, 200)).save(source)
            with patch("dofus_ocr.windows_ocr.run_windows_ocr", side_effect=fake_ocr):
                payload = run_windows_ocr_upscaled(source)

        self.assertEqual(seen_sizes, [(600, 400)])
        self.assertEqual(payload["lines"][0]["words"][0]["box"], {"x": 10, "y": 20, "width": 5, "height": 3})
        self.assertEqual(payload["imagePath"], str(source.resolve()))

    def test_upscale_is_skipped_when_it_would_exceed_the_ocr_size_limit(self) -> None:
        with TemporaryDirectory() as tmp:
            source = Path(tmp) / "screen.png"
            Image.new("RGB", (6000, 10)).save(source)
            with patch("dofus_ocr.windows_ocr.run_windows_ocr", return_value={"lines": []}) as ocr:
                run_windows_ocr_upscaled(source)

        ocr.assert_called_once_with(source.resolve())


if __name__ == "__main__":
    unittest.main()
