using OficinaIA.API.EngramaLevels.Infrastructure.Entity.OficinaModulo;
using OficinaIA.Share.Objects.OficinaModulo;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OficinaIA.API.EngramaLevels.Infrastructure.Interfaces
{
    public interface IOficinaRepository
    {
        Task<OfiaConfiguracion> GetConfiguracionAsync();
        Task<(bool Ok, string Message)> SaveConfiguracionAsync(spSaveOfiaConfiguracion.Request request);
        Task<List<OfiaAgenteEstado>> GetAgentesAsync();
        Task<(bool Ok, string Message)> SaveAgenteEstadoAsync(spSaveOfiaAgenteEstado.Request request, int? nuevaMotivacion = null);
        Task<List<OfiaPropuesta>> GetPropuestasAsync(string estatus = "");
        Task<OfiaPropuesta?> GetPropuestaPorTokenAsync(string tokenHash);
        Task<bool> ExistePropuestaPreviaAsync(string huellaSha256, string titulo);
        Task<(bool Ok, string Message, int IdPropuesta, string Folio)> SavePropuestaAsync(spSaveOfiaPropuesta.Request request, bool ignorarDeduplicacion = false);
        Task<(bool Ok, string Message, int IdPropuesta)> SaveDecisionPatronAsync(spSaveOfiaDecisionPatron.Request request);
        Task<OfiaPropuesta?> ReclamarTrabajoLocalAsync(string hostBridge);
        Task<(bool Ok, string Message)> SaveResultadoEjecucionAsync(spSaveOfiaResultadoEjecucion.Request request);
        Task<List<OfiaEventoBitacora>> GetEventosRecientesAsync(int top = 35);
        Task RegisterLatidoBridgeAsync(string hostBridge);
        Task<spGetParametrosSmtp.Result?> GetParametrosSmtpAsync();
    }
}
