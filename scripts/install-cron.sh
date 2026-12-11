#!/usr/bin/env bash
# Install (or refresh) the backup schedule in the current user's crontab. Safe to re-run:
# it replaces only the lines it manages, identified by a marker comment.
#   02:30 daily    encrypted backup
#   03:30 Sundays  restore test
set -euo pipefail

dir="$(cd "$(dirname "$0")" && pwd)"
log_dir="${BACKUP_DIR:-$HOME/backups}"
marker="# dv-check-managed"
mkdir -p "$log_dir"

{
  crontab -l 2>/dev/null | grep -v -F "$marker" || true
  echo "30 2 * * * $dir/backup.sh >> $log_dir/backup.log 2>&1 $marker"
  echo "30 3 * * 0 $dir/restore-test.sh >> $log_dir/restore-test.log 2>&1 $marker"
} | crontab -

echo "Installed. Current schedule:"
crontab -l | grep -F "$marker"
