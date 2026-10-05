targetScope = 'resourceGroup'

@description('Azure region for the application.')
param location string = resourceGroup().location
@description('Commit-tagged API image, for example ghcr.io/org/signaldesk:sha.')
param apiImage string
@description('Commit-tagged frontend image, for example ghcr.io/org/signaldesk-frontend:sha.')
param frontendImage string
param ghcrUsername string
@secure()
param ghcrPassword string
@secure()
param postgresConnection string
@secure()
param redisConnection string
param rabbitHost string
param rabbitPort string = '5672'
param rabbitUsername string
@secure()
param rabbitPassword string
param openSearchUrl string
@secure()
param jwtSigningKey string
param smtpHost string
param smtpPort string = '587'
param smtpUsername string
@secure()
param smtpPassword string
param smtpFromAddress string
@secure()
param inboundEmailSharedSecret string
@description('OTLP endpoint for metrics and traces. Leave empty to disable export.')
param otelEndpoint string = ''
param environmentName string = 'signaldesk-staging'
@description('ASP.NET Core environment name for the API.')
param aspnetcoreEnvironment string = 'Staging'
@description('Container App name for the API.')
param apiAppName string = 'signaldesk-api'
@description('Container App name for the frontend.')
param frontendAppName string = 'signaldesk-frontend'
@description('Container App name for background workers.')
param workerAppName string = 'signaldesk-worker'

var storageName = take(toLower('sd${uniqueString(resourceGroup().id, environmentName)}'), 24)
var apiName = apiAppName
var frontendName = frontendAppName
var workerName = workerAppName
var sharedAppEnvironment = [
  { name: 'ConnectionStrings__Postgres', secretRef: 'postgres' }
  { name: 'ConnectionStrings__Redis', secretRef: 'redis' }
  { name: 'RabbitMQ__Host', value: rabbitHost }
  { name: 'RabbitMQ__Port', value: rabbitPort }
  { name: 'RabbitMQ__Username', value: rabbitUsername }
  { name: 'RabbitMQ__Password', secretRef: 'rabbit-password' }
  { name: 'OpenSearch__Url', value: openSearchUrl }
  { name: 'Authentication__Jwt__SigningKey', secretRef: 'jwt-signing-key' }
  { name: 'Email__Smtp__Host', value: smtpHost }
  { name: 'Email__Smtp__Port', value: smtpPort }
  { name: 'Email__Smtp__Username', value: smtpUsername }
  { name: 'Email__Smtp__Password', secretRef: 'smtp-password' }
  { name: 'Email__Smtp__FromAddress', value: smtpFromAddress }
  { name: 'Email__Inbound__SharedSecret', secretRef: 'inbound-email-secret' }
  { name: 'OTEL_EXPORTER_OTLP_ENDPOINT', value: otelEndpoint }
  { name: 'DataProtection__Path', value: '/app/data/protection-keys' }
]

resource logAnalytics 'Microsoft.OperationalInsights/workspaces@2022-10-01' = {
  name: '${environmentName}-logs'
  location: location
  properties: { retentionInDays: 30, sku: { name: 'PerGB2018' } }
}

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageName
  location: location
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowBlobPublicAccess: false
    allowSharedKeyAccess: true
  }
}

resource fileService 'Microsoft.Storage/storageAccounts/fileServices@2023-05-01' = {
  parent: storage
  name: 'default'
}

resource attachmentShare 'Microsoft.Storage/storageAccounts/fileServices/shares@2023-05-01' = {
  parent: fileService
  name: 'attachments'
  properties: { shareQuota: 20, enabledProtocols: 'SMB' }
}

resource protectionShare 'Microsoft.Storage/storageAccounts/fileServices/shares@2023-05-01' = {
  parent: fileService
  name: 'protection-keys'
  properties: { shareQuota: 1, enabledProtocols: 'SMB' }
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: environmentName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logAnalytics.properties.customerId
        sharedKey: logAnalytics.listKeys().primarySharedKey
      }
    }
  }
}

resource attachmentStorage 'Microsoft.App/managedEnvironments/storages@2024-03-01' = {
  parent: environment
  name: 'attachments'
  properties: {
    azureFile: {
      accountName: storage.name
      accountKey: storage.listKeys().keys[0].value
      shareName: attachmentShare.name
      accessMode: 'ReadWrite'
    }
  }
}

resource protectionStorage 'Microsoft.App/managedEnvironments/storages@2024-03-01' = {
  parent: environment
  name: 'protection-keys'
  properties: {
    azureFile: {
      accountName: storage.name
      accountKey: storage.listKeys().keys[0].value
      shareName: protectionShare.name
      accessMode: 'ReadWrite'
    }
  }
}

