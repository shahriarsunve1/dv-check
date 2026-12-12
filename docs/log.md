# Engineering log

A short daily record of what I built, what broke, and what I learned.
Newest first.

## 2026-12-12: chaos experiments, round 1
**Did** ([details](chaos/2026-12-12-experiments.md))
- Killed the app, crashed it for real, and filled the disk, each with a written hypothesis, a bounded blast radius and a rollback.

**Found**
- `docker kill` is treated as a manual stop, so Docker did **not** restart the app. My hypothesis was wrong; that exposed a gap in my mental model.
- A real crash self-heals: restarted in 0.1 s, public `/health` back in about 9.5 s, no alert (correct).
- The disk alert fired after 632 s, as designed, and resolved about 16 s after cleanup. First proof that query against the real server.

**Learned**
- Write the hypothesis *before* the experiment; wrong ones teach the most.
- Make risky experiments clean up after themselves, so a dropped connection cannot leave damage behind.
- A `for:` delay stops short blips from paging, but it also means alerts always lag by at least that long.

## 2026-12-11 to 2026-12-12: backups, restore testing, off-site copy
**Built**
- Daily encrypted backups of the SQLite database and data-protection keys (online backup API, AES-256), a weekly automatic restore test, and a guarded restore script. Details in [backups.md](backups.md).
- Backup and restore-test results published as metrics; five new alerts (stale, never ran, last run failed, restore test stale, off-site stale), all unit-tested.
- Off-site copy to Backblaze B2 (a different provider from the VM) with rclone in a container; credentials go through an env file, never a command line.
- **Proved recovery from the off-site copy:** downloaded the file from B2 on the server and the restore test passed with the same 5 transactions and 1 budget as the live app.

**Found by testing, before it mattered**
- The database runs in WAL mode: the main file was 4 KB while recent writes sat in the `-wal` file. A plain file copy would have silently lost data, so the backup uses SQLite's backup API.
- My first restore test failed: the backup kept the WAL flag and could not be opened from read-only media. The restore test caught a flaw in the backup itself, which is its job.
- A disaster drill (wipe the volume, restore, start the app) returned all rows.

**Broke / fixed**
- Shellcheck passed locally but failed in CI (SC1091): CI runs it from the repo root. Fixed with `-x -P SCRIPTDIR`. Lesson: run checks exactly the way CI does.
- Off-site setup took four tries: empty `B2_BUCKET` value, then a 37-character key ID (expected about 25), then it worked. Lesson: validate secrets by *shape* (length, prefix) without printing them.
- Two of my own test mistakes: a `docker run` without `-i` silently ran no script, and hourly fake data points did not satisfy `for:` durations. Check that a test actually exercised something.

**Learned**
- A backup is only proven by a restore; a restore from the *off-site* copy proves the whole chain.
- Backups on the same VM do not protect against losing the VM or the account.
- Alert on staleness (`time() - last_success`), because a backup that silently stops is the classic failure.
- Make writes atomic (write to a temp file, then rename) so a half-written file never looks complete.

## 2026-12-09: metrics, dashboards, alerting
**Built**
- `/health` endpoint (checks database connectivity) and a Docker healthcheck; the deploy now fails if the new container is not healthy.
- Prometheus metrics on an internal-only port (9091), scraped by Prometheus with node-exporter for host metrics.
- Grafana dashboard as code (traffic, errors, p95 latency, memory, CPU). Grafana runs on my laptop and reads the server's Prometheus through an SSH tunnel, because the 1 GB VM has no room for it.
- Six alert rules with `promtool` unit tests (run in CI), and Alertmanager sending to Telegram. Verified with a manual test alert and by stopping the app (`TargetDown` fired, then resolved).
- A draft SLO: 99% availability over 30 days (7.2 h error budget).

**Broke / fixed**
- Telegram token pasted into a chat while debugging: revoked it and wrote it up ([postmortem](postmortems/2026-12-09-telegram-token-exposed.md)).
- Re-running a config setup command appended duplicate `.env` lines. Learned to make setup idempotent (delete the key, then append).
- Grafana showed no data: a hung SSH tunnel still held port 9090. `lsof` found the process, `kill -9` cleared it, and keepalive options keep it from recurring.

**Learned**
- Health checks answer "is it up?"; metrics answer "how is it behaving over time?"
- Alert `for:` durations trade speed against noise; unit-test alert rules like code.
- A monitor on the same machine dies with it, so an external check is still needed.
- Compose checks required variables even for services in inactive profiles.

## 2026-12-08: own CI/CD pipeline and HTTPS
**Built**
- GitHub Actions: CI (build + test) and a deploy that builds the image on GitHub, pushes to GHCR, and deploys over SSH. Dropped the dependency on Devopness.
- Caddy with automatic Let's Encrypt, replacing the platform-managed nginx. Backed up nginx and the certificates first and wrote a rollback.
- 2 GB swap on the 1 GB VM after the build hung the server.

**Broke / fixed** ([postmortem](postmortems/2026-12-08-pipeline-bringup-failures.md))
- SSH key rejected in CI (`error in libcrypto`), then a 502 because the app refused to start with a too-short password, then a private-registry pull denied on a manual run.

**Learned**
- A 502 means the upstream is the problem: check the app's logs.
- `$` in a Compose `.env` value is expanded; avoid it in secrets.
- Pass secrets to scripts through environment variables; validate them early.
- Only one process can listen on a port: it was why nginx and Caddy conflicted.

## 2026-12-05: Docker deploy and the first outage
**Built**
- A containerised .NET 10 finance API with SQLite on a Docker volume, first deployed through a hosted platform.

**Broke / fixed** ([postmortem](postmortems/2026-12-05-build-oom-server-hang.md))
- Building the image on the 1 GB VM ran for ~17 minutes and then the host stopped answering on SSH; a reboot restored it, and adding swap let the same deploy succeed.

**Learned**
- "Running" in the cloud console only means the VM exists; it does not mean it is healthy.
- Small hosts need swap, and builds should not happen on them.
- Capture evidence (`dmesg`, `journalctl -k`) *before* rebooting a failed host.

## Next
- Chaos experiments (kill the container, fill the disk, exhaust memory) and a load test with k6.
- Secret scanning in CI; replace the manual server setup with Ansible/Terraform.
