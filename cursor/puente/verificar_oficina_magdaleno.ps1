# Diagnóstico e Instalación Guiada — Oficina 2 (Magdaleno · C:\AgenteConecta · Cursor CLI)
# Uso en PowerShell desde la PC de Magdaleno:
#   powershell -ExecutionPolicy Bypass -File .\verificar_oficina_magdaleno.ps1

$ErrorActionPreference = "Continue"

Write-Host ""
Write-Host "=======================================================================" -ForegroundColor Cyan
Write-Host " VERIFICADOR AUTOMATICO - OFICINA 2 (C:\AgenteConecta + CURSOR CLI)" -ForegroundColor Cyan
Write-Host "=======================================================================" -ForegroundColor Cyan
Write-Host ""

$errores = 0
$raiz = "C:\AgenteConecta"

function Check-Step([bool]$ok, [string]$titulo, [string]$solucion = "") {
    if ($ok) {
        Write-Host " [OK]    $titulo" -ForegroundColor Green
    } else {
        $script:errores++
        Write-Host " [FALTA] $titulo" -ForegroundColor Red
        if ($solucion) {
            Write-Host "         -> Como resolverlo: $solucion" -ForegroundColor Yellow
        }
    }
}

# 1. Raiz y worktrees permanentes
New-Item -ItemType Directory -Force -Path "$raiz\.worktrees" | Out-Null
Check-Step (Test-Path "$raiz\.worktrees") "Carpeta de worktrees permanentes: $raiz\.worktrees"