resource api 'Microsoft.App/containerApps@2024-03-01' = {
  name: apiName
  location: location
  identity: { type: 'SystemAssigned' }
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      activeRevisionsMode: 'Single'
      registries: [{ server: 'ghcr.io', username: ghcrUsername, passwordSecretRef: 'ghcr-password' }]
      secrets: [
        { name: 'ghcr-password', value: ghcrPassword }
        { name: 'postgres', value: postgresConnection }
        { name: 'redis', value: redisConnection }
        { name: 'rabbit-password', value: rabbitPassword }
        { name: 'jwt-signing-key', value: jwtSigningKey }
        { name: 'smtp-password', value: smtpPassword }
        { name: 'inbound-email-secret', value: inboundEmailSharedSecret }
      ]
      ingress: { external: false, targetPort: 8080, transport: 'auto', allowInsecure: false }
    }
    template: {
      containers: [{
        name: 'signaldesk-api'
        image: apiImage
        resources: { cpu: 1, memory: '2Gi' }
        env: concat([
          { name: 'ASPNETCORE_ENVIRONMENT', value: aspnetcoreEnvironment }
          { name: 'ASPNETCORE_HTTP_PORTS', value: '8080' }
          { name: 'BackgroundWorkers__Enabled', value: 'false' }
        ], sharedAppEnvironment)
        volumeMounts: [
          { volumeName: 'attachments', mountPath: '/app/data/attachments' }
          { volumeName: 'protection-keys', mountPath: '/app/data/protection-keys' }
        ]
        probes: [
          { type: 'Liveness', httpGet: { path: '/', port: 8080 }, initialDelaySeconds: 10, periodSeconds: 30 }
          { type: 'Readiness', httpGet: { path: '/health/ready', port: 8080 }, initialDelaySeconds: 10, periodSeconds: 15 }
        ]
      }]
      volumes: [
        { name: 'attachments', storageType: 'AzureFile', storageName: attachmentStorage.name }
        { name: 'protection-keys', storageType: 'AzureFile', storageName: protectionStorage.name }
      ]
      scale: { minReplicas: 1, maxReplicas: 3 }
    }
  }
}

resource worker 'Microsoft.App/containerApps@2024-03-01' = {
  name: workerName
  location: location
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      activeRevisionsMode: 'Single'
      registries: [{ server: 'ghcr.io', username: ghcrUsername, passwordSecretRef: 'ghcr-password' }]
      secrets: [
        { name: 'ghcr-password', value: ghcrPassword }
        { name: 'postgres', value: postgresConnection }
        { name: 'redis', value: redisConnection }
        { name: 'rabbit-password', value: rabbitPassword }
        { name: 'jwt-signing-key', value: jwtSigningKey }
        { name: 'smtp-password', value: smtpPassword }
        { name: 'inbound-email-secret', value: inboundEmailSharedSecret }
      ]
    }
    template: {
      containers: [{
        name: 'signaldesk-worker'
        image: apiImage
        resources: { cpu: 1, memory: '2Gi' }
        env: concat([
          { name: 'ASPNETCORE_ENVIRONMENT', value: aspnetcoreEnvironment }
          { name: 'ASPNETCORE_HTTP_PORTS', value: '8080' }
          { name: 'BackgroundWorkers__Enabled', value: 'true' }
        ], sharedAppEnvironment)
        volumeMounts: [
          { volumeName: 'attachments', mountPath: '/app/data/attachments' }
          { volumeName: 'protection-keys', mountPath: '/app/data/protection-keys' }
        ]
        probes: [
          { type: 'Liveness', httpGet: { path: '/', port: 8080 }, initialDelaySeconds: 10, periodSeconds: 30 }
          { type: 'Readiness', httpGet: { path: '/health/ready', port: 8080 }, initialDelaySeconds: 10, periodSeconds: 15 }
        ]
      }]
      volumes: [
        { name: 'attachments', storageType: 'AzureFile', storageName: attachmentStorage.name }
        { name: 'protection-keys', storageType: 'AzureFile', storageName: protectionStorage.name }
      ]
      scale: { minReplicas: 1, maxReplicas: 1 }
    }
  }
  dependsOn: [api]
}

resource frontend 'Microsoft.App/containerApps@2024-03-01' = {
  name: frontendName
  location: location
  properties: {
    managedEnvironmentId: environment.id
    configuration: {
      activeRevisionsMode: 'Single'
      registries: [{ server: 'ghcr.io', username: ghcrUsername, passwordSecretRef: 'ghcr-password' }]
      secrets: [{ name: 'ghcr-password', value: ghcrPassword }]
      ingress: { external: true, targetPort: 80, transport: 'auto', allowInsecure: false }
    }
    template: {
      containers: [{
        name: 'signaldesk-frontend'
        image: frontendImage
        resources: { cpu: json('0.25'), memory: '0.5Gi' }
        env: [{ name: 'API_UPSTREAM', value: apiName }]
      }]
      scale: { minReplicas: 1, maxReplicas: 2 }
    }
  }
  dependsOn: [api]
}

output apiName string = api.name
output frontendUrl string = 'https://${frontend.properties.configuration.ingress.fqdn}'
