# Lectern

**A self-hosted read-later app.** Save articles from anywhere and read them later in a clean, distraction-free reader, on any device and even offline.

> 🚧 Early development. Not ready for use yet.

## Planned features

- Save any article with a click, a bookmarklet, or **Share → Lectern** on your phone
- Clean reader view: adjustable fonts, light/dark/sepia themes, reading progress
- Tags, favorites, archive and full-text search
- Highlights and notes
- Import from Pocket, Instapaper and Omnivore; export to JSON, Markdown or CSV
- Installable app (PWA) for Android, iPhone and desktop, with offline reading
- Multi-user, with optional single sign-on (OIDC: Authentik, Keycloak, Google…)
- Runs anywhere with `docker compose up`

## Tech

React · TypeScript · TanStack Query · Tailwind · ASP.NET Core · EF Core · MariaDB · gRPC · AngleSharp

## Development

Requirements: [.NET 10 SDK](https://dotnet.microsoft.com/download), [Node.js 24+](https://nodejs.org) and Docker.

```sh
# Database
cp .env.example .env            # then set real passwords in .env
docker compose -f docker-compose.dev.yml up -d

# Backend: API on http://localhost:5080
cd backend
dotnet tool restore             # installs the pinned dotnet-ef locally
dotnet user-secrets set ConnectionStrings:Lectern "Server=127.0.0.1;Port=3306;Database=lectern;User=lectern;Password=<MARIADB_PASSWORD from .env>" --project src/Lectern.Api
dotnet ef database update --project src/Lectern.Api
dotnet run --project src/Lectern.Api
dotnet test --solution Lectern.slnx   # needs Docker: tests start their own MariaDB

# Frontend: http://localhost:5173 (proxies /api to the backend)
cd frontend
npm install
npm run dev
npm run lint && npm run typecheck && npm test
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

## Configuration

Settings are environment variables (or `appsettings.json`).

| Variable | Default | Description |
|---|---|---|
| `ConnectionStrings__Lectern` | — | MariaDB connection string |
| `Auth__RegistrationEnabled` | `false` | Allow sign-ups after the first user (the first user is always allowed and becomes admin) |
| `Auth__AttemptsPerMinute` | `10` | Sign-in and sign-up attempts per client IP per minute |
| `Auth__Oidc__Authority` | — | OpenID Connect issuer URL, e.g. `https://auth.example.com/application/o/lectern/` |
| `Auth__Oidc__ClientId` | — | OIDC client ID |
| `Auth__Oidc__ClientSecret` | — | OIDC client secret |
| `Auth__Oidc__DisplayName` | `Single sign-on` | Button label on the sign-in page |

Single sign-on is enabled when `Authority` and `ClientId` are set. Register `https://<your-lectern-host>/signin-oidc` as the redirect URI at your provider. A provider account that signs in for the first time gets a new Lectern account (subject to `Auth__RegistrationEnabled`); it is never linked to an existing account by name or email.

## Mobile, PWA and offline reading

Lectern is an installable Progressive Web App (PWA). Once installed, articles you have opened remain readable offline, and archive, favorite and reading-progress changes made offline sync automatically when you reconnect.

### HTTPS for phone access

Browsers only register service workers and offer app installation over HTTPS (or `http://localhost` on the same machine). To reach your self-hosted instance from a phone:

- **Tailscale (personal use, no public domain required):** install [Tailscale](https://tailscale.com) on the machine running Lectern and on your phone, then expose Lectern privately over HTTPS:
  ```sh
  tailscale serve --bg http://127.0.0.1:5080
  ```
  Open the `https://<machine>.<tailnet>.ts.net` address shown by `tailscale serve status` on your phone.
- **Reverse proxy (own domain):** put Caddy, Nginx or Traefik in front of Lectern with TLS and forward traffic to the API port.

### Installing the app

- **Android (Chrome / Edge):** open your Lectern URL, sign in (tick **Keep me signed in on this device** so the session persists when the app closes), and tap **Install app** (or the browser menu's **Add to Home screen / Install app**). Once installed, **Lectern** appears in Android's system **Share** sheet so you can share any link directly from another app.
- **Desktop (Chrome / Edge):** click **Install app** in the sidebar or the install icon in the address bar.
- **iPhone / iPad (Safari):** open your Lectern URL in Safari, tap **Share → Add to Home Screen**.

### Saving links on iPhone (iOS Shortcut)

Safari on iOS does not support the Web Share Target API, so use an Apple Shortcut with a personal API token:

1. Create an API token in Lectern (`POST /api/tokens`) and copy the `lec_...` value.
2. Open the **Shortcuts** app on your iPhone and create a new shortcut named **Save to Lectern**.
3. Open the shortcut's details (**i**) and enable **Show in Share Sheet**. Tap **Receive** at the top of the editor and choose **URLs** and **Safari web pages** only.
4. Add action **Get Contents of URL**:
   - **URL:** `https://<your-lectern-host>/api/articles`
   - **Method:** `POST`
   - **Headers:** `Authorization` = `Bearer <your-api-token>`
   - **Request Body:** `JSON` → add Text field `url` set to **Shortcut Input**
5. Add action **Show Notification** with text `Saved to Lectern`.

You can now tap **Share → Save to Lectern** from Safari or any iOS app.

## License

[GNU AGPL-3.0](LICENSE). If you run a modified version as a service for others, you must share your changes.
