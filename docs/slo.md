# Service level objectives: dv-check

Status: **draft v1**, 2026-12-09. Revisit after 30 days of real data.

## Service
A single-user personal finance web app. One Oracle Cloud Always Free VM (about 1 GB RAM),
Docker Compose, Caddy for HTTPS, SQLite on a Docker volume. There is no redundancy,
so these targets are deliberately modest.

## Terminology
- **SLI** (indicator): a measurement of how the service behaves.
- **SLO** (objective): the target for an SLI over a time window.
- **Error budget**: how much failure the SLO allows, which is `100% - SLO`.

## SLI 1: availability
- **Definition:** the share of external probes to `https://dv-check.duckdns.org/health`
  that return HTTP 200.
- **Measured by:** external uptime monitor, 5-minute interval.
- **Why this one:** `/health` returns 200 only when the app is running **and** can reach its
  database. A user sees the site as up in the same cases.

## SLO 1
**99% of probes succeed over a rolling 30 days.**

| | Value |
|---|---|
| Window | 30 days (720 hours) |
| Error budget | 1% = **7.2 hours** of downtime per window |
| Detection granularity | 5 minutes (one failed probe is about 5 minutes of possible downtime) |

Why 99% and not 99.9%? 99.9% allows only about 43 minutes per month. A single VM with no standby,
manual reboots and a 1 GB memory limit cannot honestly promise that. Choose an objective you can
actually meet, then tighten it as the system improves.

## What counts against the budget
- App crash, hung host, expired certificate, DNS failure, failed deploy that leaves the site down.
- Planned maintenance counts too (it is real downtime for the user).

## Error budget policy
| Budget used in the window | Action |
|---|---|
| Under 50% | Normal work, including new features and deploys. |
| 50% to 100% | Prioritise reliability work (alerts, automation, fixes) over features. |
| Exhausted | Freeze feature changes. Only reliability fixes ship until the window recovers. |

## Known risks to this SLO
- Single VM, single region, no failover.
- Memory exhaustion on a 1 GB host (see the [2026-12-05 postmortem](postmortems/2026-12-05-build-oom-server-hang.md)).
- Manual recovery: the host must be rebooted from the cloud console if it hangs.

## Open items
- [ ] Record the first real availability number after 30 days.
- [ ] Add a latency SLI once Prometheus metrics exist (Phase 3).
- [ ] Add a data-durability objective now that backups and restore tests exist (see docs/backups.md for the current RPO of 24 hours).
