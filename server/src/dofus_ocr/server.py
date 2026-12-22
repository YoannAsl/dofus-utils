from __future__ import annotations

import argparse
import json
import mimetypes
import re
import sys
from collections import deque
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Lock
from urllib.parse import parse_qs
from uuid import uuid4

from . import births as births_module
from .births import BirthWatcher, event_to_dict
from .smithmagic import SmithmagicWatcher, reading_to_dict
from .parser import parse_auction_ocr, result_to_dict
from .shared_data import SharedData, SharedDataUnavailable, default_data_dir
from .windows_ocr import recognize_file, recognize_file_upscaled
from . import windows_ocr


MAX_UPLOAD_BYTES = 25 * 1024 * 1024
CAPTURES_PATH = "/api/captures"
OCR_PATH = "/api/ocr"
OCR_TEXT_PATH = "/api/ocr/text"
BIRTHS_PATH = "/api/births"
BIRTHS_WAIT_SECONDS = 20.0
SMITHMAGIC_PATH = "/api/smithmagic"
SMITHMAGIC_WAIT_SECONDS = 20.0
CLIPBOARD_PATH = "/api/clipboard"
DATA_PATH = "/api/data"
DATA_MERGE_PATH = "/api/data/merge"
MAX_DATA_BYTES = 25 * 1024 * 1024
MOUNT_NAME = re.compile(r"^[MF][A-Z]{12}$")
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


class AtelierServer(ThreadingHTTPServer):
    request_queue_size = 64


