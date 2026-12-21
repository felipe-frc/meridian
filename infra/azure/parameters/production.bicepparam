using '../main.bicep'

param location = 'brazilsouth'
param appServicePlanName = 'meridian-plan'
param webAppName = 'meridian-gfi-api'
param oidcIdentityName = 'meridian-github-oidc'
param githubFederatedSubject = 'repo:felipe-frc@186477800/meridian@1210596643:ref:refs/heads/main'
param tags = {
  project: 'meridian'
  env: 'production'
}
