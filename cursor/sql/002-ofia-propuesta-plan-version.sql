-- =========================================================================================
-- PROYECTO: Conecta Software Oficina (OficinaIA) — Esquema [OFIA]
-- ARCHIVO: 002-ofia-propuesta-plan-version.sql
-- PROPÓSITO: Versionado e iteración de Planes Maestros (v1 -> v2 -> v3), deshabilitando
--            automáticamente versiones anteriores (bActivo = 0) y garantizando una única
--            versión activa (bActivo = 1) para ejecución en Oficina 1 (Alan) y Oficina 2 (Magdaleno).
-- =========================================================================================

SET NOCOUNT ON;
GO

IF OBJECT_ID(N'OFIA.PropuestaPlanVersion', N'U') IS NULL
BEGIN
    CREATE TABLE OFIA.PropuestaPlanVersion (
        iIdVersion              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_OFIA_PropuestaPlanVersion PRIMARY KEY,
        iIdPropuesta            INT NOT NULL,
        iNumeroVersion          INT NOT NULL,
        iVersionBase            INT NULL,
        bActivo                 BIT NOT NULL CONSTRAINT DF_OFIA_PPV_bActivo DEFAULT (0),
        vchEstatusVersion       VARCHAR(25) NOT NULL CONSTRAINT DF_OFIA_PPV_Estatus DEFAULT ('LISTA'),
        vchOrigen               VARCHAR(30) NOT NULL CONSTRAINT DF_OFIA_PPV_Origen DEFAULT ('ITERACION_PATRON'),
        iIdOficinaSolicitante   INT NOT NULL CONSTRAINT DF_OFIA_PPV_Oficina DEFAULT (1),
        nvchAutorSolicitud      NVARCHAR(120) NOT NULL CONSTRAINT DF_OFIA_PPV_Autor DEFAULT (N'Dirección'),
        nvchInstruccionCambio   NVARCHAR(MAX) NOT NULL CONSTRAINT DF_OFIA_PPV_Instr DEFAULT (N''),
        nvchResumenCambios      NVARCHAR(2000) NOT NULL CONSTRAINT DF_OFIA_PPV_ResCambios DEFAULT (N''),
        nvchResumenEjecutivo    NVARCHAR(2000) NOT NULL CONSTRAINT DF_OFIA_PPV_ResEjec DEFAULT (N''),
        nvchPlanMaestroMarkdown NVARCHAR(MAX) NOT NULL CONSTRAINT DF_OFIA_PPV_Plan DEFAULT (N''),
        nvchRutaArchivoPlan     NVARCHAR(400) NOT NULL CONSTRAINT DF_OFIA_PPV_RutaPlan DEFAULT (N''),
        nvchRutaScriptSql       NVARCHAR(400) NOT NULL CONSTRAINT DF_OFIA_PPV_RutaSql DEFAULT (N''),
        vchMotorIa              VARCHAR(80) NOT NULL CONSTRAINT DF_OFIA_PPV_Motor DEFAULT (''),
        dtCreacion              DATETIME2(3) NOT NULL CONSTRAINT DF_OFIA_PPV_dtCreacion DEFAULT (SYSUTCDATETIME()),
        dtActivacion            DATETIME2(3) NULL,
        CONSTRAINT FK_OFIA_PropuestaPlanVersion_Propuesta
            FOREIGN KEY (iIdPropuesta) REFERENCES OFIA.Propuesta(iIdPropuesta),
        CONSTRAINT UQ_OFIA_PropuestaPlanVersion_Numero
            UNIQUE (iIdPropuesta, iNumeroVersion)
    );
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UX_OFIA_PropuestaPlanVersion_UnicaActiva'
      AND object_id = OBJECT_ID(N'OFIA.PropuestaPlanVersion')
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX UX_OFIA_PropuestaPlanVersion_UnicaActiva
        ON OFIA.PropuestaPlanVersion(iIdPropuesta)
        WHERE bActivo = 1;
END
GO

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'IX_OFIA_PropuestaPlanVersion_Consulta'
      AND object_id = OBJECT_ID(N'OFIA.PropuestaPlanVersion')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_OFIA_PropuestaPlanVersion_Consulta
        ON OFIA.PropuestaPlanVersion(iIdPropuesta, iNumeroVersion DESC)
        INCLUDE (bActivo, vchEstatusVersion, vchOrigen, nvchResumenCambios, nvchRutaArchivoPlan, nvchRutaScriptSql, vchMotorIa, dtCreacion);
END
GO

