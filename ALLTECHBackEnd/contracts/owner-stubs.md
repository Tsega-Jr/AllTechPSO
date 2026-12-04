# Owner stubs consumed by Admin dashboard (ADM-00-T02 slice)

Admin does **not** invent money, merchant counts, or fraud numbers as production data.
Until Payment/Merchant mark a row LIVE, `OwnerMetricsMode=mock` serves a coherent in-memory seed from `AdminStaffCatalog` (`source: "seed"`).

| ID | Owner | Method / route (proposed) | Used by | Status |
|---|---|---|---|---|
| PI-01 | Payment :7094 | `GET /internal/v1/metrics/transactions` | Dashboard KPIs (volume, success, failure), trends | MOCK in Admin (`OwnerMetricsMode=mock`) until Payment goes LIVE |
| PI-02 | Payment :7094 | `GET /internal/v1/metrics/providers` | Provider health strip, method mix | MOCK in Admin until Payment goes LIVE |
| MI-04 | Merchant :7092 | `GET /internal/v1/metrics/merchants` | Active merchants, pending reviews | MOCK in Admin until Merchant goes LIVE |
| PY-19 | Payment :7094 | `GET /internal/v1/fraud/counts` | Open fraud flags KPI | MOCK in Admin until Payment goes LIVE |

Timeout: 2 seconds. 404, connection failure, and timeout all map to `status: unavailable` when `OwnerMetricsMode=live`.
Do not ship placeholder Telebirr volume or success-rate figures in the UI.
