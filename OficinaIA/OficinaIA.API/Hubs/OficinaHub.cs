using Microsoft.AspNetCore.SignalR;
using OficinaIA.API.Services;
using System.Threading.Tasks;

namespace OficinaIA.API.Hubs
{
    /// <summary>
    /// Hub SignalR en tiempo real para transmitir el estado completo del campus, movimientos de agentes
    /// y actualizaciones instantáneas de la bandeja ejecutiva de solicitudes.
    /// </summary>
    public class OficinaHub : Hub
    {
        private readonly OfiaCampusStore _store;

        public OficinaHub(OfiaCampusStore store)
        {
            _store = store;
        }

        public async Task SuscribirOficina()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "PatronViewers");
            await Groups.AddToGroupAsync(Context.ConnectionId, "ofia-todas");
            await _store.RefrescarSiCambioAsync();
            await Clients.Caller.SendAsync("SnapshotOficina", _store.Build(0, true, 40));
        }
    }
}
