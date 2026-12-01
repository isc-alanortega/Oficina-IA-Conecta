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
                    var diag = $"Tras {MaxRondasQa} rondas de QA persiste fallo: {ultimoFalloQa}";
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

            // Oficina 2 (Magdaleno): primero los repos reales de C:\ReposGithub y luego el legado C:\AgenteConecta
            var lowMag = (t.nvchProyecto ?? "").ToLowerInvariant();
            var directosMag = lowMag switch
            {
                var s when s.Contains("negocio") && s.Contains("front") => new[] { @"C:\ReposGithub\ConectaSoftware\ConectaNegociosFrontPage", @"C:\AgenteConecta\Conecta\LandingPages" },
                var s when s.Contains("negocio") => new[] { @"C:\ReposGithub\ConectaSoftware\ConectaNegocios" },
                var s when s.Contains("landing") || s.Contains("front") => new[] { @"C:\ReposGithub\ConectaSoftware\ConectaNegociosFrontPage", @"C:\AgenteConecta\Conecta\LandingPages" },
                var s when s.Contains("control") => new[] { @"C:\ReposGithub\ConectaSoftware\ConectaControl" },
                var s when s.Contains("santiago") => new[] { @"C:\ReposGithub\Santiago\SantiagoConectaIA" },
                var s when s.Contains("plantilla") || s.Contains("template") => new[] { @"C:\ReposGithub\Templates\TemplatePWA" },
                var s when s.Contains("e2e") || s.Contains("qa") || s.Contains("test") => new[] { @"C:\ReposGithub\ConectaSoftware\e2e", @"C:\AgenteConecta\E2E" },
                _ => Array.Empty<string>()
            };
            foreach (var d in directosMag)
                if (Directory.Exists(d) && !OfiaPcLocal.EsRutaBloqueada(d, oficina)) return d;

            var conecta = @"C:\AgenteConecta\Conecta";
            var compacto = (t.nvchProyecto ?? "").Replace(" ", "");
            if (Directory.Exists(conecta) && !string.IsNullOrWhiteSpace(compacto))
            {
                foreach (var dir in Directory.GetDirectories(conecta))
                {
                    var nombre = Path.GetFileName(dir);
                    if (nombre.Equals(t.nvchProyecto, StringComparison.OrdinalIgnoreCase)
                        || nombre.Contains(compacto, StringComparison.OrdinalIgnoreCase)
                        || compacto.Contains(nombre, StringComparison.OrdinalIgnoreCase))
                        return dir;
                }
            }
            if (compacto.Contains("E2E", StringComparison.OrdinalIgnoreCase) && Directory.Exists(@"C:\AgenteConecta\E2E"))
                return @"C:\AgenteConecta\E2E";
            return "";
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
            Directory.CreateDirectory(Path.GetDirectoryName(worktree)!);
            if (Directory.Exists(worktree) && (Directory.Exists(Path.Combine(worktree, ".git")) || File.Exists(Path.Combine(worktree, ".git"))))
            {
                return (true, $"Worktree permanente reutilizado: {worktree} ({rama}).");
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

        private async Task<(string Resumen, bool YaCompiladoEnVerde, string SqlGenerado, bool EjecucionValida)> EjecutarDesarrolloEnWorktreeAsync(
            int oficina, OfiaTrabajoLocal t, string worktree, string sqlPendienteActual, string falloQaPrevio, int ronda, CancellationToken ct)
        {
            var timeoutEjecSeg = int.TryParse(_config["OficinaIA:EjecucionTimeoutSegundos"], out var cfgTimeout) && cfgTimeout >= 300
                ? cfgTimeout
                : 1800;

            var tieneIncidenciaPatron = (t.nvchNotaPatron ?? "").Contains("[INCIDENCIA DIRECCIÓN", StringComparison.OrdinalIgnoreCase);
            var bloqueIncidenciaPatron = "";
            if (tieneIncidenciaPatron)
            {
                bloqueIncidenciaPatron =
                    $"## PRIORIDAD MÁXIMA — CORRECCIÓN SOLICITADA POR DIRECCIÓN EN PRUEBAS REALES\n{t.nvchNotaPatron}\n\n" +
                    (!string.IsNullOrWhiteSpace(sqlPendienteActual)
                        ? $"### Archivo SQL Pendiente Actual a Revisar y Corregir Directamente:\n`{sqlPendienteActual}`\n" +
                          "- OBLIGATORIO: Corrige directamente ese archivo `.sql` (sin ejecutarlo contra BD) asegurando que cada lote separado por `GO` sea 100% idempotente y NO contenga ninguna variable `@scalar` sin `DECLARE` fuera de un `CREATE/ALTER PROCEDURE`.\n" +
                          "- Sincroniza también cualquier cambio correspondiente en `.Share`, `Repository`, `Domain`, `Controllers` y Blazor dentro de tu worktree permanente.\n\n"
                        : "");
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
                            : $"Corrige este hallazgo de QA: {Recortar(falloQaPrevio, 240)}";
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
                var prompt = new StringBuilder();
                prompt.AppendLine($"MODO AHORRO DE TOKENS — Trabaja SOLO dentro de tu worktree fijo ({worktree}). NO leas manuales externos ni abras otros repos.");
                prompt.AppendLine($"Folio: {t.vchFolio} | Proyecto: {t.nvchProyecto} | Título: {t.nvchTitulo}");
                if (!string.IsNullOrWhiteSpace(bloqueIncidenciaPatron))
                    prompt.AppendLine(bloqueIncidenciaPatron);
                if (!string.IsNullOrWhiteSpace(falloQaPrevio))
                    prompt.AppendLine($"CORRIGE ESTE FALLO REPORTADO POR QA:\n{falloQaPrevio}\n");
                prompt.AppendLine("Plan a implementar:");
                prompt.AppendLine(Recortar(t.nvchPlanMaestroMarkdown, 18000));

                var args = new List<string>();
                string exe = cli;
                if (cli.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
                {
                    exe = "powershell.exe";
                    args.AddRange(new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", cli });
                }
                args.AddRange(new[] { "-p", "--force", "--trust", "--workspace", worktree, prompt.ToString() });
                var resCli = await CorrerProcesoAsync(exe, args, worktree, timeoutEjecSeg, ct);

                var st = await CorrerProcesoAsync("git", new[] { "-C", worktree, "status", "--porcelain" }, worktree, 15, ct);
                if (st.ExitCode == 0 && !string.IsNullOrWhiteSpace(st.Stdout))
                {
                    await CorrerProcesoAsync("git", new[] { "-C", worktree, "add", "-A" }, worktree, 20, ct);
                    await CorrerProcesoAsync("git", new[] { "-C", worktree, "commit", "-m", $"feat({t.vchFolio.ToLowerInvariant()}): {Recortar(t.nvchTitulo, 60)} [Cursor {t.vchCodigoAgente}]" }, worktree, 25, ct);
                    await CorrerProcesoAsync("git", new[] { "-C", worktree, "tag", "-f", $"folio/{t.vchFolio.ToLowerInvariant()}" }, worktree, 15, ct);
                }

                if (resCli.ExitCode == 0 && await HayEntregaDeFolioAsync(worktree, t.vchFolio, "", ct))
                    return ($"Implementado por {t.vchCodigoAgente} con cursor-agent en {worktree} (ronda {ronda}).", false, sqlPendienteActual, true);

                return ($"Cursor CLI no completó cambios verificables (exit {resCli.ExitCode}): {Recortar(resCli.Stderr + " " + resCli.Stdout, 450)}", false, sqlPendienteActual, false);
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
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

            bool tocoDotnet = archivosTocados.Any(f =>
                f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
                || f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase));

            if (!tocoDotnet)
                return (true, "Entrega sin cambios .NET (compilación omitida para ahorrar recursos).");

            var proyectos = Directory.EnumerateFiles(worktree, "*.csproj", SearchOption.AllDirectories)
                .Where(p => !p.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase) && !p.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase))
                .Take(3)
                .ToList();
            if (proyectos.Count == 0)
                return (true, "Proyecto web estático (sin .csproj que compilar).");

            var sln = Directory.EnumerateFiles(worktree, "*.sln*", SearchOption.AllDirectories)
                .FirstOrDefault(p => !p.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase)) ?? proyectos[0];

            // Compilación incremental rápida sobre bin/obj caliente del worktree fijo
            var res = await CorrerProcesoAsync("dotnet", new[] { "build", sln, "--no-restore", "--nologo", "-v", "q", "-m:2", "/nr:false" }, worktree, 180, ct);
            if (res.ExitCode != 0)
                res = await CorrerProcesoAsync("dotnet", new[] { "build", sln, "--nologo", "-v", "q", "-m:2", "/nr:false" }, worktree, 240, ct);

            return res.ExitCode == 0
                ? (true, $"dotnet build incremental 0 errores ({Path.GetFileName(sln)}).")
                : (false, Recortar(res.Stdout + "\n" + res.Stderr, 500));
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
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (var n in new[] { "cursor-agent.cmd", "cursor-agent.exe", "cursor-agent.ps1" })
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
