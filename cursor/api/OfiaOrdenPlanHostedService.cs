using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Toma las órdenes PLANEANDO de esta oficina, arma el plan maestro y solo entonces
    /// las deja en la oficina del patrón y manda el correo. No lanza el runner.
    /// </summary>
    public sealed class OfiaOrdenPlanHostedService : BackgroundService
    {
        private readonly OfiaCampusStore _store;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _config;
        private readonly ILogger<OfiaOrdenPlanHostedService> _log;
        private readonly SemaphoreSlim _una = new(1, 1);

        public OfiaOrdenPlanHostedService(
            OfiaCampusStore store,
            IServiceScopeFactory scopeFactory,
            IConfiguration config,
            ILogger<OfiaOrdenPlanHostedService> log)
        {
            _store = store;
            _scopeFactory = scopeFactory;
            _config = config;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(12), stoppingToken);
            var oficina = OfiaPcLocal.Id(_config);
            _log.LogInformation("Planes maestros de la oficina {Oficina}.", oficina);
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

                await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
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

                await _store.MoverAgenteAsync(oficina, orden.vchCodigoAgente, "SALA_JUNTAS", "MEETING", "En la sala de juntas, armando el plan maestro.");
                await _store.MoverAgenteAsync(oficina, "agente-estratega-ia", "SALA_JUNTAS", "MEETING", "Mejorando la idea antes de llevarla a la oficina.");
                _log.LogInformation("Armando el plan de {Folio} en la sala de juntas.", orden.vchFolio);

                var plan = await OfiaPlanMaestro.ArmarAsync(_config, orden, oficina, ct);
                var turbo = (orden.nvchPlan ?? "").Contains("modalidad:MODO_TURBO", StringComparison.OrdinalIgnoreCase);
                var estatus = turbo ? "APROBADO_EN_COLA" : "PENDIENTE_FIRMA_PATRON";
                var token = await _store.EntregarPlanAsync(orden.iIdPropuesta, plan.Resumen, plan.Markdown, plan.RutaPlan, estatus);
                if (string.IsNullOrWhiteSpace(token))
                {
                    _log.LogInformation("El folio {Folio} ya no estaba en planeación.", orden.vchFolio);
                    return;
                }

                await _store.MoverAgenteAsync(oficina, orden.vchCodigoAgente, "OFICINA_PATRON", "WAITING_APPROVAL", "Plan maestro listo. Lo llevo a la oficina del patrón.");
                var quedan = await _store.OrdenesPorPlanearAsync(oficina);
                if (quedan.All(o => o.vchCodigoAgente == "agente-estratega-ia"))
                    await _store.MoverAgenteAsync(oficina, "agente-estratega-ia", "SALA_VIDEOJUEGOS", "PLAYING_GAMES", "Plan Maestro entregado. Disponible en Sala Gamer.");

                using var scope = _scopeFactory.CreateScope();
                var email = scope.ServiceProvider.GetRequiredService<BossSmtpNotificationService>();
                var patron = orden.iIdOficinaDestino == 1 ? "Alan" : "Magdaleno";
                var cuerpo = plan.Resumen + "\n\n" + plan.Markdown;
                if (cuerpo.Length > 12000)
                    cuerpo = cuerpo[..12000] + "\n\nEl plan completo está en la oficina y en el archivo.";
                var baseUrl = _config["OficinaIA:UrlPublica"] ?? "http://localhost:5180";
                var enviado = false;
                foreach (var correo in _store.CorreosDe(orden.iIdOficinaDestino))
                {
                    var envio = await email.EnviarPropuestaAlPatronAsync(
                        correo, patron, baseUrl, orden.vchFolio, orden.nvchNombreAgente, orden.nvchProyecto,
                        "ORDEN_PATRON", "ALTA", orden.nvchTitulo, cuerpo, token);
                    if (envio.Ok) enviado = true;
                }
                if (enviado)
                {
                    await _store.MarcarCorreoEnviadoAsync(orden.iIdPropuesta);
                    _log.LogInformation("Plan de {Folio} entregado y correo enviado. IA: {Ia}.", orden.vchFolio, plan.UsoIa);
                }
                else
                    _log.LogWarning("El plan de {Folio} quedó en la oficina, sin correo en este ciclo.", orden.vchFolio);
            }
            finally
            {
                _una.Release();
            }
        }
    }
}
