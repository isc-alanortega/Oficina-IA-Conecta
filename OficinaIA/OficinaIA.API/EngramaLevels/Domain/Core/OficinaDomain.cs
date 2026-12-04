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
    public class OficinaDomain : IOficinaDomain
    {
        private readonly IOficinaRepository _repo;
        private readonly IHubContext<OficinaHub> _hub;
        private readonly AutonomousPatrolTrigger _patrolTrigger;
        private readonly BossSmtpNotificationService _emailService;
        private readonly IConfiguration _config;

        public OficinaDomain(
            IOficinaRepository repo,
            IHubContext<OficinaHub> hub,
            AutonomousPatrolTrigger patrolTrigger,
            BossSmtpNotificationService emailService,
            IConfiguration config)
        {
            _repo = repo;
            _hub = hub;
            _patrolTrigger = patrolTrigger;
            _emailService = emailService;
            _config = config;
        }

        public async Task<Response<OfiaSnapshotOficina>> GetSnapshotOficinaAsync(DtoGetEstadoOficina dto)
        {
            try
            {
                var snap = await ConstruirSnapshotInternoAsync(dto?.iTopEventos > 0 ? dto.iTopEventos : 35);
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
            _patrolTrigger.SolicitarPatrullaInmediata(dto?.vchCodigoAgente ?? string.Empty);
            await Task.CompletedTask;
            return new Response<OfiaOperacionResult>
            {
                IsSuccess = true,
                Data = new OfiaOperacionResult { bExito = true, vchEstado = "OK" },
                Message = "Ronda de patrullaje iniciada en Conecta Software Oficina."
            };
        }

        public async Task<Response<OfiaOperacionResult>> AsignarOrdenDirectaPatronAsync(DtoOrdenDirectaPatron dto)
        {
            if (string.IsNullOrWhiteSpace(dto?.nvchInstruccion))
                return Response<OfiaOperacionResult>.BadResult("Escribe qué tarea quieres asignarle al agente, Patrón.", new OfiaOperacionResult { bExito = false });

            var codigo = string.IsNullOrWhiteSpace(dto.vchCodigoAgente) ? "agente-geoconecta" : dto.vchCodigoAgente.Trim();

            await _repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = codigo,
                vchZonaActual = "OFICINA_PATRON",
                vchEstadoAnimacion = "MEETING",
                nvchPensamientoActual = "¡A la orden, Patrón! Yendo a su oficina a recibir instrucciones..."
            }, 100);

            await EmitirSnapshotTiempoRealAsync();
            _patrolTrigger.EncolarOrdenDirectaPatron(dto);

            return new Response<OfiaOperacionResult>
            {
                IsSuccess = true,
                Data = new OfiaOperacionResult { bExito = true, vchEstado = "EN_PROCESO" },
                Message = $"¡Orden enviada! El agente va rumbo a tu Oficina del Patrón para atenderla con Metodología Engrama."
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
            var prop = await _repo.GetPropuestaPorTokenAsync(hash);
            if (prop == null)
                return Response<OfiaPropuesta>.BadResult("No se encontró ninguna propuesta asociada a este enlace.", new OfiaPropuesta());

            return new Response<OfiaPropuesta> { IsSuccess = true, Data = prop, Message = "OK" };
        }

        public async Task<Response<OfiaPropuesta>> SaveDecisionPatronAsync(DtoSaveDecisionPatron dto)
        {
            try
            {
                var hash = string.IsNullOrWhiteSpace(dto.vchTokenPlano) ? string.Empty : ComputeSha256(dto.vchTokenPlano.Trim());
                var decision = NormalizarDecision(dto.vchDecision);

                var (ok, msg, idPropuesta) = await _repo.SaveDecisionPatronAsync(new spSaveOfiaDecisionPatron.Request
                {
                    iIdPropuesta = dto.iIdPropuesta,
                    vchDecision = decision,
                    nvchNotaPatron = dto.nvchNotaPatron ?? string.Empty,
                    vchTokenHash = hash
                });

                if (!ok)
                    return Response<OfiaPropuesta>.BadResult(msg, new OfiaPropuesta());

                var propuestas = await _repo.GetPropuestasAsync();
                var prop = propuestas.FirstOrDefault(x => x.iIdPropuesta == idPropuesta) ?? new OfiaPropuesta();

                if (!string.IsNullOrWhiteSpace(prop.vchCodigoAgente))
                {
                    if (decision == "APROBADO_EN_COLA")
                    {
                        await _repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                        {
                            vchCodigoAgente = prop.vchCodigoAgente,
                            vchZonaActual = "WORKTREE_LAB",
                            vchEstadoAnimacion = "BUILDING",
                            nvchPensamientoActual = $"¡Aprobado por el Patrón! Programando {prop.vchFolio} en Laboratorio Worktree..."
                        }, 100);
                        _patrolTrigger.SolicitarPatrullaInmediata(prop.vchCodigoAgente);
                    }
                    else if (decision == "RECHAZADO")
                    {
                        await _repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                        {
                            vchCodigoAgente = prop.vchCodigoAgente,
                            vchZonaActual = "SALA_VIDEOJUEGOS",
                            vchEstadoAnimacion = "PLAYING_GAMES",
                            nvchPensamientoActual = $"Solicitud {prop.vchFolio} descartada. Disponible en sala recreativa."
                        }, 100);
                    }
                    else
                    {
                        await _repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                        {
                            vchCodigoAgente = prop.vchCodigoAgente,
                            vchZonaActual = "CUBICULO",
                            vchEstadoAnimacion = "TYPING",
                            nvchPensamientoActual = $"Propuesta {prop.vchFolio} pospuesta. Continuando en mi estación."
                        });
                    }
                }

                await EmitirSnapshotTiempoRealAsync();
                return new Response<OfiaPropuesta> { IsSuccess = true, Data = prop, Message = msg };
            }
            catch (Exception ex)
            {
                return Response<OfiaPropuesta>.BadResult(ex.Message, new OfiaPropuesta());
            }
        }

        public async Task<Response<OfiaPropuesta>> ReclamarTrabajoBridgeAsync(DtoBridgeLatido dto)
        {
            if (!ValidarBridgeSecret(dto?.vchBridgeSecret))
                return Response<OfiaPropuesta>.BadResult("Bridge secret inválido.", new OfiaPropuesta());

            var claim = await _repo.ReclamarTrabajoLocalAsync(dto?.nvchHostBridge ?? "PC-Local-Alan");
            if (claim == null)
                return new Response<OfiaPropuesta> { IsSuccess = false, Data = new OfiaPropuesta(), Message = "Sin tareas pendientes." };

            await EmitirSnapshotTiempoRealAsync();
            return new Response<OfiaPropuesta> { IsSuccess = true, Data = claim, Message = "Trabajo asignado al Puente Local." };
        }

        public async Task<Response<OfiaOperacionResult>> ReportarResultadoBridgeAsync(DtoBridgeReporteEjecucion dto)
        {
            if (!ValidarBridgeSecret(dto?.vchBridgeSecret))
                return Response<OfiaOperacionResult>.BadResult("Bridge secret inválido.", new OfiaOperacionResult { bExito = false });

            await _repo.SaveResultadoEjecucionAsync(new spSaveOfiaResultadoEjecucion.Request
            {
                iIdPropuesta = dto!.iIdPropuesta,
                vchEstatus = dto.vchEstatus,
                vchRamaGit = dto.vchRamaGit,
                nvchRutaWorktree = dto.nvchRutaWorktree,
                nvchRutaScriptSqlPendiente = dto.nvchRutaScriptSqlPendiente,
                bCompilacionExitosa = dto.bCompilacionExitosa,
                nvchResumenEjecucion = dto.nvchResumenEjecucion
            });

            if (!string.IsNullOrWhiteSpace(dto.vchCodigoAgente))
            {
                await _repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = dto.vchCodigoAgente,
                    vchZonaActual = dto.vchZonaActual,
                    vchEstadoAnimacion = dto.vchEstadoAnimacion,
                    nvchPensamientoActual = dto.nvchPensamientoActual
                });
            }

            if (dto.vchEstatus is "COMPILADO_LISTO" or "ERROR_COMPILACION")
            {
                var cfg = await _repo.GetConfiguracionAsync();
                var prop = (await _repo.GetPropuestasAsync()).FirstOrDefault(x => x.iIdPropuesta == dto.iIdPropuesta);
                if (prop != null && !string.IsNullOrWhiteSpace(cfg.nvchEmailPatron))
                {
                    await _emailService.EnviarNotificacionEjecucionListaAsync(
                        cfg.nvchEmailPatron,
                        prop.vchFolio,
                        prop.nvchProyecto,
                        prop.nvchTitulo,
                        dto.vchRamaGit,
                        dto.nvchRutaScriptSqlPendiente,
                        dto.bCompilacionExitosa,
                        dto.nvchResumenEjecucion);
                }
            }

            await EmitirSnapshotTiempoRealAsync();
            return new Response<OfiaOperacionResult> { IsSuccess = true, Data = new OfiaOperacionResult(), Message = "Progreso reportado." };
        }

        public async Task<Response<OfiaOperacionResult>> RegistrarLatidoBridgeAsync(DtoBridgeLatido dto)
        {
            if (!ValidarBridgeSecret(dto?.vchBridgeSecret))
                return Response<OfiaOperacionResult>.BadResult("Bridge secret inválido.", new OfiaOperacionResult { bExito = false });

            await _repo.RegisterLatidoBridgeAsync(dto?.nvchHostBridge ?? "PC-Local-Alan");
            await EmitirSnapshotTiempoRealAsync();
            return new Response<OfiaOperacionResult> { IsSuccess = true, Data = new OfiaOperacionResult(), Message = "Latido recibido." };
        }

        public Task<Response<List<OfiaPropuestaPlanVersion>>> GetVersionesPlanAsync(DtoGetVersionesPlan dto) =>
            Task.FromResult(new Response<List<OfiaPropuestaPlanVersion>> { IsSuccess = true, Data = new List<OfiaPropuestaPlanVersion>(), Message = "OK" });

        public Task<Response<OfiaOperacionResult>> SolicitarIteracionPlanAsync(DtoSolicitarIteracionPlan dto) =>
            Task.FromResult(Response<OfiaOperacionResult>.BadResult("Usa el motor Campus OFIA para iterar versiones.", new OfiaOperacionResult { bExito = false }));

        public Task<Response<OfiaOperacionResult>> ActivarVersionPlanAsync(DtoActivarVersionPlan dto) =>
            Task.FromResult(Response<OfiaOperacionResult>.BadResult("Usa el motor Campus OFIA para restaurar versiones.", new OfiaOperacionResult { bExito = false }));

        public Task<Response<OfiaOperacionResult>> ResolverPruebasPatronAsync(DtoResolverPruebasPatron dto) =>
            Task.FromResult(Response<OfiaOperacionResult>.BadResult("Usa el motor Campus OFIA para resolver pruebas.", new OfiaOperacionResult { bExito = false }));

        public Task<Response<OfiaOperacionResult>> PreguntarAgentePropuestaAsync(DtoPreguntarAgentePropuesta dto) =>
            Task.FromResult(Response<OfiaOperacionResult>.BadResult("Usa el motor Campus OFIA para consultar al agente.", new OfiaOperacionResult { bExito = false }));

        public Task<(byte[]? Bytes, string ContentType)> ObtenerArchivoAdjuntoAsync(string folio, string archivo) =>
            OficinaIA.API.Services.OfiaAdjuntoService.LeerArchivoParaHttpAsync(_config, OficinaIA.API.Services.OfiaPcLocal.Id(_config), folio, archivo);

        public Task<Response<OfiaSesionIncubacion>> IniciarIncubacionAsync(DtoIniciarIncubacion dto) =>
            Task.FromResult(Response<OfiaSesionIncubacion>.BadResult("Usa el motor Campus OFIA.", new OfiaSesionIncubacion()));

        public Task<Response<OfiaSesionIncubacion>> ResponderIncubacionAsync(DtoResponderIncubacion dto) =>
            Task.FromResult(Response<OfiaSesionIncubacion>.BadResult("Usa el motor Campus OFIA.", new OfiaSesionIncubacion()));

        public Task<Response<OfiaSesionIncubacion>> ActualizarActaIncubacionAsync(DtoActualizarActaIncubacion dto) =>
            Task.FromResult(Response<OfiaSesionIncubacion>.BadResult("Usa el motor Campus OFIA.", new OfiaSesionIncubacion()));

        public Task<Response<OfiaDepartamentoProyecto>> FundarProyectoIncubadoAsync(DtoFundarProyectoIncubado dto) =>
            Task.FromResult(Response<OfiaDepartamentoProyecto>.BadResult("Usa el motor Campus OFIA.", new OfiaDepartamentoProyecto()));

        public async Task EmitirSnapshotTiempoRealAsync()
        {
            var snap = await ConstruirSnapshotInternoAsync(30);
            await _hub.Clients.All.SendAsync("SnapshotOficina", snap);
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
