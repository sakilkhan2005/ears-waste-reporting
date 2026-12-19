# 3. Run it locally

Everything here works offline. No Azure account, no database install.

## Prerequisites

| Tool | Check | Get it |
|---|---|---|
| .NET 10 SDK | `dotnet --version` | https://dotnet.microsoft.com/download |
| Node.js 20 or later | `node -v` | https://nodejs.org |
| Git | `git --version` | https://git-scm.com |
| Chrome or Edge (only for the browser walk-through) | | |

> **Windows tip:** if PowerShell says `npm.ps1 cannot be loaded because running scripts is disabled`, either type
> `npm.cmd` instead of `npm`, or run once: `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`.

## 1. Build and test

```bash
dotnet build
dotnet test          # 130 unit + 31 integration tests; 1 SQL Server test is skipped unless you set it up (see 7. Testing)
```

## 2. Build the screens and start the app

```bash
cd web
npm install
npm run build        # writes the screens into src/Ears.Api/wwwroot
cd ..
dotnet run --project src/Ears.Api
```

Open http://localhost:5102.

In Development the app:
- creates a **SQLite** database in `data/ears-dev.db`,
- stores uploaded PDFs in `data/documents`,
- signs you in as a **dev user** (switch at the top right),
- extracts with Azure AI **if** you set the endpoints (step 5 below), otherwise **replays** the saved Content
  Understanding output in `samples/engine-output` for the 7 sample invoices.

To start again with an empty database, stop the app and delete the `data` folder. If you pull a newer version with a
changed database and the app says "delete the 'data' folder", do exactly that.

## 3. Try the full flow

1. **Upload**: drag in all 7 PDFs from `samples/invoices`. Leave the company empty, so EARS works it out.
2. **Invoices**: after a few seconds, 6 are **Ready** and Riverbend is **Needs review**.
3. **Review queue** → open Riverbend. The PDF is on the left. The reasons say the company is ambiguous (it is billed
   to Contoso *and* mentions Northwind) and there is no approved weight for a `SIZE1` bin.
   Assign it to Contoso with a note, then approve with a note.
4. Open **Northgate Medical**: 163 lines, weighed kg per line, 31,482.6 kg in total. Bin washing lines show as excluded.
5. **Waste report**: kg by company and month. Download the CSV.
6. **Monthly close** → Contoso, April 2025. Close is refused while the Summit invoice is not approved. Approve it, then
   close. You get `EARS_CONTOSO_2025-04_v1.xlsx`. Reopen (a reason is required) and close again to get v2.
7. Switch the user (top right) to **NORTHWIND uploader**: you only see Northwind invoices. **FABRIKAM viewer** sees
   nothing and has no Upload menu.

Expected kg per sample invoice:

| Invoice | Company | kg | Method |
|---|---|---|---|
| BPR_Recycling_Invoice_INV0211044 | CONTOSO | 785 | bins and bags × kg per bin (estimate) |
| Northgate_Medical_Invoice_2452151 | CONTOSO | 31,482.6 | weighed kg |
| Northgate_Invoice_12920483 | NORTHWIND | 138,000 | 30 m³ bins × 3,000 kg (estimate) |
| Voltcycle_Invoice_121227 | NORTHWIND | 744 | kg quantity |
| Harbourside_Energy_Recovery_Invoice_1257 | NORTHWIND | 8,250 | tonnes × 1000 |
| Summit_Thermal_Solutions_Invoice_STS_APRIL_2025_LAKESIDE | CONTOSO | 2,784 | tonnes × 1000 |
| Riverbend_Waste_Invoice_670004 | needs a person | – | SIZE1 bin has no weight |

## 4. Change the screens with hot reload

Run the API in one terminal and Vite in another:

```bash
dotnet run --project src/Ears.Api
cd web && npm run dev      # open http://localhost:5173 – API calls go to :5102
```

## 5. Optional: use real Azure AI extraction

Create an **Azure AI Document Intelligence** resource and a **Microsoft Foundry** (AI Services) resource for Content
Understanding in the same region, for example Australia East. In
[Content Understanding Studio](https://aka.ms/cu-studio), open Settings, add your resource and tick
**Enable auto-deployment for required models** (the `prebuilt-invoice` analyzer needs them).

Set the endpoints and keys **as environment variables only for this terminal**. Never commit keys and never paste them
into chats or issues:

```powershell
$env:EARS_DocumentIntelligence__Endpoint = "https://<your-di>.cognitiveservices.azure.com/"
$env:EARS_DocumentIntelligence__Key      = (Read-Host "Document Intelligence key").Trim()
$env:EARS_ContentUnderstanding__Endpoint = "https://<your-foundry>.services.ai.azure.com/"
$env:EARS_ContentUnderstanding__Key      = (Read-Host "Foundry key").Trim()
```

`Read-Host` keeps the key out of your command history. Check that a key works without spending money:

```powershell
(Invoke-WebRequest -UseBasicParsing "$env:EARS_DocumentIntelligence__Endpoint/documentintelligence/info?api-version=2024-11-30" -Headers @{ "Ocp-Apim-Subscription-Key" = $env:EARS_DocumentIntelligence__Key }).StatusCode
(Invoke-WebRequest -UseBasicParsing "$($env:EARS_ContentUnderstanding__Endpoint)contentunderstanding/analyzers?api-version=2025-11-01" -Headers @{ "Ocp-Apim-Subscription-Key" = $env:EARS_ContentUnderstanding__Key }).StatusCode
```

`200` means OK; `401` means a wrong or regenerated key. If a key ever leaks, regenerate it in the portal
(resource → Keys and Endpoint → Regenerate Key1).

Compare the engines on the sample invoices (costs a few cents per run):

```bash
dotnet run --project src/Ears.ExtractionPoc -- --engines local,di,cu
dotnet run --project src/Ears.ExtractionPoc -- --engines replay      # free: saved output only
```

The report is written to `poc-results/poc-report.md`: header accuracy, lines found vs expected, company, errors and
status per invoice and engine. Options: `--engines local,di,cu,replay`, `--input <folder of PDFs>`,
`--truth <folder>`, `--replay <folder>`, `--out <folder>`.

## 6. Call the API directly

`src/Ears.Api/Ears.Api.http` has ready-made requests (VS Code REST Client or Visual Studio). From a terminal:

```powershell
curl.exe -F "files=@samples/invoices/Voltcycle_Invoice_121227.pdf" http://localhost:5102/api/documents
curl.exe http://localhost:5102/api/invoices
curl.exe -H "X-Dev-Roles: Company.CONTOSO" http://localhost:5102/api/invoices   # as a Contoso-only user
```

The `X-Dev-User` / `X-Dev-Roles` headers only work in Development. In Azure the API refuses them.

Next: [4. Deploy to Azure](04-deploy-to-azure.md)
