# dv-check Finance

A private, single-user personal finance app for manually tracking income,
expenses, categories, monthly budgets, and spending summaries. It does not
connect to banks. The default currency is BDT.

## Run locally

1. Copy `dv-check/.env.example` to `dv-check/.env`.
2. Set `FINANCE_USERNAME` and replace `FINANCE_PASSWORD` with a unique random
   password of at least 16 characters. Keep `.env` private.
3. From `dv-check/`, run:

   ```sh
   docker compose up --build
   ```

4. Open `http://localhost:8080`.

The example `.env` selects Development so local HTTP works. In deployment,
set `ASPNETCORE_ENVIRONMENT=Production` in the platform's environment settings.
The app requires credentials at startup and has no default account. The
database and ASP.NET data-protection keys are stored in the `finance-data`
Docker volume. SQLite data and data-protection keys are not encrypted at rest
by this app; restrict access to the server and volume, and protect backups.
Back up the volume regularly; deleting it removes the finance data and signing
keys.

For development without Docker, provide the same settings through environment
variables and run `dotnet run` from `dv-check/`:

```sh
Finance__Username=owner Finance__Password='use-a-unique-secret-of-at-least-16-characters' dotnet run
```

`Finance__Currency` defaults to `BDT`. `Finance__DatabasePath` defaults to
`data/finance.db`.

## API

The app exposes its OpenAPI document at `/openapi/v1.json` in Development.
The finance endpoints require an authenticated session and antiforgery token.
See `dv-check/dv-check.http` for example requests.

## Tests

Run the focused service tests with:

```sh
dotnet test dv-check.Tests/dv-check.Tests.csproj
```

## Deployment notes

Configure `FINANCE_USERNAME` and `FINANCE_PASSWORD` as application variables;
mark the password as a secret. The compose file maps these to the app's
`Finance__Username` and `Finance__Password` settings. It defaults to Production
and BDT, and stores the database at `/data/finance.db`. Do not commit credentials
or put them in the image. Keep the app bound to `127.0.0.1:8080` behind the
HTTPS reverse proxy; do not expose the finance app directly over plaintext HTTP.
The proxy must forward
`X-Forwarded-Proto` so the app can issue secure cookies; the app trusts loopback
and Docker's default `172.16.0.0/12` bridge range. The deployment platform must
preserve the `/data` volume across container replacements.

## Production deployment

Pushing to `main` runs `.github/workflows/deploy.yml`:

1. Run the tests and publish the app.
2. Build the Docker image **on GitHub's runner** (not on the server) and push it
   to GHCR, tagged with the commit SHA and `latest`.
3. Over SSH, copy `dv-check/compose.prod.yaml` and `dv-check/Caddyfile` to the
   server, log in to GHCR, `docker compose pull` and `up -d`.
4. Wait for the container healthcheck to pass; the deploy fails (and prints the
   app logs) if it does not.

`.github/workflows/ci.yml` builds and tests every push and pull request.

```
Browser --HTTPS--> Caddy (80/443, auto Let's Encrypt) --> dv-check:8080 --> SQLite (/data volume)
```

Server requirements: Docker, a `~/dv-check/.env` with `FINANCE_USERNAME`,
`FINANCE_PASSWORD` (16+ characters, no `$`), `DOMAIN` and `GHCR_OWNER`, and
ports 80/443 open in both the cloud firewall and the host firewall. Repository
secrets: `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_SSH_KEY`, `DEPLOY_KNOWN_HOSTS`.

Builds happen in CI because the free-tier VM has about 1 GB of RAM; see
[the postmortem](docs/postmortems/2026-12-05-build-oom-server-hang.md).

## Monitoring

- `GET /health` returns `200 {"status":"healthy"}` when the app can reach its
  database, otherwise `503`. It is served over plain HTTP so the container
  healthcheck can call it, and exposes nothing else.
- Docker marks the container `unhealthy` if `/health` fails three times in a row.
- An external uptime monitor checks `https://<domain>/health` every 5 minutes
  and sends an email when it fails. <!-- TODO: add the public status page link -->
- App metrics (requests, latency, runtime) are served on an internal-only port (9091) and
  scraped by Prometheus, along with host metrics from node-exporter. Neither port is
  public: Prometheus listens on the server's `127.0.0.1:9090`.
- Dashboards run in Grafana **on a laptop**, because the 1 GB VM has no room for it:

  ```sh
  ssh -i <key> -L 9090:localhost:9090 -N ubuntu@<server>     # leave running
  cd dv-check && GRAFANA_PASSWORD=<choose> docker compose -f compose.grafana.yaml up -d
  # open http://localhost:3000 (user: admin) -> "dv-check overview"
  ```
- **Alerting:** Prometheus evaluates the rules in `dv-check/monitoring/alert.rules.yml`
  (target down, 5xx rate, latency, low memory, swap, disk) and Alertmanager sends them
  to Telegram. The rules have unit tests (`promtool test rules`) that run in CI. Set
  `TELEGRAM_BOT_TOKEN` and `TELEGRAM_CHAT_ID` in the server's `.env` (never in git).
  Because Prometheus runs on the same VM it monitors, an outage of the whole VM cannot
  alert from inside, which is why the external uptime monitor exists too.
- Targets and error budget: [docs/slo.md](docs/slo.md).
- **Backups:** daily encrypted backups of the database and keys, a weekly restore test, and alerts when either goes stale. See [docs/backups.md](docs/backups.md).
