using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OficinaIA.API.Hubs;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Toma las órdenes PLANEANDO de esta oficina, arma el plan maestro con el CLI nativo de la oficina
    /// (Antigravity en Oficina 1 / Cursor en Oficina 2), entrega en la oficina del patrón y envía correo Brevo.
    /// </summary>
    public sealed class OfiaOrdenPlanHostedService : BackgroundService
    {
        private const int MaxIntentosPlan = 3;
        private readonly OfiaCampusStore _store;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHubContext<OficinaHub> _hub;
        private readonly IConfiguration _config;
        private readonly ILogger<OfiaOrdenPlanHostedService> _log;
        private readonly SemaphoreSlim _una = new(1, 1);
        private readonly ConcurrentDictionary<int, int> _intentos = new();

        public OfiaOrdenPlanHostedService(
            OfiaCampusStore store,
            IServiceScopeFactory scopeFactory,
            IHubContext<OficinaHub> hub,
            IConfiguration config,
            ILogger<OfiaOrdenPlanHostedService> log)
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
            _log.LogInformation("Planes maestros activos para Oficina {Oficina} ({Runtime}).",
                oficina, oficina == 1 ? "Antigravity" : "Cursor");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await UnaAsync(oficina, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning("El plan maestro se detuvo en este ciclo: {Mensaje}", ex.Message);
                }

                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }

        private async Task UnaAsync(int oficina, CancellationToken ct)
        {
            if (OfiaCampusSql.Cadena(_config) == null) return;
            if (!await _una.WaitAsync(0, ct)) return;
            try
            {
                var ordenes = await _store.OrdenesPorPlanearAsync(oficina);
                var orden = ordenes.FirstOrDefault();
                if (orden == null) return;

                var intento = _intentos.AddOrUpdate(orden.iIdPropuesta, 1, (_, prev) => prev + 1);
                if (intento > MaxIntentosPlan)
                {
                    var agAutor = _store.AgentePorCodigo(oficina, orden.vchCodigoAgente);
                    await _store.ActualizarProgresoEjecucionAsync(
                        orden.iIdOficinaDestino, orden.iIdPropuesta, agAutor?.iIdAgente ?? 0, "ERROR_COMPILACION",
                        "", "", "", false,
                        "La planeación automática excedió los reintentos permitidos. Puedes reintentar desde la Bandeja.",
                        $"Planeación detenida en {orden.vchFolio} tras {MaxIntentosPlan} intentos.", finalizar: true);
                    _intentos.TryRemove(orden.iIdPropuesta, out _);
                    await _hub.Clients.All.SendAsync("SnapshotOficina", _store.Build(0, true, 40), ct);
                    return;
                }

                var esIteracion = OfiaPlanVersionStore.TryParseSobreIteracion(orden.nvchNotaPatron, out var sobreIteracion);
                OfiaPlanMaestro.RefinamientoInfo? refInfo = null;

                if (esIteracion)
                {
                    var previas = await _store.ObtenerVersionesPlanAsync(orden.iIdPropuesta);
                    var listas = previas.Where(v => v.vchEstatusVersion == "LISTA").OrderBy(v => v.iNumeroVersion).ToList();
                    var baseVer = listas.FirstOrDefault(v => v.iNumeroVersion == sobreIteracion.VersionBase)
                                  ?? listas.LastOrDefault(v => v.bActivo)
                                  ?? listas.LastOrDefault();

                    var planBaseMd = baseVer != null && !string.IsNullOrWhiteSpace(baseVer.nvchPlanMaestroMarkdown)
                        ? baseVer.nvchPlanMaestroMarkdown
                        : OfiaPlanVersionStore.LimpiarManifest(orden.nvchPlan);

                    var historial = listas
                        .Where(v => v.iNumeroVersion <= sobreIteracion.VersionBase)
                        .Select(v => $"v{v.iNumeroVersion} ({v.vchOrigen}): { Regex.Replace(v.nvchResumenCambios ?? "", @"\s+", " ").Trim() }")
                        .ToList();

                    refInfo = new OfiaPlanMaestro.RefinamientoInfo(
                        sobreIteracion.VersionBase,
                        sobreIteracion.VersionDestino,
                        sobreIteracion.Instruccion,
                        planBaseMd,
                        historial);
                }

                var msgPensamiento = refInfo == null
                    ? "En Sala Común analizando el repositorio para armar el Plan Maestro v1."
                    : $"En Sala Común iterando Plan Maestro hacia v{refInfo.VersionDestino} (base v{refInfo.VersionBase}).";

                await _store.MoverAgenteAsync(oficina, orden.vchCodigoAgente, "SALA_JUNTAS", "MEETING", msgPensamiento);
                await _store.MoverAgenteAsync(oficina, "agente-estratega-ia", "SALA_JUNTAS", "MEETING", "Elevando la arquitectura junto al especialista antes de entregar.");
                await _hub.Clients.All.SendAsync("SnapshotOficina", _store.Build(0, true, 40), ct);

                _log.LogInformation("Armando el plan de {Folio} v{Ver} (intento {Intento}/{Max}) en Oficina {Oficina}.",
                    orden.vchFolio, refInfo?.VersionDestino ?? 1, intento, MaxIntentosPlan, oficina);

                var plan = await OfiaPlanMaestro.ArmarAsync(
                    _config,
                    orden,
                    oficina,
                    ct,
                    diag => _log.LogWarning("[PlanMaestro] {Diag}", diag),
                    refInfo);

                if (!plan.UsoIa)
                {
                    if (intento < MaxIntentosPlan)
                    {
                        _log.LogWarning("Plan de {Folio} v{Ver} sin respuesta válida del CLI ({Motor}); se reintentará ({Intento}/{Max}).",
                            orden.vchFolio, refInfo?.VersionDestino ?? 1, plan.Motor, intento, MaxIntentosPlan);
                        return;
                    }

                    if (refInfo == null)
                    {
                        _log.LogWarning("Plan v1 de {Folio} agotó {Max} intentos sin CLI ({Motor}). Se entrega el diagnóstico local.",
                            orden.vchFolio, MaxIntentosPlan, plan.Motor);
                    }
                    else
                    {
                        await OfiaPlanVersionStore.CancelarIteracionFallidaConservandoActivaAsync(
                            _config,
                            orden,
                            oficina,
                            refInfo.VersionDestino,
                            $"No se pudo generar v{refInfo.VersionDestino} ({plan.Motor}). Se mantuvo activa la versión v{refInfo.VersionBase}.");

                        _intentos.TryRemove(orden.iIdPropuesta, out _);
                        _store.InvalidarHuellaSql();
                        await _store.RefrescarSiCambioAsync();
                        await _store.MoverAgenteAsync(oficina, orden.vchCodigoAgente, "OFICINA_PATRON", "WAITING_APPROVAL",
                            $"Se conservó activa la versión v{refInfo.VersionBase} en dirección.");
                        await _hub.Clients.All.SendAsync("SnapshotOficina", _store.Build(0, true, 40), ct);
                        return;
                    }
                }

                var (mdParaPropuesta, versionCreada) = await OfiaPlanVersionStore.RegistrarNuevaVersionListaAsync(
                    _config,
                    orden,
                    oficina,
                    plan.NumeroVersion,
                    refInfo?.VersionBase,
                    esIteracion ? sobreIteracion.OficinaSolicitante : orden.iIdOficinaDestino,
                    refInfo?.InstruccionCambio ?? "Generación inicial del Plan Maestro.",
                    plan.ResumenCambios,
                    plan.Resumen,
                    plan.Markdown,
                    plan.RutaPlan,
                    plan.RutaSql,
                    plan.Motor);

                var turbo = refInfo == null && Regex.IsMatch(orden.nvchPlan ?? "", @"(?:modalidad:\s*MODO_TURBO|\*\*Modalidad:\*\*\s*`?MODO_TURBO`?)", RegexOptions.IgnoreCase);
                var estatus = turbo ? "APROBADO_EN_COLA" : "PENDIENTE_FIRMA_PATRON";
                var token = await _store.EntregarPlanAsync(
                    orden.iIdPropuesta, plan.Resumen, mdParaPropuesta, plan.RutaPlan, estatus,
                    plan.RutaSql, plan.NumeroVersion, versionCreada);

                if (string.IsNullOrWhiteSpace(token))
                {
                    _log.LogInformation("El folio {Folio} ya no estaba en planeación.", orden.vchFolio);
                    return;
                }

                _intentos.TryRemove(orden.iIdPropuesta, out _);

                await _store.MoverAgenteAsync(oficina, orden.vchCodigoAgente, "OFICINA_PATRON", "WAITING_APPROVAL",
                    $"Plan Maestro v{plan.NumeroVersion} listo y entregado en dirección.");
                var quedan = await _store.OrdenesPorPlanearAsync(oficina);
                if (quedan.All(o => o.vchCodigoAgente == "agente-estratega-ia"))
                    await _store.MoverAgenteAsync(oficina, "agente-estratega-ia", "SALA_VIDEOJUEGOS", "PLAYING_GAMES", "Plan Maestro entregado. Disponible.");

                await _hub.Clients.All.SendAsync("SnapshotOficina", _store.Build(0, true, 40), ct);

                using var scope = _scopeFactory.CreateScope();
                var email = scope.ServiceProvider.GetRequiredService<BossSmtpNotificationService>();
                var patron = orden.iIdOficinaDestino == 1 ? "Alan" : "Magdaleno";
                var cuerpo = plan.Resumen + "\n\n" + plan.Markdown;
                if (cuerpo.Length > 12000)
                    cuerpo = cuerpo[..12000] + "\n\nEl plan completo está en la bandeja y en el archivo.";
                var baseUrl = _store.ResolverUrlPublica(_config, orden.iIdOficinaDestino);
                var tituloCorreo = plan.NumeroVersion > 1 ? $"{orden.nvchTitulo} (v{plan.NumeroVersion})" : orden.nvchTitulo;
                var enviado = false;
                foreach (var correo in _store.CorreosDe(orden.iIdOficinaDestino))
                {
                    var envio = await email.EnviarPropuestaAlPatronAsync(
                        correo, patron, baseUrl, orden.vchFolio, orden.nvchNombreAgente, orden.nvchProyecto,
                        "ORDEN_PATRON", "ALTA", tituloCorreo, cuerpo, token);
                    if (envio.Ok) enviado = true;
                }
                if (enviado)
                {
                    await _store.MarcarCorreoEnviadoAsync(orden.iIdPropuesta);
                    _log.LogInformation("Plan de {Folio} entregado ({Motor}) y correo enviado. IA: {Ia}.", orden.vchFolio, plan.Motor, plan.UsoIa);
                }
                else
                {
                    _log.LogWarning("El plan de {Folio} quedó en la oficina ({Motor}), sin correo en este ciclo.", orden.vchFolio, plan.Motor);
                }
            }
            finally
            {
                _una.Release();
            }
        }
    }
}
