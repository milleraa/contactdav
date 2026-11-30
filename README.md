# ContactDav

Self-hosted contacts server with a web UI, **CardDAV/CalDAV** sync for Android ([DAVx⁵](https://www.davx5.com/)) and KDE (KOrganizer/KAddressBook via Akonadi), and an automatically derived calendar of contact dates (birthdays, anniversaries, custom dates).

Single .NET 10 process serves the JSON API, the DAV endpoints and the built React bundle — no separate nginx, no external database (SQLite).

## Features

- **CardDAV address book** at `/dav/contacts/` with full two-way sync; edits from the phone and from the web UI are merged surgically (unknown properties, photos and notes round-trip untouched)
- **Derived read-only calendar** at `/dav/events/`: every contact date becomes an all-day `VEVENT` with `RRULE:FREQ=YEARLY`; stable UIDs mean moving a date updates the same event on every client
  - sources: `BDAY`, `ANNIVERSARY`, Apple-style `X-ABDATE`+`X-ABLABEL` pairs
  - dates without a year are stored as `--MMDD` and repeat every year with no age shown
  - Feb 29 events occur in leap years only
- **Web UI** (React + MUI): contact list with search, contact editor with phones/emails/dates/photo, upcoming-dates screen, app-token management
  - light / dark / system theme (persisted per browser), responsive layout for desktop and mobile
  - **Russian and English UI** with an in-app language selector; the default comes from the server config and also applies to DAV collection names, event summaries and API error messages (one language per deployment, by design — see [FAQ](#faq))
- **Auth**
  - browser: OpenID Connect (any compliant provider — PocketId, Authelia, Keycloak, …) or Basic
  - DAV clients: named **app tokens** created/revoked in the UI (DAV clients cannot do browser OIDC flows); DAVx⁵ OSE has no generic OIDC login, KOrganizer has none at all — this is why tokens exist
- **Lost-update protection** for CardDAV updates and web editor saves and deletes. The web editor sends `If-Match` and keeps the draft on a `412` conflict.
- One container behind Traefik with Let's Encrypt

## Quick start

GitHub Actions runs the backend, frontend and browser tests before building the
Linux amd64 container. Pushes to `main` publish `ghcr.io/milleraa/contactdav:latest`
and `sha-<commit>` tags. A tag such as `v1.2.3` also publishes `:1.2.3`.
Pull requests build the image without publishing it. Published images are listed
on the [GHCR package page](https://github.com/milleraa/contactdav/pkgs/container/contactdav).

```bash
git clone https://github.com/milleraa/contactdav.git
cd contactdav

export DOMAIN=dav.example.com        # your domain
export ACME_EMAIL=you@example.com
# first login: the admin pair (or OIDC, see below) — production stays closed without them
export CONTACTDAV_BASIC_USER=admin CONTACTDAV_BASIC_PASSWORD='change-me'

docker compose up -d --build         # traefik + contactdav, TLS via Let's Encrypt
```

Open `https://dav.example.com`, sign in with the Basic credentials, then create an app token on the **Tokens** page («Токены» in the RU UI) and configure your devices. (Prefer OIDC for the browser login? Skip the Basic pair and set `OIDC_AUTHORITY` — see below; the first token is then created from the OIDC session.)

<details>
<summary>Deploying behind an existing Traefik instance</summary>

Remove the `traefik` service from `docker-compose.yml`, attach `contactdav` to your traefik network and keep the labels (adjust router/service names to your setup). Point `Oidc__*` / `Auth__*` environment variables at your identity provider as described below.

</details>

### Trying OIDC in containers (Authelia)

```bash
export DOMAIN=dav.example.com ACME_EMAIL=you@example.com
OIDC_AUTHORITY=https://auth.$DOMAIN OIDC_CLIENT_SECRET=contactdav-demo-secret \
  docker compose --profile oidc-test up -d --build
```

Starts Authelia at `https://auth.$DOMAIN` (login `demo`, password `contactdav-demo`) and wires the web UI to it. Requires a domain resolving to your host (Let's Encrypt HTTP challenge).

### Production OIDC (PocketId or any provider)

Create a confidential OIDC client:

- Redirect URI: `https://dav.example.com/signin-oidc`
- Scopes: `openid`, `profile`
- Authorization code flow (PKCE)
- Token endpoint authentication: `client_secret_post`

Each OIDC account has its own address book, derived calendar and app passwords. Identity is the validated issuer and subject, so changing a display name does not change the address book. DAV URLs stay the same for everyone: the app password selects the account. Different users can both name a device `phone`.

**Upgrading a single-user installation:** existing contacts and app passwords stay together under the local account. Existing DAV devices keep working. Use the configured Basic account to manage this data; an OIDC login starts with an empty book, even if its display name matches the Basic username. The old database has no ownership information from which to assign records to OIDC users.

## Configuration

Environment variables (double underscore maps to the `:` config key):

| Env | Value |
|---|---|
| `Ui__DefaultLocale` | `ru` (default) or `en` — default UI language; also the language of DAV collection names, generated event summaries and API error messages |
| `Auth__Username` / `Auth__Password` | static Basic (bootstrap admin); tokens from the UI are preferred |
| `Oidc__Authority` / `Oidc__ClientId` / `Oidc__ClientSecret` | OIDC for the browser UI |
| `Database__Path` | SQLite file (default `data/contactdav.db`; volume `/app/data` in the container) |

## Configuring sync clients

**DAVx⁵ (Android).** Add account → login by URL → `https://dav.example.com/dav/`. Authentication: Basic with an app token (**username = token name, password = token secret**). Both collections (contacts + contact dates) are discovered automatically. Edit dates in the contact card — the calendar is derived and read-only.

> Tip: disable Android's built-in "contact birthdays" calendar to avoid duplicated events.

**KDE (KOrganizer / KAddressBook).** Akonadi → add CardDAV/CalDAV resource → `https://dav.example.com/dav/contacts/` (or `/dav/events/`), Basic auth with a token. KDAV/Akonadi has no OAuth support, so app tokens are the intended path.

Discovery is served directly from `/.well-known/carddav|caldav` (a `PROPFIND` there answers `current-user-principal` without redirects, because HTTP stacks rewrite methods on 3xx in incompatible ways).

## Authentication model

| Surface | Mechanism |
|---|---|
| Web UI + `/api` | OIDC session cookie **or** Basic (token / configured password) |
| `/dav/`, `/.well-known/` | Basic only: app tokens from the UI, or `Auth:Username`/`Auth:Password` |

- A fresh install is **closed in Production**: without a configured password, OIDC or a token, `/dav` and `/api` answer `401` (the UI shell stays public so the SPA can render its login state). The anonymous "open" mode exists only in Development or with `Auth:AllowAnonymous=true`.
- Token secrets are shown **once** at creation and stored as SHA-256; `last used` is tracked per token.
- App tokens carry **data access only** — listing, minting and revoking tokens requires the owner (an OIDC session or the configured Basic admin).
- ID tokens are validated: signature via JWKS, `iss`/`aud`/`exp`, PKCE on the code flow. Behind Traefik the callback follows `X-Forwarded-Proto` (`ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, preset in the compose file).

## Screenshots

| | |
|---|---|
| ![Light theme](docs/screenshots/list-light.png) | ![Dark theme](docs/screenshots/list-dark.png) |
| *Contacts, light theme* | *Contacts, dark theme* |
| ![Dates](docs/screenshots/events-light.png) | ![Editor](docs/screenshots/edit-light.png) |
| *Upcoming contact dates* | *Contact editor with dates* |

## Development

Prerequisites: .NET 10 SDK, Node.js 26 LTS.

```bash
# frontend (React + MUI + vitest)
npm --prefix web ci
npm --prefix web run test          # unit tests
npm --prefix web run build         # -> web/dist (copied into wwwroot on dotnet build)

# backend
dotnet test tests/ContactDav.Tests # unit + integration (vCard, DAV protocol, auth, OIDC code flow)
dotnet run --project src/ContactDav.Server

# e2e user scenarios (Playwright, real stack: built bundle served by the backend)
cd e2e && npm ci
npx playwright install chromium
npx playwright test
```

For frontend development with hot reload: `npm --prefix web run dev` (proxies `/api` and `/auth` to `http://localhost:5099`).

### How the test suites are organized

- `tests/` — xUnit, TDD-driven: vCard core (unfolding, escaping, folding ≤75 octets, surgical edits), date extraction & VEVENT generation, SQLite store, full DAV surface over `WebApplicationFactory` (discovery, `PROPFIND`/`REPORT`, conditional `PUT`), app tokens, and a complete OIDC authorization-code flow against an in-process IdP with real RS256 signatures
- `web/` — vitest for formatters, API client and pages
- `e2e/` — Playwright user scenarios (create → calendar, search, edit, delete) plus theme/responsive checks

## Repository layout

```
src/ContactDav.Server   backend: VCard, Dates, Storage, Dav, Api, Auth
tests/ContactDav.Tests  xUnit suite
web/                    React + MUI SPA
e2e/                    Playwright scenarios
deploy/authelia         config for the containerized OIDC test profile
```

## Operations notes

- **Backup:** stop ContactDav and copy the whole data directory (volume `/app/data`), including `contactdav.db` and the sibling `contactdav.db.accounts/` directory of per-user SQLite databases. Preserve the `contactdav-keys` volume to keep browser sessions valid across container replacements.
- Date-without-year events use year 1904 internally (leap-year compatible) — clients show them on the exact month/day.
- The derived calendar is read-only by design: dates are edited through the vCard, so there is exactly one source of truth and no sync conflicts between contact and calendar data.
- Deploy behind TLS (Traefik terminates it here); Basic auth without TLS is not for the internet.

## FAQ

**Why is the calendar read-only?** To keep one source of truth. Editing a date in the contact card propagates to every client through the same sync; a writable calendar would create two competing representations of the same date.

**Why app tokens instead of OIDC for DAV?** CalDAV/CardDAV clients are not browsers. DAVx⁵'s generic OIDC login is a paid-only feature, and KOrganizer has no OAuth at all. Tokens give DAV clients a revocable, per-device credential without exposing your IdP password to them.

**Why is the server language a single setting, not per-user?** Generated ICS event summaries are seen by *every* client and are cached by UID+ETag: switching languages per request would rewrite all events and force constant resyncs. The web UI language is a per-browser preference on top of the server default.
