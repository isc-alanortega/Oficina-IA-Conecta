using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    internal static class OfiaPcLocal
    {
        public static int Id(IConfiguration config)
        {
            var raw = config["OficinaIA:IdOficinaLocal"];
            if (string.IsNullOrWhiteSpace(raw))
                raw = Environment.GetEnvironmentVariable("OFIA_ID_OFICINA");
            if (int.TryParse(raw, out var id) && id is 1 or 2)
                return id;

            var runtime = (config["OficinaIA:RuntimeLocal"] ?? Environment.GetEnvironmentVariable("OFIA_RUNTIME") ?? "").Trim().ToLowerInvariant();
            if (runtime is "antigravity" or "agy") return 1;
            if (runtime is "cursor") return 2;

            var hostLocal = Environment.MachineName;
            if (!string.IsNullOrWhiteSpace(hostLocal))
            {
                if (string.Equals(hostLocal, config["OficinaIA:HostOficina1"], StringComparison.OrdinalIgnoreCase)) return 1;
                if (string.Equals(hostLocal, config["OficinaIA:HostOficina2"], StringComparison.OrdinalIgnoreCase)) return 2;
            }

            var agente = Directory.Exists(@"C:\AgenteConecta");
            var proyectos = Directory.Exists(@"D:\Proyectos");
            if (proyectos && !agente) return 1;
            if (agente && !proyectos) return 2;

            var tieneAgy = BuscarAgyCli() != null && Directory.Exists(@"D:\Proyectos\agentes");
            var tieneCursor = BuscarCursorCli() != null && (Directory.Exists(@"C:\ReposGithub") || Directory.Exists(@"C:\AgenteConecta"));
            if (tieneAgy && !tieneCursor) return 1;
            if (tieneCursor && !tieneAgy) return 2;

            return proyectos ? 1 : 2;
        }

        public static string Raiz(int id) => id == 2 ? @"C:\AgenteConecta" : @"D:\Proyectos";

        public static string Planes(int id)
        {
            var cands = id == 2
                ? new[]
                {
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\planes",
                    @"C:\AgenteConecta\AgentesConecta\agentes\planes",
                    @"C:\AgenteConecta\agentes\planes",
                    @"C:\AgenteConecta\Agentes\planes",
                    @"D:\Proyectos\agentes\planes"
                }
                : new[]
                {
                    @"D:\Proyectos\agentes\planes",
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\planes"
                };
            return cands.FirstOrDefault(Directory.Exists) ?? cands[0];
        }

        public static string ScriptsSql(int id)
        {
            var cands = id == 2
                ? new[]
                {
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\scripts-sql-pendientes",
                    @"C:\AgenteConecta\AgentesConecta\agentes\scripts-sql-pendientes",
                    @"C:\AgenteConecta\agentes\scripts-sql-pendientes",
                    @"C:\AgenteConecta\Agentes\scripts-sql-pendientes",
                    @"D:\Proyectos\agentes\scripts-sql-pendientes"
                }
                : new[]
                {
                    @"D:\Proyectos\agentes\scripts-sql-pendientes",
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\scripts-sql-pendientes"
                };
            return cands.FirstOrDefault(Directory.Exists) ?? cands[0];
        }

        public static string Plugin(int id)
        {
            var cands = id == 2
                ? new[]
                {
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\plugins\ecosistema-engrama",
                    @"C:\AgenteConecta\AgentesConecta\agentes\plugins\ecosistema-engrama",
                    @"C:\AgenteConecta\agentes\plugins\ecosistema-engrama",
                    @"C:\AgenteConecta\Agentes\plugins\ecosistema-engrama",
                    @"D:\Proyectos\agentes\plugins\ecosistema-engrama"
                }
                : new[]
                {
                    @"D:\Proyectos\agentes\plugins\ecosistema-engrama",
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\plugins\ecosistema-engrama"
                };
            return cands.FirstOrDefault(Directory.Exists) ?? cands[0];
        }

        public static string? Herramienta(int id, string scriptName)
        {
            var dirs = id == 2
                ? new[]
                {
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\herramientas",
                    @"C:\AgenteConecta\AgentesConecta\agentes\herramientas",
                    @"C:\AgenteConecta\agentes\herramientas",
                    @"C:\AgenteConecta\Agentes\herramientas",
                    @"D:\Proyectos\agentes\herramientas"
                }
                : new[]
                {
                    @"D:\Proyectos\agentes\herramientas",
                    @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\herramientas",
                    @"C:\AgenteConecta\agentes\herramientas"
                };
            foreach (var d in dirs)
            {
                var p = Path.Combine(d, scriptName);
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static bool EsRepoGit(string? dir) =>
            !string.IsNullOrWhiteSpace(dir)
            && Directory.Exists(dir)
            && (Directory.Exists(Path.Combine(dir, ".git")) || File.Exists(Path.Combine(dir, ".git")));

        /// <summary>
        /// Descubre todos los repositorios/carpetas de proyectos reales dentro de C:\AgenteConecta
        /// (Conecta, E2E, Metodologia, Core, Engrama) hasta 3 niveles de profundidad, priorizando raíces con .git.
        /// </summary>
        public static List<string> DescubrirCarpetasProyectosMagdaleno()
        {
            var resultado = new List<string>();
            var raiz = @"C:\AgenteConecta";
            if (!Directory.Exists(raiz))
                return resultado;

            var ignorarRaiz = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".worktrees", ".playwright-mcp", ".cursor", ".git", ".vs",
                "OficinaIA", "Oficina-IA-Conecta", "AgentesConecta", "Agentes", "agentes",
                "bin", "obj", "node_modules"
            };

            void Explorar(string dirActual, int profundidad)
            {
                if (profundidad > 3) return;
                if (EsRepoGit(dirActual) && !string.Equals(Path.GetFullPath(dirActual), Path.GetFullPath(raiz), StringComparison.OrdinalIgnoreCase))
                {
                    if (!EsRutaBloqueada(dirActual, 2))
                        resultado.Add(dirActual);
                    return;
                }

                string[] subdirs;
                try { subdirs = Directory.GetDirectories(dirActual); }
                catch { return; }

                foreach (var sub in subdirs)
                {
                    var nombre = Path.GetFileName(sub);
                    if (string.IsNullOrWhiteSpace(nombre) || nombre.StartsWith('.') || ignorarRaiz.Contains(nombre))
                        continue;
                    if (nombre.Contains("GeoConecta", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (EsRepoGit(sub))
                    {
                        if (!EsRutaBloqueada(sub, 2))
                            resultado.Add(sub);
                    }
                    else
                    {
                        Explorar(sub, profundidad + 1);
                        // Si no tenía sub-repos con .git adentro pero parece carpeta de proyecto (.sln/.csproj/index.html/package.json), registrarla también como respaldo
                        if (!resultado.Any(r => r.StartsWith(sub + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                        {
                            try
                            {
                                var pareceProyecto = Directory.EnumerateFiles(sub, "*.sln*", SearchOption.TopDirectoryOnly).Any()
                                    || Directory.EnumerateFiles(sub, "*.csproj", SearchOption.TopDirectoryOnly).Any()
                                    || File.Exists(Path.Combine(sub, "package.json"))
                                    || File.Exists(Path.Combine(sub, "index.html"));
                                if (pareceProyecto && !EsRutaBloqueada(sub, 2))
                                    resultado.Add(sub);
                            }
                            catch { }
                        }
                    }
                }
            }

            Explorar(raiz, 0);
            return resultado;
        }

        public static string ResolverRepositorioMagdaleno(string? codigoAgente, string? nombreProyecto, string? rutaDeclarada = null)
        {
            var cod = (codigoAgente ?? "").Trim().ToLowerInvariant();
            var proy = (nombreProyecto ?? "").Trim().ToLowerInvariant();

            if (cod == "agente-estratega-ia" || proy.Contains("transversal"))
                return Directory.Exists(@"C:\AgenteConecta\Metodologia") ? @"C:\AgenteConecta\Metodologia" : @"C:\AgenteConecta";

            if (cod.Contains("geoconecta") || proy.Contains("geo"))
                return "";

            // 1) Si rutaDeclarada está bajo C:\AgenteConecta y es un repo Git real, usarla directo
            if (!string.IsNullOrWhiteSpace(rutaDeclarada)
                && rutaDeclarada.StartsWith(@"C:\AgenteConecta", StringComparison.OrdinalIgnoreCase)
                && EsRepoGit(rutaDeclarada)
                && !EsRutaBloqueada(rutaDeclarada, 2))
            {
                return rutaDeclarada;
            }

            // 2) Autodescubrimiento inteligente dentro de C:\AgenteConecta (priorizando carpetas con .git)
            var descubiertos = DescubrirCarpetasProyectosMagdaleno();

            bool Coincide(string ruta)
            {
                var n = Path.GetFileName(ruta).ToLowerInvariant();
                var padre = (Path.GetFileName(Path.GetDirectoryName(ruta) ?? "") ?? "").ToLowerInvariant();
                var combo = $"{padre}/{n}";

                if (cod.Contains("landing") || proy.Contains("front") || proy.Contains("landing"))
                    return combo.Contains("front") || combo.Contains("landing");

                if (cod.Contains("conectacontrol") || proy.Contains("control"))
                    return combo.Contains("control");

                if (cod.Contains("conectanegocios") || (proy.Contains("negocio") && !proy.Contains("front") && !proy.Contains("landing")))
                    return combo.Contains("negocio") && !combo.Contains("front") && !combo.Contains("landing");

                if (cod.Contains("santiago") || proy.Contains("santiago"))
                    return combo.Contains("santiago");

                if (cod.Contains("qa") || proy.Contains("e2e") || proy.Contains("test") || proy.Contains("qa"))
                    return combo.Contains("e2e") || combo.Contains("pruebase2e") || combo.Contains("test");

                if (cod.Contains("plantilla") || proy.Contains("template") || proy.Contains("plantilla"))
                    return combo.Contains("template") || combo.Contains("plantilla");

                return false;
            }

            var conGit = descubiertos.FirstOrDefault(r => EsRepoGit(r) && Coincide(r));
            if (conGit != null) return conGit;

            var sinGit = descubiertos.FirstOrDefault(Coincide);
            if (sinGit != null) return sinGit;

            if (!string.IsNullOrWhiteSpace(rutaDeclarada) && Directory.Exists(rutaDeclarada) && !EsRutaBloqueada(rutaDeclarada, 2))
                return rutaDeclarada;

            return "";
        }

        public static bool EsRutaBloqueada(string ruta, int oficina)
        {
            if (string.IsNullOrWhiteSpace(ruta)) return true;
            var full = Path.GetFullPath(ruta);
            if (full.IndexOf(@"\OficinaIA\", StringComparison.OrdinalIgnoreCase) >= 0
                || full.EndsWith(@"\OficinaIA", StringComparison.OrdinalIgnoreCase)
                || full.IndexOf(@"\Oficina-IA-Conecta", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            // GeoConecta pertenece a Oficina 1 (Alan); en Oficina 2 (Magdaleno) es solo lectura / bloqueado para escritura
            if (oficina == 2 && full.IndexOf("GeoConecta", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (oficina == 2)
            {
                if (full.StartsWith(@"D:\Proyectos", StringComparison.OrdinalIgnoreCase))
                    return true;
                return !full.StartsWith(@"C:\AgenteConecta", StringComparison.OrdinalIgnoreCase);
            }

            return full.StartsWith(@"C:\AgenteConecta", StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(@"C:\ReposGithub", StringComparison.OrdinalIgnoreCase)
                || !full.StartsWith(@"D:\Proyectos", StringComparison.OrdinalIgnoreCase);
        }

        public static string? BuscarAgyCli()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var cand in new[]
            {
                Path.Combine(home, ".gemini", "bin", "agy.exe"),
                Path.Combine(localApp, "agy", "bin", "agy.exe")
            })
            {
                if (File.Exists(cand)) return cand;
            }
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (var n in new[] { "agy.exe", "agy.cmd", "agy" })
                {
                    var cand = Path.Combine(dir.Trim(), n);
                    if (File.Exists(cand)) return cand;
                }
            }
            return null;
        }

        public static string? BuscarCursorCli()
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (var n in new[] { "cursor-agent.cmd", "cursor-agent.exe", "cursor-agent.ps1", "agent.cmd", "agent.exe" })
                {
                    var cand = Path.Combine(dir.Trim(), n);
                    if (File.Exists(cand)) return cand;
                }
            }
            var localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (var cand in new[]
            {
                Path.Combine(localApp, "cursor-agent", "cursor-agent.cmd"),
                Path.Combine(localApp, "cursor-agent", "agent.cmd"),
                Path.Combine(localApp, "cursor-agent", "cursor-agent.ps1"),
                Path.Combine(localApp, "Programs", "cursor", "resources", "app", "bin", "cursor-agent.cmd"),
                Path.Combine(localApp, "cursor-agent", "cursor-agent.exe"),
                Path.Combine(localApp, "cursor-agent", "agent.exe")
            })
            {
                if (File.Exists(cand)) return cand;
            }
            var roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Cursor", "User", "globalStorage", "anysphere.cursor-agent-worker", "agent-cli", ".local", "share", "cursor-agent", "versions");
            if (Directory.Exists(roaming))
            {
                var ps1 = Directory.EnumerateFiles(roaming, "cursor-agent.ps1", SearchOption.AllDirectories).OrderByDescending(x => x).FirstOrDefault();
                if (ps1 != null) return ps1;
            }
            return null;
        }

        /// <summary>
        /// cursor-agent.cmd reinterpreta la línea con cmd.exe y corta el prompt en el primer salto de línea.
        /// El .ps1 hermano recibe el argumento completo.
        /// </summary>
        public static (string Exe, string[] Prefijo) LanzamientoCursor(string cli)
        {
            var ps1 = cli;
            if (cli.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
            {
                var hermano = Path.Combine(Path.GetDirectoryName(cli) ?? "", Path.GetFileNameWithoutExtension(cli) + ".ps1");
                if (File.Exists(hermano)) ps1 = hermano;
            }

            if (ps1.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
                return ("powershell.exe", new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", ps1 });

            return (cli, Array.Empty<string>());
        }

        /// <summary>
        /// El plan maestro necesita el markdown en stdout. powershell.exe reempaqueta esa salida y la oficina la pierde.
        /// node.exe + index.js entrega el documento completo.
        /// </summary>
        public static (string Exe, string[] Prefijo) LanzamientoCursorNodo(string cli)
        {
            var raiz = Path.GetDirectoryName(cli) ?? "";
            if (raiz.Contains($"{Path.DirectorySeparatorChar}versions{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                raiz = Directory.GetParent(raiz)?.Parent?.FullName ?? raiz;

            var versions = Path.Combine(raiz, "versions");
            if (!Directory.Exists(versions))
                return LanzamientoCursor(cli);

            string? elegido = null;
            var mejor = 0;
            foreach (var dir in Directory.GetDirectories(versions))
            {
                var nombre = Path.GetFileName(dir);
                var fecha = nombre.Split('-')[0].Split('.');
                if (fecha.Length != 3) continue;
                if (!int.TryParse(fecha[0], out var anio) || !int.TryParse(fecha[1], out var mes) || !int.TryParse(fecha[2], out var dia))
                    continue;
                var marca = anio * 10000 + mes * 100 + dia;
                var node = Path.Combine(dir, "node.exe");
                var index = Path.Combine(dir, "index.js");
                if (marca >= mejor && File.Exists(node) && File.Exists(index))
                {
                    mejor = marca;
                    elegido = dir;
                }
            }

            if (elegido == null)
                return LanzamientoCursor(cli);

            return (Path.Combine(elegido, "node.exe"), new[] { Path.Combine(elegido, "index.js") });
        }
    }

    /// <summary>
    /// Patrulla en solo lectura la oficina de esta PC. Una propuesta por ciclo, con enfriamiento, y el correo sale por Brevo.
    /// La oficina 2 no lanza el runner: lo reclama iniciar_puente_magdaleno.ps1.
    /// </summary>
    public sealed class OfiaCampusPatrolHostedService : BackgroundService
    {
        public const int MinutosEnfriamiento = 30;
        private readonly OfiaCampusStore _store;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _config;
        private readonly ILogger<OfiaCampusPatrolHostedService> _log;

        public OfiaCampusPatrolHostedService(
            OfiaCampusStore store,
            IServiceScopeFactory scopeFactory,
            IConfiguration config,
            ILogger<OfiaCampusPatrolHostedService> log)
        {
            _store = store;
            _scopeFactory = scopeFactory;
            _config = config;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(8), stoppingToken);
            var oficina = OfiaPcLocal.Id(_config);
            _log.LogInformation("Patrulla OFIA de la oficina {Oficina} sobre {Raiz}.", oficina, OfiaPcLocal.Raiz(oficina));

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await PatrullarAsync(oficina, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning("Patrulla OFIA detenida en este ciclo: {Mensaje}", ex.Message);
                }

                await Task.Delay(TimeSpan.FromSeconds(80), stoppingToken);
            }
        }

        private async Task PatrullarAsync(int oficina, CancellationToken ct)
        {
            if (OfiaCampusSql.Cadena(_config) == null)
            {
                _log.LogInformation("Sin cadena EngramaCloudConnection. La patrulla no escribe OFIA.");
                return;
            }

            await _store.RefrescarSiCambioAsync();
            if (_store.PeekReclamo(oficina) > 0)
                _log.LogInformation("Folio en APROBADO_EN_COLA de la oficina {Oficina}. Lo ejecuta OfiaEjecucionQaHostedService en esta PC.", oficina);

            if (await _store.EnfriamientoActivoAsync(oficina, MinutosEnfriamiento))
            {
                _log.LogInformation("Oficina {Oficina} en enfriamiento de {Minutos} min. No se crea otra propuesta.", oficina, MinutosEnfriamiento);
                return;
            }

            var hallazgo = await BuscarHallazgoAsync(oficina);
            if (hallazgo == null)
            {
                _store.MarcarSinHallazgo(oficina);
                _log.LogInformation("Oficina {Oficina} sin hallazgo nuevo.", oficina);
                return;
            }

            var agente = _store.AgentePorCodigo(oficina, hallazgo.CodigoAgente);
            if (agente == null || agente.iIdAgente <= 0)
                return;

            await _store.ActualizarRutaAsync(oficina, agente.vchCodigoAgente, hallazgo.Repo);
            var rutaPlan = GuardarPlan(oficina, hallazgo);
            var prop = _store.CrearPropuesta(oficina, agente.vchCodigoAgente, hallazgo.Titulo, hallazgo.Resumen, "PLAN_MAESTRO", oficina);
            prop.vchCategoria = hallazgo.Categoria;
            prop.vchSeveridad = hallazgo.Severidad;
            prop.nvchProyecto = hallazgo.Proyecto;
            prop.nvchPlanMaestroMarkdown = hallazgo.Plan;
            prop.nvchRutaArchivoPlan = rutaPlan;
            prop.vchHuellaDeduplicacion = hallazgo.Huella;

            var token = await _store.PersistirPropuestaNuevaAsync(prop);
            await _store.MoverAgenteAsync(oficina, agente.vchCodigoAgente, "OFICINA_PATRON", "WAITING_APPROVAL",
                $"Dejé {prop.vchFolio} en la oficina de {Dueno(oficina)}.");

            var correos = _store.CorreosDe(oficina);
            if (correos.Count == 0)
            {
                _log.LogWarning("La propuesta {Folio} quedó en OFIA, pero la oficina {Oficina} no tiene correo activo en OFIA.OficinaCorreo.", prop.vchFolio, oficina);
                return;
            }

            using var scope = _scopeFactory.CreateScope();
            var email = scope.ServiceProvider.GetRequiredService<BossSmtpNotificationService>();
            var url = _store.ResolverUrlPublica(_config, oficina);
            var enviado = false;
            foreach (var correo in correos)
            {
                ct.ThrowIfCancellationRequested();
                var resultado = await email.EnviarPropuestaAlPatronAsync(
                    correo, Dueno(oficina), url, prop.vchFolio, prop.nvchNombreAgente, prop.nvchProyecto,
                    prop.vchCategoria, prop.vchSeveridad, prop.nvchTitulo, prop.nvchResumenEjecutivo, token ?? "");
                if (resultado.Ok)
                {
                    enviado = true;
                    _log.LogInformation("Correo de {Folio} enviado a la oficina {Oficina}.", prop.vchFolio, oficina);
                }
                else
                {
                    _log.LogWarning("La propuesta {Folio} quedó guardada. El correo no salió: {Mensaje}", prop.vchFolio, resultado.Message);
                }
            }

            if (enviado)
                await _store.MarcarCorreoEnviadoAsync(prop.iIdPropuesta);
        }

        private async Task<Hallazgo?> BuscarHallazgoAsync(int oficina)
        {
            foreach (var repo in Repos(oficina))
            {
                var codigo = CodigoAgente(oficina, repo);
                if (codigo == null) continue;
                var agente = _store.AgentePorCodigo(oficina, codigo);
                if (agente == null || agente.bSoloLectura || agente.iIdAgente <= 0) continue;

                var hallazgo = Inspeccionar(repo, codigo);
                if (hallazgo == null) continue;
                if (await _store.HuellaOcupadaAsync(oficina, codigo, hallazgo.Huella))
                    continue;
                return hallazgo;
            }

            return null;
        }

        private static IEnumerable<string> Repos(int oficina)
        {
            if (oficina == 2)
            {
                foreach (var dir in OfiaPcLocal.DescubrirCarpetasProyectosMagdaleno())
                {
                    yield return dir;
                }
                yield break;
            }

            if (!Directory.Exists(@"D:\Proyectos")) yield break;
            foreach (var dir in Directory.GetDirectories(@"D:\Proyectos"))
            {
                var nombre = Path.GetFileName(dir);
                if (nombre.StartsWith('.') || nombre.Equals("agentes", StringComparison.OrdinalIgnoreCase) || nombre.Equals("node_modules", StringComparison.OrdinalIgnoreCase))
                    continue;
                yield return dir;
            }
        }

        private static string? CodigoAgente(int oficina, string repo)
        {
            var nombre = Path.GetFileName(repo);
            if (nombre.Contains("Geo", StringComparison.OrdinalIgnoreCase)) return null;
            if (nombre.Contains("Control", StringComparison.OrdinalIgnoreCase)) return "agente-conectacontrol";
            if (nombre.Contains("Front", StringComparison.OrdinalIgnoreCase) || nombre.Contains("Landing", StringComparison.OrdinalIgnoreCase))
                return "agente-conectalanding";
            if (nombre.Contains("Negocio", StringComparison.OrdinalIgnoreCase)) return "agente-conectanegocios";
            if (nombre.Contains("Santiago", StringComparison.OrdinalIgnoreCase)) return "agente-santiagoia";
            if (nombre.Contains("E2E", StringComparison.OrdinalIgnoreCase) || nombre.Contains("e2e", StringComparison.OrdinalIgnoreCase))
                return "agente-qa-e2e";
            if (nombre.Contains("Plantilla", StringComparison.OrdinalIgnoreCase) || nombre.Contains("Template", StringComparison.OrdinalIgnoreCase))
                return "agente-plantilla";
            return oficina == 1 ? "agente-estratega-ia" : null;
        }

        private static Hallazgo? Inspeccionar(string repo, string codigo)
        {
            var proyecto = Path.GetFileName(repo);
            if (!File.Exists(Path.Combine(repo, "README.md")) && !File.Exists(Path.Combine(repo, "README.md".ToLowerInvariant())))
            {
                return Hallazgo.Crear(repo, proyecto, codigo, "readme",
                    $"Documentar {proyecto}",
                    $"{proyecto} no tiene README.md en la raíz. Conviene un párrafo de qué es y cómo se corre, sin secretos.",
                    "BAJA", "MEJORA_PRO");
            }

            foreach (var csproj in Enumerar(repo, "*.csproj", 8))
            {
                string texto;
                try { texto = File.ReadAllText(csproj); }
                catch { continue; }
                if (texto.Contains("<Nullable>enable</Nullable>", StringComparison.OrdinalIgnoreCase))
                    continue;
                var rel = Path.GetRelativePath(repo, csproj);
                return Hallazgo.Crear(repo, proyecto, codigo, "nullable:" + rel,
                    $"Activar nullable en {rel}",
                    $"{rel} no declara <Nullable>enable</Nullable>. El plan es activarlo y corregir solo las advertencias que aparezcan en ese proyecto.",
                    "MEDIA", "MEJORA_PRO");
            }

            foreach (var fuente in Enumerar(repo, "*.cs", 25))
            {
                var lineas = LeerLineas(fuente, 150);
                for (var i = 0; i < lineas.Count; i++)
                {
                    var linea = lineas[i];
                    if (linea.Contains("Password", StringComparison.OrdinalIgnoreCase) || linea.Contains("ConnectionString", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (linea.Contains("TODO", StringComparison.Ordinal) || linea.Contains("FIXME", StringComparison.Ordinal))
                    {
                        var rel = Path.GetRelativePath(repo, fuente);
                        return Hallazgo.Crear(repo, proyecto, codigo, $"todo:{rel}:{i + 1}",
                            $"Pendiente en {rel}:{i + 1}",
                            $"Hay un pendiente marcado en {rel}, línea {i + 1}. El plan es resolver ese comentario sin cambiar el contrato público.",
                            "MEDIA", "MEJORA_PRO");
                    }
                }
            }

            return null;
        }

        private static List<string> Enumerar(string repo, string patron, int tope)
        {
            var lista = new List<string>();
            try
            {
                foreach (var archivo in Directory.EnumerateFiles(repo, patron, SearchOption.AllDirectories))
                {
                    if (archivo.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                        || archivo.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                        || archivo.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                        || archivo.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                        continue;
                    lista.Add(archivo);
                    if (lista.Count >= tope) break;
                }
            }
            catch
            {
            }

            return lista;
        }

        private static List<string> LeerLineas(string archivo, int tope)
        {
            var lista = new List<string>();
            try
            {
                foreach (var linea in File.ReadLines(archivo))
                {
                    lista.Add(linea);
                    if (lista.Count >= tope) break;
                }
            }
            catch
            {
            }

            return lista;
        }

        private static string GuardarPlan(int oficina, Hallazgo hallazgo)
        {
            try
            {
                var dir = Path.Combine(OfiaPcLocal.Planes(oficina), hallazgo.Proyecto);
                Directory.CreateDirectory(dir);
                var slug = new string(hallazgo.Proyecto.Where(char.IsLetterOrDigit).ToArray());
                if (string.IsNullOrWhiteSpace(slug)) slug = "plan";
                var path = Path.Combine(dir, $"PLAN-{DateTime.UtcNow:yyyyMMddHHmmss}-{slug}.md");
                File.WriteAllText(path, hallazgo.Plan);
                return path;
            }
            catch
            {
                return "";
            }
        }

        private static string Dueno(int oficina) => oficina == 1 ? "Alan" : "Magdaleno";

        private sealed class Hallazgo
        {
            public string Repo { get; init; } = "";
            public string Proyecto { get; init; } = "";
            public string CodigoAgente { get; init; } = "";
            public string Huella { get; init; } = "";
            public string Titulo { get; init; } = "";
            public string Resumen { get; init; } = "";
            public string Plan { get; init; } = "";
            public string Severidad { get; init; } = "MEDIA";
            public string Categoria { get; init; } = "MEJORA_PRO";

            public static Hallazgo Crear(string repo, string proyecto, string codigo, string clave, string titulo, string resumen, string severidad, string categoria)
            {
                var plan = $"# {titulo}\n\nProyecto: {proyecto}\nRepo (solo lectura en la patrulla): {repo}\n\n{resumen}\n\nNo incluye secretos ni cadenas de conexión.\n";
                return new Hallazgo
                {
                    Repo = repo,
                    Proyecto = proyecto,
                    CodigoAgente = codigo,
                    Huella = OfiaCampusSql.Sha(clave + "|" + repo),
                    Titulo = titulo.Length > 240 ? titulo[..240] : titulo,
                    Resumen = resumen,
                    Plan = plan,
                    Severidad = severidad,
                    Categoria = categoria
                };
            }
        }
    }
}
