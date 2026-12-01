#!/usr/bin/env python3
"""Runner de la oficina de Magdaleno (Oficina 2, Cursor CLI) con Worktree Permanente por Agente.

- Un solo worktree fijo por agente: <RAIZ>\\.worktrees\\<codigo-agente> (rama worktree/<short>).
- Acepta repos en C:\\ReposGithub\\* y C:\\AgenteConecta\\* (GeoConecta es solo lectura para esta oficina).
- Compila incrementalmente si se tocaron .cs/.razor/.csproj y SIEMPRE imprime el bloque
  ===RESULT_JSON_START=== / ===RESULT_JSON_END=== que el puente reporta a la API.
"""
import argparse
import json
import os
import shutil
import subprocess
import sys

RAIZ = r"C:\AgenteConecta"
WORKTREES = os.path.join(RAIZ, ".worktrees")
PERMITIDOS = (r"C:\ReposGithub", RAIZ)
BLOQUEADOS = (
    r"D:\Proyectos",
    r"C:\AgenteConecta\OficinaIA",
    r"C:\ReposGithub\GeoConecta",
)

CURSOR_CANDIDATOS = [
    os.path.expanduser(r"~\AppData\Local\Programs\cursor\resources\app\bin\cursor-agent.cmd"),
    os.path.expanduser(r"~\AppData\Local\cursor-agent\cursor-agent.exe"),
]


def emitir(ok: bool, resumen: str, rama: str = "", worktree: str = "", sql_file: str = "") -> None:
    print("===RESULT_JSON_START===")
    print(json.dumps({"ok": ok, "branch": rama, "worktree": worktree, "sql_file": sql_file, "summary": resumen},
                     ensure_ascii=False))
    print("===RESULT_JSON_END===")
    sys.exit(0 if ok else 1)


def permitido(repo: str) -> bool:
    full = os.path.abspath(repo).lower()
    for bloqueo in BLOQUEADOS:
        if full.startswith(os.path.abspath(bloqueo).lower()):
            return False
    if "geoconecta" in full:
        return False
    return any(full.startswith(os.path.abspath(p).lower()) for p in PERMITIDOS)


def buscar_cursor() -> str | None:
    cli = shutil.which("cursor-agent") or shutil.which("agent")
    if cli:
        return cli
    for p in CURSOR_CANDIDATOS:
        if os.path.isfile(p):
            return p
    return None


def run(cmd, cwd=None, timeout=240):
    p = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    return p.returncode, ((p.stdout or "") + "\n" + (p.stderr or "")).strip()


def buscar_sln(raiz: str) -> str | None:
    for r, dirs, files in os.walk(raiz):
        dirs[:] = [d for d in dirs if d.lower() not in ("bin", "obj", "node_modules", ".git")]
        for f in files:
            if f.endswith((".slnx", ".sln")):
                return os.path.join(r, f)
    return None


def es_git(ruta: str) -> bool:
    return bool(ruta) and os.path.isdir(ruta) and (
        os.path.isdir(os.path.join(ruta, ".git")) or os.path.isfile(os.path.join(ruta, ".git"))
    )


