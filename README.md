# dv-check
# dv-check

## Run with Docker

From `dv-check/`, run `docker compose up --build`. The API listens on
`http://localhost:8080/weatherforecast`; Compose binds the port to localhost
only, so expose it through a reverse proxy before making it public.
