# Chaos experiments, round 1

- **Date:** 2026-12-12
- **Environment:** development VM (Oracle Always Free, ~1 GB RAM, Docker Compose)
- **Goal:** break things on purpose, one at a time, and check that detection, alerts and recovery
  behave the way I believe they do.

Each experiment has a hypothesis written **before** running it, a bounded blast radius, and a rollback.

## Summary
| # | Failure injected | Hypothesis | Result |
|---|---|---|---|
| 1 | `docker kill` the app | Docker restarts it within seconds | **Wrong.** It stayed down until I started it by hand |
| 1b | SIGKILL the app's real process (a crash) | Restarts, short outage, no alert | **Confirmed.** Recovered by itself |
| 2 | Fill the disk to ~89% | `DiskAlmostFull` fires after ~10 min; app unaffected | **Confirmed** |

## Experiment 1: `docker kill` (hypothesis wrong)
**Hypothesis:** `restart: unless-stopped` brings the container back within seconds, and no alert fires
because the outage is shorter than the 2 minute `for:` window.

**What happened:** the container stayed stopped (`running=false`, restart count 0). Public `/health` returned
502 for about three minutes. `TargetDown` went pending, then **fired**, and a Telegram notification followed.
I started the app again by hand (`docker compose start dv-check`); public `/health` returned 200 about 6 s later.

**Why:** Docker treats `docker stop` and `docker kill` as an operator's decision and deliberately does not
apply the restart policy to them. My test simulated an operator stopping the service, not a crash.

**Lessons**
- A wrong hypothesis is a useful result: it exposed a gap in my mental model.
- It was an accidental but real end-to-end test of the alert path: ~3 minutes of downtime became a Telegram alert
  without any manual step.
- If a container is stopped on purpose and forgotten, nothing restarts it. The alert is the only safety net,
  which is why `TargetDown` matters.

## Experiment 1b: a real crash
**Method:** SIGKILL the container's actual process from the host (what an out-of-memory kill looks like to Docker).

**Result**
| Measure | Value |
|---|---|
| Container restarted by Docker | within ~0.1 s |
| Public `/health` returned 200 | ~9.5 s after the crash |
| Docker health status `healthy` | ~14 s |
| Alerts fired | none (outage far shorter than the 2 min `for:` wait) |
| Restart count | 1 |

**Lessons**
- Real crashes self-heal; visitors see a 502 from Caddy for roughly ten seconds.
- No alert for a 10 s blip is the intended behaviour: `for:` durations exist so brief, self-resolving events
  do not page anyone. 10 s of downtime also spends about 0.04% of the 30-day error budget (7.2 h).
- The 5-minute external uptime monitor may not even notice a 10 s outage. Prometheus scrapes every 15 s and
  sees more.

## Experiment 2: disk nearly full
**Method:** allocated one 28 GiB file (`fallocate`) to leave ~5.3 GiB free (89% used), with a script on the server
that removes the file by itself when the alert fires, after 14 minutes at most, or on error.

**Result**
| Event | Time since filling |
|---|---|
| Alert `pending` | 30 s |
| Alert `firing` | **632 s** (10 min `for:` + scrape and evaluation delay) |
| File removed, alert `resolved` | ~16 s after cleanup |

The app stayed `healthy` throughout (its database is tiny), and a Telegram message followed the alert.

**Lessons**
- This was the first run of the `DiskAlmostFull` query against the real server (until now it was only
  unit-tested with fake data); it matched `/dev/sda1` correctly.
- Alert delay is `for:` plus scrape/evaluation intervals, so 632 s, not 600 s.
- Run risky experiments from a script that cleans up after itself, so a dropped connection cannot leave
  the disk full.
- The 15% threshold leaves about 6.7 GiB of warning on this 45 GB disk, which is generous for a single small app.

## Not run (yet)
- **Memory exhaustion.** On a 1 GB host this can freeze the VM so that only a reboot from the cloud console
  recovers it (this is how the first outage happened), so it needs a planned window and the console open.
- **Corrupting a backup** to see the restore test fail and alert.
- **A hung but running app** (the container stays up but stops answering): Docker marks it `unhealthy` but does
  **not** restart it by itself. Detection is covered by `TargetDown`, recovery is manual. To add an
  auto-restart on unhealthy, a small sidecar such as `autoheal` could do it.

## Follow-ups
| Action | Status |
|---|---|
| Decide whether an unhealthy (hung) container should restart automatically | Open |
| Run the memory-exhaustion experiment in a planned window | Open |
| Run the corrupted-backup experiment | Open |
| Write the load test (k6) to size alert thresholds from real numbers | Open |
