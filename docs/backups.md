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

## Off-site copy (Backblaze B2)
1. Create a private bucket and an application key limited to it (read and write).
2. On the server, write `~/dv-check/secrets/b2.env` (mode 600) with these lines:
   ```
   RCLONE_CONFIG_B2_TYPE=b2
   RCLONE_CONFIG_B2_ACCOUNT=<application key ID>
   RCLONE_CONFIG_B2_KEY=<application key>
   B2_BUCKET=<bucket name>
   ```
3. That is all: `backup.sh` uploads automatically whenever this file exists, and the
   `OffsiteBackupStale` alert fires if uploads stop for over 26 hours.

To recover on a new server from off-site only: install Docker, put the passphrase and `b2.env` on the
machine, download the newest `.enc` file from the bucket (`rclone copy b2:<bucket> ~/backups`), then use
`restore.sh` as described above.

## Verification history
- 2026-12-11: first backup and restore test on the server passed (5 transactions, 1 budget).
- 2026-12-12: backup uploaded to Backblaze B2, then downloaded again on the server and the restore
  test passed on the downloaded copy.

## Recovery objectives
- **RPO** (data you can lose): up to 24 hours (daily backups).
- **RTO** (time to recover): about 15 minutes with a healthy server and a copy of the backup.
  Not yet measured on a fresh server.

## Known limitations
- **Off-site copies are only as good as their setup.** Each backup is uploaded to a private Backblaze B2
  bucket (a different provider from the VM) by `scripts/offsite-b2.sh`, using credentials in
  `~/dv-check/secrets/b2.env`. Only encrypted files leave the server. Old off-site copies are **not**
  pruned yet; add a bucket lifecycle rule in Backblaze if the bucket grows.
- Encryption uses `openssl enc` (AES-256-CBC with PBKDF2), which does not authenticate the data.
  Integrity is covered by the checksum file, the manifest hashes and the restore test. Moving to
  `age` or `gpg` (authenticated encryption) is a possible upgrade.
- The passphrase is a single point of failure: lose it and the backups are unreadable.
