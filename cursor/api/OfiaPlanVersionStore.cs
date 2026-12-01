using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Almacén Dual-Storage para el versionado iterativo de Planes Maestros (v1 -> v2 -> v3).
    /// - Si la tabla OFIA.PropuestaPlanVersion ya existe en SQL Server, opera de forma nativa sobre SQL
    ///   con auto-migración transparente de cualquier versión previa guardada en JSON/Manifiesto.
    /// - Si el script SQL aún no ha sido ejecutado manualmente, respalda y sincroniza versiones entre
    ///   Oficina 1 (Alan) y Oficina 2 (Magdaleno) vía Sidecar JSON atómico + manifiesto comprimido en OFIA.Propuesta.
    /// Garantiza que solo UNA versión por propuesta tenga bActivo = true.
    /// </summary>
    internal static class OfiaPlanVersionStore
    {
        private const string ManifestPrefix = "<!-- OFIA_VERSIONS_B64:";
        private const string ManifestSuffix = " -->";

        private static readonly Regex RegexManifest = new(
            @"\s*<!--\s*OFIA_VERSIONS_B64:([A-Za-z0-9+/=\s]+?)\s*-->\s*$",
            RegexOptions.Compiled | RegexOptions.Singleline);

        private static readonly Regex RegexSobreIteracion = new(
            @"^\[OFIA_ITERACION\s+vBase=(\d+)\s+vTarget=(\d+)\s+ofi=(\d+)\]:\s*([\s\S]*)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly ConcurrentDictionary<string, SemaphoreSlim> FileLocks = new(StringComparer.OrdinalIgnoreCase);

        private static bool _sqlTablaConfirmada;
        private static DateTime _proximaVerificacionSqlUtc = DateTime.MinValue;

        public sealed record SobreIteracion(int VersionBase, int VersionDestino, int OficinaSolicitante, string Instruccion);

        public static string LimpiarManifest(string? markdown)
        {
            if (string.IsNullOrEmpty(markdown)) return string.Empty;
            return RegexManifest.Replace(markdown, string.Empty).TrimEnd();
        }

        public static bool TryParseSobreIteracion(string? notaPatron, out SobreIteracion sobre)
        {
            sobre = new SobreIteracion(1, 2, 1, string.Empty);
            if (string.IsNullOrWhiteSpace(notaPatron)) return false;
            var m = RegexSobreIteracion.Match(notaPatron.Trim());
            if (!m.Success) return false;
            var vBase = int.TryParse(m.Groups[1].Value, out var vb) && vb >= 1 ? vb : 1;
            var vTarget = int.TryParse(m.Groups[2].Value, out var vt) && vt >= 2 ? vt : vBase + 1;
            var ofi = int.TryParse(m.Groups[3].Value, out var o) && o is 1 or 2 ? o : 1;
            var instr = m.Groups[4].Value.Trim();
            sobre = new SobreIteracion(vBase, vTarget, ofi, instr);
            return !string.IsNullOrWhiteSpace(instr);
        }

        public static string ConstruirSobreIteracion(int versionBase, int versionDestino, int oficinaSolicitante, string instruccion)
        {
            var limpia = (instruccion ?? string.Empty).Trim();
            if (limpia.Length > 1800) limpia = limpia[..1800];
            return $"[OFIA_ITERACION vBase={versionBase} vTarget={versionDestino} ofi={oficinaSolicitante}]: {limpia}";
        }

        public static async Task<bool> TablaSqlExisteAsync(string? cs)
        {
            if (string.IsNullOrWhiteSpace(cs)) return false;
            if (_sqlTablaConfirmada) return true;
            if (DateTime.UtcNow < _proximaVerificacionSqlUtc) return false;

            try
            {
                await using var conn = new SqlConnection(cs);
                await conn.OpenAsync();
                await using var cmd = new SqlCommand(
                    "SELECT CASE WHEN OBJECT_ID(N'OFIA.PropuestaPlanVersion', N'U') IS NOT NULL THEN 1 ELSE 0 END;",
                    conn) { CommandTimeout = 8 };
                var existe = Convert.ToInt32(await cmd.ExecuteScalarAsync()) == 1;
                if (existe)
                    _sqlTablaConfirmada = true;
                else
                    _proximaVerificacionSqlUtc = DateTime.UtcNow.AddSeconds(45);
                return existe;
            }
            catch
            {
                _proximaVerificacionSqlUtc = DateTime.UtcNow.AddSeconds(45);
                return false;
            }
        }

        public static async Task EnriquecerCargaAsync(string? cs, int oficinaLocal, List<OfiaPropuesta> propuestas)
        {
            if (propuestas == null || propuestas.Count == 0) return;

            var haySql = await TablaSqlExisteAsync(cs);
            Dictionary<int, List<OfiaPropuestaPlanVersion>> porPropuestaSql = new();

            if (haySql && !string.IsNullOrWhiteSpace(cs))
            {
                porPropuestaSql = await LeerTodasSqlAsync(cs!);
            }

            foreach (var p in propuestas)
            {
                var rawPlan = p.nvchPlanMaestroMarkdown ?? string.Empty;
                var desdeManifest = ExtraerManifest(rawPlan);
                p.nvchPlanMaestroMarkdown = LimpiarManifest(rawPlan);

                if (TryParseSobreIteracion(p.nvchNotaPatron, out var sobre))
                {
                    p.bIterandoNuevaVersion = p.vchEstatus == "PLANEANDO";
                    p.nvchInstruccionIteracionPendiente = sobre.Instruccion;
                    p.nvchNotaPatron = string.Empty;
                }

                var desdeJson = LeerSidecarLocal(oficinaLocal, p.vchFolio);
                List<OfiaPropuestaPlanVersion> versiones;

                if (haySql && porPropuestaSql.TryGetValue(p.iIdPropuesta, out var listaSql) && listaSql.Count > 0)
                {
                    versiones = listaSql;
                    // Si había más versiones en JSON/Manifiesto previas a correr el script SQL, sincronizarlas una sola vez
                    var extras = CombinarListas(desdeJson, desdeManifest)
                        .Where(v => v.vchEstatusVersion == "LISTA" && versiones.All(s => s.iNumeroVersion != v.iNumeroVersion))
                        .ToList();
                    if (extras.Count > 0 && !string.IsNullOrWhiteSpace(cs))
                    {
                        await SincronizarFaltantesHaciaSqlAsync(cs!, p.iIdPropuesta, extras);
                        var recargadas = await ObtenerVersionesSqlPorPropuestaAsync(cs!, p.iIdPropuesta);
                        if (recargadas.Count > 0) versiones = recargadas;
                    }
                }
                else
                {
                    versiones = CombinarListas(desdeJson, desdeManifest);
                    if (haySql && versiones.Count > 0 && !string.IsNullOrWhiteSpace(cs))
                    {
                        await SincronizarFaltantesHaciaSqlAsync(cs!, p.iIdPropuesta, versiones);
                    }
                }

                if (versiones.Count == 0 && TienePlanReal(p))
                {
                    versiones.Add(SintetizarVersionInicial(p));
                }

                NormalizarUnicaActiva(versiones);
                p.VersionesPlan = versiones.OrderByDescending(v => v.iNumeroVersion).ToList();

                var activa = p.VersionesPlan.FirstOrDefault(v => v.bActivo && v.vchEstatusVersion == "LISTA")
                             ?? p.VersionesPlan.FirstOrDefault(v => v.vchEstatusVersion == "LISTA");

                p.iVersionActiva = activa?.iNumeroVersion ?? 1;
                p.iTotalVersiones = Math.Max(1, p.VersionesPlan.Count(v => v.vchEstatusVersion == "LISTA"));

                if (activa != null && !string.IsNullOrWhiteSpace(activa.nvchPlanMaestroMarkdown))
                {
                    p.nvchPlanMaestroMarkdown = LimpiarManifest(activa.nvchPlanMaestroMarkdown);
                    if (!string.IsNullOrWhiteSpace(activa.nvchResumenEjecutivo))
                        p.nvchResumenEjecutivo = activa.nvchResumenEjecutivo;
                    if (!string.IsNullOrWhiteSpace(activa.nvchRutaArchivoPlan))
                        p.nvchRutaArchivoPlan = activa.nvchRutaArchivoPlan;
                    if (!string.IsNullOrWhiteSpace(activa.nvchRutaScriptSql))
                        p.nvchRutaScriptSqlPendiente = activa.nvchRutaScriptSql;
                }
            }
        }

        public static async Task<List<OfiaPropuestaPlanVersion>> ObtenerVersionesAsync(
            IConfiguration config, OfiaPropuesta? propuesta, int iIdPropuesta)
        {
            var cs = OfiaCampusSql.Cadena(config);
            var ofiLocal = OfiaPcLocal.Id(config);
            var haySql = await TablaSqlExisteAsync(cs);

            var lista = new List<OfiaPropuestaPlanVersion>();
            if (haySql && !string.IsNullOrWhiteSpace(cs))
                lista = await ObtenerVersionesSqlPorPropuestaAsync(cs!, iIdPropuesta);

            if (lista.Count == 0 && propuesta != null)
            {
                var desdeJson = LeerSidecarLocal(ofiLocal, propuesta.vchFolio);
                var desdeManifest = ExtraerManifest(propuesta.nvchPlanMaestroMarkdown);
                lista = CombinarListas(desdeJson, desdeManifest);
                if (lista.Count == 0 && TienePlanReal(propuesta))
                    lista.Add(SintetizarVersionInicial(propuesta));
            }

            NormalizarUnicaActiva(lista);
            return lista.OrderByDescending(v => v.iNumeroVersion).ToList();
        }

        public static async Task<(bool Ok, string Mensaje, int VersionDestino)> SolicitarIteracionAsync(
            IConfiguration config,
            OfiaPropuesta propuesta,
            int? iVersionBase,
            int iIdOficinaSolicitante,
            string instruccionCambio,
            string? tokenPlano = null)
        {
            if (string.IsNullOrWhiteSpace(instruccionCambio) || instruccionCambio.Trim().Length < 8)
                return (false, "Describe con claridad qué cambios o ajustes deseas aplicar al Plan Maestro.", 0);

            if (propuesta.vchEstatus is not ("PENDIENTE_FIRMA_PATRON" or "POSPUESTO" or "RECHAZADO" or "ERROR_COMPILACION"))
                return (false, "La solicitud ya se encuentra en planeación o en ejecución activa.", 0);

            var cs = OfiaCampusSql.Cadena(config);
            var ofiLocal = OfiaPcLocal.Id(config);
            var ofiSol = iIdOficinaSolicitante is 1 or 2 ? iIdOficinaSolicitante : ofiLocal;
            var autor = ofiSol == 2 ? "Magdaleno" : "Alan";

            // 1. Obtener historial actual y garantizar que v1 quede congelada antes de iterar
            var versiones = await ObtenerVersionesAsync(config, propuesta, propuesta.iIdPropuesta);
            versiones = versiones.Where(v => v.vchEstatusVersion == "LISTA").OrderBy(v => v.iNumeroVersion).ToList();
            if (versiones.Count == 0 && TienePlanReal(propuesta))
                versiones.Add(SintetizarVersionInicial(propuesta));

            NormalizarUnicaActiva(versiones);

            var baseNum = iVersionBase.HasValue && versiones.Any(v => v.iNumeroVersion == iVersionBase.Value)
                ? iVersionBase.Value
                : (versiones.FirstOrDefault(v => v.bActivo)?.iNumeroVersion ?? 1);

            var nextVer = (versiones.Count == 0 ? 1 : versiones.Max(v => v.iNumeroVersion)) + 1;
            var borrador = new OfiaPropuestaPlanVersion
            {
                iIdPropuesta = propuesta.iIdPropuesta,
                iNumeroVersion = nextVer,
                iVersionBase = baseNum,
                bActivo = false,
                vchEstatusVersion = "GENERANDO",
                vchOrigen = "ITERACION_PATRON",
                iIdOficinaSolicitante = ofiSol,
                nvchAutorSolicitud = autor,
                nvchInstruccionCambio = instruccionCambio.Trim(),
                dtCreacion = DateTime.UtcNow
            };

            var conBorrador = versiones.Concat(new[] { borrador }).OrderByDescending(v => v.iNumeroVersion).ToList();
            await GuardarSidecarLocalAsync(ofiLocal, propuesta.vchFolio, conBorrador);

            var haySql = await TablaSqlExisteAsync(cs);
            var sobre = ConstruirSobreIteracion(baseNum, nextVer, ofiSol, instruccionCambio.Trim());

            if (!string.IsNullOrWhiteSpace(cs))
            {
                if (haySql)
                {
                    await SincronizarFaltantesHaciaSqlAsync(cs!, propuesta.iIdPropuesta, versiones);
                    await RegistrarBorradorSqlAsync(cs!, borrador);
                }
                else
                {
                    // Respaldar manifiesto de v1..vN en OFIA.Propuesta para que nunca se pierda entre oficinas antes de iterar
                    var activaActual = versiones.FirstOrDefault(v => v.bActivo) ?? versiones.LastOrDefault();
                    if (activaActual != null)
                    {
                        var conManifest = IncrustarManifest(LimpiarManifest(activaActual.nvchPlanMaestroMarkdown), versiones);
                        await ActualizarPlanEspejoSqlAsync(cs!, propuesta.iIdPropuesta, conManifest);
                    }
                }

                var hash = string.IsNullOrWhiteSpace(tokenPlano) ? null : OfiaCampusSql.Sha(tokenPlano.Trim());
                var okSql = await OfiaCampusSql.DecidirAsync(cs!, propuesta.iIdPropuesta, "PLANEANDO", sobre, hash);
                if (!okSql)
                    return (false, "No se pudo iniciar la iteración (verifica que la solicitud siga disponible).", 0);
            }

            return (true, $"Generando versión v{nextVer} del Plan Maestro (basada en v{baseNum}) en Sala de Juntas.", nextVer);
        }

        public static async Task<(string MarkdownParaPropuesta, OfiaPropuestaPlanVersion VersionCreada)> RegistrarNuevaVersionListaAsync(
            IConfiguration config,
            OfiaOrdenCruda orden,
            int oficinaLocal,
            int numeroVersion,
            int? versionBase,
            int oficinaSolicitante,
            string instruccionCambio,
            string resumenCambios,
            string resumenEjecutivo,
            string markdownLimpio,
            string rutaPlan,
            string rutaSql,
            string motorIa)
        {
            var cs = OfiaCampusSql.Cadena(config);
            var haySql = await TablaSqlExisteAsync(cs);

            var previas = new List<OfiaPropuestaPlanVersion>();
            if (haySql && !string.IsNullOrWhiteSpace(cs))
                previas = await ObtenerVersionesSqlPorPropuestaAsync(cs!, orden.iIdPropuesta);

            if (previas.Count == 0)
            {
                var desdeJson = LeerSidecarLocal(oficinaLocal, orden.vchFolio);
                var desdeManifest = ExtraerManifest(orden.nvchPlan);
                previas = CombinarListas(desdeJson, desdeManifest);
            }

            // Si es v2+ y aún no estaba v1 guardada, preservar v1 como histórica (bActivo = false)
            if (numeroVersion > 1 && previas.All(v => v.vchEstatusVersion != "LISTA") && !string.IsNullOrWhiteSpace(orden.nvchPlan))
            {
                var mdV1 = LimpiarManifest(orden.nvchPlan);
                if (!mdV1.StartsWith("modalidad:", StringComparison.OrdinalIgnoreCase) && mdV1.Length > 80)
                {
                    previas.Add(new OfiaPropuestaPlanVersion
                    {
                        iIdPropuesta = orden.iIdPropuesta,
                        iNumeroVersion = 1,
                        iVersionBase = null,
                        bActivo = false,
                        vchEstatusVersion = "LISTA",
                        vchOrigen = "INICIAL",
                        iIdOficinaSolicitante = orden.iIdOficinaDestino,
                        nvchAutorSolicitud = orden.iIdOficinaDestino == 2 ? "Magdaleno" : "Alan",
                        nvchInstruccionCambio = "Generación inicial del Plan Maestro.",
                        nvchResumenCambios = "Versión base inicial v1.",
                        nvchResumenEjecutivo = orden.nvchIdea ?? string.Empty,
                        nvchPlanMaestroMarkdown = mdV1,
                        vchMotorIa = oficinaLocal == 2 ? "Cursor CLI" : "Antigravity CLI",
                        dtCreacion = DateTime.UtcNow.AddMinutes(-5)
                    });
                }
            }

            previas = previas
                .Where(v => v.vchEstatusVersion == "LISTA" && v.iNumeroVersion != numeroVersion)
                .ToList();

            foreach (var old in previas)
                old.bActivo = false;

            var nueva = new OfiaPropuestaPlanVersion
            {
                iIdPropuesta = orden.iIdPropuesta,
                iNumeroVersion = numeroVersion,
                iVersionBase = numeroVersion <= 1 ? null : versionBase,
                bActivo = true,
                vchEstatusVersion = "LISTA",
                vchOrigen = numeroVersion <= 1 ? "INICIAL" : "ITERACION_PATRON",
                iIdOficinaSolicitante = oficinaSolicitante is 1 or 2 ? oficinaSolicitante : orden.iIdOficinaDestino,
                nvchAutorSolicitud = (oficinaSolicitante == 2 || (oficinaSolicitante <= 0 && orden.iIdOficinaDestino == 2)) ? "Magdaleno" : "Alan",
                nvchInstruccionCambio = numeroVersion <= 1 ? "Generación inicial del Plan Maestro." : instruccionCambio,
                nvchResumenCambios = string.IsNullOrWhiteSpace(resumenCambios)
                    ? (numeroVersion <= 1 ? "Versión base inicial v1." : $"Ajustes aplicados sobre v{versionBase ?? (numeroVersion - 1)}.")
                    : resumenCambios,
                nvchResumenEjecutivo = resumenEjecutivo,
                nvchPlanMaestroMarkdown = LimpiarManifest(markdownLimpio),
                nvchRutaArchivoPlan = rutaPlan ?? string.Empty,
                nvchRutaScriptSql = rutaSql ?? string.Empty,
                vchMotorIa = motorIa ?? string.Empty,
                dtCreacion = DateTime.UtcNow,
                dtActivacion = DateTime.UtcNow
            };

            previas.Add(nueva);
            var ordenadas = previas.OrderByDescending(v => v.iNumeroVersion).ToList();
            await GuardarSidecarLocalAsync(oficinaLocal, orden.vchFolio, ordenadas);

            if (haySql && !string.IsNullOrWhiteSpace(cs))
            {
                await GuardarNuevaVersionActivaSqlAsync(cs!, orden.iIdPropuesta, previas);
                return (nueva.nvchPlanMaestroMarkdown, nueva);
            }

            var conManifest = IncrustarManifest(nueva.nvchPlanMaestroMarkdown, ordenadas);
            return (conManifest, nueva);
        }

        public static async Task CancelarIteracionFallidaConservandoActivaAsync(
            IConfiguration config, OfiaOrdenCruda orden, int oficinaLocal, int versionFallida, string motivo)
        {
            var cs = OfiaCampusSql.Cadena(config);
            var lista = LeerSidecarLocal(oficinaLocal, orden.vchFolio)
                .Where(v => v.vchEstatusVersion == "LISTA" && v.iNumeroVersion != versionFallida)
                .ToList();
            NormalizarUnicaActiva(lista);
            if (lista.Count > 0)
                await GuardarSidecarLocalAsync(oficinaLocal, orden.vchFolio, lista);

            if (string.IsNullOrWhiteSpace(cs)) return;
            var haySql = await TablaSqlExisteAsync(cs);

            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            var sql = haySql
                ? @"
DELETE FROM OFIA.PropuestaPlanVersion
WHERE iIdPropuesta = @id AND (vchEstatusVersion IN ('GENERANDO','ERROR') OR (iNumeroVersion = @ver AND bActivo = 0));
UPDATE OFIA.Propuesta
SET vchEstatus = 'PENDIENTE_FIRMA_PATRON',
    nvchNotaPatron = CASE WHEN nvchNotaPatron LIKE '[[]OFIA_ITERACION%' THEN N'' ELSE nvchNotaPatron END
WHERE iIdPropuesta = @id;
INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
SELECT iIdOficinaDestino, iIdAgenteAutor, iIdPropuesta, 'ERROR', LEFT(@motivo, 300)
FROM OFIA.Propuesta WHERE iIdPropuesta = @id;"
                : @"
UPDATE OFIA.Propuesta
SET vchEstatus = 'PENDIENTE_FIRMA_PATRON',
    nvchNotaPatron = CASE WHEN nvchNotaPatron LIKE '[[]OFIA_ITERACION%' THEN N'' ELSE nvchNotaPatron END
WHERE iIdPropuesta = @id;
INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
SELECT iIdOficinaDestino, iIdAgenteAutor, iIdPropuesta, 'ERROR', LEFT(@motivo, 300)
FROM OFIA.Propuesta WHERE iIdPropuesta = @id;";

            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@id", orden.iIdPropuesta);
            cmd.Parameters.AddWithValue("@ver", versionFallida);
            cmd.Parameters.AddWithValue("@motivo", motivo ?? "No se pudo completar la nueva versión; se mantuvo activa la versión anterior.");
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task<(bool Ok, string Mensaje, OfiaPropuestaPlanVersion? Activa)> ActivarVersionAsync(
            IConfiguration config, OfiaPropuesta propuesta, int iNumeroVersion)
        {
            var cs = OfiaCampusSql.Cadena(config);
            var ofiLocal = OfiaPcLocal.Id(config);
            var versiones = await ObtenerVersionesAsync(config, propuesta, propuesta.iIdPropuesta);
            var lista = versiones.Where(v => v.vchEstatusVersion == "LISTA").ToList();

            var elegida = lista.FirstOrDefault(v => v.iNumeroVersion == iNumeroVersion);
            if (elegida == null)
                return (false, $"No se encontró la versión v{iNumeroVersion} lista para esta solicitud.", null);

            foreach (var v in lista)
            {
                v.bActivo = v.iNumeroVersion == iNumeroVersion;
                if (v.bActivo) v.dtActivacion = DateTime.UtcNow;
            }

            var ordenadas = lista.OrderByDescending(v => v.iNumeroVersion).ToList();
            await GuardarSidecarLocalAsync(ofiLocal, propuesta.vchFolio, ordenadas);

            var haySql = await TablaSqlExisteAsync(cs);
            if (!string.IsNullOrWhiteSpace(cs))
            {
                if (haySql)
                {
                    await SincronizarFaltantesHaciaSqlAsync(cs!, propuesta.iIdPropuesta, ordenadas);
                    await ActivarEnSqlAsync(cs!, propuesta.iIdPropuesta, iNumeroVersion);
                }
                else
                {
                    var mdConManifest = IncrustarManifest(LimpiarManifest(elegida.nvchPlanMaestroMarkdown), ordenadas);
                    await ActualizarPropuestaDesdeVersionEspejoSqlAsync(cs!, propuesta.iIdPropuesta, elegida, mdConManifest);
                }
            }

            return (true, $"Versión v{iNumeroVersion} restaurada como activa para ejecución (las demás versiones quedaron deshabilitadas).", elegida);
        }

        private static bool TienePlanReal(OfiaPropuesta p)
        {
            var md = LimpiarManifest(p.nvchPlanMaestroMarkdown);
            return !string.IsNullOrWhiteSpace(md)
                   && !md.TrimStart().StartsWith("modalidad:", StringComparison.OrdinalIgnoreCase)
                   && !md.Contains("El plan no viaja", StringComparison.Ordinal);
        }

        private static OfiaPropuestaPlanVersion SintetizarVersionInicial(OfiaPropuesta p) => new()
        {
            iIdVersion = 1,
            iIdPropuesta = p.iIdPropuesta,
            iNumeroVersion = 1,
            iVersionBase = null,
            bActivo = true,
            vchEstatusVersion = "LISTA",
            vchOrigen = "INICIAL",
            iIdOficinaSolicitante = p.iIdOficinaDestino > 0 ? p.iIdOficinaDestino : 1,
            nvchAutorSolicitud = p.iIdOficinaDestino == 2 ? "Magdaleno" : "Alan",
            nvchInstruccionCambio = "Generación inicial del Plan Maestro.",
            nvchResumenCambios = "Versión base inicial v1.",
            nvchResumenEjecutivo = p.nvchResumenEjecutivo ?? string.Empty,
            nvchPlanMaestroMarkdown = LimpiarManifest(p.nvchPlanMaestroMarkdown),
            nvchRutaArchivoPlan = p.nvchRutaArchivoPlan ?? string.Empty,
            nvchRutaScriptSql = p.nvchRutaScriptSqlPendiente ?? string.Empty,
            vchMotorIa = p.iIdOficinaAutor == 2 ? "Cursor CLI" : "Antigravity CLI",
            dtCreacion = p.dtCreacion,
            dtActivacion = p.dtCreacion
        };

        private static void NormalizarUnicaActiva(List<OfiaPropuestaPlanVersion> versiones)
        {
            var listas = versiones.Where(v => v.vchEstatusVersion == "LISTA").OrderByDescending(v => v.iNumeroVersion).ToList();
            if (listas.Count == 0) return;

            var activas = listas.Where(v => v.bActivo).ToList();
            if (activas.Count == 1) return;

            var ganadora = activas.FirstOrDefault() ?? listas.First();
            foreach (var v in versiones)
                v.bActivo = v.vchEstatusVersion == "LISTA" && v.iNumeroVersion == ganadora.iNumeroVersion;
        }

        private static List<OfiaPropuestaPlanVersion> CombinarListas(
            List<OfiaPropuestaPlanVersion> primaria,
            List<OfiaPropuestaPlanVersion> secundaria)
        {
            var mapa = new Dictionary<int, OfiaPropuestaPlanVersion>();
            foreach (var s in secundaria)
            {
                s.nvchPlanMaestroMarkdown = LimpiarManifest(s.nvchPlanMaestroMarkdown);
                mapa[s.iNumeroVersion] = s;
            }
            foreach (var p in primaria)
            {
                p.nvchPlanMaestroMarkdown = LimpiarManifest(p.nvchPlanMaestroMarkdown);
                mapa[p.iNumeroVersion] = p;
            }
            return mapa.Values.OrderByDescending(x => x.iNumeroVersion).ToList();
        }

        private static string RutaSidecar(int oficina, string folio)
        {
            var safe = Regex.Replace(folio ?? "sin-folio", @"[^A-Za-z0-9_-]", "_");
            var dir = Path.Combine(OfiaPcLocal.Planes(oficina), "_versiones");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, $"{safe}.versions.json");
        }

        private static List<OfiaPropuestaPlanVersion> LeerSidecarLocal(int oficina, string folio)
        {
            if (string.IsNullOrWhiteSpace(folio)) return new List<OfiaPropuestaPlanVersion>();
            try
            {
                var path = RutaSidecar(oficina, folio);
                if (!File.Exists(path)) return new List<OfiaPropuestaPlanVersion>();
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var lista = JsonSerializer.Deserialize<List<OfiaPropuestaPlanVersion>>(fs);
                return lista ?? new List<OfiaPropuestaPlanVersion>();
            }
            catch
            {
                return new List<OfiaPropuestaPlanVersion>();
            }
        }

        private static async Task GuardarSidecarLocalAsync(int oficina, string folio, List<OfiaPropuestaPlanVersion> versiones)
        {
            if (string.IsNullOrWhiteSpace(folio)) return;
            var path = RutaSidecar(oficina, folio);
            var sem = FileLocks.GetOrAdd(path, _ => new SemaphoreSlim(1, 1));
            await sem.WaitAsync();
            try
            {
                var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var limpios = versiones.Select(v => new OfiaPropuestaPlanVersion
                {
                    iIdVersion = v.iIdVersion,
                    iIdPropuesta = v.iIdPropuesta,
                    iNumeroVersion = v.iNumeroVersion,
                    iVersionBase = v.iVersionBase,
                    bActivo = v.bActivo,
                    vchEstatusVersion = v.vchEstatusVersion,
                    vchOrigen = v.vchOrigen,
                    iIdOficinaSolicitante = v.iIdOficinaSolicitante,
                    nvchAutorSolicitud = v.nvchAutorSolicitud,
                    nvchInstruccionCambio = v.nvchInstruccionCambio,
                    nvchResumenCambios = v.nvchResumenCambios,
                    nvchResumenEjecutivo = v.nvchResumenEjecutivo,
                    nvchPlanMaestroMarkdown = LimpiarManifest(v.nvchPlanMaestroMarkdown),
                    nvchRutaArchivoPlan = v.nvchRutaArchivoPlan,
                    nvchRutaScriptSql = v.nvchRutaScriptSql,
                    vchMotorIa = v.vchMotorIa,
                    dtCreacion = v.dtCreacion,
                    dtActivacion = v.dtActivacion
                }).OrderByDescending(v => v.iNumeroVersion).ToList();

                var json = JsonSerializer.Serialize(limpios, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(tmp, json, Encoding.UTF8);
                File.Move(tmp, path, overwrite: true);
            }
            catch
            {
            }
            finally
            {
                sem.Release();
            }
        }

        private static string IncrustarManifest(string markdownLimpio, List<OfiaPropuestaPlanVersion> versiones)
        {
            try
            {
                var soloListas = versiones
                    .Where(v => v.vchEstatusVersion == "LISTA")
                    .OrderByDescending(v => v.iNumeroVersion)
                    .Take(8)
                    .Select(v => new OfiaPropuestaPlanVersion
                    {
                        iIdPropuesta = v.iIdPropuesta,
                        iNumeroVersion = v.iNumeroVersion,
                        iVersionBase = v.iVersionBase,
                        bActivo = v.bActivo,
                        vchEstatusVersion = "LISTA",
                        vchOrigen = v.vchOrigen,
                        iIdOficinaSolicitante = v.iIdOficinaSolicitante,
                        nvchAutorSolicitud = v.nvchAutorSolicitud,
                        nvchInstruccionCambio = v.nvchInstruccionCambio,
                        nvchResumenCambios = v.nvchResumenCambios,
                        nvchResumenEjecutivo = v.nvchResumenEjecutivo,
                        nvchPlanMaestroMarkdown = LimpiarManifest(v.nvchPlanMaestroMarkdown),
                        nvchRutaArchivoPlan = v.nvchRutaArchivoPlan,
                        nvchRutaScriptSql = v.nvchRutaScriptSql,
                        vchMotorIa = v.vchMotorIa,
                        dtCreacion = v.dtCreacion,
                        dtActivacion = v.dtActivacion
                    })
                    .ToList();

                var jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(soloListas));
                using var ms = new MemoryStream();
                using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
                {
                    gz.Write(jsonBytes, 0, jsonBytes.Length);
                }
                var b64 = Convert.ToBase64String(ms.ToArray());
                if (b64.Length > 240_000) return markdownLimpio;
                return $"{markdownLimpio.TrimEnd()}\n\n{ManifestPrefix}{b64}{ManifestSuffix}";
            }
            catch
            {
                return markdownLimpio;
            }
        }

        private static List<OfiaPropuestaPlanVersion> ExtraerManifest(string? rawMarkdown)
        {
            if (string.IsNullOrWhiteSpace(rawMarkdown)) return new List<OfiaPropuestaPlanVersion>();
            var m = RegexManifest.Match(rawMarkdown);
            if (!m.Success) return new List<OfiaPropuestaPlanVersion>();
            try
            {
                var compressed = Convert.FromBase64String(m.Groups[1].Value.Trim());
                using var input = new MemoryStream(compressed);
                using var gz = new GZipStream(input, CompressionMode.Decompress);
                using var sr = new StreamReader(gz, Encoding.UTF8);
                var json = sr.ReadToEnd();
                return JsonSerializer.Deserialize<List<OfiaPropuestaPlanVersion>>(json) ?? new List<OfiaPropuestaPlanVersion>();
            }
            catch
            {
                return new List<OfiaPropuestaPlanVersion>();
            }
        }

        private static async Task<Dictionary<int, List<OfiaPropuestaPlanVersion>>> LeerTodasSqlAsync(string cs)
        {
            var res = new Dictionary<int, List<OfiaPropuestaPlanVersion>>();
            const string sql = @"
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
SELECT iIdVersion, iIdPropuesta, iNumeroVersion, iVersionBase, bActivo, vchEstatusVersion,
       vchOrigen, iIdOficinaSolicitante, nvchAutorSolicitud, nvchInstruccionCambio,
       nvchResumenCambios, nvchResumenEjecutivo, nvchPlanMaestroMarkdown,
       nvchRutaArchivoPlan, nvchRutaScriptSql, vchMotorIa, dtCreacion, dtActivacion
FROM OFIA.PropuestaPlanVersion
ORDER BY iIdPropuesta, iNumeroVersion DESC;";

            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 20 };
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var v = MapearFilaSql(r);
                if (!res.TryGetValue(v.iIdPropuesta, out var list))
                {
                    list = new List<OfiaPropuestaPlanVersion>();
                    res[v.iIdPropuesta] = list;
                }
                list.Add(v);
            }
            return res;
        }

        private static async Task<List<OfiaPropuestaPlanVersion>> ObtenerVersionesSqlPorPropuestaAsync(string cs, int iIdPropuesta)
        {
            var list = new List<OfiaPropuestaPlanVersion>();
            const string sql = @"
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;
SELECT iIdVersion, iIdPropuesta, iNumeroVersion, iVersionBase, bActivo, vchEstatusVersion,
       vchOrigen, iIdOficinaSolicitante, nvchAutorSolicitud, nvchInstruccionCambio,
       nvchResumenCambios, nvchResumenEjecutivo, nvchPlanMaestroMarkdown,
       nvchRutaArchivoPlan, nvchRutaScriptSql, vchMotorIa, dtCreacion, dtActivacion
FROM OFIA.PropuestaPlanVersion
WHERE iIdPropuesta = @id
ORDER BY iNumeroVersion DESC;";

            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
                list.Add(MapearFilaSql(r));
            return list;
        }

        private static OfiaPropuestaPlanVersion MapearFilaSql(SqlDataReader r) => new()
        {
            iIdVersion = r.GetInt32(0),
            iIdPropuesta = r.GetInt32(1),
            iNumeroVersion = r.GetInt32(2),
            iVersionBase = r.IsDBNull(3) ? null : r.GetInt32(3),
            bActivo = r.GetBoolean(4),
            vchEstatusVersion = r.IsDBNull(5) ? "LISTA" : r.GetString(5),
            vchOrigen = r.IsDBNull(6) ? "INICIAL" : r.GetString(6),
            iIdOficinaSolicitante = r.IsDBNull(7) ? 1 : r.GetInt32(7),
            nvchAutorSolicitud = r.IsDBNull(8) ? "" : r.GetString(8),
            nvchInstruccionCambio = r.IsDBNull(9) ? "" : r.GetString(9),
            nvchResumenCambios = r.IsDBNull(10) ? "" : r.GetString(10),
            nvchResumenEjecutivo = r.IsDBNull(11) ? "" : r.GetString(11),
            nvchPlanMaestroMarkdown = LimpiarManifest(r.IsDBNull(12) ? "" : r.GetString(12)),
            nvchRutaArchivoPlan = r.IsDBNull(13) ? "" : r.GetString(13),
            nvchRutaScriptSql = r.IsDBNull(14) ? "" : r.GetString(14),
            vchMotorIa = r.IsDBNull(15) ? "" : r.GetString(15),
            dtCreacion = DateTime.SpecifyKind(r.GetDateTime(16), DateTimeKind.Utc),
            dtActivacion = r.IsDBNull(17) ? null : DateTime.SpecifyKind(r.GetDateTime(17), DateTimeKind.Utc)
        };

        private static async Task SincronizarFaltantesHaciaSqlAsync(string cs, int iIdPropuesta, List<OfiaPropuestaPlanVersion> versiones)
        {
            try
            {
                await using var conn = new SqlConnection(cs);
                await conn.OpenAsync();
                foreach (var v in versiones.Where(x => x.vchEstatusVersion == "LISTA").OrderBy(x => x.iNumeroVersion))
                {
                    const string sql = @"
IF NOT EXISTS (SELECT 1 FROM OFIA.PropuestaPlanVersion WHERE iIdPropuesta = @id AND iNumeroVersion = @num)
BEGIN
    DECLARE @yaHayActiva BIT = CASE WHEN EXISTS (SELECT 1 FROM OFIA.PropuestaPlanVersion WHERE iIdPropuesta = @id AND bActivo = 1) THEN 1 ELSE 0 END;
    INSERT INTO OFIA.PropuestaPlanVersion (
        iIdPropuesta, iNumeroVersion, iVersionBase, bActivo, vchEstatusVersion, vchOrigen,
        iIdOficinaSolicitante, nvchAutorSolicitud, nvchInstruccionCambio, nvchResumenCambios,
        nvchResumenEjecutivo, nvchPlanMaestroMarkdown, nvchRutaArchivoPlan, nvchRutaScriptSql,
        vchMotorIa, dtCreacion, dtActivacion
    )
    VALUES (
        @id, @num, @base, CASE WHEN @act = 1 AND @yaHayActiva = 0 THEN 1 ELSE 0 END, 'LISTA', @orig,
        @ofi, @aut, @instr, @resC, @resE, @md, @rutaP, @rutaS, @mot, @dtC, @dtA
    );
END";
                    await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
                    AgregarParametrosVersion(cmd, iIdPropuesta, v);
                    await cmd.ExecuteNonQueryAsync();
                }
            }
            catch
            {
            }
        }

        private static async Task RegistrarBorradorSqlAsync(string cs, OfiaPropuestaPlanVersion borrador)
        {
            const string sql = @"
DELETE FROM OFIA.PropuestaPlanVersion
WHERE iIdPropuesta = @id AND vchEstatusVersion IN ('GENERANDO','ERROR') AND bActivo = 0;

IF NOT EXISTS (SELECT 1 FROM OFIA.PropuestaPlanVersion WHERE iIdPropuesta = @id AND iNumeroVersion = @num)
BEGIN
    INSERT INTO OFIA.PropuestaPlanVersion (
        iIdPropuesta, iNumeroVersion, iVersionBase, bActivo, vchEstatusVersion, vchOrigen,
        iIdOficinaSolicitante, nvchAutorSolicitud, nvchInstruccionCambio, dtCreacion
    )
    VALUES (@id, @num, @base, 0, 'GENERANDO', 'ITERACION_PATRON', @ofi, @aut, @instr, SYSUTCDATETIME());
END";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@id", borrador.iIdPropuesta);
            cmd.Parameters.AddWithValue("@num", borrador.iNumeroVersion);
            cmd.Parameters.AddWithValue("@base", (object?)borrador.iVersionBase ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@ofi", borrador.iIdOficinaSolicitante);
            cmd.Parameters.AddWithValue("@aut", borrador.nvchAutorSolicitud ?? "Dirección");
            cmd.Parameters.AddWithValue("@instr", borrador.nvchInstruccionCambio ?? "");
            await cmd.ExecuteNonQueryAsync();
        }

        private static async Task GuardarNuevaVersionActivaSqlAsync(string cs, int iIdPropuesta, List<OfiaPropuestaPlanVersion> todas)
        {
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            await using (var cmdOff = new SqlCommand(@"
DELETE FROM OFIA.PropuestaPlanVersion WHERE iIdPropuesta = @id AND vchEstatusVersion IN ('GENERANDO','ERROR') AND bActivo = 0;
UPDATE OFIA.PropuestaPlanVersion SET bActivo = 0 WHERE iIdPropuesta = @id AND bActivo = 1;", conn, (SqlTransaction)tx))
            {
                cmdOff.Parameters.AddWithValue("@id", iIdPropuesta);
                await cmdOff.ExecuteNonQueryAsync();
            }

            foreach (var v in todas.OrderBy(x => x.iNumeroVersion))
            {
                const string sqlUpsert = @"
IF EXISTS (SELECT 1 FROM OFIA.PropuestaPlanVersion WHERE iIdPropuesta = @id AND iNumeroVersion = @num)
BEGIN
    UPDATE OFIA.PropuestaPlanVersion
    SET bActivo = @act,
        vchEstatusVersion = 'LISTA',
        nvchResumenCambios = @resC,
        nvchResumenEjecutivo = @resE,
        nvchPlanMaestroMarkdown = @md,
        nvchRutaArchivoPlan = @rutaP,
        nvchRutaScriptSql = @rutaS,
        vchMotorIa = @mot,
        dtActivacion = CASE WHEN @act = 1 THEN SYSUTCDATETIME() ELSE dtActivacion END
    WHERE iIdPropuesta = @id AND iNumeroVersion = @num;
END
ELSE
BEGIN
    INSERT INTO OFIA.PropuestaPlanVersion (
        iIdPropuesta, iNumeroVersion, iVersionBase, bActivo, vchEstatusVersion, vchOrigen,
        iIdOficinaSolicitante, nvchAutorSolicitud, nvchInstruccionCambio, nvchResumenCambios,
        nvchResumenEjecutivo, nvchPlanMaestroMarkdown, nvchRutaArchivoPlan, nvchRutaScriptSql,
        vchMotorIa, dtCreacion, dtActivacion
    )
    VALUES (
        @id, @num, @base, @act, 'LISTA', @orig,
        @ofi, @aut, @instr, @resC, @resE, @md, @rutaP, @rutaS, @mot, @dtC, @dtA
    );
END";
                await using var cmd = new SqlCommand(sqlUpsert, conn, (SqlTransaction)tx) { CommandTimeout = 20 };
                AgregarParametrosVersion(cmd, iIdPropuesta, v);
                await cmd.ExecuteNonQueryAsync();
            }

            await tx.CommitAsync();
        }

        private static async Task ActivarEnSqlAsync(string cs, int iIdPropuesta, int iNumeroVersion)
        {
            const string sql = @"
BEGIN TRAN;
UPDATE OFIA.PropuestaPlanVersion SET bActivo = 0 WHERE iIdPropuesta = @id AND bActivo = 1;
UPDATE OFIA.PropuestaPlanVersion SET bActivo = 1, dtActivacion = SYSUTCDATETIME() WHERE iIdPropuesta = @id AND iNumeroVersion = @num;

UPDATE p
SET p.nvchResumenEjecutivo = v.nvchResumenEjecutivo,
    p.nvchPlanMaestroMarkdown = v.nvchPlanMaestroMarkdown,
    p.nvchRutaArchivoPlan = v.nvchRutaArchivoPlan,
    p.nvchRutaScriptSqlPendiente = CASE WHEN LEN(v.nvchRutaScriptSql) > 0 THEN v.nvchRutaScriptSql ELSE p.nvchRutaScriptSqlPendiente END
FROM OFIA.Propuesta p
INNER JOIN OFIA.PropuestaPlanVersion v ON v.iIdPropuesta = p.iIdPropuesta AND v.iNumeroVersion = @num
WHERE p.iIdPropuesta = @id;

UPDATE OFIA.TokenCorreo
SET bUsado = 1, dtUso = SYSUTCDATETIME(), vchAccionAplicada = 'VERSION_SUPERADA'
WHERE iIdPropuesta = @id AND bUsado = 0;

INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
SELECT p.iIdOficinaDestino, p.iIdAgenteAutor, p.iIdPropuesta, 'PLAN_MAESTRO',
       LEFT(CONCAT(N'Versión v', @num, N' restaurada como activa en ', p.vchFolio, N' (demás versiones deshabilitadas).'), 300)
FROM OFIA.Propuesta p WHERE p.iIdPropuesta = @id;
COMMIT TRAN;";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 20 };
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            cmd.Parameters.AddWithValue("@num", iNumeroVersion);
            await cmd.ExecuteNonQueryAsync();
        }

        private static async Task ActualizarPlanEspejoSqlAsync(string cs, int iIdPropuesta, string markdownConManifest)
        {
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(
                "UPDATE OFIA.Propuesta SET nvchPlanMaestroMarkdown = @md WHERE iIdPropuesta = @id;", conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            cmd.Parameters.AddWithValue("@md", markdownConManifest ?? "");
            await cmd.ExecuteNonQueryAsync();
        }

        private static async Task ActualizarPropuestaDesdeVersionEspejoSqlAsync(
            string cs, int iIdPropuesta, OfiaPropuestaPlanVersion v, string markdownConManifest)
        {
            const string sql = @"
UPDATE OFIA.Propuesta
SET nvchResumenEjecutivo = @resE,
    nvchPlanMaestroMarkdown = @md,
    nvchRutaArchivoPlan = @rutaP,
    nvchRutaScriptSqlPendiente = CASE WHEN LEN(@rutaS) > 0 THEN @rutaS ELSE nvchRutaScriptSqlPendiente END
WHERE iIdPropuesta = @id;

UPDATE OFIA.TokenCorreo
SET bUsado = 1, dtUso = SYSUTCDATETIME(), vchAccionAplicada = 'VERSION_SUPERADA'
WHERE iIdPropuesta = @id AND bUsado = 0;

INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
SELECT p.iIdOficinaDestino, p.iIdAgenteAutor, p.iIdPropuesta, 'PLAN_MAESTRO',
       LEFT(CONCAT(N'Versión v', @num, N' restaurada como activa en ', p.vchFolio, N' (demás versiones deshabilitadas).'), 300)
FROM OFIA.Propuesta p WHERE p.iIdPropuesta = @id;";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            cmd.Parameters.AddWithValue("@num", v.iNumeroVersion);
            cmd.Parameters.AddWithValue("@resE", Cortar(v.nvchResumenEjecutivo, 1900));
            cmd.Parameters.AddWithValue("@md", markdownConManifest ?? "");
            cmd.Parameters.AddWithValue("@rutaP", Cortar(v.nvchRutaArchivoPlan, 400));
            cmd.Parameters.AddWithValue("@rutaS", Cortar(v.nvchRutaScriptSql, 400));
            await cmd.ExecuteNonQueryAsync();
        }

        private static void AgregarParametrosVersion(SqlCommand cmd, int iIdPropuesta, OfiaPropuestaPlanVersion v)
        {
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            cmd.Parameters.AddWithValue("@num", v.iNumeroVersion);
            cmd.Parameters.AddWithValue("@base", (object?)v.iVersionBase ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@act", v.bActivo);
            cmd.Parameters.AddWithValue("@orig", Cortar(v.vchOrigen, 30));
            cmd.Parameters.AddWithValue("@ofi", v.iIdOficinaSolicitante > 0 ? v.iIdOficinaSolicitante : 1);
            cmd.Parameters.AddWithValue("@aut", Cortar(v.nvchAutorSolicitud, 120));
            cmd.Parameters.AddWithValue("@instr", v.nvchInstruccionCambio ?? "");
            cmd.Parameters.AddWithValue("@resC", Cortar(v.nvchResumenCambios, 1950));
            cmd.Parameters.AddWithValue("@resE", Cortar(v.nvchResumenEjecutivo, 1950));
            cmd.Parameters.AddWithValue("@md", LimpiarManifest(v.nvchPlanMaestroMarkdown));
            cmd.Parameters.AddWithValue("@rutaP", Cortar(v.nvchRutaArchivoPlan, 400));
            cmd.Parameters.AddWithValue("@rutaS", Cortar(v.nvchRutaScriptSql, 400));
            cmd.Parameters.AddWithValue("@mot", Cortar(v.vchMotorIa, 80));
            cmd.Parameters.AddWithValue("@dtC", v.dtCreacion == default ? DateTime.UtcNow : v.dtCreacion);
            cmd.Parameters.AddWithValue("@dtA", (object?)v.dtActivacion ?? DBNull.Value);
        }

        private static string Cortar(string? txt, int max)
        {
            txt ??= string.Empty;
            return txt.Length <= max ? txt : txt[..max];
        }
    }
}
