#!/usr/bin/env bash
# Shared helpers for the backup scripts. Sourced, not executed.

sha256() {
  if command -v sha256sum >/dev/null 2>&1; then
    sha256sum "$1" | cut -d' ' -f1
  else
    shasum -a 256 "$1" | cut -d' ' -f1   # macOS
  fi
}

# write_prom FILE  (metric lines on stdin)
# Writes a Prometheus "textfile collector" file atomically (write temp, then rename),
# so node-exporter never reads a half-written file.
write_prom() {
  local file="$1" tmp
  tmp="$(mktemp "$file.XXXXXX")"
  cat > "$tmp"
  chmod 644 "$tmp"
  mv "$tmp" "$file"
}

log() { echo "$(date -u +%Y-%m-%dT%H:%M:%SZ) $*"; }
