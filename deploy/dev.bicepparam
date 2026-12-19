// Values for the dev environment. Fill in the <...> values (see docs/04-deploy-to-azure.md), then:
//   az deployment group create -g rg-ears-dev -n ears-dev -f deploy/main.bicep -p deploy/dev.bicepparam
// These are IDs and names, not secrets.
using 'main.bicep'

param environmentName = 'dev'
param location = 'australiaeast'
param authClientId = '<Application (client) ID printed by deploy/entra-app.ps1>'
param sqlAdminName = 'EARS SQL Admins'
param sqlAdminObjectId = '<Object ID of the Entra group "EARS SQL Admins">'
param sqlAdminType = 'Group'
param contentUnderstandingAccountName = '<your Foundry / AI Services resource name>'
param documentIntelligenceAccountName = '<your Document Intelligence resource name>'
param contentUnderstandingEndpoint = 'https://<your Foundry resource>.services.ai.azure.com/'
param documentIntelligenceEndpoint = 'https://<your Document Intelligence resource>.cognitiveservices.azure.com/'
