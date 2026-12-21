from __future__ import annotations

import math
import os
import re
import sqlite3
from contextlib import contextmanager
from datetime import datetime, timezone
from pathlib import Path
from typing import Callable, Iterator

SUPPORTED_SCHEMA_VERSIONS = frozenset({1, 2})
DATABASE_NAME = "atelier.db"
BACKUPS_FOLDER = "sauvegardes"
BACKUPS_KEPT = 30
BUSY_SECONDS = 5.0
LARGEST_INTEGER = 2**53 - 1
LONGEST_TEXT = 1000
UNKNOWN_DATE = "1970-01-01T00:00:00.0000000+00:00"
MERGE_SETTING = "web-merge:"
BROWSER_ID = re.compile(r"[0-9a-f-]{36}")
TRADE_KINDS = ("craft", "smithmagic", "sale")
CHANGE_COUNTER = slice(24, 28)
SQLITE_BUSY = 5
SQLITE_LOCKED = 6

Write = Callable[[sqlite3.Connection], None]


class SharedDataUnavailable(Exception):
    def __init__(self, reason: str) -> None:
        super().__init__(reason)
        self.reason = reason


class _NeedsConfirmation(Exception):
    pass


def default_data_dir() -> Path | None:
    local = os.environ.get("LOCALAPPDATA")
    return Path(local) / "AtelierDofus" if local else None


class SharedData:
    def __init__(self, directory: Path | None) -> None:
        self.directory = directory

    def read(self, after: str = "") -> dict:
        with self._connect() as connection:
            revision = self._revision()
            answer: dict = {"available": True, "revision": revision}
            if after != revision:
                connection.execute("BEGIN")
                answer["data"] = _snapshot(connection)
                connection.execute("COMMIT")
            return answer

    def apply(self, changes: list) -> dict:
        writes: list[Write] = []
        rejected: list[int] = []
        needs_backup = False
        for index, change in enumerate(changes):
            try:
                writes.append(_write_for(change))
                needs_backup = needs_backup or change["kind"] in ("backup", "clear-prices")
            except (ValueError, KeyError, TypeError, AttributeError):
                rejected.append(index)
        with self._connect() as connection:
            if needs_backup:
                self._back_up(connection, "avant-modification-site")
            with _transaction(connection):
                for write in writes:
                    write(connection)
        return {"rejected": rejected}

    def merge(self, browser: object, payload: object, confirmed: bool) -> dict:
        if not isinstance(browser, str) or not BROWSER_ID.fullmatch(browser):
            raise ValueError("invalid browser id")
        incoming, skipped = _read_merge(payload)
        with self._connect() as connection:
            if _is_merged(connection, browser):
                return {"state": "already"}
            missing = _missing_from(connection, incoming)
            if any(missing.values()):
                if not confirmed and _has_merge(connection):
                    return {"state": "confirm", "added": _count(missing)}
                self._back_up(connection, "avant-fusion-site")
            try:
                with _transaction(connection):
                    if _is_merged(connection, browser):
                        return {"state": "already"}
                    missing = _missing_from(connection, incoming)
                    if any(missing.values()) and not confirmed and _has_merge(connection):
                        raise _NeedsConfirmation
                    for write in (write for writes in missing.values() for write in writes):
                        write(connection)
                    connection.execute("INSERT INTO settings (name, value) VALUES (?, ?)", (MERGE_SETTING + browser, _now()))
            except _NeedsConfirmation:
                return {"state": "confirm", "added": _count(missing)}
        return {"state": "merged", "added": _count(missing), "skipped": skipped}

    @contextmanager
    def _connect(self) -> Iterator[sqlite3.Connection]:
        if self.directory is None or not (self.directory / DATABASE_NAME).is_file():
            raise SharedDataUnavailable("missing")
        connection = None
        try:
            connection = sqlite3.connect(
                f"{(self.directory / DATABASE_NAME).resolve().as_uri()}?mode=rw", uri=True, timeout=BUSY_SECONDS, isolation_level=None
            )
            connection.execute("PRAGMA foreign_keys = ON")
            _check_version(connection)
            yield connection
        except sqlite3.Error as error:
            code = (getattr(error, "sqlite_errorcode", None) or 0) & 0xFF
            busy = code in (SQLITE_BUSY, SQLITE_LOCKED) or "locked" in str(error)
            raise SharedDataUnavailable("busy" if busy else "unreadable") from error
        finally:
            if connection is not None:
                connection.close()

    def _revision(self) -> str:
        file = self.directory / DATABASE_NAME
        try:
            with file.open("rb") as database:
                counter = int.from_bytes(database.read(CHANGE_COUNTER.stop)[CHANGE_COUNTER], "big")
            return f"{counter}-{file.stat().st_mtime_ns}"
        except OSError as error:
            raise SharedDataUnavailable("unreadable") from error

    def _back_up(self, connection: sqlite3.Connection, reason: str) -> None:
        folder = self.directory / BACKUPS_FOLDER
        try:
            folder.mkdir(exist_ok=True)
            now = datetime.now()
            file = folder / f"atelier_{now:%Y-%m-%d_%H%M%S}_{now.microsecond // 1000:03d}_{reason}.db"
            partial = Path(f"{file}.partiel")
            target = sqlite3.connect(partial)
            try:
                connection.backup(target)
            finally:
                target.close()
            os.replace(partial, file)
            for old in sorted(folder.glob("atelier_*.db"), reverse=True)[BACKUPS_KEPT:]:
                old.unlink()
        except OSError as error:
            raise SharedDataUnavailable("unreadable") from error