$agentesRepo = @(
    "$raiz\AgentesConecta\AgentesConecta\agentes",
    "$raiz\AgentesConecta\agentes",
    "$raiz\agentes",
    "$raiz\Agentes"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

Check-Step ($null -ne $agentesRepo) `
    "Central de Agentes detectada: $($agentesRepo ?? 'No encontrada')" `
    "Haz git pull en C:\AgenteConecta\AgentesConecta."

# 2. Autodescubrimiento real de carpetas de proyectos dentro de C:\AgenteConecta
Write-Host ""
Write-Host "--- Autodescubrimiento de Proyectos en C:\AgenteConecta ---" -ForegroundColor Cyan

$ignorar = @(".worktrees", ".playwright-mcp", ".cursor", ".git", ".vs", "OficinaIA", "Oficina-IA-Conecta", "AgentesConecta", "Agentes", "agentes", "bin", "obj", "node_modules")
$carpetasCandidatas = New-Object System.Collections.Generic.List[string]

function Scan-Dirs([string]$dir, [int]$depth) {
    if ($depth -gt 3 -or -not (Test-Path $dir)) { return }
    foreach ($sub in (Get-ChildItem -Path $dir -Directory -ErrorAction SilentlyContinue)) {
        if ($sub.Name.StartsWith(".") -or ($ignorar -contains $sub.Name) -or ($sub.Name -match "GeoConecta")) { continue }
        $tieneGit = (Test-Path (Join-Path $sub.FullName ".git"))
        if ($tieneGit) {
            $carpetasCandidatas.Add($sub.FullName)
        } else {
            Scan-Dirs $sub.FullName ($depth + 1)
            $tieneHijoGit = $carpetasCandidatas | Where-Object { $_.StartsWith($sub.FullName + "\") }
            if (-not $tieneHijoGit) {
                $esProy = (Get-ChildItem -Path $sub.FullName -Filter "*.sln*" -ErrorAction SilentlyContinue) `
                    -or (Get-ChildItem -Path $sub.FullName -Filter "*.csproj" -ErrorAction SilentlyContinue) `
                    -or (Test-Path (Join-Path $sub.FullName "package.json")) `
                    -or (Test-Path (Join-Path $sub.FullName "index.html"))
                if ($esProy) { $carpetasCandidatas.Add($sub.FullName) }
            }
        }
    }
}

Scan-Dirs $raiz 0

$agentesEsperados = @(
    @{ Codigo = "agente-conectanegocios"; Etiqueta = "ConectaNegocios";              Patron = { param($p) ($p -match "negocio") -and ($p -notmatch "front|landing") } },
    @{ Codigo = "agente-conectalanding";  Etiqueta = "Landing / FrontPage";          Patron = { param($p) ($p -match "front|landing") } },
    @{ Codigo = "agente-conectacontrol";  Etiqueta = "ConectaControl";               Patron = { param($p) ($p -match "control") } },
    @{ Codigo = "agente-santiagoia";      Etiqueta = "SantiagoIA";                   Patron = { param($p) ($p -match "santiago") } },
    @{ Codigo = "agente-qa-e2e";          Etiqueta = "E2E / PruebasE2E";             Patron = { param($p) ($p -match "e2e|test") } },
    @{ Codigo = "agente-plantilla";       Etiqueta = "TemplatePWA / PlantillaPWA";   Patron = { param($p) ($p -match "template|plantilla") } }
)

foreach ($ag in $agentesEsperados) {
    $matchesAg = $carpetasCandidatas | Where-Object { & $ag.Patron $_.ToLowerInvariant() }
    $conGit = $matchesAg | Where-Object { Test-Path (Join-Path $_ ".git") } | Select-Object -First 1
    if ($conGit) {
        Check-Step $true "$($ag.Codigo) ($($ag.Etiqueta)) -> $conGit [.git OK]"
    } else {
        $sinGit = $matchesAg | Select-Object -First 1
        if ($sinGit) {
            Check-Step $false "$($ag.Codigo) ($($ag.Etiqueta)) -> $sinGit [CARPETA ENCONTRADA PERO SIN .git]" `
                "Entra a '$sinGit' y clónala con git clone (o ejecuta: git init ; git add -A ; git commit -m 'init') para que Git Worktree funcione."
        } else {
            Check-Step $false "$($ag.Codigo) ($($ag.Etiqueta)) -> No se encontro carpeta dentro de C:\AgenteConecta" `
                "Clona el repositorio correspondiente dentro de C:\AgenteConecta\Conecta\ (o E2E / Metodologia)."
        }
    }
}

# 3. Herramientas base
Write-Host ""
Write-Host "--- Herramientas de Compilacion y Runtime ---" -ForegroundColor Cyan
Check-Step ($null -ne (Get-Command git -ErrorAction SilentlyContinue)) "Git instalado en PATH" "Instala Git for Windows."
Check-Step ($null -ne (Get-Command dotnet -ErrorAction SilentlyContinue)) ".NET SDK instalado en PATH" "Instala .NET 9 y .NET 10 SDK."
Check-Step ($null -ne (Get-Command python -ErrorAction SilentlyContinue)) "Python 3 instalado en PATH" "Instala Python 3.11+ y marca 'Add Python to PATH'."

# 4. Cursor CLI + Sesion Autenticada
Write-Host ""
Write-Host "--- Cursor CLI y Sesion Activa ---" -ForegroundColor Cyan
$cursorCandidatos = @(
    (Get-Command cursor-agent -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
    (Get-Command agent -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -ErrorAction SilentlyContinue),
    "$env:LOCALAPPDATA\Programs\cursor\resources\app\bin\cursor-agent.cmd",
    "$env:LOCALAPPDATA\cursor-agent\cursor-agent.exe"
) | Where-Object { $_ -and (Test-Path $_) }

$roamingCli = Join-Path $env:APPDATA "Cursor\User\globalStorage\anysphere.cursor-agent-worker\agent-cli"
if (-not $cursorCandidatos -and (Test-Path $roamingCli)) {
    $ps1 = Get-ChildItem -Path $roamingCli -Recurse -Filter "cursor-agent.ps1" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    if ($ps1) { $cursorCandidatos = @($ps1.FullName) }
}

$cliBin = $cursorCandidatos | Select-Object -First 1
Check-Step ($null -ne $cliBin) `
    "Binario Cursor CLI detectado: $($cliBin ?? 'No encontrado')" `
    "Abre Cursor IDE -> Ctrl+Shift+P -> 'Install cursor-agent command' o instala Cursor CLI."

if ($cliBin) {
    $authOut = ""
    if ($cliBin.EndsWith(".ps1")) {
        $authOut = (& powershell -NoProfile -ExecutionPolicy Bypass -File $cliBin status 2>&1 | Out-String)
    } else {
        $authOut = (& $cliBin status 2>&1 | Out-String)
    }
    $sinLogin = $authOut -match "Authentication required|not logged in|Please run 'agent login'"
    Check-Step (-not $sinLogin) `
        "Sesion autenticada en Cursor CLI" `
        "Abre PowerShell y ejecuta: agent login   (o cursor-agent login) para iniciar sesion."
}

Write-Host ""
if ($errores -eq 0) {
    Write-Host "TODO EN VERDE: C:\AgenteConecta esta 100% listo para trabajar con OficinaIA." -ForegroundColor Green
} else {
    Write-Host "ATENCION: Revisa los $errores punto(s) marcados en amarillo arriba." -ForegroundColor Yellow
}
Write-Host ""
