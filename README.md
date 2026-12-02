# Lectern

**A self-hosted read-later app.** Save articles from anywhere and read them later in a clean, distraction-free reader, on any device and even offline.

![Library view with saved articles, tags and favorites](.github/screenshots/library.png)

| Reader with highlights (sepia theme) | On a phone (dark theme) |
|---|---|
| ![Reader view of an article with two highlighted passages](.github/screenshots/reader.png) | ![The reader on a phone in dark theme](.github/screenshots/mobile-reader.png) |

## Features

- Save any article with a click, a bookmarklet, or **Share → Lectern** on your phone
- Clean reader view: adjustable fonts, light/dark/sepia themes, reading progress, keyboard shortcuts
- Tags, favorites, archive and full-text search
- Highlights and notes
- Import from Pocket, Instapaper, Omnivore, a URL list or a Lectern backup; export to JSON, Markdown (.zip) or CSV
- Installable app (PWA) for Android, iPhone and desktop, with offline reading and background sync
- Multi-user, with optional single sign-on (OIDC: Authentik, Keycloak, Google…)
- Self-hosted with `docker compose up`

## Tech

React · TypeScript · TanStack Query · Tailwind · ASP.NET Core · EF Core · MariaDB · gRPC · AngleSharp

## Self-hosting with Docker Compose

Requirements: Docker with Compose v2.

1. Clone this repository (or download it as a ZIP from the **Code** button) and open a terminal in its folder.
2. Create your settings file and start Lectern:

   ```sh
   cp .env.example .env            # then set strong passwords for MARIADB_ROOT_PASSWORD and MARIADB_PASSWORD
   docker compose up -d --build
   ```

3. Put HTTPS in front of it (see below), open the address in your browser and create your account. The first account becomes the administrator.

   To try Lectern on the same machine without HTTPS first, add `LECTERN_ALLOW_INSECURE_HTTP=true` to `.env`, run `docker compose up -d` again and open `http://localhost:8080`. Never use this setting on a network.

Lectern binds to `127.0.0.1:8080` by default, applies database migrations automatically, and persists DataProtection keys in the `lectern-keys` volume so sessions survive restarts. After the first account, sign-ups are closed unless `LECTERN_REGISTRATION_ENABLED=true`.

Put a TLS reverse proxy (Caddy, Nginx, Traefik) or `tailscale serve` in front of port `8080` and set `LECTERN_TRUST_PROXY=true` in `.env` (or, outside Compose, `ForwardedHeaders__KnownNetworks__0=...` / `ForwardedHeaders__KnownProxies__0=...`) so HTTPS and per-client IP rate limiting work accurately.

The `.env` file covers the common settings:

| `.env` variable | Sets | Default |
|---|---|---|
| `LECTERN_PORT` | Host port bound on `127.0.0.1` | `8080` |
| `LECTERN_REGISTRATION_ENABLED` | `Auth__RegistrationEnabled` | `false` |
| `LECTERN_ALLOW_INSECURE_HTTP` | `Auth__AllowInsecureHttp` | `false` |
| `LECTERN_TRUST_PROXY` | `ForwardedHeaders__TrustAllProxies` | `false` |
| `LECTERN_ALLOW_PRIVATE_NETWORKS` | `Fetcher__AllowPrivateNetworks` | `false` |
| `SENTRY_DSN` | `Sentry__Dsn` for both services | empty (off) |

