# XPay.Tests

Test projects across layers.

```
AllTech.Tests.Unit/        # Domain + application unit tests (xUnit, Moq)
AllTech.Tests.Integration/ # Tests against a real PostgreSQL database (skipped unless XPAY_TEST_POSTGRES is set)
AllTech.Tests.Provider/    # Provider adapter contract tests + sandbox simulations
```

## Critical scenarios to cover (from the architecture review)
- Duplicate payment and duplicate webhook
- Webhook out of order
- Provider timeout and provider success after timeout
- Database and network failure
- Concurrent requests
- Refund failure and settlement mismatch

## Running

```bash
# from XPAYBackEnd/
dotnet test tests/AllTech.Tests.Unit           # no database needed (EF Core in-memory)
dotnet test tests/AllTech.Tests.Provider
```

The integration tests check what only PostgreSQL can: the row lock that stops concurrent refunds over-refunding,
the conditional update that expires unpaid payments exactly once, that concurrent dispatchers never claim the same
outbox message (and an abandoned claim is picked up again), and webhook fan-out plus the merchant's delivery history. They migrate the database they are given and write test rows, so point them at an empty,
disposable database, never a shared one:

```bash
# PowerShell
$env:XPAY_TEST_POSTGRES = "Host=localhost;Port=5432;Database=xpay_it;Username=xpay;Password=xpay_dev_pw"
dotnet test tests/AllTech.Tests.Integration
```

Without `XPAY_TEST_POSTGRES` they are reported as skipped.
