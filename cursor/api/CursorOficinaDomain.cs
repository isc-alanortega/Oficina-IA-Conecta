using EngramaCoreStandar.Results;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using OficinaIA.API.EngramaLevels.Domain.Interfaces;
using OficinaIA.API.EngramaLevels.Infrastructure.Entity.OficinaModulo;
using OficinaIA.API.EngramaLevels.Infrastructure.Interfaces;
using OficinaIA.API.Hubs;
using OficinaIA.API.Services;
using OficinaIA.Share.DtoModels.OficinaModulo;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace OficinaIA.API.EngramaLevels.Domain.Core
{
    public class CursorOficinaDomain : IOficinaDomain
    {
        private readonly IOficinaRepository _repo;
        private readonly IHubContext<OficinaHub> _hub;
        private readonly AutonomousPatrolTrigger _patrolTrigger;
        private readonly BossSmtpNotificationService _emailService;
        private readonly OfiaCampusStore _campus;
        private readonly IConfiguration _config;

        public CursorOficinaDomain(
            IOficinaRepository repo,
            IHubContext<OficinaHub> hub,
            AutonomousPatrolTrigger patrolTrigger,
            BossSmtpNotificationService emailService,
            OfiaCampusStore campus,
            IConfiguration config)
        {
            _repo = repo;
            _hub = hub;
            _patrolTrigger = patrolTrigger;
            _emailService = emailService;
            _campus = campus;
            _config = config;
        }

        public async Task<Response<OfiaSnapshotOficina>> GetSnapshotOficinaAsync(DtoGetEstadoOficina dto)
        {
            try
            {
                var id = dto?.iIdOficina ?? 0;
                var campus = dto?.bCampus ?? false;
                if (id <= 0) campus = true;
                var snap = _campus.Build(id, campus, dto?.iTopEventos > 0 ? dto.iTopEventos : 35);
                return new Response<OfiaSnapshotOficina> { IsSuccess = true, Data = snap, Message = "OK" };
            }
            catch (Exception ex)
            {
                return Response<OfiaSnapshotOficina>.BadResult(ex.Message, new OfiaSnapshotOficina());
            }
        }

        public async Task<Response<OfiaConfiguracion>> SaveConfiguracionAsync(DtoSaveConfiguracionOficina dto)
        {
            try
            {
                var req = new spSaveOfiaConfiguracion.Request
                {
                    nvchEmailPatron = dto.nvchEmailPatron?.Trim() ?? string.Empty,
                    nvchNombrePatron = string.IsNullOrWhiteSpace(dto.nvchNombrePatron) ? "Alan (El Patrón)" : dto.nvchNombrePatron.Trim(),
                    nvchUrlPublicaAzure = string.IsNullOrWhiteSpace(dto.nvchUrlPublicaAzure) ? "http://localhost:5180" : dto.nvchUrlPublicaAzure.Trim(),
                    bPatrullaGlobalActiva = dto.bPatrullaGlobalActiva
                };

                var (ok, msg) = await _repo.SaveConfiguracionAsync(req);
                if (!dto.bPatrullaGlobalActiva)
                {
                    var agentes = await _repo.GetAgentesAsync();
                    foreach (var ag in agentes)
                    {
                        await _repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                        {
                            vchCodigoAgente = ag.vchCodigoAgente,
                            vchZonaActual = "SALA_VIDEOJUEGOS",
                            vchEstadoAnimacion = "PLAYING_GAMES",
                            nvchPensamientoActual = "En descanso programado dentro de la sala recreativa."
                        }, 100);
                    }
                }

                await EmitirSnapshotTiempoRealAsync();
                var cfg = await _repo.GetConfiguracionAsync();
                return new Response<OfiaConfiguracion> { IsSuccess = ok, Data = cfg, Message = msg };
            }
            catch (Exception ex)
            {
                return Response<OfiaConfiguracion>.BadResult(ex.Message, new OfiaConfiguracion());
            }
        }

        public async Task<Response<OfiaAgenteEstado>> SaveConfigAgenteAsync(DtoSaveConfigAgente dto)
        {
            try
            {
                var zona = dto.bAutonomoActivo ? "CUBICULO" : "SALA_VIDEOJUEGOS";
                var anim = dto.bAutonomoActivo ? "TYPING" : "PLAYING_GAMES";
                var texto = dto.bAutonomoActivo
                    ? $"Patrullaje autónomo activo (cada {dto.iMinutosIntervaloPatrulla} min)."
                    : "En pausa operativa dentro de la sala recreativa.";

                await _repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = dto.vchCodigoAgente,
                    vchZonaActual = zona,
                    vchEstadoAnimacion = anim,
                    nvchPensamientoActual = texto,
                    bAutonomoActivo = dto.bAutonomoActivo,
                    iMinutosIntervaloPatrulla = Math.Max(5, dto.iMinutosIntervaloPatrulla)
                }, dto.bAutonomoActivo ? null : 100);

                await EmitirSnapshotTiempoRealAsync();
                var ag = (await _repo.GetAgentesAsync()).FirstOrDefault(x => x.vchCodigoAgente == dto.vchCodigoAgente) ?? new OfiaAgenteEstado();
                return new Response<OfiaAgenteEstado> { IsSuccess = true, Data = ag, Message = "Configuración del agente actualizada." };
            }
            catch (Exception ex)
            {
                return Response<OfiaAgenteEstado>.BadResult(ex.Message, new OfiaAgenteEstado());
            }
        }

        public async Task<Response<OfiaOperacionResult>> ForzarPatrullaAsync(DtoForzarPatrulla dto)
        {
            var local = OfiaPcLocal.Id(_config);
            _campus.MarcarSinHallazgo(dto?.iIdOficina > 0 ? dto.iIdOficina : local);
            await EmitirSnapshotTiempoRealAsync();
            return new Response<OfiaOperacionResult>
            {
                IsSuccess = true,
                Data = new OfiaOperacionResult { bExito = true, vchEstado = "SIN_HALLAZGO" },
                Message = "Sin hallazgo nuevo. No se inventó trabajo."
            };
        }

        public async Task<Response<OfiaOperacionResult>> AsignarOrdenDirectaPatronAsync(DtoOrdenDirectaPatron dto)
        {
            var tieneAdjuntos = dto?.Adjuntos != null && dto.Adjuntos.Count > 0;
            if (string.IsNullOrWhiteSpace(dto?.nvchInstruccion) && !tieneAdjuntos)
                return Response<OfiaOperacionResult>.BadResult("Escribe qué tarea quieres asignarle al agente o pega una captura (Ctrl+V), Patrón.", new OfiaOperacionResult { bExito = false });

            var instruccionTexto = string.IsNullOrWhiteSpace(dto!.nvchInstruccion)
                ? "Analiza las capturas de pantalla adjuntas y diseña/implementa la solución requerida."
                : dto.nvchInstruccion.Trim();

            var local = OfiaPcLocal.Id(_config);
            var codigo = string.IsNullOrWhiteSpace(dto.vchCodigoAgente) ? "agente-conectanegocios" : dto.vchCodigoAgente.Trim();
            var oficina = dto.iIdOficina > 0 ? dto.iIdOficina : local;
            var titulo = string.IsNullOrWhiteSpace(dto.nvchTituloCorto) ? instruccionTexto : dto.nvchTituloCorto.Trim();
            if (titulo.Length > 72) titulo = titulo[..72];
            var destino = dto.iIdOficinaDestino > 0 ? dto.iIdOficinaDestino : oficina;
            var (prop, esNueva) = _campus.CrearOrdenEnSala(oficina, codigo, titulo, instruccionTexto, dto.vchModalidad ?? "PLAN_MAESTRO", destino);
            if (esNueva)
            {
                try
                {
                    await _campus.PersistirPropuestaNuevaAsync(prop);
                    await _campus.GuardarAdjuntosOrdenNuevaAsync(prop, dto.Adjuntos);
                    await _campus.MoverAgenteAsync(oficina, prop.vchCodigoAgente, "SALA_JUNTAS", "MEETING", "En la sala de juntas, armando el plan maestro con el estratega.");
                    await _campus.MoverAgenteAsync(oficina, "agente-estratega-ia", "SALA_JUNTAS", "MEETING", "Mejorando la idea del patrón antes de llevarla a su oficina.");
                }
                catch
                {
                }
            }
            await EmitirSnapshotTiempoRealAsync();

            return new Response<OfiaOperacionResult>
            {
                IsSuccess = true,
                Data = new OfiaOperacionResult { bExito = true, vchEstado = "PLANEANDO" },
                Message = $"Orden {prop.vchFolio} en la Sala de Juntas. El agente y el estratega arman el plan maestro antes de llevarlo a la oficina."
            };
        }

        public async Task<Response<List<OfiaPropuesta>>> GetPropuestasAsync(DtoGetPropuestas dto)
        {
            var list = await _repo.GetPropuestasAsync(dto?.vchEstatus ?? string.Empty);
            return new Response<List<OfiaPropuesta>> { IsSuccess = true, Data = list, Message = "OK" };
        }

        public async Task<Response<OfiaPropuesta>> GetPropuestaPorTokenAsync(DtoGetPropuestaPorToken dto)
        {
            if (string.IsNullOrWhiteSpace(dto?.vchTokenPlano))
                return Response<OfiaPropuesta>.BadResult("Token vacío.", new OfiaPropuesta());

            var hash = ComputeSha256(dto.vchTokenPlano.Trim());
            var prop = await _campus.BuscarPorTokenAsync(hash);
            if (prop == null)
                return Response<OfiaPropuesta>.BadResult("No se encontró ninguna propuesta asociada a este enlace.", new OfiaPropuesta());

            return new Response<OfiaPropuesta> { IsSuccess = true, Data = prop, Message = "OK" };
        }

        public async Task<Response<OfiaPropuesta>> SaveDecisionPatronAsync(DtoSaveDecisionPatron dto)
        {
            try
            {
                var decision = NormalizarDecision(dto.vchDecision);
                var ok = await _campus.DecidirPersistiendoAsync(dto.iIdPropuesta, decision, dto.nvchNotaPatron ?? string.Empty, dto.vchTokenPlano);
                if (!ok)
                    return Response<OfiaPropuesta>.BadResult("El enlace ya se usó, expiró o la propuesta ya no está pendiente.", new OfiaPropuesta());
                await EmitirSnapshotTiempoRealAsync();
                return new Response<OfiaPropuesta> { IsSuccess = true, Data = new OfiaPropuesta { iIdPropuesta = dto.iIdPropuesta, vchEstatus = decision }, Message = "Decisión guardada en OFIA." };
            }
            catch (Exception ex)
            {
                return Response<OfiaPropuesta>.BadResult(ex.Message, new OfiaPropuesta());
            }
        }

        public async Task<Response<List<OfiaPropuestaPlanVersion>>> GetVersionesPlanAsync(DtoGetVersionesPlan dto)
        {
            try
            {
                var list = await _campus.ObtenerVersionesPlanAsync(dto?.iIdPropuesta ?? 0);
                return new Response<List<OfiaPropuestaPlanVersion>> { IsSuccess = true, Data = list, Message = "OK" };
            }
            catch (Exception ex)
            {
                return Response<List<OfiaPropuestaPlanVersion>>.BadResult(ex.Message, new List<OfiaPropuestaPlanVersion>());
            }
        }

        public async Task<Response<OfiaOperacionResult>> SolicitarIteracionPlanAsync(DtoSolicitarIteracionPlan dto)
        {
            try
            {
                if (dto == null || dto.iIdPropuesta <= 0)
                    return Response<OfiaOperacionResult>.BadResult("Solicitud inválida.", new OfiaOperacionResult { bExito = false });

                var local = OfiaPcLocal.Id(_config);
                var oficinaSol = dto.iIdOficinaSolicitante is 1 or 2 ? dto.iIdOficinaSolicitante : local;
                var res = await _campus.SolicitarIteracionPlanAsync(
                    dto.iIdPropuesta, dto.iVersionBase, oficinaSol, dto.nvchInstruccionCambio ?? string.Empty, dto.vchTokenPlano, dto.Adjuntos);

                if (!res.Ok)
                    return Response<OfiaOperacionResult>.BadResult(res.Mensaje, new OfiaOperacionResult { bExito = false });

                await EmitirSnapshotTiempoRealAsync();
                return new Response<OfiaOperacionResult>
                {
                    IsSuccess = true,
                    Data = new OfiaOperacionResult { bExito = true, vchEstado = $"PLANEANDO_V{res.VersionDestino}" },
                    Message = res.Mensaje
                };
            }
            catch (Exception ex)
            {
                return Response<OfiaOperacionResult>.BadResult(ex.Message, new OfiaOperacionResult { bExito = false });
            }
        }

        public async Task<Response<OfiaOperacionResult>> ActivarVersionPlanAsync(DtoActivarVersionPlan dto)
        {
            try
            {
                if (dto == null || dto.iIdPropuesta <= 0 || dto.iNumeroVersion <= 0)
                    return Response<OfiaOperacionResult>.BadResult("Parámetros de versión inválidos.", new OfiaOperacionResult { bExito = false });

                var res = await _campus.ActivarVersionPlanAsync(dto.iIdPropuesta, dto.iNumeroVersion, dto.vchTokenPlano);
                if (!res.Ok)
                    return Response<OfiaOperacionResult>.BadResult(res.Mensaje, new OfiaOperacionResult { bExito = false });

                await EmitirSnapshotTiempoRealAsync();
                return new Response<OfiaOperacionResult>
                {
                    IsSuccess = true,
                    Data = new OfiaOperacionResult { bExito = true, vchEstado = $"ACTIVA_V{dto.iNumeroVersion}" },
                    Message = res.Mensaje
                };
            }
            catch (Exception ex)
            {
                return Response<OfiaOperacionResult>.BadResult(ex.Message, new OfiaOperacionResult { bExito = false });
            }
        }

        public async Task<Response<OfiaOperacionResult>> ResolverPruebasPatronAsync(DtoResolverPruebasPatron dto)
        {
            try
            {
                if (dto == null || dto.iIdPropuesta <= 0)
                    return Response<OfiaOperacionResult>.BadResult("Solicitud inválida.", new OfiaOperacionResult { bExito = false });

                var res = await _campus.ResolverPruebasPatronAsync(
                    dto.iIdPropuesta,
                    dto.bAprobarCierre,
                    dto.vchTipoIncidencia ?? "PRUEBAS",
                    dto.nvchDetalleIncidencia ?? string.Empty,
                    dto.vchTokenPlano,
                    dto.Adjuntos);

                if (!res.Ok)
                    return Response<OfiaOperacionResult>.BadResult(res.Mensaje, new OfiaOperacionResult { bExito = false });

                await EmitirSnapshotTiempoRealAsync();
                return new Response<OfiaOperacionResult>
                {
                    IsSuccess = true,
                    Data = new OfiaOperacionResult { bExito = true, vchEstado = res.NuevoEstatus },
                    Message = res.Mensaje
                };
            }
            catch (Exception ex)
            {
                return Response<OfiaOperacionResult>.BadResult(ex.Message, new OfiaOperacionResult { bExito = false });
            }
        }

        public async Task<Response<OfiaOperacionResult>> PreguntarAgentePropuestaAsync(DtoPreguntarAgentePropuesta dto)
        {
            try
            {
                if (dto == null || dto.iIdPropuesta <= 0)
                    return Response<OfiaOperacionResult>.BadResult("Solicitud inválida.", new OfiaOperacionResult { bExito = false });

                var res = await _campus.PreguntarAgentePropuestaAsync(
                    dto.iIdPropuesta,
                    dto.iIdOficinaSolicitante > 0 ? dto.iIdOficinaSolicitante : OfiaPcLocal.Id(_config),
                    dto.vchCategoriaPregunta ?? "CONSULTA",
                    dto.nvchPregunta ?? string.Empty,
                    dto.vchTokenPlano,
                    dto.Adjuntos);

                if (!res.Ok)
                    return Response<OfiaOperacionResult>.BadResult(res.Mensaje, new OfiaOperacionResult { bExito = false });

                await EmitirSnapshotTiempoRealAsync();

                // Disparo reactivo inmediato (0 latencia extra respecto al ciclo de 4s)
                _ = OfiaConsultaAgenteService.ProcesarConsultasPendientesAsync(
                    _config, _campus, EmitirSnapshotTiempoRealAsync, System.Threading.CancellationToken.None);

                return new Response<OfiaOperacionResult>
                {
                    IsSuccess = true,
                    Data = new OfiaOperacionResult { bExito = true, vchEstado = "CONSULTA_EN_CURSO" },
                    Message = res.Mensaje
                };
            }
            catch (Exception ex)
            {
                return Response<OfiaOperacionResult>.BadResult(ex.Message, new OfiaOperacionResult { bExito = false });
            }
        }

        public Task<(byte[]? Bytes, string ContentType)> ObtenerArchivoAdjuntoAsync(string folio, string archivo) =>
            OfiaAdjuntoService.LeerArchivoParaHttpAsync(_config, OfiaPcLocal.Id(_config), folio, archivo);

        public async Task<Response<OfiaSesionIncubacion>> IniciarIncubacionAsync(DtoIniciarIncubacion dto)
        {
            try
            {
                var sesion = await OfiaIncubadoraService.IniciarSesionAsync(
                    _config,
                    dto?.iIdOficinaSolicitante > 0 ? dto.iIdOficinaSolicitante : OfiaPcLocal.Id(_config),
                    dto?.nvchIdeaInicial ?? string.Empty,
                    dto?.Adjuntos);
                await EmitirSnapshotTiempoRealAsync();
                return new Response<OfiaSesionIncubacion> { IsSuccess = true, Data = sesion, Message = "Sesión de incubación iniciada." };
            }
            catch (Exception ex)
            {
                return Response<OfiaSesionIncubacion>.BadResult(ex.Message, new OfiaSesionIncubacion());
            }
        }

        public async Task<Response<OfiaSesionIncubacion>> ResponderIncubacionAsync(DtoResponderIncubacion dto)
        {
            try
            {
                if (dto == null || dto.iIdSesion <= 0)
                    return Response<OfiaSesionIncubacion>.BadResult("Sesión inválida.", new OfiaSesionIncubacion());

                var res = await OfiaIncubadoraService.ResponderTurnoAsync(_config, dto.iIdSesion, dto.nvchRespuesta ?? string.Empty, dto.Adjuntos);
                if (!res.Ok || res.Sesion == null)
                    return Response<OfiaSesionIncubacion>.BadResult(res.Mensaje, res.Sesion ?? new OfiaSesionIncubacion());

                await EmitirSnapshotTiempoRealAsync();
                return new Response<OfiaSesionIncubacion> { IsSuccess = true, Data = res.Sesion, Message = res.Mensaje };
            }
            catch (Exception ex)
            {
                return Response<OfiaSesionIncubacion>.BadResult(ex.Message, new OfiaSesionIncubacion());
            }
        }

        public async Task<Response<OfiaSesionIncubacion>> ActualizarActaIncubacionAsync(DtoActualizarActaIncubacion dto)
        {
            try
            {
                if (dto == null || dto.iIdSesion <= 0 || dto.Acta == null)
                    return Response<OfiaSesionIncubacion>.BadResult("Datos del Acta inválidos.", new OfiaSesionIncubacion());

                var res = await OfiaIncubadoraService.ActualizarActaManualAsync(_config, dto.iIdSesion, dto.Acta);
                if (!res.Ok || res.Sesion == null)
                    return Response<OfiaSesionIncubacion>.BadResult(res.Mensaje, new OfiaSesionIncubacion());

                await EmitirSnapshotTiempoRealAsync();
                return new Response<OfiaSesionIncubacion> { IsSuccess = true, Data = res.Sesion, Message = res.Mensaje };
            }
            catch (Exception ex)
            {
                return Response<OfiaSesionIncubacion>.BadResult(ex.Message, new OfiaSesionIncubacion());
            }
        }

        public async Task<Response<OfiaDepartamentoProyecto>> FundarProyectoIncubadoAsync(DtoFundarProyectoIncubado dto)
        {
            try
            {
                if (dto == null || dto.iIdSesion <= 0)
                    return Response<OfiaDepartamentoProyecto>.BadResult("Sesión de incubación inválida.", new OfiaDepartamentoProyecto());

                var res = await OfiaIncubadoraService.FundarDepartamentoAsync(_config, dto.iIdSesion, dto.ActaFinalOverride);
                if (!res.Ok || res.Departamento == null)
                    return Response<OfiaDepartamentoProyecto>.BadResult(res.Mensaje, new OfiaDepartamentoProyecto());

                _campus.InyectarAgentesDepartamento(res.NuevosAgentes);
                await _campus.RefrescarSiCambioAsync();
                await EmitirSnapshotTiempoRealAsync();

                return new Response<OfiaDepartamentoProyecto>
                {
                    IsSuccess = true,
                    Data = res.Departamento,
                    Message = res.Mensaje
                };
            }
            catch (Exception ex)
            {
                return Response<OfiaDepartamentoProyecto>.BadResult(ex.Message, new OfiaDepartamentoProyecto());
            }
        }

        public async Task<Response<OfiaPropuesta>> ReclamarTrabajoBridgeAsync(DtoBridgeLatido dto)
        {
            var oficinaReclamo = dto?.iIdOficina > 0 ? dto.iIdOficina : 2;
            if (!_campus.LlaveValida(oficinaReclamo, dto?.vchBridgeSecret))
                return Response<OfiaPropuesta>.BadResult("Llave de otra oficina o inválida.", new OfiaPropuesta());

            OfiaPropuesta? claim;
            if (_campus.SqlActivo)
            {
                var id = _campus.PeekReclamo(oficinaReclamo);
                if (id <= 0 || !await _campus.TryReclamarSqlAsync(oficinaReclamo, id))
                    return new Response<OfiaPropuesta> { IsSuccess = false, Data = new OfiaPropuesta(), Message = "Sin tareas de esta oficina." };
                claim = _campus.Reclamar(oficinaReclamo) ?? _campus.PropuestaPorId(id);
            }
            else
            {
                claim = _campus.Reclamar(oficinaReclamo);
            }
            if (claim == null)
                return new Response<OfiaPropuesta> { IsSuccess = false, Data = new OfiaPropuesta(), Message = "Sin tareas de esta oficina." };
            await EmitirSnapshotTiempoRealAsync();
            return new Response<OfiaPropuesta> { IsSuccess = true, Data = claim, Message = "Trabajo de esta oficina." };
        }

        public async Task<Response<OfiaOperacionResult>> ReportarResultadoBridgeAsync(DtoBridgeReporteEjecucion dto)
        {
            var oficina = dto?.iIdOficina > 0 ? dto.iIdOficina : 2;
            if (!_campus.LlaveValida(oficina, dto?.vchBridgeSecret))
                return Response<OfiaOperacionResult>.BadResult("Llave de otra oficina o inválida.", new OfiaOperacionResult { bExito = false });

            _campus.Reportar(oficina, dto!.iIdPropuesta, dto.vchEstatus, dto.vchRamaGit, dto.nvchRutaWorktree, dto.nvchRutaScriptSqlPendiente, dto.bCompilacionExitosa, dto.nvchResumenEjecucion);
            try
            {
                await _campus.ReportarSqlAsync(oficina, dto.iIdPropuesta, dto.vchEstatus, dto.vchRamaGit, dto.nvchRutaWorktree, dto.nvchRutaScriptSqlPendiente, dto.bCompilacionExitosa, dto.nvchResumenEjecucion);
            }
            catch
            {
            }
            if (!string.IsNullOrWhiteSpace(dto.vchCodigoAgente))
                _campus.Latido(oficina, "", new[] { new OfiaAgenteEstado { vchCodigoAgente = dto.vchCodigoAgente, vchZonaActual = dto.vchZonaActual, vchEstadoAnimacion = dto.vchEstadoAnimacion, nvchPensamientoActual = dto.nvchPensamientoActual } });

            await EmitirSnapshotTiempoRealAsync();
            return new Response<OfiaOperacionResult> { IsSuccess = true, Data = new OfiaOperacionResult(), Message = "Progreso reportado." };
        }

        public async Task<Response<OfiaOperacionResult>> RegistrarLatidoBridgeAsync(DtoBridgeLatido dto)
        {
            var oficina = dto?.iIdOficina > 0 ? dto.iIdOficina : 2;
            if (!_campus.LlaveValida(oficina, dto?.vchBridgeSecret))
                return Response<OfiaOperacionResult>.BadResult("Llave de otra oficina o inválida.", new OfiaOperacionResult { bExito = false });

            _campus.Latido(oficina, dto?.nvchHostBridge ?? "", dto?.Agentes);
            await _campus.PersistirLatidoAsync(oficina, dto?.nvchHostBridge ?? "", dto?.Agentes ?? new());
            await EmitirSnapshotTiempoRealAsync();
            return new Response<OfiaOperacionResult> { IsSuccess = true, Data = new OfiaOperacionResult(), Message = "Latido de esta oficina." };
        }

        public async Task<Response<OfiaMensaje>> EnviarMensajeAsync(DtoMensajeOficina dto)
        {
            if (string.IsNullOrWhiteSpace(dto?.nvchTexto))
                return Response<OfiaMensaje>.BadResult("Escribe el mensaje.", new OfiaMensaje());
            var msg = _campus.EnviarMensaje(dto.iIdOficinaOrigen, dto.vchCodigoAgente, dto.iIdOficinaDestino, dto.nvchTexto.Trim());
            await EmitirSnapshotTiempoRealAsync();
            return new Response<OfiaMensaje> { IsSuccess = true, Data = msg, Message = "Mensaje enviado a la otra oficina." };
        }

        public async Task EmitirSnapshotTiempoRealAsync()
        {
            await _hub.Clients.Group("ofia-1").SendAsync("SnapshotOficina", _campus.Build(1, false, 24));
            await _hub.Clients.Group("ofia-2").SendAsync("SnapshotOficina", _campus.Build(2, false, 24));
            await _hub.Clients.Group("ofia-todas").SendAsync("SnapshotOficina", _campus.Build(0, true, 24));
            await _hub.Clients.All.SendAsync("SnapshotOficina", _campus.Build(0, true, 24));
        }

        private async Task<OfiaSnapshotOficina> ConstruirSnapshotInternoAsync(int topEventos)
        {
            var cfg = await _repo.GetConfiguracionAsync();
            var agentes = await _repo.GetAgentesAsync();
            var propuestas = await _repo.GetPropuestasAsync();
            var eventos = await _repo.GetEventosRecientesAsync(topEventos);

            return new OfiaSnapshotOficina
            {
                Configuracion = cfg,
                Agentes = agentes,
                Propuestas = propuestas,
                EventosRecientes = eventos,
                iCarpetasPendientesPatron = propuestas.Count(p => p.vchEstatus == "PENDIENTE_FIRMA_PATRON"),
                iVulnerabilidadesAbiertas = propuestas.Count(p => p.vchCategoria == "VULNERABILIDAD" && p.vchEstatus != "RECHAZADO" && p.vchEstatus != "APLICADO_MERGE"),
                iTrabajosEnEjecucion = propuestas.Count(p => p.vchEstatus is "APROBADO_EN_COLA" or "PROGRAMANDO_WORKTREE"),
                iTrabajosCompletados = propuestas.Count(p => p.vchEstatus == "COMPILADO_LISTO"),
                iAgentesEnVideojuegos = agentes.Count(a => a.vchZonaActual == "SALA_VIDEOJUEGOS")
            };
        }

        private bool ValidarBridgeSecret(string? provided)
        {
            var expected = _config["OficinaIA:BridgeSharedSecret"] ?? "OFIA-LOCAL-BRIDGE-2026";
            return string.Equals(provided ?? string.Empty, expected, StringComparison.Ordinal);
        }

        private static string NormalizarDecision(string? raw)
        {
            return (raw?.Trim().ToUpperInvariant()) switch
            {
                "APROBADO_EN_COLA" or "APROBAR" => "APROBADO_EN_COLA",
                "RECHAZADO" or "RECHAZAR" => "RECHAZADO",
                "PLANEANDO" or "REPLANEAR" => "PLANEANDO",
                _ => "POSPUESTO"
            };
        }

        public static string ComputeSha256(string input)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }
}
