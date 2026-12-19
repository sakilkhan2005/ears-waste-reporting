# 4. Deploy to Azure

This guide deploys a **dev** environment from your own PC, step by step. It was followed end to end on Windows with
PowerShell. Every problem we hit is listed under the step where it happens, with the fix.

At the end there is a second route, **GitHub Actions**, for repeatable deployments.

## What gets created

| Resource | Dev size | Notes |
|---|---|---|
| App Service plan (Linux) + Web app | B1 | .NET 10, Always On, health check `/health/ready`, system-assigned **managed identity**, FTP and basic-auth publishing off |
| Azure SQL server + database | Serverless GP_S_Gen5, pauses after 60 minutes idle | **Entra-only** sign-in (no SQL passwords), auditing on |
| Storage account | LRS | Shared keys **off**, versioning, 30-day soft delete, container `invoices` |
| Log Analytics + Application Insights | 30-day retention | Logs, requests, failures |
| Role assignments | | Web app → Storage Blob Data Contributor; Cognitive Services User on your AI resources |

**Cost:** the fixed cost is mostly the B1 plan, roughly US$15–20 a month (check the
[pricing calculator](https://azure.microsoft.com/pricing/calculator/) for your region). The serverless database
costs little when paused, and storage costs cents. AI extraction is pay-per-page. See [Clean up](#clean-up) to stop
paying when you're done.

## Before you start

- An Azure subscription where you are **Owner** (Bicep creates role assignments).
- Permission to create app registrations in Microsoft Entra ID. On a personal subscription you are usually the admin.
- The Document Intelligence and Foundry resources from [3. Run it locally](03-run-locally.md#5-optional-use-real-azure-ai-extraction),
  in a resource group, for example `rg-ears-dev`.
- On your PC: .NET 10 SDK, Node.js, **Azure CLI** and **PowerShell 7**:

```powershell
winget install Microsoft.AzureCLI
winget install Microsoft.PowerShell      # then open a NEW terminal so "pwsh" is found
az version; pwsh -v; dotnet --version
```

## Step 1: sign in to Azure

```powershell
az login --tenant <your-tenant-id>
az account show --query "{name:name, id:id, tenant:tenantId}" -o table
az group show -n rg-ears-dev --query location -o tsv
```

> **Problem:** `AADSTS50076 ... you must use multi-factor authentication` and "No subscriptions found".
> **Fix:** your tenant requires MFA. Run `az logout`, then `az login --tenant <tenant-id>` and approve the MFA prompt.
> Find the tenant ID in the portal under Microsoft Entra ID → Overview.

## Step 2: build the screens

```powershell
cd <repo>\web
npm.cmd install
npm.cmd run build
cd ..
```

## Step 3: app registration (sign-in and roles)

```powershell
pwsh -ExecutionPolicy Bypass -File .\deploy\entra-app.ps1
```

This creates the **EARS** app registration: single-page-app sign-in, an API scope `api://<ClientId>/access_as_user`,
and 7 app roles: `Company.All`, `Company.NORTHWIND`, `Company.CONTOSO`, `Company.FABRIKAM`, `Invoice.Upload`,
`Invoice.Review`, `Report.Approve`. "Assignment required" is on, so only people you assign can sign in. It prints the
**TenantId** and **ClientId**. It is safe to run again: it updates the existing registration and keeps role IDs.

> **Problem:** `Property api.preAuthorizedApplications.delegatedPermissionIds has a Permission Id that cannot be found`.
> **Cause:** Microsoft Graph won't accept a pre-authorisation for a scope created in the same request.
> **Fix:** already handled in the script, which adds the scope first and pre-authorises it in a second call. If you
> see this, you have an old copy of the script.

**Give yourself roles.** Paste this (it assigns the four roles you need to test everything):

```powershell
$appId = '<ClientId>'
$me    = az ad signed-in-user show --query id -o tsv
$sp    = az ad sp show --id $appId --query id -o tsv
$roles = az ad sp show --id $appId --query appRoles -o json | ConvertFrom-Json
foreach ($r in 'Company.All','Invoice.Upload','Invoice.Review','Report.Approve') {
  $rid  = ($roles | Where-Object value -eq $r).id
  $body = @{ principalId = $me; resourceId = $sp; appRoleId = $rid } | ConvertTo-Json -Compress
  $f = New-TemporaryFile; Set-Content $f $body
  az rest --method POST --url "https://graph.microsoft.com/v1.0/servicePrincipals/$sp/appRoleAssignedTo" --headers Content-Type=application/json --body "@$f" -o none
  Remove-Item $f; Write-Host "assigned $r"
}
```

Or in the portal: Microsoft Entra ID → Enterprise applications → **EARS** → Users and groups → Add user/group → pick
yourself and one role → Assign (repeat per role). For real use, assign **groups** rather than people.

## Step 4: SQL admin group

The database accepts only Microsoft Entra sign-ins. Its administrator is a group:

```powershell
$gid = az ad group create --display-name "EARS SQL Admins" --mail-nickname ears-sql-admins --query id -o tsv
az ad group member add --group $gid --member-id (az ad signed-in-user show --query id -o tsv)
$gid
```

## Step 5: create the Azure resources (Bicep)

Fill in `deploy/dev.bicepparam`: `authClientId` (step 3), `sqlAdminObjectId` (step 4), and your AI resource names
and endpoints. They are IDs and names, not secrets. Then:

```powershell
az provider register -n Microsoft.Web; az provider register -n Microsoft.Sql; az provider register -n Microsoft.Insights; az provider register -n Microsoft.OperationalInsights; az provider register -n Microsoft.Storage
az bicep install
az deployment group create -g rg-ears-dev -n ears-dev -f deploy/main.bicep -p deploy/dev.bicepparam --query properties.outputs -o json
```

Takes 5–10 minutes. Outputs: `webAppName`, `webAppUrl`, `sqlServerFqdn`, `sqlDatabaseName`, `storageAccountName`.

> If it fails with a **quota** error for the App Service plan (common on new subscriptions), try another region in the
> parameter file, or request quota in the portal (Subscriptions → Usage + quotas).

## Step 6: create the database tables

Read the outputs, let your PC through the SQL firewall, and apply the EF Core migrations:

```powershell
$o = az deployment group show -g rg-ears-dev -n ears-dev --query properties.outputs -o json | ConvertFrom-Json
$web = $o.webAppName.value; $fqdn = $o.sqlServerFqdn.value; $db = $o.sqlDatabaseName.value; $url = $o.webAppUrl.value
$ip = Invoke-RestMethod https://api.ipify.org
az sql server firewall-rule create -g rg-ears-dev -s $fqdn.Split('.')[0] -n my-pc --start-ip-address $ip --end-ip-address $ip -o none
dotnet tool restore
dotnet ef database update --project src/Ears.Infrastructure --startup-project src/Ears.Infrastructure `
  --connection "Server=tcp:$fqdn,1433;Database=$db;Authentication=Active Directory Interactive;Encrypt=True;"
```

A browser window opens; sign in and approve MFA. It ends with **Done.**

> **Problem:** with `Authentication=Active Directory Default` it fails after a long wait with `The operation was
> canceled` and `ManagedIdentityCredential` / `ProbeImdsEndpointAsync` in the stack trace.
> **Cause:** "Default" tries a managed identity first, which only exists inside Azure, and times out on a PC.
> **Fix:** use `Active Directory Interactive` as above.
>
> If the first try times out, the serverless database was waking up. Run the command again.

## Step 7: give the app access to the database

The app signs in to SQL with its managed identity. It gets **read/write only**, and can never change or delete issued
reports or the audit trail:

```powershell
(Get-Content deploy\sql\grant-app-identity.sql) -replace 'ears-dev-app-xxxx', $web | Set-Content "$env:TEMP\grant.sql"
notepad "$env:TEMP\grant.sql"
```

Check Notepad shows your web app name. In the portal: **SQL databases** → your database → **Query editor** → sign in
with Microsoft Entra → paste → **Run**. Expect "Query executed successfully".

## Step 8: publish the app

```powershell
# allow sign-in to return to the Azure address
pwsh -ExecutionPolicy Bypass -File .\deploy\entra-app.ps1 -WebUrls $url

dotnet publish src/Ears.Api -c Release -o "$env:TEMP\ears-publish"
Remove-Item "$env:TEMP\ears.zip" -ErrorAction SilentlyContinue
tar.exe -a -c -f "$env:TEMP\ears.zip" -C "$env:TEMP\ears-publish" .
az webapp deploy -g rg-ears-dev -n $web --src-path "$env:TEMP\ears.zip" --type zip
```

Wait for `Site started successfully` (about 2–3 minutes).

> **Problem:** `An error occurred during deployment. Status Code: 400` and the site returns 404.
> **Cause:** Windows PowerShell's `Compress-Archive` writes paths with `\`, which a Linux web app can't unpack.
> **Fix:** build the zip with `tar.exe` as above.

## Step 9: smoke test and sign in

```powershell
Invoke-RestMethod "$url/health/ready"      # ready (database reachable)
Invoke-RestMethod "$url/api/auth-config"   # mode EntraId, your ClientId
$url
```

Open the **web app address** (not the "authority" URL from auth-config, which is a 404 by itself). You are sent to
Microsoft sign-in and back to EARS with your name in the corner. Upload a sample invoice: it should reach Ready with
the same kg as locally.

If sign-in says "not assigned to the application", repeat the role assignment in step 3.

## Clean up

A **stopped** web app still pays for its plan. To stop paying, delete what Bicep created (this keeps your AI resources):

```powershell
az webapp delete -g rg-ears-dev -n $web
az appservice plan delete -g rg-ears-dev -n (az appservice plan list -g rg-ears-dev --query "[0].name" -o tsv) --yes
az sql server delete -g rg-ears-dev -n $fqdn.Split('.')[0] --yes
az storage account delete -g rg-ears-dev -n $o.storageAccountName.value --yes
```

Or delete the whole resource group, **including the AI resources**: `az group delete -n rg-ears-dev`.
Remove the `my-pc` firewall rule when you no longer need it:
`az sql server firewall-rule delete -g rg-ears-dev -s $fqdn.Split('.')[0] -n my-pc`.

## Second route: GitHub Actions

`.github/workflows/ci.yml` builds and tests on every push, including the SQL Server row-level security test in a
SQL Server container. `.github/workflows/deploy.yml` is started by hand (Actions → deploy → Run workflow) and does
steps 2, 5, 6, 8 and 9 for you: build, test, Bicep, migrations bundle, publish, smoke test.

One-time setup:

1. Steps 3, 4 and 7 above still apply (app registration, SQL admin group, grant script after the first deploy).
2. Create a deploy identity with a **federated credential** (no secrets stored in GitHub):

```bash
az ad app create --display-name "EARS GitHub deploy"            # note the appId
az ad sp create --id <appId>
az ad app federated-credential create --id <appId> --parameters '{
  "name": "github-dev",
  "issuer": "https://token.actions.githubusercontent.com",
  "subject": "repo:<github-user>/<repo>:environment:dev",
  "audiences": ["api://AzureADTokenExchange"] }'
az role assignment create --assignee <appId> --role Contributor --scope /subscriptions/<sub>/resourceGroups/rg-ears-dev
az role assignment create --assignee <appId> --role "User Access Administrator" --scope /subscriptions/<sub>/resourceGroups/rg-ears-dev
az ad group member add --group "EARS SQL Admins" --member-id $(az ad sp show --id <appId> --query id -o tsv)
```

3. In GitHub → Settings → Environments → **dev**, add secrets `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`,
   `AZURE_SUBSCRIPTION_ID` and variable `RESOURCE_GROUP` = `rg-ears-dev`.
4. For uat and prod: copy the parameter file, add an environment with **required reviewers**, and repeat the
   federated credential with `environment:prod`.

The pipeline runs migrations as the deploy identity (a member of EARS SQL Admins), so the app itself never has
schema rights. In Azure `Database__MigrateOnStartup` is false, and the app refuses to start if a migration is pending.

Next: [5. Calculation rules](05-calculation-rules.md)
