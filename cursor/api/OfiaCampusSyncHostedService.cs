using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OficinaIA.API.Hubs;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Cada 4 segundos late solo la oficina de esta PC y, si OFIA cambió, empuja el campus por SignalR.
    /// </summary>
    public sealed class OfiaCampusSyncHostedService : BackgroundService
    {
        private readonly OfiaCampusStore _store;
        private readonly IHubContext<OficinaHub> _hub;
        private readonly IConfiguration _config;
        private readonly ILogger<OfiaCampusSyncHostedService> _log;

        public OfiaCampusSyncHostedService(
            OfiaCampusStore store,
            IHubContext<OficinaHub> hub,
            IConfiguration config,
            ILogger<OfiaCampusSyncHostedService> log)
        {
            _store = store;
            _hub = hub;
            _config = config;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            var oficina = OfiaPcLocal.Id(_config);
            _log.LogInformation("Sync OFIA en la oficina local {Oficina}.", oficina);
            var rutasMagSincronizadas = false;

            var tick = 0;

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // Latido ligero en memoria siempre; persistencia de latido en SQL solo cada 16s sin invalidar caché completa
                    if (tick % 4 == 0)
                        await _store.LatidoLocalAsync(oficina, Environment.MachineName);
                    else
                        _store.LatidoSoloMemoria(oficina, Environment.MachineName);

                    await OfiaConsultaAgenteService.ProcesarConsultasPendientesAsync(_config, _store, EmitirAsync, stoppingToken);
                    if (await _store.RefrescarSiCambioAsync())
                        await EmitirAsync();

                    if (oficina == 2 && !rutasMagSincronizadas)
                    {
                        rutasMagSincronizadas = true;
                        await _store.AutodetectarRutasMagdalenoSiAplicaAsync(oficina);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning("Sync OFIA no pudo refrescar: {Mensaje}", ex.Message);
                }

                tick++;
                await Task.Delay(TimeSpan.FromSeconds(4), stoppingToken);
            }
        }

        private async Task EmitirAsync()
        {
            // Construir una sola vez el snapshot de campus y enviarlo sin duplicar con Clients.All
            var snapCampus = _store.Build(0, true, 24);
            await _hub.Clients.Group("ofia-todas").SendAsync("SnapshotOficina", snapCampus);
        }
    }
}
