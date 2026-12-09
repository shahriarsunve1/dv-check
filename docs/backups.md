# Backups and restores

What is protected, how, and how to recover. Everything here is in `scripts/` and was tested
end to end (backup of a live database, restore after wiping the volume).

## What is backed up
The `dv-check_finance-data` Docker volume:
- `finance.db`: the SQLite database. It runs in **WAL mode**, so recent writes can sit in a
  separate `-wal` file. Copying only `finance.db` can silently lose data, so the backup uses
  SQLite's online backup API, which is consistent while the app is running.
- `keys/`: the ASP.NET data-protection keys (they sign the login cookie). Losing them only logs
  everyone out, but they are cheap to keep.

## How it works
| Piece | Schedule | What it does |
|---|---|---|
| `scripts/backup.sh` | daily 02:30 | online copy, integrity check, bundle, encrypt (AES-256, PBKDF2), checksum, keep the newest 14 |
| `scripts/restore-test.sh` | Sundays 03:30 | decrypt the newest backup into a scratch folder and prove it is usable. Never touches live data |
| `scripts/restore.sh` | manual | restore into the live volume (destructive, with safeguards) |
| `scripts/install-cron.sh` | on every deploy | installs the two schedules in the user's crontab; safe to re-run |

Both scheduled scripts publish metrics (via node-exporter's textfile collector), and Prometheus
alerts to Telegram if a backup is missing, failed, or the restore test has stopped passing:
`BackupStale`, `BackupNeverRan`, `BackupLastRunFailed`, `RestoreTestStale`.

## One-time setup on the server
1. Create the encryption passphrase and **store a copy in a password manager**. Without it,
   the backups cannot be decrypted.
   ```sh
   mkdir -p ~/dv-check/secrets
   openssl rand -base64 32 > ~/dv-check/secrets/backup.pass
   chmod 600 ~/dv-check/secrets/backup.pass
   cat ~/dv-check/secrets/backup.pass      # copy this into the password manager
   ```
2. Deploy (or run `~/dv-check/scripts/install-cron.sh`) to install the schedule.
3. Run the first backup and restore test by hand:
   ```sh
   ~/dv-check/scripts/backup.sh && ~/dv-check/scripts/restore-test.sh
   ```

## Restoring (disaster recovery)
```sh
cd ~/dv-check
export COMPOSE_FILE=compose.yaml:compose.monitoring.yaml
docker compose stop dv-check                       # the restore refuses while the app uses the volume
./scripts/restore.sh ~/backups/dv-check-<timestamp>.tar.gz.enc --yes
docker compose start dv-check
curl -s localhost:8080/health                      # expect {"status":"healthy"}
```
`restore.sh` verifies the backup first, then saves the current data as `pre-restore-<timestamp>.tar`
so the restore itself can be undone.

To restore on a **new server**, install Docker, create the volume (`docker volume create dv-check_finance-data`),
copy a backup file and the passphrase to it, and follow the same steps.

## Recovery objectives
- **RPO** (data you can lose): up to 24 hours (daily backups).
- **RTO** (time to recover): about 15 minutes with a healthy server and a copy of the backup.
  Not yet measured on a fresh server.

## Known limitations
- **Backups live on the same VM.** They protect against corruption, deletion and bad deploys, but
  **not against losing the VM or the cloud account**. `backup.sh` supports an off-site copy through
  `OFFSITE_HOOK=/path/to/script` (called with the backup file path); a destination is not configured yet.
- Encryption uses `openssl enc` (AES-256-CBC with PBKDF2), which does not authenticate the data.
  Integrity is covered by the checksum file, the manifest hashes and the restore test. Moving to
  `age` or `gpg` (authenticated encryption) is a possible upgrade.
- The passphrase is a single point of failure: lose it and the backups are unreadable.
