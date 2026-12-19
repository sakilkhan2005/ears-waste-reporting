// EARS – Azure resources for one environment (dev, uat or prod), deployed into an existing resource group:
//   az deployment group create -g rg-ears-dev -f deploy/main.bicep -p deploy/dev.bicepparam
// Everything signs in with Entra ID / managed identity: no keys, no SQL passwords, no storage keys.

@description('Short environment name, used in resource names.')
@allowed([ 'dev', 'uat', 'prod' ])
param environmentName string = 'dev'

param location string = resourceGroup().location

@description('Base name for resources; a short unique suffix is added where names must be globally unique.')
param namePrefix string = 'ears'

@description('Entra tenant ID.')
param tenantId string = subscription().tenantId

@description('Application (client) ID of the EARS app registration (deploy/entra-app.ps1).')
param authClientId string

@description('Entra group (recommended) or user that administers Azure SQL. Include the deployment pipeline identity in it.')
param sqlAdminName string

@description('Object ID of that group or user.')
param sqlAdminObjectId string

@allowed([ 'Group', 'User', 'Application' ])
param sqlAdminType string = 'Group'

@description('Existing Azure AI Foundry / AI Services resource used for Content Understanding (same resource group). Empty to skip.')
param contentUnderstandingAccountName string = ''

@description('Existing Document Intelligence resource (same resource group). Empty to skip.')
param documentIntelligenceAccountName string = ''

@description('Content Understanding endpoint, e.g. https://<resource>.services.ai.azure.com/')
param contentUnderstandingEndpoint string = ''

@description('Document Intelligence endpoint, e.g. https://<resource>.cognitiveservices.azure.com/')
param documentIntelligenceEndpoint string = ''

@description('App Service plan size. B1 for dev/UAT; P0v3 or higher for production.')
param appServiceSku string = environmentName == 'prod' ? 'P0v3' : 'B1'

@description('Allow closing a month while the calculation rules are still DRAFT. Must be false in production.')
param allowCloseWithDraftRules bool = environmentName != 'prod'

param tags object = { application: 'EARS', environment: environmentName }

var suffix = uniqueString(resourceGroup().id, namePrefix, environmentName)
var baseName = '${namePrefix}-${environmentName}'
var storageName = take(toLower('${namePrefix}${environmentName}${suffix}'), 24)

// ---------------------------------------------------------------- monitoring

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${baseName}-logs'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: environmentName == 'prod' ? 90 : 30
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: '${baseName}-insights'
  location: location
  kind: 'web'
  tags: tags
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logs.id
    DisableLocalAuth: false
  }
}

// ---------------------------------------------------------------- storage: original PDFs and issued reports

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageName
  location: location
  tags: tags
  sku: { name: environmentName == 'prod' ? 'Standard_ZRS' : 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    accessTier: 'Hot'
    allowBlobPublicAccess: false
    allowSharedKeyAccess: false          // Entra ID only
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    defaultToOAuthAuthentication: true
    publicNetworkAccess: 'Enabled'
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storage
  name: 'default'
  properties: {
    isVersioningEnabled: true            // an overwritten or deleted file can be recovered
    deleteRetentionPolicy: { enabled: true, days: 30 }
    containerDeleteRetentionPolicy: { enabled: true, days: 30 }
  }
}

resource invoicesContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: 'invoices'
  properties: { publicAccess: 'None' }
}

// ---------------------------------------------------------------- Azure SQL (Entra ID authentication only)

resource sql 'Microsoft.Sql/servers@2023-08-01' = {
  name: '${baseName}-sql-${suffix}'
  location: location
  tags: tags
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true
      login: sqlAdminName
      sid: sqlAdminObjectId
      principalType: sqlAdminType
      tenantId: tenantId
    }
  }
}

resource sqlAllowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01' = {
  parent: sql
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

resource database 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: sql
  name: 'ears'
  location: location
  tags: tags
  sku: environmentName == 'prod'
    ? { name: 'GP_Gen5', tier: 'GeneralPurpose', family: 'Gen5', capacity: 2 }
    : { name: 'GP_S_Gen5', tier: 'GeneralPurpose', family: 'Gen5', capacity: 1 }
  properties: environmentName == 'prod'
    ? { zoneRedundant: false, requestedBackupStorageRedundancy: 'Zone' }
    : { autoPauseDelay: 60, minCapacity: json('0.5'), requestedBackupStorageRedundancy: 'Local' }
}

