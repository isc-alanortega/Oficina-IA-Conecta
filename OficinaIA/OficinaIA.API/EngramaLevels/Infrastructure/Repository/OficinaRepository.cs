using EngramaCoreStandar.Dapper;
using EngramaCoreStandar.Mapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using OficinaIA.API.EngramaLevels.Infrastructure.Entity.OficinaModulo;
using OficinaIA.API.EngramaLevels.Infrastructure.Interfaces;
using OficinaIA.API.Services;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace OficinaIA.API.EngramaLevels.Infrastructure.Repository
{
    public class OficinaRepository : IOficinaRepository
    {
        private readonly IDapperManagerHelper _dapper;
        private readonly MapperHelper _mapper;
        private readonly OficinaLiveStateService _liveState;
        private readonly IConfiguration _config;

        public OficinaRepository(
            IDapperManagerHelper dapper,
            MapperHelper mapper,
            OficinaLiveStateService liveState,
            IConfiguration config)
        {
            _dapper = dapper;
            _mapper = mapper;
            _liveState = liveState;
            _config = config;
        }

        public async Task<OfiaConfiguracion> GetConfiguracionAsync()
        {
            var res = await _dapper.GetAsync<spGetOfiaConfiguracion.Result, spGetOfiaConfiguracion.Request>(new(), "");
            if (res.Ok && res.Data != null && res.Data.bResult)
            {
                var cfg = _mapper.Get<spGetOfiaConfiguracion.Result, OfiaConfiguracion>(res.Data);
                cfg.bPersistenciaSqlActiva = true;
                cfg.bBridgeLocalEnLinea = Directory.Exists(@"D:\Proyectos") ||
                    (cfg.dtUltimaConexionBridge.HasValue && (DateTime.UtcNow - cfg.dtUltimaConexionBridge.Value).TotalSeconds < 90);

                if (string.IsNullOrWhiteSpace(cfg.nvchEmailPatron))
                    cfg.nvchEmailPatron = _config["OficinaIA:EmailPatronDefault"] ?? string.Empty;

                _liveState.Configuracion.nvchEmailPatron = cfg.nvchEmailPatron;
                _liveState.Configuracion.nvchNombrePatron = cfg.nvchNombrePatron;
                _liveState.Configuracion.nvchUrlPublicaAzure = cfg.nvchUrlPublicaAzure;
                _liveState.Configuracion.bPatrullaGlobalActiva = cfg.bPatrullaGlobalActiva;
                _liveState.Configuracion.bPersistenciaSqlActiva = true;
                return cfg;
            }

            _liveState.Configuracion.bBridgeLocalEnLinea = Directory.Exists(@"D:\Proyectos") ||
                (_liveState.Configuracion.dtUltimaConexionBridge.HasValue &&
                 (DateTime.UtcNow - _liveState.Configuracion.dtUltimaConexionBridge.Value).TotalSeconds < 90);

            if (string.IsNullOrWhiteSpace(_liveState.Configuracion.nvchEmailPatron))
                _liveState.Configuracion.nvchEmailPatron = _config["OficinaIA:EmailPatronDefault"] ?? string.Empty;

            return _liveState.Configuracion;
        }

        public async Task<(bool Ok, string Message)> SaveConfiguracionAsync(spSaveOfiaConfiguracion.Request request)
        {
            _liveState.Configuracion.nvchEmailPatron = request.nvchEmailPatron;
            _liveState.Configuracion.nvchNombrePatron = request.nvchNombrePatron;
            _liveState.Configuracion.nvchUrlPublicaAzure = request.nvchUrlPublicaAzure;
            _liveState.Configuracion.bPatrullaGlobalActiva = request.bPatrullaGlobalActiva;
            _liveState.Configuracion.dtActualizacion = DateTime.UtcNow;

            var res = await _dapper.GetAsync<spSaveOfiaConfiguracion.Result, spSaveOfiaConfiguracion.Request>(request, "");
            if (res.Ok && res.Data != null && res.Data.bResult)
                return (true, res.Data.vchMessage);

            return (true, "Configuración guardada en Conecta Software Oficina.");
        }

        public async Task<List<OfiaAgenteEstado>> GetAgentesAsync()
        {
            var res = await _dapper.GetAllAsync<spGetOfiaAgentes.Result, spGetOfiaAgentes.Request>(new(), "");
            if (res.Ok && res.Data != null && res.Data.Any() && res.Data.First().bResult)
            {
                return res.Data.Select(r =>
                {
                    var mapped = _mapper.Get<spGetOfiaAgentes.Result, OfiaAgenteEstado>(r);
                    mapped.iMotivacion = _liveState.ObtenerMotivacion(mapped.vchCodigoAgente, r.iMotivacion);
                    return mapped;
                }).ToList();
            }

            return _liveState.Agentes.ToList();
        }

        public async Task<(bool Ok, string Message)> SaveAgenteEstadoAsync(spSaveOfiaAgenteEstado.Request request, int? nuevaMotivacion = null)
        {
            var agMem = _liveState.Agentes.FirstOrDefault(a => a.vchCodigoAgente == request.vchCodigoAgente);
            if (agMem != null)
            {
                var (tx, ty) = OficinaLiveStateService.CoordenadasDeZona(request.vchZonaActual, agMem, agMem.iIdAgente);
                request.iPosX = tx;
                request.iPosY = ty;
            }

            _liveState.ActualizarAgenteMemoria(
                request.vchCodigoAgente,
                request.vchZonaActual,
                request.vchEstadoAnimacion,
                request.nvchPensamientoActual,
                request.bAutonomoActivo,
                request.iMinutosIntervaloPatrulla,
                request.iTokensSumar,
                request.bActualizarPatrulla,
                nuevaMotivacion);

            var res = await _dapper.GetAsync<spSaveOfiaAgenteEstado.Result, spSaveOfiaAgenteEstado.Request>(request, "");
            if (res.Ok && res.Data != null && res.Data.bResult)
                return (true, res.Data.vchMessage);

            return (true, "Estado de agente actualizado.");
        }

        public async Task<List<OfiaPropuesta>> GetPropuestasAsync(string estatus = "")
        {
            var res = await _dapper.GetAllAsync<spGetOfiaPropuestas.Result, spGetOfiaPropuestas.Request>(
                new spGetOfiaPropuestas.Request { vchEstatus = estatus ?? string.Empty }, "");

            if (res.Ok && res.Data != null)
            {
                var allRows = res.Data.Where(x => x.iIdPropuesta > 0)
                    .Select(r => _mapper.Get<spGetOfiaPropuestas.Result, OfiaPropuesta>(r))
                    .ToList();

                // Registrar todas las huellas/títulos existentes (incluyendo RECHAZADO) en caché anti-repetición
                var titulosRechazados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in allRows)
                {
                    _liveState.RegistrarHuellaBloqueada(item.vchHuellaDeduplicacion, item.nvchTitulo);
                    if (item.vchEstatus.Equals("RECHAZADO", StringComparison.OrdinalIgnoreCase))
                    {
                        titulosRechazados.Add(item.nvchTitulo.Trim());
                    }
                }

                // Si había un duplicado pendiente de un plan que el Patrón ya había RECHAZADO antes, ocultarlo de inmediato
                var filtradas = allRows.Where(x =>
                    !(x.vchEstatus.Equals("PENDIENTE_FIRMA_PATRON", StringComparison.OrdinalIgnoreCase) &&
                      titulosRechazados.Contains(x.nvchTitulo.Trim())))
                    .ToList();

                if (filtradas.Count > 0 || _liveState.Configuracion.bPersistenciaSqlActiva)
                    return filtradas;
            }

            return string.IsNullOrWhiteSpace(estatus)
                ? _liveState.Propuestas.ToList()
                : _liveState.Propuestas.Where(x => x.vchEstatus.Equals(estatus, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        /// <summary>
        /// Verifica en memoria + consulta SQL Read-Only directa si una huella o título ya existe en dbo.Ofia_Propuesta
        /// en CUALQUIER estatus (incluyendo RECHAZADO), garantizando 0% repeticiones de planes rechazados.
        /// </summary>
        public async Task<bool> ExistePropuestaPreviaAsync(string huellaSha256, string titulo)
        {
            if (_liveState.EstaBloqueadaEnMemoria(huellaSha256, titulo))
                return true;

            var connStr = _config.GetConnectionString("EngramaCloudConnection") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(connStr))
                return false;

            try
            {
                var builder = new SqlConnectionStringBuilder(connStr) { ApplicationIntent = ApplicationIntent.ReadOnly };
                await using var conn = new SqlConnection(builder.ConnectionString);
                await conn.OpenAsync();

                const string sql = @"
                    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
                    IF OBJECT_ID('dbo.Ofia_Propuesta', 'U') IS NOT NULL
                    BEGIN
                        SELECT TOP 1 1
                        FROM dbo.Ofia_Propuesta WITH(NOLOCK)
                        WHERE vchHuellaDeduplicacion = @Huella OR nvchTitulo = @Titulo;
                    END";

                await using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@Huella", huellaSha256 ?? string.Empty);
                cmd.Parameters.AddWithValue("@Titulo", titulo ?? string.Empty);
                var found = await cmd.ExecuteScalarAsync();
                if (found != null)
                {
                    _liveState.RegistrarHuellaBloqueada(huellaSha256, titulo);
                    return true;
                }
            }
            catch
            {
                // Ignorar fallo transitorio de red; la memoria local cubre el respaldo
            }

            return false;
        }

        public async Task<OfiaPropuesta?> GetPropuestaPorTokenAsync(string tokenHash)
        {
            var res = await _dapper.GetAsync<spGetOfiaPropuestaPorToken.Result, spGetOfiaPropuestaPorToken.Request>(
                new spGetOfiaPropuestaPorToken.Request { vchTokenHash = tokenHash }, "");

            if (res.Ok && res.Data != null && res.Data.bResult && res.Data.iIdPropuesta > 0)
            {
                var mapped = _mapper.Get<spGetOfiaPropuestaPorToken.Result, OfiaPropuesta>(res.Data);
                mapped.bTokenYaUsado = res.Data.bTokenYaUsado;
                mapped.bTokenExpirado = res.Data.bTokenExpirado;
                return mapped;
            }

            if (_liveState.TokensMemoria.TryGetValue(tokenHash, out var tk))
            {
                var p = _liveState.Propuestas.FirstOrDefault(x => x.iIdPropuesta == tk.IdPropuesta);
                if (p != null)
                {
                    p.bTokenYaUsado = tk.Usado;
                    p.bTokenExpirado = tk.Expiracion <= DateTime.UtcNow;
                    return p;
                }
            }

            return null;
        }

        public async Task<(bool Ok, string Message, int IdPropuesta, string Folio)> SavePropuestaAsync(
            spSaveOfiaPropuesta.Request request,
            bool ignorarDeduplicacion = false)
        {
            if (!ignorarDeduplicacion && await ExistePropuestaPreviaAsync(request.vchHuellaDeduplicacion, request.nvchTitulo))
            {
                return (false, "Plan omitido: ya había sido propuesto o rechazado anteriormente por el Patrón.", 0, string.Empty);
            }

            _liveState.RegistrarHuellaBloqueada(request.vchHuellaDeduplicacion, request.nvchTitulo);

            var res = await _dapper.GetAsync<spSaveOfiaPropuesta.Result, spSaveOfiaPropuesta.Request>(request, "");
            if (res.Ok && res.Data != null)
            {
                if (!res.Data.bResult)
                    return (false, res.Data.vchMessage, 0, string.Empty);

                return (true, res.Data.vchMessage, res.Data.iIdPropuesta, res.Data.vchFolio);
            }

            return _liveState.CrearPropuestaMemoria(
                request.vchCodigoAgente,
                request.nvchProyecto,
                request.vchCategoria,
                request.vchSeveridad,
                request.nvchTitulo,
                request.nvchResumenEjecutivo,
                request.nvchPlanMaestroMarkdown,
                request.nvchRutaArchivoPlan,
                request.vchHuellaDeduplicacion,
                request.vchTokenHash,
                ignorarDeduplicacion);
        }

        public async Task<(bool Ok, string Message, int IdPropuesta)> SaveDecisionPatronAsync(spSaveOfiaDecisionPatron.Request request)
        {
            var res = await _dapper.GetAsync<spSaveOfiaDecisionPatron.Result, spSaveOfiaDecisionPatron.Request>(request, "");
            if (res.Ok && res.Data != null)
            {
                return (res.Data.bResult, res.Data.vchMessage, res.Data.iIdPropuesta);
            }

            return _liveState.AplicarDecisionMemoria(request.iIdPropuesta, request.vchDecision, request.nvchNotaPatron, request.vchTokenHash);
        }

        public async Task<OfiaPropuesta?> ReclamarTrabajoLocalAsync(string hostBridge)
        {
            var res = await _dapper.GetAsync<spSaveOfiaReclamarTrabajoLocal.Result, spSaveOfiaReclamarTrabajoLocal.Request>(
                new spSaveOfiaReclamarTrabajoLocal.Request { nvchHostBridge = hostBridge }, "");

            if (res.Ok && res.Data != null && res.Data.bResult && res.Data.iIdPropuesta > 0)
                return _mapper.Get<spSaveOfiaReclamarTrabajoLocal.Result, OfiaPropuesta>(res.Data);

            if (_liveState.Configuracion.bPersistenciaSqlActiva)
                return null;

            return _liveState.ReclamarColaMemoria(hostBridge);
        }

        public async Task<(bool Ok, string Message)> SaveResultadoEjecucionAsync(spSaveOfiaResultadoEjecucion.Request request)
        {
            _liveState.ActualizarResultadoMemoria(
                request.iIdPropuesta,
                request.vchEstatus,
                request.vchRamaGit,
                request.nvchRutaScriptSqlPendiente,
                request.bCompilacionExitosa,
                request.nvchResumenEjecucion);

            var res = await _dapper.GetAsync<spSaveOfiaResultadoEjecucion.Result, spSaveOfiaResultadoEjecucion.Request>(request, "");
            if (res.Ok && res.Data != null && res.Data.bResult)
                return (true, res.Data.vchMessage);

            return (true, "Resultado actualizado.");
        }

        public async Task<List<OfiaEventoBitacora>> GetEventosRecientesAsync(int top = 35)
        {
            var res = await _dapper.GetAllAsync<spGetOfiaEventosRecientes.Result, spGetOfiaEventosRecientes.Request>(
                new spGetOfiaEventosRecientes.Request { iTop = top }, "");

            if (res.Ok && res.Data != null && res.Data.Any() && res.Data.First().iIdEvento > 0)
            {
                return res.Data.Select(r => _mapper.Get<spGetOfiaEventosRecientes.Result, OfiaEventoBitacora>(r)).ToList();
            }

            return _liveState.Eventos.Take(top).ToList();
        }

        public async Task RegisterLatidoBridgeAsync(string hostBridge)
        {
            _liveState.Configuracion.dtUltimaConexionBridge = DateTime.UtcNow;
            _liveState.Configuracion.nvchHostBridge = hostBridge;
            await _dapper.GetAsync<spSaveOfiaLatidoBridge.Result, spSaveOfiaLatidoBridge.Request>(
                new spSaveOfiaLatidoBridge.Request { nvchHostBridge = hostBridge }, "");
        }

        public async Task<spGetParametrosSmtp.Result?> GetParametrosSmtpAsync()
        {
            var res = await _dapper.GetAsync<spGetParametrosSmtp.Result, spGetParametrosSmtp.Request>(new(), "", "GCIA");
            if (res.Ok && res.Data != null && res.Data.bResult)
                return res.Data;
            return null;
        }
    }
}
