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
    /// Arma un Plan Maestro Engrama real usando el CLI de la oficina activa:
    /// - Oficina 1 (Alan): Antigravity CLI (agy.exe --mode plan) en solo lectura sobre D:\Proyectos.
    /// - Oficina 2 (Magdaleno): Cursor CLI (cursor-agent --mode plan) en solo lectura sobre C:\ReposGithub y C:\AgenteConecta.
    /// Consulta el esquema completo en READ UNCOMMITTED sin ejecutar escrituras SQL.
    /// </summary>
    internal static class OfiaPlanMaestro
    {
        public sealed record RefinamientoInfo(
            int VersionBase,
            int VersionDestino,
            string InstruccionCambio,
            string PlanBaseMarkdown,
            IReadOnlyList<string> HistorialCambiosPrevios);

        public sealed record Resultado(
            string Resumen,
            string Markdown,
            string RutaPlan,
            string RutaSql,
            bool UsoIa,
            string Motor,
            int NumeroVersion,
            string ResumenCambios);

        public static async Task<Resultado> ArmarAsync(
            IConfiguration config,
            OfiaOrdenCruda orden,
            int oficina,
            CancellationToken ct,
            Action<string>? logDiagnostico = null,
            RefinamientoInfo? refinamiento = null)
        {
            var ordenLimpia = new OfiaOrdenCruda
            {
                iIdPropuesta = orden.iIdPropuesta,
                vchFolio = orden.vchFolio,
                nvchTitulo = orden.nvchTitulo,
                nvchIdea = orden.nvchIdea,
                nvchPlan = OfiaPlanVersionStore.LimpiarManifest(orden.nvchPlan),
                iIdOficinaDestino = orden.iIdOficinaDestino,
                vchCodigoAgente = orden.vchCodigoAgente,
                nvchNombreAgente = orden.nvchNombreAgente,
                nvchProyecto = orden.nvchProyecto,
                nvchRutaRepositorio = orden.nvchRutaRepositorio,
                vchEsquema = orden.vchEsquema,
                nvchNotaPatron = orden.nvchNotaPatron
            };

            var numeroVersion = refinamiento?.VersionDestino ?? 1;
            var idea = Idea(ordenLimpia);
            var modalidad = Modalidad(ordenLimpia.nvchPlan);
            var proyecto = string.IsNullOrWhiteSpace(ordenLimpia.nvchProyecto) ? "Proyecto" : ordenLimpia.nvchProyecto.Trim();
            var repo = ResolverRepo(ordenLimpia.nvchRutaRepositorio, proyecto, oficina);
            var esquema = ResolverEsquema(ordenLimpia.vchEsquema, proyecto);
            var reglas = LeerReglas(ordenLimpia.vchCodigoAgente, oficina);
            var archivos = InspeccionarRepo(repo, oficina);
            var textoScoringSql = refinamiento != null ? $"{idea}\n{refinamiento.InstruccionCambio}" : idea;
            var objetos = await LeerEsquemaAsync(config, esquema, textoScoringSql, ordenLimpia.nvchTitulo, ct);

            var local = refinamiento == null
                ? Redactar(ordenLimpia, idea, modalidad, proyecto, repo, esquema, reglas, archivos, objetos, numeroVersion)
                : RedactarRefinamiento(ordenLimpia, idea, modalidad, proyecto, repo, esquema, reglas, archivos, objetos, refinamiento);

            var (_, imgsIdea) = OfiaAdjuntoService.ExtraerEtiqueta(orden.nvchIdea);
            var (_, imgsRef) = OfiaAdjuntoService.ExtraerEtiqueta(refinamiento?.InstruccionCambio);
            var visual = await OfiaAdjuntoService.PrepararContextoVisualCliAsync(
                config, oficina, ordenLimpia.vchFolio, null, imgsIdea.Concat(imgsRef));
            if (!string.IsNullOrWhiteSpace(visual.BloquePrompt))
                local += "\n" + visual.BloquePrompt;

            var timeoutSeg = int.TryParse(config["OficinaIA:PlanTimeoutSegundos"], out var tCfg) && tCfg >= 60 ? tCfg : 600;
            var (ia, motor) = await PedirIaAsync(
                oficina, local, repo, proyecto, ordenLimpia.vchFolio, ordenLimpia.nvchTitulo,
                modalidad, timeoutSeg, refinamiento, logDiagnostico, ct, visual.CarpetaAdjuntos, visual.RutasImagenes);

            var usoIa = !string.IsNullOrWhiteSpace(ia);
            if (refinamiento != null && !usoIa)
            {
                return new Resultado("", "", "", "", false, motor, numeroVersion, "");
            }

            var markdown = usoIa ? CompletarConHallazgos(ia!, local, motor, numeroVersion) : local;
            var sql = usoIa ? ExtraerSqlPropuesto(markdown) : "";
            var resumenCambios = refinamiento == null
                ? "Versión base inicial v1."
                : ExtraerResumenCambios(markdown, refinamiento);

            var rutaSql = "";
            if (!string.IsNullOrWhiteSpace(sql))
                rutaSql = Guardar(OfiaPcLocal.ScriptsSql(oficina), proyecto, ordenLimpia.vchFolio, numeroVersion, Slug(ordenLimpia.nvchTitulo), sql, ".sql");

            if (!string.IsNullOrWhiteSpace(rutaSql))
                markdown += $"\n\nScript SQL pendiente v{numeroVersion} (no ejecutado, solo para revisión humana): `{rutaSql}`\n";

            var ruta = Guardar(OfiaPcLocal.Planes(oficina), proyecto, ordenLimpia.vchFolio, numeroVersion, Slug(ordenLimpia.nvchTitulo), markdown);
            var resumen = ResumenDe(idea, proyecto, esquema, usoIa, motor, rutaSql, numeroVersion, refinamiento?.InstruccionCambio);
            return new Resultado(resumen, markdown, ruta, rutaSql, usoIa, motor, numeroVersion, resumenCambios);
        }

        private static string Idea(OfiaOrdenCruda orden)
        {
            var crudo = orden.nvchPlan ?? "";
            if (crudo.Contains("El plan no viaja", StringComparison.Ordinal))
                return LimpiarResumenIdea(orden.nvchIdea);

            // Si es una re-planeación de un folio previo (como OFIA-20261201-0020), rescatar la idea original pura del Patrón
            if (crudo.TrimStart().StartsWith("# PLAN MAESTRO", StringComparison.OrdinalIgnoreCase)
                || crudo.Contains("## 1. Requerimiento del Patr", StringComparison.OrdinalIgnoreCase))
            {
                var mCita = Regex.Match(crudo, @"(?:Idea original del patr[oó]n:|##\s*1\.\s*Requerimiento del Patr[oó]n)\s*([\s\S]*?)(?:\r?\n\r?\nEl estratega convierte|\r?\n##\s*2\.)", RegexOptions.IgnoreCase);
                if (mCita.Success && !string.IsNullOrWhiteSpace(mCita.Groups[1].Value))
                {
                    var lineas = mCita.Groups[1].Value
                        .Replace("\r", "")
                        .Split('\n')
                        .Select(l => Regex.Replace(l, @"^\s*>\s?", ""));
                    var rescatada = string.Join("\n", lineas).Trim();
                    if (!string.IsNullOrWhiteSpace(rescatada))
                        return rescatada;
                }

                var limpioResumen = LimpiarResumenIdea(orden.nvchIdea);
                if (!string.IsNullOrWhiteSpace(limpioResumen))
                    return limpioResumen;
            }

            var cuerpo = Regex.Replace(crudo, @"^modalidad:\S+\s*", "", RegexOptions.IgnoreCase).Trim();
            return string.IsNullOrWhiteSpace(cuerpo) ? LimpiarResumenIdea(orden.nvchIdea) : cuerpo;
        }

        private static string LimpiarResumenIdea(string? resumen)
        {
            var r = (resumen ?? "").Trim();
            r = Regex.Replace(r, @"\s*—\s*(?:Diagn[oó]stico preliminar|Plan Maestro arquitect[oó]nico).*$", "", RegexOptions.IgnoreCase);
            r = Regex.Replace(r, @"Se arm[oó] con las reglas Engrama.*$", "", RegexOptions.IgnoreCase);
            return r.Trim();
        }

        private static string Modalidad(string? plan)
        {
            var texto = plan ?? "";
            if (Regex.IsMatch(texto, @"(?:^|\s)modalidad:\s*MODO_TURBO\b", RegexOptions.IgnoreCase)
                || Regex.IsMatch(texto, @"\*\*Modalidad:\*\*\s*`?MODO_TURBO`?", RegexOptions.IgnoreCase))
            {
                return "MODO_TURBO";
            }

            return "PLAN_MAESTRO";
        }

        private static string ResolverRepo(string ruta, string proyecto, int oficina)
        {
            if (!string.IsNullOrWhiteSpace(ruta) && Directory.Exists(ruta) && !OfiaPcLocal.EsRutaBloqueada(ruta, oficina))
                return ruta;

            var low = proyecto.ToLowerInvariant();
            var compacto = proyecto.Replace(" ", "");

            if (oficina == 1)
            {
                string[] candidatos = low switch
                {
                    var s when s.Contains("geo") => new[] { "GeoConecta" },
                    var s when s.Contains("landing") || s.Contains("front") => new[] { "Repo Conecta Negocios Landing", "ConectaNegociosFrontPage", "ConectaLanding" },
                    var s when s.Contains("santiago") => new[] { "SANTIAGOIA", "SantiagoConectaIA" },
                    var s when s.Contains("negocio") => new[] { "ConectaNegocios" },
                    var s when s.Contains("test") || s.Contains("qa") || s.Contains("e2e") => new[] { "Test Proyecto" },
                    var s when s.Contains("transversal") || s.Contains("estratega") => new[] { "Regla-MetodologiaEngrama" },
                    _ => new[] { proyecto }
                };
                foreach (var c in candidatos)
                {
                    var full = Path.Combine(@"D:\Proyectos", c);
                    if (Directory.Exists(full) && !OfiaPcLocal.EsRutaBloqueada(full, oficina))
                        return full;
                }
                if (Directory.Exists(@"D:\Proyectos"))
                {
                    foreach (var dir in Directory.GetDirectories(@"D:\Proyectos"))
                    {
                        var n = Path.GetFileName(dir);
                        if (n.StartsWith('.') || n.Equals("agentes", StringComparison.OrdinalIgnoreCase)) continue;
                        if (OfiaPcLocal.EsRutaBloqueada(dir, oficina)) continue;
                        if (n.Equals(proyecto, StringComparison.OrdinalIgnoreCase)
                            || (!string.IsNullOrWhiteSpace(compacto) && (n.Contains(compacto, StringComparison.OrdinalIgnoreCase) || compacto.Contains(n, StringComparison.OrdinalIgnoreCase))))
                            return dir;
                    }
                }
                return "";
            }

            // Oficina 2 (Magdaleno): autodescubrimiento recursivo dentro de C:\AgenteConecta (Conecta, E2E, Metodologia, etc.)
            var resueltoMag = OfiaPcLocal.ResolverRepositorioMagdaleno("", proyecto, ruta);
            if (!string.IsNullOrWhiteSpace(resueltoMag))
                return resueltoMag;
            return "";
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
            var basePlugin = OfiaPcLocal.Plugin(oficina);
            var estratega = Path.Combine(basePlugin, "agents", "agente-estratega-ia.md");
            var skill = Path.Combine(basePlugin, "skills", "plan-maestro-engrama", "SKILL.md");
            var propio = Path.Combine(basePlugin, "agents", codigo + ".md");
            var plantilla = oficina == 1
                ? @"D:\Proyectos\PlantillaPWA\AGENTS.md"
                : new[]
                {
                    @"C:\AgenteConecta\Metodologia\TemplatePWA\AGENTS.md",
                    @"C:\AgenteConecta\Metodologia\PlantillaPWA\AGENTS.md",
                    @"C:\ReposGithub\Templates\TemplatePWA\AGENTS.md"
                }.FirstOrDefault(File.Exists) ?? @"C:\AgenteConecta\Metodologia\TemplatePWA\AGENTS.md";

            partes.Add(File.Exists(estratega) ? $"- Estratega IA: `{estratega}`" : "- Estratega IA: reglas integradas");
            partes.Add(File.Exists(skill) ? $"- Skill Plan Maestro: `{skill}`" : "- Skill Plan Maestro: flujo Engrama estándar");
            partes.Add(File.Exists(propio) ? $"- Agente especialista: `{propio}`" : $"- Agente `{codigo}`: apoyado en repositorio real");
            if (File.Exists(plantilla))
                partes.Add($"- Molde PlantillaPWA/TemplatePWA: `{plantilla}`");
            return string.Join("\n", partes);
        }

        private static List<string> InspeccionarRepo(string repo, int oficina)
        {
            var hallados = new List<string>();
            if (string.IsNullOrWhiteSpace(repo) || !Directory.Exists(repo))
            {
                hallados.Add($"No se encontró el repositorio local bajo {OfiaPcLocal.Raiz(oficina)}.");
                return hallados;
            }

            hallados.Add($"Raíz del repositorio: `{repo}`");
            var dirs = Directory.GetDirectories(repo)
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrWhiteSpace(n) && !n.StartsWith('.') && n is not ("bin" or "obj" or "node_modules"))
                .Take(12);
            foreach (var d in dirs)
                hallados.Add($"Carpeta raíz: `{d}`");

            foreach (var archivo in Buscar(repo, "*.csproj", 12))
            {
                var rel = Path.GetRelativePath(repo, archivo);
                hallados.Add($"Proyecto .NET: `{rel}`");
            }

            var capas = new (string Etiqueta, string Filtro, int Max)[]
            {
                ("Objetos .Share", "*.cs", 12),
                ("Páginas / Módulos PWA", "*.razor", 14),
                ("Controladores API", "*Controller.cs", 12),
                ("Dominio / Repositorios", "*.cs", 12),
                ("Scripts SQL", "*.sql", 8)
            };

            foreach (var (etiqueta, patron, max) in capas)
            {
                var lista = Buscar(repo, patron, 180)
                    .Select(p => Path.GetRelativePath(repo, p))
                    .Where(rel => etiqueta switch
                    {
                        "Objetos .Share" => rel.Contains(".Share", StringComparison.OrdinalIgnoreCase),
                        "Dominio / Repositorios" => rel.Contains("Domain", StringComparison.OrdinalIgnoreCase) || rel.Contains("Repository", StringComparison.OrdinalIgnoreCase) || rel.Contains("Infrastructure", StringComparison.OrdinalIgnoreCase),
                        _ => true
                    })
                    .Take(max)
                    .ToList();

                if (lista.Count > 0)
                    hallados.Add($"{etiqueta}: {string.Join(", ", lista.Select(x => $"`{x}`"))}");
            }

            return hallados;
        }

        private static IEnumerable<string> Buscar(string raiz, string patron, int limite)
        {
            var pila = new Stack<string>();
            pila.Push(raiz);
            var vistos = 0;
            while (pila.Count > 0 && vistos < limite)
            {
                var dir = pila.Pop();
                string[] hijos;
                try { hijos = Directory.GetDirectories(dir); }
                catch { continue; }
                foreach (var hijo in hijos)
                {
                    var nombre = Path.GetFileName(hijo);
                    if (nombre is "bin" or "obj" or "node_modules" or ".git" or ".vs") continue;
                    pila.Push(hijo);
                }
                string[] archivos;
                try { archivos = Directory.GetFiles(dir, patron); }
                catch { continue; }
                foreach (var archivo in archivos)
                {
                    vistos++;
                    yield return archivo;
                    if (vistos >= limite) yield break;
                }
            }
        }

        private static async Task<string> LeerEsquemaAsync(IConfiguration config, string esquema, string idea, string titulo, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(esquema)) return "Este proyecto no tiene esquema SQL de negocio.";
            var cs = OfiaCampusSql.Cadena(config);
            if (cs == null) return $"Esquema [{esquema}] no consultado: falta cadena EngramaCloudConnection.";

            try
            {
                var builder = new SqlConnectionStringBuilder(cs) { ApplicationIntent = ApplicationIntent.ReadOnly };
                await using var conn = new SqlConnection(builder.ConnectionString);
                await conn.OpenAsync(ct);

                var columnasPorTabla = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                var ordenTablas = new List<string>();
                var fks = new List<string>();
                var udtts = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                var sps = new List<string>();

                const string sqlCompleto = @"
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

-- 1. Todas las tablas y columnas del esquema
SELECT
    t.name AS Tabla,
    c.name AS Columna,
    ty.name AS Tipo,
    c.max_length,
    c.is_nullable,
    c.is_identity,
    CAST(CASE WHEN EXISTS (
        SELECT 1
        FROM sys.index_columns ic
        INNER JOIN sys.indexes ix ON ic.object_id = ix.object_id AND ic.index_id = ix.index_id
        WHERE ix.is_primary_key = 1 AND ic.object_id = t.object_id AND ic.column_id = c.column_id
    ) THEN 1 ELSE 0 END AS bit) AS EsPk
FROM sys.tables t
INNER JOIN sys.schemas s ON t.schema_id = s.schema_id
INNER JOIN sys.columns c ON t.object_id = c.object_id
INNER JOIN sys.types ty ON c.user_type_id = ty.user_type_id
WHERE s.name = @S
ORDER BY t.name, c.column_id;

-- 2. Relaciones Foreign Key del esquema
SELECT
    fk.name AS FkName,
    tp.name AS ParentTable,
    cp.name AS ParentCol,
    tr.name AS RefTable,
    cr.name AS RefCol
FROM sys.foreign_keys fk
INNER JOIN sys.tables tp ON fk.parent_object_id = tp.object_id
INNER JOIN sys.schemas sp ON tp.schema_id = sp.schema_id
INNER JOIN sys.tables tr ON fk.referenced_object_id = tr.object_id
INNER JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id
INNER JOIN sys.columns cp ON fkc.parent_object_id = cp.object_id AND fkc.parent_column_id = cp.column_id
INNER JOIN sys.columns cr ON fkc.referenced_object_id = cr.object_id AND fkc.referenced_column_id = cr.column_id
WHERE sp.name = @S
ORDER BY tp.name, fk.name;

-- 3. Tipos de Tabla (UDTT DT*) del esquema
SELECT
    tt.name AS UdttName,
    c.name AS Columna,
    ty.name AS Tipo
FROM sys.table_types tt
INNER JOIN sys.schemas s ON tt.schema_id = s.schema_id
INNER JOIN sys.columns c ON tt.type_table_object_id = c.object_id
INNER JOIN sys.types ty ON c.user_type_id = ty.user_type_id
WHERE s.name = @S
ORDER BY tt.name, c.column_id;

-- 4. Stored Procedures del esquema
SELECT TOP 200 p.name
FROM sys.procedures p
INNER JOIN sys.schemas s ON p.schema_id = s.schema_id
WHERE s.name = @S
ORDER BY p.name;";

                await using (var cmd = new SqlCommand(sqlCompleto, conn) { CommandTimeout = 25 })
                {
                    cmd.Parameters.AddWithValue("@S", esquema);
                    await using var r = await cmd.ExecuteReaderAsync(ct);

                    while (await r.ReadAsync(ct))
                    {
                        var tb = r.GetString(0);
                        var col = r.GetString(1);
                        var tipo = r.GetString(2);
                        var maxLen = r.GetInt16(3);
                        var isNull = r.GetBoolean(4);
                        var isId = r.GetBoolean(5);
                        var isPk = r.GetBoolean(6);

                        if (!columnasPorTabla.TryGetValue(tb, out var lista))
                        {
                            lista = new List<string>();
                            columnasPorTabla[tb] = lista;
                            ordenTablas.Add(tb);
                        }

                        var tam = (tipo.Contains("char", StringComparison.OrdinalIgnoreCase) && maxLen > 0)
                            ? (tipo.StartsWith("n", StringComparison.OrdinalIgnoreCase) ? $"({maxLen / 2})" : $"({maxLen})")
                            : (maxLen == -1 && tipo.Contains("char", StringComparison.OrdinalIgnoreCase) ? "(MAX)" : "");
                        var flags = new List<string>();
                        if (isPk) flags.Add("PK");
                        if (isId) flags.Add("IDENTITY");
                        if (isNull) flags.Add("NULL");
                        var suf = flags.Count > 0 ? " " + string.Join("/", flags) : "";
                        lista.Add($"{col} ({tipo}{tam}{suf})");
                    }

                    if (await r.NextResultAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                            fks.Add($"- `{r.GetString(1)}.{r.GetString(2)}` -> `{r.GetString(3)}.{r.GetString(4)}` (`{r.GetString(0)}`)");
                    }

                    if (await r.NextResultAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                        {
                            var ut = r.GetString(0);
                            if (!udtts.TryGetValue(ut, out var colsUt))
                            {
                                colsUt = new List<string>();
                                udtts[ut] = colsUt;
                            }
                            colsUt.Add($"{r.GetString(1)}:{r.GetString(2)}");
                        }
                    }

                    if (await r.NextResultAsync(ct))
                    {
                        while (await r.ReadAsync(ct))
                            sps.Add(r.GetString(0));
                    }
                }

                if (ordenTablas.Count == 0 && sps.Count == 0)
                    return $"Esquema [{esquema}] sin objetos visibles.";

                var sb = new StringBuilder();
                sb.AppendLine($"### Resumen del Esquema `[{esquema}]` (Auditoría Directa Read-Only SQL Server)");
                sb.AppendLine($"- **Tablas ({ordenTablas.Count}):** {string.Join(", ", ordenTablas)}");
                sb.AppendLine($"- **Stored Procedures ({sps.Count}):** {string.Join(", ", sps)}");

                if (ordenTablas.Count > 0)
                {
                    sb.AppendLine("\n### Todas las Tablas y Columnas Reales de `[" + esquema + "]`:");
                    foreach (var tb in ordenTablas)
                        sb.AppendLine($"- `{esquema}.{tb}`: {string.Join(", ", columnasPorTabla[tb])}");
                }

                sb.AppendLine("\n### Relaciones Foreign Key Actuales en `[" + esquema + "]`:");
                if (fks.Count == 0)
                    sb.AppendLine("- Sin Foreign Keys declaradas explícitamente en este esquema.");
                else
                    foreach (var fk in fks) sb.AppendLine(fk);

                if (udtts.Count > 0)
                {
                    sb.AppendLine("\n### Tipos de Tabla UDTT (`DT*`) en `[" + esquema + "]`:");
                    foreach (var kv in udtts)
                        sb.AppendLine($"- `{esquema}.{kv.Key}`: {string.Join(", ", kv.Value)}");
                }

                // Leer definiciones reales (recortadas) de los SPs más relevantes para que el Arquitecto detecte bugs reales de filtros/joins
                if (sps.Count > 0)
                {
                    var tokens = Regex.Matches($"{titulo} {idea}".ToLowerInvariant(), @"[a-záéíóúñ0-9]{4,}")
                        .Select(m => QuitarAcentos(m.Value))
                        .Concat(new[] { "tenant", "unidad", "proveedor", "login", "usuario", "tracking", "torre" })
                        .Distinct()
                        .ToList();

                    var spsRelevantes = sps
                        .Select(sp => new
                        {
                            Nombre = sp,
                            Score = tokens.Count(tok => QuitarAcentos(sp.ToLowerInvariant()).Contains(tok, StringComparison.Ordinal))
                        })
                        .Where(x => x.Score > 0)
                        .OrderByDescending(x => x.Score)
                        .ThenBy(x => x.Nombre)
                        .Take(8)
                        .Select(x => x.Nombre)
                        .ToList();

                    if (spsRelevantes.Count > 0)
                    {
                        sb.AppendLine("\n### Extracto de Stored Procedures Relevantes (Solo Lectura):");
                        foreach (var spName in spsRelevantes)
                        {
                            const string sqlDef = @"
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
SELECT OBJECT_DEFINITION(p.object_id)
FROM sys.procedures p INNER JOIN sys.schemas s ON p.schema_id = s.schema_id
WHERE s.name = @S AND p.name = @P;";
                            await using var cmdDef = new SqlCommand(sqlDef, conn) { CommandTimeout = 10 };
                            cmdDef.Parameters.AddWithValue("@S", esquema);
                            cmdDef.Parameters.AddWithValue("@P", spName);
                            var rawDef = (await cmdDef.ExecuteScalarAsync(ct)) as string;
                            if (!string.IsNullOrWhiteSpace(rawDef))
                            {
                                var trimmed = rawDef.Trim();
                                if (trimmed.Length > 1500) trimmed = trimmed[..1500] + "\n-- [recortado para contexto]";
                                sb.AppendLine($"#### `{esquema}.{spName}`\n```sql\n{trimmed}\n```");
                            }
                        }
                    }
                }

                return sb.ToString().TrimEnd();
            }
            catch (Exception ex)
            {
                return $"Esquema [{esquema}] no se pudo leer en este ciclo ({ex.Message}). El plan no inventa columnas.";
            }
        }

        private static string QuitarAcentos(string s) => s
            .Replace('á', 'a').Replace('é', 'e').Replace('í', 'i').Replace('ó', 'o').Replace('ú', 'u').Replace('ñ', 'n');

        private static string Redactar(
            OfiaOrdenCruda orden, string idea, string modalidad, string proyecto, string repo, string esquema,
            string reglas, List<string> archivos, string objetos, int numeroVersion)
        {
            return $@"# PLAN MAESTRO — {orden.nvchTitulo} (v{numeroVersion})

- **Folio:** `{orden.vchFolio}`
- **Versión del Plan:** `v{numeroVersion}` (Activa)
- **Proyecto:** `{proyecto}`
- **Repo (solo lectura en la planeación):** `{(string.IsNullOrWhiteSpace(repo) ? "no resuelto" : repo)}`
- **Esquema SQL (solo lectura):** `{(string.IsNullOrWhiteSpace(esquema) ? "N/A" : esquema)}`
- **Agente:** `{orden.vchCodigoAgente}` ({orden.nvchNombreAgente}) + `agente-estratega-ia`
- **Modalidad:** `{modalidad}`
- **Fecha:** {DateTime.Now:yyyy-MM-dd HH:mm}

## 1. Requerimiento del Patrón

> {idea.Replace("\n", "\n> ")}

## 2. Arquitectura y Base de Datos Actual (Lectura Real)

{objetos}

## 3. Reglas y Estructura Real del Repositorio

{reglas}

{string.Join("\n", archivos.Select(a => "- " + a))}
";
        }

        private static string RedactarRefinamiento(
            OfiaOrdenCruda orden, string idea, string modalidad, string proyecto, string repo, string esquema,
            string reglas, List<string> archivos, string objetos, RefinamientoInfo refInfo)
        {
            var planBase = OfiaPlanVersionStore.LimpiarManifest(refInfo.PlanBaseMarkdown);
            var corteReglas = planBase.IndexOf("## 3. Reglas y Estructura Real", StringComparison.Ordinal);
            if (corteReglas > 400)
                planBase = planBase[..corteReglas].TrimEnd();

            var historial = refInfo.HistorialCambiosPrevios.Count == 0
                ? "- Sin iteraciones previas registradas."
                : string.Join("\n", refInfo.HistorialCambiosPrevios.Select(x => "- " + x));

            return $@"# CONTEXTO DE REFINAMIENTO ARQUITECTÓNICO — {orden.nvchTitulo} (`v{refInfo.VersionBase}` -> `v{refInfo.VersionDestino}`)

- **Folio:** `{orden.vchFolio}`
- **Versión Base Tomada:** `v{refInfo.VersionBase}`
- **Nueva Versión Objetivo:** `v{refInfo.VersionDestino}`
- **Proyecto:** `{proyecto}` (`{(string.IsNullOrWhiteSpace(repo) ? "no resuelto" : repo)}`)
- **Esquema SQL (solo lectura):** `{(string.IsNullOrWhiteSpace(esquema) ? "N/A" : esquema)}`
- **Modalidad:** `{modalidad}`

## A. MANDATO PRIORITARIO DE CAMBIO SOLICITADO POR DIRECCIÓN (APLICAR EN `v{refInfo.VersionDestino}`)

> {refInfo.InstruccionCambio.Replace("\n", "\n> ")}

### Historial de Iteraciones Previas (NO revertir acuerdos previos salvo que contradigan el mandato actual):
{historial}

## B. Requerimiento Original Raíz (`v1`)

> {idea.Replace("\n", "\n> ")}

## C. Plan Maestro Base Completo (`v{refInfo.VersionBase}`) a Evolucionar y Corregir

{planBase}

## D. Auditoría Directa Read-Only SQL Server Actualizada (`[{esquema}]`)

{objetos}

## 3. Reglas y Estructura Real del Repositorio

{reglas}

{string.Join("\n", archivos.Select(a => "- " + a))}
";
        }

        private static async Task<(string? Texto, string Motor)> PedirIaAsync(
            int oficina,
            string contexto,
            string repo,
            string proyecto,
            string folio,
            string titulo,
            string modalidad,
            int timeoutSegundos,
            RefinamientoInfo? refinamiento,
            Action<string>? logDiagnostico,
            CancellationToken ct,
            string carpetaAdjuntos = "",
            IReadOnlyList<string>? rutasImagenes = null)
        {
            var (cliKind, cliBin) = ResolverCliParaOficina(oficina);
            if (cliBin == null)
                return (null, "Análisis local (CLI no disponible)");

            var motor = cliKind == "agy" ? "Antigravity CLI" : "Cursor CLI";
            var temp = Path.Combine(Path.GetTempPath(), "ofia-plan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            string? contextoEnRepo = null;

            try
            {
                var ctxFile = Path.Combine(temp, "contexto-investigacion.md");
                await File.WriteAllTextAsync(ctxFile, contexto, Encoding.UTF8, ct);

                var pluginDir = OfiaPcLocal.Plugin(oficina);
                var workDir = Directory.Exists(repo) ? repo : temp;
                var numVer = refinamiento?.VersionDestino ?? 1;

                (string Exe, string[] Prefijo) lanzamiento = cliKind == "cursor"
                    ? OfiaPcLocal.LanzamientoCursorNodo(cliBin)
                    : (cliBin, Array.Empty<string>());
                var psi = new ProcessStartInfo
                {
                    FileName = lanzamiento.Exe,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = workDir
                };

                foreach (var prefijo in lanzamiento.Prefijo)
                    psi.ArgumentList.Add(prefijo);

                if (cliKind == "agy")
                {
                    var instruccionModo = refinamiento == null
                        ? $"Estás diseñando la **Versión `v1`** del Plan Maestro del folio `{folio}` ({proyecto}: \"{titulo}\", modalidad `{modalidad}`). " +
                          $"PRIMERO lee con `read_file` el archivo `{ctxFile}`: ahí YA VIENE EJECUTADA la auditoría 100% Read-Only de SQL Server con TODAS las tablas, columnas, PKs, Foreign Keys, UDTTs y extractos reales de Stored Procedures del esquema, además del requerimiento íntegro del Patrón. "
                        : $"Estás generando la **Versión `v{refinamiento.VersionDestino}`** del Plan Maestro `{folio}` ({proyecto}: \"{titulo}\", modalidad `{modalidad}`) evolucionando la **Versión `v{refinamiento.VersionBase}`** según los ajustes solicitados por el Patrón. " +
                          $"PRIMERO lee con `read_file` el archivo `{ctxFile}` completo: contiene el Mandato Prioritario de Cambio (`Sección A`), el Plan Base `v{refinamiento.VersionBase}` (`Sección C`) y la auditoría completa Read-Only SQL Server (`Sección D`). " +
                          $"OBLIGATORIO EN ITERACIÓN `v{refinamiento.VersionDestino}`: " +
                          $"(a) Inicia el documento con `# PLAN MAESTRO — {titulo} (v{refinamiento.VersionDestino})` e incluye como PRIMERA sección `## 0. Resumen de Cambios en Versión v{refinamiento.VersionDestino} (Respecto a v{refinamiento.VersionBase})` con 3 a 6 viñetas concretas explicando qué tablas, SPs, contratos, capas o flujos cambiaron; " +
                          $"(b) Entrega el Plan Maestro `v{refinamiento.VersionDestino}` 100% COMPLETO y AUTOCONTENIDO de principio a fin (NO resumas ni omitas las partes válidas de `v{refinamiento.VersionBase}`, porque `v{refinamiento.VersionBase}` quedará deshabilitada y el ejecutor leerá únicamente `v{refinamiento.VersionDestino}`); " +
                          "(c) Actualiza el bloque ```sql ... ``` idempotente completo si los ajustes impactan Base de Datos. ";

                    var bloqueVisualPlan = rutasImagenes != null && rutasImagenes.Count > 0
                        ? $"MUY IMPORTANTE (VISIÓN MULTIMODAL): Dirección adjuntó {rutasImagenes.Count} captura(s) de pantalla: {string.Join(", ", rutasImagenes.Select(r => $"`{r}`"))}. USA `read_file` sobre cada una de esas rutas de imagen para inspeccionarlas visualmente e incorporar tus hallazgos visuales al Plan Maestro. "
                        : "";

                    var promptAgy =
                        "Eres Arquitecto Principal del Ecosistema Engrama + agente-estratega-ia. " +
                        bloqueVisualPlan +
                        instruccionModo +
                        $"SEGUNDO usa EXCLUSIVAMENTE tus herramientas nativas de lectura de archivos (`read_file`, `grep_search`, `find_by_name`, `list_dir`) sobre `{workDir}` para inspeccionar los archivos reales relevantes (.Share, Repository, Domain, Controllers, PWA y Worker/SQL si existen). " +
                        "REGLAS ESTRICTAS DE ENTORNO HEADLESS: " +
                        "(1) NO llames `run_command` (ni `db_readonly_query.py`, ni `powershell`, ni `dotnet`): en Windows headless el sandbox bloquea subprocesos de red y ya tienes el volcado SQL completo en el archivo de contexto; " +
                        "(2) PROHIBIDO llamar `write_file`, `edit_file` o crear artifacts externos; " +
                        $"(3) Escribe el documento Markdown `# PLAN MAESTRO — {titulo} (v{numVer})` COMPLETO, extenso, profundo y accionable DIRECTAMENTE en tu respuesta final de texto (stdout), incluyendo: " +
                        (refinamiento != null ? $"`## 0. Resumen de Cambios en Versión v{numVer} (Respecto a v{refinamiento.VersionBase})`, " : "") +
                        "`## 1. Diagnóstico Arquitectónico Actual y Problemas Detectados`, " +
                        "`## 2. Arquitectura Objetivo y Mejoras Pro (Estratega IA)`, " +
                        "`## 3. Reestructura y Diseño de Base de Datos` (con bloque ```sql ... ``` idempotente completo si requiere cambios), " +
                        "`## 4. Contratos en Capa .Share (Objects y DtoModels)`, " +
                        "`## 5. Capa .API (Infrastructure Repository, Domain, Mapper y Controllers Post...)`, " +
                        "`## 6. Pantallas y Flujos Blazor PWA / Worker`, " +
                        "`## 7. Plan de Pruebas E2E Playwright`, " +
                        "`## 8. Estrategia de Ejecución por Fases y Checklist`.";

                    psi.ArgumentList.Add("--disable-slash-commands");
                    psi.ArgumentList.Add("--output-format");
                    psi.ArgumentList.Add("text");
                    psi.ArgumentList.Add("--add-dir");
                    psi.ArgumentList.Add(temp);

                    var dirsExtra = new[]
                    {
                        carpetaAdjuntos,
                        pluginDir,
                        @"D:\Proyectos\Regla-MetodologiaEngrama",
                        @"D:\Proyectos\PlantillaPWA"
                    };
                    foreach (var extra in dirsExtra.Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrWhiteSpace(extra)
                            && Directory.Exists(extra)
                            && !string.Equals(Path.GetFullPath(extra), Path.GetFullPath(workDir), StringComparison.OrdinalIgnoreCase))
                        {
                            psi.ArgumentList.Add("--add-dir");
                            psi.ArgumentList.Add(extra);
                        }
                    }

                    psi.ArgumentList.Add("--print");
                    psi.ArgumentList.Add(promptAgy);
                }
                else
                {
                    var nombreCtx = "ofia-plan-contexto.md";
                    if (!string.Equals(Path.GetFullPath(workDir), Path.GetFullPath(temp), StringComparison.OrdinalIgnoreCase))
                    {
                        contextoEnRepo = Path.Combine(workDir, nombreCtx);
                        await File.WriteAllTextAsync(contextoEnRepo, contexto, Encoding.UTF8, ct);
                    }
                    else
                    {
                        nombreCtx = "contexto-investigacion.md";
                    }

                    var tituloPlano = Regex.Replace(titulo ?? "", @"[\r\n""#]+", " ").Trim();
                    if (tituloPlano.Length > 80) tituloPlano = tituloPlano[..80];
                    var promptCursor = refinamiento == null
                        ? $"Disena el Plan Maestro v1 completo del folio {folio} ({proyecto}: {tituloPlano}). El requerimiento del patron y la auditoria SQL estan en el archivo {nombreCtx} de la raiz de este workspace. Responde unicamente con el Markdown, empezando por # PLAN MAESTRO y con secciones ## de diagnostico, arquitectura, base de datos, contratos, API, pantallas, pruebas y checklist. No edites ningun archivo."
                        : $"Entrega el Plan Maestro v{numVer} completo y autocontenido del folio {folio} ({proyecto}: {tituloPlano}). La orden de cambio y el plan base estan en el archivo {nombreCtx} de la raiz. Responde unicamente con el Markdown, empezando por # PLAN MAESTRO y con ## 0. Resumen de Cambios. No edites ningun archivo.";

                    psi.ArgumentList.Add("-p");
                    psi.ArgumentList.Add("--mode");
                    psi.ArgumentList.Add("plan");
                    psi.ArgumentList.Add("--trust");
                    psi.ArgumentList.Add("--output-format");
                    psi.ArgumentList.Add("text");
                    psi.ArgumentList.Add("--workspace");
                    psi.ArgumentList.Add(workDir);
                    psi.ArgumentList.Add(promptCursor);
                }

                var inicioCli = DateTime.UtcNow.AddSeconds(-2);
                using var proc = Process.Start(psi);
                if (proc == null)
                {
                    logDiagnostico?.Invoke($"{motor}: no se pudo iniciar el proceso {psi.FileName}.");
                    return (null, $"{motor} (no inició)");
                }

                try { proc.StandardInput.Close(); } catch { }

                var lectura = proc.StandardOutput.ReadToEndAsync(ct);
                var error = proc.StandardError.ReadToEndAsync(ct);
                var fin = proc.WaitForExitAsync(ct);
                var espera = await Task.WhenAny(fin, Task.Delay(TimeSpan.FromSeconds(timeoutSegundos), ct));
                if (espera != fin)
                {
                    try { proc.Kill(true); } catch { }
                    logDiagnostico?.Invoke($"{motor} excedió el timeout de {timeoutSegundos}s en {folio} v{numVer}.");
                    return (null, $"{motor} (timeout {timeoutSegundos}s)");
                }

                var stdErr = (await error) ?? "";
                var texto = Limpiar(await lectura);
                if (cliKind != "agy" && (texto.Length < 700 || !texto.Contains("##", StringComparison.Ordinal)))
                {
                    var rescatado = RescatarPlanEscrito(workDir, inicioCli) ?? RescatarPlanDelChat(inicioCli);
                    if (!string.IsNullOrWhiteSpace(rescatado))
                        texto = Limpiar(rescatado);
                }
                if (texto.Length < 700 || !texto.Contains("##", StringComparison.Ordinal))
                {
                    var errCorto = Regex.Replace(stdErr, @"\s+", " ").Trim();
                    if (errCorto.Length > 220) errCorto = errCorto[..220] + "...";
                    var muestra = Regex.Replace(texto, @"\s+", " ").Trim();
                    if (muestra.Length > 40) muestra = muestra[..40];
                    logDiagnostico?.Invoke($"{motor} devolvió salida insuficiente en {folio} v{numVer} (exit={proc.ExitCode}, chars={texto.Length}, muestra='{muestra}', stderr='{errCorto}').");
                    return (null, $"{motor} (respuesta incompleta, exit {proc.ExitCode})");
                }

                return (texto, motor);
            }
            catch (Exception ex)
            {
                logDiagnostico?.Invoke($"Excepción invocando {motor} en {folio}: {ex.Message}");
                return (null, $"{motor} (error de invocación)");
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(contextoEnRepo))
                {
                    try { File.Delete(contextoEnRepo); } catch { }
                }
                try { Directory.Delete(temp, true); } catch { }
            }
        }

        private static string? RescatarPlanEscrito(string workDir, DateTime desdeUtc)
        {
            var dirs = new List<string>();
            if (!string.IsNullOrWhiteSpace(workDir))
                dirs.Add(Path.Combine(workDir, ".cursor", "plans"));
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrWhiteSpace(home))
                dirs.Add(Path.Combine(home, ".cursor", "plans"));

            string? mejor = null;
            var mejorT = DateTime.MinValue;
            foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(dir)) continue;
                IEnumerable<string> files;
                try { files = Directory.EnumerateFiles(dir, "*.md", SearchOption.TopDirectoryOnly); }
                catch { continue; }

                foreach (var file in files)
                {
                    if (file.EndsWith("ofia-plan-contexto.md", StringComparison.OrdinalIgnoreCase)) continue;
                    DateTime escrito;
                    try { escrito = File.GetLastWriteTimeUtc(file); }
                    catch { continue; }
                    if (escrito < desdeUtc || escrito <= mejorT) continue;
                    string cuerpo;
                    try { cuerpo = File.ReadAllText(file); }
                    catch { continue; }
                    if (cuerpo.Length < 700 || !cuerpo.Contains("##", StringComparison.Ordinal)) continue;
                    mejor = cuerpo;
                    mejorT = escrito;
                }
            }
            return mejor;
        }

        /// <summary>
        /// En modo plan el CLI imprime un enlace corto y deja el documento en el chat.
        /// </summary>
        private static string? RescatarPlanDelChat(DateTime desdeUtc)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var chats = Path.Combine(home, ".cursor", "chats");
            if (!Directory.Exists(chats)) return null;

            string? mejor = null;
            var rx = new Regex("\"type\"\\s*:\\s*\"text\"\\s*,\\s*\"text\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.Compiled);
            foreach (var db in Directory.EnumerateFiles(chats, "store.db", SearchOption.AllDirectories))
            {
                DateTime escrito;
                try { escrito = File.GetLastWriteTimeUtc(db); }
                catch { continue; }
                if (escrito < desdeUtc) continue;

                string crudo;
                try { crudo = Encoding.UTF8.GetString(File.ReadAllBytes(db)); }
                catch { continue; }

                foreach (Match m in rx.Matches(crudo))
                {
                    string plano;
                    try { plano = Regex.Unescape(m.Groups[1].Value); }
                    catch { continue; }
                    if (plano.IndexOf('\0') >= 0)
                        plano = plano.Replace("\0", "");
                    if (!EsDocumentoDePlan(plano)) continue;
                    if (mejor == null || plano.Length > mejor.Length)
                        mejor = plano;
                }
            }
            return mejor;
        }

        private static bool EsDocumentoDePlan(string plano)
        {
            if (string.IsNullOrWhiteSpace(plano)) return false;
            if (plano.Length < 700 || plano.Length > 80000) return false;
            if (plano.Any(ch => ch < 32 && ch != '\n' && ch != '\r' && ch != '\t')) return false;
            if (plano.Contains("Todas las Tablas y Columnas Reales", StringComparison.Ordinal)) return false;
            if (plano.Contains("Mapa Oficial de Proyectos", StringComparison.Ordinal)) return false;
            if (plano.IndexOf("Síntesis Ejecutiva", StringComparison.OrdinalIgnoreCase) < 0
                && plano.IndexOf("Sintesis Ejecutiva", StringComparison.OrdinalIgnoreCase) < 0)
                return false;
            if (plano.IndexOf("publicaci", StringComparison.OrdinalIgnoreCase) < 0) return false;
            return Regex.Matches(plano, @"(?m)^##\s+\S").Count >= 2;
        }

        private static (string Kind, string? Bin) ResolverCliParaOficina(int oficina)
        {
            if (oficina == 1)
            {
                var agy = OfiaPcLocal.BuscarAgyCli();
                if (agy != null) return ("agy", agy);
                var cur = OfiaPcLocal.BuscarCursorCli();
                if (cur != null) return ("cursor", cur);
                return ("agy", null);
            }

            var cursor = OfiaPcLocal.BuscarCursorCli();
            if (cursor != null) return ("cursor", cursor);
            var agyFallback = OfiaPcLocal.BuscarAgyCli();
            if (agyFallback != null) return ("agy", agyFallback);
            return ("cursor", null);
        }

        private static string CompletarConHallazgos(string ia, string local, string motor, int numeroVersion)
        {
            var limpio = Limpiar(ia);
            var headerMotor = limpio.Contains("**Motor de Planeación:**", StringComparison.Ordinal)
                ? limpio
                : $"{limpio.TrimEnd()}\n\n---\n- **Versión del Plan:** `v{numeroVersion}` (Activa)\n- **Motor de Planeación:** {motor}";
            var corte = local.IndexOf("## 3. Reglas y Estructura Real", StringComparison.Ordinal);
            var hallazgos = corte >= 0 ? local[corte..] : "";
            if (headerMotor.Contains("## 3. Reglas y Estructura Real", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(hallazgos))
                return headerMotor;
            return headerMotor.TrimEnd() + "\n\n" + hallazgos;
        }

        private static string ExtraerResumenCambios(string markdown, RefinamientoInfo refInfo)
        {
            var m = Regex.Match(
                markdown ?? "",
                @"##\s*0\.\s*Resumen de Cambios[^\r\n]*\r?\n+([\s\S]*?)(?=\r?\n##\s+[1-9]|\z)",
                RegexOptions.IgnoreCase);

            if (m.Success && !string.IsNullOrWhiteSpace(m.Groups[1].Value))
            {
                var txt = m.Groups[1].Value.Trim();
                return txt.Length > 1800 ? txt[..1800] + "..." : txt;
            }

            var instr = refInfo.InstruccionCambio.Trim();
            if (instr.Length > 400) instr = instr[..400] + "...";
            return $"Versión v{refInfo.VersionDestino} refinada sobre v{refInfo.VersionBase} aplicando: {instr}";
        }

        private static string ExtraerSqlPropuesto(string markdown)
        {
            var texto = markdown ?? "";
            var corteAuditoria = texto.IndexOf("## 3. Reglas y Estructura Real", StringComparison.Ordinal);
            if (corteAuditoria > 0)
                texto = texto[..corteAuditoria];

            var matches = Regex.Matches(texto, @"```sql\s*([\s\S]*?)```", RegexOptions.IgnoreCase);
            if (matches.Count == 0) return "";

            var lotesValidos = new List<string>();
            foreach (Match m in matches)
            {
                var bloque = m.Groups[1].Value.Trim();
                if (bloque.Length < 40) continue;
                if (bloque.Contains("DROP DATABASE", StringComparison.OrdinalIgnoreCase)) continue;
                if (bloque.Contains("-- [recortado", StringComparison.OrdinalIgnoreCase)) continue;

                // Evaluar que el bloque completo tenga intención real de migración/esquema (no un SELECT ilustrativo aislado)
                if (!ContieneIntencionMigracionSql(bloque)) continue;

                var subLotes = Regex.Split(bloque, @"(?im)^\s*GO\s*$");
                foreach (var rawLote in subLotes)
                {
                    var lote = rawLote.Trim();
                    if (string.IsNullOrWhiteSpace(lote)) continue;
                    if (!LoteSqlSinVariablesHuerfanas(lote)) continue;
                    lotesValidos.Add(lote);
                }
            }

            if (lotesValidos.Count == 0) return "";
            var sb = new StringBuilder();
            sb.AppendLine("-- Script SQL propuesto en planeación (NO ejecutado; pendiente de revisión humana)");
            foreach (var lote in lotesValidos)
            {
                sb.AppendLine(lote);
                sb.AppendLine("GO");
                sb.AppendLine();
            }
            return sb.ToString().TrimEnd();
        }

        private static bool ContieneIntencionMigracionSql(string sql)
        {
            var sinComentarios = LimpiarComentariosYCadenasSql(sql);
            return Regex.IsMatch(
                sinComentarios,
                @"\b(CREATE\s+(?:OR\s+ALTER\s+)?(?:TABLE|TYPE|PROC|PROCEDURE|INDEX|UNIQUE|VIEW|SCHEMA|FUNCTION|TRIGGER)|ALTER\s+(?:TABLE|PROC|PROCEDURE|VIEW|FUNCTION)|DROP\s+(?:TABLE|PROCEDURE|PROC|INDEX|CONSTRAINT|TYPE)|INSERT\s+INTO|UPDATE\s+\S+\s+SET|MERGE\s+INTO)\b",
                RegexOptions.IgnoreCase);
        }

        private static bool LoteSqlSinVariablesHuerfanas(string lote)
        {
            var limpio = LimpiarComentariosYCadenasSql(lote).Trim();
            if (string.IsNullOrWhiteSpace(limpio))
            {
                // Lote de puros comentarios de encabezado: conservar si es suficientemente descriptivo
                return lote.Length >= 60;
            }

            // Si el lote crea o altera un Stored Procedure / Función / Trigger, sus parámetros @... pertenecen a la firma
            if (Regex.IsMatch(limpio, @"\b(?:CREATE|ALTER)\s+(?:OR\s+ALTER\s+)?(?:PROCEDURE|PROC|FUNCTION|TRIGGER)\b", RegexOptions.IgnoreCase))
                return true;

            var declaradas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match mDecl in Regex.Matches(limpio, @"\bDECLARE\b([\s\S]*?)(?:;|\bBEGIN\b|\bSELECT\b|\bSET\b|\bIF\b|\bINSERT\b|\bUPDATE\b|\bDELETE\b|\bEXEC\b|\z)", RegexOptions.IgnoreCase))
            {
                foreach (Match mv in Regex.Matches(mDecl.Groups[1].Value, @"(?<!@)@[A-Za-z_][A-Za-z0-9_]*"))
                    declaradas.Add(mv.Value);
            }

            foreach (Match mUso in Regex.Matches(limpio, @"(?<!@)@[A-Za-z_][A-Za-z0-9_]*"))
            {
                if (!declaradas.Contains(mUso.Value))
                    return false;
            }

            // Descartar fragmentos de una sola línea que empiezan con IF NOT EXISTS (...) sin cuerpo BEGIN/EXEC/CREATE/INSERT
            if (Regex.IsMatch(limpio, @"^\s*IF\s+(?:NOT\s+)?EXISTS\s*\([^)]+\)\s*$", RegexOptions.IgnoreCase))
                return false;

            return true;
        }

        private static string LimpiarComentariosYCadenasSql(string sql)
        {
            var s = Regex.Replace(sql ?? "", @"/\*[\s\S]*?\*/", " ");
            s = Regex.Replace(s, @"--[^\r\n]*", " ");
            s = Regex.Replace(s, @"N?'(?:''|[^'])*'", "''");
            return s;
        }

        private static string ResumenDe(
            string idea, string proyecto, string esquema, bool usoIa, string motor,
            string rutaSql, int numeroVersion, string? instruccionCambio)
        {
            var baseTexto = !string.IsNullOrWhiteSpace(instruccionCambio) && numeroVersion > 1
                ? $"[v{numeroVersion}] Ajuste aplicado: {(instruccionCambio!.Length > 170 ? instruccionCambio[..170] + "..." : instruccionCambio)}"
                : (idea.Length > 200 ? idea[..200] + "..." : idea);

            var notaIa = usoIa
                ? $"Plan Maestro v{numeroVersion} generado con {motor} sobre el repositorio real y esquema [{(string.IsNullOrWhiteSpace(esquema) ? "N/A" : esquema)}] en solo lectura."
                : $"Diagnóstico preliminar v{numeroVersion} generado sin CLI activo ({motor}).";
            var notaSql = string.IsNullOrWhiteSpace(rutaSql)
                ? ""
                : $" Script SQL v{numeroVersion}: {rutaSql}.";
            return $"{proyecto}: {baseTexto} — {notaIa}{notaSql}";
        }

        private static string Limpiar(string texto)
        {
            var lineas = (texto ?? "").Replace("\r", "").Split('\n');
            return string.Join('\n', lineas.Where(l =>
                l.IndexOf("Password=", StringComparison.OrdinalIgnoreCase) < 0
                && l.IndexOf("ConnectionString", StringComparison.OrdinalIgnoreCase) < 0
                && l.IndexOf("AccountKey=", StringComparison.OrdinalIgnoreCase) < 0
                && l.IndexOf("x-functions-key", StringComparison.OrdinalIgnoreCase) < 0
                && l.IndexOf("Bearer ", StringComparison.OrdinalIgnoreCase) < 0));
        }

        private static string Guardar(
            string raiz, string proyecto, string folio, int numeroVersion, string slug, string contenido, string extension = ".md")
        {
            if (string.IsNullOrWhiteSpace(raiz)) return "";
            var dir = Path.Combine(raiz, proyecto.Replace(" ", ""));
            Directory.CreateDirectory(dir);
            var safeFolio = Regex.Replace(string.IsNullOrWhiteSpace(folio) ? "OFIA" : folio, @"[^A-Za-z0-9_-]", "");
            var nombre = extension == ".md"
                ? $"PLAN-{safeFolio}-v{numeroVersion}-{DateTime.Now:HHmmss}-{slug}.md"
                : $"{DateTime.Now:yyyyMMdd_HHmm}_{safeFolio}_v{numeroVersion}_{slug}.sql";
            var path = Path.Combine(dir, nombre);
            File.WriteAllText(path, contenido, Encoding.UTF8);
            return path;
        }

        private static string Slug(string texto)
        {
            var lower = (texto ?? "").ToLowerInvariant();
            lower = Regex.Replace(lower, @"[^a-z0-9]+", "-").Trim('-');
            if (lower.Length > 36) lower = lower[..36].Trim('-');
            return string.IsNullOrWhiteSpace(lower) ? "plan" : lower;
        }
    }
}
