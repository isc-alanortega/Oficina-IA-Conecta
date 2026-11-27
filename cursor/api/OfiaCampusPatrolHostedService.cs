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

            var agente = Directory.Exists(@"C:\AgenteConecta");
            var proyectos = Directory.Exists(@"D:\Proyectos");
            if (agente && !proyectos) return 2;
            if (proyectos && !agente) return 1;
            return agente ? 2 : 1;
        }

        public static string Raiz(int id) => id == 2 ? @"C:\AgenteConecta" : @"D:\Proyectos";

        public static string Planes(int id) => id == 2
            ? @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\planes"
            : @"D:\Proyectos\agentes\planes";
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
            var url = _config["OficinaIA:UrlPublica"] ?? "http://localhost:5180";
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

        private async Task DispararRunnerAlanAsync(CancellationToken ct)
        {
            var id = _store.PeekReclamo(1);
            if (id <= 0) return;
            if (!await _store.TryReclamarSqlAsync(1, id)) return;
            var claim = _store.Reclamar(1) ?? _store.PropuestaPorId(id);
            if (claim == null) return;

            var runner = new[]
            {
                @"D:\Proyectos\agentes\herramientas\ejecutar_orden_agy.py",
                @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\herramientas\ejecutar_orden_agy.py"
            }.FirstOrDefault(File.Exists);
            if (runner == null)
            {
                _log.LogWarning("No está ejecutar_orden_agy.py. El folio {Folio} quedó en PROGRAMANDO_WORKTREE.", claim.vchFolio);
                return;
            }

            var plan = Path.Combine(Path.GetTempPath(), $"plan_{claim.vchFolio}.md");
            await File.WriteAllTextAsync(plan, claim.nvchPlanMaestroMarkdown ?? "", ct);
            var secreto = _config["OficinaIA:BridgeSharedSecret"] ?? "";
            var args = $"\"{runner}\" --propuesta-id {claim.iIdPropuesta} --folio \"{claim.vchFolio}\" --agente \"{claim.vchCodigoAgente}\" --proyecto \"{claim.nvchProyecto}\" --titulo \"{(claim.nvchTitulo ?? "").Replace("\"", "'")}\" --plan-file \"{plan}\" --nota-patron \"{(claim.nvchNotaPatron ?? "").Replace("\"", "'")}\" --api-url \"http://localhost:5180\" --bridge-secret \"{secreto}\" --cli agy";
            Process.Start(new ProcessStartInfo("python", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            _log.LogInformation("Runner de la oficina 1 lanzado para {Folio}.", claim.vchFolio);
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
                var conecta = @"C:\AgenteConecta\Conecta";
                if (Directory.Exists(conecta))
                {
                    foreach (var dir in Directory.GetDirectories(conecta))
                    {
                        var nombre = Path.GetFileName(dir);
                        if (nombre.Contains("Geo", StringComparison.OrdinalIgnoreCase)) continue;
                        yield return dir;
                    }
                }

                if (Directory.Exists(@"C:\AgenteConecta\E2E"))
                    yield return @"C:\AgenteConecta\E2E";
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