def _check_version(connection: sqlite3.Connection) -> None:
    if connection.execute("PRAGMA user_version").fetchone()[0] not in SUPPORTED_SCHEMA_VERSIONS:
        raise SharedDataUnavailable("version")


@contextmanager
def _transaction(connection: sqlite3.Connection) -> Iterator[None]:
    connection.execute("BEGIN IMMEDIATE")
    try:
        _check_version(connection)
        yield
        connection.execute("COMMIT")
    finally:
        if connection.in_transaction:
            connection.execute("ROLLBACK")


def _snapshot(connection: sqlite3.Connection) -> dict:
    shatter_runes: dict[str, list] = {}
    for owner, rune, quantity, price in connection.execute("SELECT shatter_id, rune_id, quantity, price FROM shatter_runes ORDER BY shatter_id, position"):
        shatter_runes.setdefault(owner, []).append({"id": str(rune), "quantity": quantity, "price": price})
    trade_runes: dict[str, list] = {}
    for owner, rune, count, price in connection.execute("SELECT trade_id, rune_id, count, unit_price FROM trade_runes ORDER BY trade_id, position"):
        trade_runes.setdefault(owner, []).append({"runeId": rune, "count": count, "unitPrice": price})
    shatters = [
        {**dict(zip(("id", "date", "itemId", "itemName", "iconId", "level", "quantity", "unitCost", "coefficient"), row)), "runes": shatter_runes.get(row[0], [])}
        for row in connection.execute("SELECT id, date, item_id, item_name, icon_id, level, quantity, unit_cost, coefficient FROM shatters ORDER BY date DESC, id")
    ]
    trades = []
    for row in connection.execute("SELECT id, date, kind, item_id, item_name, icon_id, level, quantity, amount, fees FROM trades ORDER BY date DESC, id"):
        trade = dict(zip(("id", "date", "kind", "itemId", "itemName", "iconId", "level", "quantity", "amount", "fees"), row))
        trades.append({**trade, "runes": trade_runes.get(row[0], [])} if trade["kind"] == "smithmagic" else trade)
    return {
        "prices": {str(item): price for item, price in connection.execute("SELECT item_id, price FROM prices")},
        "coefficients": {str(item): value for item, value in connection.execute("SELECT item_id, coefficient FROM shatter_coefficients")},
        "shatters": shatters,
        "trades": trades,
    }


