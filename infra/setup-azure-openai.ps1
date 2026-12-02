<#
.SYNOPSIS
  Creates the Azure OpenAI resources StockAdvisor needs and writes the connection
  settings into StockAlertAgent.Functions/local.settings.json (which git ignores).

.DESCRIPTION
  1. Resource group            rg-stockadvisor (East US 2)
  2. Azure OpenAI resource     S0, with a custom subdomain (needed for the v1 API)
  3. Model deployment          gpt-5.4-mini, Global Standard, 20K tokens/minute cap
  4. local.settings.json       adds AzureOpenAI__Endpoint/ApiKey/Deployment and removes
                               the retired GithubModels__* settings (a backup is saved first)

  Billing is pay-per-token. The API key is never printed.

.EXAMPLE
  ./infra/setup-azure-openai.ps1
#>
param(
    [string]$ResourceGroup = "rg-stockadvisor",
    [string]$Location      = "eastus2",
    # Must be globally unique; it becomes https://<name>.openai.azure.com/
    [string]$AccountName   = "stockadvisor-aoai-$(Get-Random -Minimum 1000 -Maximum 9999)",
    [string]$Deployment    = "gpt-5.4-mini",
    [string]$ModelName     = "gpt-5.4-mini",
    [string]$ModelVersion  = "2026-03-17",
    [int]$CapacityK        = 20,
    [string]$SettingsPath  = (Join-Path $PSScriptRoot "..\StockAlertAgent.Functions\local.settings.json")
)

$ErrorActionPreference = "Stop"

function Invoke-Az {
    # Runs an az command and stops the script if it fails. Deliberately has no param()
    # block: a simple function passes flags like -o straight through via $args, while an
    # advanced function would try to bind them to PowerShell's own common parameters.
    $out = & az @args
    if ($LASTEXITCODE -ne 0) { throw "az $($args[0..2] -join ' ') failed (exit $LASTEXITCODE)." }
    return $out
}

Write-Host "Subscription: $(Invoke-Az account show --query name -o tsv)"

Write-Host "1/4 Creating resource group $ResourceGroup in $Location..."
Invoke-Az group create --name $ResourceGroup --location $Location -o none

Write-Host "2/4 Creating Azure OpenAI resource $AccountName..."
Invoke-Az cognitiveservices account create `
    --name $AccountName --resource-group $ResourceGroup --location $Location `
    --kind OpenAI --sku S0 --custom-domain $AccountName --yes -o none

Write-Host "3/4 Deploying $ModelName ($ModelVersion) as '$Deployment'..."
Invoke-Az cognitiveservices account deployment create `
    --name $AccountName --resource-group $ResourceGroup `
    --deployment-name $Deployment `
    --model-name $ModelName --model-version $ModelVersion --model-format OpenAI `
    --sku-name GlobalStandard --sku-capacity $CapacityK -o none

$endpoint = Invoke-Az cognitiveservices account show `
    --name $AccountName --resource-group $ResourceGroup --query properties.endpoint -o tsv
$key = Invoke-Az cognitiveservices account keys list `
    --name $AccountName --resource-group $ResourceGroup --query key1 -o tsv

Write-Host "4/4 Updating $SettingsPath..."
$SettingsPath = (Resolve-Path $SettingsPath).Path
Copy-Item $SettingsPath "$SettingsPath.bak" -Force
$settings = Get-Content $SettingsPath -Raw | ConvertFrom-Json
$values = $settings.Values

foreach ($old in @("GithubModels__Token", "GithubModels__Endpoint", "GithubModels__ModelId")) {
    if ($values.PSObject.Properties[$old]) { $values.PSObject.Properties.Remove($old) }
}
$values | Add-Member -Force -NotePropertyName "AzureOpenAI__Endpoint"   -NotePropertyValue $endpoint
$values | Add-Member -Force -NotePropertyName "AzureOpenAI__ApiKey"     -NotePropertyValue $key
$values | Add-Member -Force -NotePropertyName "AzureOpenAI__Deployment" -NotePropertyValue $Deployment

$settings | ConvertTo-Json -Depth 10 | Set-Content $SettingsPath -Encoding utf8

Write-Host ""
Write-Host "Done."
Write-Host "  Endpoint:   $endpoint"
Write-Host "  Deployment: $Deployment"
Write-Host "  Settings:   $SettingsPath (backup: $SettingsPath.bak)"
Write-Host "  To delete everything later: az group delete --name $ResourceGroup"
