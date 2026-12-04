# XPay Module Mapping (microservices-ready)

The architecture plan describes 24 platform modules. The backend is a **module
monorepo**: one solution (`All-TechPayment.slnx`) with 13 projects — a shared kernel and four
bounded-context modules (each `Api` → `Implementation` → `Infrastructure`). Every
module's contracts, services and models live under its own project, mapping 1:1 to a
future microservice. Because modules already compile as separate hosts and never
reference each other's internals, "moving to microservices" next version is mostly
adding transport (HTTP/events) between them — not rework.

## Bounded contexts (final categorization)

| Context   | Serves             | Project / content                                                          | Future microservice   |
|-----------|--------------------|---------------------------------------------------------------------------|-----------------------|
| `Core`    | every portal       | `AllTech.Shared`: `ApiResponse<T>`, `DomainException`, `ContentGuard`, host defaults (JWT/CORS/Swagger/health/middlewares), `ApiRoutes`, options, `BaseEntity`, `HealthService`, `AppEnvironment` | shared lib / service-host |
| `Identity`| sign-in on all     | `XPay.Identity.*`: Auth, Users, Roles/Permissions, password hashing + policy, JWT + security options, login throttle, identity seeder, `IEmailSender`/`ConsoleEmailSender` | `identity-service`    |
| `Merchant`| staff + merchant   | `XPay.Merchants.*`: merchant lifecycle, developer tooling (applications, API keys, scopes, sandbox, API usage/logs, webhooks) | `merchant-service`    |
| `Payment` | merchant API + staff config | `XPay.Payments.*`: **Payment Core** (skeleton) + provider registry (6 integration services, `IProviderAdapter`) | `payment-core-service` / `gateway-service` |
| `Admin`   | staff portal       | `XPay.Admin.*`: system configuration (`SystemSetting`), forwarder host    | `admin-service`       |
| `Ledger`  | financial core     | double-entry journal, computed balances, holds/release (not yet built)    | `ledger-service`      |
| `Settlement` | financial core  | settlement batches, payouts, reconciliation export (not yet built)        | `settlement-service`  |
| `Reconciliation` | financial core | daily match XPay vs provider records (not yet built)                   | `reconciliation-service` |
| `Notifications` | all portals    | `IEmailSender`/`ConsoleEmailSender` (in Identity); webhook **outbox** (XPay → merchant) lands in Payment | `notify-service`      |

## Current module layout

```
src/
├── Shared/AllTech.Shared/                 # shared kernel (classlib, referenced by every project)
│   └── (Api, Exceptions, Security, Health, Options, Http, Routing, Authorization,
│        Middlewares, Constants, Models, Enums, Hosting/XPayHostExtensions)
└── Modules/
    ├── Identity/                       # http://localhost:7091
    │   ├── Identity.Api/               #   Program.cs, controllers (Auth, Users, Roles, Permissions), appsettings
    │   ├── Identity.Implementation/    #   DTOs/, Interfaces/, Services/, Notifications/, Options/
    │   └── Identity.Infrastructure/    #   Models/, Enums/, DataContexts/IdentityDbContext (+ factory)
    ├── Merchant/                       # http://localhost:7092
    │   ├── Merchant.Api/               #   controllers: Merchants + Developer/ (8)
    │   ├── Merchant.Implementation/    #   Merchant + Developer: DTOs/, Interfaces/, Services/
    │   └── Merchant.Infrastructure/    #   Models/ (Merchant, Developers/), Enums/, DataContexts/MerchantDbContext
    ├── Payment/                        # http://localhost:7094
    │   ├── Payment.Api/                #   controllers: Providers/ (6 integration controllers)
    │   ├── Payment.Implementation/     #   Providers/: DTOs/, Interfaces/, Services/, ProviderAdapters/IProviderAdapter
    │   └── Payment.Infrastructure/     #   Models/Providers/, Enums/Providers/, DataContexts/PaymentDbContext
    └── Admin/                          # http://localhost:7093
        ├── Admin.Api/                  #   forwarder host, system configuration
        ├── Admin.Implementation/       #   Interfaces/, Services/ (SystemConfigService stub)
        └── Admin.Infrastructure/       #   Models/SystemSetting, DataContexts/AdminDbContext
```

Namespace roots: `AllTech.Shared.*`, `XPay.Identity.*`, `XPay.Merchants.*`, `XPay.Payments.*`,
`XPay.Admin.*`. Module roots are **plural** where a domain entity shares the name (`Merchants`, `Payments`)
so a type `Merchant`/`Payment` never collides with the namespace segment.

## Clean architecture: how money and providers actually work

### Money flow (Model A — XPay aggregates, recommended for the MVP)

XPay holds the provider credentials and keeps the ledger; merchants get paid by settlement later.

```
Customer Telebirr wallet
        │  pays 1,000 ETB (enters PIN)
        ▼
XPay's Telebirr merchant account      ← money lands HERE (XPay's credentials)
        │  XPay ledger records:
        │    merchant payable +980, XPay fee revenue +20 (2%)
        ▼
Settlement job (next day)             ← pays 980 to ABC Hotel's account
        ▼
Merchant
```