For any other setting in [Configuration](#configuration), add it to the `environment:` section of the service in `docker-compose.yml`.

### Updating

```sh
git pull
docker compose up -d --build
```

Database migrations run automatically on startup.

### Backups

Your data lives in the `mariadb-data` volume. To back it up and restore it:

```sh
docker compose exec -T mariadb sh -c 'mariadb-dump -ulectern -p"$MARIADB_PASSWORD" lectern' > lectern-backup.sql
docker compose exec -T mariadb sh -c 'mariadb -ulectern -p"$MARIADB_PASSWORD" lectern' < lectern-backup.sql
```

Each user can also download their own articles, tags and highlights from **Settings → Export**.

### Using your own MariaDB server

If you point `ConnectionStrings__Lectern` at an existing MariaDB 11.8+ server instead of the bundled container, enable 2-letter full-text tokens so short terms such as "AI" or "Go" are searchable:

```ini
[mysqld]
innodb_ft_min_token_size = 2
```

If tables were already created before changing that setting, rebuild the full-text index once:

```sql
ALTER TABLE ArticleContents FORCE;
```

### Resetting a password from the CLI

To reset a user's password (and clear any lockout) without exposing the password in process arguments, pass the new password on stdin:

```sh
printf '%s\n' 'new-strong-password' | docker compose exec -T app dotnet Lectern.Api.dll reset-password <username>
```

## Configuration

Settings are configured as environment variables (using `__` for nested keys) or in `appsettings.json`.

### API (`app`)

| Variable | Default | Description |
|---|---|---|
| `ConnectionStrings__Lectern` | — | MariaDB connection string |
| `Fetcher__Address` | `http://localhost:5090` | Internal gRPC URL of the `fetcher` service (`http://fetcher:8080` in Docker Compose) |
| `Database__MigrateOnStartup` | `false` | Apply pending EF Core migrations on startup (`true` in Docker Compose) |
| `DataProtection__KeysPath` | — | Directory for persisted ASP.NET Core DataProtection keys (`/data/keys` in Docker Compose) |
| `Auth__RegistrationEnabled` | `false` | Allow sign-ups after the first user (the first user is always allowed and becomes admin) |
| `Auth__AttemptsPerMinute` | `10` | Sign-in and sign-up attempts per client IP per minute |
| `Auth__AllowInsecureHttp` | `false` | Allow auth and anti-forgery cookies over plain HTTP (for local `http://localhost` testing only; leave `false` behind HTTPS) |
| `Auth__Oidc__Authority` | — | OpenID Connect issuer URL, e.g. `https://auth.example.com/application/o/lectern/` |
| `Auth__Oidc__ClientId` | — | OIDC client ID |
| `Auth__Oidc__ClientSecret` | — | OIDC client secret |
| `Auth__Oidc__DisplayName` | `Single sign-on` | Button label on the sign-in page |
| `ForwardedHeaders__TrustAllProxies` | `false` | Trust `X-Forwarded-For` and `X-Forwarded-Proto` from any proxy (use only when port `8080` is unreachable directly) |
| `ForwardedHeaders__KnownProxies__0` | — | Specific trusted reverse-proxy IP address (add `__1`, `__2`, … for more) |
| `ForwardedHeaders__KnownNetworks__0` | — | Trusted reverse-proxy CIDR range, e.g. `172.16.0.0/12` (add `__1`, … for more) |
| `ForwardedHeaders__ForwardLimit` | `1` | Maximum proxy hops to unwrap from `X-Forwarded-For` |
| `FetchQueue__Enabled` | `true` | Run the background article fetch worker |
| `FetchQueue__Parallelism` | `4` | Maximum articles fetched concurrently (`1`–`32`) |
| `Articles__SavesPerMinute` | `30` | Maximum links one user may save per minute (`1`–`10000`) |
| `Sentry__Dsn` | — | Optional Sentry DSN for error reporting (disabled when unset; `SendDefaultPii` is always off and hostnames are omitted) |

Single sign-on is enabled when `Auth__Oidc__Authority` and `Auth__Oidc__ClientId` are set. Register `https://<your-lectern-host>/signin-oidc` as the redirect URI at your provider. A provider account that signs in for the first time gets a new Lectern account (subject to `Auth__RegistrationEnabled`); it is never linked to an existing account by name or email.

### Fetcher (`fetcher`)

| Variable | Default | Description |
|---|---|---|
| `Fetcher__AllowPrivateNetworks` | `false` | Allow fetching RFC 1918 / CGNAT / ULA private addresses for intranet pages. **Security note:** in Docker Compose, enabling this also allows fetches to reach containers on the Docker network (including `app` and `mariadb`), not only your home LAN; loopback and link-local cloud metadata addresses remain blocked. |
| `Sentry__Dsn` | — | Optional Sentry DSN for error reporting (disabled when unset) |

Never publish the `fetcher` gRPC port outside the internal Docker network; it is an internal service with no authentication.

## Mobile, PWA and offline reading

Lectern is an installable Progressive Web App (PWA). Once installed, articles you have opened remain readable offline, and archive, favorite and reading-progress changes made offline sync automatically when you reconnect.

### HTTPS for phone access

Browsers only register service workers and offer app installation over HTTPS (or `http://localhost` on the same machine). To reach your self-hosted instance from a phone:

- **Tailscale (personal use, no public domain required):** install [Tailscale](https://tailscale.com) on the machine running Lectern and on your phone, then expose Lectern privately over HTTPS:
  ```sh
  tailscale serve --bg http://127.0.0.1:8080
  ```
  Open the `https://<machine>.<tailnet>.ts.net` address shown by `tailscale serve status` on your phone.
- **Reverse proxy (own domain):** put Caddy, Nginx or Traefik in front of Lectern with TLS, forward traffic to `127.0.0.1:8080`, and configure `ForwardedHeaders__*`.

### Installing the app

- **Android (Chrome / Edge):** open your Lectern URL, sign in (tick **Keep me signed in on this device** so the session persists when the app closes), and tap **Install app** (or the browser menu's **Add to Home screen / Install app**). Once installed, **Lectern** appears in Android's system **Share** sheet so you can share any link directly from another app.
- **Desktop (Chrome / Edge):** click **Install app** in the sidebar or the install icon in the address bar.
- **iPhone / iPad (Safari):** open your Lectern URL in Safari, tap **Share → Add to Home Screen**.

### Saving links on iPhone (iOS Shortcut)

Safari on iOS does not support the Web Share Target API, so use an Apple Shortcut with a personal API token:

1. In Lectern, open **Settings → API tokens**, create a token named e.g. "iPhone Shortcut" and copy the `lec_...` value (it is shown only once).
2. Open the **Shortcuts** app on your iPhone and create a new shortcut named **Save to Lectern**.
3. Open the shortcut's details (**i**) and enable **Show in Share Sheet**. Tap **Receive** at the top of the editor and choose **URLs** and **Safari web pages** only.
4. Add action **Get Contents of URL**:
   - **URL:** `https://<your-lectern-host>/api/articles`
   - **Method:** `POST`
   - **Headers:** `Authorization` = `Bearer <your-api-token>`
   - **Request Body:** `JSON` → add Text field `url` set to **Shortcut Input**
5. Add action **Show Notification** with text `Saved to Lectern`.

You can now tap **Share → Save to Lectern** from Safari or any iOS app.

## Development

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download), [Node.js 24+](https://nodejs.org) and Docker.

```sh
# Database
cp .env.example .env            # then set real passwords in .env
docker compose -f docker-compose.dev.yml up -d

# Backend: API on http://localhost:5080, Fetcher on http://localhost:5090
cd backend
dotnet tool restore             # installs the pinned dotnet-ef locally
dotnet user-secrets set ConnectionStrings:Lectern "Server=127.0.0.1;Port=3306;Database=lectern;User=lectern;Password=<MARIADB_PASSWORD from .env>" --project src/Lectern.Api
dotnet ef database update --project src/Lectern.Api
dotnet run --project src/Lectern.Fetcher
dotnet run --project src/Lectern.Api
dotnet test --solution Lectern.slnx   # needs Docker: tests start their own MariaDB

# Frontend: http://localhost:5173 (proxies /api to the backend)
cd frontend
npm install
npm run dev
npm run lint && npm run typecheck && npm test
npm run test:e2e

# Full-stack Docker Compose E2E (Playwright + keyboard + axe)
docker compose -p lectern-e2e --env-file .env.example -f docker-compose.yml -f docker-compose.e2e.yml up -d --build --wait
cd frontend && npm run test:e2e:fullstack
docker compose -p lectern-e2e --env-file .env.example -f docker-compose.yml -f docker-compose.e2e.yml down -v
```

### Changing the API

The frontend's API types are generated from `backend/openapi.json`, which a backend test keeps in sync with the endpoints. After changing an endpoint or its request/response records:

```sh
cd backend
UPDATE_OPENAPI=1 dotnet test --project tests/Lectern.Api.Tests -- --filter-class "*OpenApiDocumentTests"   # rewrites openapi.json
cd ../frontend
npm run api:types                                                                                         # regenerates src/api/schema.d.ts
```

CI fails when either file is out of date. (On PowerShell, set the variable with `$env:UPDATE_OPENAPI = '1'`.)

## License

[GNU AGPL-3.0](LICENSE). If you run a modified version as a service for others, you must share your changes.
