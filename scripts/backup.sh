#!/usr/bin/env bash
# Encrypted backup of the dv-check data volume (SQLite database + data-protection keys).
#
#   1. Online-copy the database with SQLite's backup API and integrity-check the copy.
#   2. Archive the data-protection keys.
#   3. Bundle, encrypt (AES-256, PBKDF2), checksum, and prune old backups.
#   4. Publish metrics for Prometheus (node-exporter textfile collector).
#
# Run daily from cron (see install-cron.sh). All settings can be overridden by environment.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=common.sh
. "$here/common.sh"

VOLUME="${DATA_VOLUME:-dv-check_finance-data}"
BACKUP_DIR="${BACKUP_DIR:-$HOME/backups}"
PASS_FILE="${BACKUP_PASSPHRASE_FILE:-$HOME/dv-check/secrets/backup.pass}"
METRICS_DIR="${METRICS_DIR:-$HOME/dv-check/metrics}"
KEEP="${KEEP:-14}"
PY_IMAGE="${PY_IMAGE:-python:3.13-alpine}"
OFFSITE_HOOK="${OFFSITE_HOOK:-}"   # optional executable called with the backup file path
# Use the Backblaze B2 hook automatically once its credentials file exists.
if [ -z "$OFFSITE_HOOK" ] && [ -r "$HOME/dv-check/secrets/b2.env" ]; then
  OFFSITE_HOOK="$here/offsite-b2.sh"
fi

mkdir -p "$BACKUP_DIR" "$METRICS_DIR"
start="$(date +%s)"
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
work=""

finish() {
  local code=$?
  [ -n "$work" ] && rm -rf "$work"
  printf '# HELP dv_backup_last_run_success 1 if the most recent backup run succeeded.\n# TYPE dv_backup_last_run_success gauge\ndv_backup_last_run_success %s\n' \
    "$([ "$code" -eq 0 ] && echo 1 || echo 0)" | write_prom "$METRICS_DIR/dv_backup_run.prom"
  [ "$code" -ne 0 ] && log "backup FAILED (exit $code)" >&2
  exit "$code"
}
trap finish EXIT

[ -r "$PASS_FILE" ] || { log "passphrase file not readable: $PASS_FILE" >&2; exit 1; }

work="$(mktemp -d "$BACKUP_DIR/.work.XXXXXX")"
log "backing up volume $VOLUME"

# Python copies the live database consistently; busybox tar archives the keys.
# Runs as root inside the container (the volume files belong to the app's user),
# then hands the output files back to the invoking user.
docker run --rm \
  -v "$VOLUME":/data \
  -v "$work":/out \
  -v "$here/backup":/scripts:ro \
  "$PY_IMAGE" sh -c "
    set -e
    python /scripts/sqlite_backup.py /data/finance.db /out/finance.db > /out/summary.json
    tar -C /data -cf /out/keys.tar keys
    chown -R $(id -u):$(id -g) /out
  "

cat > "$work/manifest.json" <<EOF
{"created_utc":"$stamp","volume":"$VOLUME","finance_db_sha256":"$(sha256 "$work/finance.db")","keys_tar_sha256":"$(sha256 "$work/keys.tar")","summary":$(cat "$work/summary.json")}
EOF

tar -C "$work" -czf "$work/bundle.tar.gz" finance.db keys.tar manifest.json
final="$BACKUP_DIR/dv-check-$stamp.tar.gz.enc"
openssl enc -aes-256-cbc -salt -pbkdf2 -iter 600000 -pass "file:$PASS_FILE" \
  -in "$work/bundle.tar.gz" -out "$final.partial"
mv "$final.partial" "$final"           # rename is atomic, so a half-written file never looks complete
echo "$(sha256 "$final")  $(basename "$final")" > "$final.sha256"

# Keep the newest $KEEP backups.
# shellcheck disable=SC2012
ls -1t "$BACKUP_DIR"/dv-check-*.tar.gz.enc 2>/dev/null | tail -n +"$((KEEP + 1))" | while read -r old; do
  log "pruning $old"
  rm -f "$old" "$old.sha256"
done

end="$(date +%s)"
size="$(wc -c < "$final" | tr -d ' ')"
count="$(find "$BACKUP_DIR" -maxdepth 1 -name 'dv-check-*.tar.gz.enc' | wc -l | tr -d ' ')"
write_prom "$METRICS_DIR/dv_backup.prom" <<EOF
# HELP dv_backup_last_success_timestamp_seconds Unix time of the last successful backup.
# TYPE dv_backup_last_success_timestamp_seconds gauge
dv_backup_last_success_timestamp_seconds $end
# HELP dv_backup_size_bytes Size of the most recent encrypted backup.
# TYPE dv_backup_size_bytes gauge
dv_backup_size_bytes $size
# HELP dv_backup_duration_seconds How long the last backup took.
# TYPE dv_backup_duration_seconds gauge
dv_backup_duration_seconds $((end - start))
# HELP dv_backup_files Number of backups kept locally.
# TYPE dv_backup_files gauge
dv_backup_files $count
EOF
log "backup ok: $final ($size bytes, $count kept)"

# Optional off-site copy. A failing hook makes this run count as failed.
if [ -n "$OFFSITE_HOOK" ]; then
  log "running off-site hook"
  "$OFFSITE_HOOK" "$final"
fi