INSERT INTO OFIA.PropuestaPlanVersion (
    iIdPropuesta, iNumeroVersion, iVersionBase, bActivo, vchEstatusVersion, vchOrigen,
    iIdOficinaSolicitante, nvchAutorSolicitud, nvchInstruccionCambio, nvchResumenCambios,
    nvchResumenEjecutivo, nvchPlanMaestroMarkdown, nvchRutaArchivoPlan, nvchRutaScriptSql,
    vchMotorIa, dtCreacion, dtActivacion
)
SELECT
    p.iIdPropuesta, 1, NULL, 1, 'LISTA', 'INICIAL',
    p.iIdOficinaDestino,
    CASE WHEN p.iIdOficinaDestino = 2 THEN N'Magdaleno' ELSE N'Alan' END,
    N'Generación inicial del Plan Maestro.',
    N'Versión base inicial v1.',
    LEFT(ISNULL(p.nvchResumenEjecutivo, N''), 2000),
    ISNULL(p.nvchPlanMaestroMarkdown, N''),
    LEFT(ISNULL(p.nvchRutaArchivoPlan, N''), 400),
    LEFT(ISNULL(p.nvchRutaScriptSqlPendiente, N''), 400),
    CASE WHEN p.iIdOficinaDestino = 2 THEN 'Cursor CLI' ELSE 'Antigravity CLI' END,
    p.dtCreacion, p.dtCreacion
FROM OFIA.Propuesta p
WHERE LEN(ISNULL(p.nvchPlanMaestroMarkdown, N'')) > 0
  AND p.nvchPlanMaestroMarkdown NOT LIKE N'modalidad:%'
  AND NOT EXISTS (
      SELECT 1 FROM OFIA.PropuestaPlanVersion v WHERE v.iIdPropuesta = p.iIdPropuesta
  );
GO

CREATE OR ALTER PROCEDURE OFIA.spGetPropuestaPlanVersiones
    @iIdPropuesta INT
AS
BEGIN
    SET NOCOUNT ON;
    SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

    SELECT
        CAST(1 AS BIT) AS bResult,
        N'OK' AS vchMessage,
        v.iIdVersion, v.iIdPropuesta, v.iNumeroVersion, v.iVersionBase, v.bActivo,
        v.vchEstatusVersion, v.vchOrigen, v.iIdOficinaSolicitante, v.nvchAutorSolicitud,
        v.nvchInstruccionCambio, v.nvchResumenCambios, v.nvchResumenEjecutivo,
        v.nvchPlanMaestroMarkdown, v.nvchRutaArchivoPlan, v.nvchRutaScriptSql,
        v.vchMotorIa, v.dtCreacion, v.dtActivacion
    FROM OFIA.PropuestaPlanVersion v
    WHERE v.iIdPropuesta = @iIdPropuesta
    ORDER BY v.iNumeroVersion DESC;
END
GO

CREATE OR ALTER PROCEDURE OFIA.spSaveSolicitarIteracionPlan
    @iIdPropuesta INT,
    @iIdOficinaSolicitante INT,
    @nvchAutorSolicitud NVARCHAR(120),
    @nvchInstruccionCambio NVARCHAR(MAX),
    @iVersionBase INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF NOT EXISTS (
            SELECT 1 FROM OFIA.Propuesta
            WHERE iIdPropuesta = @iIdPropuesta
              AND vchEstatus IN ('PENDIENTE_FIRMA_PATRON', 'POSPUESTO', 'RECHAZADO', 'ERROR_COMPILACION')
        )
        BEGIN
            ROLLBACK TRANSACTION;
            SELECT CAST(0 AS BIT) AS bResult, N'La solicitud ya está en planeación o en ejecución.' AS vchMessage, 0 AS iNumeroVersionDestino;
            RETURN;
        END

        IF NOT EXISTS (SELECT 1 FROM OFIA.PropuestaPlanVersion WHERE iIdPropuesta = @iIdPropuesta)
        BEGIN
            INSERT INTO OFIA.PropuestaPlanVersion (
                iIdPropuesta, iNumeroVersion, iVersionBase, bActivo, vchEstatusVersion, vchOrigen,
                iIdOficinaSolicitante, nvchAutorSolicitud, nvchInstruccionCambio, nvchResumenCambios,
                nvchResumenEjecutivo, nvchPlanMaestroMarkdown, nvchRutaArchivoPlan, nvchRutaScriptSql,
                vchMotorIa, dtCreacion, dtActivacion
            )
            SELECT
                p.iIdPropuesta, 1, NULL, 1, 'LISTA', 'INICIAL',
                p.iIdOficinaDestino, ISNULL(@nvchAutorSolicitud, N'Dirección'),
                N'Generación inicial del Plan Maestro.', N'Versión base inicial v1.',
                LEFT(ISNULL(p.nvchResumenEjecutivo, N''), 2000),
                ISNULL(p.nvchPlanMaestroMarkdown, N''),
                LEFT(ISNULL(p.nvchRutaArchivoPlan, N''), 400),
                LEFT(ISNULL(p.nvchRutaScriptSqlPendiente, N''), 400),
                'Motor Inicial', p.dtCreacion, p.dtCreacion
            FROM OFIA.Propuesta p
            WHERE p.iIdPropuesta = @iIdPropuesta;
        END

        DECLARE @baseReal INT = ISNULL(
            @iVersionBase,
            ISNULL((SELECT TOP 1 iNumeroVersion FROM OFIA.PropuestaPlanVersion WHERE iIdPropuesta = @iIdPropuesta AND bActivo = 1), 1)
        );

        DELETE FROM OFIA.PropuestaPlanVersion
        WHERE iIdPropuesta = @iIdPropuesta AND vchEstatusVersion IN ('GENERANDO', 'ERROR') AND bActivo = 0;

        DECLARE @nextVer INT = ISNULL((SELECT MAX(iNumeroVersion) FROM OFIA.PropuestaPlanVersion WHERE iIdPropuesta = @iIdPropuesta), 1) + 1;

        INSERT INTO OFIA.PropuestaPlanVersion (
            iIdPropuesta, iNumeroVersion, iVersionBase, bActivo, vchEstatusVersion, vchOrigen,
            iIdOficinaSolicitante, nvchAutorSolicitud, nvchInstruccionCambio
        )
        VALUES (
            @iIdPropuesta, @nextVer, @baseReal, 0, 'GENERANDO', 'ITERACION_PATRON',
            @iIdOficinaSolicitante, ISNULL(@nvchAutorSolicitud, N'Dirección'), ISNULL(@nvchInstruccionCambio, N'')
        );

        UPDATE OFIA.Propuesta
        SET vchEstatus = 'PLANEANDO',
            dtDecisionPatron = SYSUTCDATETIME()
        WHERE iIdPropuesta = @iIdPropuesta;

        INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
        SELECT p.iIdOficinaDestino, p.iIdAgenteAutor, p.iIdPropuesta, 'PLAN_MAESTRO',
               LEFT(CONCAT(N'Iterando ', p.vchFolio, N' hacia versión v', @nextVer, N' (base v', @baseReal, N')'), 300)
        FROM OFIA.Propuesta p
        WHERE p.iIdPropuesta = @iIdPropuesta;

        COMMIT TRANSACTION;
        SELECT CAST(1 AS BIT) AS bResult, CONCAT(N'Generando versión v', @nextVer, N' del Plan Maestro.') AS vchMessage, @nextVer AS iNumeroVersionDestino;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SELECT CAST(0 AS BIT) AS bResult, ERROR_MESSAGE() AS vchMessage, 0 AS iNumeroVersionDestino;
    END CATCH
