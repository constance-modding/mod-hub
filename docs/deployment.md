# Deployment

mod-hub runs as a single container (ASP.NET Core 10, SQLite) behind a reverse proxy that terminates TLS.

## Requirements

- A Linux host with Docker and the Compose plugin.
- A DNS name (production: `constance.itsthesky.net`) and a reverse proxy with TLS (Caddy or nginx, examples below).
- A GitHub OAuth App.
- Outbound HTTPS to `api.github.com` and `constance-modding.github.io`.

## GitHub OAuth App

Create the app in GitHub, Settings, Developer settings, OAuth Apps, New OAuth App:

| Field | Production | Development |
|---|---|---|
| Homepage URL | `https://constance.itsthesky.net` | `http://localhost:5000` |
| Authorization callback URL | `https://constance.itsthesky.net/signin-github` | `http://localhost:5000/signin-github` |

Use a separate app for development so the production secret never leaves the server. Generate a client secret and put the client id and secret in `.env` (`GitHub__ClientId`, `GitHub__ClientSecret`). Without credentials the site runs read-only and shows a notice instead of the login link.

## Files

```
cp .env.example .env
```

Edit `.env`, then:

```
docker compose up -d
```

`docker-compose.yml` pulls `ghcr.io/constance-modding/mod-hub:${MODHUB_TAG}` (default `latest`). The container listens on 8080, published on `127.0.0.1:8080` only, with `restart: unless-stopped`, a named volume `modhub-data` mounted on `/data` and a healthcheck on `/healthz`. The package must be readable by the host: make it public, or `docker login ghcr.io` with a token having `read:packages`.

### Building locally

The image restores `ModDb.Models` from a local feed passed as the `feed` build context. `ModDb.Models` is not published to a registry: pack it from a clone of mod-db (`dotnet pack <mod-db>/src/ModDb.Models -c Release -o <feed>`), as CI does.

Local feed (no credentials needed):

```
docker build --build-context feed=../_feed -t ghcr.io/constance-modding/mod-hub:local .
```

or with Compose, which builds instead of pulling:

```
NUGET_FEED_DIR=../_feed docker compose -f docker-compose.yml -f docker-compose.build.yml up -d --build
```

Optional: a private GitHub Packages source, through a BuildKit secret that never lands in a layer:

```
docker build --secret id=github_token,env=GITHUB_TOKEN -t ghcr.io/constance-modding/mod-hub:local .
```

The token needs `read:packages`. Without the `feed` build context the feed is empty; without the secret the GitHub source is skipped.

## Environment variables

Nested configuration keys use `__` as separator. The compose file maps these from `.env`:

| Variable | Default | Purpose |
|---|---|---|
| `GitHub__ClientId` | empty | OAuth App client id |
| `GitHub__ClientSecret` | empty | OAuth App client secret |
| `Site__BaseUrl` | `https://constance.itsthesky.net` | Public URL (absolute URLs in the meta API); an error is logged if it is not a public URL |
| `Site__AdminIds__0` | `50667548` | Numeric GitHub id of an admin; add `Site__AdminIds__1`, ... to the compose file for more |
| `Site__TrustedProxies__0` | `172.29.0.0/24` | IP or CIDR whose `X-Forwarded-*` headers are trusted |
| `Site__MinAccountAgeDays` | `7` | Minimum GitHub account age to comment or rate |
| `Site__SyncIntervalMinutes` | `10` | mod-db sync period |
| `MODHUB_BIND` | `127.0.0.1:8080` | Host address and port the container is published on |
| `MODHUB_TAG` | `latest` | Image tag |

The image also sets `Site__DataDirectory=/data`. Other keys (`Site__DatabaseUrl`, `Site__ThemeDirectory`, `Site__Admins`) are documented in the README.

### Admins

`Site:AdminIds` holds numeric GitHub ids (find one with `curl https://api.github.com/users/<login>`, field `id`). Admin rights are reconciled at startup, so a change needs a restart. `Site:Admins` (logins) exists as a fallback but is logged as a warning.

### Trusted proxies

