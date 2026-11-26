<#
.SYNOPSIS
    Puente Saliente Local (PC de Alan -> Conecta Software Oficina en Azure o Local) conectado en vivo
    al motor real de Antigravity CLI (agy.exe) mediante ejecutar_orden_agy.py.
    En cuanto das clic en "✅ Aprobar" en el juego 3D o en tu correo, reclama la orden,
    abre un Git Worktree limpio, lanza a Antigravity en modo autónomo a escribir todos los .cs/.razor/.sql,
    compila con dotnet build y reporta en tiempo real cada avance al mundo 3D.
.EXAMPLE
    .\iniciar_puente_local.ps1 -AzureUrl "https://conecta-oficina.azurewebsites.net"
#>
param(
    [Parameter(Mandatory = $true)]
    [string]$AzureUrl,

    [string]$BridgeSecret = "OFIA-LOCAL-BRIDGE-2026"
)

$baseUrl = $AzureUrl.TrimEnd('/')
$hostName = $env:COMPUTERNAME
$proyectosRoot = if ($env:PROYECTOS_ROOT) { $env:PROYECTOS_ROOT } else { Split-Path $PSScriptRoot -Parent }
$runnerPy = Join-Path $proyectosRoot "agentes\herramientas\ejecutar_orden_agy.py"

Write-Host "=== Puente Local Conecta Software Oficina -> Antigravity CLI ($baseUrl | Host: $hostName) ===" -ForegroundColor Green

while ($true) {
    try {
        $latidoBody = @{ nvchHostBridge = $hostName; vchBridgeSecret = $BridgeSecret } | ConvertTo-Json
        $claim = Invoke-RestMethod -Method Post -Uri "$baseUrl/api/Propuesta/PostReclamarTrabajoBridge" -ContentType "application/json" -Body $latidoBody -TimeoutSec 20

        if ($claim.isSuccess -and $claim.data -and $claim.data.iIdPropuesta -gt 0) {
            $t = $claim.data
            Write-Host "`n[🚀 ORDEN APROBADA POR EL PATRÓN] Folio: $($t.vchFolio) | Agente: $($t.vchCodigoAgente) | Proyecto: $($t.nvchProyecto)" -ForegroundColor Yellow

            $tmpPlan = Join-Path $env:TEMP "plan_$($t.vchFolio).md"
            Set-Content -Path $tmpPlan -Value $t.nvchPlanMaestroMarkdown -Encoding UTF8

            $output = & python $runnerPy `
                --propuesta-id $t.iIdPropuesta `
                --folio "$($t.vchFolio)" `
                --agente "$($t.vchCodigoAgente)" `
                --proyecto "$($t.nvchProyecto)" `
                --titulo "$($t.nvchTitulo)" `
                --plan-file "$tmpPlan" `
                --nota-patron "$($t.nvchNotaPatron)" `
                --api-url "$baseUrl" `
                --bridge-secret "$BridgeSecret" 2>&1 | Out-String

            Remove-Item $tmpPlan -Force -ErrorAction SilentlyContinue

            $rama = "agentes/$($t.vchCodigoAgente.Replace('agente-',''))/$($t.vchFolio.ToLower())"
            $wtDir = Join-Path $proyectosRoot ".worktrees\$($t.vchFolio)"
            $sqlFile = ""
            $okBuild = $true
            $resumen = "Ejecutado con Antigravity CLI desde $hostName."

            if ($output -match "===RESULT_JSON_START===\s*(\{[\s\S]*?\})\s*===RESULT_JSON_END===") {
                $parsed = $Matches[1] | ConvertFrom-Json
                $okBuild = [bool]$parsed.ok
                $rama = $parsed.branch
                $wtDir = $parsed.worktree
                $sqlFile = $parsed.sql_file
                $resumen = $parsed.summary
            } else {
                $resumen = $output.Substring([Math]::Max(0, $output.Length - 800))
            }

            $reportBody = @{
                vchBridgeSecret = $BridgeSecret
                iIdPropuesta = $t.iIdPropuesta
                vchCodigoAgente = $t.vchCodigoAgente
                vchEstatus = if ($okBuild) { "COMPILADO_LISTO" } else { "ERROR_COMPILACION" }
                vchZonaActual = if ($okBuild) { "SALA_VIDEOJUEGOS" } else { "CUBICULO" }
                vchEstadoAnimacion = if ($okBuild) { "PLAYING_GAMES" } else { "TYPING" }
                nvchPensamientoActual = if ($okBuild) { "¡Terminé y compilé $($t.vchFolio) con Antigravity en rama $rama! A festejar al Arcade 🎮🏆" } else { "Revisando detalle de compilación en worktree $($t.vchFolio)..." }
                vchRamaGit = $rama
                nvchRutaWorktree = $wtDir
                nvchRutaScriptSqlPendiente = $sqlFile
                bCompilacionExitosa = $okBuild
                nvchResumenEjecucion = $resumen
            } | ConvertTo-Json -Depth 5

            Invoke-RestMethod -Method Post -Uri "$baseUrl/api/Propuesta/PostReportarResultadoBridge" -ContentType "application/json" -Body $reportBody | Out-Null
            Write-Host "[✅ FINALIZADO] Antigravity terminó $($t.vchFolio) -> Rama: $rama" -ForegroundColor Green
        }
    }
    catch {
        Write-Host "[Esperando conexión con Oficina...] $($_.Exception.Message)" -ForegroundColor DarkGray
    }

    Start-Sleep -Seconds 12
}
