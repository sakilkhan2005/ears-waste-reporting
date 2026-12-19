# 7. Testing

```bash
dotnet test              # all .NET tests (about 10 seconds)
cd web && npm test       # screen unit tests (Vitest)
cd web && npm run lint   # oxlint
```

## What is tested where

| Level | Project | What it covers |
|---|---|---|
| Unit | `tests/Ears.UnitTests` (130) | Every vendor adapter against ground truth, line classification, markdown table reading, company resolution, validation, kg calculation on all 7 samples, engines |
| Integration | `tests/Ears.IntegrationTests` (31) | The real API in memory (`WebApplicationFactory`) with SQLite: upload → worker → Ready/NeedsReview, company isolation, review flow, retries, reports, monthly close and reopen, security |
| SQL Server | `SqlServerTests` (skipped by default) | Row-level security, the immutable-snapshot trigger, migrations, on a real SQL Server |
| Screens | `web/src/**/*.test.ts(x)` | Formatting, sign-in mode, report page |
| Browser walk-through | `web/e2e/screenshots.mjs` | Clicks through every screen in Chrome with the 7 samples, checks results, saves screenshots |

## Ground truth

`samples/ground-truth/*.json` holds the **expected** result for each sample invoice: header, every line, totals and the
expected company. Each file reconciles to the printed subtotal. The adapter tests compare extraction output with these
files, so if you change an adapter and break a line, a test tells you which one.

`samples/engine-output/content-understanding/*.md` holds the **saved engine output** for each sample. Tests and the
offline `replay` engine use it, so no test calls Azure. To refresh it from the real service:

```bash
dotnet run --project src/Ears.ExtractionPoc -- --engines cu
# then copy the .md files from poc-results into samples/engine-output/content-understanding and run dotnet test
```

## SQL Server tests

These run in CI automatically (a SQL Server container). Locally, with Docker:

```bash
docker run -d --name ears-sql -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD='Your_strong_pw1' -p 1433:1433 mcr.microsoft.com/mssql/server:2022-latest
# PowerShell: $env:EARS_TEST_SQLSERVER = "Server=localhost;User Id=sa;Password=Your_strong_pw1;TrustServerCertificate=True"
export EARS_TEST_SQLSERVER="Server=localhost;User Id=sa;Password=Your_strong_pw1;TrustServerCertificate=True"
dotnet test --filter SqlServerTests
```

## Browser walk-through

Start the API with an **empty** database (delete `data`), then:

```bash
cd web
npm run screenshots          # set CHROME_PATH if Chrome/Edge isn't found; EARS_URL for another address
```

Screenshots go to `web/e2e/screenshots`.

## Security tests

`SecurityTests` signs its own test tokens and checks that the API rejects a wrong audience, wrong issuer, wrong key or
an expired token; maps roles correctly; returns 403 without a role; sends the security headers; rate-limits uploads;
and refuses dev sign-in outside Development.

Next: [8. Security](08-security.md)
