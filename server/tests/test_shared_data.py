from __future__ import annotations

import json
import re
import sqlite3
import threading
import unittest
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta, timezone
from http.server import ThreadingHTTPServer
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.error import HTTPError
from urllib.request import Request, urlopen

from dofus_ocr.server import make_handler
from dofus_ocr.shared_data import SUPPORTED_SCHEMA_VERSIONS

SCHEMA_FILE = Path(__file__).resolve().parents[2] / "windows" / "src" / "AtelierDofus.Core" / "Storage" / "Schema.cs"
SCHEMA_STEPS = re.findall(r'"""\s*\n(.*?)"""', SCHEMA_FILE.read_text(encoding="utf-8-sig"), re.DOTALL)
FIRST_BROWSER = "11111111-1111-4111-8111-111111111111"
SECOND_BROWSER = "22222222-2222-4222-8222-222222222222"


def at(minutes: float = 0) -> str:
    return (datetime.now(timezone.utc) + timedelta(minutes=minutes)).strftime("%Y-%m-%dT%H:%M:%S.%f")[:-3] + "Z"


def stored(minutes: float = 0) -> str:
    return (datetime.now(timezone.utc) + timedelta(minutes=minutes)).strftime("%Y-%m-%dT%H:%M:%S.%f") + "0+00:00"


def shatter(entry_id: str, **changes) -> dict:
    return {
        "id": entry_id, "date": "2026-12-01T10:00:00.000Z", "itemId": 44, "itemName": "Épée", "iconId": 1, "level": 10,
        "quantity": 2, "unitCost": 500, "coefficient": 87.5, "runes": [{"id": "1519", "quantity": 3, "price": None}, {"id": "1521", "quantity": 1, "price": 12}], **changes,
    }


def trade(entry_id: str, **changes) -> dict:
    return {
        "id": entry_id, "date": "2026-12-02T10:00:00.000Z", "kind": "smithmagic", "itemId": 44, "itemName": "Épée", "iconId": None, "level": None,
        "quantity": 1, "amount": 100, "fees": 0, "runes": [{"runeId": 1519, "count": 4, "unitPrice": 25}], **changes,
    }


def craft(key: str, **changes) -> dict:
    return {"key": key, "position": 1, "id": 44, "name": "Épée", "img": None, "iconId": 1, "level": 10, "quantity": 2, "group": "", **changes}


def session(entry_id: str, **changes) -> dict:
    return {
        "id": entry_id, "startedAt": "2026-12-02T10:00:00.000Z", "readName": "EPEE", "item": {"id": 44, "name": "Épée", "iconId": None, "level": 10},
        "runes": [{"runeId": 1519, "count": 4}, {"runeId": 1521, "count": 0}], "frozenPrices": {"1519": 25.5}, **changes,
    }


def stable(**changes) -> dict:
    return {"draft": "MPOPOSAUVSAUV", "mode": "success", "avoidObtained": False, "obtained": ["1_2"], "plan": {"pairings": []}, "done": [0], **changes}


def stable_changes(family: str, values: dict) -> list[dict]:
    return [{"kind": "stable", "family": family, "field": field, "value": value} for field, value in values.items()]


