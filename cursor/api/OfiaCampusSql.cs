using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Generic;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Lectura y escritura de OFIA.*. No abre dbo ni GCIA salvo el procedimiento de correo que ya existe.
    /// </summary>
    internal static class OfiaCampusSql
    {
        public static string? Cadena(IConfiguration config)
        {
            var cs = config.GetConnectionString("EngramaCloudConnection");
            return string.IsNullOrWhiteSpace(cs) ? null : cs;
        }

        public static async Task<string?> HuellaAsync(string cs)
        {
            const string sql = @"
DECLARE @verHash VARCHAR(40) = '';
IF OBJECT_ID(N'OFIA.PropuestaPlanVersion', N'U') IS NOT NULL
BEGIN
    SELECT @verHash = CONCAT(
        CAST(COUNT(*) AS VARCHAR(20)), ':',
        CAST(ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(iIdVersion, iIdPropuesta, iNumeroVersion, bActivo, vchEstatusVersion)), 0) AS VARCHAR(20))
    )
    FROM OFIA.PropuestaPlanVersion;
END

DECLARE @qaHash VARCHAR(60) = CONCAT(
    CAST((SELECT COUNT(*) FROM OFIA.Mensaje WHERE iIdPropuesta IS NOT NULL AND nvchTexto LIKE N'[[]QA1|%') AS VARCHAR(20)), ':',
    CAST(ISNULL((SELECT MAX(iIdMensaje) FROM OFIA.Mensaje WHERE iIdPropuesta IS NOT NULL AND nvchTexto LIKE N'[[]QA1|%'), 0) AS VARCHAR(20)), ':',
    CAST(ISNULL((SELECT SUM(CAST(bLeido AS INT)) FROM OFIA.Mensaje WHERE iIdPropuesta IS NOT NULL AND nvchTexto LIKE N'[[]QA1|%'), 0) AS VARCHAR(20))
);

