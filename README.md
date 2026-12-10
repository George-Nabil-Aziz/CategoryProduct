# CategoryProduct

[![CI](https://github.com/George-Nabil-Aziz/CategoryProduct/actions/workflows/ci.yml/badge.svg)](https://github.com/George-Nabil-Aziz/CategoryProduct/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![SQL Server 2022](https://img.shields.io/badge/SQL%20Server-2022-CC2927)
![Docker](https://img.shields.io/badge/Docker-compose-2496ED)

A small e-commerce system built with **ASP.NET Core 10**: a REST **API** with JWT authentication and a server-rendered **MVC** storefront and admin area that talks to it. It covers the whole path from catalog to checkout: categories and products with images, inventory with a stock-movement history, cart, orders, a payment flow with refunds, email notifications, password management and an admin dashboard.

The project was built feature by feature with [GitHub Spec Kit](https://github.com/github/spec-kit) (spec → plan → tasks → implementation). Every feature has its own folder under [`specs/`](specs/), and every change is verified by about 1,000 automated tests in CI. Those tests run at four levels: unit, integration, real SQL Server, and real browser.

---

## Contents

- [Features](#features)
- [Architecture](#architecture)
- [Tech stack](#tech-stack)
- [Quick start (Docker)](#quick-start-docker)
- [Running locally without Docker](#running-locally-without-docker)
- [Configuration](#configuration)
- [API overview](#api-overview)
- [Testing](#testing)
- [Continuous integration](#continuous-integration)
- [Project structure](#project-structure)
- [How the project is developed](#how-the-project-is-developed)
- [Security notes](#security-notes)
- [Known limitations](#known-limitations)

---

## Features

**Catalog**
- Categories and products with search, filtering, sorting and paging.
- Product images: upload, replace and delete, with type and size checks. The MVC app serves images through its own proxy, so the browser never sees the API address.

**Accounts and security**
- Registration, login and logout, with roles `User` and `Admin`.
- JWT access tokens plus rotating refresh tokens:
  - **Reuse detection:** a refresh token used a second time is detected, with a short grace window for concurrent requests.
  - **Cleanup:** a background worker removes expired tokens.
- Change password, plus "forgot password" with a single-use reset link sent by email.
- Rate limiting on login, register, refresh, logout, profile, password and payment endpoints.
- The first Admin is created from configuration; no default credentials are seeded.

**Inventory**
- Every stock change is a recorded movement: restock, adjustment, damage, return, sale or cancellation, each with the user who made it.
- A configurable low-stock threshold, with alerts in the admin pages and by email.

**Shopping**
- Cart with stock checks, checkout that deducts stock atomically, and order history.
- Admin order management with status transitions: Pending → Confirmed, or Cancelled.
- **Payments** through a provider abstraction, with a built-in fake gateway:
  - idempotent charges
  - payment history per order
  - an automatic refund when a paid order is cancelled

**Notifications**
- Order, payment, low-stock and password-reset emails.
- Emails are sent by a background queue, and the sender is pluggable: a pickup folder (`.eml` files) or SMTP.

**Admin dashboard**
- KPI cards:
  - orders by status
  - revenue and refunds
  - average order value
  - new users
  - low-stock count
- Top products and day-by-day charts drawn as inline SVG, with no JavaScript chart library.
- One aggregated API call, computed with SQL-translatable queries and a short cache.

**Operations**
- `/health` endpoint, which includes a database check.
- Structured logging with Serilog, and global error handling that returns `ProblemDetails`.
- The full stack runs with Docker Compose, and the database is migrated on startup.

---

## Architecture

```mermaid
flowchart LR
    Browser((Browser)) -->|HTML, cookies| MVC["CategoryProduct.MVC<br/>ASP.NET Core MVC"]
    MVC -->|HTTP + JWT bearer<br/>auto refresh| API["CategoryProduct.API<br/>ASP.NET Core Web API"]
    API -->|EF Core| DB[(SQL Server)]
    API --> Images[/Product images volume/]
    API --> Outbox[/Email outbox or SMTP/]
    API --> Gateway{{Payment gateway<br/>Fake provider}}
```

- **The API is the only component that touches the database.** The MVC app has no database access: it calls the API through a typed `HttpClient`, the `CategoryProductApiClient`.
- **The MVC app keeps the user's tokens in an encrypted authentication cookie.** A delegating handler, `TokenRefreshHandler`, refreshes the access token shortly before it expires. When the API answers 401, it refreshes and retries once.
- **The two apps share no code.** Each keeps its own models and DTOs, so either one can change without forcing a change in the other.

---

## Tech stack

| Area | Technology |
|---|---|
| Runtime | .NET 10, ASP.NET Core 10 |
| Data | Entity Framework Core 10 (code-first migrations), SQL Server 2022 |
| Auth | JWT bearer (API), cookie authentication (MVC), refresh tokens |
| UI | Razor views, Bootstrap 5, jQuery Validation (unobtrusive) |
| Logging | Serilog |
| API docs | Swagger / Swashbuckle (Development environment) |
| Tests | xUnit, `WebApplicationFactory` / `TestServer`, EF Core InMemory, SQL Server, Playwright for .NET |
| Delivery | Docker, Docker Compose, GitHub Actions |

---

## Quick start (Docker)

The fastest way to run everything (SQL Server, API and MVC) is Docker Compose.

**1. Create your `.env` file** from the template, and replace every `CHANGE_ME` value:

```bash
cp .env.example .env
```

| Variable | Required | Notes |
|---|---|---|
| `SA_PASSWORD` | yes | SQL Server SA password (strong; avoid `; = $`, quotes and spaces) |
| `JWT_KEY` | yes | Random string of at least 32 characters |
| `BOOTSTRAP_ADMIN_USERNAME` / `BOOTSTRAP_ADMIN_PASSWORD` | first run | Creates the first Admin when none exists. Remove them afterwards. |

**2. Start the stack:**

```bash
docker compose up -d --build
```

**3. Open the apps:**

| Service | URL |
|---|---|
| MVC storefront and admin | http://localhost:5256 |
| API | http://localhost:5028 |
| API health | http://localhost:5028/health |

The API applies all migrations on startup. Sign in with the bootstrap Admin to reach the Dashboard, Users, Inventory and Manage Orders pages.

**4. Stop the stack:**

```bash
docker compose down        # keep data
docker compose down -v     # also delete the database, images and email volumes
```

> **Paying for an order:** the fake gateway accepts any well-formed token, for example `tok_visa`. These tokens simulate failures:
>
> | Token | Result |
> |---|---|
> | `tok_decline` | card declined |
> | `tok_insufficient_funds` | insufficient funds |
> | `tok_error` | provider error |
> | `tok_refund_fail` | the charge works, but its refund fails |
>
> No real money moves.

---

## Running locally without Docker

**Prerequisites:**
- .NET 10 SDK
- SQL Server: LocalDB or any instance

**Steps:**

1. **Configure the API** with user secrets, so nothing is committed:
   ```bash
   cd CategoryProduct.API
   dotnet user-secrets set "Jwt:Key" "<random string of 32+ characters>"
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=(localdb)\\MSSQLLocalDB;Database=CategoryProductDB;Trusted_Connection=True;TrustServerCertificate=True"
   dotnet user-secrets set "Bootstrap:AdminUserName" "<admin name>"
   dotnet user-secrets set "Bootstrap:AdminPassword" "<strong password>"
   ```
2. **Create the database:**
   ```bash
   dotnet ef database update --project CategoryProduct.API
   ```
3. **Run both apps**, each in its own terminal:
   ```bash
   dotnet run --project CategoryProduct.API
   dotnet run --project CategoryProduct.MVC
   ```
   The MVC app reads the API address from `Api:BaseUrl` in its `appsettings`. In the Development environment, Swagger UI is available on the API at `/swagger`.

---

## Configuration

Settings use the standard ASP.NET Core sources: `appsettings.json`, environment variables (`Section__Key`) and user secrets. The main sections are:

| Section | Purpose | Examples |
|---|---|---|
| `Jwt` | Token signing and lifetime | `Key`, `ExpiryMinutes` |
| `ConnectionStrings` | Database | `DefaultConnection` |
| `Database` | Startup behavior | `MigrateOnStartup` |
| `Bootstrap` | First Admin | `AdminUserName`, `AdminPassword` |
| `RateLimiting` | Per-policy permits per minute | `LoginPermitLimit`, `PaymentsPermitLimit`, ... |
| `Inventory` | Stock alerts | `LowStockThreshold` |
| `ProductImages` | Image storage | `StoragePath` |
| `Email` | Notifications | `Enabled`, `Provider` (`Pickup` / `Smtp`), `From`, `Smtp:*` |
| `PasswordReset` | Reset links | `TokenMinutes` |
| `App` | Public MVC address used in emails | `PublicMvcBaseUrl` |
| `Payments` | Payment provider | `Provider` (`Fake`), `Currency` |
| `Dashboard` | Dashboard limits and cache | `DefaultRangeDays`, `MaxRangeDays`, `CacheSeconds`, ... |

See [`.env.example`](.env.example) for every variable that Docker Compose passes through.

---

## API overview

All routes are under `/api`. Responses use standard status codes, and validation errors use `ValidationProblemDetails`. List endpoints are paged with `page` and `pageSize`.

| Area | Endpoints | Access |
|---|---|---|
| Account | `POST account/register`, `login`, `refresh`, `logout`, `forgot-password`, `reset-password` | Anonymous (rate limited) |
| | `GET account/me`, `PUT account/email`, `POST account/change-password` | Signed in |
| Categories | `GET category`, `GET category/{id}`, `GET category/{id}/products` | Anonymous |
| | `POST`, `PUT`, `DELETE category/...` | Admin |
| Products | `GET product`, `GET product/{id}`, `GET product/{id}/image` | Anonymous |
| | `POST`, `PUT`, `DELETE product/...`, `POST`/`DELETE product/{id}/image`, `GET product/low-stock`, `GET`/`POST product/{id}/stock-movements` | Admin |
| Cart | `GET cart`, `POST cart/items`, `PUT`/`DELETE cart/items/{productId}`, `DELETE cart` | Signed in |
| Orders | `POST orders` (checkout), `GET orders`, `GET orders/{id}`, `POST orders/{id}/pay`, `GET orders/{id}/payments`, `POST orders/{id}/cancel` | Signed in (own orders) |
| | `GET orders/all`, `PUT orders/{id}/status` | Admin |
| Users | `GET users`, `PUT users/{id}/role` | Admin |
| Dashboard | `GET dashboard/summary?from=&to=&top=` | Admin |
| Health | `GET /health` | Anonymous |

The full request and response contracts are in each feature's `specs/<feature>/contracts/` folder.

---

## Testing

| Project | What it covers | Needs |
|---|---|---|
| `CategoryProduct.API.Tests` | API endpoints end to end, through `WebApplicationFactory` with the EF Core InMemory provider. Covers auth, refresh edge cases, rate limits, inventory, cart and orders, payments and idempotency, emails, the dashboard and background workers (with a fake `TimeProvider`). | Nothing |
| `CategoryProduct.MVC.Tests` | The real MVC app against a fake API: every page, redirects, session expiry and token refresh, error pages, and the exact requests sent to the API. | Nothing |
| `CategoryProduct.API.SqlServerTests` | Behavior that only a real database shows: migrations, unique and filtered indexes, concurrency, query translation. | SQL Server (`SQLSERVER_TEST_CONNECTION`) |
| `CategoryProduct.E2ETests` | 16 Playwright tests in a real Chromium browser against the full Docker stack: JavaScript validation, cookies, checkout, payment, refund, dashboard. | Running stack (`E2E_BASE_URL`) |

**Fast suite** (API and MVC tests; no database, Docker or network needed):

```bash
dotnet test CategoryProduct.slnx
```

**SQL Server tests:**

```bash
# PowerShell; with bash use: export SQLSERVER_TEST_CONNECTION="..."
$env:SQLSERVER_TEST_CONNECTION = "Server=(localdb)\MSSQLLocalDB;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test CategoryProduct.API.SqlServerTests
```

**Browser tests:** start the stack first, then:

```bash
dotnet build CategoryProduct.E2ETests
pwsh CategoryProduct.E2ETests/bin/Debug/net10.0/playwright.ps1 install chromium
# set E2E_BASE_URL=http://localhost:5256, E2E_ADMIN_USERNAME and E2E_ADMIN_PASSWORD (the bootstrap Admin)
dotnet test CategoryProduct.E2ETests
```

The E2E and SQL Server projects are deliberately left out of `CategoryProduct.slnx`. That way `dotnet test CategoryProduct.slnx` stays fast and runs anywhere. Without their environment variables, those two projects skip their tests with a clear message.

---

## Continuous integration

[`.github/workflows/ci.yml`](.github/workflows/ci.yml) runs on every push and pull request:

| Job | What it proves |
|---|---|
| `build-test` | The solution builds and the API and MVC test suites pass |
| `docker-build` | Both Docker images build |
| `sqlserver-tests` | The SQL Server tests pass against a SQL Server 2022 service container |
| `compose-smoke` | The full stack starts with throwaway random secrets, `/health` reports Healthy, and the MVC home page loads |
| `e2e` | The 16 browser tests pass against the full stack. On failure, screenshots and Playwright traces are uploaded as artifacts. |

Secrets in CI are generated per run, masked in the logs, and never committed.

---

## Project structure

```
CategoryProduct.API/                 REST API: controllers, services, EF Core model, migrations
CategoryProduct.MVC/                 MVC app: controllers, Razor views, typed API client, token refresh
CategoryProduct.API.Tests/           API integration tests (InMemory)
CategoryProduct.MVC.Tests/           MVC tests against a fake API
CategoryProduct.API.SqlServerTests/  Tests against a real SQL Server
CategoryProduct.E2ETests/            Playwright browser tests
specs/                               One folder per feature (001-028): spec, plan, tasks, contracts
.specify/                            Spec Kit templates and the project constitution
docker-compose.yml                   API + MVC + SQL Server
docker-compose.e2e.yml               Overrides used only by the e2e CI job
.github/workflows/ci.yml             CI pipeline
```

---

## How the project is developed

The project uses **Spec-Driven Development** with GitHub Spec Kit. Every feature goes through the same steps:

1. **`spec.md`:** what the feature does and why. User stories, acceptance scenarios, functional requirements and assumptions.
2. **`plan.md`, `research.md`, `data-model.md`, `contracts/`:** how it will be built, checked against the [constitution](.specify/memory/constitution.md).
3. **`tasks.md`:** ordered, testable tasks, written tests-first.
4. **Implementation:** done task by task, and followed by a CI run.
5. **"Known Gaps":** every spec ends with this section, which records the final facts: test counts, deviations from the plan, the CI run, and what is still open.

The constitution's core rules are:
- consistent REST design
- schema changes **only** through EF Core migrations
- simplicity (YAGNI)
- strict secret hygiene
- a clean separation between the API and the MVC app

**Feature history:**

| # | Feature | # | Feature |
|---|---|---|---|
| 001 | API DTOs | 015 | Auth hardening |
| 002 | Request validation | 016 | Docker and CI |
| 003 | JWT authentication | 017 | Product images |
| 004 | API hardening | 018 | Inventory |
| 005 | API integration tests | 019 | Cart and orders |
| 006 | MVC API client | 020 | Hardening follow-ups |
| 007 | MVC login | 021 | Test coverage |
| 008 | Role authorization | 022 | MVC bug fixes |
| 009 | API quick fixes | 023 | Security cleanup |
| 010 | Search, filter, sort | 024 | Email notifications |
| 011 | Error handling and logging | 025 | Password management |
| 012 | Health checks | 026 | Payments |
| 013 | User registration and management | 027 | Admin dashboard |
| 014 | Refresh tokens | 028 | Browser E2E tests |

---

## Security notes

- **No secrets in the repository.** Locally, use `.env` (git-ignored) or user secrets. In CI, secrets are generated per run.
- **Passwords are hashed.** Reset tokens are stored only as hashes, expire, and work once.
- **Refresh tokens rotate on every use.** A reused token is detected, and logout revokes the refresh token.
- **The MVC cookies are protected:** they are `HttpOnly` and `SameSite=Lax`, every form has an anti-forgery token, and the data-protection keys persist in a Docker volume.
- **No default users or passwords.** The first Admin comes from configuration and should be removed from it afterwards.

---

## Known limitations

These are documented in the "Known Gaps" section of each spec. The main ones:

- **Payments:** only the fake provider exists. A real provider would need client-side tokenization, webhooks, and keys taken from the environment only.
- **Email:**
  - Queued emails live in memory, so they are lost if the process restarts, and failed sends are not retried.
  - Email addresses are not verified.
- **Stuck payments:** a payment left `Pending` by a crash in the middle of a charge is not cleaned up automatically.
- **Admins can't reset passwords:** there is no Admin password reset, and an account without an email cannot recover its password by itself.
- **Dashboard:**
  - The cache is per process, so it isn't shared between instances.
  - There is no index for date-range scans on orders.
