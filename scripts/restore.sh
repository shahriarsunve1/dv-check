#!/usr/bin/env bash
# Restore a backup INTO the live data volume. Destructive: it replaces the database and keys.
#
#   ./restore.sh BACKUP_FILE --yes
#
# Safeguards: refuses while any container uses the volume (stop the app first), verifies the
# backup before touching anything, and keeps a copy of the current data to undo the restore.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=common.sh
. "$here/common.sh"

VOLUME="${DATA_VOLUME:-dv-check_finance-data}"
BACKUP_DIR="${BACKUP_DIR:-$HOME/backups}"
PASS_FILE="${BACKUP_PASSPHRASE_FILE:-$HOME/dv-check/secrets/backup.pass}"
PY_IMAGE="${PY_IMAGE:-python:3.13-alpine}"
BACKUP_FILE="${1:-}"
CONFIRM="${2:-}"

[ -n "$BACKUP_FILE" ] && [ -f "$BACKUP_FILE" ] || { echo "usage: $0 BACKUP_FILE --yes" >&2; exit 2; }
[ "$CONFIRM" = "--yes" ] || { echo "This replaces the live data in volume '$VOLUME'. Re-run with --yes to confirm." >&2; exit 2; }
[ -r "$PASS_FILE" ] || { echo "passphrase file not readable: $PASS_FILE" >&2; exit 1; }

in_use="$(docker ps -q --filter "volume=$VOLUME")"
[ -z "$in_use" ] || { echo "Volume $VOLUME is in use. Stop the app first (docker compose stop dv-check)." >&2; exit 1; }

work="$(mktemp -d "${TMPDIR:-/tmp}/dv-restore.XXXXXX")"
trap 'rm -rf "$work"' EXIT

log "decrypting and verifying $BACKUP_FILE"
openssl enc -d -aes-256-cbc -pbkdf2 -iter 600000 -pass "file:$PASS_FILE" -in "$BACKUP_FILE" -out "$work/bundle.tar.gz"
tar -C "$work" -xzf "$work/bundle.tar.gz"
docker run --rm -v "$work":/r -v "$here/backup":/scripts:ro "$PY_IMAGE" \
  python /scripts/verify_restore.py /r/finance.db /r/keys.tar

mkdir -p "$BACKUP_DIR"
undo="$BACKUP_DIR/pre-restore-$(date -u +%Y%m%dT%H%M%SZ).tar"
log "saving the current data to $undo (to undo this restore)"
docker run --rm -v "$VOLUME":/data:ro -v "$BACKUP_DIR":/out "$PY_IMAGE" \
  sh -c 'tar -C /data -cf "/out/$0" .' "$(basename "$undo")"

log "restoring into $VOLUME"
docker run --rm -v "$VOLUME":/data -v "$work":/r:ro "$PY_IMAGE" sh -c '
  set -e
  rm -f /data/finance.db /data/finance.db-journal /data/finance.db-wal /data/finance.db-shm
  cp /r/finance.db /data/finance.db
  rm -rf /data/keys
  tar -C /data -xf /r/keys.tar
'
log "restore complete. Start the app: docker compose start dv-check"
