"""Make a consistent copy of a live SQLite database and check it.

Uses SQLite's online backup API, which is safe while the app is running
(copying the file with `cp` could capture a half-written page).
Standard library only, so it runs in a plain python:alpine container.

Usage: sqlite_backup.py SOURCE_DB DEST_DB
Prints a JSON summary; exits non-zero if the copy fails its integrity check.
"""
import json
import sqlite3
import sys


def main() -> int:
    source_path, dest_path = sys.argv[1], sys.argv[2]

    source = sqlite3.connect(f"file:{source_path}?mode=ro", uri=True, timeout=30)
    dest = sqlite3.connect(dest_path)
    try:
        source.backup(dest)
    finally:
        source.close()

    # The live database runs in WAL mode and the backup copies that flag. Make the copy a
    # self-contained single file so it opens anywhere, including from read-only media.
    dest.execute("PRAGMA journal_mode=DELETE")
    integrity = dest.execute("PRAGMA integrity_check").fetchone()[0]
    tables = [
        row[0]
        for row in dest.execute(
            "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%' ORDER BY name"
        )
    ]
    counts = {name: dest.execute(f'SELECT COUNT(*) FROM "{name}"').fetchone()[0] for name in tables}
    dest.close()

    print(json.dumps({"integrity_check": integrity, "row_counts": counts}))
    return 0 if integrity == "ok" else 1


if __name__ == "__main__":
    sys.exit(main())