SELECT CONCAT(
    CAST((SELECT COUNT(*) FROM OFIA.Oficina) AS varchar(20)), '|',
    CAST((SELECT COUNT(*) FROM OFIA.Oficina WHERE dtUltimoLatido > DATEADD(SECOND, -65, SYSUTCDATETIME())) AS varchar(10)), '|',
    CAST((SELECT COUNT(*) FROM OFIA.AgenteEstado) AS varchar(20)), '|',
    CAST(ISNULL((SELECT CHECKSUM_AGG(BINARY_CHECKSUM(iIdAgente, vchZonaActual, vchEstadoAnimacion, iCubiculoX, iCubiculoY, CHECKSUM(ISNULL(nvchPensamientoActual, N'')))) FROM OFIA.AgenteEstado), 0) AS varchar(20)), '|',
    CAST((SELECT COUNT(*) FROM OFIA.Propuesta) AS varchar(20)), '|',
    ISNULL(CONVERT(varchar(23), (SELECT MAX(ISNULL(dtFinEjecucion, ISNULL(dtDecisionPatron, dtCreacion))) FROM OFIA.Propuesta), 121), ''), '|',
    CAST(ISNULL((SELECT CHECKSUM_AGG(BINARY_CHECKSUM(iIdPropuesta, vchEstatus, bCompilacionExitosa, LEN(ISNULL(nvchPlanMaestroMarkdown, N'')), CHECKSUM(LEFT(ISNULL(nvchRutaArchivoPlan, N''), 240)), CHECKSUM(LEFT(ISNULL(nvchNotaPatron, N''), 300)))) FROM OFIA.Propuesta), 0) AS varchar(20)), '|',
    @verHash, '|',
    @qaHash, '|',
    CAST((SELECT COUNT(*) FROM OFIA.OficinaCorreo) AS varchar(20)))";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            var o = await cmd.ExecuteScalarAsync();
            return o as string;
        }

        public static async Task<OfiaCarga?> CargarAsync(string cs)
        {
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            var carga = new OfiaCarga();

            await using (var cmd = new SqlCommand(@"
SELECT iIdOficina, nvchNombre, nvchDueno, nvchHost, nvchRaizProyectos, vchRuntime,
       vchBridgeSharedKeyHash, nvchAvatarPatron, dtUltimoLatido, nvchUrlPublica, nvchUltimoError
FROM OFIA.Oficina ORDER BY iIdOficina", conn) { CommandTimeout = 20 })
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    carga.Oficinas.Add(new OfiaOficina
                    {
                        iIdOficina = r.GetInt32(0),
                        nvchNombre = r.GetString(1),
                        nvchDueno = r.GetString(2),
                        nvchHost = r.IsDBNull(3) ? "" : r.GetString(3),
                        nvchRaizProyectos = r.GetString(4),
                        vchRuntime = r.GetString(5),
                        vchBridgeSharedKeyHash = r.IsDBNull(6) ? "" : r.GetString(6),
                        nvchAvatarPatron = r.IsDBNull(7) ? "" : r.GetString(7),
                        dtUltimoLatido = UtcN(r, 8),
                        nvchUrlPublica = r.IsDBNull(9) ? "http://localhost:5180" : r.GetString(9),
                        nvchUltimoError = r.IsDBNull(10) ? "" : r.GetString(10)
                    });
                }
            }

            if (carga.Oficinas.Count == 0) return null;

            await using (var cmd = new SqlCommand(@"
SELECT iIdOficina, nvchEmail, bRecibePropuestas, bRecibeDeLaOtraOficina
FROM OFIA.OficinaCorreo", conn) { CommandTimeout = 20 })
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    carga.Correos.Add(new OfiaOficinaCorreo
                    {
                        iIdOficina = r.GetInt32(0),
                        nvchEmail = r.GetString(1),
                        bRecibePropuestas = r.GetBoolean(2),
                        bRecibeDeLaOtraOficina = r.GetBoolean(3)
                    });
                }
            }

            await using (var cmd = new SqlCommand(@"
SELECT iIdAgente, iIdOficina, vchCodigoAgente, nvchNombreMostrar, nvchRolCorto, vchColorAvatar,
       nvchProyectoObjetivo, nvchRutaRepositorio, vchEsquemaObjetivo, bSoloLectura, vchZonaActual,
       iCubiculoX, iCubiculoY, iPosX, iPosY, vchEstadoAnimacion, nvchPensamientoActual,
       bAutonomoActivo, iMinutosIntervaloPatrulla, iMotivacion, dtUltimoLatido
FROM OFIA.AgenteEstado ORDER BY iIdOficina, iIdAgente", conn) { CommandTimeout = 20 })
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    carga.Agentes.Add(new OfiaAgenteEstado
                    {
                        iIdAgente = r.GetInt32(0),
                        iIdOficina = r.GetInt32(1),
                        vchCodigoAgente = r.GetString(2),
                        nvchNombreMostrar = r.GetString(3),
                        nvchRolCorto = r.GetString(4),
                        vchColorAvatar = r.IsDBNull(5) ? "#3B82F6" : r.GetString(5),
                        nvchProyectoObjetivo = r.GetString(6),
                        nvchRutaRepositorio = r.GetString(7),
                        vchEsquemaObjetivo = r.IsDBNull(8) ? "" : r.GetString(8),
                        bSoloLectura = r.GetBoolean(9),
                        vchZonaActual = r.GetString(10),
                        iCubiculoX = r.GetInt32(11),
                        iCubiculoY = r.GetInt32(12),
                        iPosX = r.GetInt32(13),
                        iPosY = r.GetInt32(14),
                        vchEstadoAnimacion = r.GetString(15),
                        nvchPensamientoActual = r.IsDBNull(16) ? "" : r.GetString(16),
                        bAutonomoActivo = r.GetBoolean(17),
                        iMinutosIntervaloPatrulla = r.GetInt32(18),
                        iMotivacion = r.GetInt32(19),
                        dtUltimoLatido = Utc(r, 20)
                    });
                }
            }

            await using (var cmd = new SqlCommand(@"
SELECT p.iIdPropuesta, p.vchFolio, p.iIdAgenteAutor, a.iIdOficina, p.iIdOficinaDestino,
       a.vchCodigoAgente, a.nvchNombreMostrar, a.vchColorAvatar,
       p.nvchProyecto, p.vchCategoria, p.vchSeveridad, p.nvchTitulo, p.nvchResumenEjecutivo,
       p.nvchPlanMaestroMarkdown, p.nvchRutaArchivoPlan, p.vchHuellaDeduplicacion, p.vchEstatus,
       p.nvchNotaPatron, p.vchRamaGit, p.nvchRutaWorktree, p.nvchRutaScriptSqlPendiente,
       p.bCompilacionExitosa, p.nvchResumenEjecucion,        p.dtCreacion, p.dtDecisionPatron, p.dtFinEjecucion,
       t.bUsado, t.dtExpiracion
FROM OFIA.Propuesta p
INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
OUTER APPLY (
    SELECT TOP 1 bUsado, dtExpiracion FROM OFIA.TokenCorreo
    WHERE iIdPropuesta = p.iIdPropuesta ORDER BY iIdToken DESC) t
ORDER BY p.iIdPropuesta", conn) { CommandTimeout = 20 })
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    var expira = r.IsDBNull(27) ? (DateTime?)null : Utc(r, 27);
                    carga.Propuestas.Add(new OfiaPropuesta
                    {
                        iIdPropuesta = r.GetInt32(0),
                        vchFolio = r.GetString(1),
                        iIdAgenteAutor = r.GetInt32(2),
                        iIdOficinaAutor = r.GetInt32(3),
                        iIdOficinaDestino = r.GetInt32(4),
                        vchCodigoAgente = r.GetString(5),
                        nvchNombreAgente = r.GetString(6),
                        vchColorAvatar = r.IsDBNull(7) ? "#3B82F6" : r.GetString(7),
                        nvchProyecto = r.GetString(8),
                        vchCategoria = r.GetString(9),
                        vchSeveridad = r.GetString(10),
                        nvchTitulo = r.GetString(11),
                        nvchResumenEjecutivo = r.GetString(12),
                        nvchPlanMaestroMarkdown = r.IsDBNull(13) ? "" : r.GetString(13),
                        nvchRutaArchivoPlan = r.IsDBNull(14) ? "" : r.GetString(14),
                        vchHuellaDeduplicacion = r.IsDBNull(15) ? "" : r.GetString(15),
                        vchEstatus = r.GetString(16),
                        nvchNotaPatron = r.IsDBNull(17) ? "" : r.GetString(17),
                        vchRamaGit = r.IsDBNull(18) ? "" : r.GetString(18),
                        nvchRutaWorktree = r.IsDBNull(19) ? "" : r.GetString(19),
                        nvchRutaScriptSqlPendiente = r.IsDBNull(20) ? "" : r.GetString(20),
                        bCompilacionExitosa = !r.IsDBNull(21) && r.GetBoolean(21),
                        nvchResumenEjecucion = r.IsDBNull(22) ? "" : r.GetString(22),
                        dtCreacion = Utc(r, 23),
                        dtDecisionPatron = UtcN(r, 24),
                        dtFinEjecucion = UtcN(r, 25),
                        bTokenYaUsado = !r.IsDBNull(26) && r.GetBoolean(26),
                        bTokenExpirado = expira.HasValue && expira.Value < DateTime.UtcNow
                    });
                }
            }

            await using (var cmd = new SqlCommand(@"
SELECT TOP 50 e.iIdEvento, e.iIdOficina, e.iIdAgente, a.vchCodigoAgente, a.nvchNombreMostrar, a.vchColorAvatar,
       ISNULL(e.iIdPropuesta, 0), e.vchTipoEvento, e.nvchMensajeCorto, e.dtFecha
FROM OFIA.BitacoraEvento e
INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = e.iIdAgente
ORDER BY e.dtFecha DESC", conn) { CommandTimeout = 20 })
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    carga.Eventos.Add(new OfiaEventoBitacora
                    {
                        iIdEvento = r.GetInt64(0),
                        iIdOficina = r.GetInt32(1),
                        iIdAgente = r.GetInt32(2),
                        vchCodigoAgente = r.GetString(3),
                        nvchNombreAgente = r.GetString(4),
                        vchColorAvatar = r.IsDBNull(5) ? "#3B82F6" : r.GetString(5),
                        iIdPropuesta = r.GetInt32(6),
                        vchTipoEvento = r.GetString(7),
                        nvchMensajeCorto = r.GetString(8),
                        dtFecha = Utc(r, 9)
                    });
                }
            }

            return carga;
        }

        public static async Task LatidoOficinaAsync(string cs, int iIdOficina, string host)
        {
            const string sql = @"
UPDATE OFIA.Oficina
SET dtUltimoLatido = SYSUTCDATETIME(),
    nvchHost = CASE WHEN @host = N'' THEN nvchHost ELSE @host END
WHERE iIdOficina = @id";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
            cmd.Parameters.AddWithValue("@id", iIdOficina);
            cmd.Parameters.AddWithValue("@host", host ?? "");
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task ActualizarRutaAsync(string cs, int iIdOficina, string codigo, string ruta)
        {
            const string sql = @"
UPDATE OFIA.AgenteEstado
SET nvchRutaRepositorio = @ruta
WHERE iIdOficina = @ofi AND vchCodigoAgente = @cod";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
            cmd.Parameters.AddWithValue("@ruta", Recortar(ruta, 400));
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            cmd.Parameters.AddWithValue("@cod", codigo);
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task MoverAgenteAsync(string cs, int iIdOficina, string codigo, string zona, string anim, string pensamiento)
        {
            const string sql = @"
UPDATE OFIA.AgenteEstado
SET vchZonaActual = @zona, vchEstadoAnimacion = @anim, nvchPensamientoActual = @pens, dtUltimoLatido = SYSUTCDATETIME()
WHERE iIdOficina = @ofi AND vchCodigoAgente = @cod";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
            cmd.Parameters.AddWithValue("@zona", zona);
            cmd.Parameters.AddWithValue("@anim", anim);
            cmd.Parameters.AddWithValue("@pens", (pensamiento ?? "").Length > 500 ? pensamiento![..500] : (pensamiento ?? ""));
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            cmd.Parameters.AddWithValue("@cod", codigo);
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task<bool> HuellaOcupadaAsync(string cs, string huella, int iIdOficina, string codigoAgente)
        {
            const string sql = @"
SELECT CASE WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta WHERE vchHuellaDeduplicacion = @h)
   OR EXISTS (
        SELECT 1 FROM OFIA.Propuesta p
        INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
        WHERE a.iIdOficina = @ofi AND a.vchCodigoAgente = @cod
          AND p.vchEstatus IN ('PLANEANDO','PENDIENTE_FIRMA_PATRON','APROBADO_EN_COLA','PROGRAMANDO_WORKTREE','VALIDANDO_QA','CORRIGIENDO_ERRORES','ENTREGANDO_REPORTE','EN_REVISION_PATRON','POSPUESTO')
   ) THEN 1 ELSE 0 END";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@h", huella);
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            cmd.Parameters.AddWithValue("@cod", codigoAgente);
            var o = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(o) == 1;
        }

        public static async Task<(int Id, string Folio, string Token)> InsertarPropuestaAsync(
            string cs, int iIdAgenteAutor, int iIdOficinaDestino, string proyecto, string categoria, string severidad,
            string titulo, string resumen, string plan, string rutaPlan, string huella, string estatus)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var hash = Sha(token);
            const string sql = @"
DECLARE @iNext INT = ISNULL((SELECT MAX(iIdPropuesta) FROM OFIA.Propuesta), 0) + 1;
DECLARE @folio VARCHAR(30) = CONCAT('OFIA-', FORMAT(SYSUTCDATETIME(), 'yyyyMMdd'), '-', RIGHT('0000' + CAST(@iNext AS VARCHAR(10)), 4));
INSERT INTO OFIA.Propuesta (
    vchFolio, iIdAgenteAutor, iIdOficinaDestino, nvchProyecto, vchCategoria, vchSeveridad,
    nvchTitulo, nvchResumenEjecutivo, nvchPlanMaestroMarkdown, nvchRutaArchivoPlan, vchHuellaDeduplicacion, vchEstatus, dtCreacion)
VALUES (
    @folio, @agente, @dest, @proy, @cat, @sev, @tit, @res, @plan, @ruta, @huella, @est, SYSUTCDATETIME());
DECLARE @id INT = CAST(SCOPE_IDENTITY() AS INT);
IF @est <> 'PLANEANDO'
    INSERT INTO OFIA.TokenCorreo (iIdPropuesta, vchTokenHash, dtExpiracion)
    VALUES (@id, @hash, DATEADD(HOUR, 72, SYSUTCDATETIME()));
INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
VALUES (@dest, @agente, @id, 'PROPUESTA', LEFT(CONCAT(N'Propuesta ', @folio, N': ', @tit), 300));
SELECT @id, @folio;";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 20 };
            cmd.Parameters.AddWithValue("@agente", iIdAgenteAutor);
            cmd.Parameters.AddWithValue("@dest", iIdOficinaDestino);
            cmd.Parameters.AddWithValue("@proy", Recortar(proyecto, 100));
            cmd.Parameters.AddWithValue("@cat", Recortar(categoria, 40));
            cmd.Parameters.AddWithValue("@sev", Recortar(severidad, 20));
            cmd.Parameters.AddWithValue("@tit", Recortar(titulo, 250));
            cmd.Parameters.AddWithValue("@res", Recortar(resumen, 2000));
            cmd.Parameters.AddWithValue("@plan", plan ?? "");
            cmd.Parameters.AddWithValue("@ruta", Recortar(rutaPlan, 400));
            cmd.Parameters.AddWithValue("@huella", huella);
            cmd.Parameters.AddWithValue("@est", estatus);
            cmd.Parameters.AddWithValue("@hash", hash);
            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) throw new InvalidOperationException("OFIA no devolvió el folio.");
            return (r.GetInt32(0), r.GetString(1), estatus == "PLANEANDO" ? "" : token);
        }

        public static async Task<OfiaPropuesta?> PorTokenAsync(string cs, string hash)
        {
            const string sql = @"
SELECT p.iIdPropuesta, p.vchFolio, p.iIdAgenteAutor, a.iIdOficina, p.iIdOficinaDestino,
       a.vchCodigoAgente, a.nvchNombreMostrar, p.nvchProyecto, p.vchCategoria, p.vchSeveridad,
       p.nvchTitulo, p.nvchResumenEjecutivo, p.nvchPlanMaestroMarkdown, p.vchEstatus, p.nvchNotaPatron,
       t.bUsado, t.dtExpiracion
FROM OFIA.TokenCorreo t
INNER JOIN OFIA.Propuesta p ON p.iIdPropuesta = t.iIdPropuesta
INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
WHERE t.vchTokenHash = @hash";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@hash", hash);
            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            var expira = Utc(r, 16);
            return new OfiaPropuesta
            {
                iIdPropuesta = r.GetInt32(0),
                vchFolio = r.GetString(1),
                iIdAgenteAutor = r.GetInt32(2),
                iIdOficinaAutor = r.GetInt32(3),
                iIdOficinaDestino = r.GetInt32(4),
                vchCodigoAgente = r.GetString(5),
                nvchNombreAgente = r.GetString(6),
                nvchProyecto = r.GetString(7),
                vchCategoria = r.GetString(8),
                vchSeveridad = r.GetString(9),
                nvchTitulo = r.GetString(10),
                nvchResumenEjecutivo = r.GetString(11),
                nvchPlanMaestroMarkdown = r.IsDBNull(12) ? "" : r.GetString(12),
                vchEstatus = r.GetString(13),
                nvchNotaPatron = r.IsDBNull(14) ? "" : r.GetString(14),
                bTokenYaUsado = r.GetBoolean(15),
                bTokenExpirado = expira < DateTime.UtcNow
            };
        }

        public static async Task<bool> DecidirAsync(string cs, int iIdPropuesta, string decision, string nota, string? tokenHash)
        {
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            if (!string.IsNullOrWhiteSpace(tokenHash))
            {
                await using var tok = new SqlCommand(@"
UPDATE OFIA.TokenCorreo
SET bUsado = 1, dtUso = SYSUTCDATETIME(), vchAccionAplicada = @dec
WHERE vchTokenHash = @hash AND iIdPropuesta = @id AND bUsado = 0 AND dtExpiracion > SYSUTCDATETIME()", conn, (SqlTransaction)tx);
                tok.Parameters.AddWithValue("@dec", decision);
                tok.Parameters.AddWithValue("@hash", tokenHash);
                tok.Parameters.AddWithValue("@id", iIdPropuesta);
                if (await tok.ExecuteNonQueryAsync() != 1)
                {
                    await tx.RollbackAsync();
                    return false;
                }
            }

            await using (var prop = new SqlCommand(@"
UPDATE OFIA.Propuesta
SET vchEstatus = @dec,
    nvchNotaPatron = @nota,
    dtDecisionPatron = SYSUTCDATETIME(),
    dtFinEjecucion = CASE WHEN @dec = 'COMPLETADO' THEN SYSUTCDATETIME() WHEN @dec IN ('APROBADO_EN_COLA','CORRIGIENDO_ERRORES','PLANEANDO') THEN NULL ELSE dtFinEjecucion END
WHERE iIdPropuesta = @id
  AND vchEstatus IN ('PENDIENTE_FIRMA_PATRON','POSPUESTO','APROBADO_EN_COLA','ERROR_COMPILACION','RECHAZADO','EN_REVISION_PATRON','ENTREGANDO_REPORTE','COMPLETADO')", conn, (SqlTransaction)tx))
            {
                prop.Parameters.AddWithValue("@dec", decision);
                prop.Parameters.AddWithValue("@nota", nota ?? "");
                prop.Parameters.AddWithValue("@id", iIdPropuesta);
                if (await prop.ExecuteNonQueryAsync() != 1)
                {
                    await tx.RollbackAsync();
                    return false;
                }
            }

            await tx.CommitAsync();
            return true;
        }

        public static async Task<bool> ReclamarAsync(string cs, int iIdOficina, int iIdPropuesta)
        {
            var raizWorktree = iIdOficina == 1 ? @"D:\Proyectos\.worktrees\" : @"C:\AgenteConecta\.worktrees\";
            const string sql = @"
UPDATE p
SET p.vchEstatus = 'PROGRAMANDO_WORKTREE',
    p.nvchRutaWorktree = CONCAT(@wtBase, a.vchCodigoAgente)
FROM OFIA.Propuesta p
INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
WHERE p.iIdPropuesta = @id
  AND p.iIdOficinaDestino = @ofi
  AND p.vchEstatus = 'APROBADO_EN_COLA'";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            cmd.Parameters.AddWithValue("@wtBase", raizWorktree);
            return await cmd.ExecuteNonQueryAsync() == 1;
        }

        public static async Task ReportarAsync(string cs, int iIdOficina, int iIdPropuesta, string estatus, string rama, string worktree, string sqlPendiente, bool ok, string resumen)
        {
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using (var cmd = new SqlCommand("OFIA.spSaveOfiaResultadoEjecucion", conn)
            {
                CommandType = CommandType.StoredProcedure,
                CommandTimeout = 15
            })
            {
                cmd.Parameters.AddWithValue("@iIdOficina", iIdOficina);
                cmd.Parameters.AddWithValue("@iIdPropuesta", iIdPropuesta);
                cmd.Parameters.AddWithValue("@vchEstatus", estatus ?? "");
                cmd.Parameters.AddWithValue("@vchRamaGit", rama ?? "");
                cmd.Parameters.AddWithValue("@nvchRutaWorktree", worktree ?? "");
                cmd.Parameters.AddWithValue("@nvchRutaScriptSqlPendiente", sqlPendiente ?? "");
                cmd.Parameters.AddWithValue("@bCompilacionExitosa", ok);
                cmd.Parameters.AddWithValue("@nvchResumenEjecucion", resumen ?? "");
                await cmd.ExecuteNonQueryAsync();
            }

            // Si pasa a EN_REVISION_PATRON, conservar dtFinEjecucion = NULL para que no se cierre hasta visto bueno del Patrón
            if (string.Equals(estatus, "EN_REVISION_PATRON", StringComparison.OrdinalIgnoreCase))
            {
                await using var cmdRev = new SqlCommand(@"
UPDATE OFIA.Propuesta
SET vchEstatus = 'EN_REVISION_PATRON', dtFinEjecucion = NULL
WHERE iIdPropuesta = @id AND iIdOficinaDestino = @ofi;", conn) { CommandTimeout = 10 };
                cmdRev.Parameters.AddWithValue("@id", iIdPropuesta);
                cmdRev.Parameters.AddWithValue("@ofi", iIdOficina);
                await cmdRev.ExecuteNonQueryAsync();
            }
        }

        public static async Task<(bool Ok, string NuevoEstatus, string Folio, int IdOficina, string CodigoAgente)> ResolverPruebasPatronAsync(
            string cs, int iIdPropuesta, bool aprobarCierre, string tipoIncidencia, string detalleIncidencia, string? tokenHash = null)
        {
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            if (!string.IsNullOrWhiteSpace(tokenHash))
            {
                await using var tok = new SqlCommand(@"
UPDATE OFIA.TokenCorreo
SET bUsado = 1, dtUso = SYSUTCDATETIME(), vchAccionAplicada = @acc
WHERE vchTokenHash = @hash AND iIdPropuesta = @id AND bUsado = 0 AND dtExpiracion > SYSUTCDATETIME()", conn, (SqlTransaction)tx);
                tok.Parameters.AddWithValue("@acc", aprobarCierre ? "CIERRE_PRUEBAS" : "DEVOLUCION_PRUEBAS");
                tok.Parameters.AddWithValue("@hash", tokenHash);
                tok.Parameters.AddWithValue("@id", iIdPropuesta);
                await tok.ExecuteNonQueryAsync();
            }

            string folio = "";
            int idOfi = 1;
            int idAgente = 0;
            string codAgente = "";
            string notaPrevia = "";
            string estatusActual = "";

            await using (var cmdSel = new SqlCommand(@"
SELECT p.vchFolio, a.iIdOficina, a.iIdAgente, a.vchCodigoAgente, ISNULL(p.nvchNotaPatron, N''), p.vchEstatus
FROM OFIA.Propuesta p
INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
WHERE p.iIdPropuesta = @id;", conn, (SqlTransaction)tx))
            {
                cmdSel.Parameters.AddWithValue("@id", iIdPropuesta);
                await using var r = await cmdSel.ExecuteReaderAsync();
                if (!await r.ReadAsync())
                {
                    await tx.RollbackAsync();
                    return (false, "", "", 0, "");
                }
                folio = r.GetString(0);
                idOfi = r.GetInt32(1);
                idAgente = r.GetInt32(2);
                codAgente = r.GetString(3);
                notaPrevia = r.GetString(4);
                estatusActual = r.GetString(5);
            }

            if (aprobarCierre)
            {
                if (estatusActual is not ("EN_REVISION_PATRON" or "ENTREGANDO_REPORTE" or "COMPILADO_LISTO" or "COMPLETADO"))
                {
                    await tx.RollbackAsync();
                    return (false, estatusActual, folio, idOfi, codAgente);
                }

                const string sqlCerrar = @"
UPDATE OFIA.Propuesta
SET vchEstatus = 'COMPLETADO',
    bCompilacionExitosa = 1,
    dtDecisionPatron = SYSUTCDATETIME(),
    dtFinEjecucion = SYSUTCDATETIME()
WHERE iIdPropuesta = @id;

UPDATE OFIA.AgenteEstado
SET vchZonaActual = 'SALA_VIDEOJUEGOS',
    vchEstadoAnimacion = 'PLAYING_GAMES',
    nvchPensamientoActual = LEFT(CONCAT(N'Pruebas validadas al 100% en ', @folio, N'. Descansando en Sala Recreativa.'), 500),
    dtUltimoLatido = SYSUTCDATETIME()
WHERE iIdAgente = @ag;

INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
VALUES (@ofi, @ag, @id, 'WORKTREE', LEFT(CONCAT(N'Dirección validó pruebas y cerró ', @folio, N'. Agente liberado.'), 300));";

                await using var cmdC = new SqlCommand(sqlCerrar, conn, (SqlTransaction)tx) { CommandTimeout = 15 };
                cmdC.Parameters.AddWithValue("@id", iIdPropuesta);
                cmdC.Parameters.AddWithValue("@folio", folio);
                cmdC.Parameters.AddWithValue("@ag", idAgente);
                cmdC.Parameters.AddWithValue("@ofi", idOfi);
                await cmdC.ExecuteNonQueryAsync();
                await tx.CommitAsync();
                return (true, "COMPLETADO", folio, idOfi, codAgente);
            }

            // Devolver al agente para corregir error detectado en pruebas (permite EN_REVISION_PATRON, COMPLETADO y ERROR_COMPILACION)
            var etiquetaTipo = string.IsNullOrWhiteSpace(tipoIncidencia) ? "PRUEBAS" : tipoIncidencia.Trim().ToUpperInvariant();
            var encabezadoInc = $"[INCIDENCIA DIRECCIÓN {DateTime.Now:yyyy-MM-dd HH:mm} | {etiquetaTipo}]";
            var cuerpoInc = (detalleIncidencia ?? "").Trim();
            var nuevaNota = string.IsNullOrWhiteSpace(notaPrevia) || notaPrevia.StartsWith("[OFIA_ITERACION", StringComparison.OrdinalIgnoreCase)
                ? $"{encabezadoInc}\n{cuerpoInc}"
                : $"{encabezadoInc}\n{cuerpoInc}\n---\n{notaPrevia}";

            // Respetar columna física OFIA.Propuesta.nvchNotaPatron NVARCHAR(1000)
            if (nuevaNota.Length > 980)
                nuevaNota = nuevaNota[..980];

            const string sqlDevolver = @"
UPDATE OFIA.Propuesta
SET vchEstatus = 'CORRIGIENDO_ERRORES',
    nvchNotaPatron = @nota,
    bCompilacionExitosa = 0,
    dtDecisionPatron = SYSUTCDATETIME(),
    dtFinEjecucion = NULL
WHERE iIdPropuesta = @id;

UPDATE OFIA.AgenteEstado
SET vchZonaActual = 'CUBICULO',
    vchEstadoAnimacion = 'FIXING',
    nvchPensamientoActual = LEFT(CONCAT(N'Corrigiendo incidencia reportada por Dirección en ', @folio, N' (', @tipo, N').'), 500),
    dtUltimoLatido = SYSUTCDATETIME()
WHERE iIdAgente = @ag;

INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
VALUES (@ofi, @ag, @id, 'WORKTREE', LEFT(CONCAT(N'Dirección devolvió ', @folio, N' para corregir incidencia (', @tipo, N').'), 300));";

            await using var cmdD = new SqlCommand(sqlDevolver, conn, (SqlTransaction)tx) { CommandTimeout = 15 };
            cmdD.Parameters.AddWithValue("@id", iIdPropuesta);
            cmdD.Parameters.AddWithValue("@nota", nuevaNota);
            cmdD.Parameters.AddWithValue("@folio", folio);
            cmdD.Parameters.AddWithValue("@tipo", Recortar(etiquetaTipo, 25));
            cmdD.Parameters.AddWithValue("@ag", idAgente);
            cmdD.Parameters.AddWithValue("@ofi", idOfi);
            await cmdD.ExecuteNonQueryAsync();
            await tx.CommitAsync();
            return (true, "CORRIGIENDO_ERRORES", folio, idOfi, codAgente);
        }

        public const string CorreoOficinaMagdaleno = "iscmagdaleno@gmail.com";

        public static async Task AsegurarCorreoOficinaAsync(string cs, int iIdOficina, string email)
        {
            const string sql = @"
UPDATE OFIA.OficinaCorreo
SET bRecibePropuestas = 1
WHERE iIdOficina = @ofi AND nvchEmail = @email;

IF @@ROWCOUNT = 0
   AND NOT EXISTS (SELECT 1 FROM OFIA.OficinaCorreo WHERE iIdOficina = @ofi AND bRecibePropuestas = 1)
    INSERT INTO OFIA.OficinaCorreo (iIdOficina, nvchEmail, bRecibePropuestas, bRecibeDeLaOtraOficina)
    VALUES (@ofi, @email, 1, 0);";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            cmd.Parameters.AddWithValue("@email", email);
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task<bool> EnfriamientoActivoAsync(string cs, int iIdOficina, int minutos)
        {
            const string sql = @"
SELECT CASE WHEN EXISTS (
    SELECT 1 FROM OFIA.Propuesta
    WHERE iIdOficinaDestino = @ofi
      AND dtCreacion > DATEADD(MINUTE, -@min, SYSUTCDATETIME())
) THEN 1 ELSE 0 END";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            cmd.Parameters.AddWithValue("@min", minutos);
            var o = await cmd.ExecuteScalarAsync();
            return Convert.ToInt32(o) == 1;
        }

        public static async Task<List<OfiaOrdenCruda>> ListarOrdenesPorPlanearAsync(string cs, int iIdOficina)
        {
            const string sql = @"
SELECT p.iIdPropuesta, p.vchFolio, p.nvchTitulo, p.nvchResumenEjecutivo, p.nvchPlanMaestroMarkdown,
       p.iIdOficinaDestino, a.vchCodigoAgente, a.nvchNombreMostrar, a.nvchProyectoObjetivo,
       a.nvchRutaRepositorio, a.vchEsquemaObjetivo, p.nvchNotaPatron
FROM OFIA.Propuesta p
INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
WHERE a.iIdOficina = @ofi
  AND (
        p.vchEstatus = 'PLANEANDO'
        OR (
            p.vchEstatus = 'PENDIENTE_FIRMA_PATRON'
            AND p.vchCategoria = 'ORDEN_PATRON'
            AND p.dtEnvioCorreo IS NULL
            AND p.nvchPlanMaestroMarkdown LIKE '%El plan no viaja%'
        )
      )";
            var lista = new List<OfiaOrdenCruda>();
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                lista.Add(new OfiaOrdenCruda
                {
                    iIdPropuesta = r.GetInt32(0),
                    vchFolio = r.GetString(1),
                    nvchTitulo = r.GetString(2),
                    nvchIdea = r.IsDBNull(3) ? "" : r.GetString(3),
                    nvchPlan = r.IsDBNull(4) ? "" : r.GetString(4),
                    iIdOficinaDestino = r.GetInt32(5),
                    vchCodigoAgente = r.GetString(6),
                    nvchNombreAgente = r.GetString(7),
                    nvchProyecto = r.IsDBNull(8) ? "" : r.GetString(8),
                    nvchRutaRepositorio = r.IsDBNull(9) ? "" : r.GetString(9),
                    vchEsquema = r.IsDBNull(10) ? "" : r.GetString(10),
                    nvchNotaPatron = r.IsDBNull(11) ? "" : r.GetString(11)
                });
            }
            return lista;
        }

        public static async Task<string?> EntregarPlanAsync(
            string cs, int iIdPropuesta, string resumen, string plan, string ruta, string estatus, string rutaSql = "", int numeroVersion = 1)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
            var hash = Sha(token);
            const string sql = @"
UPDATE OFIA.Propuesta
SET nvchResumenEjecutivo = @res,
    nvchPlanMaestroMarkdown = @plan,
    nvchRutaArchivoPlan = @ruta,
    nvchRutaScriptSqlPendiente = CASE WHEN LEN(@rutaSql) > 0 THEN @rutaSql ELSE nvchRutaScriptSqlPendiente END,
    nvchNotaPatron = CASE WHEN nvchNotaPatron LIKE '[[]OFIA_ITERACION%' THEN N'' ELSE nvchNotaPatron END,
    vchEstatus = @est
WHERE iIdPropuesta = @id
  AND vchEstatus IN ('PLANEANDO','PENDIENTE_FIRMA_PATRON');
IF @@ROWCOUNT = 1
BEGIN
    UPDATE OFIA.TokenCorreo
    SET bUsado = 1, dtUso = SYSUTCDATETIME(), vchAccionAplicada = 'NUEVA_VERSION'
    WHERE iIdPropuesta = @id AND bUsado = 0;

    INSERT INTO OFIA.TokenCorreo (iIdPropuesta, vchTokenHash, dtExpiracion)
    VALUES (@id, @hash, DATEADD(HOUR, 72, SYSUTCDATETIME()));

    INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
    SELECT iIdOficinaDestino, iIdAgenteAutor, @id, 'PLAN_MAESTRO',
           LEFT(CONCAT(N'Plan Maestro v', @ver, N' listo en ', vchFolio), 300)
    FROM OFIA.Propuesta WHERE iIdPropuesta = @id;
    SELECT 1;
END
ELSE SELECT 0;";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();
            await using var cmd = new SqlCommand(sql, conn, (SqlTransaction)tx) { CommandTimeout = 20 };
            cmd.Parameters.AddWithValue("@res", Recortar(resumen, 1800));
            cmd.Parameters.AddWithValue("@plan", plan ?? "");
            cmd.Parameters.AddWithValue("@ruta", Recortar(ruta, 400));
            cmd.Parameters.AddWithValue("@rutaSql", Recortar(rutaSql, 400));
            cmd.Parameters.AddWithValue("@est", estatus);
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            cmd.Parameters.AddWithValue("@hash", hash);
            cmd.Parameters.AddWithValue("@ver", Math.Max(1, numeroVersion));
            var o = await cmd.ExecuteScalarAsync();
            await tx.CommitAsync();
            return Convert.ToInt32(o) == 1 ? token : null;
        }

        public static async Task MarcarCorreoEnviadoAsync(string cs, int iIdPropuesta)
        {
            const string sql = "UPDATE OFIA.Propuesta SET dtEnvioCorreo = SYSUTCDATETIME() WHERE iIdPropuesta = @id";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task SincronizarZonasAgentesAsync(string cs, int iIdOficina)
        {
            const string sql = @"
DECLARE @hayPlaneando BIT = CASE WHEN EXISTS (
    SELECT 1 FROM OFIA.Propuesta p INNER JOIN OFIA.AgenteEstado ax ON ax.iIdAgente = p.iIdAgenteAutor
    WHERE ax.iIdOficina = @ofi AND p.vchEstatus = 'PLANEANDO'
) THEN 1 ELSE 0 END;

DECLARE @hayQa BIT = CASE WHEN EXISTS (
    SELECT 1 FROM OFIA.Propuesta p INNER JOIN OFIA.AgenteEstado ax ON ax.iIdAgente = p.iIdAgenteAutor
    WHERE ax.iIdOficina = @ofi AND p.vchEstatus = 'VALIDANDO_QA'
) THEN 1 ELSE 0 END;

UPDATE a
SET vchZonaActual = calc.zona,
    vchEstadoAnimacion = calc.anim,
    nvchPensamientoActual = CASE WHEN a.vchZonaActual <> calc.zona OR a.vchEstadoAnimacion <> calc.anim THEN calc.pens ELSE a.nvchPensamientoActual END,
    dtUltimoLatido = SYSUTCDATETIME()
FROM OFIA.AgenteEstado a
CROSS APPLY (
    SELECT
        CASE
            WHEN a.vchCodigoAgente IN ('agente-incubadora', 'agente-frontend-maui') THEN 'ZONA_INCUBADORA'
            WHEN a.vchCodigoAgente = 'agente-estratega-ia' AND @hayPlaneando = 1 THEN 'SALA_JUNTAS'
            WHEN a.vchCodigoAgente = 'agente-qa-e2e' AND @hayQa = 1 THEN 'ZONA_QA'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'PLANEANDO') THEN 'SALA_JUNTAS'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'VALIDANDO_QA') THEN 'ZONA_QA'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus IN ('APROBADO_EN_COLA','PROGRAMANDO_WORKTREE','CORRIGIENDO_ERRORES')) THEN 'CUBICULO'
            WHEN EXISTS (SELECT 1 FROM OFIA.Mensaje m WHERE m.iIdAgenteDestino = a.iIdAgente AND m.iIdPropuesta IS NOT NULL AND m.bLeido = 0 AND m.nvchTexto LIKE N'[QA1|Q|%') THEN 'OFICINA_PATRON'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus IN ('PENDIENTE_FIRMA_PATRON','ENTREGANDO_REPORTE','EN_REVISION_PATRON')) THEN 'OFICINA_PATRON'
            WHEN a.vchZonaActual LIKE 'DEPTO_%' THEN a.vchZonaActual
            ELSE 'SALA_VIDEOJUEGOS'
        END AS zona,
        CASE
            WHEN a.vchCodigoAgente IN ('agente-incubadora', 'agente-frontend-maui') THEN 'TYPING'
            WHEN a.vchCodigoAgente = 'agente-estratega-ia' AND @hayPlaneando = 1 THEN 'MEETING'
            WHEN a.vchCodigoAgente = 'agente-qa-e2e' AND @hayQa = 1 THEN 'QA_TESTING'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'PLANEANDO') THEN 'MEETING'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'VALIDANDO_QA') THEN 'QA_TESTING'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'CORRIGIENDO_ERRORES') THEN 'FIXING'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus IN ('APROBADO_EN_COLA','PROGRAMANDO_WORKTREE')) THEN 'BUILDING'
            WHEN EXISTS (SELECT 1 FROM OFIA.Mensaje m WHERE m.iIdAgenteDestino = a.iIdAgente AND m.iIdPropuesta IS NOT NULL AND m.bLeido = 0 AND m.nvchTexto LIKE N'[QA1|Q|%') THEN 'WAITING_APPROVAL'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus IN ('PENDIENTE_FIRMA_PATRON','ENTREGANDO_REPORTE','EN_REVISION_PATRON')) THEN 'WAITING_APPROVAL'
            ELSE 'PLAYING_GAMES'
        END AS anim,
        CASE
            WHEN a.vchCodigoAgente = 'agente-estratega-ia' AND @hayPlaneando = 1 THEN N'En Sala de Juntas mejorando el Plan Maestro con el equipo.'
            WHEN a.vchCodigoAgente = 'agente-qa-e2e' AND @hayQa = 1 THEN N'Ejecutando pruebas E2E y validación funcional de los cambios.'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'PLANEANDO') THEN N'En Sala de Juntas armando el Plan Maestro con Estratega IA.'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'VALIDANDO_QA') THEN N'Validando cambios junto al Inspector QA.'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'CORRIGIENDO_ERRORES') THEN N'Corrigiendo en su escritorio los hallazgos detectados.'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus IN ('APROBADO_EN_COLA','PROGRAMANDO_WORKTREE')) THEN N'Programando en su escritorio sobre un worktree aislado.'
            WHEN EXISTS (SELECT 1 FROM OFIA.Mensaje m WHERE m.iIdAgenteDestino = a.iIdAgente AND m.iIdPropuesta IS NOT NULL AND m.bLeido = 0 AND m.nvchTexto LIKE N'[QA1|Q|%') THEN N'Revisando código y BD en solo lectura para responder tu consulta sin tocar el desarrollo.'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'ENTREGANDO_REPORTE') THEN N'Entregando tarea validada por QA en oficina de Dirección.'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'EN_REVISION_PATRON') THEN N'Atento en Dirección mientras pruebas el SQL y el desarrollo antes de cerrar el caso.'
            WHEN EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdAgenteAutor = a.iIdAgente AND p.vchEstatus = 'PENDIENTE_FIRMA_PATRON') THEN N'Esperando tu firma frente al escritorio de Dirección.'
            ELSE N'Recargando energía en la Sala Recreativa mientras espera nueva misión.'
        END AS pens
) calc
WHERE a.iIdOficina = @ofi
  AND (a.vchZonaActual <> calc.zona OR a.vchEstadoAnimacion <> calc.anim);";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            await cmd.ExecuteNonQueryAsync();
        }

        public static async Task<OfiaTrabajoLocal?> ReclamarSiguienteTrabajoLocalAsync(
            string cs,
            int iIdOficina,
            IReadOnlyCollection<string>? agentesOcupados = null)
        {
            var raizWorktree = iIdOficina == 1 ? @"D:\Proyectos\.worktrees\" : @"C:\AgenteConecta\.worktrees\";
            var ocupados = (agentesOcupados ?? Array.Empty<string>())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var filtroOcupados = "";
            if (ocupados.Count > 0)
            {
                var pNames = string.Join(", ", ocupados.Select((_, idx) => $"@oc{idx}"));
                filtroOcupados = $"  AND a.vchCodigoAgente NOT IN ({pNames})\n";
            }

            var sql = $@"
IF @ofi = 1
    UPDATE OFIA.AgenteEstado SET bSoloLectura = 0 WHERE iIdOficina = 1 AND vchCodigoAgente = 'agente-geoconecta' AND bSoloLectura = 1;

DECLARE @id INT;
SELECT TOP 1 @id = p.iIdPropuesta
FROM OFIA.Propuesta p
INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
WHERE p.iIdOficinaDestino = @ofi
  AND a.iIdOficina = @ofi
  AND (a.bSoloLectura = 0 OR (@ofi = 1 AND a.vchCodigoAgente = 'agente-geoconecta'))
{filtroOcupados}  AND (
        p.vchEstatus = 'APROBADO_EN_COLA'
        OR (
            p.vchEstatus IN ('PROGRAMANDO_WORKTREE', 'CORRIGIENDO_ERRORES', 'VALIDANDO_QA')
            AND p.dtFinEjecucion IS NULL
        )
      )
ORDER BY CASE WHEN p.vchEstatus <> 'APROBADO_EN_COLA' THEN 0 ELSE 1 END, p.iIdPropuesta;

IF @id IS NOT NULL
BEGIN
    UPDATE p
    SET p.vchEstatus = 'PROGRAMANDO_WORKTREE',
        p.nvchRutaWorktree = CONCAT(@wtBase, a.vchCodigoAgente)
    FROM OFIA.Propuesta p
    INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
    WHERE p.iIdPropuesta = @id
      AND p.iIdOficinaDestino = @ofi
      AND p.vchEstatus IN ('APROBADO_EN_COLA', 'PROGRAMANDO_WORKTREE', 'CORRIGIENDO_ERRORES', 'VALIDANDO_QA');

    IF @@ROWCOUNT = 1
    BEGIN
        DECLARE @planActivo NVARCHAR(MAX) = NULL;
        DECLARE @rutaActiva NVARCHAR(400) = NULL;
        DECLARE @sqlActivo NVARCHAR(400) = NULL;
        IF OBJECT_ID(N'OFIA.PropuestaPlanVersion', N'U') IS NOT NULL
        BEGIN
            SELECT TOP 1
                @planActivo = v.nvchPlanMaestroMarkdown,
                @rutaActiva = v.nvchRutaArchivoPlan,
                @sqlActivo = v.nvchRutaScriptSql
            FROM OFIA.PropuestaPlanVersion v
            WHERE v.iIdPropuesta = @id AND v.bActivo = 1;
        END

        SELECT p.iIdPropuesta, p.vchFolio, p.nvchProyecto, p.nvchTitulo, p.nvchResumenEjecutivo,
               COALESCE(@planActivo, p.nvchPlanMaestroMarkdown),
               COALESCE(@rutaActiva, p.nvchRutaArchivoPlan),
               p.nvchNotaPatron,
               a.iIdAgente, a.vchCodigoAgente, a.nvchNombreMostrar, a.nvchRutaRepositorio, a.bSoloLectura,
               COALESCE(NULLIF(@sqlActivo, N''), p.nvchRutaScriptSqlPendiente)
        FROM OFIA.Propuesta p
        INNER JOIN OFIA.AgenteEstado a ON a.iIdAgente = p.iIdAgenteAutor
        WHERE p.iIdPropuesta = @id;
    END
END";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 20 };
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            cmd.Parameters.AddWithValue("@wtBase", raizWorktree);
            for (int idx = 0; idx < ocupados.Count; idx++)
                cmd.Parameters.AddWithValue($"@oc{idx}", ocupados[idx]);
            await using var r = await cmd.ExecuteReaderAsync();
            if (!await r.ReadAsync()) return null;
            return new OfiaTrabajoLocal
            {
                iIdPropuesta = r.GetInt32(0),
                vchFolio = r.GetString(1),
                nvchProyecto = r.GetString(2),
                nvchTitulo = r.GetString(3),
                nvchResumenEjecutivo = r.IsDBNull(4) ? "" : r.GetString(4),
                nvchPlanMaestroMarkdown = OfiaPlanVersionStore.LimpiarManifest(r.IsDBNull(5) ? "" : r.GetString(5)),
                nvchRutaArchivoPlan = r.IsDBNull(6) ? "" : r.GetString(6),
                nvchNotaPatron = r.IsDBNull(7) ? "" : r.GetString(7),
                iIdAgente = r.GetInt32(8),
                vchCodigoAgente = r.GetString(9),
                nvchNombreAgente = r.GetString(10),
                nvchRutaRepositorio = r.IsDBNull(11) ? "" : r.GetString(11),
                bSoloLectura = r.GetBoolean(12),
                nvchRutaScriptSqlPendiente = r.IsDBNull(13) ? "" : r.GetString(13)
            };
        }

        public static async Task ActualizarProgresoEjecucionAsync(
            string cs, int iIdOficina, int iIdPropuesta, int iIdAgente, string estatus,
            string rama, string worktree, string sqlPendiente, bool compilacionOk, string resumen, string mensajeEvento, bool finalizar = false)
        {
            const string sql = @"
UPDATE OFIA.Propuesta
SET vchEstatus = @est,
    vchRamaGit = CASE WHEN LEN(@rama) > 0 THEN @rama ELSE vchRamaGit END,
    nvchRutaWorktree = CASE WHEN LEN(@wt) > 0 THEN @wt ELSE nvchRutaWorktree END,
    nvchRutaScriptSqlPendiente = CASE WHEN LEN(@sqlp) > 0 THEN @sqlp ELSE nvchRutaScriptSqlPendiente END,
    bCompilacionExitosa = @ok,
    nvchResumenEjecucion = @res,
    dtFinEjecucion = CASE WHEN @fin = 1 THEN SYSUTCDATETIME() ELSE dtFinEjecucion END
WHERE iIdPropuesta = @id AND iIdOficinaDestino = @ofi;

IF @msg <> N''
    INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
    VALUES (@ofi, @ag, @id, CASE WHEN @est = 'ERROR_COMPILACION' THEN 'ERROR' ELSE 'WORKTREE' END, LEFT(@msg, 300));";
            await using var conn = new SqlConnection(cs);
            await conn.OpenAsync();
            await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 15 };
            cmd.Parameters.AddWithValue("@est", Recortar(estatus, 40));
            cmd.Parameters.AddWithValue("@rama", Recortar(rama, 150));
            cmd.Parameters.AddWithValue("@wt", Recortar(worktree, 400));
            cmd.Parameters.AddWithValue("@sqlp", Recortar(sqlPendiente, 400));
            cmd.Parameters.AddWithValue("@ok", compilacionOk);
            cmd.Parameters.AddWithValue("@res", resumen ?? "");
            cmd.Parameters.AddWithValue("@fin", finalizar ? 1 : 0);
            cmd.Parameters.AddWithValue("@id", iIdPropuesta);
            cmd.Parameters.AddWithValue("@ofi", iIdOficina);
            cmd.Parameters.AddWithValue("@ag", iIdAgente);
            cmd.Parameters.AddWithValue("@msg", Recortar(mensajeEvento, 300));
            await cmd.ExecuteNonQueryAsync();
        }

        public static string Sha(string texto)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(texto));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private static string Recortar(string? texto, int max)
        {
            texto ??= "";
            return texto.Length <= max ? texto : texto[..max];
        }

        private static DateTime Utc(SqlDataReader r, int i) => DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc);

        private static DateTime? UtcN(SqlDataReader r, int i) => r.IsDBNull(i) ? null : Utc(r, i);
    }

    internal sealed class OfiaOrdenCruda
    {
        public int iIdPropuesta { get; set; }
        public string vchFolio { get; set; } = "";
        public string nvchTitulo { get; set; } = "";
        public string nvchIdea { get; set; } = "";
        public string nvchPlan { get; set; } = "";
        public int iIdOficinaDestino { get; set; }
        public string vchCodigoAgente { get; set; } = "";
        public string nvchNombreAgente { get; set; } = "";
        public string nvchProyecto { get; set; } = "";
        public string nvchRutaRepositorio { get; set; } = "";
        public string vchEsquema { get; set; } = "";
        public string nvchNotaPatron { get; set; } = "";
    }

    internal sealed class OfiaTrabajoLocal
    {
        public int iIdPropuesta { get; set; }
        public string vchFolio { get; set; } = "";
        public string nvchProyecto { get; set; } = "";
        public string nvchTitulo { get; set; } = "";
        public string nvchResumenEjecutivo { get; set; } = "";
        public string nvchPlanMaestroMarkdown { get; set; } = "";
        public string nvchRutaArchivoPlan { get; set; } = "";
        public string nvchNotaPatron { get; set; } = "";
        public int iIdAgente { get; set; }
        public string vchCodigoAgente { get; set; } = "";
        public string nvchNombreAgente { get; set; } = "";
        public string nvchRutaRepositorio { get; set; } = "";
        public bool bSoloLectura { get; set; }
        public string nvchRutaScriptSqlPendiente { get; set; } = "";
    }

    internal sealed class OfiaCarga
    {
        public List<OfiaOficina> Oficinas { get; } = new();
        public List<OfiaOficinaCorreo> Correos { get; } = new();
        public List<OfiaAgenteEstado> Agentes { get; } = new();
        public List<OfiaPropuesta> Propuestas { get; } = new();
        public List<OfiaEventoBitacora> Eventos { get; } = new();
    }
}
