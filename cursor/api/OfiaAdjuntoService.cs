using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Servicio multimodal seguro para adjuntos visuales (capturas de pantalla con Ctrl+V, Drag & Drop o Selector):
    /// - Valida Magic Bytes reales (PNG, JPEG, WEBP; rechaza SVG/HTML/ejecutables).
    /// - Persiste en {Raiz}\agentes\_adjuntos\{vchFolio}\att_{ts}_{hex}.{ext}.
    /// - Respalda chunks [ATT1|...] en OFIA.Mensaje (bLeido = 1) para sincronización Cross-Office sin DDL.
    /// - Espejea temporalmente en {worktree}\.ofia-adjuntos\{vchFolio}\ (excluido en .git/info/exclude) para acceso 100% nativo en agy.exe y cursor-agent.
    /// </summary>
    internal static class OfiaAdjuntoService
    {
        private const int MaxImagenesPorMensaje = 4;
        private const int MaxBytesPorImagen = 1_600_000;
        private const int MaxChunkChars = 860;

        private static readonly Regex RxFolioSeguro = new(@"^[A-Za-z0-9_\-]{3,48}$", RegexOptions.Compiled);
        private static readonly Regex RxArchivoSeguro = new(@"^att_\d{14}_[a-f0-9]{6}\.(webp|jpg|jpeg|png)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex RxEtiquetaAdjuntos = new(@"\[OFIA_ADJ:([A-Za-z0-9_.,\-]+)\]", RegexOptions.Compiled);

        public static string CarpetaRaizAdjuntos(int oficina)
        {
            var planes = OfiaPcLocal.Planes(oficina);
            var agentesDir = Directory.GetParent(planes)?.FullName ?? planes;
            return Path.Combine(agentesDir, "_adjuntos");
        }

        public static string CarpetaFolio(int oficina, string folio)
        {
            var limpio = LimpiarFolio(folio);
            return Path.Combine(CarpetaRaizAdjuntos(oficina), limpio);
        }

        public static async Task<List<string>> GuardarAdjuntosAsync(
            IConfiguration config,
            int oficinaLocal,
            int iIdPropuesta,
            string folio,
            int iIdAgenteAutor,
            int iIdOficinaDestino,
            IList<OfiaAdjuntoInput>? adjuntos)
        {
            var guardados = new List<string>();
            if (adjuntos == null || adjuntos.Count == 0 || string.IsNullOrWhiteSpace(folio))
                return guardados;

            var dirFolio = CarpetaFolio(oficinaLocal, folio);
            Directory.CreateDirectory(dirFolio);

            var cs = OfiaCampusSql.Cadena(config);

            foreach (var item in adjuntos.Take(MaxImagenesPorMensaje))
            {
                if (item == null || string.IsNullOrWhiteSpace(item.vchBase64Data))
                    continue;

                var b64Limpio = ExtraerBase64Puro(item.vchBase64Data);
                byte[] bytes;
                try
                {
                    bytes = Convert.FromBase64String(b64Limpio);
                }
                catch
                {
                    continue;
                }

                if (bytes.Length < 16 || bytes.Length > MaxBytesPorImagen)
                    continue;

                var ext = DetectarExtensionPorMagicBytes(bytes);
                if (ext == null)
                    continue;

                var hex = Convert.ToHexString(RandomNumberGenerator.GetBytes(3)).ToLowerInvariant();
                var nombreArchivo = $"att_{DateTime.UtcNow:yyyyMMddHHmmss}_{hex}.{ext}";
                var rutaCompleta = Path.Combine(dirFolio, nombreArchivo);

                await File.WriteAllBytesAsync(rutaCompleta, bytes);
                guardados.Add(nombreArchivo);

                // Respaldo asíncrono Cross-Office en OFIA.Mensaje ([ATT1|...], bLeido = 1) cuando la BD está disponible
                if (!string.IsNullOrWhiteSpace(cs) && iIdPropuesta > 0 && iIdAgenteAutor > 0 && b64Limpio.Length <= 420_000)
                {
                    var csCopia = cs!;
                    var propCopia = iIdPropuesta;
                    var agCopia = iIdAgenteAutor;
                    var ofiOrig = oficinaLocal;
                    var ofiDest = iIdOficinaDestino > 0 ? iIdOficinaDestino : oficinaLocal;
                    var b64Copia = b64Limpio;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await GuardarChunksSqlAsync(csCopia, ofiOrig, agCopia, ofiDest, propCopia, nombreArchivo, b64Copia);
                        }
                        catch
                        {
                        }
                    });
                }
            }

            return guardados;
        }

        public static string AdjuntarEtiqueta(string textoBase, IReadOnlyCollection<string>? archivos)
        {
            var limpio = (textoBase ?? string.Empty).Trim();
            if (archivos == null || archivos.Count == 0)
                return limpio;

            var validos = archivos.Where(EsNombreArchivoValido).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (validos.Count == 0)
                return limpio;

            var tag = $"[OFIA_ADJ:{string.Join(",", validos)}]";
            return string.IsNullOrWhiteSpace(limpio) ? tag : $"{limpio}\n{tag}";
        }

        public static (string TextoLimpio, List<string> Archivos) ExtraerEtiqueta(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return (string.Empty, new List<string>());

            var archivos = new List<string>();
            foreach (Match m in RxEtiquetaAdjuntos.Matches(raw))
            {
                var parts = m.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var p in parts)
                {
                    if (EsNombreArchivoValido(p) && !archivos.Contains(p, StringComparer.OrdinalIgnoreCase))
                        archivos.Add(p);
                }
            }

            var limpio = RxEtiquetaAdjuntos.Replace(raw, "").Trim();
            return (limpio, archivos);
        }

        public static List<string> ListarArchivosFolio(int oficina, string folio)
        {
            try
            {
                var dir = CarpetaFolio(oficina, folio);
                if (!Directory.Exists(dir)) return new List<string>();
                return Directory.GetFiles(dir)
                    .Select(Path.GetFileName)
                    .Where(n => !string.IsNullOrWhiteSpace(n) && EsNombreArchivoValido(n!))
                    .Select(n => n!)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch
            {
                return new List<string>();
            }
        }

        public static async Task<(byte[]? Bytes, string ContentType)> LeerArchivoParaHttpAsync(
            IConfiguration config,
            int oficinaLocal,
            string folio,
            string nombreArchivo)
        {
            if (!EsFolioValido(folio) || !EsNombreArchivoValido(nombreArchivo))
                return (null, "application/octet-stream");

            var raiz = Path.GetFullPath(CarpetaRaizAdjuntos(oficinaLocal));
            var dirFolio = Path.Combine(raiz, folio.Trim());
            var ruta = Path.GetFullPath(Path.Combine(dirFolio, nombreArchivo.Trim()));
            if (!ruta.StartsWith(raiz, StringComparison.OrdinalIgnoreCase))
                return (null, "application/octet-stream");

            if (!File.Exists(ruta))
            {
                var cs = OfiaCampusSql.Cadena(config);
                if (!string.IsNullOrWhiteSpace(cs))
                {
                    await MaterializarDesdeSqlAsync(cs!, dirFolio, folio.Trim(), nombreArchivo.Trim());
                }
            }

            if (!File.Exists(ruta))
                return (null, "application/octet-stream");

            var bytes = await File.ReadAllBytesAsync(ruta);
            var mime = ResolverMimePorNombre(nombreArchivo);
            return (bytes, mime);
        }

        /// <summary>
        /// Materializa en disco local todas las capturas referenciadas por el folio/mensaje,
        /// espejeándolas además en {worktree}\.ofia-adjuntos\{folio}\ (excluido en .git/info/exclude)
        /// y devuelve (DirectorioAddDir, ListaRutasAbsolutasParaLeer, BloquePromptMultimodal).
        /// </summary>
        public static async Task<(string CarpetaAdjuntos, List<string> RutasImagenes, string BloquePrompt)> PrepararContextoVisualCliAsync(
            IConfiguration config,
            int oficinaLocal,
            string folio,
            string? worktreeDir,
            IEnumerable<string>? nombresEspecificos = null)
        {
            if (!EsFolioValido(folio))
                return ("", new List<string>(), "");

            var dirFolio = CarpetaFolio(oficinaLocal, folio);
            var solicitados = (nombresEspecificos ?? Enumerable.Empty<string>())
                .Where(EsNombreArchivoValido)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (solicitados.Count > 0)
            {
                var cs = OfiaCampusSql.Cadena(config);
                foreach (var arch in solicitados)
                {
                    var pLocal = Path.Combine(dirFolio, arch);
                    if (!File.Exists(pLocal) && !string.IsNullOrWhiteSpace(cs))
                    {
                        await MaterializarDesdeSqlAsync(cs!, dirFolio, folio.Trim(), arch);
                    }
                }
            }

            var disponibles = solicitados.Count > 0
                ? solicitados.Select(a => Path.Combine(dirFolio, a)).Where(File.Exists).ToList()
                : (Directory.Exists(dirFolio)
                    ? Directory.GetFiles(dirFolio).Where(f => EsNombreArchivoValido(Path.GetFileName(f))).OrderByDescending(File.GetLastWriteTimeUtc).Take(4).OrderBy(x => x).ToList()
                    : new List<string>());

            if (disponibles.Count == 0)
                return ("", new List<string>(), "");

            var rutasFinales = disponibles;

            // Espejo silencioso en worktree (.ofia-adjuntos/{folio}/) registrado en .git/info/exclude para compatibilidad total con cursor-agent y agy
            if (!string.IsNullOrWhiteSpace(worktreeDir) && Directory.Exists(worktreeDir))
            {
                try
                {
                    AsegurarGitExcludeLocal(worktreeDir!);
                    var mirrorDir = Path.Combine(worktreeDir!, ".ofia-adjuntos", LimpiarFolio(folio));
                    Directory.CreateDirectory(mirrorDir);
                    var espejadas = new List<string>();
                    foreach (var orig in disponibles)
                    {
                        var dest = Path.Combine(mirrorDir, Path.GetFileName(orig));
                        File.Copy(orig, dest, overwrite: true);
                        espejadas.Add(dest);
                    }
                    if (espejadas.Count > 0)
                        rutasFinales = espejadas;
                }
                catch
                {
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine($"\n=== CAPTURAS DE PANTALLA ADJUNTAS POR DIRECCIÓN ({rutasFinales.Count} imagen(es)) ===");
            foreach (var rImg in rutasFinales)
                sb.AppendLine($"- `{rImg}`");
            sb.AppendLine("INSTRUCCIÓN VISUAL MULTIMODAL OBLIGATORIA:");
            sb.AppendLine("1. ANTES de redactar tu respuesta, planear o programar, usa tu herramienta nativa `read_file` sobre CADA ruta de imagen listada arriba para ver y analizar directamente las capturas enviadas por Dirección.");
            sb.AppendLine("2. Identifica cualquier mensaje de error, pantalla, tabla, consola del navegador o detalle visual presente en la imagen y menciónalo explícitamente en tu análisis.");

            return (dirFolio, rutasFinales, sb.ToString());
        }

        private static void AsegurarGitExcludeLocal(string worktreeDir)
        {
            try
            {
                var dotGit = Path.Combine(worktreeDir, ".git");
                string? gitMetaDir = null;
                if (Directory.Exists(dotGit))
                {
                    gitMetaDir = dotGit;
                }
                else if (File.Exists(dotGit))
                {
                    var line = File.ReadLines(dotGit).FirstOrDefault(l => l.StartsWith("gitdir:", StringComparison.OrdinalIgnoreCase));
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        var rawPath = line["gitdir:".Length..].Trim();
                        gitMetaDir = Path.IsPathRooted(rawPath) ? rawPath : Path.GetFullPath(Path.Combine(worktreeDir, rawPath));
                    }
                }

                if (string.IsNullOrWhiteSpace(gitMetaDir) || !Directory.Exists(gitMetaDir))
                    return;

                var infoDir = Path.Combine(gitMetaDir, "info");
                Directory.CreateDirectory(infoDir);
                var excludeFile = Path.Combine(infoDir, "exclude");
                var actual = File.Exists(excludeFile) ? File.ReadAllText(excludeFile) : "";
                if (!actual.Contains(".ofia-adjuntos/", StringComparison.Ordinal))
                {
                    File.AppendAllText(excludeFile, (actual.EndsWith('\n') || actual.Length == 0 ? "" : "\n") + ".ofia-adjuntos/\n");
                }
            }
            catch
            {
            }
        }

        private static async Task GuardarChunksSqlAsync(
            string cs,
            int ofiOrig,
            int agOrig,
            int ofiDest,
            int iIdPropuesta,
            string nombreArchivo,
            string base64Puro)
        {
            var chunks = new List<string>();
            for (var i = 0; i < base64Puro.Length; i += MaxChunkChars)
            {
                chunks.Add(base64Puro.Substring(i, Math.Min(MaxChunkChars, base64Puro.Length - i)));
            }

            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();

            const string sql = @"
INSERT INTO OFIA.Mensaje
    (iIdOficinaOrigen, iIdAgenteOrigen, iIdOficinaDestino, iIdAgenteDestino, iIdPropuesta, nvchTexto, dtFecha, bLeido)
VALUES
    (@oo, @ao, @od, NULL, @prop, @txt, SYSUTCDATETIME(), 1);";

            for (var idx = 0; idx < chunks.Count; idx++)
            {
                var header = $"[ATT1|{nombreArchivo}|{idx + 1}/{chunks.Count}]\n";
                await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 12 };
                cmd.Parameters.AddWithValue("@oo", ofiOrig);
                cmd.Parameters.AddWithValue("@ao", agOrig);
                cmd.Parameters.AddWithValue("@od", ofiDest);
                cmd.Parameters.AddWithValue("@prop", iIdPropuesta);
                cmd.Parameters.AddWithValue("@txt", header + chunks[idx]);
                await cmd.ExecuteNonQueryAsync();
            }
        }

        private static async Task MaterializarDesdeSqlAsync(
            string cs,
            string dirFolio,
            string folio,
            string nombreArchivo)
        {
            try
            {
                const string sql = @"
SELECT m.iIdMensaje, m.nvchTexto
FROM OFIA.Mensaje m
INNER JOIN OFIA.Propuesta p ON p.iIdPropuesta = m.iIdPropuesta
WHERE p.vchFolio = @folio
  AND m.nvchTexto LIKE @pref
ORDER BY m.iIdMensaje ASC;";

                var partes = new List<(int Orden, int IdMsg, string Body)>();
                await using var conn = new SqlConnection(cs);
                await conn.OpenAsync();
                await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 12 };
                cmd.Parameters.AddWithValue("@folio", folio);
                cmd.Parameters.AddWithValue("@pref", $"[[]ATT1|{nombreArchivo}|%");
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                {
                    var idMsg = r.GetInt32(0);
                    var txt = r.GetString(1);
                    var nl = txt.IndexOf('\n');
                    if (nl <= 6) continue;
                    var hdr = txt[..nl].TrimEnd('\r', ']').Split('|');
                    var orden = 1;
                    if (hdr.Length >= 3)
                    {
                        var frac = hdr[2].Split('/');
                        int.TryParse(frac[0], out orden);
                    }
                    partes.Add((orden, idMsg, txt[(nl + 1)..].Trim()));
                }

                if (partes.Count == 0) return;
                var b64 = string.Join("", partes.OrderBy(x => x.Orden).ThenBy(x => x.IdMsg).Select(x => x.Body));
                var bytes = Convert.FromBase64String(b64);
                if (DetectarExtensionPorMagicBytes(bytes) == null) return;

                Directory.CreateDirectory(dirFolio);
                await File.WriteAllBytesAsync(Path.Combine(dirFolio, nombreArchivo), bytes);
            }
            catch
            {
            }
        }

        private static string ExtraerBase64Puro(string raw)
        {
            var idx = raw.IndexOf("base64,", StringComparison.OrdinalIgnoreCase);
            return (idx >= 0 ? raw[(idx + 7)..] : raw).Trim();
        }

        private static string? DetectarExtensionPorMagicBytes(byte[] b)
        {
            // PNG: 89 50 4E 47 0D 0A 1A 0A
            if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47)
                return "png";

            // JPEG: FF D8 FF
            if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
                return "jpg";

            // WEBP: RIFF....WEBP
            if (b.Length >= 12 && b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46
                && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50)
                return "webp";

            return null;
        }

        private static string ResolverMimePorNombre(string nombre)
        {
            if (nombre.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return "image/png";
            if (nombre.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || nombre.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)) return "image/jpeg";
            return "image/webp";
        }

        private static string LimpiarFolio(string folio) =>
            Regex.Replace((folio ?? "").Trim(), @"[^A-Za-z0-9_\-]", "_");

        public static bool EsFolioValido(string? folio) =>
            !string.IsNullOrWhiteSpace(folio) && RxFolioSeguro.IsMatch(folio.Trim());

        public static bool EsNombreArchivoValido(string? archivo) =>
            !string.IsNullOrWhiteSpace(archivo) && RxArchivoSeguro.IsMatch(archivo.Trim());
    }
}
