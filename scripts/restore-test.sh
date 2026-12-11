#!/usr/bin/env bash
# Prove the newest backup can really be restored. Non-destructive: it decrypts into a
# scratch directory and checks the result; it never touches the live volume.
#
# A backup you have never restored is only a hope. Run this weekly (see install-cron.sh).
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=common.sh
. "$here/common.sh"

BACKUP_DIR="${BACKUP_DIR:-$HOME/backups}"
PASS_FILE="${BACKUP_PASSPHRASE_FILE:-$HOME/dv-check/secrets/backup.pass}"
METRICS_DIR="${METRICS_DIR:-$HOME/dv-check/metrics}"
PY_IMAGE="${PY_IMAGE:-python:3.13-alpine}"
BACKUP_FILE="${1:-}"

mkdir -p "$METRICS_DIR"
work=""

finish() {
  local code=$?
  [ -n "$work" ] && rm -rf "$work"
  printf '# HELP dv_restore_test_last_run_success 1 if the most recent restore test passed.\n# TYPE dv_restore_test_last_run_success gauge\ndv_restore_test_last_run_success %s\n' \
    "$([ "$code" -eq 0 ] && echo 1 || echo 0)" | write_prom "$METRICS_DIR/dv_restore_test_run.prom"
  [ "$code" -ne 0 ] && log "restore test FAILED (exit $code)" >&2
  exit "$code"
}
trap finish EXIT

if [ -z "$BACKUP_FILE" ]; then
  # shellcheck disable=SC2012
  BACKUP_FILE="$(ls -1t "$BACKUP_DIR"/dv-check-*.tar.gz.enc 2>/dev/null | head -n1 || true)"
fi
[ -n "$BACKUP_FILE" ] && [ -f "$BACKUP_FILE" ] || { log "no backup found in $BACKUP_DIR" >&2; exit 1; }
[ -r "$PASS_FILE" ] || { log "passphrase file not readable: $PASS_FILE" >&2; exit 1; }
log "testing restore of $BACKUP_FILE"

# 1. The file is what we wrote (detects truncation and bit rot).
if [ -f "$BACKUP_FILE.sha256" ]; then
  expected="$(cut -d' ' -f1 "$BACKUP_FILE.sha256")"
  [ "$(sha256 "$BACKUP_FILE")" = "$expected" ] || { log "checksum mismatch" >&2; exit 1; }
fi

# 2. It decrypts with the passphrase and unpacks.
work="$(mktemp -d "${TMPDIR:-/tmp}/dv-restore-test.XXXXXX")"
openssl enc -d -aes-256-cbc -pbkdf2 -iter 600000 -pass "file:$PASS_FILE" \
  -in "$BACKUP_FILE" -out "$work/bundle.tar.gz"
tar -C "$work" -xzf "$work/bundle.tar.gz"

# 3. Contents match the manifest.
manifest="$work/manifest.json"
for pair in "finance.db:finance_db_sha256" "keys.tar:keys_tar_sha256"; do
  file="${pair%%:*}"; field="${pair##*:}"
  want="$(sed -n "s/.*\"$field\":\"\([0-9a-f]*\)\".*/\1/p" "$manifest")"
  [ -n "$want" ] && [ "$(sha256 "$work/$file")" = "$want" ] || { log "$file does not match manifest" >&2; exit 1; }
done

# 4. The database is intact, has the app's tables, and the keys are present.
docker run --rm -v "$work":/r -v "$here/backup":/scripts:ro "$PY_IMAGE" \
  python /scripts/verify_restore.py /r/finance.db /r/keys.tar

now="$(date +%s)"
write_prom "$METRICS_DIR/dv_restore_test.prom" <<EOF
# HELP dv_restore_test_last_success_timestamp_seconds Unix time of the last passing restore test.
# TYPE dv_restore_test_last_success_timestamp_seconds gauge
dv_restore_test_last_success_timestamp_seconds $now
EOF
log "restore test passed"
