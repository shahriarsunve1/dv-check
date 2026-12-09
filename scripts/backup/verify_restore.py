"""Check a restored backup. Used by restore-test.sh.

Usage: verify_restore.py RESTORED_DB KEYS_TAR [EXPECTED_MIN_TABLES]
Passes only if the database is intact, has the app's tables, and the
data-protection keys archive contains at least one key file.
Prints a JSON summary; exits non-zero on any failure.
"""
import json
import sqlite3
import sys
import tarfile

REQUIRED_TABLES = {"Transactions", "MonthlyBudgets", "__EFMigrationsHistory"}


def main() -> int:
    db_path, keys_tar = sys.argv[1], sys.argv[2]
    problems = []

    db = sqlite3.connect(f"file:{db_path}?mode=ro", uri=True)
    integrity = db.execute("PRAGMA integrity_check").fetchone()[0]
    if integrity != "ok":
        problems.append(f"integrity_check: {integrity}")

    tables = {
        row[0]
        for row in db.execute("SELECT name FROM sqlite_master WHERE type='table'")
    }
    missing = REQUIRED_TABLES - tables
    if missing:
        problems.append(f"missing tables: {sorted(missing)}")

    counts = {t: db.execute(f'SELECT COUNT(*) FROM "{t}"').fetchone()[0] for t in sorted(REQUIRED_TABLES & tables)}
    db.close()

    with tarfile.open(keys_tar) as archive:
        key_files = [m.name for m in archive.getmembers() if m.isfile() and m.name.endswith(".xml")]
    if not key_files:
        problems.append("no data-protection key files in keys.tar")

    print(json.dumps({"ok": not problems, "problems": problems, "row_counts": counts, "key_files": len(key_files)}))
    return 0 if not problems else 1


if __name__ == "__main__":
    sys.exit(main())
