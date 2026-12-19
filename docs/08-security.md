# 8. Security

| Area | How it's done | Where |
|---|---|---|
| Sign-in | Microsoft Entra ID, authorization code flow with PKCE (MSAL in the browser). Tokens in session storage. "Assignment required" on the app, so only assigned people get in | `web/src/auth/session.ts`, `deploy/entra-app.ps1` |
| API tokens | JWT bearer: issuer, audience (`api://<ClientId>` or the ClientId), lifetime and signature are checked. Roles come from the `roles` claim | `src/Ears.Api/Program.cs` |
| Permissions | App roles: `Company.*` decide **which data**, `Invoice.Upload`, `Invoice.Review`, `Report.Approve` decide **which actions** | `src/Ears.Api/Security/CompanyAccess.cs` |
| Company isolation (app) | EF Core global query filters on every company-owned table | `EarsDbContext` |
| Company isolation (database) | SQL Server **row-level security**: every connection is stamped with the user's companies (`SESSION_CONTEXT`); a security policy filters reads and blocks writes to other companies | `CompanySessionInterceptor`, migration `AddRowLevelSecurity` |
| Least privilege | The app's managed identity has data read/write only, no schema rights, and `DENY UPDATE, DELETE` on report snapshots and audit events | `deploy/sql/grant-app-identity.sql` |
| No secrets | Managed identity for SQL, Storage and Azure AI; storage shared keys disabled; GitHub uses OpenID Connect; local keys only in environment variables | `deploy/main.bicep` |
| Immutable reports | Issued workbook stored once with SHA-256, checked on every download; a database trigger blocks changes to snapshot rows | `MonthlyReportService`, migration `AddMonthlyReporting` |
| Web hardening | Content-Security-Policy, HSTS, HTTPS redirect, X-Frame-Options, Referrer-Policy, Permissions-Policy, `no-store` on API responses | `src/Ears.Api/Security/SecurityHeaders.cs` |
| Abuse limits | Uploads: 20 requests per minute per user; PDF only (checked by content, not extension); 25 MB per file; malformed uploads return 400 | `EarsEndpoints.cs`, `DocumentIntakeService.cs` |
| Errors | Problem Details responses; no stack traces outside Development | `Program.cs` |
| Dev sign-in | Only in the Development environment; refused in Staging and Production (tested) | `DevelopmentAuthHandler.cs` |
| Supply chain | CI checks NuGet packages for known vulnerabilities and runs `npm audit` | `.github/workflows/ci.yml` |
| Monitoring | Application Insights, Log Analytics, SQL auditing | `deploy/main.bicep` |

## If a key leaks

1. Regenerate it at once: portal → the resource → **Keys and Endpoint** → **Regenerate Key1** (or Key2, whichever leaked).
   For a Foundry resource, use the Azure portal, not the Foundry portal.
2. Check it: the old key must now return **401** (see [3. Run it locally](03-run-locally.md#5-optional-use-real-azure-ai-extraction)).
3. Update anything that used it. The deployed app is unaffected: it uses its managed identity, not keys.

Next: [9. API reference](09-api-reference.md)