Forwarded headers are honored only from `Site__TrustedProxies`. The compose network is pinned to `172.29.0.0/24`, which covers a proxy container on that network and a proxy on the host reaching the published port (it appears as the network gateway). If the proxy connects from another address, set `Site__TrustedProxies__0` accordingly. The network is shared with every container attached to it, so any of them can forge forwarded headers; when the proxy is a container, pin its address (`ipv4_address`) and trust only that IP. Never publish port 8080 on a public interface: keep `MODHUB_BIND` on loopback, or the proxy network only.

## Theme

The site works without a theme (neutral dark fallback). To get the game visuals, copy the contents of the mod manager theme cache into `/data/theme`.

The cache is the folder with `metadata.json`, the PNGs and `TitleFont.ttf` / `BodyFont.ttf`, one subfolder per game version key:

- Windows: `%LOCALAPPDATA%\ConstanceModManager\theme\<key>\`
- Linux: `~/.local/share/ConstanceModManager/theme/<key>/` (or under `$XDG_DATA_HOME`)

```
docker compose cp /path/to/theme/<key>/. mod-hub:/data/theme
docker compose restart mod-hub
```

Alternatively bind mount it read-only: `- /srv/modhub-theme:/data/theme:ro`. The theme is loaded at startup. It is game content: never commit it or bake it in an image.

## Reverse proxy

Requirements: TLS, `X-Forwarded-For/Proto/Host` headers, WebSocket upgrade (Blazor Server circuits) and an idle timeout above 30 s. Screenshot uploads travel over the WebSocket, not as HTTP request bodies, so no request body size setting is needed. The app already sends `X-Content-Type-Options`, `Referrer-Policy`, `X-Frame-Options` and a `frame-ancestors` CSP.

### Caddy

```
constance.itsthesky.net {
    reverse_proxy 127.0.0.1:8080
}
```

Caddy sets the forwarded headers and proxies WebSockets by default. If Caddy runs as a container, attach it to the `mod-hub_modhub` network and use `reverse_proxy mod-hub:8080`.

### nginx

```
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 443 ssl;
    http2 on;
    server_name constance.itsthesky.net;

    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-Forwarded-Host $host;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_read_timeout 120s;
    }
}
```

### Cloudflare

If the site is proxied by Cloudflare:

- Purge the cache after each deploy (Caching, Configuration, Purge Everything, or at least `/_framework/*`, `/app.css`, `/theme.css`). Cloudflare caches `.js` and `.css` by extension; an asset fetched while the old container was still running, or a 404 cached before this version (which sends `Cache-Control: no-store` on 404), would otherwise be served for hours.
- Keep WebSockets enabled (Network, WebSockets). Interactive parts (rating, comments, editor, admin) run over the Blazor circuit on `/_blazor`.
- Do not cache HTML: no "Cache Everything" page rule or cache rule on `/`, `/mods*`, `/auth/*`, `/admin`, `/dashboard`. Pages depend on the login cookie and the culture cookie.

## Backups

Everything stateful is in `/data`: `modhub.db` (SQLite), `media/`, `keys/` (Data Protection keys; losing them logs everyone out) and `theme/`.

Online backup of the database, then copy the rest:

```
docker run --rm -v mod-hub_modhub-data:/data -v "$PWD/backup:/backup" alpine sh -c \
  "apk add --no-cache sqlite && sqlite3 /data/modhub.db \".backup /backup/modhub.db\" && cp -r /data/media /data/keys /backup/"
```

Or stop the container (`docker compose stop`), copy the volume contents, and start it again. Restore by putting the files back into the volume while the container is stopped.

## Upgrades

```
docker compose pull
docker compose up -d
```

EF Core migrations are applied automatically at startup. Back up `/data` first for releases that add migrations. To pin a version, set `MODHUB_TAG` to a release (`0.1.0`) or a `sha-...` tag.

## CI

`.github/workflows/ci.yml` builds and tests on pull requests and pushes to main. `.github/workflows/docker.yml` publishes `ghcr.io/constance-modding/mod-hub` on pushes to main (`latest`, `sha-...`) and on `v*` tags (semver). Both check out the public mod-db repository and pack `ModDb.Models` into a temporary local feed (same as mod-manager), so no package permission is needed.
