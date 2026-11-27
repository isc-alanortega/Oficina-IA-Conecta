using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Arma un Plan Maestro Engrama a partir de la idea corta, las reglas del plugin,
    /// el repositorio local y un SELECT de solo lectura. No escribe CNIA, SCIA, GCIA ni CCIA.
    /// </summary>
    internal static class OfiaPlanMaestro
    {
        private static string Plugin(int oficina) => oficina == 2
            ? @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\plugins\ecosistema-engrama"
            : @"D:\Proyectos\agentes\plugins\ecosistema-engrama";

        public sealed record Resultado(string Resumen, string Markdown, string RutaPlan, string RutaSql, bool UsoIa);

        public static async Task<Resultado> ArmarAsync(IConfiguration config, OfiaOrdenCruda orden, int oficina, CancellationToken ct)
        {
            var idea = Idea(orden);
            var modalidad = Modalidad(orden.nvchPlan);
            var proyecto = string.IsNullOrWhiteSpace(orden.nvchProyecto) ? "Proyecto" : orden.nvchProyecto.Trim();
            var repo = ResolverRepo(orden.nvchRutaRepositorio, proyecto, oficina);
            var esquema = ResolverEsquema(orden.vchEsquema, proyecto);
            var reglas = LeerReglas(orden.vchCodigoAgente, oficina);
            var archivos = InspeccionarRepo(repo, oficina);
            var objetos = await LeerEsquemaAsync(config, esquema, ct);
            var deVersion = EsVersion(idea);
            var sql = BorradorSql(proyecto, esquema, deVersion);
            var local = Redactar(orden, idea, modalidad, proyecto, repo, esquema, reglas, archivos, objetos, sql, deVersion);
            var ia = await PedirIaAsync(local, ct);
            var markdown = string.IsNullOrWhiteSpace(ia) ? local : CompletarConHallazgos(ia, local);
            var usoIa = !string.IsNullOrWhiteSpace(ia);
            var resumen = ResumenDe(idea, proyecto, esquema, deVersion, usoIa);
            var ruta = Guardar(OfiaPcLocal.Planes(oficina), proyecto, Slug(orden.nvchTitulo), markdown);
            var rutaSql = "";
            if (!string.IsNullOrWhiteSpace(sql))
                rutaSql = Guardar(Scripts(oficina), proyecto, Slug(orden.nvchTitulo), sql, ".sql");
            if (!string.IsNullOrWhiteSpace(rutaSql))
                markdown += $"\n\nScript SQL pendiente (no ejecutado): `{rutaSql}`\n";
            if (!string.IsNullOrWhiteSpace(ruta))
                File.WriteAllText(ruta, markdown, Encoding.UTF8);
            return new Resultado(resumen, markdown, ruta, rutaSql, usoIa);
        }

        private static string Idea(OfiaOrdenCruda orden)
        {
            var crudo = orden.nvchPlan ?? "";
            if (crudo.Contains("El plan no viaja", StringComparison.Ordinal))
                return (orden.nvchIdea ?? "").Trim();
            var cuerpo = Regex.Replace(crudo, @"^modalidad:\S+\s*", "", RegexOptions.IgnoreCase).Trim();
            return string.IsNullOrWhiteSpace(cuerpo) ? (orden.nvchIdea ?? "").Trim() : cuerpo;
        }

        private static string Modalidad(string plan)
        {
            var m = Regex.Match(plan ?? "", @"modalidad:(\S+)", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "PLAN_MAESTRO";
        }

        private static bool EsVersion(string idea) =>
            Regex.IsMatch(idea ?? "", "versi[oó]n|vercion|etiqueta|semver|1\\.0\\.0", RegexOptions.IgnoreCase);

        private static string ResolverRepo(string ruta, string proyecto, int oficina)
        {
            if (RutaLocal(ruta, oficina)) return ruta;
            var raizBusqueda = oficina == 2 ? @"C:\AgenteConecta\Conecta" : @"D:\Proyectos";
            if (!Directory.Exists(raizBusqueda)) return "";
            foreach (var dir in Directory.GetDirectories(raizBusqueda))
            {
                var nombre = Path.GetFileName(dir);
                if (nombre.StartsWith('.') || nombre.Equals("agentes", StringComparison.OrdinalIgnoreCase)) continue;
                var compacto = proyecto.Replace(" ", "");
                if (nombre.Equals(proyecto, StringComparison.OrdinalIgnoreCase)
                    || nombre.Contains(compacto, StringComparison.OrdinalIgnoreCase)
                    || compacto.Contains(nombre, StringComparison.OrdinalIgnoreCase))
                    return dir;
            }
            return "";
        }

        private static bool RutaLocal(string ruta, int oficina)
        {
            if (string.IsNullOrWhiteSpace(ruta) || !Directory.Exists(ruta)) return false;
            var prefijo = oficina == 2 ? @"C:\AgenteConecta" : @"D:\Proyectos";
            return ruta.StartsWith(prefijo, StringComparison.OrdinalIgnoreCase)
                && ruta.IndexOf("GeoConecta", StringComparison.OrdinalIgnoreCase) < 0
                && ruta.IndexOf(@"\OficinaIA\", StringComparison.OrdinalIgnoreCase) < 0;
        }

        private static string ResolverEsquema(string declarado, string proyecto)
        {
            var limpio = (declarado ?? "").Trim().Trim('[', ']');
            if (Regex.IsMatch(limpio, "^[A-Za-z]{2,8}$")) return limpio.ToUpperInvariant();
            if (proyecto.Contains("Control", StringComparison.OrdinalIgnoreCase)) return "CCIA";
            if (proyecto.Contains("Negocio", StringComparison.OrdinalIgnoreCase)) return "CNIA";
            if (proyecto.Contains("Santiago", StringComparison.OrdinalIgnoreCase)) return "SCIA";
            if (proyecto.Contains("Geo", StringComparison.OrdinalIgnoreCase)) return "GCIA";
            return "";
        }

        private static string LeerReglas(string codigo, int oficina)
        {
            var partes = new List<string>();
            var basePlugin = Plugin(oficina);
            var estratega = Path.Combine(basePlugin, "agents", "agente-estratega-ia.md");
            var skill = Path.Combine(basePlugin, "skills", "plan-maestro-engrama", "SKILL.md");
            var propio = Path.Combine(basePlugin, "agents", codigo + ".md");
            partes.Add(File.Exists(estratega) ? "Leído agents/agente-estratega-ia.md" : "No está agents/agente-estratega-ia.md");
            partes.Add(File.Exists(skill) ? "Leído skills/plan-maestro-engrama/SKILL.md" : "No está la skill plan-maestro-engrama");
            partes.Add(File.Exists(propio)
                ? $"Leído agents/{codigo}.md"
                : $"No hay agents/{codigo}.md en el plugin; el plan se apoya en el repo real y en el estratega.");
            return string.Join("\n", partes.Select(p => "- " + p));
        }

        private static List<string> InspeccionarRepo(string repo, int oficina)
        {
            var hallados = new List<string>();
            if (string.IsNullOrWhiteSpace(repo) || !Directory.Exists(repo))
            {
                hallados.Add($"No se encontró el repositorio bajo {(oficina == 2 ? @"C:\AgenteConecta\Conecta" : @"D:\Proyectos")}.");
                return hallados;
            }
            hallados.Add("Raíz: `" + repo + "`");
            foreach (var dir in Directory.GetDirectories(repo).Select(Path.GetFileName).Where(n => n != null && !n.StartsWith('.')).Take(8))
                hallados.Add("Carpeta: `" + dir + "`");
            foreach (var archivo in Buscar(repo, "*.csproj").Take(6))
            {
                var rel = Path.GetRelativePath(repo, archivo);
                var texto = LeerCabeza(archivo, 40);
                var version = texto.Contains("<Version>", StringComparison.OrdinalIgnoreCase) ? "declara Version" : "no declara <Version>";
                hallados.Add($"`{rel}` ({version})");
            }
            var layout = Buscar(repo, "MainLayout.razor").FirstOrDefault();
            if (layout != null)
                hallados.Add("Barra superior: `" + Path.GetRelativePath(repo, layout) + "` (MudAppBar, marca junto al logo).");
            var toolbar = Buscar(repo, "ToolbarSuperior.razor").FirstOrDefault();
            if (toolbar != null)
                hallados.Add("La barra de pestañas `" + Path.GetRelativePath(repo, toolbar) + "` no es el encabezado de la app.");
            return hallados;
        }

        private static IEnumerable<string> Buscar(string raiz, string patron)
        {
            var pila = new Stack<string>();
            pila.Push(raiz);
            var vistos = 0;
            while (pila.Count > 0 && vistos < 400)
            {
                var dir = pila.Pop();
                string[] hijos;
                try { hijos = Directory.GetDirectories(dir); }
                catch { continue; }
                foreach (var hijo in hijos)
                {
                    var nombre = Path.GetFileName(hijo);
                    if (nombre is "bin" or "obj" or "node_modules" or ".git") continue;
                    pila.Push(hijo);
                }
                string[] archivos;
                try { archivos = Directory.GetFiles(dir, patron); }
                catch { continue; }
                foreach (var archivo in archivos)
                {
                    vistos++;
                    yield return archivo;
                }
            }
        }

        private static string LeerCabeza(string path, int lineas)
        {
            try
            {
                return string.Join('\n', File.ReadLines(path).Take(lineas));
            }
            catch
            {
                return "";
            }
        }

        private static async Task<string> LeerEsquemaAsync(IConfiguration config, string esquema, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(esquema)) return "Este proyecto no tiene esquema SQL de negocio.";
            var cs = OfiaCampusSql.Cadena(config);
            if (cs == null) return $"Esquema [{esquema}] no consultado: no hay cadena.";
            try
            {
                var builder = new SqlConnectionStringBuilder(cs) { ApplicationIntent = ApplicationIntent.ReadOnly };
                await using var conn = new SqlConnection(builder.ConnectionString);
                await conn.OpenAsync(ct);
                const string sql = @"
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
SELECT TOP 14 'TABLA ' + t.name
FROM sys.tables t INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
WHERE s.name = @S
ORDER BY t.name;
SELECT TOP 10 'SP ' + p.name
FROM sys.procedures p INNER JOIN sys.schemas s ON p.schema_id = s.schema_id
WHERE s.name = @S AND (p.name LIKE 'spGet%' OR p.name LIKE 'spSave%')
ORDER BY p.name;";
                await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
                cmd.Parameters.AddWithValue("@S", esquema);
                var items = new List<string>();
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) items.Add(r.GetString(0));
                if (await r.NextResultAsync(ct))
                    while (await r.ReadAsync(ct)) items.Add(r.GetString(0));
                return items.Count == 0 ? $"Esquema [{esquema}] sin objetos visibles." : string.Join("\n", items.Select(x => "- " + x));
            }
            catch
            {
                return $"Esquema [{esquema}] no se pudo leer en este ciclo. El plan no inventa columnas.";
            }
        }

        private static string BorradorSql(string proyecto, string esquema, bool version)
        {
            if (!version || esquema != "CCIA") return "";
            return $@"-- Pendiente de revisión humana. El agente NO lo ejecuta.
-- Proyecto: {proyecto}. Esquema {esquema}. Clave no secreta.
-- Revisa CCIA.spSaveConfiguracionSistema antes de correr esto a mano.

IF NOT EXISTS (SELECT 1 FROM CCIA.ConfiguracionSistema WHERE vchClave = N'app.version')
    INSERT INTO CCIA.ConfiguracionSistema
        (vchClave, vchCategoria, vchNombre, vchDescripcion, vchTipo, nvchValor, bSecreto, iOrden, dtFecha)
    VALUES
        (N'app.version', N'App', N'Versión publicada', N'Semver visible en la barra. No es un secreto.', N'string', N'1.0.0', 0, 1, SYSUTCDATETIME());
";
        }

        private static string Redactar(
            OfiaOrdenCruda orden, string idea, string modalidad, string proyecto, string repo, string esquema,
            string reglas, List<string> archivos, string objetos, string sql, bool version)
        {
            var mejora = version
                ? @"La etiqueta no puede ser un texto fijo en el Razor. Tiene que salir de una versión semántica (`MAJOR.MINOR.PATCH`) que empiece en `1.0.0` y suba en cada publicación:
- PATCH cuando el cambio corrige sin tocar contratos.
- MINOR cuando hay función nueva compatible.
- MAJOR cuando se rompe un contrato o un flujo que el usuario ya conoce.
La barra muestra la versión publicada, con tooltip del ensamblado. Si falta la clave, muestra `1.0.0` y el tooltip dice que es la versión de desarrollo. Nunca pinta una fila con `bSecreto = 1`.

Casos borde: valor vacío, valor que no cumple `^\d+\.\d+\.\d+$`, la etiqueta visible también sin sesión, un texto largo que no empuje el logo, y contraste sobre `modern-appbar`."
                : @"El estratega convierte la frase en un flujo con estado vacío, validación antes de guardar, permiso de quien puede usarlo, y una prueba del camino feliz y de un caso borde (dato vacío, sin permiso, o lista sin filas). No se amplía el alcance a otra pantalla.";

            var diseno = version
                ? $@"La barra ya existe en `MainLayout.razor` (`MudAppBar`, texto ""Conecta Control"" junto al logo). Ahí va un `MudChip` denso, `data-testid=""app-version""`, a la derecha de la marca y antes de los botones de sesión. `ToolbarSuperior.razor` es la barra de pestañas: no es el lugar.

Dos fuentes, una sola etiqueta:
1. `<Version>1.0.0</Version>` en `ConectaControl.PWA.csproj` (hoy no declara `<Version>`). El cliente lee `AssemblyInformationalVersion`.
2. `CCIA.ConfiguracionSistema` con `vchClave = app.version`, `bSecreto = 0`, leída con el `spGetConfiguracionSistema` que ya existe. Esa es la versión publicada. Al publicar se actualiza la clave y el número del csproj al mismo semver. El chip prefiere la clave de BD y, si no responde, el ensamblado.

No hace falta tabla nueva. `ConfiguracionSistema` ya tiene `vchClave`, `nvchValor`, `vchTipo` y `bSecreto`."
                : $@"Se respeta lo que ya existe en `{proyecto}` y solo se agregan los contratos que la idea necesita. El esquema de trabajo es `{(string.IsNullOrWhiteSpace(esquema) ? "ninguno" : esquema)}`.";

            var sqlPaso = string.IsNullOrWhiteSpace(sql)
                ? "Si más adelante hace falta SQL, el script queda en `scripts-sql-pendientes` y no se ejecuta desde la oficina."
                : "El borrador para `app.version = 1.0.0` queda en `scripts-sql-pendientes`. No se ejecutó. Lo corre Magdaleno cuando apruebe el plan.";

            return $@"# PLAN MAESTRO — {orden.nvchTitulo}

- **Folio:** `{orden.vchFolio}`
- **Proyecto:** `{proyecto}`
- **Repo (solo lectura en la patrulla):** `{(string.IsNullOrWhiteSpace(repo) ? "no resuelto" : repo)}`
- **Esquema (solo lectura):** `{(string.IsNullOrWhiteSpace(esquema) ? "N/A" : esquema)}`
- **Agente:** `{orden.vchCodigoAgente}` ({orden.nvchNombreAgente}) + `agente-estratega-ia`
- **Modalidad:** `{modalidad}`
- **Fecha:** {DateTime.Now:yyyy-MM-dd HH:mm}

## 1. Objetivo y mejoras pro

Idea original del patrón:

> {idea}

{mejora}

## 2. Diseño de base de datos

{diseno}

Objetos reales leídos (solo nombres, sin valores):

{objetos}

{sqlPaso}

## 3. Contratos en `.Share`

{(version ? @"- `AppVersion` en `Objects`: `nvchVersion`, `nvchOrigen` (`bd` o `ensamblado`), `bValida`.
- `DtoGetAppVersion` sin filtros secretos. No viaja `bSecreto` ni el `nvchValor` de otras claves.
- Comentario XML `///` en cada propiedad." : @"- Un objeto de dominio y un DTO de entrada en `.Share`, con XML `///`.
- El DTO no lleva cadenas de conexión ni secretos.")}

## 4. Capas backend Engrama

{(version ? $@"1. **SQL pendiente:** {sqlPaso}
2. **Repository:** el repositorio que ya usa `const string Schema = ""{esquema}""` llama a `spGetConfiguracionSistema` y se queda solo con la clave `app.version`.
3. **Domain:** valida el semver. Si no cumple, responde `1.0.0` con `bValida = false` y un `vchMessage` claro. `MapperHelper` + `IResponseHelper`.
4. **Controller:** `[Route(""api/[controller]"")]` y `[HttpPost(""PostGetAppVersion"")]`. El DTO va en `[FromBody]`." : $@"1. **SQL pendiente:** {sqlPaso}
2. **Repository:** Dapper contra el esquema `{esquema}`, solo con `spGet*` / `spSave*` y `bResult` + `vchMessage`.
3. **Domain:** `MapperHelper` + `IResponseHelper`. La regla de negocio sale de la idea de arriba, no de un texto genérico.
4. **Controller:** `[Route(""api/[controller]"")]` y `[HttpPost(""PostGet"")]` o `[HttpPost(""PostSave"")]`. El DTO va en `[FromBody]`.")}

## 5. Capa cliente

{(version ? @"- Chip en la barra de `MainLayout.razor`, visible con y sin sesión.
- `MainAppVersion` pide `PostGetAppVersion` al arrancar y no bloquea el resto de la pantalla si falla: deja `1.0.0`.
- Al publicar: subir el semver en el csproj, guardar la misma cadena en `app.version` y comprobar el chip en un navegador limpio (el PWA cachea)." : @"- Pantalla o pestaña en el PWA del proyecto, con carga, vacío y error.
- El texto que pidió el patrón se ve en la pantalla, no solo en un log.")}

## 6. Plan de pruebas E2E

{(version ? @"- El chip `[data-testid=app-version]` muestra un semver.
- Con la clave en `1.0.0`, el texto es `1.0.0`.
- Una clave mal formada no rompe la barra y el tooltip avisa.
- Actualizar `docs/agentes/handoff-ui.md` (`ui-lista`) con el selector.
- `dotnet build` del proyecto en 0 errores antes de dar el trabajo por cerrado." : @"- Un spec del flujo principal y uno del caso borde (vacío o sin permiso).
- Actualizar `docs/agentes/handoff-ui.md` con los selectores nuevos.
- `dotnet build` en 0 errores.")}

## 7. Checklist

1. Aprobar este plan.
2. Revisar y, si procede, ejecutar a mano el SQL pendiente.
3. Implementar Share, Repository, Domain, Controller y el chip.
4. Subir la versión en el mismo paso en que se publica.
5. Correr el E2E del chip.

## Reglas y archivos consultados

{reglas}

{string.Join("\n", archivos.Select(a => "- " + a))}
";
        }

        private static string ResumenDe(string idea, string proyecto, string esquema, bool version, bool usoIa)
        {
            var quien = usoIa ? "La IA de Cursor lo amplió en modo plan, solo lectura." : "Se armó con las reglas Engrama, el repositorio y el esquema en solo lectura.";
            if (version)
                return $"Etiqueta semver en la barra de {proyecto}, empezando en 1.0.0. La versión publicada vive en {esquema}.ConfiguracionSistema (app.version, no secreta) y en el csproj. {quien} El script SQL quedó pendiente y no se ejecutó.";
            var corto = idea.Length > 180 ? idea[..180] + "…" : idea;
            return $"{proyecto}: {corto} {quien}";
        }

        private static async Task<string?> PedirIaAsync(string contexto, CancellationToken ct)
        {
            var cli = ResolverCli();
            if (cli == null) return null;
            var temp = Path.Combine(Path.GetTempPath(), "ofia-plan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                var prompt = "Responde solo con el Plan Maestro en markdown. No edites archivos, no ejecutes SQL, no incluyas contraseñas ni cadenas de conexión. Mejora esta investigación ya hecha:\n\n" +
                             (contexto.Length > 7000 ? contexto[..7000] : contexto);
                var psi = new ProcessStartInfo
                {
                    FileName = cli.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) ? "powershell.exe" : cli,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = temp
                };
                if (cli.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase))
                {
                    psi.ArgumentList.Add("-NoProfile");
                    psi.ArgumentList.Add("-ExecutionPolicy");
                    psi.ArgumentList.Add("Bypass");
                    psi.ArgumentList.Add("-File");
                    psi.ArgumentList.Add(cli);
                }
                psi.ArgumentList.Add("--print");
                psi.ArgumentList.Add("--mode");
                psi.ArgumentList.Add("plan");
                psi.ArgumentList.Add("--trust");
                psi.ArgumentList.Add("--sandbox");
                psi.ArgumentList.Add("enabled");
                psi.ArgumentList.Add("--output-format");
                psi.ArgumentList.Add("text");
                psi.ArgumentList.Add("--workspace");
                psi.ArgumentList.Add(temp);
                psi.ArgumentList.Add(prompt);

                using var proc = Process.Start(psi);
                if (proc == null) return null;
                var lectura = proc.StandardOutput.ReadToEndAsync(ct);
                var error = proc.StandardError.ReadToEndAsync(ct);
                var fin = proc.WaitForExitAsync(ct);
                var espera = await Task.WhenAny(fin, Task.Delay(TimeSpan.FromSeconds(75), ct));
                if (espera != fin)
                {
                    try { proc.Kill(true); } catch { }
                    return null;
                }
                await error;
                var texto = Limpiar(await lectura);
                if (texto.Length < 900 || !texto.Contains("##", StringComparison.Ordinal)) return null;
                return texto;
            }
            catch
            {
                return null;
            }
            finally
            {
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        private static string? ResolverCli()
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (var nombre in new[] { "cursor-agent.exe", "cursor-agent.cmd", "cursor-agent.ps1", "agent.exe" })
                {
                    var candidato = Path.Combine(dir.Trim(), nombre);
                    if (File.Exists(candidato)) return candidato;
                }
            }
            return null;
        }

        private static string CompletarConHallazgos(string ia, string local)
        {
            var limpio = Limpiar(ia);
            var corte = local.IndexOf("## Reglas y archivos consultados", StringComparison.Ordinal);
            var hallazgos = corte >= 0 ? local[corte..] : "";
            if (limpio.Contains("## Reglas y archivos consultados", StringComparison.Ordinal)) return limpio;
            return limpio.TrimEnd() + "\n\n" + hallazgos;
        }

        private static string Limpiar(string texto)
        {
            var lineas = (texto ?? "").Replace("\r", "").Split('\n');
            return string.Join('\n', lineas.Where(l =>
                l.IndexOf("Password", StringComparison.OrdinalIgnoreCase) < 0
                && l.IndexOf("ConnectionString", StringComparison.OrdinalIgnoreCase) < 0
                && l.IndexOf("AccountKey", StringComparison.OrdinalIgnoreCase) < 0));
        }

        private static string Guardar(string raiz, string proyecto, string slug, string contenido, string extension = ".md")
        {
            if (string.IsNullOrWhiteSpace(raiz)) return "";
            var dir = Path.Combine(raiz, proyecto.Replace(" ", ""));
            Directory.CreateDirectory(dir);
            var nombre = extension == ".md"
                ? $"PLAN-{DateTime.Now:yyyyMMddHHmmss}-{slug}.md"
                : $"{DateTime.Now:yyyyMMddHHmmss}-{slug}.sql";
            var path = Path.Combine(dir, nombre);
            File.WriteAllText(path, contenido, Encoding.UTF8);
            return path;
        }

        private static string Scripts(int oficina) => oficina == 2
            ? @"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\scripts-sql-pendientes"
            : @"D:\Proyectos\agentes\scripts-sql-pendientes";

        private static string Slug(string texto)
        {
            var lower = (texto ?? "").ToLowerInvariant();
            lower = Regex.Replace(lower, @"[^a-z0-9]+", "-").Trim('-');
            if (lower.Length > 36) lower = lower[..36].Trim('-');
            return string.IsNullOrWhiteSpace(lower) ? "plan" : lower;
        }
    }
}