class RunesOcrHandler(SimpleHTTPRequestHandler):
    server_version = "DofusRunesOcr/0.1"
    extensions_map = {
        **SimpleHTTPRequestHandler.extensions_map,
        ".js": "text/javascript",
        ".mjs": "text/javascript",
        ".css": "text/css",
        ".json": "application/json",
        ".svg": "image/svg+xml",
        ".woff2": "font/woff2",
    }
    captures: deque[tuple[int, bytes]]
    captures_lock: Lock
    capture_session: str
    birth_watcher: BirthWatcher
    smithmagic_watcher: SmithmagicWatcher
    shared_data: SharedData

    def log_message(self, format: str, *args) -> None:
        return

    def end_headers(self) -> None:
        if self.path.split("?", 1)[0] in (CAPTURES_PATH, BIRTHS_PATH, SMITHMAGIC_PATH, DATA_PATH, DATA_MERGE_PATH):
            self.send_header("Cache-Control", "no-store")
            self.send_header("X-Content-Type-Options", "nosniff")
        super().end_headers()

    def do_GET(self) -> None:
        path, _, query = self.path.partition("?")
        if path == CAPTURES_PATH:
            if self._allow_capture_request():
                self._send_next_capture(query)
            return
        if path == BIRTHS_PATH:
            if self._allow_capture_request():
                self._send_births(query)
            return
        if path == SMITHMAGIC_PATH:
            if self._allow_capture_request():
                self._send_smithmagic(query)
            return
        if path == DATA_PATH:
            if self._allow_app_request():
                self._send_shared_data(query)
            return
        if path == "/api/health":
            self._send_json(build_health_payload())
            return

        if "." not in path.rsplit("/", 1)[-1] and not Path(self.translate_path(path)).is_file():
            self.path = "/index.html"
        super().do_GET()

    def do_POST(self) -> None:
        path = self.path.split("?", 1)[0]
        if path == CAPTURES_PATH and not self._allow_capture_request():
            return
        if path == CLIPBOARD_PATH:
            if self._allow_app_request():
                self._write_clipboard()
            return
        if path in (DATA_PATH, DATA_MERGE_PATH):
            if self._allow_app_request():
                self._write_shared_data(path)
            return
        if path not in (OCR_PATH, OCR_TEXT_PATH, CAPTURES_PATH):
            self.send_error(404, "Not found")
            return

        try:
            if path == CAPTURES_PATH:
                self._receive_capture()
            elif path == OCR_TEXT_PATH:
                self._send_json(ocr_text_payload(self._run_ocr_upload(lambda payload, _image_path: payload)))
            else:
                self._send_json(self._run_ocr_upload(lambda payload, image_path: result_to_dict(parse_auction_ocr(payload, source_image=image_path)), upscale=True))
        except ValueError as exc:
            self._send_json({"error": str(exc), "server": build_health_payload()}, status=400)
        except Exception as exc:
            self._send_json({"error": str(exc), "server": build_health_payload()}, status=500)

    def _local_hosts(self) -> tuple[str, ...]:
        port = self.server.server_port
        local_hosts = ("127.0.0.1", "localhost")
        return local_hosts if port == 80 else tuple(f"{host}:{port}" for host in local_hosts)

    def _allow_capture_request(self) -> bool:
        if (
            self.client_address[0] == "127.0.0.1"
            and self.headers.get("Host") in self._local_hosts()
            and self.headers.get("Origin") is None
            and self.headers.get("Sec-Fetch-Site") in (None, "same-origin")
        ):
            return True
        self.send_error(403, "Capture import is local only")
        return False

    def _allow_app_request(self) -> bool:
        if (
            self.client_address[0] == "127.0.0.1"
            and self.headers.get("Host") in self._local_hosts()
            and self.headers.get("Sec-Fetch-Site") in (None, "same-origin")
            and self.headers.get("Content-Type", "").split(";", 1)[0].strip() == "application/json"
        ):
            return True
        self.send_error(403, "Local app only")
        return False

    def _write_clipboard(self) -> None:
        try:
            length = int(self.headers.get("Content-Length") or 0)
            payload = json.loads(self.rfile.read(min(length, 1024)) or b"{}")
        except (ValueError, json.JSONDecodeError):
            self._send_json({"error": "invalid JSON body"}, status=400)
            return
        text = payload.get("text") if isinstance(payload, dict) else None
        if not isinstance(text, str) or not MOUNT_NAME.match(text):
            self._send_json({"error": "only a 13-letter mount name can be copied"}, status=400)
            return
        try:
            births_module.set_clipboard(text)
        except Exception as exc:
            self._send_json({"error": str(exc)}, status=500)
            return
        self.send_response(204)
        self.end_headers()

    def _send_shared_data(self, query: str) -> None:
        try:
            self._send_json(self.shared_data.read(parse_qs(query).get("after", [""])[0]))
        except SharedDataUnavailable as unavailable:
            self._send_json({"available": False, "reason": unavailable.reason})

    def _write_shared_data(self, path: str) -> None:
        try:
            length = int(self.headers.get("Content-Length") or 0)
            if not 0 < length <= MAX_DATA_BYTES:
                raise ValueError("invalid body length")
            payload = json.loads(self.rfile.read(length))
            if not isinstance(payload, dict):
                raise ValueError("the body must be an object")
            if path == DATA_MERGE_PATH:
                self._send_json(self.shared_data.merge(payload.get("browser"), payload.get("data"), payload.get("confirmed") is True, payload.get("part", "log")))
                return
            if not isinstance(payload.get("changes"), list):
                raise ValueError("changes must be a list")
            self._send_json(self.shared_data.apply(payload["changes"]))
        except SharedDataUnavailable as unavailable:
            self._send_json({"available": False, "reason": unavailable.reason}, status=503)
        except (ValueError, AttributeError, TypeError) as error:
            self._send_json({"error": str(error)}, status=400)

    def _send_births(self, query: str) -> None:
        cursor = parse_qs(query).get("after", [""])[0]
        session, _, sequence = cursor.partition(":")
        watcher = self.birth_watcher
        after = watcher.sequence
        if session == self.capture_session and len(sequence) <= 16 and sequence.isdecimal():
            after = int(sequence)
        latest, events, status = watcher.wait(after, BIRTHS_WAIT_SECONDS)
        self._send_json(
            {
                "cursor": f"{self.capture_session}:{latest}",
                "events": [event_to_dict(event) for event in events],
                "status": status,
            }
        )

    def _send_smithmagic(self, query: str) -> None:
        cursor = parse_qs(query).get("after", [""])[0]
        session, _, sequence = cursor.partition(":")
        after = -1
        if session == self.capture_session and len(sequence) <= 16 and sequence.isdecimal():
            after = int(sequence)
        latest, reading, status = self.smithmagic_watcher.wait(after, SMITHMAGIC_WAIT_SECONDS)
        self._send_json({"cursor": f"{self.capture_session}:{latest}", "status": status, "reading": reading_to_dict(reading)})

    def _receive_capture(self) -> None:
        if self.headers.get("Content-Type") != "image/png":
            raise ValueError("ShareX capture must be a PNG image")
        image_bytes = self._read_image_body()
        if not image_bytes.startswith(PNG_SIGNATURE):
            raise ValueError("ShareX capture must be a PNG image")

        with self.captures_lock:
            sequence = self.captures[-1][0] + 1 if self.captures else 1
            self.captures.append((sequence, image_bytes))
        self.send_response(204)
        self.end_headers()

    def _send_next_capture(self, query: str) -> None:
        cursor = parse_qs(query).get("after", [""])[0]
        session, _, sequence = cursor.partition(":")
        after = 0
        if session == self.capture_session and len(sequence) <= 16 and sequence.isdecimal():
            after = int(sequence)
        with self.captures_lock:
            capture = next((entry for entry in self.captures if entry[0] > after), None)
        if capture is None:
            self.send_response(204)
            self.end_headers()
            return

        sequence, image_bytes = capture
        self.send_response(200)
        self.send_header("X-Capture-Id", f"{self.capture_session}:{sequence}")
        self.send_header("Content-Type", "image/png")
        self.send_header("Content-Length", str(len(image_bytes)))
        self.end_headers()
        self.wfile.write(image_bytes)

    def _read_image_body(self) -> bytes:
        content_length = self.headers.get("Content-Length")
        if not content_length:
            raise ValueError("missing image body")

        try:
            length = int(content_length)
        except ValueError as exc:
            raise ValueError("invalid content length") from exc

        if length <= 0:
            raise ValueError("empty image body")
        if length > MAX_UPLOAD_BYTES:
            raise ValueError("image is too large")

        image_bytes = self.rfile.read(length)
        if len(image_bytes) != length:
            raise ValueError("incomplete image body")
        return image_bytes

    def _run_ocr_upload(self, read, upscale: bool = False):
        content_type = self.headers.get("Content-Type", "application/octet-stream").split(";", 1)[0]
        content_type = content_type.strip().lower()
        if content_type != "application/octet-stream" and not content_type.startswith("image/"):
            raise ValueError("request body must be an image")

        image_bytes = self._read_image_body()
        extension = mimetypes.guess_extension(content_type) or ".png"
        if extension == ".jpe":
            extension = ".jpg"

        with TemporaryDirectory() as tmp:
            image_path = Path(tmp) / f"rune-capture{extension}"
            image_path.write_bytes(image_bytes)
            ocr_payload = recognize_file_upscaled(image_path) if upscale else recognize_file(image_path)
            if not isinstance(ocr_payload, dict):
                raise RuntimeError("Windows OCR returned no JSON payload")
            return read(ocr_payload, image_path)

    def _send_json(self, payload: dict, status: int = 200) -> None:
        body = json.dumps(payload, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


def ocr_text_payload(ocr_payload: dict) -> dict:
    lines = []
    for line in ocr_payload.get("lines") or []:
        words = [
            {"text": str(word.get("text", "")), "box": word.get("box")}
            for word in line.get("words") or []
            if isinstance(word, dict)
        ]
        lines.append({"text": str(line.get("text", "")), "words": words})
    return {"text": str(ocr_payload.get("text", "")), "lines": lines}


def build_parser() -> argparse.ArgumentParser:
    parser = argparse.ArgumentParser(
        prog="dofus-runes-ocr-server",
        description="Serve the runes app with a local Dofus OCR endpoint.",
    )
    parser.add_argument("--host", default="127.0.0.1", help="Host to bind. Defaults to 127.0.0.1.")
    parser.add_argument("--port", type=int, default=8765, help="Port to bind. Defaults to 8765.")
    parser.add_argument(
        "--static-dir",
        type=Path,
        default=default_static_dir(),
        help="Directory containing the built runes web app. Defaults to front/dist.",
    )
    parser.add_argument(
        "--data-dir",
        type=Path,
        default=default_data_dir(),
        help="Folder holding the Windows app's atelier.db. Defaults to %%LOCALAPPDATA%%\\AtelierDofus.",
    )
    return parser


def default_static_dir() -> Path:
    workspace_root = Path(__file__).resolve().parents[3]
    return workspace_root / "front" / "dist"


def make_handler(static_dir: Path, data_dir: Path | None = None):
    class Handler(RunesOcrHandler):
        captures = deque(maxlen=10)
        captures_lock = Lock()
        capture_session = uuid4().hex
        birth_watcher = BirthWatcher()
        smithmagic_watcher = SmithmagicWatcher()
        shared_data = SharedData(data_dir)

        def __init__(self, *args, **kwargs):
            super().__init__(*args, directory=str(static_dir), **kwargs)

    return Handler


def safe_print(message: str = "") -> None:
    try:
        print(message, flush=True)
    except OSError:
        pass


def build_health_payload() -> dict:
    return {
        "ok": True,
        "server_version": RunesOcrHandler.server_version,
        "server_file": str(Path(__file__).resolve()),
        "windows_ocr_file": str(Path(windows_ocr.__file__).resolve()),
        "births": True,
        "keys": True,
        "smithmagic": True,
    }


def main(argv: list[str] | None = None) -> int:
    parser = build_parser()
    args = parser.parse_args(argv)
    static_dir = args.static_dir.expanduser().resolve()

    if not static_dir.exists():
        parser.error(f"static directory does not exist: {static_dir}")
    if not (static_dir / "index.html").exists():
        parser.error(f"static directory does not contain index.html: {static_dir} (run npm run build in front)")

    server = AtelierServer((args.host, args.port), make_handler(static_dir, args.data_dir.expanduser().resolve() if args.data_dir else None))
    url = f"http://{args.host}:{server.server_port}/"
    safe_print(f"Serving Atelier Runes with OCR at {url}")
    safe_print(f"OCR module: {Path(windows_ocr.__file__).resolve()}")
    if not windows_ocr.in_process_available():
        safe_print("OCR goes through PowerShell: pip install the winrt packages from pyproject.toml to make it faster.")
    safe_print("Press Ctrl+C to stop.")

    try:
        server.serve_forever()
    except KeyboardInterrupt:
        safe_print()
        return 0
    finally:
        server.server_close()

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
