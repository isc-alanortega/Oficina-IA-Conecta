using EngramaCoreStandar.Dapper.Results;
using EngramaCoreStandar.Results;
using EngramaCoreStandar.Servicios;
using OficinaIA.Share.DtoModels.OficinaModulo;
using OficinaIA.Share.Objects.OficinaModulo;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace OficinaIA.PWA.Modules.OficinaModulo.Utiles
{
    public class MainOficina
    {
        private readonly IHttpService _httpService;
        private readonly IValidaServicioService _validaServicio;

        public OfiaSnapshotOficina Snapshot { get; set; } = new();
        public OfiaPropuesta? PropuestaToken { get; set; }

        public MainOficina(IHttpService httpService, IValidaServicioService validaServicio)
        {
            _httpService = httpService;
            _validaServicio = validaServicio;
        }

        public async Task<SeverityMessage> PostGetEstadoAsync()
        {
            var resp = await _httpService.Post<DtoGetEstadoOficina, Response<OfiaSnapshotOficina>>(
                "api/Oficina/PostGetEstado", new DtoGetEstadoOficina { iTopEventos = 35 });

            return _validaServicio.ValidadionServicio(resp, onSuccess: data => Snapshot = data);
        }

        public async Task<SeverityMessage> PostSaveConfiguracionAsync(DtoSaveConfiguracionOficina dto)
        {
            var resp = await _httpService.Post<DtoSaveConfiguracionOficina, Response<OfiaConfiguracion>>(
                "api/Oficina/PostSaveConfiguracion", dto);

            return _validaServicio.ValidadionServicio(resp, onSuccess: data => Snapshot.Configuracion = data);
        }

        public async Task<SeverityMessage> PostSaveAgenteAsync(DtoSaveConfigAgente dto)
        {
            var resp = await _httpService.Post<DtoSaveConfigAgente, Response<OfiaAgenteEstado>>(
                "api/Oficina/PostSaveAgente", dto);

            return _validaServicio.ValidadionServicio(resp, onSuccess: _ => { });
        }

        public async Task<SeverityMessage> PostForzarPatrullaAsync(string codigoAgente = "")
        {
            var resp = await _httpService.Post<DtoForzarPatrulla, Response<OfiaOperacionResult>>(
                "api/Oficina/PostForzarPatrulla", new DtoForzarPatrulla { vchCodigoAgente = codigoAgente });

            return _validaServicio.ValidadionServicio(resp, onSuccess: _ => { });
        }

        public async Task<SeverityMessage> PostAsignarOrdenPatronAsync(DtoOrdenDirectaPatron dto)
        {
            var resp = await _httpService.Post<DtoOrdenDirectaPatron, Response<OfiaOperacionResult>>(
                "api/Oficina/PostAsignarOrdenPatron", dto);

            return _validaServicio.ValidadionServicio(resp, onSuccess: _ => { });
        }

        public async Task<SeverityMessage> PostGetPorTokenAsync(string tokenPlano)
        {
            var resp = await _httpService.Post<DtoGetPropuestaPorToken, Response<OfiaPropuesta>>(
                "api/Propuesta/PostGetPorToken", new DtoGetPropuestaPorToken { vchTokenPlano = tokenPlano });

            return _validaServicio.ValidadionServicio(resp, onSuccess: data => PropuestaToken = data);
        }

        public async Task<SeverityMessage> PostSaveDecisionPatronAsync(DtoSaveDecisionPatron dto)
        {
            var resp = await _httpService.Post<DtoSaveDecisionPatron, Response<OfiaPropuesta>>(
                "api/Propuesta/PostSaveDecisionPatron", dto);

            return _validaServicio.ValidadionServicio(resp, onSuccess: data => PropuestaToken = data);
        }

        public async Task<List<OfiaPropuestaPlanVersion>> PostGetVersionesPlanAsync(int iIdPropuesta)
        {
            var lista = new List<OfiaPropuestaPlanVersion>();
            var resp = await _httpService.Post<DtoGetVersionesPlan, Response<List<OfiaPropuestaPlanVersion>>>(
                "api/Propuesta/PostGetVersionesPlan", new DtoGetVersionesPlan { iIdPropuesta = iIdPropuesta });

            _validaServicio.ValidadionServicio(resp, onSuccess: data => lista = data ?? new List<OfiaPropuestaPlanVersion>());
            return lista;
        }

        public async Task<SeverityMessage> PostSolicitarIteracionPlanAsync(DtoSolicitarIteracionPlan dto)
        {
            var resp = await _httpService.Post<DtoSolicitarIteracionPlan, Response<OfiaOperacionResult>>(
                "api/Propuesta/PostSolicitarIteracionPlan", dto);

            return _validaServicio.ValidadionServicio(resp, onSuccess: _ => { });
        }

        public async Task<SeverityMessage> PostActivarVersionPlanAsync(DtoActivarVersionPlan dto)
        {
            var resp = await _httpService.Post<DtoActivarVersionPlan, Response<OfiaOperacionResult>>(
                "api/Propuesta/PostActivarVersionPlan", dto);

            return _validaServicio.ValidadionServicio(resp, onSuccess: _ => { });
        }

        public async Task<SeverityMessage> PostResolverPruebasPatronAsync(DtoResolverPruebasPatron dto)
        {
            var resp = await _httpService.Post<DtoResolverPruebasPatron, Response<OfiaOperacionResult>>(
                "api/Propuesta/PostResolverPruebasPatron", dto);

            return _validaServicio.ValidadionServicio(resp, onSuccess: _ => { });
        }

        public async Task<SeverityMessage> PostPreguntarAgentePropuestaAsync(DtoPreguntarAgentePropuesta dto)
        {
            var resp = await _httpService.Post<DtoPreguntarAgentePropuesta, Response<OfiaOperacionResult>>(
                "api/Propuesta/PostPreguntarAgentePropuesta", dto);

            return _validaServicio.ValidadionServicio(resp, onSuccess: _ => { });
        }
    }
}
