using EngramaCoreStandar.Results;
using OficinaIA.Share.DtoModels.OficinaModulo;
using OficinaIA.Share.Objects.OficinaModulo;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OficinaIA.API.EngramaLevels.Domain.Interfaces
{
    public interface IOficinaDomain
    {
        Task<Response<OfiaSnapshotOficina>> GetSnapshotOficinaAsync(DtoGetEstadoOficina dto);
        Task<Response<OfiaConfiguracion>> SaveConfiguracionAsync(DtoSaveConfiguracionOficina dto);
        Task<Response<OfiaAgenteEstado>> SaveConfigAgenteAsync(DtoSaveConfigAgente dto);
        Task<Response<OfiaOperacionResult>> ForzarPatrullaAsync(DtoForzarPatrulla dto);
        Task<Response<OfiaOperacionResult>> AsignarOrdenDirectaPatronAsync(DtoOrdenDirectaPatron dto);
        Task<Response<List<OfiaPropuesta>>> GetPropuestasAsync(DtoGetPropuestas dto);
        Task<Response<OfiaPropuesta>> GetPropuestaPorTokenAsync(DtoGetPropuestaPorToken dto);
        Task<Response<OfiaPropuesta>> SaveDecisionPatronAsync(DtoSaveDecisionPatron dto);
        Task<Response<List<OfiaPropuestaPlanVersion>>> GetVersionesPlanAsync(DtoGetVersionesPlan dto);
        Task<Response<OfiaOperacionResult>> SolicitarIteracionPlanAsync(DtoSolicitarIteracionPlan dto);
        Task<Response<OfiaOperacionResult>> ActivarVersionPlanAsync(DtoActivarVersionPlan dto);
        Task<Response<OfiaOperacionResult>> ResolverPruebasPatronAsync(DtoResolverPruebasPatron dto);
        Task<Response<OfiaOperacionResult>> PreguntarAgentePropuestaAsync(DtoPreguntarAgentePropuesta dto);
        Task<(byte[]? Bytes, string ContentType)> ObtenerArchivoAdjuntoAsync(string folio, string archivo);
        Task<Response<OfiaSesionIncubacion>> IniciarIncubacionAsync(DtoIniciarIncubacion dto);
        Task<Response<OfiaSesionIncubacion>> ResponderIncubacionAsync(DtoResponderIncubacion dto);
        Task<Response<OfiaSesionIncubacion>> ActualizarActaIncubacionAsync(DtoActualizarActaIncubacion dto);
        Task<Response<OfiaDepartamentoProyecto>> FundarProyectoIncubadoAsync(DtoFundarProyectoIncubado dto);
        Task<Response<OfiaPropuesta>> ReclamarTrabajoBridgeAsync(DtoBridgeLatido dto);
        Task<Response<OfiaOperacionResult>> ReportarResultadoBridgeAsync(DtoBridgeReporteEjecucion dto);
        Task<Response<OfiaOperacionResult>> RegistrarLatidoBridgeAsync(DtoBridgeLatido dto);
        Task EmitirSnapshotTiempoRealAsync();
    }
}
