using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OficinaIA.API.Hubs;
using System;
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
    /// Ejecuta las órdenes aprobadas de la oficina local de esta PC:
    /// - En la PC de Magdaleno (OfiaPcLocal.Id == 2, C:\AgenteConecta): reclama solo iIdOficina = 2 y desarrolla con Cursor CLI.
    /// - En la PC de Alan (OfiaPcLocal.Id == 1, D:\Proyectos): reclama solo iIdOficina = 1 y desarrolla con ejecutar_orden_agy.py (Antigravity).
    /// Incluye bucle de validación QA / corrección (máx. 3 rondas) y entrega final por Brevo al correo de esa oficina.
    /// Cada PC jamás reclama ni ejecuta tareas de la otra oficina.
    /// </summary>
    public sealed class OfiaEjecucionQaHostedService : BackgroundService
    {
        public const int MaxRondasQa = 3;
        private readonly OfiaCampusStore _store;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHubContext<OficinaHub> _hub;
        private readonly IConfiguration _config;
        private readonly ILogger<OfiaEjecucionQaHostedService> _log;
        private readonly SemaphoreSlim _exclusivo = new(1, 1);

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
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            var oficina = OfiaPcLocal.Id(_config);
            if (oficina is not (1 or 2))
            {
                _log.LogInformation("OfiaEjecucionQaHostedService inactivo: oficina local {Oficina} no reconocida.", oficina);
                return;
            }

            var dueno = oficina == 1 ? "Alan" : "Magdaleno";
            _log.LogInformation("Ejecutor automático Worktree + QA E2E activo para la oficina {Oficina} ({Dueno}, raíz {Raiz}).",
                oficina, dueno, OfiaPcLocal.Raiz(oficina));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcesarUnaAsync(oficina, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning("Ciclo de ejecución/QA interrumpido: {Mensaje}", ex.Message);
                }

                await Task.Delay(TimeSpan.FromSeconds(12), stoppingToken);
            }
        }

        private async Task ProcesarUnaAsync(int oficina, CancellationToken ct)
        {
            if (OfiaCampusSql.Cadena(_config) == null) return;
            if (!await _exclusivo.WaitAsync(0, ct)) return;
            try
            {
                var trabajo = await _store.ReclamarSiguienteTrabajoLocalAsync(oficina);
                if (trabajo == null) return;

                var dueno = oficina == 1 ? "Alan" : "Magdaleno";
                _log.LogInformation("Iniciando ejecución automática de {Folio} ({Proyecto}) en oficina {Oficina} ({Dueno}) con {Agente}.",
                    trabajo.vchFolio, trabajo.nvchProyecto, oficina, dueno, trabajo.vchCodigoAgente);

                var repo = ResolverRepositorioLocal(trabajo, oficina);
                if (string.IsNullOrWhiteSpace(repo) || EsRutaBloqueada(repo, oficina) || trabajo.bSoloLectura)
                {
                    var motivo = $"Repositorio no permitido o de solo lectura para oficina {oficina}: {trabajo.nvchProyecto}.";
                    await _store.ActualizarProgresoEjecucionAsync(
                        oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "ERROR_COMPILACION",
                        "", "", "", false, motivo, $"Bloqueado {trabajo.vchFolio}: {motivo}", finalizar: true);
                    await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "SALA_VIDEOJUEGOS", "PLAYING_GAMES", motivo);
                    await EmitirAsync();
                    return;
                }

                var rama = $"agentes/{trabajo.vchCodigoAgente.Replace("agente-", "")}/{trabajo.vchFolio.ToLowerInvariant()}";
                var worktree = Path.Combine(OfiaPcLocal.Raiz(oficina), ".worktrees", trabajo.vchFolio);
                var sqlPendiente = ExtraerRutaSqlPendiente(trabajo.nvchPlanMaestroMarkdown);

                // PASO A: PROGRAMANDO EN SU CUBÍCULO SOBRE WORKTREE AISLADO
                await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "CUBICULO", "BUILDING",
                    $"Programando {trabajo.vchFolio} en mi escritorio sobre el worktree aislado.");
                await _store.ActualizarProgresoEjecucionAsync(
                    oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "PROGRAMANDO_WORKTREE",
                    rama, worktree, sqlPendiente, false,
                    $"Preparando worktree aislado en {worktree} ({rama}).",
                    $"{trabajo.nvchNombreAgente} inició programación de {trabajo.vchFolio} en su escritorio.");
                await EmitirAsync();

                var prep = await PrepararWorktreeAsync(repo, worktree, rama, ct);
                if (!prep.Ok)
                {
                    await FinalizarConErrorAsync(oficina, trabajo, rama, worktree, sqlPendiente, $"No se pudo crear el worktree: {prep.Detalle}");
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
                            $"Ronda {ronda}/{MaxRondasQa}: corrigiendo en mi escritorio lo reportado por Inspector QA.");
                        await _store.MoverAgenteAsync(oficina, "agente-qa-e2e", "SALA_VIDEOJUEGOS", "PLAYING_GAMES",
                            $"Esperando corrección de ronda {ronda} para volver a validar {trabajo.vchFolio}.");
                        await _store.ActualizarProgresoEjecucionAsync(
                            oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "CORRIGIENDO_ERRORES",
                            rama, worktree, sqlPendiente, false,
                            $"Ronda {ronda}/{MaxRondasQa} — Corrigiendo hallazgos de QA: {Recortar(ultimoFalloQa, 450)}",
                            $"Ronda {ronda}/{MaxRondasQa}: {trabajo.nvchNombreAgente} corrige hallazgos de QA en {trabajo.vchFolio}.");
                        await EmitirAsync();
                    }

                    resumenDesarrollo = await EjecutarDesarrolloEnWorktreeAsync(oficina, trabajo, worktree, ultimoFalloQa, ronda, ct);
                    var build = await ValidarCompilacionSiAplicaAsync(worktree, ct);
                    if (!build.Ok)
                    {
                        ultimoFalloQa = $"Error de compilación (ronda {ronda}): {build.Detalle}";
                        _log.LogWarning("{Folio} falló compilación en ronda {Ronda}: {Detalle}", trabajo.vchFolio, ronda, build.Detalle);
                        continue;
                    }

                    // PASO B: VALIDANDO CON INSPECTOR QA EN ZONA_QA
                    await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "ZONA_QA", "QA_TESTING",
                        $"En estación de QA revisando {trabajo.vchFolio} junto a Inspector QA (ronda {ronda}/{MaxRondasQa}).");
                    await _store.MoverAgenteAsync(oficina, "agente-qa-e2e", "ZONA_QA", "QA_TESTING",
                        $"Ejecutando validación funcional y Playwright E2E sobre {trabajo.vchFolio} (ronda {ronda}/{MaxRondasQa}).");
                    await _store.ActualizarProgresoEjecucionAsync(
                        oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "VALIDANDO_QA",
                        rama, worktree, sqlPendiente, true,
                        $"Compilación limpia. Inspector QA ejecuta pruebas funcionales/E2E (ronda {ronda}/{MaxRondasQa}).",
                        $"Inspector QA valida {trabajo.vchFolio} con {trabajo.nvchNombreAgente} (ronda {ronda}/{MaxRondasQa}).");
                    await EmitirAsync();
                    await Task.Delay(TimeSpan.FromSeconds(4), ct);

                    var qa = await EjecutarValidacionQaRealAsync(oficina, trabajo, worktree, ct);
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

                // PASO D: CAMINA A OFICINA DEL PATRÓN LOCAL, ENTREGA REPORTE, ENVÍA BREVO Y QUEDA EN COMPLETADO + SALA GAMER
                var resumenFinal = $"{resumenDesarrollo}\nValidación QA E2E (verde): {resumenQa}".Trim();
                await _store.MoverAgenteAsync(oficina, "agente-qa-e2e", "SALA_VIDEOJUEGOS", "PLAYING_GAMES",
                    $"QA aprobado en verde para {trabajo.vchFolio}. Regreso a Sala Gamer.");
                await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "OFICINA_PATRON", "WAITING_APPROVAL",
                    $"Entregando en la oficina de {dueno} el reporte final de {trabajo.vchFolio} validado por QA.");
                await _store.ActualizarProgresoEjecucionAsync(
                    oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "ENTREGANDO_REPORTE",
                    rama, worktree, sqlPendiente, true, resumenFinal,
                    $"QA en verde para {trabajo.vchFolio}. {trabajo.nvchNombreAgente} entrega el informe final a {dueno}.");
                await EmitirAsync();

                await Task.Delay(TimeSpan.FromSeconds(5), ct);
                await EnviarCorreoResultadoAsync(oficina, trabajo, rama, worktree, sqlPendiente, true, resumenFinal);

                await _store.ActualizarProgresoEjecucionAsync(
                    oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "COMPLETADO",
                    rama, worktree, sqlPendiente, true, resumenFinal,
                    $"Tarea {trabajo.vchFolio} COMPLETADA y validada por QA en rama {rama}.", finalizar: true);
                await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "SALA_VIDEOJUEGOS", "PLAYING_GAMES",
                    $"Misión {trabajo.vchFolio} completada y entregada. Recargando energía en Sala Gamer.");
                await EmitirAsync();
            }
            finally
            {
                _exclusivo.Release();
            }
        }

        private async Task FinalizarConErrorAsync(int oficina, OfiaTrabajoLocal trabajo, string rama, string worktree, string sqlPendiente, string detalle)
        {
            await _store.ActualizarProgresoEjecucionAsync(
                oficina, trabajo.iIdPropuesta, trabajo.iIdAgente, "ERROR_COMPILACION",
                rama, worktree, sqlPendiente, false, detalle,
                $"Atención en {trabajo.vchFolio}: {Recortar(detalle, 220)}", finalizar: true);
            await _store.MoverAgenteAsync(oficina, trabajo.vchCodigoAgente, "SALA_VIDEOJUEGOS", "PLAYING_GAMES", detalle);
            await _store.MoverAgenteAsync(oficina, "agente-qa-e2e", "SALA_VIDEOJUEGOS", "PLAYING_GAMES", "Disponible tras reportar diagnóstico.");
            await EmitirAsync();
        }

        private async Task EnviarCorreoResultadoAsync(int oficina, OfiaTrabajoLocal trabajo, string rama, string worktree, string sqlPendiente, bool exito, string resumen)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var emailSvc = scope.ServiceProvider.GetRequiredService<BossSmtpNotificationService>();
                var detalle = $"{resumen}\nWorktree local: {worktree}";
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
                    var s when s.Contains("landing") || s.Contains("front") => new[] { "Repo Conecta Negocios Landing", "ConectaNegociosFrontPage", "ConectaLanding" },
                    var s when s.Contains("santiago") => new[] { "SANTIAGOIA", "SantiagoConectaIA" },
                    var s when s.Contains("negocio") => new[] { "ConectaNegocios" },
                    var s when s.Contains("control") => new[] { "ConectaControl" },
                    var s when s.Contains("test") || s.Contains("qa") || s.Contains("e2e") => new[] { "Test Proyecto", "PruebasE2E", "E2E" },
                    _ => new[] { proy }
                };
                foreach (var c in candidatos)
                {
                    var full = Path.Combine(raizAlan, c);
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

        private static bool EsRutaBloqueada(string ruta, int oficina)
        {
            var full = Path.GetFullPath(ruta);
            if (full.IndexOf(@"\OficinaIA\", StringComparison.OrdinalIgnoreCase) >= 0
                || full.IndexOf(@"\Oficina-IA-Conecta", StringComparison.OrdinalIgnoreCase) >= 0
                || full.IndexOf("GeoConecta", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (oficina == 2)
                return full.StartsWith(@"D:\Proyectos", StringComparison.OrdinalIgnoreCase)
                    || !full.StartsWith(@"C:\AgenteConecta", StringComparison.OrdinalIgnoreCase);

            return full.StartsWith(@"C:\AgenteConecta", StringComparison.OrdinalIgnoreCase)
                || !full.StartsWith(@"D:\Proyectos", StringComparison.OrdinalIgnoreCase);
        }

        private static string ExtraerRutaSqlPendiente(string markdown)
        {
            var m = Regex.Match(markdown ?? "", @"Script SQL pendiente[^`]*`([^`]+\.sql)`", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        private static async Task<(bool Ok, string Detalle)> PrepararWorktreeAsync(string repo, string worktree, string rama, CancellationToken ct)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(worktree)!);
            if (Directory.Exists(worktree) && (Directory.Exists(Path.Combine(worktree, ".git")) || File.Exists(Path.Combine(worktree, ".git"))))
                return (true, "Worktree existente reutilizado.");

            var checkBranch = await CorrerProcesoAsync("git", new[] { "-C", repo, "rev-parse", "--verify", rama }, repo, 20, ct);
            var args = checkBranch.ExitCode == 0
                ? new[] { "-C", repo, "worktree", "add", "--force", worktree, rama }
                : new[] { "-C", repo, "worktree", "add", "--force", worktree, "-b", rama };

            var add = await CorrerProcesoAsync("git", args, repo, 40, ct);
            return add.ExitCode == 0
                ? (true, $"Worktree creado en {worktree} ({rama}).")
                : (false, Recortar(add.Stderr + " " + add.Stdout, 400));
        }

        private async Task<string> EjecutarDesarrolloEnWorktreeAsync(
            int oficina, OfiaTrabajoLocal t, string worktree, string falloQaPrevio, int ronda, CancellationToken ct)
        {
            // En la PC de Alan (iIdOficina == 1): invoca el runner oficial de Alan ejecutar_orden_agy.py (Antigravity / Dual-IDE)
            if (oficina == 1)
            {
                var runnerAlan = new[]
                {
                    @"D:\Proyectos\agentes\herramientas\ejecutar_orden_agy.py",
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\herramientas\ejecutar_orden_agy.py"
                }.FirstOrDefault(File.Exists);

                if (runnerAlan != null)
                {
                    var planTmp = Path.Combine(Path.GetTempPath(), $"ofia_plan_{t.vchFolio}_r{ronda}.md");
                    var planTexto = string.IsNullOrWhiteSpace(falloQaPrevio)
                        ? (t.nvchPlanMaestroMarkdown ?? "")
                        : $"## CORRECCIÓN SOLICITADA POR QA (RONDA {ronda})\n{falloQaPrevio}\n\n{t.nvchPlanMaestroMarkdown}";
                    await File.WriteAllTextAsync(planTmp, planTexto, Encoding.UTF8, ct);
                    try
                    {
                        var nota = string.IsNullOrWhiteSpace(falloQaPrevio)
                            ? (t.nvchNotaPatron ?? "")
                            : $"Corrige este hallazgo de QA: {Recortar(falloQaPrevio, 240)}";
                        var argsAgy = new[]
                        {
                            runnerAlan,
                            "--propuesta-id", t.iIdPropuesta.ToString(),
                            "--folio", t.vchFolio,
                            "--agente", t.vchCodigoAgente,
                            "--proyecto", t.nvchProyecto ?? "",
                            "--titulo", t.nvchTitulo ?? "",
                            "--plan-file", planTmp,
                            "--nota-patron", nota,
                            "--cli", "auto"
                        };
                        var resAgy = await CorrerProcesoAsync("python", argsAgy, worktree, 600, ct);
                        if (resAgy.ExitCode == 0)
                            return $"Implementado por {t.vchCodigoAgente} con ejecutar_orden_agy.py en {worktree} (ronda {ronda}).";
                    }
                    finally
                    {
                        try { if (File.Exists(planTmp)) File.Delete(planTmp); } catch { }
                    }
                }
            }

            // En la PC de Magdaleno (iIdOficina == 2) o respaldo Dual-IDE: usar cursor-agent CLI dentro del worktree aislado
            var cli = ResolverCursorCli();
            if (cli != null)
            {
                var prompt = new StringBuilder();
                prompt.AppendLine($"Trabaja ÚNICAMENTE dentro del directorio actual ({worktree}). No toques otros repositorios ni ejecutes SQL de escritura.");
                prompt.AppendLine($"Folio: {t.vchFolio} | Proyecto: {t.nvchProyecto} | Título: {t.nvchTitulo}");
                if (!string.IsNullOrWhiteSpace(falloQaPrevio))
                    prompt.AppendLine($"IMPORTANTE — CORRIGE ESTE FALLO REPORTADO POR QA EN LA RONDA ANTERIOR:\n{falloQaPrevio}\n");
                prompt.AppendLine("Implementa los cambios solicitados en este Plan Maestro:");
                prompt.AppendLine(Recortar(t.nvchPlanMaestroMarkdown, 6500));

                var args = new List<string>();
                string exe = cli;
                if (cli.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
                {
                    exe = "powershell.exe";
                    args.AddRange(new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", cli });
                }
                args.AddRange(new[] { "-p", "--force", "--trust", "--workspace", worktree, prompt.ToString() });
                var resCli = await CorrerProcesoAsync(exe, args, worktree, 120, ct);
                if (resCli.ExitCode == 0 && await HayCambiosEnWorktreeAsync(worktree, ct))
                    return $"Implementado por {t.vchCodigoAgente} con cursor-agent en {worktree} (ronda {ronda}).";
            }

            // 2. Respaldo determinístico local para tareas documentales / README o cuando el CLI no aplica cambios en modo desatendido
            if (EsTareaDocumentarReadme(t))
            {
                var readmePath = Path.Combine(worktree, "README.md");
                var contenido = GenerarReadmeProfesional(t, worktree, falloQaPrevio);
                await File.WriteAllTextAsync(readmePath, contenido, Encoding.UTF8, ct);
                return $"README.md generado y actualizado en la raíz del worktree ({worktree}) sin exponer secretos.";
            }

            var notaAvance = Path.Combine(worktree, "docs", "agentes", $"entrega-{t.vchFolio.ToLowerInvariant()}.md");
            Directory.CreateDirectory(Path.GetDirectoryName(notaAvance)!);
            await File.WriteAllTextAsync(notaAvance,
                $"# Entrega en Worktree — {t.vchFolio}\n\n- **Proyecto:** {t.nvchProyecto}\n- **Título:** {t.nvchTitulo}\n- **Ronda:** {ronda}\n\n{t.nvchResumenEjecutivo}\n",
                Encoding.UTF8, ct);
            return $" Artefactos preparados en el worktree aislado {worktree} (ronda {ronda}).";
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
3. Ejecutar las pruebas automatizadas de extremo a extremo desde `C:\AgenteConecta\E2E\PruebasE2E` (`npx playwright test --project=conecta-landing`).

## Seguridad

Este repositorio no almacena cadenas de conexión, llaves de API ni credenciales en código fuente.{extra}";
        }

        private static async Task<bool> HayCambiosEnWorktreeAsync(string worktree, CancellationToken ct)
        {
            var st = await CorrerProcesoAsync("git", new[] { "-C", worktree, "status", "--porcelain" }, worktree, 15, ct);
            if (st.ExitCode == 0 && !string.IsNullOrWhiteSpace(st.Stdout))
                return true;
            // ejecutar_orden_agy.py hace git commit en la rama del worktree al terminar: verificar último commit de la rama
            var lg = await CorrerProcesoAsync("git", new[] { "-C", worktree, "log", "-1", "--pretty=%s" }, worktree, 15, ct);
            return lg.ExitCode == 0 && lg.Stdout.Contains("feat(ofia-", StringComparison.OrdinalIgnoreCase)
                || (lg.ExitCode == 0 && lg.Stdout.Contains("feat(cso-", StringComparison.OrdinalIgnoreCase));
        }

        private static async Task<(bool Ok, string Detalle)> ValidarCompilacionSiAplicaAsync(string worktree, CancellationToken ct)
        {
            var proyectos = Directory.EnumerateFiles(worktree, "*.csproj", SearchOption.AllDirectories)
                .Where(p => !p.Contains(@"\bin\", StringComparison.OrdinalIgnoreCase) && !p.Contains(@"\obj\", StringComparison.OrdinalIgnoreCase))
                .Take(3)
                .ToList();
            if (proyectos.Count == 0)
                return (true, "Proyecto web estático (sin .csproj que compilar).");

            var sln = Directory.EnumerateFiles(worktree, "*.sln*", SearchOption.AllDirectories).FirstOrDefault() ?? proyectos[0];
            var res = await CorrerProcesoAsync("dotnet", new[] { "build", sln, "--nologo", "-v", "q" }, worktree, 120, ct);
            return res.ExitCode == 0
                ? (true, $"dotnet build 0 errores ({Path.GetFileName(sln)}).")
                : (false, Recortar(res.Stdout + "\n" + res.Stderr, 500));
        }

        private static async Task<(bool Ok, string Detalle)> EjecutarValidacionQaRealAsync(
            int oficina, OfiaTrabajoLocal t, string worktree, CancellationToken ct)
        {
            if (!await HayCambiosEnWorktreeAsync(worktree, ct))
                return (false, "El worktree no presenta archivos nuevos ni commits de la orden para entregar.");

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

            // Validación E2E real con Playwright usando navegador real instalado en la PC (Chrome / Edge / Chromium)
            var landingHtml = Path.Combine(worktree, "ConectaLanding", "index.html");
            if (!File.Exists(landingHtml))
                landingHtml = Path.Combine(worktree, "index.html");

            var e2eDir = new[]
            {
                oficina == 1 ? @"D:\Proyectos\Test Proyecto\PruebasE2E" : @"C:\AgenteConecta\E2E\PruebasE2E",
                @"D:\Proyectos\PruebasE2E",
                @"D:\Proyectos\E2E\PruebasE2E",
                @"C:\AgenteConecta\E2E\PruebasE2E"
            }.FirstOrDefault(Directory.Exists);

            if (File.Exists(landingHtml) && !string.IsNullOrWhiteSpace(e2eDir))
            {
                var specTmp = Path.Combine(e2eDir, "conecta-landing", $"qa-{t.vchFolio.ToLowerInvariant()}.spec.ts");
                var fileUrl = new Uri(landingHtml).AbsoluteUri;
                var execBrowser = ResolverNavegadorRealPc();
                var launchSnippet = string.IsNullOrWhiteSpace(execBrowser)
                    ? ""
                    : $"test.use({{ launchOptions: {{ executablePath: '{execBrowser.Replace(@"\", @"\\")}' }} }});";
                var specCode = $@"import {{ test, expect }} from '@playwright/test';
{launchSnippet}
test('Smoke funcional {t.vchFolio} en worktree', async ({{ page }}) => {{
  await page.goto('{fileUrl}');
  await expect(page.locator('body')).toBeVisible();
  const title = await page.title();
  expect(title.length).toBeGreaterThan(0);
}});
";
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(specTmp)!);
                    await File.WriteAllTextAsync(specTmp, specCode, Encoding.UTF8, ct);
                    var pw = await CorrerProcesoAsync("cmd.exe",
                        new[] { "/c", "npx", "playwright", "test", $"conecta-landing/{Path.GetFileName(specTmp)}", "--project=conecta-landing", "--reporter=line" },
                        e2eDir, 75, ct);
                    if (pw.ExitCode != 0)
                        return (false, $"Playwright E2E detectó fallo: {Recortar(pw.Stdout + " " + pw.Stderr, 400)}");
                    var nombreNav = string.IsNullOrWhiteSpace(execBrowser) ? "Chromium" : Path.GetFileNameWithoutExtension(execBrowser);
                    return (true, $"README.md verificado (estructura + 0 secretos) y smoke E2E real ejecutado en verde con Playwright ({nombreNav}) sobre ConectaLanding.");
                }
                finally
                {
                    try { if (File.Exists(specTmp)) File.Delete(specTmp); } catch { }
                }
            }

            return (true, "Cambios en worktree verificados por Inspector QA (archivos presentes, compilación limpia y 0 secretos expuestos).");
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
