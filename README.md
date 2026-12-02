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

## License

[GNU AGPL-3.0](LICENSE). If you run a modified version as a service for others, you must share your changes.
