using './main.bicep'

param applicationName = 'websockets'
param environmentName = 'prod'
param location = 'eastus2'
param locationCode = 'eus2'
param additionalTags = {
  purpose: 'educational-demo'
}