def _write_for(change: dict) -> Write:
    kind = change["kind"]
    if kind == "backup":
        return lambda connection: None
    if kind == "price":
        return _price_write(change)
    if kind == "clear-prices":
        at = _date(change["at"])
        return lambda connection: connection.execute("DELETE FROM prices WHERE updated_at <= ?", (at,))
    if kind == "coefficient":
        item, coefficient = _item_id(change["id"]), _number(change["coefficient"], above=0)
        return lambda connection: connection.execute(
            "INSERT INTO shatter_coefficients (item_id, coefficient) VALUES (?, ?) ON CONFLICT (item_id) DO UPDATE SET coefficient = excluded.coefficient", (item, coefficient)
        )
    if kind == "shatter":
        return _shatter_write(change["entry"])
    if kind == "trade":
        return _trade_write(change["entry"])
    if kind == "shatter-prices":
        owner = _text(change["id"])
        rows = [(_number(price, above=0), owner, _item_id(rune)) for rune, price in change["prices"].items()]
        return lambda connection: connection.executemany("UPDATE shatter_runes SET price = ? WHERE shatter_id = ? AND rune_id = ? AND price IS NULL", rows)
    if kind in ("shatter-deleted", "trade-deleted"):
        table = "shatters" if kind == "shatter-deleted" else "trades"
        entry = _text(change["id"])
        return lambda connection: connection.execute(f"DELETE FROM {table} WHERE id = ?", (entry,))
    raise ValueError("unknown change")


def _price_write(change: dict) -> Write:
    item, at = _item_id(change["id"]), _date(change["at"])
    if change["price"] is None:
        return lambda connection: connection.execute("DELETE FROM prices WHERE item_id = ? AND updated_at <= ?", (item, at))
    price = _integer(change["price"], minimum=1)
    on_conflict = "DO NOTHING" if change.get("onlyIfMissing") is True else (
        "DO UPDATE SET price = excluded.price, updated_at = excluded.updated_at WHERE excluded.updated_at >= prices.updated_at"
    )
    return lambda connection: connection.execute(
        f"INSERT INTO prices (item_id, price, updated_at) VALUES (?, ?, ?) ON CONFLICT (item_id) {on_conflict}", (item, price, at)
    )


def _shatter_write(entry: dict) -> Write:
    row = (
        _text(entry["id"]),
        _text(entry["date"]),
        _optional(entry.get("itemId"), _item_id),
        _text(entry["itemName"], minimum=0),
        _optional(entry.get("iconId"), _integer),
        _optional(entry.get("level"), _integer),
        _integer(entry["quantity"], minimum=1),
        _integer(entry["unitCost"]),
        _optional(entry.get("coefficient"), lambda value: _number(value, above=0)),
    )
    runes = [
        (row[0], position, _item_id(rune["id"]), _integer(rune["quantity"], minimum=1), _optional(rune.get("price"), lambda value: _number(value, above=0)))
        for position, rune in enumerate(entry["runes"])
    ]

    def write(connection: sqlite3.Connection) -> None:
        connection.execute("DELETE FROM shatters WHERE id = ?", row[:1])
        connection.execute("INSERT INTO shatters (id, date, item_id, item_name, icon_id, level, quantity, unit_cost, coefficient) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)", row)
        connection.executemany("INSERT INTO shatter_runes (shatter_id, position, rune_id, quantity, price) VALUES (?, ?, ?, ?, ?)", runes)

    return write


def _trade_write(entry: dict) -> Write:
    if entry["kind"] not in TRADE_KINDS:
        raise ValueError("unknown trade kind")
    row = (
        _text(entry["id"]),
        _text(entry["date"]),
        entry["kind"],
        _item_id(entry["itemId"]),
        _text(entry["itemName"], minimum=0),
        _optional(entry.get("iconId"), _integer),
        _optional(entry.get("level"), _integer),
        _integer(entry["quantity"], minimum=1),
        _integer(entry["amount"]),
        _integer(entry["fees"]),
    )
    runes = [
        (row[0], position, _item_id(rune["runeId"]), _integer(rune["count"], minimum=1), _number(rune["unitPrice"]))
        for position, rune in enumerate(entry.get("runes") or [])
    ]

    def write(connection: sqlite3.Connection) -> None:
        connection.execute("DELETE FROM trades WHERE id = ?", row[:1])
        connection.execute("INSERT INTO trades (id, date, kind, item_id, item_name, icon_id, level, quantity, amount, fees) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)", row)
        connection.executemany("INSERT INTO trade_runes (trade_id, position, rune_id, count, unit_price) VALUES (?, ?, ?, ?, ?)", runes)

    return write


