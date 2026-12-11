# mod-hub

Self-hosted ASP.NET Core 10 Blazor site for Constance mods: public showcase of the mods listed in the mod-db `database.json`, richer mod pages edited by mod developers, GitHub login, comments and star ratings, and a JSON meta API consumed by the mod manager.

## Run locally

```
dotnet run --project src/ModHub.Web
```

Needs the `ModDb.Models` 0.2.0 package (local feed `constance-local`, packed from mod-db). Data (SQLite, media, Data Protection keys) lives in `./.data` in Development and `/data` otherwise. Without GitHub credentials the site runs read-only and shows a notice instead of the login link.

```
dotnet test
```

See [docs/deployment.md](docs/deployment.md) for Docker, reverse proxy, OAuth, backups and CI.

## Configuration

appsettings.json or environment variables (`Site__BaseUrl`, `GitHub__ClientId`, ...).

| Key | Default | Purpose |
|---|---|---|
| `Site:BaseUrl` | `https://constance.itsthesky.net` (`http://localhost:5000` in Development) | Public URL, used for absolute URLs in the meta API |
| `Site:DatabaseUrl` | mod-db `database.json` URL | Source of the mod list |
| `Site:DataDirectory` | `./.data` (Development) or `/data` | SQLite file, media, keys |
| `Site:ThemeDirectory` | `{DataDirectory}/theme` | Copy of the mod manager theme cache (`metadata.json`, PNGs, `TitleFont.ttf`, `BodyFont.ttf`). Missing folder means a neutral dark fallback. Never committed |
| `Site:AdminIds` | `[50667548]` | Numeric GitHub ids with admin rights (preferred) |
| `Site:Admins` | empty | Fallback: GitHub logins, resolved to the GitHub id at first login (logged as a warning); prefer `AdminIds` |
| `Site:TrustedProxies` | empty (loopback only) | IPs or CIDR ranges of reverse proxies whose `X-Forwarded-*` headers are trusted; the app port must not be exposed directly |
| `Site:EnableDevLogin` | `false` | Maps `/auth/dev-login` (Development environment only) |
| `Site:MinAccountAgeDays` | 7 | Minimum GitHub account age to comment or rate |
| `Site:SyncIntervalMinutes` | 10 | Database sync period |
| `GitHub:ClientId` / `GitHub:ClientSecret` | empty | GitHub OAuth App; callback path `/signin-github` |

## Theme and visuals

The site reuses the game visuals extracted by the mod manager (not stored in git). Point `Site__ThemeDirectory` at a copy of `%LOCALAPPDATA%/ConstanceModManager/theme/<key>/`. At startup the site converts the background and logo to WebP, tints the white mask images (panel, dialog, list rows) with the manager palette and serves everything under `/theme/{file}` with immutable caching; `/theme.css` carries the fonts and the 9-slice `border-image` classes (`c-panel`, `c-card`, `c-dialog`, `c-row`, `btn-primary`). Blazor Blueprint is themed through its CSS variables (`--primary`, `--card`, ...) set in `/theme.css`.

## Localization

English and French (`Resources/SharedResource*.resx`). Culture comes from the `.AspNetCore.Culture` cookie, then `Accept-Language`, default English; `/culture/set?culture=fr&returnUrl=/` switches it.

## Development login

In the Development environment only, `/auth/dev-login?login=<name>` signs in a fake user without GitHub (add the login to `Site:Admins` or the id to `Site:AdminIds` to get admin rights). It needs the Development environment and `Site:EnableDevLogin=true` (e.g. `Site__EnableDevLogin=true`); it is never mapped otherwise.

## HTTP API

- `GET /api/v1/meta.json`: full meta index (ETag, 304, public cache 5 min, CORS open for GET)
- `GET /api/v1/mods` and `GET /api/v1/mods/{id}`
- `GET /media/{hash}.webp` and `/media/{hash}_thumb.webp`
- `GET /healthz`
