# Postmortem: Docker build on 1 GB VM hung the server

- **Date:** 2026-12-05 (detected), 2026-12-08 (resolved)
- **Environment:** development, Oracle Cloud Always Free VM (Ubuntu 22.04, ~1 GB RAM, no swap)
- **Severity:** SEV-3 (dev environment, no user impact)
- **Status:** Resolved. Most follow-ups done; see the action items.

## Summary
A deploy that built the .NET app inside Docker on the 1 GB VM ran for ~17 minutes
and failed. The VM then stopped answering on SSH (port 22) from both my machine
and the deploy platform, while the cloud console still reported "Running" but
showed no metrics. Four later deploys were skipped because the first had failed.
A reboot restored access. Adding a 2 GB swap file let the same deploy succeed.

## Impact
- No deployments possible from 2026-12-05 to 2026-12-08.
- No SSH access for ~3 days.
- No end-user impact (development environment).

## Timeline (UTC)
| Time | Event |
|---|---|
| 2026-12-05 06:30 | Deploy 225033 starts; build step runs `dotnet publish` in Docker, then `docker compose up --build` |
| 2026-12-05 06:47 | Deploy fails after ~17 min |
| 2026-12-05 | Four further deploys skipped ("related action failed") |
| 2026-12-08 | SSH to the VM times out; the platform's own SSH check also times out |
| 2026-12-08 | Console shows instance "Running" but no metrics |
| 2026-12-08 | Instance rebooted; SSH works again |
| 2026-12-08 | `free -h` shows 956 MiB RAM, 0 B swap. 2 GB swap file created and enabled |
| 2026-12-08 13:17 | Deploy 225241 started; all 6 steps complete |

## Root cause
**Suspected, not proven:** memory exhaustion. The VM had ~1 GB RAM and no swap, and
the build runs the .NET SDK in a container plus a Docker image build on the same
host. The evidence is consistent with this (long-running build, host unresponsive,
no metrics, recovered after reboot, same deploy succeeded once swap was added), but
the original failure log was not retrievable (free plan only exposes actions from the
last 24 hours), and I did not capture kernel logs before rebooting.

## What went well
- The deploy platform's skip-on-failure behavior stopped repeated heavy builds.
- Recovery was a single reboot; no data was lost.

## What went badly
- No swap and no memory limits on a 1 GB host.
- No alerting: the host was down for ~3 days before I noticed.
- Build and runtime share one small host.
- No logs retained off-host, so the cause could not be confirmed.

## Action items
| Action | Type | Status |
|---|---|---|
| Add 2 GB swap file, `vm.swappiness=10` | Mitigate | Done |
| Build the image in CI instead of on the VM | Prevent | Done (2026-12-08) |
| Add uptime and memory alerting | Detect | Done (Prometheus `LowMemory`/`TargetDown` alerts to Telegram; external uptime monitor) |
| Ship system and container logs off-host | Detect | Open |
| Set container memory limits in compose | Prevent | Done |
| Capture `dmesg`/`journalctl -k` before rebooting next time | Process | Open |
| Codify VM setup (swap, Docker) in Ansible/Terraform | Prevent | Open |

## Lessons
- A "Running" instance state in the cloud console only means the VM exists, not that it is healthy.
- Low-memory hosts need swap and builds should not run on them.
- Capture evidence before restarting a failed host.
