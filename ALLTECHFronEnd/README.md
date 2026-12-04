# XPay Frontend (Angular)

Three independent Angular 20 workspaces and one checkout workspace using SCSS and the XPay brand tokens (`--xpay-*`).

| App            | Purpose                                          | Dev URL    | Status      |
|----------------|--------------------------------------------------|------------|-------------|
| `alltech-landing` | Public marketing landing page (no login)         | `:7070`    | Implemented |
| `alltech-admin`   | XPay staff admin portal (merchants, providers, settlement) | `:7071` | Implemented |
| `alltech-merchant`| Merchant portal (Developer is a role inside it)  | `:7073`    | Implemented |
| `alltech-checkout`| Hosted payment page (`checkout.xpay.et`)         | `:7074`    | Implemented |

The platform has three user-facing areas: **Landing** (public marketing), **Admin Portal** (XPay staff
only, includes provider management and risk & fraud) and **Merchant Portal** (merchants; an Owner,
Finance, Operations or Developer role controls which screens a user sees). There is no separate
developer portal — developer tooling (API keys, webhooks, API logs, sandbox) lives inside the Merchant
Portal under its Developer section.

The landing "Developers" menu item, developer CTA and footer Developers links point to the merchant
portal (`http://localhost:7073`).

## Merchant app — structure

```
src/app/
├── core/                    # singleton plumbing
│   ├── services/api.service.ts        # typed HttpClient wrapper (/api/v1)
│   ├── services/auth.service.ts       # merchant session (xpay_merchant_session) + demo fallback
│   ├── services/session-timeout.service.ts  # 15 min idle timeout
│   ├── guards/auth.guard.ts           # blocks shell until session exists
│   └── interceptors/api.interceptor.ts# JWT expiry pre-check, Accept header, error logging
├── shared/models/           # api-response.ts, identity.ts, merchant.ts
├── layout/
│   ├── sidebar/             # nav groups: Overview / Payments / Money / Account / Developer
│   └── topbar/              # search, environment badge, user
├── features/
│   ├── auth/                # login, signup (merchant application), forgot/reset password
│   ├── dashboard/           # stats, quick actions, payment-method mix, recent transactions
│   ├── transactions/        # search + status-filtered transaction table
│   ├── refunds/             # refund requests + tracking
│   ├── invoices/            # create/send invoices
│   ├── payment-links/       # shareable pay links
│   ├── settlement/          # upcoming payout + settlement history
│   ├── reports/             # report catalogue
│   ├── customers/           # payer directory
│   ├── users/               # portal users + roles (Owner / Finance / Operations / Developer)
│   ├── settings/            # payment preferences
│   ├── account/             # business-information, kyc, branches, payment-methods, fees, settlement-account
│   └── developer/           # api-keys, webhooks, api-logs, sandbox
└── app.routes.ts            # guarded shell + lazy auth module
```

## Admin app — structure

```
src/app/
├── core/                    # singleton plumbing
│   ├── services/api.service.ts        # typed HttpClient wrapper (/api/v1)
│   ├── guards/auth.guard.ts           # route guard
│   └── interceptors/api.interceptor.ts# JWT expiry pre-check, Accept header, error logging
├── shared/models/           # api-response.ts, merchant.ts
├── layout/
│   ├── sidebar/             # nav groups: Overview / Business / Platform / Integrations
│   └── topbar/              # search, environment badge, user
├── features/
│   ├── dashboard/           # stats, provider health, transactions table
│   ├── placeholder/         # shared "structure ready, feature pending" screen
│   ├── auth/                # login, signup (staff), forgot/reset password — XPay logo on all
│   ├── users/ + roles/      # staff user and role management
│   └── integrations/        # merchant-integrations, provider-integrations, provider-credentials,
│                            #   provider-endpoints, provider-capabilities, integration-health, integration-logs
└── app.routes.ts            # route registration for every admin module
```

Routes registered now: `/`, `/merchants`, `/providers`, `/payments`, `/transactions`, `/refunds`,
`/reconciliation`, `/settlement`, `/risk-fraud`, `/reports`, `/fees`, `/configuration`, `/security`,
`/audit`, `/users`, `/integrations/*` (7 pages), plus the auth shell at `/auth/*`.

## Landing app — structure

```
src/app/
├── shared/components/       # site-header, site-footer
├── features/home/           # home page (hero, providers, features, how-it-works, security, CTA)
└── app.routes.ts            # '/ → Home'
```

## Conventions

- Styles: global `src/styles.scss` holds brand tokens and base styles; component SCSS uses them.
- Logo: `public/xpay-logo.png` (served at `/xpay-logo.png`), used on the auth pages of each app.
- Fonts: Inter + JetBrains Mono (loaded in `index.html`).
- All apps allow CORS from the API via `appsettings.json` → `Cors:AllowedOrigins`.
- Auth pages: idle session timeout (15 min) + absolute JWT expiry end the session and redirect with a
  neutral "session expired" notice; forgot/reset password pages at `/auth/forgot-password` and
  `/auth/reset-password` in both portal apps.

## Commands

```bash
npm start        # dev server
npm run build    # production build → dist/
npm test         # unit tests (Karma/Jasmine)
```