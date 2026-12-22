namespace AtelierDofus.Core.Storage;

internal static class Schema
{
    public static IReadOnlyList<string> Steps { get; } =
    [
        """
        CREATE TABLE settings (
            name TEXT PRIMARY KEY,
            value TEXT NOT NULL
        ) STRICT;

        CREATE TABLE prices (
            item_id INTEGER PRIMARY KEY,
            price INTEGER NOT NULL CHECK (price > 0),
            updated_at TEXT NOT NULL
        ) STRICT;

        CREATE TABLE known_items (
            id INTEGER PRIMARY KEY,
            name TEXT NOT NULL,
            level INTEGER,
            type_id INTEGER,
            type_name TEXT,
            has_recipe INTEGER NOT NULL,
            icon_url TEXT
        ) STRICT;

        CREATE TABLE shatters (
            id TEXT PRIMARY KEY,
            date TEXT NOT NULL,
            item_id INTEGER,
            item_name TEXT NOT NULL,
            icon_id INTEGER,
            level INTEGER,
            quantity INTEGER NOT NULL CHECK (quantity > 0),
            unit_cost INTEGER NOT NULL CHECK (unit_cost >= 0),
            coefficient REAL
        ) STRICT;

        CREATE TABLE shatter_runes (
            shatter_id TEXT NOT NULL REFERENCES shatters (id) ON DELETE CASCADE,
            position INTEGER NOT NULL,
            rune_id INTEGER NOT NULL,
            quantity INTEGER NOT NULL CHECK (quantity > 0),
            price REAL,
            PRIMARY KEY (shatter_id, position)
        ) STRICT;

        CREATE TABLE shatter_coefficients (
            item_id INTEGER PRIMARY KEY,
            coefficient REAL NOT NULL CHECK (coefficient > 0)
        ) STRICT;

        CREATE TABLE trades (
            id TEXT PRIMARY KEY,
            date TEXT NOT NULL,
            kind TEXT NOT NULL CHECK (kind IN ('craft', 'smithmagic', 'sale')),
            item_id INTEGER NOT NULL,
            item_name TEXT NOT NULL,
            icon_id INTEGER,
            level INTEGER,
            quantity INTEGER NOT NULL CHECK (quantity > 0),
            amount INTEGER NOT NULL CHECK (amount >= 0),
            fees INTEGER NOT NULL CHECK (fees >= 0)
        ) STRICT;

        CREATE TABLE trade_runes (
            trade_id TEXT NOT NULL REFERENCES trades (id) ON DELETE CASCADE,
            position INTEGER NOT NULL,
            rune_id INTEGER NOT NULL,
            count INTEGER NOT NULL CHECK (count > 0),
            unit_price REAL NOT NULL CHECK (unit_price >= 0),
            PRIMARY KEY (trade_id, position)
        ) STRICT;
        """,
        """
        CREATE TABLE capture_reviews (
            id INTEGER PRIMARY KEY,
            item_name TEXT,
            level INTEGER,
            average_price INTEGER,
            lots TEXT NOT NULL,
            warnings TEXT NOT NULL,
            raw_text TEXT NOT NULL,
            problem TEXT NOT NULL,
            seen_at TEXT NOT NULL,
            times INTEGER NOT NULL CHECK (times > 0),
            image TEXT
        ) STRICT;
        """,
        """
        CREATE TABLE craft_list (
            key TEXT PRIMARY KEY,
            position REAL NOT NULL,
            item_id INTEGER NOT NULL,
            item_name TEXT NOT NULL,
            icon_url TEXT,
            icon_id INTEGER,
            level INTEGER,
            quantity INTEGER NOT NULL CHECK (quantity > 0),
            group_name TEXT NOT NULL
        ) STRICT;

        CREATE TABLE smithmagic_sessions (
            id TEXT PRIMARY KEY,
            started_at TEXT NOT NULL,
            read_name TEXT NOT NULL,
            item_id INTEGER,
            item_name TEXT,
            icon_id INTEGER,
            level INTEGER
        ) STRICT;

        CREATE TABLE smithmagic_session_runes (
            session_id TEXT NOT NULL REFERENCES smithmagic_sessions (id) ON DELETE CASCADE,
            position INTEGER NOT NULL,
            rune_id INTEGER NOT NULL,
            count INTEGER NOT NULL CHECK (count >= 0),
            frozen_price REAL CHECK (frozen_price >= 0),
            PRIMARY KEY (session_id, position)
        ) STRICT;

        CREATE TABLE stables (
            family TEXT PRIMARY KEY CHECK (family IN ('dragodinde', 'muldo', 'volkorne')),
            draft TEXT NOT NULL DEFAULT '',
            mode TEXT NOT NULL DEFAULT 'genetons' CHECK (mode IN ('genetons', 'success')),
            avoid_obtained INTEGER NOT NULL DEFAULT 1 CHECK (avoid_obtained IN (0, 1)),
            obtained TEXT NOT NULL DEFAULT '[]',
            plan TEXT,
            done TEXT NOT NULL DEFAULT '[]'
        ) STRICT;
        """,
    ];

    public static int CurrentVersion => Steps.Count;
}
