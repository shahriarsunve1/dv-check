# dv-check
# dv-check

## Run with Docker

From `dv-check/`, run `docker compose up --build`. The API listens on
`http://localhost:8080/weatherforecast`. The deployment publishes port 8080 on
all IPv4 interfaces; allow inbound TCP 8080 in the server and cloud firewalls
to access `http://<server-ip>:8080/weatherforecast`. This is unencrypted HTTP
and is intended for temporary testing.
