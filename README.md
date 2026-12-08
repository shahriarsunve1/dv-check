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

For the Devopness Docker deployment, set the application root to `/dv-check`,
the Install Dependencies command to:

```sh
docker run --rm --entrypoint dotnet -v "$PWD:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  publish ./dv-check.csproj --configuration Release --output ./publish /p:UseAppHost=false
```

Keep the Build Command as `docker compose -p dv-check up -d --build`. Publishing
in the dependency step keeps compilation separate from packaging the runtime
image, which helps keep each Devopness action step within its execution limit.