END
GO

CREATE OR ALTER PROCEDURE OFIA.spSaveActivarVersionPlan
    @iIdPropuesta INT,
    @iNumeroVersion INT,
    @nvchMotivo NVARCHAR(300) = N'Restauración manual de versión'
AS
BEGIN
    SET NOCOUNT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF NOT EXISTS (
            SELECT 1 FROM OFIA.PropuestaPlanVersion
            WHERE iIdPropuesta = @iIdPropuesta
              AND iNumeroVersion = @iNumeroVersion
              AND vchEstatusVersion = 'LISTA'
        )
        BEGIN
            ROLLBACK TRANSACTION;
            SELECT CAST(0 AS BIT) AS bResult, N'La versión seleccionada no existe o aún no está lista.' AS vchMessage;
            RETURN;
        END

        UPDATE OFIA.PropuestaPlanVersion
        SET bActivo = 0
        WHERE iIdPropuesta = @iIdPropuesta AND bActivo = 1;

        UPDATE OFIA.PropuestaPlanVersion
        SET bActivo = 1,
            dtActivacion = SYSUTCDATETIME()
        WHERE iIdPropuesta = @iIdPropuesta AND iNumeroVersion = @iNumeroVersion;

        UPDATE p
        SET p.nvchResumenEjecutivo = v.nvchResumenEjecutivo,
            p.nvchPlanMaestroMarkdown = v.nvchPlanMaestroMarkdown,
            p.nvchRutaArchivoPlan = v.nvchRutaArchivoPlan,
            p.nvchRutaScriptSqlPendiente = CASE WHEN LEN(v.nvchRutaScriptSql) > 0 THEN v.nvchRutaScriptSql ELSE p.nvchRutaScriptSqlPendiente END
        FROM OFIA.Propuesta p
        INNER JOIN OFIA.PropuestaPlanVersion v
            ON v.iIdPropuesta = p.iIdPropuesta AND v.iNumeroVersion = @iNumeroVersion
        WHERE p.iIdPropuesta = @iIdPropuesta;

        UPDATE OFIA.TokenCorreo
        SET bUsado = 1, dtUso = SYSUTCDATETIME(), vchAccionAplicada = 'VERSION_SUPERADA'
        WHERE iIdPropuesta = @iIdPropuesta AND bUsado = 0;

        INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
        SELECT p.iIdOficinaDestino, p.iIdAgenteAutor, p.iIdPropuesta, 'PLAN_MAESTRO',
               LEFT(CONCAT(N'Versión v', @iNumeroVersion, N' activada en ', p.vchFolio, N' (versiones previas deshabilitadas).'), 300)
        FROM OFIA.Propuesta p
        WHERE p.iIdPropuesta = @iIdPropuesta;

        COMMIT TRANSACTION;
        SELECT CAST(1 AS BIT) AS bResult, CONCAT(N'Versión v', @iNumeroVersion, N' establecida como versión activa.') AS vchMessage;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
        SELECT CAST(0 AS BIT) AS bResult, ERROR_MESSAGE() AS vchMessage;
    END CATCH
END
GO
