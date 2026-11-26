<#
.SYNOPSIS
    Empaqueta y publica OficinaIA (Hosted Blazor WASM + API + SignalR tiempo real) en Azure App Service.
.EXAMPLE
    .\desplegar_azure.ps1 -ResourceGroup "rg-conecta" -WebAppName "oficinaia-alan"
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$ResourceGroup,

    [Parameter(Mandatory = $true)]
    [string]$WebAppName
)

$ErrorActionPreference = "Stop"
$projPath = Join-Path $PSScriptRoot "OficinaIA\OficinaIA.API\OficinaIA.API.csproj"
$pubDir   = Join-Path $PSScriptRoot "publish_azure"
$zipFile  = Join-Path $PSScriptRoot "publish_azure.zip"

Write-Host "1/4 Compilando OficinaIA (API + Blazor PWA Hosted + SignalR) en Release..." -ForegroundColor Cyan
if (Test-Path $pubDir) { Remove-Item $pubDir -Recurse -Force }
if (Test-Path $zipFile) { Remove-Item $zipFile -Force }

dotnet publish $projPath -c Release -o $pubDir

Write-Host "2/4 Habilitando WebSockets (60 FPS SignalR) y AlwaysOn (Patrulla 24/7) en Azure App Service..." -ForegroundColor Cyan
az webapp config set --resource-group $ResourceGroup --name $WebAppName --web-sockets-enabled true --always-on true | Out-Null

Write-Host "3/4 Creando paquete ZIP de despliegue..." -ForegroundColor Cyan
Compress-Archive -Path "$pubDir\*" -DestinationPath $zipFile -Force

Write-Host "4/4 Desplegando en https://$WebAppName.azurewebsites.net ..." -ForegroundColor Cyan
az webapp deploy --resource-group $ResourceGroup --name $WebAppName --src-path $zipFile --type zip

Write-Host "¡Listo Patrón! Tu oficina en tiempo real está publicada en: https://$WebAppName.azurewebsites.net" -ForegroundColor Green