def _read_merge(payload: object) -> tuple[dict[str, dict], int]:
    if not isinstance(payload, dict):
        raise ValueError("invalid merge payload")
    incoming: dict[str, dict] = {"prices": {}, "coefficients": {}, "shatters": {}, "trades": {}}
    skipped = 0

    def collect(section: str, key: Callable[[], object], write: Callable[[], Write]) -> None:
        nonlocal skipped
        try:
            incoming[section][key()] = write()
        except (ValueError, KeyError, TypeError, AttributeError):
            skipped += 1

    for item, price in (payload.get("prices") or {}).items():
        collect("prices", lambda: _item_id(item), lambda: _price_write({"id": item, "price": _integer(price, minimum=1), "at": UNKNOWN_DATE, "onlyIfMissing": True}))
    for item, value in (payload.get("coefficients") or {}).items():
        collect("coefficients", lambda: _item_id(item), lambda: _write_for({"kind": "coefficient", "id": item, "coefficient": value}))
    for section, write_entry in (("shatters", _shatter_write), ("trades", _trade_write)):
        for entry in payload.get(section) or []:
            collect(section, lambda: _text(entry["id"]), lambda: write_entry(entry))
    return incoming, skipped


def _missing_from(connection: sqlite3.Connection, incoming: dict[str, dict]) -> dict[str, list[Write]]:
    known = {
        "prices": "SELECT item_id FROM prices",
        "coefficients": "SELECT item_id FROM shatter_coefficients",
        "shatters": "SELECT id FROM shatters",
        "trades": "SELECT id FROM trades",
    }
    missing = {}
    for section, writes in incoming.items():
        present = {row[0] for row in connection.execute(known[section])}
        missing[section] = [write for key, write in writes.items() if key not in present]
    return missing


def _count(missing: dict[str, list[Write]]) -> dict[str, int]:
    return {section: len(writes) for section, writes in missing.items()}


def _is_merged(connection: sqlite3.Connection, browser: str) -> bool:
    return connection.execute("SELECT 1 FROM settings WHERE name = ?", (MERGE_SETTING + browser,)).fetchone() is not None


def _has_merge(connection: sqlite3.Connection) -> bool:
    return connection.execute("SELECT 1 FROM settings WHERE substr(name, 1, ?) = ?", (len(MERGE_SETTING), MERGE_SETTING)).fetchone() is not None


def _now() -> str:
    return _stored(datetime.now(timezone.utc))


def _stored(date: datetime) -> str:
    return f"{date.astimezone(timezone.utc):%Y-%m-%dT%H:%M:%S.%f}0+00:00"


def _date(value: object) -> str:
    if value == UNKNOWN_DATE:
        return UNKNOWN_DATE
    if not isinstance(value, str) or not re.fullmatch(r"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z", value):
        raise ValueError("invalid date")
    return min(_stored(datetime.fromisoformat(value.replace("Z", "+00:00"))), _now())


def _item_id(value: object) -> int:
    if isinstance(value, str) and re.fullmatch(r"[0-9]{1,16}", value):
        value = int(value)
    return _integer(value)


def _integer(value: object, minimum: int = 0) -> int:
    if isinstance(value, bool) or not isinstance(value, int) or not minimum <= value <= LARGEST_INTEGER:
        raise ValueError("invalid integer")
    return value


def _number(value: object, above: float | None = None) -> float:
    if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(value) or value < 0 or (above is not None and value <= above):
        raise ValueError("invalid number")
    return float(value)


def _text(value: object, minimum: int = 1) -> str:
    if not isinstance(value, str) or not minimum <= len(value) <= LONGEST_TEXT:
        raise ValueError("invalid text")
    value.encode("utf-8")
    return value


def _optional(value, read):
    return None if value is None else read(value)
