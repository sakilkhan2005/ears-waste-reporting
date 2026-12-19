<#
.SYNOPSIS
  Creates (or updates) the EARS app registration in Microsoft Entra ID: Microsoft sign-in for the screens, the API
  scope they call, and the 7 app roles that decide what each person can see and do.

.DESCRIPTION
  Needs Azure CLI (az) signed in to the right tenant with permission to create app registrations
  (Application Developer or higher). Safe to run again: it updates the existing "EARS" registration.

  After it runs:
   1. Entra admin centre > Enterprise applications > EARS > Users and groups: assign people or groups to roles.
      Only assigned people can sign in ("Assignment required" is switched on here).
   2. Put the printed ClientId into deploy/<env>.bicepparam (authClientId).

.EXAMPLE
  ./deploy/entra-app.ps1 -WebUrls https://ears-dev-app-abc123.azurewebsites.net
#>
param(
    [string]   $DisplayName = 'EARS',
    [string[]] $WebUrls = @(),
    [string[]] $LocalUrls = @('http://localhost:5102', 'http://localhost:5173')
)
$ErrorActionPreference = 'Stop'

function Invoke-Graph([string]$Method, [string]$Url, $Body) {
    $file = New-TemporaryFile
    try {
        if ($null -ne $Body) { $Body | ConvertTo-Json -Depth 10 | Set-Content -Path $file -Encoding utf8 }
        $azArgs = @('rest', '--method', $Method, '--url', "https://graph.microsoft.com/v1.0$Url", '--headers', 'Content-Type=application/json')
        if ($null -ne $Body) { $azArgs += @('--body', "@$file") }
        $out = az @azArgs
        if ($LASTEXITCODE -ne 0) { throw "Graph call failed: $Method $Url" }
        if ($out) { return $out | ConvertFrom-Json }
    } finally { Remove-Item $file -ErrorAction SilentlyContinue }
}

$tenantId = az account show --query tenantId -o tsv
if (-not $tenantId) { throw 'Run "az login" first.' }

# ---- find or create the registration
$existing = (Invoke-Graph GET "/applications?`$filter=displayName eq '$DisplayName'" $null).value | Select-Object -First 1
if ($existing) {
    $app = $existing
    Write-Host "Updating existing app registration $($app.appId)"
} else {
    $app = Invoke-Graph POST '/applications' @{ displayName = $DisplayName; signInAudience = 'AzureADMyOrg' }
    Write-Host "Created app registration $($app.appId)"
}

# ---- app roles: keep the IDs of roles that already exist, so assignments survive re-runs
$roles = @(
    @{ value = 'Company.All';     name = 'All companies';        description = 'See and work on invoices and reports of all companies (central team, auditors).' },
    @{ value = 'Company.NORTHWIND';  name = 'Company NORTHWIND';      description = 'See NORTHWIND invoices and reports.' },
    @{ value = 'Company.CONTOSO';    name = 'Company CONTOSO';        description = 'See CONTOSO invoices and reports.' },
    @{ value = 'Company.FABRIKAM';     name = 'Company FABRIKAM';          description = 'See FABRIKAM invoices and reports.' },
    @{ value = 'Invoice.Upload';  name = 'Invoice uploader';     description = 'Upload invoice PDFs.' },
    @{ value = 'Invoice.Review';  name = 'Invoice reviewer';     description = 'Review, correct, approve and reject extracted invoices.' },
    @{ value = 'Report.Approve';  name = 'Report approver';      description = 'Close and reopen reporting months (business approver).' }
)
$appRoles = foreach ($r in $roles) {
    $old = $app.appRoles | Where-Object { $_.value -eq $r.value } | Select-Object -First 1
    @{
        id = if ($old) { $old.id } else { [guid]::NewGuid().ToString() }
        value = $r.value; displayName = $r.name; description = $r.description
        allowedMemberTypes = @('User'); isEnabled = $true
    }
}

# ---- the API scope the screens ask for
$oldScope = $app.api.oauth2PermissionScopes | Where-Object { $_.value -eq 'access_as_user' } | Select-Object -First 1
$scopeId = if ($oldScope) { $oldScope.id } else { [guid]::NewGuid().ToString() }

$scope = @{
    id = $scopeId; value = 'access_as_user'; type = 'User'; isEnabled = $true
    adminConsentDisplayName = 'Use EARS'; adminConsentDescription = 'Lets the EARS screens call the EARS API as the signed-in user.'
    userConsentDisplayName = 'Use EARS'; userConsentDescription = 'Lets EARS act as you inside EARS.'
}

# 1) roles, URI, scope and redirect URIs. Graph only accepts a reference to the scope once the scope exists,
#    so pre-authorisation and the permission request follow in a second call.
Invoke-Graph PATCH "/applications/$($app.id)" @{
    identifierUris = @("api://$($app.appId)")
    appRoles = @($appRoles)
    api = @{ requestedAccessTokenVersion = 2; oauth2PermissionScopes = @($scope) }
    spa = @{ redirectUris = @($WebUrls + $LocalUrls | ForEach-Object { $_.TrimEnd('/') }) }
} | Out-Null

# 2) the screens and the API are the same app: no consent prompt
Invoke-Graph PATCH "/applications/$($app.id)" @{
    api = @{
        requestedAccessTokenVersion = 2
        oauth2PermissionScopes = @($scope)
        preAuthorizedApplications = @(@{ appId = $app.appId; delegatedPermissionIds = @($scopeId) })
    }
    requiredResourceAccess = @(@{
        resourceAppId = $app.appId
        resourceAccess = @(@{ id = $scopeId; type = 'Scope' })
    })
} | Out-Null

# ---- enterprise application: only assigned people can sign in
$sp = (Invoke-Graph GET "/servicePrincipals?`$filter=appId eq '$($app.appId)'" $null).value | Select-Object -First 1
if (-not $sp) { $sp = Invoke-Graph POST '/servicePrincipals' @{ appId = $app.appId } }
Invoke-Graph PATCH "/servicePrincipals/$($sp.id)" @{ appRoleAssignmentRequired = $true; tags = @('WindowsAzureActiveDirectoryIntegratedApp') } | Out-Null

Write-Host ''
Write-Host 'Done. Use these values:'
Write-Host "  TenantId : $tenantId"
Write-Host "  ClientId : $($app.appId)"
Write-Host "  Scope    : api://$($app.appId)/access_as_user"
Write-Host ''
Write-Host 'Next: Entra admin centre > Enterprise applications > EARS > Users and groups > Add user/group, and pick a role.'
