targetScope = 'resourceGroup'

@description('Azure region for Meridian production resources.')
param location string = resourceGroup().location

@description('Name of the Linux Free F1 App Service Plan.')
param appServicePlanName string = 'meridian-plan'

@description('Name of the Azure Web App hosting Aurora.Api.')
param webAppName string = 'meridian-gfi-api'

@description('Name of the User-Assigned Managed Identity for GitHub Actions OIDC.')
param oidcIdentityName string = 'meridian-github-oidc'

@description('GitHub OIDC federated credential subject using immutable repository IDs.')
param githubFederatedSubject string

@description('Tags applied to Meridian resources.')
param tags object = {
  project: 'meridian'
  env: 'production'
}

// Built-in RBAC role ID for "Website Contributor" (least-privilege deployment scope).
var websiteContributorRoleId = subscriptionResourceId(
  'Microsoft.Authorization/roleDefinitions',
  'de139f84-1756-48b4-9be6-8d8d6be24f83'
)

resource appServicePlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: appServicePlanName
  location: location
  kind: 'linux'
  tags: tags
  sku: {
    name: 'F1'
    tier: 'Free'
  }
  properties: {
    reserved: true
  }
}

resource webApp 'Microsoft.Web/sites@2023-12-01' = {
  name: webAppName
  location: location
  kind: 'app,linux'
  tags: tags
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    // App Settings (including secrets) are intentionally managed outside Bicep
    // so declarative infrastructure runs never overwrite or expose credentials.
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|10.0'
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      http20Enabled: true
    }
  }
}

resource oidcIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: oidcIdentityName
  location: location
  tags: tags
}

resource githubMainFederatedCredential 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31' = {
  parent: oidcIdentity
  name: 'github-main'
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: githubFederatedSubject
    audiences: [
      'api://AzureADTokenExchange'
    ]
  }
}

resource webAppDeployRoleAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(webApp.id, oidcIdentity.id, websiteContributorRoleId)
  scope: webApp
  properties: {
    principalId: oidcIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: websiteContributorRoleId
  }
}

output webAppDefaultHostName string = webApp.properties.defaultHostName
output appServicePlanId string = appServicePlan.id
output oidcIdentityId string = oidcIdentity.id
