# ALL-Tech Payment — Ethiopian Multi-Provider Payment Gateway

ALL-Tech Payment gives Ethiopian merchants **one API** to accept payments from every major provider — Telebirr, M-PESA, CBE Birr, commercial banks and cards. We hide the provider complexity; the merchant just gets paid.

The platform is organised into three areas, each with its own user experience:

- **Landing Portal** (`alltech-landing`) — the public website; no login. Explains products, lists providers, hosts merchant registration links and docs pointers.
- **ALL-Tech Staff Admin Portal** (`alltech-admin`) — used only by ALL-Tech staff. Manages merchants, payment providers and their credentials, transactions, refunds, settlement, reconciliation, fees, risk & fraud, users & roles (dynamic permissions), reports, audit logs and system configuration.
- **Merchant Portal** (`alltech-merchant`) — a merchant's business and their staff. Roles (Owner, Finance, Operations, Developer) live inside this one portal: a *Developer* role sees API keys, webhooks, API logs and the sandbox, while a *Finance* role sees transactions, refunds, settlement and reports.

`alltech-checkout` (hosted payment page, `:7074`) is planned.

```
ASP.NET Core 9  ·  Angular 20  ·  PostgreSQL 18  ·  xUnit
```

---

## Repository layout

```
ALLTECH-PAYGETWAY/
├── ALLTECHBackEnd/               # .NET 9 solution — module monorepo (13 projects + 3 test projects)
│   ├── All-TechPayment.slnx      # 16 projects in one solution
│   ├── docs/ModuleMapping.md     # 24-module inventory mapped onto the current projects
│   ├── src/
│   │   ├── Shared/AllTech.Shared/      # shared kernel: ApiResponse<T>, DomainException, ContentGuard,
│   │   │                               #   host defaults (JWT/CORS/Swagger/rate limiting/headers/health),
│   │   │                               #   routing, options, BaseEntity, HealthService, AppEnvironment,
│   │   │                               #   ICurrentPermissionProvider + RequiresPermissionAttribute
│   │   └── Modules/                    # one 3-project module (Api + Implementation + Infrastructure) per context
│   │       ├── Identity/   Identity.Api   → http://localhost:7091
│   │       ├── Merchant/   Merchant.Api   → http://localhost:7092
│   │       ├── Admin/      Admin.Api      → http://localhost:7093
│   │       └── Payment/    Payment.Api    → http://localhost:7094
│   └── tests/
│       ├── AllTech.Tests.Unit/         # xUnit + Moq (password policy, hashing, throttling, permissions, phone rules, security headers)
│       ├── AllTech.Tests.Integration/  # real PostgreSQL tests (set ALLTECH_TEST_POSTGRES)
│       └── AllTech.Tests.Provider/     # Provider contract tests (planned)
├── ALLTECHFronEnd/               # Angular 20 applications
│   ├── alltech-landing/          # Public marketing landing page  → http://localhost:7070
│   ├── alltech-admin/            # ALL-Tech staff admin portal    → http://localhost:7071
│   ├── alltech-merchant/         # Merchant portal (dev = a role) → http://localhost:7073
│   └── alltech-checkout/         # Hosted checkout page           → http://localhost:7074
├── docker-compose.yml            # PostgreSQL for local development
├── .env.example
└── README.md
```

Modules never reference each other's internals; `AllTech.Shared` is the only shared dependency.

---

## Brand palette

| Color       | HEX       | Usage                             |
|-------------|-----------|-----------------------------------|
| Navy Blue   | `#082054` | Primary text, sidebar, dark bands |
| Teal / Cyan | `#009FB5` | Primary accent, buttons, links    |

CSS tokens live in each app's `src/styles.scss` under `--alltech-*`. Logo asset: `public/alltech-logo.svg`.

---

## Getting started

### 1. PostgreSQL

**Option A — local container:**

```bash
docker compose up -d postgres
```

**Option B — existing local server (this project default):**

Each module reads the connection string from `ConnectionStrings:AllTechPostgres`.

Local development defaults (already set in `appsettings.Development.json`):

```
Host=localhost;Port=5432;Database=alltechpayment;Username=postgres;Password=P@ssw0rd
```

### 2. Configuration — create your appsettings files

> **Important:** `appsettings*.json` and `.env` are **git-ignored** — real connection strings, JWT secrets and passwords must never be committed. Each module ships an `*.example` template to copy and fill in.

For each API project in `ALLTECHBackEnd/src/Modules/<Module>/<Module>.Api/`:

```bash
copy appsettings.json.example             appsettings.json
copy appsettings.Development.json.example appsettings.Development.json
```

**Production tokens to replace:**

| Token | Replace with |
|-------|--------------|
| `ConnectionStrings:AllTechPostgres` | Your PostgreSQL connection string |
| `Jwt:TokenSecret` | Random secret >= 32 chars |
| `Identity:BootstrapAdminPassword` | A strong bootstrap password |
| `Cors:AllowedOrigins` | Your public admin/portal hostnames |
| `Security:PublicBaseUrl` | Public base URL of the admin portal |
| `AllowedHosts` | Host you will be reached on |

**Environment variables** can override every setting, e.g. `ConnectionStrings__AllTechPostgres`, `Jwt__TokenSecret`, `Identity__BootstrapAdminPassword`.

### 3. Backend (ALLTECHBackEnd)

```bash
cd ALLTECHBackEnd
dotnet restore
dotnet build All-TechPayment.slnx
```

Run each module as its own host:

```bash
dotnet run --project src/Modules/Identity/Identity.Api   # http://localhost:7091
dotnet run --project src/Modules/Merchant/Merchant.Api   # http://localhost:7092
dotnet run --project src/Modules/Admin/Admin.Api         # http://localhost:7093
dotnet run --project src/Modules/Payment/Payment.Api     # http://localhost:7094
```

Every host exposes:

| Endpoint       | Purpose                                      |
|----------------|----------------------------------------------|
| `/swagger`     | OpenAPI UI                                   |
| `/health`      | Readiness / PostgreSQL health check          |
| `/api/v1/ping` | Service fingerprint                          |

### 4. Database migrations (EF Core)

Apply migrations in this order — **Payment first** (Merchant has a FK into `payment."ProviderIntegrations"`):

```bash
cd ALLTECHBackEnd

dotnet ef database update --project src/Modules/Payment/Payment.Infrastructure   --startup-project src/Modules/Payment/Payment.Api
dotnet ef database update --project src/Modules/Identity/Identity.Infrastructure --startup-project src/Modules/Identity/Identity.Api
dotnet ef database update --project src/Modules/Merchant/Merchant.Infrastructure --startup-project src/Modules/Merchant/Merchant.Api
dotnet ef database update --project src/Modules/Admin/Admin.Infrastructure       --startup-project src/Modules/Admin/Admin.Api
```

Each module owns its PostgreSQL schema (`identity`, `merchant`, `payment`, `admin`) and its own migration history table (`__AllTechMigrations`).

**Current state (local database: `alltechpayment`):**

| Schema     | Tables | Migrations |
|------------|--------|------------|
| `identity` | 9      | 8          |
| `merchant` | 29     | 13         |
| `payment`  | 43     | 15         |
| `admin`    | 20     | 12         |

### 5. Frontend (ALLTECHFronEnd)

Each Angular app is independent:

```bash
cd ALLTECHFronEnd/alltech-landing  && npm install && npm start  # http://localhost:7070
cd ALLTECHFronEnd/alltech-admin    && npm install && npm start  # http://localhost:7071
cd ALLTECHFronEnd/alltech-merchant && npm install && npm start  # http://localhost:7073
```

The dev servers proxy `/api/*` to the right backend module via `proxy.conf.json`.

---

## Authentication & bootstrap admin

- Every account logs in with its **phone number** as the username; e-mail is optional.
  `+251913040250` and `0913040250` resolve to the same account (normalized to `251913040250`).
- The first-run **Super Admin** is seeded on Identity API startup:
  - Phone: `+251913040250`
  - E-mail: `admin@alltech.et`
  - Password: `P@ssw0rd`
- Outside Development the account is seeded `MustChangePassword = true` — the first login forces a real (>= 10 character) password.
- Override via `Identity:BootstrapAdminPhone`, `Identity:BootstrapAdminEmail`, `Identity:BootstrapAdminPassword`.
- Staff accounts are provisioned by an admin from inside the admin portal (Users screen).

---

## Security

- **Login throttling** — per-phone and per-IP sliding window (default 5 failures / 15 min). Generic `401 auth.invalid_credentials` on every failure; `429 auth.rate_limited` when throttled.
- **Rate limiting** — global 300 req/min per IP; sensitive endpoints (login, forgot/reset/change password) limited to 10 req/min per IP.
- **Password management** — PBKDF2-SHA256, 100k iterations, per-user salt, constant-time verification, reuse blocked.
- **Dynamic authorization** — `RequiresPermissionAttribute` backed by a cached, versioned `ICurrentPermissionProvider`; no role-name string checks in business logic.
- **JWT hardening** — only `HS256` accepted, inbound claim map disabled, 30s clock skew, `RequireHttpsMetadata` outside Development.
- **HTTP hardening** — security response headers (nosniff, X-Frame-Options DENY, no-referrer, CORP, CSP, Permissions-Policy, Server header stripped); HSTS + HTTP→HTTPS outside Development.
- **Host filtering** — `AllowedHosts` pins expected hostnames; origin validation rejects unexpected `Origin` headers (403).
- **Privilege escalation** — only a Super Admin can manage other Super Admin accounts.
- **Error handling** — `GlobalExceptionHandler` never exposes internals outside Development.
- **Secrets** — all credentials via environment variables or appsettings (git-ignored). No credentials committed.

**Production checklist:** terminate TLS at the ingress, inject CSP + HSTS, pin `AllowedHosts`, set a real `Jwt__TokenSecret` (>= 32 chars), replace `ConsoleEmailSender` with SMTP, change the bootstrap admin password.

---

## Module build order

1. **Financial Core** — payment intent/attempt, state machine, provider interface, first adapter, idempotency, events, baseline RBAC/MFA/audit
2. **Money** — double-entry ledger, fees, refunds, balance
3. **Reliability** — webhooks, retries, reconciliation, settlement, provider health
4. **Business** — merchant onboarding/KYC, configuration with maker-checker, admin, reporting
5. **Enterprise** — risk/AML, disputes, advanced routing, HA/DR, key rotation

---

## Tests

```bash
cd ALLTECHBackEnd
dotnet test tests/AllTech.Tests.Unit/AllTech.Tests.Unit.csproj
```

Unit coverage: password hashing/verification, password policy, login throttling, dynamic permission logic, phone-number normalization, security-header middleware.

PostgreSQL integration tests live in `AllTech.Tests.Integration` and require `ALLTECH_TEST_POSTGRES` to point at a disposable database.

---

## Compliance notice

Provider behaviour, fees, limits and NBE requirements described across the docs are illustrative. Confirm against official provider documentation, signed agreements and current NBE directives before production use.

---

© 2026 ALL-Tech Payment Gateway. All rights reserved.