resource sqlAudit 'Microsoft.Sql/servers/auditingSettings@2023-08-01' = {
  parent: sql
  name: 'default'
  properties: { state: 'Enabled', isAzureMonitorTargetEnabled: true }
}

// ---------------------------------------------------------------- App Service (API + React screens + background worker)

resource plan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: '${baseName}-plan'
  location: location
  tags: tags
  kind: 'linux'
  sku: { name: appServiceSku }
  properties: { reserved: true }
}

resource web 'Microsoft.Web/sites@2024-04-01' = {
  name: '${baseName}-app-${suffix}'
  location: location
  tags: tags
  kind: 'app,linux'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: plan.id
    httpsOnly: true
    clientAffinityEnabled: false
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      alwaysOn: true                     // keeps the background extraction worker running
      ftpsState: 'Disabled'
      minTlsVersion: '1.2'
      http20Enabled: true
      healthCheckPath: '/health/ready'
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT', value: environmentName == 'prod' ? 'Production' : 'Staging' }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: insights.properties.ConnectionString }
        { name: 'Auth__Mode', value: 'EntraId' }
        { name: 'Auth__TenantId', value: tenantId }
        { name: 'Auth__ClientId', value: authClientId }
        { name: 'Database__Provider', value: 'SqlServer' }
        { name: 'Database__ConnectionString', value: 'Server=tcp:${sql.properties.fullyQualifiedDomainName},1433;Database=${database.name};Authentication=Active Directory Managed Identity;Encrypt=True;' }
        { name: 'Database__MigrateOnStartup', value: 'false' }
        { name: 'Storage__Provider', value: 'Blob' }
        { name: 'Storage__BlobServiceUri', value: storage.properties.primaryEndpoints.blob }
        { name: 'Storage__Container', value: invoicesContainer.name }
        { name: 'ContentUnderstanding__Endpoint', value: contentUnderstandingEndpoint }
        { name: 'DocumentIntelligence__Endpoint', value: documentIntelligenceEndpoint }
        { name: 'Reporting__AllowCloseWithDraftRules', value: string(allowCloseWithDraftRules) }
      ]
    }
  }
}

resource webFtp 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: web
  name: 'ftp'
  properties: { allow: false }
}

resource webScm 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-04-01' = {
  parent: web
  name: 'scm'
  properties: { allow: false }           // deploy with Entra ID (pipeline), not publishing passwords
}

resource webLogs 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = {
  name: 'to-log-analytics'
  scope: web
  properties: {
    workspaceId: logs.id
    logs: [
      { category: 'AppServiceHTTPLogs', enabled: true }
      { category: 'AppServiceConsoleLogs', enabled: true }
      { category: 'AppServiceAppLogs', enabled: true }
    ]
  }
}

// ---------------------------------------------------------------- managed identity permissions

var storageBlobDataContributor = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
var cognitiveServicesUser = 'a97b65f3-24c7-4388-baec-2e87135dc908'

resource webCanUseStorage 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, web.id, storageBlobDataContributor)
  scope: storage
  properties: {
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', storageBlobDataContributor)
  }
}

resource cu 'Microsoft.CognitiveServices/accounts@2024-10-01' existing = if (!empty(contentUnderstandingAccountName)) {
  name: contentUnderstandingAccountName
}

resource di 'Microsoft.CognitiveServices/accounts@2024-10-01' existing = if (!empty(documentIntelligenceAccountName)) {
  name: documentIntelligenceAccountName
}

resource webCanUseCu 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(contentUnderstandingAccountName)) {
  name: guid(resourceGroup().id, contentUnderstandingAccountName, web.id, cognitiveServicesUser)
  scope: cu
  properties: {
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesUser)
  }
}

resource webCanUseDi 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(documentIntelligenceAccountName)) {
  name: guid(resourceGroup().id, documentIntelligenceAccountName, web.id, cognitiveServicesUser)
  scope: di
  properties: {
    principalId: web.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveServicesUser)
  }
}

// ---------------------------------------------------------------- outputs used by the pipeline and the SQL grant script

output webAppName string = web.name
output webAppUrl string = 'https://${web.properties.defaultHostName}'
output webAppPrincipalId string = web.identity.principalId
output sqlServerFqdn string = sql.properties.fullyQualifiedDomainName
output sqlDatabaseName string = database.name
output storageAccountName string = storage.name
