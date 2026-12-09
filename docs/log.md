# Engineering log

A short daily record of what I built, what broke, and what I learned.
Newest first.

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
- Backups of the SQLite volume on a schedule, and a tested restore.
- Chaos experiments (kill the container, fill the disk, exhaust memory) and a load test with k6.
- Secret scanning in CI; replace the manual server setup with Ansible/Terraform.
