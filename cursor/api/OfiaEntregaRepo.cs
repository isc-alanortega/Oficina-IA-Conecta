using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Al autorizar el cierre, copia al repo del proyecto los archivos que el folio
    /// dejó en su worktree. No mezcla otros cambios que el repo ya tenga preparados.
    /// </summary>
    internal static class OfiaEntregaRepo
    {
        public static async Task<(bool Ok, string Detalle)> PasarAsync(string repo, string worktree, string folio)
        {
            if (string.IsNullOrWhiteSpace(folio))
                return (false, "La entrega no tiene folio.");
            if (!OfiaPcLocal.EsRepoGit(repo))
                return (false, "El repo del proyecto no está en esta PC o no tiene Git.");
            if (!OfiaPcLocal.EsRepoGit(worktree))
                return (false, "El worktree de la solicitud no está disponible.");

            var repoRoot = Path.GetFullPath(repo);
            var wtRoot = Path.GetFullPath(worktree);
            if (string.Equals(repoRoot, wtRoot, StringComparison.OrdinalIgnoreCase))
                return (false, "El worktree y el repo son la misma carpeta.");

            var repoHead = await Git(repoRoot, "rev-parse", "HEAD");
            if (repoHead.Code != 0)
                return (false, "No pude leer el commit actual del repo.");

            var log = await Git(wtRoot, "log", "--reverse", "--format=%H%x09%s", "HEAD", "--not", repoHead.Out.Trim());
            if (log.Code != 0)
                log = await Git(wtRoot, "log", "--reverse", "--format=%H%x09%s", "--grep", folio, "-i", "HEAD");

            var commits = (log.Out ?? "")
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l =>
                {
                    var tab = l.IndexOf('\t');
                    var sha = tab < 0 ? l.Trim() : l[..tab].Trim();
                    var asunto = tab < 0 ? "" : l[(tab + 1)..];
                    return (Sha: sha, Asunto: asunto);
                })
                .Where(c => c.Sha.Length >= 7 && c.Asunto.Contains(folio, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (commits.Count == 0)
                return (true, "El repo ya no tenía commits nuevos de este folio.");

            var finales = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var commit in commits)
            {
                var nombres = await Git(wtRoot, "diff-tree", "--no-commit-id", "--name-status", "-r", "-z", "-M", commit.Sha);
                if (nombres.Code != 0) continue;
                foreach (var cambio in ParsearNombreStatus(nombres.Out))
                {
                    if (cambio.Estado is "D")
                        finales[cambio.Ruta] = null;
                    else
                        finales[cambio.Ruta] = commit.Sha;
                    if (!string.IsNullOrEmpty(cambio.RutaAnterior))
                        finales[cambio.RutaAnterior] = null;
                }
            }

            if (finales.Count == 0)
                return (true, "El folio no dejó archivos para copiar.");

            var conflictos = new List<string>();
            var pendientes = new List<(string Rel, string? Commit)>();
            foreach (var par in finales)
            {
                var relGit = par.Key.Replace('\\', '/');
                if (relGit.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(relGit))
                {
                    conflictos.Add(relGit);
                    continue;
                }

                var abs = Path.GetFullPath(Path.Combine(repoRoot, relGit.Replace('/', Path.DirectorySeparatorChar)));
                if (!abs.StartsWith(repoRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(abs, repoRoot, StringComparison.OrdinalIgnoreCase))
                {
                    conflictos.Add(relGit);
                    continue;
                }

                if (par.Value == null)
                {
                    if (!File.Exists(abs)) continue;
                    if (await EstaSucio(repoRoot, relGit))
                        conflictos.Add(relGit);
                    else
                        pendientes.Add((relGit, null));
                    continue;
                }

                if (await MismoContenido(repoRoot, abs, wtRoot, par.Value, relGit))
                    continue;
                if (await EstaSucio(repoRoot, relGit))
                    conflictos.Add(relGit);
                else
                    pendientes.Add((relGit, par.Value));
            }

            if (conflictos.Count > 0)
            {
                var lista = string.Join(", ", conflictos.Distinct(StringComparer.OrdinalIgnoreCase).Take(5));
                return (false, $"El repo ya tiene cambios locales en: {lista}. No los pisé. Guárdalos o apártalos y vuelve a cerrar la solicitud.");
            }

            if (pendientes.Count == 0)
                return (true, "El repo ya tenía los archivos de esta entrega.");

            foreach (var item in pendientes)
            {
                var abs = Path.Combine(repoRoot, item.Rel.Replace('/', Path.DirectorySeparatorChar));
                if (item.Commit == null)
                {
                    if (File.Exists(abs)) File.Delete(abs);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(abs)!);
                var blob = await GitAArchivo(wtRoot, abs, "show", $"{item.Commit}:{item.Rel}");
                if (blob.Code != 0)
                    return (false, $"No pude leer {item.Rel} desde el worktree.");
            }

            var addArgs = new List<string> { "add", "-A", "--" };
            addArgs.AddRange(pendientes.Select(p => p.Rel));
            var add = await Git(repoRoot, addArgs.ToArray());
            if (add.Code != 0)
                return (false, Recortar("No pude preparar los archivos en el repo: " + add.Err + " " + add.Out, 300));

            var msg = $"feat({folio.ToLowerInvariant()}): entrega autorizada en el repo del proyecto";
            var commitArgs = new List<string> { "commit", "-m", msg, "--" };
            commitArgs.AddRange(pendientes.Select(p => p.Rel));
            var hecho = await Git(repoRoot, commitArgs.ToArray());
            if (hecho.Code != 0)
            {
                var salida = (hecho.Err + " " + hecho.Out).Trim();
                if (salida.Contains("nothing to commit", StringComparison.OrdinalIgnoreCase)
                    || salida.Contains("nada para confirmar", StringComparison.OrdinalIgnoreCase))
                    return (true, "El repo ya tenía los archivos de esta entrega.");
                return (false, "Los archivos quedaron en la carpeta del repo, pero el commit no se creó: " + Recortar(salida, 240));
            }

            var corto = await Git(repoRoot, "rev-parse", "--short", "HEAD");
            var hash = corto.Code == 0 ? corto.Out.Trim() : "";
            return (true, $"Quedó en el repo del proyecto{(hash.Length > 0 ? $" ({hash})" : "")}.");
        }

        private static async Task<bool> MismoContenido(string repo, string abs, string worktree, string commit, string relGit)
        {
            if (!File.Exists(abs)) return false;
            var blob = await Git(worktree, "rev-parse", $"{commit}:{relGit}");
            var local = await Git(repo, "hash-object", "--", relGit);
            return blob.Code == 0 && local.Code == 0
                && string.Equals(blob.Out.Trim(), local.Out.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<bool> EstaSucio(string repo, string relGit)
        {
            var st = await Git(repo, "status", "--porcelain", "--", relGit);
            return st.Code == 0 && !string.IsNullOrWhiteSpace(st.Out);
        }

        private readonly record struct Cambio(string Estado, string Ruta, string? RutaAnterior);

        private static IEnumerable<Cambio> ParsearNombreStatus(string texto)
        {
            var partes = (texto ?? "").Split('\0', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < partes.Length; i++)
            {
                var estado = partes[i].Trim();
                if (estado.Length == 0) continue;
                var codigo = estado[0];
                if (codigo is 'R' or 'C')
                {
                    if (i + 2 >= partes.Length) yield break;
                    yield return new Cambio("R", partes[i + 2].Replace('\\', '/'), partes[i + 1].Replace('\\', '/'));
                    i += 2;
                    continue;
                }
                if (codigo is not ('A' or 'M' or 'D' or 'T')) continue;
                if (i + 1 >= partes.Length) yield break;
                yield return new Cambio(codigo.ToString(), partes[i + 1].Replace('\\', '/'), null);
                i++;
            }
        }

        private static async Task<(int Code, string Out, string Err)> Git(string dir, params string[] args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git",
                WorkingDirectory = dir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
            psi.ArgumentList.Add("-C");
            psi.ArgumentList.Add(dir);
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi);
            if (proc == null) return (-1, "", "No se pudo iniciar git.");
            var salida = await proc.StandardOutput.ReadToEndAsync();
            var error = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();
            return (proc.ExitCode, salida, error);
        }

        private static async Task<(int Code, string Err)> GitAArchivo(string dir, string destino, params string[] args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git",
                WorkingDirectory = dir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
            psi.ArgumentList.Add("-C");
            psi.ArgumentList.Add(dir);
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi);
            if (proc == null) return (-1, "No se pudo iniciar git.");
            await using (var fs = File.Create(destino))
            {
                await proc.StandardOutput.BaseStream.CopyToAsync(fs);
            }
            var error = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();
            if (proc.ExitCode != 0)
            {
                try { if (File.Exists(destino)) File.Delete(destino); } catch { }
            }
            return (proc.ExitCode, error);
        }

        private static string Recortar(string? s, int max)
        {
            s = (s ?? "").Trim();
            return s.Length <= max ? s : s[..max];
        }
    }
}
