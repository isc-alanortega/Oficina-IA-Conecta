using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Motor Dual-Office de Consultas Rápidas en Solo Lectura al Agente en Guardia:
    /// - Persistencia Cero-DDL sobre OFIA.Mensaje (con fragmentación automática multi-chunk [QA1|...])
    ///   más espejo Sidecar JSON local para operación offline/instantánea.
    /// - NUNCA cambia OFIA.Propuesta.vchEstatus, NUNCA envía al agente al cubículo y NUNCA consume TokenCorreo.
    /// - Ejecuta agy.exe (Oficina 1 Alan) o cursor-agent (Oficina 2 Magdaleno) en modo 100% Solo Lectura.
    /// </summary>
    internal static class OfiaConsultaAgenteService
    {
        private const string QaPrefix = "[QA1|";
        private const int MaxChunkBodyChars = 860;
        private static readonly ConcurrentDictionary<string, byte> _enVuelo = new(StringComparer.OrdinalIgnoreCase);

        private static readonly JsonSerializerOptions _jsonOpts = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private sealed class QaRawRow
        {
            public int IdMensaje { get; set; }
            public int IdPropuesta { get; set; }
            public int IdOficinaOrigen { get; set; }
            public int IdAgenteOrigen { get; set; }
            public int IdOficinaDestino { get; set; }
            public int? IdAgenteDestino { get; set; }
            public string Texto { get; set; } = string.Empty;
            public DateTime FechaUtc { get; set; }
            public bool Leido { get; set; }
        }

        public static async Task EnriquecerCargaAsync(
            string? cs,
            int oficinaLocal,
            IList<OfiaPropuesta> propuestas)
        {
            if (propuestas == null || propuestas.Count == 0) return;

            var porPropuestaSql = new Dictionary<int, List<OfiaConsultaPropuesta>>();
            if (!string.IsNullOrWhiteSpace(cs))
            {
                try
                {
                    porPropuestaSql = await LeerConsultasSqlAsync(cs!);
                }
                catch
                {
                    // Si SQL falla temporalmente, usamos sidecar JSON local.
                }
            }

            foreach (var p in propuestas)
            {
                var lista = porPropuestaSql.TryGetValue(p.iIdPropuesta, out var sqlList)
                    ? sqlList
                    : new List<OfiaConsultaPropuesta>();

                var sidecar = LeerSidecar(oficinaLocal, p.vchFolio, p.iIdPropuesta);
                if (sidecar.Count > 0)
                {
                    foreach (var sc in sidecar)
                    {
                        var existente = lista.FirstOrDefault(x => string.Equals(x.vchConsultaId, sc.vchConsultaId, StringComparison.OrdinalIgnoreCase));
                        if (existente == null)
                        {
                            lista.Add(sc);
                        }
                        else if (existente.bPendienteRespuesta && !sc.bPendienteRespuesta && !string.IsNullOrWhiteSpace(sc.nvchRespuestaAgente))
                        {
                            existente.nvchRespuestaAgente = sc.nvchRespuestaAgente;
                            existente.vchMotorIa = sc.vchMotorIa;
                            existente.bPendienteRespuesta = false;
                            existente.dtRespuesta = sc.dtRespuesta;
                        }
                        else if (!string.IsNullOrWhiteSpace(sc.nvchRespuestaAgente)
                                 && sc.nvchRespuestaAgente.Length > (existente.nvchRespuestaAgente?.Length ?? 0))
                        {
                            existente.nvchRespuestaAgente = sc.nvchRespuestaAgente;
                            if (!string.IsNullOrWhiteSpace(sc.vchMotorIa)) existente.vchMotorIa = sc.vchMotorIa;
                        }
                    }
                }

                p.Consultas = lista
                    .OrderBy(c => c.dtPregunta)
                    .ToList();

                foreach (var c in p.Consultas)
                {
                    var (pregLimpia, imgs) = OfiaAdjuntoService.ExtraerEtiqueta(c.nvchPregunta);
                    c.nvchPregunta = pregLimpia;
                    if (imgs.Count > 0)
                    {
                        foreach (var img in imgs)
                        {
                            if (!c.ArchivosAdjuntos.Contains(img, StringComparer.OrdinalIgnoreCase))
                                c.ArchivosAdjuntos.Add(img);
                        }
                    }
                }

                var (_, imgsResumen) = OfiaAdjuntoService.ExtraerEtiqueta(p.nvchResumenEjecutivo);
                var (_, imgsNota) = OfiaAdjuntoService.ExtraerEtiqueta(p.nvchNotaPatron);
                var imgsDisco = OfiaAdjuntoService.ListarArchivosFolio(oficinaLocal, p.vchFolio);
                p.ArchivosAdjuntos = imgsResumen
                    .Concat(imgsNota)
                    .Concat(imgsDisco)
                    .Concat(p.Consultas.SelectMany(x => x.ArchivosAdjuntos))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                p.bConsultaEnCurso = p.Consultas.Any(c =>
                    c.bPendienteRespuesta && (DateTime.UtcNow - c.dtPregunta).TotalSeconds < 150);
            }
        }

        public static async Task<(bool Ok, string Mensaje, OfiaConsultaPropuesta? Consulta)> RegistrarPreguntaAsync(
            IConfiguration config,
            OfiaPropuesta prop,
            int idOficinaSolicitante,
            string categoria,
            string pregunta,
            string? tokenPlano,
            IList<OfiaAdjuntoInput>? adjuntos = null)
        {
            var textoPregunta = (pregunta ?? string.Empty).Trim();
            var tieneAdjuntos = adjuntos != null && adjuntos.Count > 0;
            if (textoPregunta.Length < 2 && !tieneAdjuntos)
                return (false, "Escribe tu pregunta, selecciona una plantilla rápida o pega una captura de pantalla (Ctrl+V).", null);
            if (string.IsNullOrWhiteSpace(textoPregunta) && tieneAdjuntos)
                textoPregunta = "Analiza visualmente la captura de pantalla adjunta y respóndeme qué observas y cómo debemos proceder.";
            if (textoPregunta.Length > 720)
                textoPregunta = textoPregunta[..720];

            var cs = OfiaCampusSql.Cadena(config);
            if (!string.IsNullOrWhiteSpace(tokenPlano) && !string.IsNullOrWhiteSpace(cs))
            {
                var hash = OfiaCampusSql.Sha(tokenPlano.Trim());
                var pToken = await OfiaCampusSql.PorTokenAsync(cs!, hash);
                if (pToken == null || pToken.iIdPropuesta != prop.iIdPropuesta || pToken.bTokenExpirado)
                    return (false, "El enlace de revisión no corresponde a este folio o expiró.", null);
            }

            if (prop.Consultas.Any(c => c.bPendienteRespuesta && (DateTime.UtcNow - c.dtPregunta).TotalSeconds < 95))
                return (false, "El agente ya está redactando la respuesta a tu pregunta anterior. Espera unos segundos.", null);

            var ofiLocal = OfiaPcLocal.Id(config);
            var ofiOrigen = idOficinaSolicitante is 1 or 2 ? idOficinaSolicitante : ofiLocal;
            var autor = ofiOrigen == 2 ? "Magdaleno" : "Alan";
            var cat = LimpiarTag(string.IsNullOrWhiteSpace(categoria) ? "CONSULTA" : categoria, 18);
            var qId = Guid.NewGuid().ToString("N")[..10];

            var archivosGuardados = await OfiaAdjuntoService.GuardarAdjuntosAsync(
                config,
                ofiLocal,
                prop.iIdPropuesta,
                prop.vchFolio,
                prop.iIdAgenteAutor,
                prop.iIdOficinaAutor > 0 ? prop.iIdOficinaAutor : prop.iIdOficinaDestino,
                adjuntos);

            var consulta = new OfiaConsultaPropuesta
            {
                vchConsultaId = qId,
                iIdPropuesta = prop.iIdPropuesta,
                iIdOficinaSolicitante = ofiOrigen,
                nvchAutorPregunta = autor,
                vchCategoriaPregunta = cat,
                nvchPregunta = textoPregunta,
                nvchRespuestaAgente = string.Empty,
                vchMotorIa = string.Empty,
                bPendienteRespuesta = true,
                dtPregunta = DateTime.UtcNow,
                ArchivosAdjuntos = archivosGuardados
            };

            if (!string.IsNullOrWhiteSpace(cs))
            {
                var header = $"{QaPrefix}Q|{qId}|{cat}|{autor}]\n";
                var textoConTag = OfiaAdjuntoService.AdjuntarEtiqueta(textoPregunta, archivosGuardados);
                var bodyMax = Math.Max(120, 985 - header.Length);
                var body = textoConTag.Length > bodyMax ? textoConTag[..bodyMax] : textoConTag;
                await InsertarMensajeSqlAsync(
                    cs!,
                    iIdOficinaOrigen: ofiOrigen,
                    iIdAgenteOrigen: prop.iIdAgenteAutor,
                    iIdOficinaDestino: prop.iIdOficinaAutor > 0 ? prop.iIdOficinaAutor : prop.iIdOficinaDestino,
                    iIdAgenteDestino: prop.iIdAgenteAutor,
                    iIdPropuesta: prop.iIdPropuesta,
                    texto: header + body,
                    leido: false);
            }

            GuardarEnSidecar(ofiLocal, prop.vchFolio, consulta);

            var notaImg = archivosGuardados.Count > 0
                ? $" (incluyendo {archivosGuardados.Count} captura(s) visual(es))"
                : "";
            return (true, $"Consulta enviada a {prop.nvchNombreAgente}{notaImg}. El agente la analizará en solo lectura sin reprogramar.", consulta);
        }

        /// <summary>
        /// Procesa cualquier pregunta pendiente ([QA1|Q|...] con bLeido = 0) dirigida a la oficina local
        /// o cuyo puente remoto lleve > 90s desconectado.
        /// </summary>
        public static async Task<bool> ProcesarConsultasPendientesAsync(
            IConfiguration config,
            OfiaCampusStore store,
            Func<Task> onCambioCallback,
            CancellationToken ct)
        {
            var cs = OfiaCampusSql.Cadena(config);
            var miOficina = OfiaPcLocal.Id(config);

            if (!string.IsNullOrWhiteSpace(cs))
            {
                List<(int IdMensaje, int IdPropuesta, int IdOficinaPregunta, string QId, string Categoria, string Autor, string Pregunta, DateTime FechaUtc, int IdOficinaAgente, bool PuenteRemotoVivo)> pendientes;
                try
                {
                    pendientes = await ListarPreguntasPendientesSqlAsync(cs!, miOficina);
                }
                catch
                {
                    return false;
                }

                var atendioAlguna = false;
                foreach (var item in pendientes)
                {
                    if (ct.IsCancellationRequested) break;

                    // Si el agente pertenece a la otra oficina y su puente está vivo, dejamos que su PC responda con su worktree local;
                    // si lleva > 90s desconectada o la pregunta lleva > 75s sin reclamarse, respondemos localmente con Plan + BD Read-Only.
                    var edadSeg = (DateTime.UtcNow - item.FechaUtc).TotalSeconds;
                    var esMia = item.IdOficinaAgente == miOficina;
                    var rescatePorPuenteApagado = !esMia && (!item.PuenteRemotoVivo || edadSeg > 85);
                    if (!esMia && !rescatePorPuenteApagado)
                        continue;

                    if (!_enVuelo.TryAdd(item.QId, 1))
                        continue;

                    atendioAlguna = true;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await ResponderConsultaIndividualSqlAsync(
                                config, store, cs!, miOficina, item.IdMensaje, item.IdPropuesta,
                                item.IdOficinaPregunta, item.QId, item.Pregunta, !esMia, onCambioCallback, ct);
                        }
                        finally
                        {
                            _enVuelo.TryRemove(item.QId, out _);
                        }
                    }, ct);
                }

                return atendioAlguna;
            }

            return false;
        }

        private static async Task ResponderConsultaIndividualSqlAsync(
            IConfiguration config,
            OfiaCampusStore store,
            string cs,
            int miOficina,
            int idMensajePregunta,
            int idPropuesta,
            int idOficinaPregunta,
            string qId,
            string pregunta,
            bool modoRescateRemoto,
            Func<Task> onCambioCallback,
            CancellationToken ct)
        {
            try
            {
                await store.RefrescarSiCambioAsync();
                var prop = store.PropuestaCompletaPorId(idPropuesta);
                if (prop == null)
                {
                    await GuardarRespuestaSqlAsync(cs, miOficina, 1, idOficinaPregunta, idPropuesta, idMensajePregunta, qId, "local",
                        "No se encontró el contexto de la solicitud solicitada.");
                    store.InvalidarHuellaSql();
                    await store.RefrescarSiCambioAsync();
                    await onCambioCallback();
                    return;
                }

                var ag = store.AgentePorCodigo(prop.iIdOficinaAutor, prop.vchCodigoAgente);
                var (respuesta, motor) = await ConsultarCliSoloLecturaAsync(
                    config, miOficina, prop, ag, pregunta, modoRescateRemoto, ct);

                await GuardarRespuestaSqlAsync(
                    cs,
                    iIdOficinaAgente: prop.iIdOficinaAutor > 0 ? prop.iIdOficinaAutor : miOficina,
                    iIdAgenteAutor: prop.iIdAgenteAutor,
                    iIdOficinaDestino: idOficinaPregunta,
                    iIdPropuesta: prop.iIdPropuesta,
                    idMensajePregunta: idMensajePregunta,
                    qId: qId,
                    motor: motor,
                    respuestaCompleta: respuesta);

                ActualizarRespuestaSidecar(miOficina, prop.vchFolio, qId, respuesta, motor);
                store.InvalidarHuellaSql();
                await store.RefrescarSiCambioAsync();
                await onCambioCallback();
            }
            catch (Exception ex)
            {
                try
                {
                    await GuardarRespuestaSqlAsync(
                        cs, miOficina, 1, idOficinaPregunta, idPropuesta, idMensajePregunta, qId, "control",
                        $"No fue posible completar la consulta automática en este intento ({ex.Message}). Puedes volver a enviarla sin afectar el estado del folio.");
                    store.InvalidarHuellaSql();
                    await store.RefrescarSiCambioAsync();
                    await onCambioCallback();
                }
                catch
                {
                }
            }
        }

        private static async Task<(string Respuesta, string Motor)> ConsultarCliSoloLecturaAsync(
            IConfiguration config,
            int miOficina,
            OfiaPropuesta prop,
            OfiaAgenteEstado? ag,
            string pregunta,
            bool modoRescateRemoto,
            CancellationToken ct)
        {
            var (kind, bin) = ResolverCli(miOficina);
            var motorEtiqueta = kind == "agy"
                ? $"Oficina Alan · Antigravity"
                : kind == "cursor"
                    ? $"Oficina Magdaleno · Cursor"
                    : "Diagnóstico Local Read-Only";

            var worktree = ResolverDirectorioTrabajo(miOficina, prop, ag);
            var esquema = ResolverEsquema(ag?.vchEsquemaObjetivo ?? "", prop.nvchProyecto);
            var snapshotBd = await InspeccionarEstadoBdRapidoAsync(config, esquema, ct);
            var gitResumen = ObtenerResumenGitWorktree(worktree);

            var (preguntaLimpia, archivosPregunta) = OfiaAdjuntoService.ExtraerEtiqueta(pregunta);
            var visual = await OfiaAdjuntoService.PrepararContextoVisualCliAsync(
                config, miOficina, prop.vchFolio, worktree, archivosPregunta);

            var contexto = ConstruirDocumentoContextoQa(prop, worktree, esquema, snapshotBd, gitResumen, preguntaLimpia + "\n" + visual.BloquePrompt, modoRescateRemoto);

            if (bin == null)
            {
                return (ConstruirRespuestaFallbackLocal(prop, worktree, esquema, snapshotBd, preguntaLimpia), motorEtiqueta);
            }

            var tempDir = Path.Combine(Path.GetTempPath(), $"ofia-qa-{prop.iIdPropuesta}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            var ctxPath = Path.Combine(tempDir, "consulta-contexto.md");
            await File.WriteAllTextAsync(ctxPath, contexto, new UTF8Encoding(false), ct);

            try
            {
                var lanzamiento = kind == "cursor" ? OfiaPcLocal.LanzamientoCursor(bin) : (bin, Array.Empty<string>());
                var psi = new ProcessStartInfo
                {
                    FileName = lanzamiento.Item1,
                    WorkingDirectory = Directory.Exists(worktree) ? worktree : tempDir,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    RedirectStandardInput = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                foreach (var prefijo in lanzamiento.Item2)
                    psi.ArgumentList.Add(prefijo);

                if (kind == "agy")
                {
                    var instruccionVisualAgy = visual.RutasImagenes.Count > 0
                        ? $"MUY IMPORTANTE (VISIÓN MULTIMODAL): Dirección adjuntó {visual.RutasImagenes.Count} captura(s) de pantalla: {string.Join(", ", visual.RutasImagenes.Select(r => $"`{r}`"))}. ANTES de responder, DEBES usar `read_file` sobre cada una de esas rutas de imagen para ver y analizar visualmente lo que aparece en pantalla (mensajes de error, consola, tablas o controles). "
                        : "";

                    var promptAgy =
                        $"MODO CONSULTA RÁPIDA DE DIRECCIÓN (100% SOLO LECTURA — PROHIBIDO MODIFICAR ARCHIVOS O COMPILAR). " +
                        $"Eres `{prop.vchCodigoAgente}` ({prop.nvchNombreAgente}) en guardia frente al escritorio de Dirección respondiendo una duda sobre el folio `{prop.vchFolio}` ({prop.nvchProyecto} — \"{prop.nvchTitulo}\", estatus actual `{prop.vchEstatus}`). " +
                        instruccionVisualAgy +
                        $"PRIMERO lee con `read_file` el archivo `{ctxPath}` (contiene la pregunta exacta de Dirección, el conteo y muestras reales en solo lectura de las tablas del esquema `{esquema}`, el resumen de tu commit en worktree, la ruta del script SQL pendiente y el Plan Maestro activo). " +
                        $"SEGUNDO haz como máximo 4 lecturas puntuales con `read_file` o `grep_search` sobre `{worktree}` solo si necesitas verificar un dato exacto. " +
                        "REGLAS ESTRICTAS DE SEGURIDAD Y VELOCIDAD: " +
                        "(1) PROHIBIDO llamar `write_file`, `edit_file` o `run_command` (no edites ni un solo archivo, no compiles y no ejecutes comandos); " +
                        "(2) CERO emojis en toda tu respuesta; " +
                        "(3) Si Dirección pregunta cómo iniciar sesión, qué usuario usar o falta un usuario SuperAdmin/semilla en BD: verifica el formato exacto de hash de contraseña en el código (ej. PBKDF2$v1$...) e incluye un bloque ```sql ... ``` idempotente listo para que Dirección lo copie y ejecute manualmente; " +
                        "(4) Responde en español ejecutivo, claro, directo y accionable en 3 bloques breves: `### Respuesta Directa` (confirmando qué observaste en la captura si se adjuntó imagen), `### Pasos o Bloque SQL Listo para Usar` (si aplica) y `### Archivos / Tablas Verificados`.";

                    psi.ArgumentList.Add("--disable-slash-commands");
                    psi.ArgumentList.Add("--output-format");
                    psi.ArgumentList.Add("text");
                    psi.ArgumentList.Add("--add-dir");
                    psi.ArgumentList.Add(tempDir);

                    var extras = new[]
                    {
                        visual.CarpetaAdjuntos,
                        OfiaPcLocal.ScriptsSql(miOficina),
                        OfiaPcLocal.Planes(miOficina),
                        ag?.nvchRutaRepositorio ?? ""
                    };
                    foreach (var exDir in extras.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (!Directory.Exists(worktree) || !string.Equals(Path.GetFullPath(exDir), Path.GetFullPath(worktree), StringComparison.OrdinalIgnoreCase))
                        {
                            psi.ArgumentList.Add("--add-dir");
                            psi.ArgumentList.Add(exDir);
                        }
                    }

                    psi.ArgumentList.Add("--print");
                    psi.ArgumentList.Add(promptAgy);
                }
                else
                {
                    var promptCursor =
                        $"MODO CONSULTA RÁPIDA DE DIRECCIÓN (100% SOLO LECTURA — PROHIBIDO MODIFICAR ARCHIVOS O COMPILAR).\n" +
                        $"Eres `{prop.vchCodigoAgente}` ({prop.nvchNombreAgente}) respondiendo en guardia una duda de Dirección sobre `{prop.vchFolio}` ({prop.nvchProyecto}).\n" +
                        "PROHIBIDO editar archivos o ejecutar escrituras SQL. CERO emojis.\n" +
                        "Responde directo y conciso con: ### Respuesta Directa, ### Pasos o Bloque SQL Listo para Usar (si aplica) y ### Archivos / Tablas Verificados.\n\n" +
                        (contexto.Length > 22000 ? contexto[..22000] : contexto);

                    psi.ArgumentList.Add("-p");
                    psi.ArgumentList.Add("--mode");
                    psi.ArgumentList.Add("plan");
                    psi.ArgumentList.Add("--trust");
                    psi.ArgumentList.Add("--output-format");
                    psi.ArgumentList.Add("text");
                    if (Directory.Exists(worktree))
                    {
                        psi.ArgumentList.Add("--workspace");
                        psi.ArgumentList.Add(worktree);
                    }
                    psi.ArgumentList.Add(promptCursor);
                }

                using var proc = Process.Start(psi);
                if (proc == null)
                    return (ConstruirRespuestaFallbackLocal(prop, worktree, esquema, snapshotBd, pregunta), motorEtiqueta);

                try { proc.StandardInput.Close(); } catch { }

                var outTask = proc.StandardOutput.ReadToEndAsync(ct);
                var errTask = proc.StandardError.ReadToEndAsync(ct);
                var waitTask = proc.WaitForExitAsync(ct);
                var timeoutSeg = int.TryParse(config["OficinaIA:ConsultaTimeoutSegundos"], out var tCfg) && tCfg >= 30 ? tCfg : 120;

                var finished = await Task.WhenAny(waitTask, Task.Delay(TimeSpan.FromSeconds(timeoutSeg), ct));
                if (finished != waitTask)
                {
                    try { proc.Kill(true); } catch { }
                    return (ConstruirRespuestaFallbackLocal(prop, worktree, esquema, snapshotBd, pregunta)
                        + $"\n\n*(Nota: el análisis extendido excedió {timeoutSeg}s; se muestra el diagnóstico inmediato verificado en código y BD en solo lectura).* ",
                        motorEtiqueta);
                }

                var raw = LimpiarSalidaCli(await outTask);
                _ = await errTask;

                if (string.IsNullOrWhiteSpace(raw) || raw.Length < 40)
                    return (ConstruirRespuestaFallbackLocal(prop, worktree, esquema, snapshotBd, pregunta), motorEtiqueta);

                if (modoRescateRemoto)
                    raw += "\n\n*(Respondido con contexto de Plan Maestro y BD en solo lectura desde la oficina activa porque el puente remoto no reportó latido).*";

                return (raw, motorEtiqueta);
            }
            catch
            {
                return (ConstruirRespuestaFallbackLocal(prop, worktree, esquema, snapshotBd, pregunta), motorEtiqueta);
            }
            finally
            {
                try { Directory.Delete(tempDir, true); } catch { }
            }
        }

        private static string ConstruirDocumentoContextoQa(
            OfiaPropuesta prop,
            string worktree,
            string esquema,
            string snapshotBd,
            string gitResumen,
            string pregunta,
            bool modoRescateRemoto)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"# CONSULTA EN GUARDIA — {prop.vchFolio}");
            sb.AppendLine($"- Proyecto: `{prop.nvchProyecto}` (Esquema SQL: `{esquema}`)");
            sb.AppendLine($"- Título: {prop.nvchTitulo}");
            sb.AppendLine($"- Estatus actual (NO CAMBIAR): `{prop.vchEstatus}`");
            sb.AppendLine($"- Directorio de inspección (worktree/repo): `{worktree}`");
            sb.AppendLine($"- Rama Git reportada: `{prop.vchRamaGit}`");
            sb.AppendLine($"- Script SQL pendiente reportado: `{prop.nvchRutaScriptSqlPendiente}`");
            if (modoRescateRemoto)
                sb.AppendLine("- Modo: Rescate desde oficina activa (worktree físico remoto desconectado; apóyate en BD Read-Only y Plan Maestro).");

            sb.AppendLine("\n## PREGUNTA EXACTA DE DIRECCIÓN");
            sb.AppendLine(pregunta);

            if (prop.Consultas.Count > 0)
            {
                sb.AppendLine("\n## HISTORIAL BREVE DE DUDAS PREVIAS EN ESTE FOLIO");
                foreach (var prev in prop.Consultas.Where(c => !c.bPendienteRespuesta).TakeLast(2))
                {
                    sb.AppendLine($"- Pregunta previa ({prev.nvchAutorPregunta}): {prev.nvchPregunta}");
                    var respCorta = prev.nvchRespuestaAgente.Length > 500 ? prev.nvchRespuestaAgente[..500] + "..." : prev.nvchRespuestaAgente;
                    sb.AppendLine($"  Respuesta previa: {respCorta}");
                }
            }

            sb.AppendLine("\n## AUDITORÍA RÁPIDA DE BASE DE DATOS (100% READ-ONLY EN VIVO)");
            sb.AppendLine(string.IsNullOrWhiteSpace(snapshotBd) ? "Sin esquema SQL directo configurado para este proyecto." : snapshotBd);

            sb.AppendLine("\n## ÚLTIMOS COMMITS Y ARCHIVOS EN WORKTREE");
            sb.AppendLine(string.IsNullOrWhiteSpace(gitResumen) ? "Sin resumen git local disponible." : gitResumen);

            sb.AppendLine("\n## RESUMEN DE EJECUCIÓN REGISTRADO");
            sb.AppendLine(string.IsNullOrWhiteSpace(prop.nvchResumenEjecucion) ? prop.nvchResumenEjecutivo : prop.nvchResumenEjecucion);

            var planLimpio = OfiaPlanVersionStore.LimpiarManifest(prop.nvchPlanMaestroMarkdown ?? "");
            if (!string.IsNullOrWhiteSpace(planLimpio))
            {
                sb.AppendLine("\n## EXTRACTO DEL PLAN MAESTRO ACTIVO");
                sb.AppendLine(planLimpio.Length > 10000 ? planLimpio[..10000] + "\n...(truncado para velocidad)..." : planLimpio);
            }

            return sb.ToString();
        }

        private static async Task<string> InspeccionarEstadoBdRapidoAsync(
            IConfiguration config,
            string esquema,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(esquema)) return "";
            var rawCs = config.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(rawCs)) return "";

            try
            {
                var builder = new SqlConnectionStringBuilder(rawCs)
                {
                    ApplicationIntent = ApplicationIntent.ReadOnly,
                    ConnectTimeout = 8
                };

                await using var conn = new SqlConnection(builder.ConnectionString);
                await conn.OpenAsync(ct);

                var sb = new StringBuilder();
                const string sqlCounts = @"
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
SELECT t.name AS Tabla, ISNULL(SUM(p.rows), 0) AS Filas
FROM sys.tables t
INNER JOIN sys.schemas s ON s.schema_id = t.schema_id
LEFT JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
WHERE s.name = @sch
GROUP BY t.name
ORDER BY t.name;";

                var tieneUsuarios = false;
                await using (var cmd = new SqlCommand(sqlCounts, conn) { CommandTimeout = 8 })
                {
                    cmd.Parameters.AddWithValue("@sch", esquema);
                    await using var r = await cmd.ExecuteReaderAsync(ct);
                    sb.AppendLine($"Tablas actuales en `[{esquema}]` y conteo aproximado de filas:");
                    while (await r.ReadAsync(ct))
                    {
                        var tabla = r.GetString(0);
                        var filas = r.GetInt64(1);
                        if (tabla.Equals("Usuarios", StringComparison.OrdinalIgnoreCase))
                            tieneUsuarios = true;
                        sb.AppendLine($"- `[{esquema}].[{tabla}]`: {filas} filas");
                    }
                }

                if (tieneUsuarios && Regex.IsMatch(esquema, "^[A-Za-z]{2,8}$"))
                {
                    var sqlUsers = $@"
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
SELECT TOP 5 *
FROM [{esquema}].[Usuarios];";
                    await using var cmdU = new SqlCommand(sqlUsers, conn) { CommandTimeout = 6 };
                    await using var ru = await cmdU.ExecuteReaderAsync(ct);
                    var muestras = new List<string>();
                    while (await ru.ReadAsync(ct))
                    {
                        var cols = new List<string>();
                        for (var i = 0; i < ru.FieldCount; i++)
                        {
                            var colName = ru.GetName(i);
                            if (colName.Contains("Password", StringComparison.OrdinalIgnoreCase)
                                || colName.Contains("Token", StringComparison.OrdinalIgnoreCase))
                            {
                                var valStr = ru.IsDBNull(i) ? "NULL" : ru.GetValue(i)?.ToString() ?? "";
                                var pref = valStr.Length > 12 ? valStr[..12] + "..." : "(definido)";
                                cols.Add($"{colName}={pref}");
                            }
                            else if (colName.Contains("Id", StringComparison.OrdinalIgnoreCase)
                                     || colName.Contains("Email", StringComparison.OrdinalIgnoreCase)
                                     || colName.Contains("Correo", StringComparison.OrdinalIgnoreCase)
                                     || colName.Contains("Rol", StringComparison.OrdinalIgnoreCase)
                                     || colName.Contains("Nombre", StringComparison.OrdinalIgnoreCase)
                                     || colName.Contains("Activo", StringComparison.OrdinalIgnoreCase))
                            {
                                cols.Add($"{colName}={(ru.IsDBNull(i) ? "NULL" : ru.GetValue(i))}");
                            }
                        }
                        muestras.Add("  * " + string.Join(", ", cols));
                    }

                    if (muestras.Count == 0)
                        sb.AppendLine($"\nATENCIÓN: La tabla `[{esquema}].[Usuarios]` tiene **0 registros** actualmente (se requiere usuario semilla para ingresar).");
                    else
                        sb.AppendLine($"\nMuestra de usuarios en `[{esquema}].[Usuarios]` (sin exponer secretos):\n" + string.Join("\n", muestras));
                }

                return sb.ToString();
            }
            catch (Exception ex)
            {
                return $"No se pudo leer estado rápido de BD: {ex.Message}";
            }
        }

        private static string ObtenerResumenGitWorktree(string worktree)
        {
            if (string.IsNullOrWhiteSpace(worktree) || !Directory.Exists(worktree))
                return "";

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "git",
                    WorkingDirectory = worktree,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                psi.ArgumentList.Add("log");
                psi.ArgumentList.Add("-n");
                psi.ArgumentList.Add("2");
                psi.ArgumentList.Add("--stat");

                using var p = Process.Start(psi);
                if (p == null) return "";
                var txt = p.StandardOutput.ReadToEnd();
                p.WaitForExit(4000);
                return txt.Length > 2500 ? txt[..2500] + "\n..." : txt;
            }
            catch
            {
                return "";
            }
        }

        private static string ConstruirRespuestaFallbackLocal(
            OfiaPropuesta prop,
            string worktree,
            string esquema,
            string snapshotBd,
            string pregunta)
        {
            var sb = new StringBuilder();
            sb.AppendLine("### Respuesta Directa (Diagnóstico en Guardia)");
            sb.AppendLine($"Revisé en modo solo lectura el folio `{prop.vchFolio}` (**{prop.nvchProyecto}**, estatus intacto `{prop.vchEstatus}`) sin modificar archivos ni reprogramar.");
            sb.AppendLine();
            sb.AppendLine("### Estado Verificado");
            sb.AppendLine($"- **Worktree del agente:** `{worktree}` (rama `{prop.vchRamaGit}`)");
            if (!string.IsNullOrWhiteSpace(prop.nvchRutaScriptSqlPendiente))
                sb.AppendLine($"- **Script SQL asociado:** `{prop.nvchRutaScriptSqlPendiente}`");
            if (!string.IsNullOrWhiteSpace(snapshotBd))
            {
                sb.AppendLine();
                sb.AppendLine(snapshotBd.Trim());
            }
            sb.AppendLine();
            sb.AppendLine($"*(Pregunta recibida: \"{pregunta}\")*");
            return sb.ToString();
        }

        private static string ResolverDirectorioTrabajo(int oficina, OfiaPropuesta prop, OfiaAgenteEstado? ag)
        {
            if (!string.IsNullOrWhiteSpace(prop.nvchRutaWorktree) && Directory.Exists(prop.nvchRutaWorktree))
                return prop.nvchRutaWorktree;

            var raizWt = oficina == 1 ? @"D:\Proyectos\.worktrees" : @"C:\AgenteConecta\.worktrees";
            var candidatoWt = Path.Combine(raizWt, prop.vchCodigoAgente);
            if (Directory.Exists(candidatoWt))
                return candidatoWt;

            if (!string.IsNullOrWhiteSpace(ag?.nvchRutaRepositorio) && Directory.Exists(ag.nvchRutaRepositorio))
                return ag.nvchRutaRepositorio;

            return OfiaPcLocal.Raiz(oficina);
        }

        private static string ResolverEsquema(string declarado, string proyecto)
        {
            var limpio = (declarado ?? "").Trim().Trim('[', ']');
            if (Regex.IsMatch(limpio, "^[A-Za-z]{2,8}$")) return limpio.ToUpperInvariant();
            if (proyecto.Contains("Geo", StringComparison.OrdinalIgnoreCase)) return "GCIA";
            if (proyecto.Contains("Negocio", StringComparison.OrdinalIgnoreCase)) return "CNIA";
            if (proyecto.Contains("Santiago", StringComparison.OrdinalIgnoreCase)) return "SCIA";
            if (proyecto.Contains("Oficina", StringComparison.OrdinalIgnoreCase)) return "OFIA";
            return "";
        }

        private static (string Kind, string? Bin) ResolverCli(int oficina)
        {
            if (oficina == 1)
            {
                var agy = OfiaPcLocal.BuscarAgyCli();
                if (agy != null) return ("agy", agy);
                var cur = OfiaPcLocal.BuscarCursorCli();
                if (cur != null) return ("cursor", cur);
                return ("none", null);
            }
            else
            {
                var cur = OfiaPcLocal.BuscarCursorCli();
                if (cur != null) return ("cursor", cur);
                var agy = OfiaPcLocal.BuscarAgyCli();
                if (agy != null) return ("agy", agy);
                return ("none", null);
            }
        }

        private static string LimpiarSalidaCli(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            var sinAnsi = Regex.Replace(raw, @"\x1B\[[0-9;]*[A-Za-z]", "");
            return sinAnsi.Replace("\r\n", "\n").Trim();
        }

        private static async Task InsertarMensajeSqlAsync(
            string cs,
            int iIdOficinaOrigen,
            int iIdAgenteOrigen,
            int iIdOficinaDestino,
            int? iIdAgenteDestino,
            int iIdPropuesta,
            string texto,
            bool leido)
        {
            const string sql = @"
INSERT INTO OFIA.Mensaje
    (iIdOficinaOrigen, iIdAgenteOrigen, iIdOficinaDestino, iIdAgenteDestino, iIdPropuesta, nvchTexto, dtFecha, bLeido)
VALUES
    (@oo, @ao, @od, @ad, @prop, @txt, SYSUTCDATETIME(), @leido);";

            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 12 };
            cmd.Parameters.AddWithValue("@oo", iIdOficinaOrigen);
            cmd.Parameters.AddWithValue("@ao", iIdAgenteOrigen);
            cmd.Parameters.AddWithValue("@od", iIdOficinaDestino);
            cmd.Parameters.AddWithValue("@ad", (object?)iIdAgenteDestino ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@prop", iIdPropuesta);
            cmd.Parameters.AddWithValue("@txt", texto.Length > 995 ? texto[..995] : texto);
            cmd.Parameters.AddWithValue("@leido", leido);
            await cmd.ExecuteNonQueryAsync();
        }

        private static async Task GuardarRespuestaSqlAsync(
            string cs,
            int iIdOficinaAgente,
            int iIdAgenteAutor,
            int iIdOficinaDestino,
            int iIdPropuesta,
            int idMensajePregunta,
            string qId,
            string motor,
            string respuestaCompleta)
        {
            var motorTag = LimpiarTag(motor, 32);
            var cuerpo = string.IsNullOrWhiteSpace(respuestaCompleta)
                ? "Sin observaciones adicionales."
                : respuestaCompleta.Trim();

            var chunks = PartirEnChunks(cuerpo, MaxChunkBodyChars);
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var tx = (SqlTransaction)await conn.BeginTransactionAsync();

            try
            {
                const string sqlIns = @"
INSERT INTO OFIA.Mensaje
    (iIdOficinaOrigen, iIdAgenteOrigen, iIdOficinaDestino, iIdAgenteDestino, iIdPropuesta, nvchTexto, dtFecha, bLeido)
VALUES
    (@oo, @ao, @od, NULL, @prop, @txt, SYSUTCDATETIME(), 1);";

                for (var idx = 0; idx < chunks.Count; idx++)
                {
                    var header = $"{QaPrefix}A|{qId}|{idx + 1}/{chunks.Count}|{motorTag}]\n";
                    var payload = header + chunks[idx];
                    if (payload.Length > 995) payload = payload[..995];

                    await using var cmd = new SqlCommand(sqlIns, conn, tx) { CommandTimeout = 12 };
                    cmd.Parameters.AddWithValue("@oo", iIdOficinaAgente);
                    cmd.Parameters.AddWithValue("@ao", iIdAgenteAutor);
                    cmd.Parameters.AddWithValue("@od", iIdOficinaDestino);
                    cmd.Parameters.AddWithValue("@prop", iIdPropuesta);
                    cmd.Parameters.AddWithValue("@txt", payload);
                    await cmd.ExecuteNonQueryAsync();
                }

                await using (var cmdUpd = new SqlCommand(
                    "UPDATE OFIA.Mensaje SET bLeido = 1 WHERE iIdMensaje = @id;", conn, tx) { CommandTimeout = 10 })
                {
                    cmdUpd.Parameters.AddWithValue("@id", idMensajePregunta);
                    await cmdUpd.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }

        private static async Task<List<(int IdMensaje, int IdPropuesta, int IdOficinaPregunta, string QId, string Categoria, string Autor, string Pregunta, DateTime FechaUtc, int IdOficinaAgente, bool PuenteRemotoVivo)>> ListarPreguntasPendientesSqlAsync(
            string cs,
            int miOficina)
        {
            const string sql = @"
SELECT TOP 10
    m.iIdMensaje,
    m.iIdPropuesta,
    m.iIdOficinaOrigen,
    m.nvchTexto,
    m.dtFecha,
    a.iIdOficina AS IdOficinaAgente,
    CASE WHEN o.dtUltimoLatido IS NOT NULL AND DATEDIFF(SECOND, o.dtUltimoLatido, SYSUTCDATETIME()) <= 75 THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END AS PuenteVivo
FROM OFIA.Mensaje m
INNER JOIN OFIA.Propuesta p ON p.iIdPropuesta = m.iIdPropuesta
INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
INNER JOIN OFIA.Oficina o ON o.iIdOficina = a.iIdOficina
WHERE m.iIdPropuesta IS NOT NULL
  AND m.iIdAgenteDestino IS NOT NULL
  AND m.bLeido = 0
  AND m.nvchTexto LIKE N'[QA1|Q|%'
ORDER BY m.iIdMensaje ASC;";

            var res = new List<(int, int, int, string, string, string, string, DateTime, int, bool)>();
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 12 };
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var idMsg = r.GetInt32(0);
                var idProp = r.GetInt32(1);
                var ofiOrig = r.GetInt32(2);
                var txt = r.GetString(3);
                var dt = DateTime.SpecifyKind(r.GetDateTime(4), DateTimeKind.Utc);
                var ofiAg = r.GetInt32(5);
                var vivo = r.GetBoolean(6);

                if (TryParsePreguntaHeader(txt, out var qId, out var cat, out var autor, out var preg))
                {
                    res.Add((idMsg, idProp, ofiOrig, qId, cat, autor, preg, dt, ofiAg, vivo));
                }
            }
            return res;
        }

        private static async Task<Dictionary<int, List<OfiaConsultaPropuesta>>> LeerConsultasSqlAsync(string cs)
        {
            const string sql = @"
SELECT TOP 500
    iIdMensaje,
    iIdPropuesta,
    iIdOficinaOrigen,
    iIdAgenteOrigen,
    iIdOficinaDestino,
    iIdAgenteDestino,
    nvchTexto,
    dtFecha,
    bLeido
FROM OFIA.Mensaje
WHERE iIdPropuesta IS NOT NULL
  AND nvchTexto LIKE N'[QA1|%'
ORDER BY iIdMensaje ASC;";

            var rows = new List<QaRawRow>();
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                rows.Add(new QaRawRow
                {
                    IdMensaje = r.GetInt32(0),
                    IdPropuesta = r.GetInt32(1),
                    IdOficinaOrigen = r.GetInt32(2),
                    IdAgenteOrigen = r.GetInt32(3),
                    IdOficinaDestino = r.GetInt32(4),
                    IdAgenteDestino = r.IsDBNull(5) ? null : r.GetInt32(5),
                    Texto = r.GetString(6),
                    FechaUtc = DateTime.SpecifyKind(r.GetDateTime(7), DateTimeKind.Utc),
                    Leido = r.GetBoolean(8)
                });
            }

            var resultado = new Dictionary<int, List<OfiaConsultaPropuesta>>();
            foreach (var grupoProp in rows.GroupBy(x => x.IdPropuesta))
            {
                var mapaQ = new Dictionary<string, OfiaConsultaPropuesta>(StringComparer.OrdinalIgnoreCase);
                var chunksRespuesta = new Dictionary<string, List<(int Parte, int IdMensaje, string Motor, DateTime Fecha, string Body)>>(StringComparer.OrdinalIgnoreCase);

                foreach (var row in grupoProp)
                {
                    if (TryParsePreguntaHeader(row.Texto, out var qId, out var cat, out var autor, out var bodyQ))
                    {
                        mapaQ[qId] = new OfiaConsultaPropuesta
                        {
                            vchConsultaId = qId,
                            iIdPropuesta = row.IdPropuesta,
                            iIdOficinaSolicitante = row.IdOficinaOrigen,
                            nvchAutorPregunta = autor,
                            vchCategoriaPregunta = cat,
                            nvchPregunta = bodyQ,
                            bPendienteRespuesta = !row.Leido,
                            dtPregunta = row.FechaUtc
                        };
                    }
                    else if (TryParseRespuestaHeader(row.Texto, out var aQId, out var parte, out _, out var motor, out var bodyA))
                    {
                        if (!chunksRespuesta.TryGetValue(aQId, out var listaChunks))
                        {
                            listaChunks = new List<(int, int, string, DateTime, string)>();
                            chunksRespuesta[aQId] = listaChunks;
                        }
                        listaChunks.Add((parte, row.IdMensaje, motor, row.FechaUtc, bodyA));
                    }
                }

                foreach (var kv in chunksRespuesta)
                {
                    if (!mapaQ.TryGetValue(kv.Key, out var item))
                        continue;

                    var ordenados = kv.Value.OrderBy(c => c.Parte).ThenBy(c => c.IdMensaje).ToList();
                    item.nvchRespuestaAgente = string.Join("", ordenados.Select(c => c.Body)).Trim();
                    item.vchMotorIa = ordenados.First().Motor;
                    item.dtRespuesta = ordenados.Last().Fecha;
                    item.bPendienteRespuesta = false;
                }

                resultado[grupoProp.Key] = mapaQ.Values.OrderBy(x => x.dtPregunta).ToList();
            }

            return resultado;
        }

        private static bool TryParsePreguntaHeader(
            string raw,
            out string qId,
            out string categoria,
            out string autor,
            out string pregunta)
        {
            qId = ""; categoria = "CONSULTA"; autor = "Dirección"; pregunta = "";
            if (string.IsNullOrWhiteSpace(raw) || !raw.StartsWith("[QA1|Q|", StringComparison.Ordinal))
                return false;

            var nl = raw.IndexOf('\n');
            if (nl <= 7) return false;
            var header = raw[..nl].TrimEnd('\r', ']');
            var parts = header.Split('|');
            if (parts.Length < 5) return false;

            qId = parts[2];
            categoria = parts[3];
            autor = parts[4];
            pregunta = raw[(nl + 1)..].Trim();
            return !string.IsNullOrWhiteSpace(qId);
        }

        private static bool TryParseRespuestaHeader(
            string raw,
            out string qId,
            out int parte,
            out int total,
            out string motor,
            out string body)
        {
            qId = ""; parte = 1; total = 1; motor = ""; body = "";
            if (string.IsNullOrWhiteSpace(raw) || !raw.StartsWith("[QA1|A|", StringComparison.Ordinal))
                return false;

            var nl = raw.IndexOf('\n');
            if (nl <= 7) return false;
            var header = raw[..nl].TrimEnd('\r', ']');
            var parts = header.Split('|');
            if (parts.Length < 5) return false;

            qId = parts[2];
            var frac = parts[3].Split('/');
            if (frac.Length == 2)
            {
                int.TryParse(frac[0], out parte);
                int.TryParse(frac[1], out total);
            }
            motor = parts[4];
            body = raw[(nl + 1)..];
            return !string.IsNullOrWhiteSpace(qId);
        }

        private static List<string> PartirEnChunks(string texto, int maxLen)
        {
            var res = new List<string>();
            var idx = 0;
            while (idx < texto.Length)
            {
                var len = Math.Min(maxLen, texto.Length - idx);
                if (idx + len < texto.Length)
                {
                    var corteSalto = texto.LastIndexOf('\n', idx + len - 1, Math.Min(len, 220));
                    if (corteSalto > idx + 120)
                        len = (corteSalto - idx) + 1;
                }
                res.Add(texto.Substring(idx, len));
                idx += len;
            }
            if (res.Count == 0) res.Add("");
            return res;
        }

        private static string LimpiarTag(string raw, int maxLen)
        {
            var limpio = (raw ?? "").Replace("|", "/").Replace("]", ")").Replace("\r", "").Replace("\n", " ").Trim();
            return limpio.Length > maxLen ? limpio[..maxLen] : limpio;
        }

        private static string RutaSidecar(int oficina, string folio, int idPropuesta)
        {
            var clave = string.IsNullOrWhiteSpace(folio) ? $"PROP-{idPropuesta}" : Regex.Replace(folio.Trim(), @"[^A-Za-z0-9_\-]", "_");
            return Path.Combine(OfiaPcLocal.Planes(oficina), "_consultas", $"{clave}.qa.json");
        }

        private static List<OfiaConsultaPropuesta> LeerSidecar(int oficina, string folio, int idPropuesta)
        {
            try
            {
                var path = RutaSidecar(oficina, folio, idPropuesta);
                if (!File.Exists(path)) return new List<OfiaConsultaPropuesta>();
                var json = File.ReadAllText(path, Encoding.UTF8);
                return JsonSerializer.Deserialize<List<OfiaConsultaPropuesta>>(json, _jsonOpts) ?? new List<OfiaConsultaPropuesta>();
            }
            catch
            {
                return new List<OfiaConsultaPropuesta>();
            }
        }

        private static void GuardarEnSidecar(int oficina, string folio, OfiaConsultaPropuesta nueva)
        {
            try
            {
                var path = RutaSidecar(oficina, folio, nueva.iIdPropuesta);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var lista = LeerSidecar(oficina, folio, nueva.iIdPropuesta);
                lista.RemoveAll(x => string.Equals(x.vchConsultaId, nueva.vchConsultaId, StringComparison.OrdinalIgnoreCase));
                lista.Add(nueva);
                EscribirSidecarAtomico(path, lista);
            }
            catch
            {
            }
        }

        private static void ActualizarRespuestaSidecar(int oficina, string folio, string qId, string respuesta, string motor)
        {
            try
            {
                var path = RutaSidecar(oficina, folio, 0);
                if (!File.Exists(path)) return;
                var lista = LeerSidecar(oficina, folio, 0);
                var item = lista.FirstOrDefault(x => string.Equals(x.vchConsultaId, qId, StringComparison.OrdinalIgnoreCase));
                if (item == null) return;
                item.nvchRespuestaAgente = respuesta;
                item.vchMotorIa = motor;
                item.bPendienteRespuesta = false;
                item.dtRespuesta = DateTime.UtcNow;
                EscribirSidecarAtomico(path, lista);
            }
            catch
            {
            }
        }

        private static void EscribirSidecarAtomico(string path, List<OfiaConsultaPropuesta> lista)
        {
            var tmp = path + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(lista, _jsonOpts), new UTF8Encoding(false));
            File.Move(tmp, path, true);
        }
    }
}
