# Puente de la oficina 2 (Magdaleno). No abre los repos de Alan.
param(
    [string]$Api = "http://localhost:5180",
    [string]$Secret = $env:OFIA_BRIDGE_SECRET
)

if ([string]::IsNullOrWhiteSpace($Secret)) {
    Write-Error "Falta el secreto del puente. Definelo en OFIA_BRIDGE_SECRET. No va en el repo."
    exit 1
}

$oficina = 2
$raiz = "C:\AgenteConecta"
$runner = Join-Path $PSScriptRoot "ejecutar_orden_cursor.py"
Write-Host "Puente Magdaleno -> $Api oficina $oficina"

while ($true) {
    try {
        $latido = @{
            iIdOficina = $oficina
            nvchHostBridge = $env:COMPUTERNAME
            vchBridgeSecret = $Secret
            Agentes = @()
        } | ConvertTo-Json
        Invoke-RestMethod -Method Post -Uri "$Api/api/Propuesta/PostLatidoBridge" -ContentType "application/json" -Body $latido -TimeoutSec 20 | Out-Null

        $reclamoBody = @{ iIdOficina = $oficina; nvchHostBridge = $env:COMPUTERNAME; vchBridgeSecret = $Secret } | ConvertTo-Json
        $claim = Invoke-RestMethod -Method Post -Uri "$Api/api/Propuesta/PostReclamarTrabajoBridge" -ContentType "application/json" -Body $reclamoBody -TimeoutSec 20
        if ($claim.isSuccess -and $claim.data -and $claim.data.iIdPropuesta -gt 0) {
            $t = $claim.data
            $repo = $t.nvchRutaRepositorio
            if (-not $repo -and $t.nvchPlanMaestroMarkdown) {
                $marca = [regex]::Match([string]$t.nvchPlanMaestroMarkdown, 'Repo \(solo lectura en la patrulla\): (.+)')
                if ($marca.Success) { $repo = $marca.Groups[1].Value.Trim() }
            }
            if (-not $repo) { $repo = $t.nvchRutaArchivoPlan }
            if (-not $repo) { $repo = "" }
            $bloqueado = $repo.StartsWith("D:\Proyectos") -or $repo -like "*\OficinaIA\*" -or $repo -like "*\GeoConecta\*"
            if ($bloqueado -or $t.bSoloLectura) {
                $reporte = @{
                    iIdOficina = $oficina
                    vchBridgeSecret = $Secret
                    iIdPropuesta = $t.iIdPropuesta
                    vchCodigoAgente = $t.vchCodigoAgente
                    vchEstatus = "ERROR_COMPILACION"
                    vchZonaActual = "CUBICULO"
                    vchEstadoAnimacion = "IDLE"
                    nvchPensamientoActual = "Ese repo no se abre desde esta oficina."
                    bCompilacionExitosa = $false
                    nvchResumenEjecucion = "Repo bloqueado o solo lectura."
                } | ConvertTo-Json
                Invoke-RestMethod -Method Post -Uri "$Api/api/Propuesta/PostReportarResultadoBridge" -ContentType "application/json" -Body $reporte | Out-Null
            } else {
                $plan = Join-Path $env:TEMP "plan_$($t.vchFolio).md"
                Set-Content -Path $plan -Value $t.nvchPlanMaestroMarkdown -Encoding UTF8
                & python $runner --folio $t.vchFolio --repo $repo --agente $t.vchCodigoAgente --titulo $t.nvchTitulo --plan-file $plan
                Remove-Item $plan -Force -ErrorAction SilentlyContinue
            }
        }
    } catch {
        Write-Host $_.Exception.Message
    }
    Start-Sleep -Seconds 20
}
