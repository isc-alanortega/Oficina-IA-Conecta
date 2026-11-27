#!/usr/bin/env python3
"""Runner de la oficina de Magdaleno con Worktree Permanente por Agente y Ahorro de Tokens."""
import argparse
import json
import os
import shutil
import subprocess
import sys

RAIZ = r"C:\AgenteConecta"
WORKTREES = os.path.join(RAIZ, ".worktrees")
BLOQUEADOS = (
    r"D:\Proyectos",
    r"C:\AgenteConecta\OficinaIA",
    r"C:\ReposGithub\GeoConecta",
)


def rechazar(motivo: str) -> None:
    print("===RESULT_JSON_START===")
    print(json.dumps({"ok": False, "summary": motivo, "branch": "", "worktree": "", "sql_file": ""}, ensure_ascii=False))
    print("===RESULT_JSON_END===")
    sys.exit(1)


def permitido(repo: str) -> bool:
    full = os.path.abspath(repo)
    for bloqueo in BLOQUEADOS:
        if full.lower().startswith(os.path.abspath(bloqueo).lower()):
            return False
    return full.lower().startswith(r"C:\ReposGithub".lower()) or full.lower().startswith(RAIZ.lower())


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--folio", required=True)
    parser.add_argument("--repo", required=True)
    parser.add_argument("--agente", required=True)
    parser.add_argument("--titulo", required=True)
    parser.add_argument("--plan-file", required=True)
    args = parser.parse_args()

    repo = os.path.abspath(args.repo)
    if not permitido(repo):
        rechazar(f"Repo fuera de la oficina de Magdaleno: {repo}")
    if not os.path.isdir(os.path.join(repo, ".git")) and not os.path.isfile(os.path.join(repo, ".git")):
        rechazar(f"No es un repo git: {repo}")

    cli = shutil.which("cursor-agent") or shutil.which("agent")
    if not cli:
        rechazar("No está cursor-agent en PATH.")

    short = args.agente.replace("agente-", "")
    rama = f"worktree/{short}"
    worktree = os.path.join(WORKTREES, args.agente)
    os.makedirs(WORKTREES, exist_ok=True)
    if not os.path.isdir(worktree) or not os.path.exists(os.path.join(worktree, ".git")):
        subprocess.run(["git", "-C", repo, "worktree", "prune"], capture_output=True, text=True)
        chk = subprocess.run(["git", "-C", repo, "rev-parse", "--verify", rama], capture_output=True, text=True)
        cmd_wt = (
            ["git", "-C", repo, "worktree", "add", "--force", worktree, rama]
            if chk.returncode == 0
            else ["git", "-C", repo, "worktree", "add", "--force", worktree, "-b", rama]
        )
        codigo = subprocess.run(cmd_wt, capture_output=True, text=True)
        if codigo.returncode != 0:
            rechazar(codigo.stderr[-500:] or "No se pudo preparar el worktree permanente del agente.")

    with open(args.plan_file, encoding="utf-8") as handle:
        plan = handle.read()[:3800]
    prompt = (
        f"MODO AHORRO DE TOKENS — Trabaja SOLO dentro de tu worktree permanente {worktree} ({rama}). "
        f"No leas manuales externos ni abras otros repos. Ve directo al código objetivo.\n"
        f"Folio: {args.folio} | Título: {args.titulo}\n{plan}"
    )
    proc = subprocess.run(
        [cli, "-p", "--force", "--output-format", "stream-json", prompt],
        cwd=worktree,
        capture_output=True,
        text=True,
    )
    st = subprocess.run(["git", "-C", worktree, "status", "--porcelain"], capture_output=True, text=True)
    if (st.stdout or "").strip():
        subprocess.run(["git", "-C", worktree, "add", "-A"], capture_output=True, text=True)
        subprocess.run(
            ["git", "-C", worktree, "commit", "-m", f"feat({args.folio.lower()}): {args.titulo[:65]} [Cursor {args.agente}]"],
            capture_output=True,
            text=True,
        )
    print("===RESULT_JSON_START===")
    print(json.dumps({
        "ok": proc.returncode == 0,
        "branch": rama,
        "worktree": worktree,
        "sql_file": "",
        "summary": (proc.stdout or proc.stderr or "")[-800:],
    }, ensure_ascii=False))
    print("===RESULT_JSON_END===")
    sys.exit(0 if proc.returncode == 0 else 1)


if __name__ == "__main__":
    main()