def descubrir_repo_magdaleno(agente: str, ruta_declarada: str) -> str:
    if ruta_declarada and os.path.isdir(ruta_declarada) and permitido(ruta_declarada) and es_git(ruta_declarada):
        return os.path.abspath(ruta_declarada)

    ignorar = {".worktrees", ".playwright-mcp", ".cursor", ".git", ".vs", "oficinaia", "oficina-ia-conecta",
               "agentesconecta", "agentes", "bin", "obj", "node_modules"}
    candidatos: list[str] = []

    def explorar(actual: str, prof: int) -> None:
        if prof > 3 or not os.path.isdir(actual):
            return
        try:
            subs = os.listdir(actual)
        except OSError:
            return
        for nombre in subs:
            low_n = nombre.lower()
            if nombre.startswith(".") or low_n in ignorar or "geoconecta" in low_n:
                continue
            sub = os.path.join(actual, nombre)
            if not os.path.isdir(sub):
                continue
            if es_git(sub):
                if permitido(sub):
                    candidatos.append(sub)
            else:
                explorar(sub, prof + 1)

    explorar(RAIZ, 0)
    ag = (agente or "").lower()

    def coincide(ruta: str) -> bool:
        combo = f"{os.path.basename(os.path.dirname(ruta))}/{os.path.basename(ruta)}".lower()
        if "landing" in ag:
            return "front" in combo or "landing" in combo
        if "control" in ag:
            return "control" in combo
        if "negocio" in ag:
            return "negocio" in combo and "front" not in combo and "landing" not in combo
        if "santiago" in ag:
            return "santiago" in combo
        if "qa" in ag:
            return "e2e" in combo or "pruebase2e" in combo or "test" in combo
        if "plantilla" in ag:
            return "template" in combo or "plantilla" in combo
        return False

    for c in candidatos:
        if coincide(c):
            return os.path.abspath(c)
    return os.path.abspath(ruta_declarada) if ruta_declarada else ""


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--folio", required=True)
    parser.add_argument("--repo", default="")
    parser.add_argument("--agente", required=True)
    parser.add_argument("--titulo", required=True)
    parser.add_argument("--plan-file", required=True)
    parser.add_argument("--sql-file", default="")
    parser.add_argument("--nota-patron", default="")
    parser.add_argument("--adjuntos-dir", default="")
    parser.add_argument("--timeout-sec", type=int, default=1500)
    args = parser.parse_args()

    repo = descubrir_repo_magdaleno(args.agente, args.repo)
    if not repo or not permitido(repo):
        emitir(False, f"No se encontro un repositorio Git permitido en C:\\AgenteConecta para {args.agente} (recibido: '{args.repo}').")
    if not es_git(repo):
        emitir(False, f"La carpeta '{repo}' no tiene Git inicializado (.git). Inicializala con git init o clonala con git clone.")

    cli = buscar_cursor()
    if not cli:
        emitir(False, "No se encontró cursor-agent ni agent en esta PC.")

    short = args.agente.replace("agente-", "")
    rama = f"worktree/{short}"
    worktree = os.path.join(WORKTREES, args.agente)
    os.makedirs(WORKTREES, exist_ok=True)

    if not os.path.isdir(worktree) or not os.path.exists(os.path.join(worktree, ".git")):
        run(["git", "-C", repo, "worktree", "prune"])
        rc_br, _ = run(["git", "-C", repo, "rev-parse", "--verify", rama])
        cmd_wt = (["git", "-C", repo, "worktree", "add", "--force", worktree, rama] if rc_br == 0
                  else ["git", "-C", repo, "worktree", "add", "--force", worktree, "-b", rama])
        rc, out = run(cmd_wt)
        if rc != 0:
            emitir(False, (out[-500:] or "No se pudo preparar el worktree permanente del agente."), rama, worktree)

    with open(args.plan_file, encoding="utf-8-sig") as handle:
        plan = handle.read()[:20000]

    sql_hint = f"\nArchivo SQL existente a revisar/corregir si aplica: `{args.sql_file}`\n" if args.sql_file else ""
    nota = f"\nNOTA / INCIDENCIA PRIORITARIA DE DIRECCION:\n{args.nota_patron}\n" if args.nota_patron else ""
    prompt = (
        f"MODO AHORRO DE TOKENS: trabaja SOLO dentro de tu worktree permanente {worktree} ({rama}). "
        f"No leas manuales externos ni abras otros repos. Base de datos 100% solo lectura: los cambios SQL se escriben "
        f"como archivo .sql pendiente idempotente (sin variables @scalar huerfanas fuera de CREATE/ALTER PROCEDURE), nunca se ejecutan.\n"
        f"Folio: {args.folio} | Titulo: {args.titulo}{sql_hint}{nota}\nPLAN:\n{plan}"
    )

    try:
        proc = subprocess.run([cli, "-p", "--force", "--output-format", "text", prompt], cwd=worktree,
                              capture_output=True, text=True, encoding="utf-8", errors="replace",
                              timeout=args.timeout_sec)
        cli_rc, cli_out = proc.returncode, ((proc.stdout or "") + "\n" + (proc.stderr or "")).strip()
    except subprocess.TimeoutExpired:
        emitir(False, f"Tiempo maximo excedido ({args.timeout_sec}s) ejecutando Cursor CLI.", rama, worktree)

    _, status = run(["git", "-C", worktree, "status", "--porcelain"])
    cambiados = [ln.strip() for ln in status.splitlines() if ln.strip()]
    if cambiados:
        run(["git", "-C", worktree, "add", "-A"])
        run(["git", "-C", worktree, "commit", "-m", f"feat({args.folio.lower()}): {args.titulo[:65]} [Cursor {args.agente}]"])
        run(["git", "-C", worktree, "tag", "-f", f"folio/{args.folio.lower()}"])

    sql_file = ""
    sql_dir = os.path.join(RAIZ, "AgentesConecta", "AgentesConecta", "agentes", "scripts-sql-pendientes")
    if os.path.isdir(sql_dir):
        for r, _, files in os.walk(sql_dir):
            for f in files:
                if args.folio.lower() in f.lower() and f.lower().endswith(".sql"):
                    sql_file = os.path.join(r, f)

    build_ok = cli_rc == 0 or bool(cambiados) or bool(sql_file)
    nota_build = "Sin cambios .NET (compilacion omitida)."
    toco_dotnet = any(f.lower().endswith((".cs", ".razor", ".csproj", ".sln", ".slnx")) for f in cambiados)
    sln = buscar_sln(worktree)
    if toco_dotnet and sln:
        env = os.environ.copy()
        env["DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER"] = "1"
        env["DOTNET_NOLOGO"] = "1"
        rc_b, out_b = run(["dotnet", "build", sln, "--no-restore", "--nologo", "-v", "q", "-m:2", "/nr:false"], cwd=worktree, timeout=180)
        if rc_b != 0:
            rc_b, out_b = run(["dotnet", "build", sln, "--nologo", "-v", "q", "-m:2", "/nr:false"], cwd=worktree, timeout=240)
        build_ok = rc_b == 0
        nota_build = "Compilacion incremental limpia (0 errores)." if build_ok else f"dotnet build ({rc_b}):\n{out_b[-500:]}"

    resumen = "\n".join([
        "Motor: Cursor Agent CLI",
        f"Archivos modificados: {len(cambiados)}",
        nota_build,
        (cli_out[-600:] if cli_out else ""),
    ]).strip()
    emitir(build_ok, resumen, rama, worktree, sql_file)


if __name__ == "__main__":
    main()
