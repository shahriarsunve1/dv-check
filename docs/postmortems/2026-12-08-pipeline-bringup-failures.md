# Postmortem: failures while bringing up the CI/CD pipeline and HTTPS cutover

- **Date:** 2026-12-08
- **Environment:** development (Oracle Cloud Always Free VM, Ubuntu 22.04, ~1 GB RAM)
- **Severity:** SEV-3. Single-user development environment, no customer impact.
- **Status:** Resolved. Follow-ups open.

## Summary
I replaced a hosted deploy platform (Devopness) with my own pipeline: GitHub Actions builds the
image, pushes it to GHCR, and deploys over SSH; Caddy replaced the platform-managed nginx for
HTTPS. The first healthy deploy needed five separate fixes. None was a code bug in the app.
Each was a configuration or operations mistake in the new path, and each was caught by an
existing check or by the logs.

## Impact
- Roughly the time between stopping the old nginx and fixing the app's credentials, the
  site returned **502 Bad Gateway**. The duration was not measured: no uptime monitor had
  been verified at that point.
- No data loss. The SQLite volume was reused unchanged.

## Timeline (2026-12-08, order of events)
| # | What happened | How it showed up |
|---|---|---|
| 1 | First deploy run failed at the SSH step | `Load key ... error in libcrypto`, `Permission denied (publickey)` |
| 2 | Workflow changed to pass secrets via env vars (PR #2). The next deploy **still failed** at the SSH step | Actions run red |
| 2b | Secret re-pasted from a local terminal, deploy re-run; it went green | Actions run green |
| 3 | After nginx was stopped and Caddy started, the site returned 502 | `curl` showed `502`, `server: Caddy` |
| 4 | App container was restarting in a loop | `Finance__Password must be at least 16 characters long` in the container logs |
| 5 | Manual `docker compose up -d` to apply the fixed `.env` | `error from registry: denied` pulling `ghcr.io/.../dv-check:latest` |
| 6 | Restarted the app from the image already on the server, with the new password | `/health` and login worked; site returned 200 |

Two smaller stumbles on the way, both on the server:
- Hand-typed `docker compose` commands failed with `required variable GHCR_OWNER is missing`.
- `docker` needed `sudo` until a fresh login picked up the new `docker` group membership.

## Root causes and contributing factors

**1. SSH key rejected (`error in libcrypto`).** OpenSSH could not parse the key the workflow wrote.
Two things contributed: the secret was pasted by hand and was malformed (once the command text itself was pasted into the
secret field by mistake), and the workflow wrote it with an inline `echo "${{ secrets.X }}"`, which is fragile for
multi-line values (no guaranteed trailing newline, no normalisation). The run after the workflow fix still failed and
only went green after the secret was re-pasted, so the secret value was the decisive factor; the workflow change was
hardening.

**2. 502 after cutover.** Caddy was healthy but the app behind it was crash-looping. The app
validates its settings at start-up and exits if `Finance__Password` is shorter than 16
characters. The value in the server's `.env` was too short once Docker Compose read it. Compose
treats `$` in `.env` values as variable references, so a password containing `$` is silently
truncated. The fail-fast validation behaved correctly; the gap was that nothing checked the
server's `.env` before the deploy swapped traffic over.

**3. `denied` pulling from GHCR.** The image package is private. The deploy workflow logs the
server in to GHCR with a short-lived token for each run, so deploys work, but a hand-typed
`docker compose up` on the server has no registry login.

**4. Missing `GHCR_OWNER`.** The production compose file requires it. The workflow sets it
inline per run; a manual command does not.

## What went well
- The app's fail-fast start-up validation turned a bad secret into a clear log line instead of a
  silently insecure service.
- The post-deploy health verification step and the container healthcheck (added next) mean a deploy
  that leaves the app unhealthy now fails loudly.
- Before cutover I had backed up the nginx config and certificates and written a rollback command.
- Changes shipped as small, separately reviewable pull requests, so each failure was easy to localise.
- Reading the first error and fixing one thing at a time worked; none of the failures were compounded.

## What went badly
- Secrets were handled by copy-paste, with no validation that the pasted value was well formed.
- The cutover (stopping nginx) happened before the server `.env` was proven to produce a starting app.
- There was no documented procedure for manual operations on the server, so I improvised commands
  that were missing their environment.
- Private registry access for manual pulls was never planned.

## Action items
| Action | Type | Status |
|---|---|---|
| Write the SSH key and known_hosts from env vars and validate the key with `ssh-keygen -y` | Prevent | Done (PR #2) |
| Fail the deploy if the new container is not healthy, and print its logs | Detect | Done |
| Add a pre-flight step that checks the server `.env` (required keys present, password length >= 16, no `$`) without printing values | Prevent | Open |
| Document manual server operations (which env vars and compose files to use) | Process | Open |
| Decide how manual pulls authenticate: make the package public, or log the server in with a read-only token | Prevent | Open |
| Do the nginx -> Caddy style cutover only after a dry run of the new stack on another port | Process | Open |

## Lessons
- A reverse proxy returning 502 means the **upstream** is the problem; look at the app's logs, not the proxy's.
- Fail-fast validation at start-up is good, but it needs a check *before* traffic is moved.
- `$` is special in Compose `.env` files. Generate secrets that avoid it.
- Anything a pipeline does implicitly (registry login, extra environment variables) must be
  written down, or the manual path will break the first time you need it.
- Pass secrets to scripts through environment variables, not by pasting them into the script text.
