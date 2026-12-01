# Puente de la oficina 2 (Magdaleno, Cursor). No abre los repos de Alan.
# Reclama folios aprobados, los ejecuta con ejecutar_orden_cursor.py y REPORTA el resultado a la API.
param(
    [string]$Api = "http://localhost:5180",
    [string]$Secret = $env:OFIA_BRIDGE_SECRET
)

if ([string]::IsNullOrWhiteSpace($Secret)) {
    Write-Error "Falta el secreto del puente. Definelo en OFIA_BRIDGE_SECRET. No va en el repo."
    exit 1
}

$oficina = 2
$runner = Join-Path $PSScriptRoot "ejecutar_orden_cursor.py"
Write-Host "Puente Magdaleno -> $Api oficina $oficina"

function Send-Reporte($t, [string]$estatus, [bool]$ok, [string]$zona, [string]$anim, [string]$pensamiento, [string]$rama, [string]$wt, [string]$sql, [string]$resumen) {
    $reporte = @{
        iIdOficina = $oficina
        vchBridgeSecret = $Secret
        iIdPropuesta = $t.iIdPropuesta
        vchCodigoAgente = $t.vchCodigoAgente
        vchEstatus = $estatus
        vchZonaActual = $zona
        vchEstadoAnimacion = $anim
        nvchPensamientoActual = $pensamiento
        vchRamaGit = $rama
        nvchRutaWorktree = $wt
        nvchRutaScriptSqlPendiente = $sql
        bCompilacionExitosa = $ok
        nvchResumenEjecucion = $resumen
    } | ConvertTo-Json -Depth 5
    Invoke-RestMethod -Method Post -Uri "$Api/api/Propuesta/PostReportarResultadoBridge" -ContentType "application/json" -Body $reporte | Out-Null
}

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
                $marca = [regex]::Match([string]$t.nvchPlanMaestroMarkdown, 'Repo \(solo lectura[^)]*\): `?([^`\r\n]+)`?')
                if ($marca.Success) { $repo = $marca.Groups[1].Value.Trim() }
            }
            if (-not $repo) { $repo = $t.nvchRutaArchivoPlan }
            if (-not $repo) { $repo = "" }

            $bloqueado = $repo.StartsWith("D:\Proyectos") -or $repo -like "*\OficinaIA\*" -or $repo -like "*\GeoConecta*"
            if ($bloqueado -or $t.bSoloLectura -or $t.vchCodigoAgente -eq "agente-geoconecta") {
                Send-Reporte $t "ERROR_COMPILACION" $false "SALA_VIDEOJUEGOS" "PLAYING_GAMES" "Ese repo no se abre desde esta oficina." "" "" "" "Repo bloqueado o de solo lectura para la Oficina 2."
            } else {
                $plan = Join-Path $env:TEMP "plan_$($t.vchFolio).md"
                Set-Content -Path $plan -Value $t.nvchPlanMaestroMarkdown -Encoding UTF8
                $salida = (& python $runner --folio $t.vchFolio --repo "$repo" --agente $t.vchCodigoAgente --titulo $t.nvchTitulo --plan-file $plan --nota-patron "$($t.nvchNotaPatron)" 2>&1 | Out-String)
                Remove-Item $plan -Force -ErrorAction SilentlyContinue

                $ok = $false; $rama = ""; $wt = ""; $sql = ""; $resumen = $salida.Substring([Math]::Max(0, $salida.Length - 800))
                $m = [regex]::Match($salida, "===RESULT_JSON_START===\s*(\{[\s\S]*?\})\s*===RESULT_JSON_END===")
                if ($m.Success) {
                    $p = $m.Groups[1].Value | ConvertFrom-Json
                    $ok = [bool]$p.ok; $rama = $p.branch; $wt = $p.worktree; $sql = $p.sql_file; $resumen = $p.summary
                }
                $estatus = if ($ok) { "EN_REVISION_PATRON" } else { "ERROR_COMPILACION" }
                $zona = if ($ok) { "OFICINA_PATRON" } else { "SALA_VIDEOJUEGOS" }
                $anim = if ($ok) { "WAITING_APPROVAL" } else { "PLAYING_GAMES" }
                $pens = if ($ok) { "En guardia en Direccion esperando que Magdaleno pruebe $($t.vchFolio) antes de cerrar el caso." } else { "Revisando el detalle de $($t.vchFolio) en su worktree." }
                Send-Reporte $t $estatus $ok $zona $anim $pens $rama $wt $sql $resumen
            }
        }
    } catch {
        Write-Host $_.Exception.Message
    }
    Start-Sleep -Seconds 20
}
