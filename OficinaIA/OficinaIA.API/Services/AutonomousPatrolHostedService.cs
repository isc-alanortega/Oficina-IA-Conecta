using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OficinaIA.API.EngramaLevels.Domain.Core;
using OficinaIA.API.EngramaLevels.Domain.Interfaces;
using OficinaIA.API.EngramaLevels.Infrastructure.Entity.OficinaModulo;
using OficinaIA.API.EngramaLevels.Infrastructure.Interfaces;
using OficinaIA.Share.DtoModels.OficinaModulo;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    public sealed class AutonomousPatrolTrigger
    {
        private readonly ConcurrentQueue<string> _solicitudes = new();
        private readonly ConcurrentQueue<DtoOrdenDirectaPatron> _ordenesPatron = new();
        private readonly SemaphoreSlim _signal = new(0);

        public void SolicitarPatrullaInmediata(string codigoAgente = "")
        {
            _solicitudes.Enqueue(codigoAgente ?? string.Empty);
            _signal.Release();
        }

        public void EncolarOrdenDirectaPatron(DtoOrdenDirectaPatron orden)
        {
            _ordenesPatron.Enqueue(orden);
            _signal.Release();
        }

        public bool TryDequeueOrdenPatron(out DtoOrdenDirectaPatron? orden)
        {
            return _ordenesPatron.TryDequeue(out orden);
        }

        public async Task<(bool Forzado, string AgenteFiltro)> EsperarCicloAsync(TimeSpan esperaNormal, CancellationToken ct)
        {
            var woken = await _signal.WaitAsync(esperaNormal, ct);
            if (woken && _solicitudes.TryDequeue(out var filtro))
                return (true, filtro);

            return (woken, string.Empty);
        }
    }

    public sealed class AutonomousPatrolHostedService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly AutonomousPatrolTrigger _trigger;
        private readonly IConfiguration _config;
        private readonly IServer _server;
        private readonly ILogger<AutonomousPatrolHostedService> _logger;
        private readonly SemaphoreSlim _worktreeGate = new(1, 1);
        private int _agenteRotacionIdx = 0;

        private static readonly string[] FrasesSalaGamer =
        {
            "¡Echando reta en las maquinitas Arcade! Motivación al 100% 🎮🔥",
            "¡Combo perfecto en Street Fighter! Listo para programar x10 más rápido 🕹️⚡",
            "Jugando Mario Kart en el sillón puff mientras todo compila limpio 🏎️💨",
            "¡Le acabo de ganar en FIFA al de QA! Energía recargada al máximo ⚽🎮",
            "Probando el Arcade retro de Conecta Software Oficina... ¡Qué nivel de empresa! 👾✨"
        };

        public AutonomousPatrolHostedService(
            IServiceScopeFactory scopeFactory,
            AutonomousPatrolTrigger trigger,
            IConfiguration config,
            IServer server,
            ILogger<AutonomousPatrolHostedService> logger)
        {
            _scopeFactory = scopeFactory;
            _trigger = trigger;
            _config = config;
            _server = server;
            _logger = logger;
        }

        private string ResolverProyectosRoot()
        {
            var cfgRoot = _config["OficinaIA:ProyectosRoot"];
            if (!string.IsNullOrWhiteSpace(cfgRoot) && Directory.Exists(cfgRoot))
                return cfgRoot;

            var envRoot = Environment.GetEnvironmentVariable("PROYECTOS_ROOT");
            if (!string.IsNullOrWhiteSpace(envRoot) && Directory.Exists(envRoot))
                return envRoot;

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "agentes", "herramientas")))
                    return dir.FullName;
                dir = dir.Parent;
            }

            return @"D:\Proyectos";
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(6), stoppingToken);
            _trigger.SolicitarPatrullaInmediata(string.Empty);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // 1. Prioridad Máxima: Órdenes Directas enviadas por el Patrón (Alan)
                    while (_trigger.TryDequeueOrdenPatron(out var ordenPatron) && ordenPatron != null)
                    {
                        await EjecutarOrdenDirectaDelPatronAsync(ordenPatron, stoppingToken);
                    }

                    // 2. Procesar cola de compilaciones / worktrees aprobados en segundo plano sin congelar el mapa 3D
                    _ = Task.Run(() => ProcesarColaWorktreeLocalSiAplicaAsync(stoppingToken), stoppingToken);

                    // 3. Esperar siguiente pulso o disparo manual
                    var (forzado, filtroAgente) = await _trigger.EsperarCicloAsync(TimeSpan.FromSeconds(18), stoppingToken);

                    while (_trigger.TryDequeueOrdenPatron(out var ordenInmediata) && ordenInmediata != null)
                    {
                        await EjecutarOrdenDirectaDelPatronAsync(ordenInmediata, stoppingToken);
                    }

                    _ = Task.Run(() => ProcesarColaWorktreeLocalSiAplicaAsync(stoppingToken), stoppingToken);
                    await EjecutarPasoPatrullaVivaAsync(forzado, filtroAgente, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Excepción controlada en motor autónomo de Conecta Software Oficina.");
                    await Task.Delay(TimeSpan.FromSeconds(8), stoppingToken);
                }
            }
        }

        /// <summary>
        /// Ejecuta de principio a fin una Orden Directa que Alan le pidió a un agente específico,
        /// respetando Metodología Engrama (0-8), PlantillaPWA y lectura real del esquema SQL del proyecto.
        /// </summary>
        private async Task EjecutarOrdenDirectaDelPatronAsync(DtoOrdenDirectaPatron orden, CancellationToken ct)
        {
            using var scope = _scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IOficinaRepository>();
            var domain = scope.ServiceProvider.GetRequiredService<IOficinaDomain>();
            var emailSvc = scope.ServiceProvider.GetRequiredService<BossSmtpNotificationService>();

            var cfg = await repo.GetConfiguracionAsync();
            var agentes = await repo.GetAgentesAsync();
            var ag = agentes.FirstOrDefault(x => x.vchCodigoAgente.Equals(orden.vchCodigoAgente, StringComparison.OrdinalIgnoreCase))
                     ?? agentes.First(x => x.vchCodigoAgente != "agente-estratega-ia");

            var instruccionLimpia = orden.nvchInstruccion.Trim();
            var titulo = string.IsNullOrWhiteSpace(orden.nvchTituloCorto)
                ? $"Orden del Patrón: {(instruccionLimpia.Length > 72 ? instruccionLimpia[..72] + "…" : instruccionLimpia)}"
                : orden.nvchTituloCorto.Trim();

            // Paso 1: En la Oficina del Patrón recibiendo el encargo frente al avatar de Alan
            await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = ag.vchCodigoAgente,
                vchZonaActual = "OFICINA_PATRON",
                vchEstadoAnimacion = "MEETING",
                nvchPensamientoActual = $"Recibiendo orden directa del Patrón: \"{titulo}\""
            }, 100);
            await domain.EmitirSnapshotTiempoRealAsync();
            await Task.Delay(TimeSpan.FromSeconds(2.5), ct);

            // Paso 2: Si el proyecto tiene BD, pasa rápido por Racks SQL en modo Read-Only para leer tablas/SPs reales
            var contextoBd = "Proyecto estático / E2E sin esquema SQL directo.";
            if (!string.IsNullOrWhiteSpace(ag.vchEsquemaObjetivo))
            {
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "SERVIDORES_SQL",
                    vchEstadoAnimacion = "READING_DB",
                    nvchPensamientoActual = $"Consultando en modo Read-Only tablas y SPs reales de [{ag.vchEsquemaObjetivo}] para tu requerimiento..."
                }, 95);
                await domain.EmitirSnapshotTiempoRealAsync();
                contextoBd = await ObtenerResumenObjetosEsquemaReadOnlyAsync(ag.vchEsquemaObjetivo, ct);
                await Task.Delay(TimeSpan.FromSeconds(2.5), ct);
            }

            // Paso 3: Sala de Juntas junto con Estratega IA diseñando el Plan Maestro Engrama + PlantillaPWA
            await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = ag.vchCodigoAgente,
                vchZonaActual = "SALA_JUNTAS",
                vchEstadoAnimacion = "MEETING",
                nvchPensamientoActual = $"Armando arquitectura Clean Engrama + PlantillaPWA con Estratega IA..."
            }, 92);
            await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = "agente-estratega-ia",
                vchZonaActual = "SALA_JUNTAS",
                vchEstadoAnimacion = "MEETING",
                nvchPensamientoActual = $"Añadiendo mejoras pro de UX, seguridad, KPIs y casos borde al pedido del Patrón...",
                iTokensSumar = 1100
            }, 98);
            await domain.EmitirSnapshotTiempoRealAsync();
            await Task.Delay(TimeSpan.FromSeconds(3), ct);

            var contextoRepo = ObtenerResumenModulosRepoLocal(ag.nvchRutaRepositorio);
            var slug = GenerarSlug(titulo) + "-" + DateTime.Now.ToString("HHmmss");
            var planMd = ConstruirPlanOrdenPatronMarkdown(ag, titulo, instruccionLimpia, orden.vchModalidad, contextoBd, contextoRepo);
            var rutaPlanFisico = GuardarPlanEnDiscoSiLocal(ag.nvchProyectoObjetivo, $"patron-{slug}", planMd);

            var tokenPlano = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var tokenHash = OficinaDomain.ComputeSha256(tokenPlano);
            var huellaUnica = OficinaDomain.ComputeSha256($"ORDEN_PATRON:{ag.vchCodigoAgente}:{DateTime.UtcNow.Ticks}:{titulo}");

            var resumen = $"Orden directa solicitada por el Patrón para {ag.nvchProyectoObjetivo}: \"{instruccionLimpia}\". Diseñada bajo Metodología Engrama (0-8) y molde PlantillaPWA.";

            var (creada, _, idPropuesta, folio) = await repo.SavePropuestaAsync(new spSaveOfiaPropuesta.Request
            {
                vchCodigoAgente = ag.vchCodigoAgente,
                nvchProyecto = ag.nvchProyectoObjetivo,
                vchCategoria = "ORDEN_PATRON",
                vchSeveridad = "ALTA",
                nvchTitulo = titulo,
                nvchResumenEjecutivo = resumen,
                nvchPlanMaestroMarkdown = planMd,
                nvchRutaArchivoPlan = rutaPlanFisico,
                vchHuellaDeduplicacion = huellaUnica,
                vchTokenHash = tokenHash
            }, ignorarDeduplicacion: true);

            // Regresar Estratega IA a su estación
            await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = "agente-estratega-ia",
                vchZonaActual = "CUBICULO",
                vchEstadoAnimacion = "TYPING",
                nvchPensamientoActual = "Arquitectura pro validada para la orden del Patrón."
            });

            if (creada && string.Equals(orden.vchModalidad, "MODO_TURBO", StringComparison.OrdinalIgnoreCase))
            {
                // Modo Turbo: auto-aprueba la orden del Patrón y pasa directo al Worktree Lab
                await repo.SaveDecisionPatronAsync(new spSaveOfiaDecisionPatron.Request
                {
                    iIdPropuesta = idPropuesta,
                    vchDecision = "APROBADO_EN_COLA",
                    nvchNotaPatron = "Ejecución inmediata en Modo Turbo ordenada por el Patrón."
                });
                await domain.EmitirSnapshotTiempoRealAsync();
                await ProcesarColaWorktreeLocalSiAplicaAsync(ct);
            }
            else if (creada)
            {
                // Modalidad Plan Maestro: deja carpeta dorada en Oficina del Patrón + correo Brevo
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "OFICINA_PATRON",
                    vchEstadoAnimacion = "WAITING_APPROVAL",
                    nvchPensamientoActual = $"¡Listo el Plan Maestro {folio}, Patrón! Se lo dejé en su escritorio.",
                    iTokensSumar = 1400
                }, 95);
                await domain.EmitirSnapshotTiempoRealAsync();

                if (!string.IsNullOrWhiteSpace(cfg.nvchEmailPatron))
                {
                    await emailSvc.EnviarPropuestaAlPatronAsync(
                        cfg.nvchEmailPatron,
                        cfg.nvchNombrePatron,
                        cfg.nvchUrlPublicaAzure,
                        folio,
                        ag.nvchNombreMostrar,
                        ag.nvchProyectoObjetivo,
                        "ORDEN_PATRON",
                        "ALTA",
                        titulo,
                        resumen,
                        tokenPlano);
                }

                await Task.Delay(TimeSpan.FromSeconds(3), ct);
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "CUBICULO",
                    vchEstadoAnimacion = "TYPING",
                    nvchPensamientoActual = $"Esperando luz verde del Patrón sobre {folio}."
                });
                await domain.EmitirSnapshotTiempoRealAsync();
            }
        }

        private async Task EjecutarPasoPatrullaVivaAsync(bool forzado, string filtroAgente, CancellationToken ct)
        {
            using var scope = _scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IOficinaRepository>();
            var domain = scope.ServiceProvider.GetRequiredService<IOficinaDomain>();
            var emailSvc = scope.ServiceProvider.GetRequiredService<BossSmtpNotificationService>();

            var cfg = await repo.GetConfiguracionAsync();
            if (!cfg.bPatrullaGlobalActiva && !forzado)
                return;

            var agentes = (await repo.GetAgentesAsync())
                .Where(a => a.vchCodigoAgente != "agente-estratega-ia" && (forzado || a.bAutonomoActivo))
                .ToList();

            if (agentes.Count == 0) return;

            List<OfiaAgenteEstado> objetivos;
            if (!string.IsNullOrWhiteSpace(filtroAgente))
            {
                objetivos = agentes.Where(a => a.vchCodigoAgente.Equals(filtroAgente, StringComparison.OrdinalIgnoreCase)).ToList();
            }
            else if (forzado)
            {
                objetivos = agentes.Take(2).ToList();
            }
            else
            {
                var elegido = agentes[_agenteRotacionIdx % agentes.Count];
                _agenteRotacionIdx++;

                var debido = !elegido.dtUltimaPatrulla.HasValue ||
                             (DateTime.UtcNow - elegido.dtUltimaPatrulla.Value).TotalMinutes >= Math.Max(1, elegido.iMinutosIntervaloPatrulla);

                if (!debido)
                {
                    await AlternarTrabajoYVideojuegosAsync(elegido, repo, domain);
                    return;
                }
                objetivos = new List<OfiaAgenteEstado> { elegido };
            }

            foreach (var ag in objetivos)
            {
                if (ct.IsCancellationRequested) break;
                await PatrullarProyectoConAgenteAsync(ag, cfg, repo, domain, emailSvc, ct);
            }
        }

        /// <summary>
        /// Cuando un agente no tiene tareas pendientes en cola, alterna entre monitorear su cubículo
        /// e irse a la Sala de Videojuegos a echar la reta y subir su motivación al 100%.
        /// </summary>
        private static async Task AlternarTrabajoYVideojuegosAsync(OfiaAgenteEstado ag, IOficinaRepository repo, IOficinaDomain domain)
        {
            if (ag.vchZonaActual == "SALA_VIDEOJUEGOS")
            {
                // Ya recargó pilas en las maquinitas -> regresa motivado al 100% a su estación
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "CUBICULO",
                    vchEstadoAnimacion = "TYPING",
                    nvchPensamientoActual = $"¡Recargado al 100% tras el Arcade! Revisando {ag.nvchProyectoObjetivo} ⚡💻"
                }, 98);
            }
            else if (ag.iMotivacion <= 88 || Random.Shared.NextDouble() < 0.42)
            {
                // Sin pendientes urgentes -> ¡Se va a la Sala de Videojuegos a motivarse!
                var fraseGamer = FrasesSalaGamer[Random.Shared.Next(FrasesSalaGamer.Length)];
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "SALA_VIDEOJUEGOS",
                    vchEstadoAnimacion = "PLAYING_GAMES",
                    nvchPensamientoActual = fraseGamer
                }, 100);
            }
            else
            {
                var frases = new[]
                {
                    $"Vigilando arquitectura limpia Engrama en {ag.nvchProyectoObjetivo}...",
                    $"Todo estable en {ag.nvchProyectoObjetivo}. Buscando optimizaciones nuevas...",
                    $"Verificando endpoints Post* y contratos Share en {ag.nvchProyectoObjetivo}..."
                };
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "CUBICULO",
                    vchEstadoAnimacion = "TYPING",
                    nvchPensamientoActual = frases[Random.Shared.Next(frases.Length)]
                }, Math.Max(78, ag.iMotivacion - 4));
            }
            await domain.EmitirSnapshotTiempoRealAsync();
        }

        private async Task PatrullarProyectoConAgenteAsync(
            OfiaAgenteEstado ag,
            OfiaConfiguracion cfg,
            IOficinaRepository repo,
            IOficinaDomain domain,
            BossSmtpNotificationService emailSvc,
            CancellationToken ct)
        {
            if (!string.IsNullOrWhiteSpace(ag.vchEsquemaObjetivo))
            {
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "SERVIDORES_SQL",
                    vchEstadoAnimacion = "READING_DB",
                    nvchPensamientoActual = $"Auditando en modo Read-Only [{ag.vchEsquemaObjetivo}] buscando puntos nuevos...",
                    bActualizarPatrulla = true
                }, Math.Max(80, ag.iMotivacion - 3));
                await domain.EmitirSnapshotTiempoRealAsync();
                await Task.Delay(TimeSpan.FromSeconds(2.5), ct);
            }

            // Buscar únicamente un hallazgo que NUNCA haya sido propuesto ni RECHAZADO antes por el Patrón
            var hallazgo = await DetectarHallazgoNuevoNoRechazadoAsync(ag, repo, ct);
            if (hallazgo == null)
            {
                // ¡Todo revisado y sin repetir planes rechazados! Se va contento a la Sala Gamer un rato
                var fraseGamer = FrasesSalaGamer[Random.Shared.Next(FrasesSalaGamer.Length)];
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "SALA_VIDEOJUEGOS",
                    vchEstadoAnimacion = "PLAYING_GAMES",
                    nvchPensamientoActual = $"Sin pendientes nuevos en {ag.nvchProyectoObjetivo}. {fraseGamer}",
                    bActualizarPatrulla = true
                }, 100);
                await domain.EmitirSnapshotTiempoRealAsync();
                return;
            }

            // ¡Hallazgo genuinamente NUEVO! Se reúne con Estratega IA en Sala de Juntas
            await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = ag.vchCodigoAgente,
                vchZonaActual = "SALA_JUNTAS",
                vchEstadoAnimacion = "MEETING",
                nvchPensamientoActual = $"En junta con Estratega IA preparando propuesta: {hallazgo.Value.Titulo}"
            });
            await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = "agente-estratega-ia",
                vchZonaActual = "SALA_JUNTAS",
                vchEstadoAnimacion = "MEETING",
                nvchPensamientoActual = $"Elevando calidad técnica para {ag.nvchProyectoObjetivo}...",
                iTokensSumar = 850
            });
            await domain.EmitirSnapshotTiempoRealAsync();
            await Task.Delay(TimeSpan.FromSeconds(3.5), ct);

            var rutaPlanFisico = GuardarPlanEnDiscoSiLocal(ag.nvchProyectoObjetivo, hallazgo.Value.Slug, hallazgo.Value.PlanMarkdown);
            var tokenPlano = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var tokenHash = OficinaDomain.ComputeSha256(tokenPlano);

            var (creada, _, _, folio) = await repo.SavePropuestaAsync(new spSaveOfiaPropuesta.Request
            {
                vchCodigoAgente = ag.vchCodigoAgente,
                nvchProyecto = ag.nvchProyectoObjetivo,
                vchCategoria = hallazgo.Value.Categoria,
                vchSeveridad = hallazgo.Value.Severidad,
                nvchTitulo = hallazgo.Value.Titulo,
                nvchResumenEjecutivo = hallazgo.Value.Resumen,
                nvchPlanMaestroMarkdown = hallazgo.Value.PlanMarkdown,
                nvchRutaArchivoPlan = rutaPlanFisico,
                vchHuellaDeduplicacion = hallazgo.Value.HuellaSha256,
                vchTokenHash = tokenHash
            });

            if (creada)
            {
                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = ag.vchCodigoAgente,
                    vchZonaActual = "OFICINA_PATRON",
                    vchEstadoAnimacion = "WAITING_APPROVAL",
                    nvchPensamientoActual = $"Dejando propuesta nueva {folio} en el escritorio del Patrón...",
                    iTokensSumar = 1100,
                    bActualizarPatrulla = true
                });
                await domain.EmitirSnapshotTiempoRealAsync();

                if (!string.IsNullOrWhiteSpace(cfg.nvchEmailPatron))
                {
                    await emailSvc.EnviarPropuestaAlPatronAsync(
                        cfg.nvchEmailPatron,
                        cfg.nvchNombrePatron,
                        cfg.nvchUrlPublicaAzure,
                        folio,
                        ag.nvchNombreMostrar,
                        ag.nvchProyectoObjetivo,
                        hallazgo.Value.Categoria,
                        hallazgo.Value.Severidad,
                        hallazgo.Value.Titulo,
                        hallazgo.Value.Resumen,
                        tokenPlano);
                }

                await Task.Delay(TimeSpan.FromSeconds(3.5), ct);
            }

            await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = "agente-estratega-ia",
                vchZonaActual = "CUBICULO",
                vchEstadoAnimacion = "TYPING",
                nvchPensamientoActual = "Analizando mejoras pro de arquitectura en la estación central."
            });
            await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
            {
                vchCodigoAgente = ag.vchCodigoAgente,
                vchZonaActual = "CUBICULO",
                vchEstadoAnimacion = "TYPING",
                nvchPensamientoActual = creada
                    ? $"Propuesta {folio} entregada al Patrón. Vigilando {ag.nvchProyectoObjetivo}..."
                    : $"Todo al día en {ag.nvchProyectoObjetivo}.",
                bActualizarPatrulla = true
            });
            await domain.EmitirSnapshotTiempoRealAsync();
        }

        private async Task<(string Slug, string Categoria, string Severidad, string Titulo, string Resumen, string PlanMarkdown, string HuellaSha256)?> DetectarHallazgoNuevoNoRechazadoAsync(
            OfiaAgenteEstado ag,
            IOficinaRepository repo,
            CancellationToken ct)
        {
            var connStr = _config.GetConnectionString("EngramaCloudConnection") ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(ag.vchEsquemaObjetivo) && !string.IsNullOrWhiteSpace(connStr))
            {
                try
                {
                    var builder = new SqlConnectionStringBuilder(connStr) { ApplicationIntent = ApplicationIntent.ReadOnly };
                    await using var conn = new SqlConnection(builder.ConnectionString);
                    await conn.OpenAsync(ct);

                    // Regla 1: SPs sin SET NOCOUNT ON
                    const string sqlAudit = @"
                        SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
                        SELECT TOP 3 p.name AS SpName
                        FROM sys.procedures p
                        INNER JOIN sys.schemas s ON p.schema_id = s.schema_id
                        INNER JOIN sys.sql_modules m ON p.object_id = m.object_id
                        WHERE s.name = @Schema
                          AND m.definition NOT LIKE '%SET NOCOUNT ON%'
                        ORDER BY p.name;";

                    await using (var cmd = new SqlCommand(sqlAudit, conn))
                    {
                        cmd.Parameters.AddWithValue("@Schema", ag.vchEsquemaObjetivo);
                        var spsSinNocount = new List<string>();
                        await using (var reader = await cmd.ExecuteReaderAsync(ct))
                        {
                            while (await reader.ReadAsync(ct))
                                spsSinNocount.Add(reader.GetString(0));
                        }

                        if (spsSinNocount.Count > 0)
                        {
                            var lista = string.Join(", ", spsSinNocount);
                            var huella = OficinaDomain.ComputeSha256($"{ag.vchCodigoAgente}:SQL_NOCOUNT:{lista}");
                            var titulo = $"Optimizar SPs sin SET NOCOUNT ON en [{ag.vchEsquemaObjetivo}] ({spsSinNocount.Count} detectados)";
                            if (!await repo.ExistePropuestaPreviaAsync(huella, titulo))
                            {
                                var resumen = $"Se detectaron procedimientos en [{ag.vchEsquemaObjetivo}] ({lista}) sin 'SET NOCOUNT ON', lo que añade mensajes DONE_IN_PROC innecesarios en Dapper.";
                                var md = ConstruirPlanMarkdown(ag, "SQL_TUNING", "MEDIA", titulo, resumen,
                                    $"Generar script `CREATE OR ALTER PROCEDURE` en `scripts-sql-pendientes/{ag.nvchProyectoObjetivo}/` agregando `SET NOCOUNT ON` a: `{lista}`.");
                                return ($"optimizar-sps-nocount-{ag.vchEsquemaObjetivo.ToLowerInvariant()}", "SQL_TUNING", "MEDIA", titulo, resumen, md, huella);
                            }
                        }
                    }

                    // Regla 2: FKs sin índice líder
                    const string sqlFkAudit = @"
                        SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
                        SELECT TOP 3 t.name AS Tabla, c.name AS ColumnaFk
                        FROM sys.foreign_key_columns fkc
                        INNER JOIN sys.tables t ON fkc.parent_object_id = t.object_id
                        INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
                        INNER JOIN sys.columns c ON fkc.parent_object_id = c.object_id AND fkc.parent_column_id = c.column_id
                        WHERE s.name = @Schema
                          AND NOT EXISTS (
                              SELECT 1 FROM sys.index_columns ic
                              WHERE ic.object_id = fkc.parent_object_id AND ic.column_id = fkc.parent_column_id AND ic.key_ordinal = 1
                          )
                        ORDER BY t.name;";

                    await using (var cmdFk = new SqlCommand(sqlFkAudit, conn))
                    {
                        cmdFk.Parameters.AddWithValue("@Schema", ag.vchEsquemaObjetivo);
                        var fksSinIndice = new List<string>();
                        await using (var r2 = await cmdFk.ExecuteReaderAsync(ct))
                        {
                            while (await r2.ReadAsync(ct))
                                fksSinIndice.Add($"{r2.GetString(0)}.{r2.GetString(1)}");
                        }

                        if (fksSinIndice.Count > 0)
                        {
                            var listaFk = string.Join(", ", fksSinIndice);
                            var huellaFk = OficinaDomain.ComputeSha256($"{ag.vchCodigoAgente}:FK_INDEX:{listaFk}");
                            var titulo = $"Crear índices faltantes en llaves foráneas de [{ag.vchEsquemaObjetivo}]";
                            if (!await repo.ExistePropuestaPreviaAsync(huellaFk, titulo))
                            {
                                var resumen = $"Columnas Foreign Key sin índice detectadas ({listaFk}). Crear índices no agrupados acelerará JOINs y evitará bloqueos.";
                                var md = ConstruirPlanMarkdown(ag, "SQL_TUNING", "ALTA", titulo, resumen,
                                    $"Generar script idempotente `CREATE NONCLUSTERED INDEX` para `{listaFk}` en `scripts-sql-pendientes/{ag.nvchProyectoObjetivo}/`.");
                                return ($"indices-fk-{ag.vchEsquemaObjetivo.ToLowerInvariant()}", "SQL_TUNING", "ALTA", titulo, resumen, md, huellaFk);
                            }
                        }
                    }

                    // Regla 3: Tablas sin Primary Key declarada
                    const string sqlNoPk = @"
                        SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
                        SELECT TOP 3 t.name
                        FROM sys.tables t
                        INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
                        WHERE s.name = @Schema
                          AND OBJECTPROPERTY(t.object_id, 'TableHasPrimaryKey') = 0
                        ORDER BY t.name;";

                    await using (var cmdPk = new SqlCommand(sqlNoPk, conn))
                    {
                        cmdPk.Parameters.AddWithValue("@Schema", ag.vchEsquemaObjetivo);
                        var sinPk = new List<string>();
                        await using (var r3 = await cmdPk.ExecuteReaderAsync(ct))
                        {
                            while (await r3.ReadAsync(ct))
                                sinPk.Add(r3.GetString(0));
                        }

                        if (sinPk.Count > 0)
                        {
                            var listaPk = string.Join(", ", sinPk);
                            var huellaPk = OficinaDomain.ComputeSha256($"{ag.vchCodigoAgente}:NO_PK:{listaPk}");
                            var titulo = $"Blindar llave primaria Clustered en tablas [{ag.vchEsquemaObjetivo}] ({listaPk})";
                            if (!await repo.ExistePropuestaPreviaAsync(huellaPk, titulo))
                            {
                                var resumen = $"Las tablas ({listaPk}) operan como Heaps sin llave primaria Clustered, afectando lecturas e integridad.";
                                var md = ConstruirPlanMarkdown(ag, "VULNERABILIDAD", "ALTA", titulo, resumen,
                                    $"Diseñar script seguro de adición de `PRIMARY KEY CLUSTERED` para `{listaPk}` en `scripts-sql-pendientes/{ag.nvchProyectoObjetivo}/`.");
                                return ($"blindar-pk-{ag.vchEsquemaObjetivo.ToLowerInvariant()}", "VULNERABILIDAD", "ALTA", titulo, resumen, md, huellaPk);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Auditoría SQL Read-Only omitida temporalmente para {Schema}", ag.vchEsquemaObjetivo);
                }
            }

            if (ag.vchCodigoAgente == "agente-qa-e2e")
            {
                var huella = OficinaDomain.ComputeSha256("agente-qa-e2e:SUITE_GEOCONECTA_OFICINAIA_V1");
                var titulo = "Incorporar suites Playwright para GeoConecta y Conecta Software Oficina en e2e-admin";
                if (!await repo.ExistePropuestaPreviaAsync(huella, titulo) &&
                    !await repo.ExistePropuestaPreviaAsync(huella, "Incorporar suites Playwright para GeoConecta y OficinaIA en e2e-admin"))
                {
                    var resumen = "Ampliar el catálogo de pruebas automatizadas E2E para cubrir GeoConecta y Conecta Software Oficina.";
                    var md = ConstruirPlanMarkdown(ag, "MEJORA_PRO", "ALTA", titulo, resumen,
                        "Registrar `geoconecta` y `oficina-ia` en `EnvironmentConfigService.cs` de `e2e-admin` y crear specs de humo.");
                    return ("ampliar-cobertura-e2e-geoconecta-oficina", "MEJORA_PRO", "ALTA", titulo, resumen, md, huella);
                }
            }

            if (ag.vchCodigoAgente == "agente-conectalanding")
            {
                var huella = OficinaDomain.ComputeSha256("agente-conectalanding:SEO_JSONLD_CRO_V1");
                var titulo = "Añadir datos estructurados Schema.org (JSON-LD) y telemetría de CTA hacia ConectaNegocios";
                if (!await repo.ExistePropuestaPreviaAsync(huella, titulo))
                {
                    var resumen = "Mejorar posicionamiento orgánico SEO en ConectaLanding con JSON-LD y atributos data-testid estables.";
                    var md = ConstruirPlanMarkdown(ag, "MEJORA_PRO", "MEDIA", titulo, resumen,
                        "Inyectar bloque `<script type=\"application/ld+json\">` y selectores `data-testid` en CTAs principales.");
                    return ("seo-jsonld-conectalanding", "MEJORA_PRO", "MEDIA", titulo, resumen, md, huella);
                }
            }

            return null;
        }

        private async Task<string> ObtenerResumenObjetosEsquemaReadOnlyAsync(string schema, CancellationToken ct)
        {
            var connStr = _config.GetConnectionString("EngramaCloudConnection") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(connStr)) return "Sin cadena de conexión configurada.";

            try
            {
                var builder = new SqlConnectionStringBuilder(connStr) { ApplicationIntent = ApplicationIntent.ReadOnly };
                await using var conn = new SqlConnection(builder.ConnectionString);
                await conn.OpenAsync(ct);

                const string sql = @"
                    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
                    SELECT TOP 12 'TABLA: ' + t.name FROM sys.tables t INNER JOIN sys.schemas s ON t.schema_id = s.schema_id WHERE s.name = @S
                    UNION ALL
                    SELECT TOP 12 'SP: ' + p.name FROM sys.procedures p INNER JOIN sys.schemas s ON p.schema_id = s.schema_id WHERE s.name = @S;";

                await using var cmd = new SqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("@S", schema);
                var items = new List<string>();
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) items.Add(r.GetString(0));

                return items.Count > 0 ? string.Join(", ", items) : $"Esquema [{schema}] verificado.";
            }
            catch
            {
                return $"Esquema [{schema}] (modo lectura).";
            }
        }

        private static string ObtenerResumenModulosRepoLocal(string rutaRepo)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(rutaRepo) || !Directory.Exists(rutaRepo))
                    return "Repositorio remoto / nube.";

                var subdirs = Directory.GetDirectories(rutaRepo)
                    .Select(Path.GetFileName)
                    .Where(n => !string.IsNullOrWhiteSpace(n) && !n.StartsWith('.'))
                    .Take(10);
                return string.Join(", ", subdirs);
            }
            catch
            {
                return "Estructura estándar Engrama.";
            }
        }

        private static string ConstruirPlanOrdenPatronMarkdown(
            OfiaAgenteEstado ag,
            string titulo,
            string instruccionPatron,
            string modalidad,
            string contextoBd,
            string contextoRepo)
        {
            var esquemaTxt = string.IsNullOrWhiteSpace(ag.vchEsquemaObjetivo) ? "N/A (Estático / E2E)" : $"[{ag.vchEsquemaObjetivo}]";
            return $@"# PLAN MAESTRO — ORDEN DIRECTA DEL PATRÓN: {titulo}

- **Empresa:** Conecta Software Oficina
- **Proyecto Destino:** `{ag.nvchProyectoObjetivo}` (`{ag.nvchRutaRepositorio}`)
- **Esquema SQL (100% Read-Only para Agentes):** `{esquemaTxt}`
- **Agente Responsable:** `{ag.vchCodigoAgente}` ({ag.nvchNombreMostrar}) + Elevación Pro de `agente-estratega-ia`
- **Modalidad Solicitada:** `{modalidad}`
- **Fecha:** `{DateTime.Now:yyyy-MM-dd HH:mm}`

---

## 1. Instrucción Original del Patrón (Alan)
> {instruccionPatron}

## 2. Contexto Real Auditado en el Ecosistema
- **Estructura detectada en repositorio:** `{contextoRepo}`
- **Objetos reales inspeccionados en BD (Read-Only):** `{contextoBd}`

## 3. Mejoras Profesionales Integradas (`agente-estratega-ia`)
1. **Apego 100% a `Regla-MetodologiaEngrama` (Docs 0–8) y `PlantillaPWA`**:
   - Contratos tipados en `.Share` (`Objects` + `DtoModels`) con comentarios XML `///`.
   - Acceso a datos exclusivamente vía `IDapperManagerHelper` apuntando al esquema `{esquemaTxt}` y Stored Procedures con `SET NOCOUNT ON`, `bResult` y `vchMessage`.
   - Endpoints HTTP bajo convención estricta `[Route(""api/[controller]"")]` + `[HttpPost(""PostGet"")]` / `[HttpPost(""PostSave"")]` (DTO en `[FromBody]`, jamás en la ruta).
2. **UX/UI y Calidad Empresarial**:
   - Estados de carga, empty states claros, validaciones preventivas en formulario Blazor (`Main*` + `ValidadionServicio`) y actualización automática de `docs/agentes/handoff-ui.md` (`ui-lista`).
3. **Seguridad de Base de Datos**:
   - Cero escrituras automáticas en BD: el script SQL queda depositado en `D:\Proyectos\agentes\scripts-sql-pendientes\{ag.nvchProyectoObjetivo.Replace(" ", "")}\` para revisión y ejecución personal de Alan.

## 4. Desglose de Implementación por Capas
1. **Capa SQL (`{esquemaTxt}`):** Tablas / tipos `DT*` / `spGet*` y `spSave*` idempotentes.
2. **Capa `.Share`:** Modelos de dominio y DTOs de entrada.
3. **Capa `.API` (`Infrastructure` → `Domain` → `Controllers`):** Entidades `sp*`, Repositorio Dapper, `MapperHelper` + `IResponseHelper` y Controlador `Post*`.
4. **Capa Cliente (`.PWA` / UI):** Servicio `Main*`, vista Grid/Form y registro de pestaña `WorkspaceTab` si aplica.
5. **Capa QA (`Test Proyecto`):** Spec Playwright de flujo principal + compilación `dotnet build` con `0 errores`.
";
        }

        private static string ConstruirPlanMarkdown(OfiaAgenteEstado ag, string categoria, string severidad, string titulo, string resumen, string pasosTecnicos)
        {
            return $@"# PLAN MAESTRO AUTÓNOMO: {titulo}

- **Empresa:** Conecta Software Oficina
- **Proyecto:** `{ag.nvchProyectoObjetivo}`
- **Agente Autor:** `{ag.vchCodigoAgente}` ({ag.nvchNombreMostrar}) + Validación de `agente-estratega-ia`
- **Categoría / Severidad:** `{categoria}` / `{severidad}`
- **Fecha de Detección:** `{DateTime.Now:yyyy-MM-dd HH:mm}`

## 1. Diagnóstico Ejecutivo para el Patrón
{resumen}

## 2. Propuesta de Elevación Profesional (`agente-estratega-ia`)
- **Cero impacto disruptivo:** Se ejecuta en rama `git worktree` aislada siguiendo estrictamente `PlantillaPWA` y `Regla-MetodologiaEngrama`.
- **Seguridad BD:** Cualquier ajuste SQL se entrega como archivo `.sql` idempotente en `D:\Proyectos\agentes\scripts-sql-pendientes\` sin ejecutar escrituras automáticas.

## 3. Plan de Acción Técnico
{pasosTecnicos}

## 4. Verificación Automatizada
- Compilación limpia `dotnet build` (`0 errores`).
- Validación de no regresión en suite `Test Proyecto`.
";
        }

        private static string GenerarSlug(string texto)
        {
            var lower = texto.ToLowerInvariant();
            lower = Regex.Replace(lower, @"[^a-z0-9]+", "-").Trim('-');
            if (lower.Length > 36) lower = lower[..36].Trim('-');
            return string.IsNullOrWhiteSpace(lower) ? "requerimiento" : lower;
        }

        private string GuardarPlanEnDiscoSiLocal(string proyecto, string slug, string contenido)
        {
            try
            {
                var root = ResolverProyectosRoot();
                var planesBase = Path.Combine(root, "agentes", "planes");
                if (!Directory.Exists(root))
                    return string.Empty;

                var carpetaProyecto = proyecto.Contains("Landing", StringComparison.OrdinalIgnoreCase)
                    ? "ConectaLanding"
                    : proyecto.Replace(" ", "");

                var dir = Path.Combine(planesBase, carpetaProyecto);
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, $"PLAN-{slug}.md");
                File.WriteAllText(path, contenido, Encoding.UTF8);
                return path;
            }
            catch
            {
                return string.Empty;
            }
        }

        private async Task ProcesarColaWorktreeLocalSiAplicaAsync(CancellationToken ct)
        {
            var root = ResolverProyectosRoot();
            var runnerPy = Path.Combine(root, "agentes", "herramientas", "ejecutar_orden_agy.py");
            if (!File.Exists(runnerPy))
                return;

            if (!await _worktreeGate.WaitAsync(0, ct))
                return;

            try
            {
                using var scope = _scopeFactory.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<IOficinaRepository>();
                var domain = scope.ServiceProvider.GetRequiredService<IOficinaDomain>();

                var tarea = await repo.ReclamarTrabajoLocalAsync(Environment.MachineName);
                if (tarea == null)
                    return;

                var bridgeSecret = _config["OficinaIA:BridgeSharedSecret"] ?? "OFIA-LOCAL-BRIDGE-2026";
                var serverAddr = _server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault() ?? "http://localhost:5180";

                var rama = $"agentes/{tarea.vchCodigoAgente.Replace("agente-", "")}/{tarea.vchFolio.ToLowerInvariant()}";
                var worktreeRoot = Path.Combine(root, ".worktrees", tarea.vchFolio);

                await repo.SaveAgenteEstadoAsync(new spSaveOfiaAgenteEstado.Request
                {
                    vchCodigoAgente = tarea.vchCodigoAgente,
                    vchZonaActual = "WORKTREE_LAB",
                    vchEstadoAnimacion = "BUILDING",
                    nvchPensamientoActual = $"Iniciando motor IA en Worktree aislado ({tarea.vchFolio})..."
                }, 100);
                await domain.EmitirSnapshotTiempoRealAsync();

                var tmpPlan = Path.Combine(Path.GetTempPath(), $"plan_{tarea.vchFolio}.md");
                await File.WriteAllTextAsync(tmpPlan, tarea.nvchPlanMaestroMarkdown, Encoding.UTF8, ct);

                try
                {
                    var args = $"\"{runnerPy}\" --propuesta-id {tarea.iIdPropuesta} --folio \"{tarea.vchFolio}\" --agente \"{tarea.vchCodigoAgente}\" --proyecto \"{tarea.nvchProyecto}\" --titulo \"{tarea.nvchTitulo.Replace("\"", "'")}\" --plan-file \"{tmpPlan}\" --nota-patron \"{(tarea.nvchNotaPatron ?? "").Replace("\"", "'")}\" --api-url \"{serverAddr}\" --bridge-secret \"{bridgeSecret}\"";
                    var (exitCode, fullOut) = await RunProcessAsync("python", args, ct);

                    var rutaSqlGenerado = string.Empty;
                    var compilacionOk = exitCode == 0;
                    var resumenFinal = fullOut;

                    var startTag = "===RESULT_JSON_START===";
                    var endTag = "===RESULT_JSON_END===";
                    var iStart = fullOut.IndexOf(startTag, StringComparison.Ordinal);
                    var iEnd = fullOut.IndexOf(endTag, StringComparison.Ordinal);
                    if (iStart >= 0 && iEnd > iStart)
                    {
                        var jsonSlice = fullOut[(iStart + startTag.Length)..iEnd].Trim();
                        using var doc = System.Text.Json.JsonDocument.Parse(jsonSlice);
                        var r = doc.RootElement;
                        compilacionOk = r.TryGetProperty("ok", out var pOk) && pOk.GetBoolean();
                        if (r.TryGetProperty("branch", out var pBr)) rama = pBr.GetString() ?? rama;
                        if (r.TryGetProperty("worktree", out var pWt)) worktreeRoot = pWt.GetString() ?? worktreeRoot;
                        if (r.TryGetProperty("sql_file", out var pSql)) rutaSqlGenerado = pSql.GetString() ?? string.Empty;
                        if (r.TryGetProperty("summary", out var pSum)) resumenFinal = pSum.GetString() ?? resumenFinal;
                    }

                    await domain.ReportarResultadoBridgeAsync(new DtoBridgeReporteEjecucion
                    {
                        vchBridgeSecret = bridgeSecret,
                        iIdPropuesta = tarea.iIdPropuesta,
                        vchCodigoAgente = tarea.vchCodigoAgente,
                        vchEstatus = compilacionOk ? "COMPILADO_LISTO" : "ERROR_COMPILACION",
                        vchZonaActual = compilacionOk ? "SALA_VIDEOJUEGOS" : "CUBICULO",
                        vchEstadoAnimacion = compilacionOk ? "PLAYING_GAMES" : "TYPING",
                        nvchPensamientoActual = compilacionOk
                            ? $"¡Terminé y compilé {tarea.vchFolio} en rama {rama}! Festejando en las maquinitas 🎮🏆"
                            : $"Revisando detalles en worktree {tarea.vchFolio}...",
                        vchRamaGit = rama,
                        nvchRutaWorktree = worktreeRoot,
                        nvchRutaScriptSqlPendiente = rutaSqlGenerado,
                        bCompilacionExitosa = compilacionOk,
                        nvchResumenEjecucion = resumenFinal
                    });
                }
                finally
                {
                    try { if (File.Exists(tmpPlan)) File.Delete(tmpPlan); } catch { }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Error ejecutando worktree autónomo con CLI.");
            }
            finally
            {
                _worktreeGate.Release();
            }
        }

        private static async Task<(int ExitCode, string Output)> RunProcessAsync(string fileName, string args, CancellationToken ct)
        {
            var psi = new ProcessStartInfo(fileName, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi)!;
            var stdout = await proc.StandardOutput.ReadToEndAsync(ct);
            var stderr = await proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            return (proc.ExitCode, $"{stdout}\n{stderr}");
        }
    }
}
