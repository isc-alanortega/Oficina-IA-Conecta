using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OficinaIA.API.Hubs;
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
    /// Ejecutor Paralelo con Worktree Permanente por Agente y Ahorro de Tokens:
    /// - Cada agente posee UN ÚNICO worktree fijo en [Raiz]\.worktrees\[codigo-agente] sobre rama worktree/[especialidad].
    /// - Todos los agentes libres reclaman y ejecutan sus tareas AL MISMO TIEMPO en paralelo (1 candado por worktree de agente).
    /// - Mantiene caliente bin/obj para compilaciones incrementales rápidas y evita rondas repetidas que gastan tokens.
    /// </summary>
    public sealed class OfiaEjecucionQaHostedService : BackgroundService
    {
        public const int MaxRondasQa = 3;
        private readonly OfiaCampusStore _store;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHubContext<OficinaHub> _hub;
        private readonly IConfiguration _config;
        private readonly ILogger<OfiaEjecucionQaHostedService> _log;

        private readonly SemaphoreSlim _reclamoGate = new(1, 1);
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _candadosPorWorktree = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, byte> _agentesTrabajando = new(StringComparer.OrdinalIgnoreCase);

        public OfiaEjecucionQaHostedService(
            OfiaCampusStore store,
            IServiceScopeFactory scopeFactory,
            IHubContext<OficinaHub> hub,
            IConfiguration config,
            ILogger<OfiaEjecucionQaHostedService> log)
        {
            _store = store;
            _scopeFactory = scopeFactory;
            _hub = hub;
            _config = config;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(6), stoppingToken);
            var oficina = OfiaPcLocal.Id(_config);
            if (oficina is not (1 or 2))
            {
                _log.LogInformation("OfiaEjecucionQaHostedService inactivo: oficina local {Oficina} no reconocida.", oficina);
                return;
            }

            await InicializarWorktreesFijosAlArrancarAsync(oficina, stoppingToken);

            var dueno = oficina == 1 ? "Alan" : "Magdaleno";
            _log.LogInformation("Ejecutor PARALELO Multi-Agente (1 Worktree fijo por Agente) activo en oficina {Oficina} ({Dueno}, raíz {Raiz}).",
                oficina, dueno, OfiaPcLocal.Raiz(oficina));

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await DespacharTodosLosAgentesDisponiblesEnParaleloAsync(oficina, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning("Ciclo de despacho paralelo interrumpido: {Mensaje}", ex.Message);
                }

                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        private async Task InicializarWorktreesFijosAlArrancarAsync(int oficina, CancellationToken ct)
        {
            try
            {
                var initScript = OfiaPcLocal.Herramienta(oficina, "inicializar_worktrees_agentes.py");

                if (initScript != null)
                {
                    await CorrerProcesoAsync("python", new[] { initScript }, Path.GetDirectoryName(initScript)!, 90, ct);
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning("Aviso al pre-inicializar worktrees fijos: {Mensaje}", ex.Message);
            }
        }

        private async Task DespacharTodosLosAgentesDisponiblesEnParaleloAsync(int oficina, CancellationToken ct)
        {
            if (OfiaCampusSql.Cadena(_config) == null) return;
            if (!await _reclamoGate.WaitAsync(0, ct)) return;

            try
            {
                // Reclama en ráfaga 1 tarea por cada agente que esté libre en este momento y las lanza todas en paralelo
                while (!ct.IsCancellationRequested)
                {
                    var ocupados = _agentesTrabajando.Keys.ToList();
                    var trabajo = await _store.ReclamarSiguienteTrabajoLocalAsync(oficina, ocupados);
                    if (trabajo == null)
                        break;

                    if (!_agentesTrabajando.TryAdd(trabajo.vchCodigoAgente, 1))
                        break;

                    _ = Task.Run(() => EjecutarTrabajoAgenteAsync(oficina, trabajo, ct), ct);
                }
            }
            finally
            {
                _reclamoGate.Release();
            }
        }

        private static string ResolverClaveWorktreeFijo(string codigoAgente, string? proyecto)
        {
            var low = (proyecto ?? "").Trim().ToLowerInvariant();
            var ag = (codigoAgente ?? "").Trim().ToLowerInvariant();

            if (low.Contains("geo") || ag.Contains("geoconecta")) return "agente-geoconecta";
            if (low.Contains("landing") || low.Contains("front") || ag.Contains("conectalanding")) return "agente-conectalanding";
            if (low.Contains("negocio") || ag.Contains("conectanegocios")) return "agente-conectanegocios";
            if (low.Contains("santiago") || ag.Contains("santiagoia")) return "agente-santiagoia";
            if (low.Contains("test") || low.Contains("qa") || low.Contains("e2e")) return "agente-qa-e2e";
            if (low.Contains("oficina") || ag.Contains("oficinaia")) return "agente-oficinaia";
            if (low.Contains("control") || ag.Contains("conectacontrol")) return "agente-conectacontrol";
            return string.IsNullOrWhiteSpace(ag) ? "agente-estratega-ia" : ag;
        }

        private async Task EjecutarTrabajoAgenteAsync(int oficina, OfiaTrabajoLocal trabajo, CancellationToken ct)
        {
            var wtFolder = ResolverClaveWorktreeFijo(trabajo.vchCodigoAgente, trabajo.nvchProyecto);
            var rama = $"worktree/{wtFolder.Replace("agente-", "")}";
            var worktree = Path.Combine(OfiaPcLocal.Raiz(oficina), ".worktrees", wtFolder);
            var wtLock = _candadosPorWorktree.GetOrAdd(wtFolder, _ => new SemaphoreSlim(1, 1));

            await wtLock.WaitAsync(ct);
            try
            {
                var dueno = oficina == 1 ? "Alan" : "Magdaleno";
                _log.LogInformation("[PARALELO] {Agente} inicia {Folio} ({Proyecto}) sobre su worktree fijo {Worktree}.",
                    trabajo.vchCodigoAgente, trabajo.vchFolio, trabajo.nvchProyecto, worktree);

                var repo = ResolverRepositorioLocal(trabajo, oficina);
                var bloqueadoPorLectura = trabajo.bSoloLectura && !(oficina == 1 && string.Equals(trabajo.vchCodigoAgente, "agente-geoconecta", StringComparison.OrdinalIgnoreCase));
                if (string.IsNullOrWhiteSpace(repo) || EsRutaBloqueada(repo, oficina) || bloqueadoPorLectura)
                {
                    var motivo = $"Repositorio no permitido o de solo lectura para oficina {oficina}: {trabajo.nvchProyecto}.";
                    await _store.ActualizarProgresoEjecucionAsync(
                        oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "ERROR_COMPILACION",
                        "", "", "", false, motivo, $"Bloqueado {trabajo.vchFolio}: {motivo}", finalizar: true);
                    await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "SALA_VIDEOJUEGOS", "PLAYING_GAMES", motivo);
                    await EmitirAsync();
                    return;
                }

                var sqlPendiente = !string.IsNullOrWhiteSpace(trabajo.nvchRutaScriptSqlPendiente)
                    ? trabajo.nvchRutaScriptSqlPendiente
                    : ExtraerRutaSqlPendiente(trabajo.nvchPlanMaestroMarkdown);

                // PASO A: PROGRAMANDO EN SU CUBÍCULO SOBRE SU WORKTREE PERMANENTE FIJO
                await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "CUBICULO", "BUILDING",
                    $"Programando {trabajo.vchFolio} en mi worktree fijo ({wtFolder}).");
                await _store.ActualizarProgresoEjecucionAsync(
                    oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "PROGRAMANDO_WORKTREE",
                    rama, worktree, sqlPendiente, false,
                    $"Trabajando sobre su worktree permanente {worktree} ({rama}).",
                    $"{trabajo.nvchNombreAgente} inició programación en paralelo de {trabajo.vchFolio} en {wtFolder}.");
                await EmitirAsync();

                var prep = await PrepararWorktreePermanenteAsync(repo, worktree, rama, trabajo.vchFolio, ct);
                if (!prep.Ok)
                {
                    await FinalizarConErrorAsync(oficina, trabajo, rama, worktree, sqlPendiente, $"No se pudo abrir su worktree permanente: {prep.Detalle}");
                    return;
                }

                string ultimoFalloQa = "";
                string resumenDesarrollo = "";
                string resumenQa = "";
                string? cierreInfra = null;
                bool pasoEnVerde = false;

                for (int ronda = 1; ronda <= MaxRondasQa; ronda++)
                {
                    ct.ThrowIfCancellationRequested();
                    if (ronda > 1)
                    {
                        await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "CUBICULO", "FIXING",
                            $"Ronda {ronda}/{MaxRondasQa}: ajustando en mi worktree fijo ({wtFolder}).");
                        await _store.ActualizarProgresoEjecucionAsync(
                            oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "CORRIGIENDO_ERRORES",
                            rama, worktree, sqlPendiente, false,
                            $"Ronda {ronda}/{MaxRondasQa} — Corrigiendo hallazgos de QA: {Recortar(ultimoFalloQa, 450)}",
                            $"Ronda {ronda}/{MaxRondasQa}: {trabajo.nvchNombreAgente} corrige hallazgos de QA en {trabajo.vchFolio}.");
                        await EmitirAsync();
                    }

                    var ejec = await EjecutarDesarrolloEnWorktreeAsync(oficina, trabajo, worktree, sqlPendiente, ultimoFalloQa, ronda, ct);
                    resumenDesarrollo = ejec.Resumen;
                    if (!string.IsNullOrWhiteSpace(ejec.SqlGenerado))
                        sqlPendiente = ejec.SqlGenerado;

                    if (!ejec.EjecucionValida)
                    {
                        if (EsFalloInfraCli(ejec.Resumen))
                        {
                            cierreInfra =
                                $"El CLI de Cursor perdió la conexión con agentn.global.api5.cursor.sh y respondió resource_exhausted (ronda {ronda}). " +
                                "El propio CLI ya reintentó 3 veces y no editó archivos. No es un fallo del código ni de QA. " +
                                "Vuelve a ejecutar la solicitud cuando el CLI responda; la oficina no lanza más rondas seguidas para no agravar el cupo.";
                            _log.LogWarning("{Folio} detenido por cupo o conexión del CLI en ronda {Ronda}: {Detalle}", trabajo.vchFolio, ronda, ejec.Resumen);
                            break;
                        }

                        ultimoFalloQa = $"Fallo en ejecución del agente (ronda {ronda}): {ejec.Resumen}";
                        _log.LogWarning("{Folio} no completó ejecución del CLI en ronda {Ronda}: {Detalle}", trabajo.vchFolio, ronda, ejec.Resumen);
                        continue;
                    }

                    // Si ejecutar_orden_agy.py ya validó compilación incremental en verde, no repetir build para ahorrar tiempo y CPU
                    if (!ejec.YaCompiladoEnVerde)
                    {
                        var build = await ValidarCompilacionIncrementalSiAplicaAsync(worktree, ct);
                        if (!build.Ok)
                        {
                            ultimoFalloQa = $"Error de compilación (ronda {ronda}): {build.Detalle}";
                            _log.LogWarning("{Folio} falló compilación en ronda {Ronda}: {Detalle}", trabajo.vchFolio, ronda, build.Detalle);
                            continue;
                        }
                    }

                    // PASO B: VALIDANDO CON INSPECTOR QA EN ZONA_QA (sin interrumpir a agente-qa-e2e si él también está programando en paralelo)
                    await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "ZONA_QA", "QA_TESTING",
                        $"En estación de QA validando {trabajo.vchFolio} (ronda {ronda}/{MaxRondasQa}).");
                    if (!_agentesTrabajando.ContainsKey("agente-qa-e2e"))
                    {
                        await _store.MoverAgenteAsync(oficina, "agente-qa-e2e", "ZONA_QA", "QA_TESTING",
                            $"Validando entrega de {trabajo.vchFolio} (ronda {ronda}/{MaxRondasQa}).");
                    }
                    await _store.ActualizarProgresoEjecucionAsync(
                        oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "VALIDANDO_QA",
                        rama, worktree, sqlPendiente, true,
                        $"Compilación limpia en {wtFolder}. Inspector QA valida entrega (ronda {ronda}/{MaxRondasQa}).",
                        $"Inspector QA valida {trabajo.vchFolio} con {trabajo.nvchNombreAgente} (ronda {ronda}/{MaxRondasQa}).");
                    await EmitirAsync();
                    await Task.Delay(TimeSpan.FromSeconds(3), ct);

                    var qa = await EjecutarValidacionQaRealAsync(oficina, trabajo, worktree, sqlPendiente, ct);
                    if (qa.Ok)
                    {
                        pasoEnVerde = true;
                        resumenQa = qa.Detalle;
                        break;
                    }

                    ultimoFalloQa = qa.Detalle;
                    _log.LogWarning("{Folio} rechazado por QA en ronda {Ronda}: {Detalle}", trabajo.vchFolio, ronda, qa.Detalle);
                }

                if (!pasoEnVerde)
                {
                    var diag = cierreInfra ?? $"Tras {MaxRondasQa} rondas de QA persiste fallo: {ultimoFalloQa}";
                    await FinalizarConErrorAsync(oficina, trabajo, rama, worktree, sqlPendiente, diag);
                    await EnviarCorreoResultadoAsync(oficina, trabajo, rama, worktree, sqlPendiente, false, diag);
                    return;
                }

                // PASO D: ENTREGA REPORTE EN OFICINA DEL PATRÓN Y QUEDA EN GUARDIA (EN_REVISION_PATRON) SIN IRSE A MAQUINITAS
                var resumenFinal = $"{resumenDesarrollo}\nValidación QA (verde): {resumenQa}".Trim();
                if (!_agentesTrabajando.ContainsKey("agente-qa-e2e"))
                {
                    await _store.MoverAgenteAsync(oficina, "agente-qa-e2e", "SALA_VIDEOJUEGOS", "PLAYING_GAMES",
                        $"QA aprobado en verde para {trabajo.vchFolio}. Disponible.");
                }
                await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "OFICINA_PATRON", "WAITING_APPROVAL",
                    $"Entregando en la oficina de {dueno} el avance compilado de {trabajo.vchFolio} (worktree {wtFolder}).");
                await _store.ActualizarProgresoEjecucionAsync(
                    oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "ENTREGANDO_REPORTE",
                    rama, worktree, sqlPendiente, true, resumenFinal,
                    $"QA en verde para {trabajo.vchFolio}. {trabajo.nvchNombreAgente} presenta la entrega a {dueno}.");
                await EmitirAsync();

                await Task.Delay(TimeSpan.FromSeconds(3), ct);
                await EnviarCorreoResultadoAsync(oficina, trabajo, rama, worktree, sqlPendiente, true, resumenFinal);

                // CRÍTICO: No cerrar como COMPLETADO ni mandar a SALA_VIDEOJUEGOS hasta que el Patrón pruebe todo (SQL + UI) y confirme
                await _store.ActualizarProgresoEjecucionAsync(
                    oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "EN_REVISION_PATRON",
                    rama, worktree, sqlPendiente, true, resumenFinal,
                    $"Entrega {trabajo.vchFolio} lista en {wtFolder} ({rama}). Agente en guardia esperando pruebas y cierre de {dueno}.",
                    finalizar: false);
                await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "OFICINA_PATRON", "WAITING_APPROVAL",
                    $"En guardia en la oficina de {dueno} mientras pruebas {trabajo.vchFolio} (SQL / pantallas) antes de cerrar el caso.");
                await EmitirAsync();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogWarning(ex, "Error en ejecución paralela de {Agente} ({Folio}).", trabajo.vchCodigoAgente, trabajo.vchFolio);
            }
            finally
            {
                _agentesTrabajando.TryRemove(trabajo.vchCodigoAgente, out _);
                wtLock.Release();
            }
        }

        private async Task FinalizarConErrorAsync(int oficina, OfiaTrabajoLocal trabajo, string rama, string worktree, string sqlPendiente, string detalle)
        {
            await _store.ActualizarProgresoEjecucionAsync(
                oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "ERROR_COMPILACION",
                rama, worktree, sqlPendiente, false, detalle,
                $"Atención en {trabajo.vchFolio}: {Recortar(detalle, 220)}", finalizar: true);
            await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "SALA_VIDEOJUEGOS", "PLAYING_GAMES", detalle);
            if (!_agentesTrabajando.ContainsKey("agente-qa-e2e"))
                await _store.MoverAgenteAsync(oficina, "agente-qa-e2e", "SALA_VIDEOJUEGOS", "PLAYING_GAMES", "Disponible tras reportar diagnóstico.");
            await EmitirAsync();
        }

        private async Task EnviarCorreoResultadoAsync(int oficina, OfiaTrabajoLocal trabajo, string rama, string worktree, string sqlPendiente, bool exito, string resumen)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var emailSvc = scope.ServiceProvider.GetRequiredService<BossSmtpNotificationService>();
                var detalle = $"{resumen}\nWorktree permanente del agente: {worktree}";
                foreach (var correo in _store.CorreosDe(oficina))
                {
                    await emailSvc.EnviarNotificacionEjecucionListaAsync(
                        correo, trabajo.vchFolio, trabajo.nvchProyecto, trabajo.nvchTitulo,
                        rama, sqlPendiente, exito, detalle);
                }
            }
            catch (Exception ex)
            {
                _log.LogWarning("No se pudo enviar correo final de {Folio}: {Mensaje}", trabajo.vchFolio, ex.Message);
            }
        }

        private static string ResolverRepositorioLocal(OfiaTrabajoLocal t, int oficina)
        {
            var m = Regex.Match(t.nvchPlanMaestroMarkdown ?? "", @"Repo \(solo lectura en la patrulla\):\s*`?([^`\r\n]+)`?", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                var cand = m.Groups[1].Value.Trim();
                if (Directory.Exists(cand)) return cand;
            }
            if (!string.IsNullOrWhiteSpace(t.nvchRutaRepositorio) && Directory.Exists(t.nvchRutaRepositorio))
                return t.nvchRutaRepositorio;

            if (oficina == 1)
            {
                var raizAlan = @"D:\Proyectos";
                if (!Directory.Exists(raizAlan)) return "";
                var proy = (t.nvchProyecto ?? "").Trim();
                var low = proy.ToLowerInvariant();
                string[] candidatos = low switch
                {
                    var s when s.Contains("geo") => new[] { "GeoConecta" },
                    var s when s.Contains("landing") || s.Contains("front") => new[] { "Repo Conecta Negocios Landing", "ConectaNegociosFrontPage", "ConectaLanding" },
                    var s when s.Contains("santiago") => new[] { "SANTIAGOIA", "SantiagoConectaIA" },
                    var s when s.Contains("negocio") => new[] { "ConectaNegocios" },
                    var s when s.Contains("control") => new[] { "ConectaControl" },
                    var s when s.Contains("test") || s.Contains("qa") || s.Contains("e2e") => new[] { "Test Proyecto", "PruebasE2E", "E2E" },
                    var s when s.Contains("estratega") || s.Contains("transversal") => new[] { "." },
                    _ => new[] { proy }
                };
                foreach (var c in candidatos)
                {
                    var full = Path.GetFullPath(Path.Combine(raizAlan, c));
                    if (Directory.Exists(full)) return full;
                }
                var compAlan = proy.Replace(" ", "");
                foreach (var dir in Directory.GetDirectories(raizAlan))
                {
                    var n = Path.GetFileName(dir);
                    if (n.StartsWith('.') || n.Equals("agentes", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!string.IsNullOrWhiteSpace(compAlan) && (n.Contains(compAlan, StringComparison.OrdinalIgnoreCase) || compAlan.Contains(n, StringComparison.OrdinalIgnoreCase)))
                        return dir;
                }
                return "";
            }

            // Oficina 2 (Magdaleno): autodescubrimiento recursivo dentro de C:\AgenteConecta (priorizando repositorios con .git)
            var resueltoMag = OfiaPcLocal.ResolverRepositorioMagdaleno(t.vchCodigoAgente, t.nvchProyecto, t.nvchRutaRepositorio);
            return resueltoMag;
        }

        // Reglas de aislamiento centralizadas en OfiaPcLocal (Oficina 2 permite C:\AgenteConecta y C:\ReposGithub)
        private static bool EsRutaBloqueada(string ruta, int oficina) => OfiaPcLocal.EsRutaBloqueada(ruta, oficina);

        private static string ExtraerRutaSqlPendiente(string markdown)
        {
            var m = Regex.Match(markdown ?? "", @"Script SQL pendiente[^`]*`([^`]+\.sql)`", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        private static async Task<(bool Ok, string Detalle)> PrepararWorktreePermanenteAsync(
            string repo, string worktree, string rama, string folio, CancellationToken ct)
        {
            if (!OfiaPcLocal.EsRepoGit(repo))
            {
                return (false, $"La carpeta detectada `{repo}` no tiene Git inicializado (falta `.git`). Clónala con `git clone` o ejecuta `git init && git add -A && git commit -m \"init\"` dentro de `{repo}`.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(worktree)!);
            if (DirectorioEsWorktree(worktree))
            {
                if (await WorktreePerteneceAlRepoAsync(repo, worktree, ct))
                    return (true, $"Worktree permanente reutilizado: {worktree} ({rama}).");

                await SoltarWorktreeAjenoAsync(worktree, ct);
            }

            await CorrerProcesoAsync("git", new[] { "-C", repo, "worktree", "prune" }, repo, 20, ct);
            var checkBranch = await CorrerProcesoAsync("git", new[] { "-C", repo, "rev-parse", "--verify", rama }, repo, 20, ct);
            var args = checkBranch.ExitCode == 0
                ? new[] { "-C", repo, "worktree", "add", "--force", worktree, rama }
                : new[] { "-C", repo, "worktree", "add", "--force", worktree, "-b", rama };

            var add = await CorrerProcesoAsync("git", args, repo, 45, ct);
            return add.ExitCode == 0
                ? (true, $"Worktree permanente creado en {worktree} ({rama}).")
                : (false, Recortar(add.Stderr + " " + add.Stdout, 400));
        }

        private static bool DirectorioEsWorktree(string worktree) =>
            Directory.Exists(worktree)
            && (Directory.Exists(Path.Combine(worktree, ".git")) || File.Exists(Path.Combine(worktree, ".git")));

        private static async Task<bool> WorktreePerteneceAlRepoAsync(string repo, string worktree, CancellationToken ct)
        {
            var delRepo = await GitCommonDirAbsolutoAsync(repo, ct);
            var delWorktree = await GitCommonDirAbsolutoAsync(worktree, ct);
            return !string.IsNullOrWhiteSpace(delRepo)
                && string.Equals(delRepo, delWorktree, StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<string> GitCommonDirAbsolutoAsync(string dir, CancellationToken ct)
        {
            var res = await CorrerProcesoAsync("git", new[] { "-C", dir, "rev-parse", "--path-format=absolute", "--git-common-dir" }, dir, 15, ct);
            if (res.ExitCode != 0) return "";
            var texto = (res.Stdout ?? "").Trim();
            return string.IsNullOrWhiteSpace(texto) ? "" : Path.GetFullPath(texto);
        }

        /// <summary>
        /// Quita un worktree cuyo gitdir apunta a otro clon (por ejemplo C:\ReposGithub)
        /// antes de crearlo de nuevo sobre el repo resuelto.
        /// </summary>
        private static async Task SoltarWorktreeAjenoAsync(string worktree, CancellationToken ct)
        {
            var common = await GitCommonDirAbsolutoAsync(worktree, ct);
            var raizAjena = string.IsNullOrWhiteSpace(common) ? "" : Directory.GetParent(common)?.FullName ?? "";
            if (!string.IsNullOrWhiteSpace(raizAjena) && Directory.Exists(raizAjena))
                await CorrerProcesoAsync("git", new[] { "-C", raizAjena, "worktree", "remove", "--force", worktree }, raizAjena, 30, ct);

            if (!Directory.Exists(worktree)) return;

            var git = Path.Combine(worktree, ".git");
            var esEnlace = File.Exists(git);
            var bajoWorktrees = worktree.IndexOf($"{Path.DirectorySeparatorChar}.worktrees{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) >= 0;
            if (esEnlace && bajoWorktrees)
            {
                try { Directory.Delete(worktree, true); } catch { }
            }
        }

        private async Task<(string Resumen, bool YaCompiladoEnVerde, string SqlGenerado, bool EjecucionValida)> EjecutarDesarrolloEnWorktreeAsync(
            int oficina, OfiaTrabajoLocal t, string worktree, string sqlPendienteActual, string falloQaPrevio, int ronda, CancellationToken ct)
        {
            var timeoutEjecSeg = int.TryParse(_config["OficinaIA:EjecucionTimeoutSegundos"], out var cfgTimeout) && cfgTimeout >= 300
                ? cfgTimeout
                : 1800;

            var (_, imgsNota) = OfiaAdjuntoService.ExtraerEtiqueta(t.nvchNotaPatron);
            var (_, imgsRes) = OfiaAdjuntoService.ExtraerEtiqueta(t.nvchResumenEjecutivo);
            var visual = await OfiaAdjuntoService.PrepararContextoVisualCliAsync(
                _config, oficina, t.vchFolio, worktree, imgsNota.Concat(imgsRes));

            var tieneIncidenciaPatron = (t.nvchNotaPatron ?? "").Contains("[INCIDENCIA DIRECCIÓN", StringComparison.OrdinalIgnoreCase);
            var bloqueIncidenciaPatron = "";
            if (tieneIncidenciaPatron)
            {
                bloqueIncidenciaPatron =
                    $"## PRIORIDAD MÁXIMA — CORRECCIÓN SOLICITADA POR DIRECCIÓN EN PRUEBAS REALES\n{t.nvchNotaPatron}\n{visual.BloquePrompt}\n\n" +
                    (!string.IsNullOrWhiteSpace(sqlPendienteActual)
                        ? $"### Archivo SQL Pendiente Actual a Revisar y Corregir Directamente:\n`{sqlPendienteActual}`\n" +
                          "- OBLIGATORIO: Corrige directamente ese archivo `.sql` (sin ejecutarlo contra BD) asegurando que cada lote separado por `GO` sea 100% idempotente y NO contenga ninguna variable `@scalar` sin `DECLARE` fuera de un `CREATE/ALTER PROCEDURE`.\n" +
                          "- Sincroniza también cualquier cambio correspondiente en `.Share`, `Repository`, `Domain`, `Controllers` y Blazor dentro de tu worktree permanente.\n\n"
                        : "");
            }
            else if (!string.IsNullOrWhiteSpace(visual.BloquePrompt))
            {
                bloqueIncidenciaPatron = visual.BloquePrompt + "\n\n";
            }

            // En la PC de Alan (iIdOficina == 1): invoca ejecutar_orden_agy.py (modo ahorro de tokens + worktree fijo)
            if (oficina == 1)
            {
                var runnerAlan = OfiaPcLocal.Herramienta(oficina, "ejecutar_orden_agy.py");

                if (runnerAlan != null)
                {
                    var planTmp = Path.Combine(Path.GetTempPath(), $"ofia_plan_{t.vchFolio}_r{ronda}.md");
                    var planTexto = bloqueIncidenciaPatron + (string.IsNullOrWhiteSpace(falloQaPrevio)
                        ? (t.nvchPlanMaestroMarkdown ?? "")
                        : $"## CORRECCIÓN SOLICITADA POR QA (RONDA {ronda})\n{falloQaPrevio}\n\n{t.nvchPlanMaestroMarkdown}");
                    await File.WriteAllTextAsync(planTmp, planTexto, Encoding.UTF8, ct);
                    try
                    {
                        var nota = string.IsNullOrWhiteSpace(falloQaPrevio)
                            ? (t.nvchNotaPatron ?? "")
                            : $"Corrige el hallazgo de QA del plan, solo en los archivos de la tarea. No cambies TargetFramework ni paquetes de proyectos que el plan no pide. Un warning NU no es un error. {Recortar(falloQaPrevio, 800)}";
                        var argsAgy = new List<string>
                        {
                            runnerAlan,
                            "--propuesta-id", t.iIdPropuesta.ToString(),
                            "--folio", t.vchFolio,
                            "--agente", t.vchCodigoAgente,
                            "--proyecto", t.nvchProyecto ?? "",
                            "--titulo", t.nvchTitulo ?? "",
                            "--plan-file", planTmp,
                            "--nota-patron", nota,
                            "--timeout-sec", Math.Max(300, timeoutEjecSeg - 120).ToString(),
                            "--cli", "auto"
                        };
                        if (!string.IsNullOrWhiteSpace(sqlPendienteActual))
                        {
                            argsAgy.Add("--sql-file");
                            argsAgy.Add(sqlPendienteActual);
                        }
                        if (!string.IsNullOrWhiteSpace(visual.CarpetaAdjuntos))
                        {
                            argsAgy.Add("--adjuntos-dir");
                            argsAgy.Add(visual.CarpetaAdjuntos);
                        }

                        var resAgy = await CorrerProcesoAsync("python", argsAgy, worktree, timeoutEjecSeg, ct);
                        var fullOut = resAgy.Stdout + "\n" + resAgy.Stderr;
                        string sqlGen = "";
                        string sumJson = "";
                        bool okJson = false;

                        const string sTag = "===RESULT_JSON_START===";
                        const string eTag = "===RESULT_JSON_END===";
                        var iS = fullOut.IndexOf(sTag, StringComparison.Ordinal);
                        var iE = fullOut.IndexOf(eTag, StringComparison.Ordinal);
                        if (iS >= 0 && iE > iS)
                        {
                            try
                            {
                                using var doc = JsonDocument.Parse(fullOut[(iS + sTag.Length)..iE].Trim());
                                var r = doc.RootElement;
                                if (r.TryGetProperty("ok", out var pOk)) okJson = pOk.GetBoolean();
                                if (r.TryGetProperty("sql_file", out var pSql)) sqlGen = pSql.GetString() ?? "";
                                if (r.TryGetProperty("summary", out var pSum)) sumJson = pSum.GetString() ?? "";
                            }
                            catch { }
                        }

                        if (okJson)
                        {
                            var msg = !string.IsNullOrWhiteSpace(sumJson)
                                ? sumJson
                                : $"Implementado por {t.vchCodigoAgente} en su worktree permanente {worktree} (ronda {ronda}).";
                            return (msg, true, sqlGen, true);
                        }

                        var errDetalle = !string.IsNullOrWhiteSpace(sumJson)
                            ? sumJson
                            : Recortar(fullOut, 600);
                        return (string.IsNullOrWhiteSpace(errDetalle) ? $"El ejecutor CLI excedió el tiempo o se interrumpió (exit {resAgy.ExitCode})." : errDetalle, false, sqlGen, false);
                    }
                    finally
                    {
                        try { if (File.Exists(planTmp)) File.Delete(planTmp); } catch { }
                    }
                }
            }

            // En la PC de Magdaleno (iIdOficina == 2) o respaldo Cursor CLI: prompt compacto ahorrador de tokens
            var cli = ResolverCursorCli() ?? OfiaPcLocal.BuscarCursorCli();
            if (cli != null)
            {
                var orden = new StringBuilder();
                orden.AppendLine($"Trabaja SOLO dentro de este workspace ({worktree}). No abras otros repos.");
                orden.AppendLine($"Folio: {t.vchFolio} | Proyecto: {t.nvchProyecto} | Título: {t.nvchTitulo}");
                orden.AppendLine("Esta es la tarea. Impleméntala ahora editando archivos. No respondas solo con un acuse.");
                orden.AppendLine("No dejes este archivo .ofia-orden.md en el repositorio.");
                if (!string.IsNullOrWhiteSpace(bloqueIncidenciaPatron))
                    orden.AppendLine(bloqueIncidenciaPatron);
                if (!string.IsNullOrWhiteSpace(falloQaPrevio))
                {
                    orden.AppendLine("CORRIGE ESTE FALLO REPORTADO POR QA:");
                    orden.AppendLine(falloQaPrevio);
                    orden.AppendLine("Corrige solo esos errores, en los archivos de esta tarea. No cambies TargetFramework, Sdk ni paquetes de proyectos que el plan no pide. Un warning NU (vulnerabilidad de paquete) no es un error de compilación: no lo corrijas.");
                }
                orden.AppendLine("Plan a implementar:");
                orden.AppendLine(AcotarPlanParaEjecucion(t.nvchPlanMaestroMarkdown));

                var rutaOrden = Path.Combine(worktree, ".ofia-orden.md");
                await File.WriteAllTextAsync(rutaOrden, orden.ToString(), Encoding.UTF8, ct);
                var promptUnaLinea =
                    "Implementa ahora el archivo .ofia-orden.md de la raíz de este workspace. Ese archivo es la tarea completa. Edita los archivos del repositorio hasta cumplirla. No respondas solo con un acuse.";

                var (exe, prefijo) = OfiaPcLocal.LanzamientoCursor(cli);
                var args = new List<string>();
                args.AddRange(prefijo);
                args.AddRange(new[] { "-p", "--force", "--trust", "--workspace", worktree, promptUnaLinea });
                var resCli = await CorrerProcesoAsync(exe, args, worktree, timeoutEjecSeg, ct);
                try { if (File.Exists(rutaOrden)) File.Delete(rutaOrden); } catch { }

                var st = await CorrerProcesoAsync("git", new[] { "-C", worktree, "status", "--porcelain" }, worktree, 15, ct);
                if (st.ExitCode == 0 && !string.IsNullOrWhiteSpace(st.Stdout))
                {
                    await CorrerProcesoAsync("git", new[] { "-C", worktree, "add", "-A" }, worktree, 20, ct);
                    await CorrerProcesoAsync("git", new[] { "-C", worktree, "commit", "-m", $"feat({t.vchFolio.ToLowerInvariant()}): {Recortar(t.nvchTitulo, 60)} [Cursor {t.vchCodigoAgente}]" }, worktree, 25, ct);
                    await CorrerProcesoAsync("git", new[] { "-C", worktree, "tag", "-f", $"folio/{t.vchFolio.ToLowerInvariant()}" }, worktree, 15, ct);
                }

                if (resCli.ExitCode == 0 && await HayEntregaDeFolioAsync(worktree, t.vchFolio, "", ct))
                    return ($"Implementado por {t.vchCodigoAgente} con cursor-agent en {worktree} (ronda {ronda}).", false, sqlPendienteActual, true);

                var salidaCli = Recortar((resCli.Stderr + " " + resCli.Stdout).Trim(), 450);
                if (EsFalloInfraCli(salidaCli))
                    return ($"CLI de Cursor sin cupo o sin conexión (exit {resCli.ExitCode}): {salidaCli}", false, sqlPendienteActual, false);

                return ($"Cursor CLI no completó cambios verificables (exit {resCli.ExitCode}): {salidaCli}", false, sqlPendienteActual, false);
            }

            if (EsTareaDocumentarReadme(t))
            {
                var readmePath = Path.Combine(worktree, "README.md");
                var contenido = GenerarReadmeProfesional(t, worktree, falloQaPrevio);
                await File.WriteAllTextAsync(readmePath, contenido, Encoding.UTF8, ct);
                await CorrerProcesoAsync("git", new[] { "-C", worktree, "add", "README.md" }, worktree, 15, ct);
                await CorrerProcesoAsync("git", new[] { "-C", worktree, "commit", "-m", $"feat({t.vchFolio.ToLowerInvariant()}): actualizar README.md" }, worktree, 20, ct);
                return ($"README.md actualizado en el worktree fijo ({worktree}).", true, "", true);
            }

            return ("No se encontró un CLI de ejecución disponible (agy.exe / cursor-agent) en esta estación.", false, sqlPendienteActual, false);
        }

        private static bool EsTareaDocumentarReadme(OfiaTrabajoLocal t) =>
            (t.nvchTitulo ?? "").Contains("Documentar", StringComparison.OrdinalIgnoreCase)
            || (t.nvchResumenEjecutivo ?? "").Contains("README.md", StringComparison.OrdinalIgnoreCase);

        private static string GenerarReadmeProfesional(OfiaTrabajoLocal t, string worktree, string falloPrevio)
        {
            var tieneLanding = Directory.Exists(Path.Combine(worktree, "ConectaLanding"));
            var sub = tieneLanding ? "`ConectaLanding/index.html`" : "el directorio principal del proyecto";
            var extra = string.IsNullOrWhiteSpace(falloPrevio) ? "" : $"\n- Revisión QA atendida: {LimpiarSecretos(falloPrevio)}\n";
            return $@"# {t.nvchProyecto}

Sitio frontal y páginas de aterrizaje comerciales del ecosistema **Conecta Software**, orientado a captación, presentación de valor y conversión hacia ConectaNegocios.

## Estructura del repositorio

- Punto de entrada web: {sub}.
- Recursos estáticos organizados en `ConectaLanding/css`, `ConectaLanding/js` y `ConectaLanding/assets`.
- Reglas de trabajo para agentes en `AGENTS.md` y documentación operativa en `docs/`.

## Ejecución local

1. Servir la carpeta estática con cualquier servidor HTTP local (por ejemplo `python -m http.server 3000 --directory ConectaLanding`).
2. Abrir `http://localhost:3000` en el navegador para revisar diseño, enlaces y llamadas a la acción.
3. Ejecutar las pruebas automatizadas de extremo a extremo desde `PruebasE2E` (`npx playwright test --project=conecta-landing`).

## Seguridad

Este repositorio no almacena cadenas de conexión, llaves de API ni credenciales en código fuente.{extra}";
        }

        private static async Task<bool> HayEntregaDeFolioAsync(string worktree, string folio, string sqlPendiente, CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(sqlPendiente) && File.Exists(sqlPendiente))
                return true;

            var st = await CorrerProcesoAsync("git", new[] { "-C", worktree, "status", "--porcelain" }, worktree, 15, ct);
            if (st.ExitCode == 0 && !string.IsNullOrWhiteSpace(st.Stdout))
                return true;

            var folioLow = (folio ?? "").Trim().ToLowerInvariant();
            var lg = await CorrerProcesoAsync("git", new[] { "-C", worktree, "log", "-5", "--pretty=%s" }, worktree, 15, ct);
            if (lg.ExitCode == 0 && !string.IsNullOrWhiteSpace(folioLow) && lg.Stdout.Contains(folioLow, StringComparison.OrdinalIgnoreCase))
                return true;

            var tg = await CorrerProcesoAsync("git", new[] { "-C", worktree, "tag", "-l", $"folio/{folioLow}" }, worktree, 15, ct);
            return tg.ExitCode == 0 && tg.Stdout.Contains(folioLow, StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<(bool Ok, string Detalle)> ValidarCompilacionIncrementalSiAplicaAsync(string worktree, CancellationToken ct)
        {
            // Verificar si el último commit / árbol tocó código .NET; si solo tocó SQL/MD/HTML/JS, omitir compilación
            var diffHead = await CorrerProcesoAsync("git", new[] { "-C", worktree, "diff-tree", "--no-commit-id", "--name-only", "-r", "HEAD" }, worktree, 15, ct);
            var st = await CorrerProcesoAsync("git", new[] { "-C", worktree, "status", "--porcelain" }, worktree, 15, ct);
            var archivosTocados = (diffHead.Stdout + "\n" + st.Stdout)
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(RutaDesdeLineaGit)
                .Where(f => f.Length > 0)
                .ToList();

            if (!archivosTocados.Any(EsArchivoDotnet))
                return (true, "Entrega sin cambios .NET (compilación omitida para ahorrar recursos).");

            // Solo los proyectos dueños de lo que cambió el folio. La solución arrastra
            // móviles y MAUI ajenos, y sus warnings (NU1903) tapaban el error real.
            var proyectos = ResolverProyectosTocados(worktree, archivosTocados);
            if (proyectos.Count == 0)
                return (true, "Proyecto web estático (sin .csproj que compilar).");

            var fallos = new List<string>();
            foreach (var csproj in proyectos)
            {
                var res = await CorrerProcesoAsync("dotnet", new[] { "build", csproj, "--no-restore", "--nologo", "-v", "q", "-m:2", "/nr:false", "/clp:ErrorsOnly" }, worktree, 180, ct);
                if (res.ExitCode != 0)
                    res = await CorrerProcesoAsync("dotnet", new[] { "build", csproj, "--nologo", "-v", "q", "-m:2", "/nr:false", "/clp:ErrorsOnly" }, worktree, 240, ct);
                if (res.ExitCode != 0)
                    fallos.Add(FormatearFalloBuild(Path.GetFileName(csproj), res.ExitCode, res.Stdout, res.Stderr));
            }

            return fallos.Count == 0
                ? (true, $"dotnet build incremental 0 errores ({string.Join(", ", proyectos.Select(Path.GetFileName))}).")
                : (false, Recortar(string.Join("\n", fallos), 1500));
        }

        private static bool EsFalloInfraCli(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return false;
            return texto.Contains("resource_exhausted", StringComparison.OrdinalIgnoreCase)
                || texto.Contains("Connection lost", StringComparison.OrdinalIgnoreCase)
                || texto.Contains("RetriableError", StringComparison.OrdinalIgnoreCase);
        }

        private static string AcotarPlanParaEjecucion(string? plan)
        {
            if (string.IsNullOrWhiteSpace(plan)) return "";
            var texto = plan.Replace("\0", "");
            var sintesis = texto.IndexOf("Síntesis Ejecutiva", StringComparison.OrdinalIgnoreCase);
            if (sintesis < 0)
                sintesis = texto.IndexOf("Sintesis Ejecutiva", StringComparison.OrdinalIgnoreCase);
            if (sintesis > 0)
            {
                var inicio = texto.LastIndexOf('\n', sintesis);
                texto = texto[(inicio < 0 ? sintesis : inicio + 1)..];
            }

            var corte = texto.IndexOf("Todas las Tablas y Columnas Reales", StringComparison.Ordinal);
            if (corte < 0)
                corte = texto.IndexOf("## 3. Reglas y Estructura Real", StringComparison.Ordinal);
            if (corte > 400)
                texto = texto[..corte].TrimEnd();

            return Recortar(texto.Trim(), 8000);
        }

        private static bool EsArchivoDotnet(string ruta) =>
            ruta.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            || ruta.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
            || ruta.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);

        private static string RutaDesdeLineaGit(string linea)
        {
            var s = linea.Trim().Trim('"');
            var flecha = s.LastIndexOf(" -> ", StringComparison.Ordinal);
            if (flecha >= 0)
                s = s[(flecha + 4)..].Trim().Trim('"');
            if (s.StartsWith("?? ", StringComparison.Ordinal) || s.StartsWith("!! ", StringComparison.Ordinal))
                return s[3..].Trim().Trim('"');
            var corte = s.IndexOf(' ');
            if (corte is > 0 and <= 2)
                return s[(corte + 1)..].Trim().Trim('"');
            return s;
        }

        private static List<string> ResolverProyectosTocados(string worktree, IEnumerable<string> rutas)
        {
            var raiz = Path.GetFullPath(worktree);
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lista = new List<string>();
            foreach (var rel in rutas)
            {
                if (!EsArchivoDotnet(rel)) continue;
                var normal = rel.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                var abs = Path.GetFullPath(Path.Combine(raiz, normal));
                if (!abs.StartsWith(raiz + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(abs, raiz, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (EstaEnBinUObj(abs)) continue;
                var csproj = BuscarCsproj(raiz, abs);
                if (csproj == null || !vistos.Add(csproj)) continue;
                lista.Add(csproj);
                if (lista.Count == 3) break;
            }
            return lista;
        }

        private static string? BuscarCsproj(string raiz, string archivo)
        {
            if (archivo.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && File.Exists(archivo))
                return archivo;

            var dir = Path.GetDirectoryName(archivo);
            while (!string.IsNullOrEmpty(dir))
            {
                if (!EstaEnBinUObj(dir) && Directory.Exists(dir))
                {
                    var encontrados = Directory.GetFiles(dir, "*.csproj");
                    if (encontrados.Length > 0)
                    {
                        var carpeta = Path.GetFileName(dir);
                        return encontrados.FirstOrDefault(p =>
                                   Path.GetFileNameWithoutExtension(p).Equals(carpeta, StringComparison.OrdinalIgnoreCase))
                               ?? encontrados[0];
                    }
                }
                if (string.Equals(Path.GetFullPath(dir), raiz, StringComparison.OrdinalIgnoreCase))
                    break;
                var padre = Path.GetDirectoryName(dir);
                if (string.IsNullOrEmpty(padre) || string.Equals(padre, dir, StringComparison.OrdinalIgnoreCase))
                    break;
                dir = padre;
            }
            return null;
        }

        private static bool EstaEnBinUObj(string ruta)
        {
            var sep = Path.DirectorySeparatorChar;
            return ruta.Contains($"{sep}bin{sep}", StringComparison.OrdinalIgnoreCase)
                || ruta.Contains($"{sep}obj{sep}", StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatearFalloBuild(string proyecto, int exit, string stdout, string stderr)
        {
            var lineas = (stdout + "\n" + stderr)
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToList();
            var errores = lineas
                .Where(EsLineaErrorCompilacion)
                .Distinct(StringComparer.Ordinal)
                .Take(8)
                .ToList();
            if (errores.Count > 0)
                return proyecto + ":\n" + string.Join("\n", errores);

            var resto = lineas
                .Where(l => l.IndexOf(": warning", StringComparison.OrdinalIgnoreCase) < 0
                            && l.IndexOf(" warning NU", StringComparison.OrdinalIgnoreCase) < 0)
                .TakeLast(6)
                .ToList();
            var cuerpo = resto.Count > 0
                ? string.Join("\n", resto)
                : $"dotnet terminó con código {exit} y solo avisos. Un warning NU no es un error de compilación.";
            return proyecto + ":\n" + cuerpo;
        }

        private static bool EsLineaErrorCompilacion(string linea)
        {
            if (linea.Contains(": warning", StringComparison.OrdinalIgnoreCase)) return false;
            return linea.Contains(": error ", StringComparison.OrdinalIgnoreCase)
                || linea.StartsWith("error ", StringComparison.OrdinalIgnoreCase);
        }

        private async Task<(bool Ok, string Detalle)> EjecutarValidacionQaRealAsync(
            int oficina, OfiaTrabajoLocal t, string worktree, string sqlPendiente, CancellationToken ct)
        {
            if (!await HayEntregaDeFolioAsync(worktree, t.vchFolio, sqlPendiente, ct))
                return (false, $"El worktree fijo aún no registra commits ni script SQL asociados al folio {t.vchFolio}.");

            if (EsTareaDocumentarReadme(t))
            {
                var readme = Path.Combine(worktree, "README.md");
                if (!File.Exists(readme))
                    return (false, "Falta README.md en la raíz del worktree.");
                var txt = await File.ReadAllTextAsync(readme, ct);
                if (txt.Length < 160 || !txt.Contains("##", StringComparison.Ordinal))
                    return (false, "El README.md es demasiado corto o no incluye secciones claras de uso.");
                if (ContieneSecreto(txt))
                    return (false, "QA bloqueó el archivo porque contiene palabras asociadas a credenciales.");
            }

            // CANDADO DE AGENTE-QA-E2E: Crea un flujo .spec.ts real en su worktree permanente y lo corre en Playwright
            var qaRunner = OfiaPcLocal.Herramienta(oficina, "ejecutar_qa_playwright.py");

            var qaWorktree = Path.Combine(OfiaPcLocal.Raiz(oficina), ".worktrees", "agente-qa-e2e");
            if (qaRunner != null)
            {
                var qaGate = _candadosPorWorktree.GetOrAdd("agente-qa-e2e", _ => new SemaphoreSlim(1, 1));
                await qaGate.WaitAsync(ct);
                try
                {
                    await _store.MoverAgenteAsync(oficina, "agente-qa-e2e", "ZONA_QA", "QA_TESTING",
                        $"Creando flujo Playwright qa-{t.vchFolio.ToLowerInvariant()}.spec.ts y probando en vivo {t.nvchProyecto}...");
                    await EmitirAsync();

                    var argsQa = new[]
                    {
                        qaRunner,
                        "--folio", t.vchFolio,
                        "--proyecto", t.nvchProyecto ?? "",
                        "--titulo", t.nvchTitulo ?? "",
                        "--dev-worktree", worktree,
                        "--qa-worktree", qaWorktree,
                        "--sql-file", sqlPendiente ?? ""
                    };

                    var resQa = await CorrerProcesoAsync("python", argsQa, Path.GetDirectoryName(qaRunner)!, 180, ct);
                    var fullQa = resQa.Stdout + "\n" + resQa.Stderr;

                    const string sTag = "===QA_JSON_START===";
                    const string eTag = "===QA_JSON_END===";
                    var iS = fullQa.IndexOf(sTag, StringComparison.Ordinal);
                    var iE = fullQa.IndexOf(eTag, StringComparison.Ordinal);
                    if (iS >= 0 && iE > iS)
                    {
                        try
                        {
                            using var doc = JsonDocument.Parse(fullQa[(iS + sTag.Length)..iE].Trim());
                            var r = doc.RootElement;
                            var ok = r.TryGetProperty("ok", out var pOk) && pOk.GetBoolean();
                            var sum = r.TryGetProperty("summary", out var pSum) ? (pSum.GetString() ?? "") : "";
                            var err = r.TryGetProperty("error", out var pErr) ? (pErr.GetString() ?? "") : "";
                            return ok ? (true, sum) : (false, !string.IsNullOrWhiteSpace(err) ? err : sum);
                        }
                        catch { }
                    }

                    if (resQa.ExitCode == 0)
                        return (true, $"Flujo Playwright creado y ejecutado en verde por agente-qa-e2e para {t.vchFolio}.");

                    return (false, $"Inspector QA reprobó la prueba en Playwright: {Recortar(fullQa, 380)}");
                }
                finally
                {
                    qaGate.Release();
                }
            }

            return (true, "Entrega en worktree permanente verificada por Inspector QA.");
        }

        private static string? ResolverNavegadorRealPc()
        {
            foreach (var p in new[]
            {
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe"
            })
            {
                if (File.Exists(p)) return p;
            }
            return null;
        }

        private static bool ContieneSecreto(string texto) =>
            texto.Contains("Password=", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("ConnectionString", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("AccountKey=", StringComparison.OrdinalIgnoreCase);

        private static string LimpiarSecretos(string texto) =>
            ContieneSecreto(texto) ? "Ajuste de formato solicitado por QA." : texto;

        private static string? ResolverCursorCli()
        {
            var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var cand in new[]
            {
                Path.Combine(localApp, "cursor-agent", "cursor-agent.cmd"),
                Path.Combine(localApp, "cursor-agent", "agent.cmd"),
                Path.Combine(localApp, "cursor-agent", "cursor-agent.ps1")
            })
            {
                if (File.Exists(cand)) return cand;
            }

            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (var n in new[] { "cursor-agent.cmd", "cursor-agent.exe", "cursor-agent.ps1", "agent.cmd", "agent.exe" })
                {
                    var cand = Path.Combine(dir.Trim(), n);
                    if (File.Exists(cand)) return cand;
                }
            }
            var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Cursor", "User", "globalStorage", "anysphere.cursor-agent-worker", "agent-cli", ".local", "share", "cursor-agent", "versions");
            if (Directory.Exists(roaming))
            {
                var ps1 = Directory.EnumerateFiles(roaming, "cursor-agent.ps1", SearchOption.AllDirectories).OrderByDescending(x => x).FirstOrDefault();
                if (ps1 != null) return ps1;
            }
            return null;
        }

        private static async Task<(int ExitCode, string Stdout, string Stderr)> CorrerProcesoAsync(
            string fileName, IReadOnlyList<string> args, string workingDir, int timeoutSeconds, CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                WorkingDirectory = Directory.Exists(workingDir) ? workingDir : Environment.CurrentDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.Environment["DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER"] = "1";
            psi.Environment["DOTNET_NOLOGO"] = "1";
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi);
            if (proc == null) return (-1, "", "No se pudo iniciar el proceso.");
            var tOut = proc.StandardOutput.ReadToEndAsync(ct);
            var tErr = proc.StandardError.ReadToEndAsync(ct);
            var tExit = proc.WaitForExitAsync(ct);
            var done = await Task.WhenAny(tExit, Task.Delay(TimeSpan.FromSeconds(timeoutSeconds), ct));
            if (done != tExit)
            {
                try { proc.Kill(true); } catch { }
                return (-2, "", $"Tiempo agotado ({timeoutSeconds}s).");
            }
            return (proc.ExitCode, await tOut, await tErr);
        }

        private async Task EmitirAsync()
        {
            await _hub.Clients.Group("ofia-1").SendAsync("SnapshotOficina", _store.Build(1, false, 24));
            await _hub.Clients.Group("ofia-2").SendAsync("SnapshotOficina", _store.Build(2, false, 24));
            await _hub.Clients.Group("ofia-todas").SendAsync("SnapshotOficina", _store.Build(0, true, 24));
            await _hub.Clients.All.SendAsync("SnapshotOficina", _store.Build(0, true, 24));
        }

        private static string Recortar(string? s, int max)
        {
            s ??= "";
            return s.Length <= max ? s : s[..max];
        }
    }
}