class SharedDataTests(unittest.TestCase):
    def setUp(self) -> None:
        self.folder = TemporaryDirectory()
        self.data_dir = Path(self.folder.name, "data")
        self.data_dir.mkdir()
        self.file = self.data_dir / "atelier.db"
        self.server = ThreadingHTTPServer(("127.0.0.1", 0), make_handler(Path(self.folder.name), self.data_dir))
        threading.Thread(target=self.server.serve_forever, daemon=True).start()

    def tearDown(self) -> None:
        self.server.shutdown()
        self.server.server_close()
        self.folder.cleanup()

    def create_database(self, version: int = len(SCHEMA_STEPS)) -> None:
        connection = sqlite3.connect(self.file)
        for step in SCHEMA_STEPS[:version]:
            connection.executescript(step)
        connection.execute(f"PRAGMA user_version = {version}")
        connection.commit()
        connection.close()

    def sql(self, text: str, *parameters):
        connection = sqlite3.connect(self.file, timeout=10)
        try:
            with connection:
                return connection.execute(text, parameters).fetchall()
        finally:
            connection.close()

    def request(self, path: str, body: dict | None = None, **headers) -> tuple[int, dict]:
        request = Request(
            f"http://127.0.0.1:{self.server.server_port}{path}",
            data=None if body is None else json.dumps(body).encode(),
            headers={"Content-Type": "application/json", "Sec-Fetch-Site": "same-origin", **headers},
        )
        try:
            with urlopen(request) as response:
                return response.status, json.loads(response.read())
        except HTTPError as error:
            with error:
                body_text = error.read()
                return error.code, json.loads(body_text) if error.headers.get("Content-Type", "").startswith("application/json") else {}

    def data(self) -> dict:
        return self.request("/api/data")[1]["data"]

    def change(self, *changes: dict) -> dict:
        status, answer = self.request("/api/data", {"changes": list(changes)})
        self.assertEqual(status, 200)
        return answer

    def merge_work(self, browser: str, confirmed: bool = False, **data) -> dict:
        return self.request("/api/data/merge", {"browser": browser, "confirmed": confirmed, "part": "work", "data": data})[1]

    def merge(self, browser: str, confirmed: bool = False, **data) -> dict:
        return self.request("/api/data/merge", {"browser": browser, "confirmed": confirmed, "data": data})[1]

    def backups(self) -> list[Path]:
        return sorted((self.data_dir / "sauvegardes").glob("*"))

    def test_supports_the_schema_the_windows_app_creates(self) -> None:
        self.assertIn(len(SCHEMA_STEPS), SUPPORTED_SCHEMA_VERSIONS)

    def test_every_supported_version_can_be_read_and_written(self) -> None:
        for version in SUPPORTED_SCHEMA_VERSIONS:
            with self.subTest(version=version):
                self.file.unlink(missing_ok=True)
                self.create_database(version)
                self.change({"kind": "price", "id": "1519", "price": 25, "at": at()}, {"kind": "shatter", "entry": shatter("a")}, {"kind": "trade", "entry": trade("b")})
                self.assertEqual(self.data()["prices"], {"1519": 25})

    def test_a_missing_database_is_reported_and_not_created(self) -> None:
        self.assertEqual(self.request("/api/data"), (200, {"available": False, "reason": "missing"}))
        self.assertEqual(self.request("/api/data", {"changes": []}), (503, {"available": False, "reason": "missing"}))
        self.assertFalse(self.file.exists())

    def test_an_unsupported_version_is_left_untouched(self) -> None:
        for version in (0, 99):
            with self.subTest(version=version):
                self.file.unlink(missing_ok=True)
                self.create_database()
                self.sql(f"PRAGMA user_version = {version}")
                before = self.file.read_bytes()
                self.assertEqual(self.request("/api/data")[1], {"available": False, "reason": "version"})
                self.assertEqual(self.request("/api/data", {"changes": [{"kind": "clear-prices", "at": at()}]})[0], 503)
                self.assertEqual(self.request("/api/data/merge", {"browser": FIRST_BROWSER, "data": {"prices": {"1": 1}}})[0], 503)
                self.assertEqual(self.file.read_bytes(), before)

    def test_a_file_that_is_not_a_database_is_reported(self) -> None:
        self.file.write_bytes(b"not a database" * 200)
        self.assertEqual(self.request("/api/data")[1], {"available": False, "reason": "unreadable"})

    def test_other_sites_and_hosts_are_refused(self) -> None:
        self.create_database()
        for headers in ({"Sec-Fetch-Site": "cross-site"}, {"Host": "evil.example"}, {"Content-Type": "text/plain"}):
            with self.subTest(headers=headers):
                self.assertEqual(self.request("/api/data", **headers)[0], 403)
                self.assertEqual(self.request("/api/data", {"changes": []}, **headers)[0], 403)
                self.assertEqual(self.request("/api/data/merge", {}, **headers)[0], 403)

    def test_entries_come_back_as_they_were_sent(self) -> None:
        self.create_database()
        sale = trade("sale", kind="sale", fees=2)
        del sale["runes"]
        self.change(
            {"kind": "shatter", "entry": shatter("a")}, {"kind": "trade", "entry": trade("b")}, {"kind": "trade", "entry": sale}, {"kind": "coefficient", "id": 44, "coefficient": 120}
        )
        data = self.data()
        self.assertEqual(data["shatters"], [shatter("a")])
        self.assertCountEqual(data["trades"], [trade("b"), sale])
        self.assertEqual(data["coefficients"], {"44": 120})

        self.change({"kind": "shatter", "entry": shatter("a", quantity=9, runes=[])}, {"kind": "trade-deleted", "id": "b"})
        data = self.data()
        self.assertEqual(data["shatters"], [shatter("a", quantity=9, runes=[])])
        self.assertEqual(data["trades"], [sale])
        self.assertEqual(self.sql("SELECT count(*) FROM trade_runes"), [(0,)])

    def test_the_revision_only_sends_data_again_after_a_change_by_anyone(self) -> None:
        self.create_database()
        revision = self.request("/api/data")[1]["revision"]
        self.assertNotIn("data", self.request(f"/api/data?after={revision}")[1])
        self.sql("INSERT INTO prices VALUES (1, 2, ?)", stored())
        self.assertEqual(self.request(f"/api/data?after={revision}")[1]["data"]["prices"], {"1": 2})

    def test_an_older_price_never_replaces_or_deletes_a_newer_one(self) -> None:
        self.create_database()
        self.sql("INSERT INTO prices VALUES (1, 500, ?), (2, 500, ?)", stored(-5), stored(-5))
        self.change(
            {"kind": "price", "id": 1, "price": 100, "at": at(-60)}, {"kind": "price", "id": 2, "price": None, "at": at(-60)},
            {"kind": "clear-prices", "at": at(-60)},
        )
        self.assertEqual(self.data()["prices"], {"1": 500, "2": 500})
        self.change({"kind": "price", "id": 1, "price": 100, "at": at()}, {"kind": "price", "id": 2, "price": None, "at": at()})
        self.assertEqual(self.data()["prices"], {"1": 100})

    def test_a_date_in_the_future_counts_as_now(self) -> None:
        self.create_database()
        self.change({"kind": "price", "id": 1, "price": 100, "at": at(600)})
        self.assertLess(self.sql("SELECT updated_at FROM prices")[0][0], stored(1))

    def test_a_price_meant_for_a_gap_leaves_a_saved_price_alone(self) -> None:
        self.create_database()
        self.sql("INSERT INTO prices VALUES (1, 500, ?)", stored(-5))
        self.change(*({"kind": "price", "id": item, "price": 100, "at": at(), "onlyIfMissing": True} for item in (1, 2)))
        self.assertEqual(self.data()["prices"], {"1": 500, "2": 100})

    def test_rune_prices_only_fill_gaps_and_never_bring_an_entry_back(self) -> None:
        self.create_database()
        self.change({"kind": "shatter", "entry": shatter("a")})
        self.change(*({"kind": "shatter-prices", "id": entry, "prices": {"1519": 30, "1521": 99}} for entry in ("a", "deleted")))
        entry, = self.data()["shatters"]
        self.assertEqual([rune["price"] for rune in entry["runes"]], [30, 12])

    def test_a_malformed_change_is_rejected_without_blocking_the_others(self) -> None:
        self.create_database()
        answer = self.change(
            {"kind": "price", "id": "x", "price": 1, "at": at()}, {"kind": "price", "id": 1, "price": 0, "at": at()}, {"kind": "price", "id": 1, "price": 5, "at": at()},
            {"kind": "shatter", "entry": shatter("a", quantity=0)}, {"kind": "trade", "entry": trade("b", itemName="\ud800")}, {"kind": "other"}, "text",
        )
        self.assertEqual(answer["rejected"], [0, 1, 3, 4, 5, 6])
        self.assertEqual(self.data()["prices"], {"1": 5})

    def test_clearing_prices_makes_a_backup_first(self) -> None:
        self.create_database()
        self.sql("INSERT INTO prices VALUES (1, 500, ?)", stored(-5))
        self.change({"kind": "clear-prices", "at": at()})
        self.assertEqual(self.data()["prices"], {})
        backup, = self.backups()
        connection = sqlite3.connect(backup)
        self.assertEqual(connection.execute("SELECT price FROM prices").fetchall(), [(500,)])
        connection.close()

    def test_only_the_last_thirty_backups_are_kept(self) -> None:
        self.create_database()
        (self.data_dir / "sauvegardes").mkdir()
        for day in range(30):
            (self.data_dir / "sauvegardes" / f"atelier_2025-01-{day + 1:02d}_000000_000_quotidienne.db").touch()
        self.change({"kind": "backup"})
        self.assertEqual(len(self.backups()), 30)
        self.assertNotIn("atelier_2025-01-01", self.backups()[0].name)

    def test_concurrent_writers_lose_nothing(self) -> None:
        self.create_database()

        def from_site(item: int) -> None:
            self.change({"kind": "price", "id": item, "price": item, "at": at()})

        def from_the_other_app(item: int) -> None:
            self.sql("INSERT INTO prices VALUES (?, ?, ?)", item, item, stored())

        with ThreadPoolExecutor(8) as pool:
            work = [pool.submit(from_site, item) for item in range(1, 61)] + [pool.submit(from_the_other_app, item) for item in range(101, 161)]
            for task in work:
                task.result()
        self.assertEqual(len(self.data()["prices"]), 120)

    def test_the_first_merge_adds_what_is_missing_and_keeps_the_saved_prices(self) -> None:
        self.create_database()
        self.sql("INSERT INTO prices VALUES (1, 500, ?)", stored(-6000))
        self.sql("INSERT INTO shatter_coefficients VALUES (44, 90)")
        self.change({"kind": "shatter", "entry": shatter("a")})
        answer = self.merge(
            FIRST_BROWSER, prices={"1": 7, "2": 8, "3": 0}, coefficients={"44": 10, "45": 20}, shatters=[shatter("a", quantity=5), shatter("b")], trades=[trade("c")]
        )
        self.assertEqual(answer, {"state": "merged", "added": {"prices": 1, "coefficients": 1, "shatters": 1, "trades": 1}, "skipped": 1})
        data = self.data()
        self.assertEqual(data["prices"], {"1": 500, "2": 8})
        self.assertEqual(data["coefficients"], {"44": 90, "45": 20})
        self.assertCountEqual(data["shatters"], [shatter("a"), shatter("b")])
        backup, = self.backups()
        connection = sqlite3.connect(backup)
        self.assertEqual(connection.execute("SELECT item_id, price FROM prices").fetchall(), [(1, 500)])
        connection.close()

    def test_a_merged_price_loses_to_any_dated_one(self) -> None:
        self.create_database()
        self.merge(FIRST_BROWSER, prices={"1": 7})
        self.change({"kind": "price", "id": 1, "price": 9, "at": at(-60 * 24 * 365)})
        self.assertEqual(self.data()["prices"], {"1": 9})

    def test_repeating_the_merge_does_not_bring_deleted_entries_back(self) -> None:
        self.create_database()
        saved = {"prices": {"2": 8}, "shatters": [shatter("a")]}
        self.merge(FIRST_BROWSER, **saved)
        self.change({"kind": "shatter-deleted", "id": "a"}, {"kind": "price", "id": 2, "price": None, "at": at()})
        self.assertEqual(self.merge(FIRST_BROWSER, **saved), {"state": "already"})
        self.assertEqual((self.data()["shatters"], self.data()["prices"]), ([], {}))
        self.assertEqual(len(self.backups()), 1)

    def test_a_merge_that_fails_halfway_leaves_nothing_and_can_be_retried(self) -> None:
        self.create_database()
        self.sql("CREATE TRIGGER broken BEFORE INSERT ON trades BEGIN SELECT RAISE(ABORT, 'broken'); END")
        saved = {"prices": {"2": 8}, "trades": [trade("c")]}
        self.assertEqual(self.merge(FIRST_BROWSER, **saved), {"available": False, "reason": "unreadable"})
        self.assertEqual(self.data()["prices"], {})
        self.sql("DROP TRIGGER broken")
        self.assertEqual(self.merge(FIRST_BROWSER, **saved)["state"], "merged")

    def test_another_browser_is_asked_before_its_data_is_added(self) -> None:
        self.create_database()
        self.merge(FIRST_BROWSER, prices={"1": 7})
        self.assertEqual(self.merge(SECOND_BROWSER, prices={"1": 9})["state"], "merged")
        third = "33333333-3333-4333-8333-333333333333"
        answer = self.merge(third, prices={"1": 9, "2": 8})
        self.assertEqual((answer["state"], answer["added"]["prices"]), ("confirm", 1))
        self.assertEqual(self.data()["prices"], {"1": 7})
        self.assertEqual(self.merge(third, confirmed=True, prices={"1": 9, "2": 8})["state"], "merged")
        self.assertEqual(self.data()["prices"], {"1": 7, "2": 8})

    def test_work_in_progress_is_saved_and_read_back(self) -> None:
        self.create_database()
        rejected = self.change(
            {"kind": "craft", "entry": craft("b", position=2, group="Forge")}, {"kind": "craft", "entry": craft("a")}, {"kind": "craft", "entry": craft("c")},
            {"kind": "session", "entry": session("s1")}, {"kind": "session", "entry": session("s2", item=None, frozenPrices={})}, {"kind": "session", "entry": session("s1", runes=[])},
            *stable_changes("muldo", stable()), {"kind": "craft-deleted", "id": "c"},
        )
        self.assertEqual(rejected, {"rejected": []})
        self.assertEqual(
            self.data()["work"],
            {
                "crafts": [craft("a"), craft("b", position=2, group="Forge")],
                "sessions": [session("s2", item=None, frozenPrices={}), session("s1", runes=[], frozenPrices={})],
                "stables": {"muldo": stable()},
            },
        )
        self.change({"kind": "session-deleted", "id": "s1"}, {"kind": "stable", "family": "muldo", "field": "plan", "value": None})
        work = self.data()["work"]
        self.assertEqual((len(work["sessions"]), work["stables"]["muldo"]), (1, stable(plan=None)))

    def test_malformed_work_is_refused_without_losing_the_rest(self) -> None:
        self.create_database()
        bad = [
            {"kind": "craft", "entry": craft("a", quantity=0)}, {"kind": "session", "entry": session("a", runes=[{"runeId": 1519, "count": -1}])},
            {"kind": "stable", "family": "chameau", "field": "draft", "value": ""}, {"kind": "stable", "family": "muldo", "field": "family", "value": "x"},
            {"kind": "stable", "family": "muldo", "field": "plan", "value": {}}, {"kind": "stable", "family": "muldo", "field": "done", "value": ["0"]},
        ]
        self.assertEqual(self.change(*bad, {"kind": "craft", "entry": craft("b")}), {"rejected": [0, 1, 2, 3, 4, 5]})
        self.assertEqual(self.data()["work"], {"crafts": [craft("b")], "sessions": [], "stables": {}})

    def test_a_database_from_before_the_shared_work_keeps_the_rest_working(self) -> None:
        self.create_database(2)
        self.assertNotIn("work", self.data())
        self.assertEqual(self.merge_work(FIRST_BROWSER, crafts=[craft("a")]), {"available": False, "reason": "version"})
        self.assertEqual(self.request("/api/data", {"changes": [{"kind": "craft", "entry": craft("a")}]})[0], 503)

    def test_work_is_merged_apart_from_the_log(self) -> None:
        self.create_database()
        self.merge(FIRST_BROWSER, prices={"1": 7})
        self.change({"kind": "craft", "entry": craft("app", position=5)}, {"kind": "session", "entry": session("s1")})
        answer = self.merge_work(FIRST_BROWSER, crafts=[craft("app", quantity=9), craft("site")], sessions=[session("s3"), session("s2"), session("s1", runes=[])], stables={"muldo": stable()})
        self.assertEqual(answer, {"state": "merged", "added": {"crafts": 1, "sessions": 2, "stables": 1}, "skipped": 0, "kept": []})
        work = self.data()["work"]
        self.assertEqual(work["crafts"], [craft("app", position=5), craft("site", position=6)])
        self.assertEqual([entry["id"] for entry in work["sessions"]], ["s3", "s2", "s1"])
        self.assertEqual(work["sessions"][2], session("s1"))
        self.assertEqual(self.merge_work(FIRST_BROWSER, crafts=[craft("late")]), {"state": "already"})

    def test_a_stable_already_shared_is_not_replaced_but_obtained_births_add_up(self) -> None:
        self.create_database()
        self.change(*stable_changes("muldo", stable()), *stable_changes("volkorne", stable(draft="", plan=None, obtained=[])))
        answer = self.merge_work(FIRST_BROWSER, stables={"muldo": stable(draft="FOROR", obtained=["1_2", "3_4"], done=[]), "volkorne": stable(mode="genetons"), "dragodinde": stable(plan=3)})
        self.assertEqual((answer["added"]["stables"], answer["kept"], answer["skipped"]), (2, ["muldo"], 1))
        self.assertEqual(self.data()["work"]["stables"], {"muldo": stable(obtained=["1_2", "3_4"]), "volkorne": stable(mode="genetons")})

    def test_another_browser_is_asked_before_its_work_is_added(self) -> None:
        self.create_database()
        self.merge_work(FIRST_BROWSER, crafts=[craft("a")])
        self.assertEqual(self.merge_work(SECOND_BROWSER, crafts=[craft("b")]), {"state": "confirm", "added": {"crafts": 1, "sessions": 0, "stables": 0}})
        self.assertEqual(self.merge_work(SECOND_BROWSER, confirmed=True, crafts=[craft("b")])["state"], "merged")
        self.assertEqual(len(self.data()["work"]["crafts"]), 2)


if __name__ == "__main__":
    unittest.main()
