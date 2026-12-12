#!/usr/bin/env bash
# Copy an (already encrypted) backup file to Backblaze B2 using rclone, run in a container.
# Called by backup.sh with the backup file path. Uses the credentials in ~/dv-check/secrets/b2.env:
#
#   RCLONE_CONFIG_B2_TYPE=b2
#   RCLONE_CONFIG_B2_ACCOUNT=<application key ID>
#   RCLONE_CONFIG_B2_KEY=<application key>
#   B2_BUCKET=<bucket name>
#
# The credentials are passed to the container with --env-file, so they never appear on a command
# line or in the process list. Only encrypted files are ever uploaded.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
# shellcheck source=common.sh
. "$here/common.sh"

ENV_FILE="${B2_ENV_FILE:-$HOME/dv-check/secrets/b2.env}"
METRICS_DIR="${METRICS_DIR:-$HOME/dv-check/metrics}"
RCLONE_IMAGE="${RCLONE_IMAGE:-rclone/rclone:1.68}"
file="${1:-}"

[ -n "$file" ] && [ -f "$file" ] || { echo "usage: $0 BACKUP_FILE" >&2; exit 2; }
[ -r "$ENV_FILE" ] || { log "off-site credentials not readable: $ENV_FILE" >&2; exit 1; }

bucket="$(sed -n 's/^B2_BUCKET=//p' "$ENV_FILE" | head -n1)"
[ -n "$bucket" ] || { log "B2_BUCKET is not set in $ENV_FILE" >&2; exit 1; }

dir="$(dirname "$file")"
name="$(basename "$file")"
mkdir -p "$METRICS_DIR"

log "uploading $name to the off-site bucket"
# copyto verifies the upload against the remote checksum and fails if they differ.
for f in "$name" "$name.sha256"; do
  [ -f "$dir/$f" ] || continue
  docker run --rm --env-file "$ENV_FILE" -v "$dir":/in:ro "$RCLONE_IMAGE" \
    copyto "/in/$f" "b2:$bucket/$f" --retries 3
done

write_prom "$METRICS_DIR/dv_backup_offsite.prom" <<EOF
# HELP dv_backup_offsite_last_success_timestamp_seconds Unix time of the last successful off-site upload.
# TYPE dv_backup_offsite_last_success_timestamp_seconds gauge
dv_backup_offsite_last_success_timestamp_seconds $(date +%s)
EOF
log "off-site upload ok"