> **The ledger is the source of truth for who is owed what — never the Telebirr balance alone.**
> Model B ("direct to merchant", merchant supplies its own Telebirr credentials) is a later
> "bring your own provider account" option and needs no aggregator/Ledger/Settlement licenses.

### How providers are configured

- **Admin Portal** (staff only) manages the providers. The merchant only toggles a provider on/off.
- `provider_accounts` = one row per provider + environment (TEST/LIVE): `app_id`, `app_key`,
  `short_code`, `public_key`, `base_url`, `notify_url` (XPay's webhook address), status, min/max amount.
  Secrets stored encrypted (KMS/vault), never plaintext. Credentials come from `ProviderCredentials` controller.
- `merchant_providers` = per merchant: `merchant_id`, `provider`, `enabled`, `fee_rule_id`.

### The adapter pattern (Payment Context)

The **Payments Core must never contain Telebirr-specific code**. Each provider is an adapter
behind one interface so M-PESA / CBE Birr / cards are added by writing a new adapter:

```csharp
public interface IProviderAdapter {          // XPay.Payments.Implementation.Providers.ProviderAdapters
    Task<CreatePaymentResult> CreatePaymentAsync(CreatePaymentRequest req);
    Task<ProviderPaymentStatus> QueryPaymentAsync(string providerRef);
    Task<RefundResult> RefundAsync(RefundRequest req);
    Task<ProviderEvent> ParseWebhookAsync(string rawBody, IHeaderDictionary headers); // verify + normalize
}
// TelebirrAdapter, MpesaAdapter, ... implement it; Providers keeps an adapter registry
// { TELEBIRR: new TelebirrAdapter(cfg), ... } and the Payment Core does the routing step.
```

### Two webhooks, never confused

1. **Provider → XPay** (`notifyUrl`): async result; `ParseWebhookAsync` verifies signature/decrypts FIRST, then
   an idempotent handler maps `tradeStatus` → payment status and **writes the ledger** inside one DB transaction.
2. **XPay → merchant**: a separately signed event delivered by the Payment outbox with retries/backoff to every
   webhook endpoint the merchant registered on the portal (Merchant module), signed with that endpoint's own
   secret. See [docs/WEBHOOKS.md](../../docs/WEBHOOKS.md).

The `returnUrl` redirect is UX only — never mark a payment paid from it. Unknown-but-verified statuses are
reconciled by a job calling `QueryPaymentAsync` (webhooks can be lost) and a daily reconciliation job.

### Payment status model

```
CREATED → PENDING → SUCCESS → (REFUNDED / PARTIALLY_REFUNDED)
                 ↘ FAILED
                 ↘ EXPIRED (customer never paid)
```

Only valid forward transitions; never move backwards from `SUCCESS`. Store money as minor units
(integers) or `decimal` — never floating point.

## Module → context → future service map

| Module → context (today) | Future service |
|---|---|
| Identity, email → `XPay.Identity` | `identity-service` |
| Merchants, KYC, developer tooling → `XPay.Merchants` | `merchant-service` |
| Payments, Refunds, Routing, Providers, Adapters → `XPay.Payments` | `payment-core-service` + `gateway-service` |
| System configuration, forwards → `XPay.Admin` | `admin-service` |
| Ledger (double-entry), Fees, Balance → (future) | `ledger-service` |
| Settlement → (future) | `settlement-service` |
| Reconciliation → (future) | `reconciliation-service` |
| Webhooks (outbox XPay → merchant) → `XPay.Payments` | `notify-service` |
| Reporting, Admin Console → staff surfaces (`xpay-admin`) | read models / BFF |
| Risk/AML, Disputes, Configuration, Audit → added where built | enterprise slots |

## Build order

1. **Financial Core** — payments core, providers + adapters, idempotency, events, baseline RBAC/MFA/audit
2. **Money** — ledger, fees, refunds, balance
3. **Reliability** — webhooks, retries, reconciliation, settlement, provider health
4. **Business** — merchant onboarding/KYC, configuration, admin, reporting
5. **Enterprise** — risk/AML, disputes, advanced routing, HA/DR, key rotation

## Rules of the road

- Controllers stay thin: they map HTTP to an `IService` inside the same module and wrap results in `ApiResponse<T>`.
- A service depends only on interfaces inside its own module — `AllTech.Shared` (the kernel) is the only shared dependency.
- Modules never reference each other. Cross-module calls go through typed HTTP clients
  (`HttpClients/I<Module>ApiClient`) added to each module's `Implementation` as features land.
- `IProviderAdapter` is the seam between Payment Core and the gateways: Payment Core never imports provider types.
- Infrastructure owns EF entities and the module `DbContext`; model/enum namespaces are stable because EF migration snapshots embed them.
- Test projects mirror the layers: Unit (services + DI), Integration (controllers + DbContext), Provider (adapter contracts).
- Frontends keep a single `/api/v1` base; the dev proxy routes each path to the owning module host
  (see `XPAYFronEnd/*/proxy.conf.json`).
- Extracting a microservice later = deploy a module's host stand-alone and replace in-process calls
  with HTTP/gRPC/outbox events.