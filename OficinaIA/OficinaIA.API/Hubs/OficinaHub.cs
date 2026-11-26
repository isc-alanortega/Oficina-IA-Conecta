using Microsoft.AspNetCore.SignalR;
using System.Threading.Tasks;

namespace OficinaIA.API.Hubs
{
    /// <summary>
    /// Hub SignalR en tiempo real para transmitir movimientos de los 6 monitos, burbujas de diálogo,
    /// carpetas nuevas en la Oficina del Patrón y órdenes hacia el Puente Local cuando corre en Azure.
    /// </summary>
    public class OficinaHub : Hub
    {
        public async Task SuscribirOficina()
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "PatronViewers");
        }
    }
}
