-- Oficina de Magdaleno. Crea el esquema OFIA y copia dbo.Ofia_* sin borrarlo ni escribirle.
-- No toca CNIA, SCIA ni GCIA. No hace DROP. Se puede correr más de una vez.
-- dbo.Ofia_* queda de respaldo. Este archivo no se aplica hasta que haya cadena.

SET NOCOUNT ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'OFIA')
    EXEC(N'CREATE SCHEMA OFIA');
GO

IF OBJECT_ID(N'OFIA.Oficina', N'U') IS NULL
BEGIN
    CREATE TABLE OFIA.Oficina (
        iIdOficina              INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        nvchNombre              NVARCHAR(150) NOT NULL,
        nvchDueno               NVARCHAR(150) NOT NULL,
        nvchHost                NVARCHAR(150) NOT NULL CONSTRAINT DF_Ofia_Oficina_Host DEFAULT (N''),
        nvchRaizProyectos       NVARCHAR(400) NOT NULL,
        vchRuntime              VARCHAR(20)   NOT NULL,
        vchBridgeSharedKeyHash  VARCHAR(128)  NULL,
        nvchAvatarPatron        VARCHAR(40)   NOT NULL,
        dtUltimoLatido          DATETIME2     NULL,
        nvchUrlPublica          NVARCHAR(300) NOT NULL CONSTRAINT DF_Ofia_Oficina_Url DEFAULT (N'http://localhost:5280'),
        nvchUltimoError         NVARCHAR(400) NULL
    );
END
GO

IF OBJECT_ID(N'OFIA.OficinaCorreo', N'U') IS NULL
BEGIN
    CREATE TABLE OFIA.OficinaCorreo (
        iIdOficinaCorreo         INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        iIdOficina               INT NOT NULL REFERENCES OFIA.Oficina(iIdOficina),
        nvchEmail                NVARCHAR(250) NOT NULL,
        bRecibePropuestas        BIT NOT NULL CONSTRAINT DF_Ofia_Correo_Prop DEFAULT (1),
        bRecibeDeLaOtraOficina   BIT NOT NULL CONSTRAINT DF_Ofia_Correo_Otra DEFAULT (0)
    );
    CREATE INDEX IX_Ofia_Correo_Oficina ON OFIA.OficinaCorreo(iIdOficina);
END
GO

IF OBJECT_ID(N'OFIA.AgenteEstado', N'U') IS NULL
BEGIN
    CREATE TABLE OFIA.AgenteEstado (
        iIdAgente                 INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        iIdOficina                INT           NOT NULL REFERENCES OFIA.Oficina(iIdOficina),
        vchCodigoAgente           VARCHAR(60)   NOT NULL,
        nvchNombreMostrar         NVARCHAR(100) NOT NULL,
        nvchRolCorto              NVARCHAR(120) NOT NULL,
        vchColorAvatar            VARCHAR(20)   NOT NULL CONSTRAINT DF_Ofia_Ag_Color DEFAULT ('#3B82F6'),
        nvchProyectoObjetivo      NVARCHAR(100) NOT NULL,
        nvchRutaRepositorio       NVARCHAR(400) NOT NULL,
        vchEsquemaObjetivo        VARCHAR(20)   NULL,
        bSoloLectura              BIT           NOT NULL CONSTRAINT DF_Ofia_Ag_RO DEFAULT (0),
        vchZonaActual             VARCHAR(40)   NOT NULL CONSTRAINT DF_Ofia_Ag_Zona DEFAULT ('CUBICULO'),
        iCubiculoX                INT           NOT NULL CONSTRAINT DF_Ofia_Ag_CX DEFAULT (180),
        iCubiculoY                INT           NOT NULL CONSTRAINT DF_Ofia_Ag_CY DEFAULT (180),
        iPosX                     INT           NOT NULL CONSTRAINT DF_Ofia_Ag_PX DEFAULT (180),
        iPosY                     INT           NOT NULL CONSTRAINT DF_Ofia_Ag_PY DEFAULT (180),
        vchEstadoAnimacion        VARCHAR(40)   NOT NULL CONSTRAINT DF_Ofia_Ag_Anim DEFAULT ('TYPING'),
        nvchPensamientoActual     NVARCHAR(500) NOT NULL CONSTRAINT DF_Ofia_Ag_Pens DEFAULT (N''),
        bAutonomoActivo           BIT           NOT NULL CONSTRAINT DF_Ofia_Ag_Auto DEFAULT (1),
        iMinutosIntervaloPatrulla INT           NOT NULL CONSTRAINT DF_Ofia_Ag_Min DEFAULT (30),
        iPresupuestoTokensDiario  INT           NOT NULL CONSTRAINT DF_Ofia_Ag_Pres DEFAULT (150000),
        iTokensConsumidosHoy      INT           NOT NULL CONSTRAINT DF_Ofia_Ag_Tok DEFAULT (0),
        iMotivacion               INT           NOT NULL CONSTRAINT DF_Ofia_Ag_Mot DEFAULT (95),
        vchUltimoCommitEscaneado  VARCHAR(64)   NULL,
        dtUltimaPatrulla          DATETIME2     NULL,
        dtUltimoLatido            DATETIME2     NOT NULL CONSTRAINT DF_Ofia_Ag_Lat DEFAULT (SYSUTCDATETIME()),
        CONSTRAINT UQ_Ofia_Agente_Oficina UNIQUE (iIdOficina, vchCodigoAgente)
    );
    CREATE INDEX IX_Ofia_Agente_Oficina_Latido ON OFIA.AgenteEstado(iIdOficina, dtUltimoLatido DESC);
END
GO

IF OBJECT_ID(N'OFIA.Propuesta', N'U') IS NULL
BEGIN
    CREATE TABLE OFIA.Propuesta (
        iIdPropuesta               INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        vchFolio                   VARCHAR(30)    NOT NULL CONSTRAINT UQ_Ofia_Folio UNIQUE,
        iIdAgenteAutor             INT            NOT NULL REFERENCES OFIA.AgenteEstado(iIdAgente),
        iIdOficinaDestino          INT            NOT NULL REFERENCES OFIA.Oficina(iIdOficina),
        bValidadoPorEstratega      BIT            NOT NULL CONSTRAINT DF_Ofia_Prop_Val DEFAULT (1),
        nvchProyecto               NVARCHAR(100)  NOT NULL,
        vchCategoria               VARCHAR(40)    NOT NULL,
        vchSeveridad               VARCHAR(20)    NOT NULL,
        nvchTitulo                 NVARCHAR(250)  NOT NULL,
        nvchResumenEjecutivo       NVARCHAR(2000) NOT NULL,
        nvchPlanMaestroMarkdown    NVARCHAR(MAX)  NOT NULL,
        nvchRutaArchivoPlan        NVARCHAR(400)  NOT NULL CONSTRAINT DF_Ofia_Prop_Ruta DEFAULT (N''),
        vchHuellaDeduplicacion     VARCHAR(64)    NOT NULL,
        vchEstatus                 VARCHAR(40)    NOT NULL CONSTRAINT DF_Ofia_Prop_Est DEFAULT ('PENDIENTE_FIRMA_PATRON'),
        nvchNotaPatron             NVARCHAR(1000) NULL,
        vchRamaGit                 VARCHAR(150)   NULL,
        nvchRutaWorktree           NVARCHAR(400)  NULL,
        nvchRutaScriptSqlPendiente NVARCHAR(400)  NULL,
        bCompilacionExitosa        BIT            NULL,
        nvchResumenEjecucion       NVARCHAR(MAX)  NULL,
        dtCreacion                 DATETIME2      NOT NULL CONSTRAINT DF_Ofia_Prop_Cre DEFAULT (SYSDATETIME()),
        dtEnvioCorreo              DATETIME2      NULL,
        dtDecisionPatron           DATETIME2      NULL,
        dtFinEjecucion             DATETIME2      NULL
    );
    CREATE INDEX IX_Ofia_Propuesta_Destino_Estatus ON OFIA.Propuesta(iIdOficinaDestino, vchEstatus, dtCreacion DESC);
END
GO

IF OBJECT_ID(N'OFIA.TokenCorreo', N'U') IS NULL
BEGIN
    CREATE TABLE OFIA.TokenCorreo (
        iIdToken          INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        iIdPropuesta      INT          NOT NULL REFERENCES OFIA.Propuesta(iIdPropuesta),
        vchTokenHash      VARCHAR(64)  NOT NULL CONSTRAINT UQ_Ofia_Token UNIQUE,
        dtExpiracion      DATETIME2    NOT NULL,
        bUsado            BIT          NOT NULL CONSTRAINT DF_Ofia_Tok_Usado DEFAULT (0),
        dtUso             DATETIME2    NULL,
        vchAccionAplicada VARCHAR(30)  NULL
    );
END
GO

IF OBJECT_ID(N'OFIA.BitacoraEvento', N'U') IS NULL
BEGIN
    CREATE TABLE OFIA.BitacoraEvento (
        iIdEvento          BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        iIdOficina         INT           NOT NULL REFERENCES OFIA.Oficina(iIdOficina),
        iIdAgente          INT           NOT NULL REFERENCES OFIA.AgenteEstado(iIdAgente),
        iIdPropuesta       INT           NULL REFERENCES OFIA.Propuesta(iIdPropuesta),
        vchTipoEvento      VARCHAR(40)   NOT NULL,
        nvchMensajeCorto   NVARCHAR(300) NOT NULL,
        nvchDetalleTecnico NVARCHAR(MAX) NULL,
        dtFecha            DATETIME2     NOT NULL CONSTRAINT DF_Ofia_Bit_Fecha DEFAULT (SYSDATETIME())
    );
    CREATE INDEX IX_Ofia_Bitacora_Fecha ON OFIA.BitacoraEvento(dtFecha DESC) INCLUDE (iIdOficina, vchTipoEvento, nvchMensajeCorto);
END
GO

IF OBJECT_ID(N'OFIA.Mensaje', N'U') IS NULL
BEGIN
    CREATE TABLE OFIA.Mensaje (
        iIdMensaje         INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        iIdOficinaOrigen   INT           NOT NULL REFERENCES OFIA.Oficina(iIdOficina),
        iIdAgenteOrigen    INT           NOT NULL REFERENCES OFIA.AgenteEstado(iIdAgente),
        iIdOficinaDestino  INT           NOT NULL REFERENCES OFIA.Oficina(iIdOficina),
        iIdAgenteDestino   INT           NULL REFERENCES OFIA.AgenteEstado(iIdAgente),
        iIdPropuesta       INT           NULL REFERENCES OFIA.Propuesta(iIdPropuesta),
        nvchTexto          NVARCHAR(1000) NOT NULL,
        dtFecha            DATETIME2     NOT NULL CONSTRAINT DF_Ofia_Msg_Fecha DEFAULT (SYSDATETIME()),
        bLeido             BIT           NOT NULL CONSTRAINT DF_Ofia_Msg_Leido DEFAULT (0)
    );
    CREATE INDEX IX_Ofia_Mensaje_NoLeido ON OFIA.Mensaje(iIdOficinaDestino, bLeido, dtFecha DESC);
END
GO

CREATE OR ALTER PROCEDURE OFIA.spSaveOfiaLatidoOficina
    @iIdOficina INT,
    @nvchHost NVARCHAR(150),
    @nvchAgentesJson NVARCHAR(MAX) = N'[]'
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE OFIA.Oficina
    SET dtUltimoLatido = SYSDATETIME(),
        nvchHost = ISNULL(NULLIF(@nvchHost, N''), nvchHost)
    WHERE iIdOficina = @iIdOficina;

    UPDATE a
    SET a.vchZonaActual = ISNULL(j.zona, a.vchZonaActual),
        a.vchEstadoAnimacion = ISNULL(j.anim, a.vchEstadoAnimacion),
        a.nvchPensamientoActual = ISNULL(j.pensamiento, a.nvchPensamientoActual),
        a.iMotivacion = ISNULL(j.motivacion, a.iMotivacion),
        a.dtUltimoLatido = SYSDATETIME()
    FROM OFIA.AgenteEstado a
    INNER JOIN OPENJSON(@nvchAgentesJson)
        WITH (
            codigo VARCHAR(60) '$.codigo',
            zona VARCHAR(40) '$.zona',
            anim VARCHAR(40) '$.anim',
            pensamiento NVARCHAR(500) '$.pensamiento',
            motivacion INT '$.motivacion'
        ) j ON j.codigo = a.vchCodigoAgente
    WHERE a.iIdOficina = @iIdOficina;

    SELECT CAST(1 AS BIT) AS bResult, N'Latido de oficina registrado.' AS vchMessage;
END
GO

CREATE OR ALTER PROCEDURE OFIA.spSaveOfiaPropuesta
    @iIdOficinaDestino INT,
    @vchCodigoAgente VARCHAR(60),
    @nvchProyecto NVARCHAR(100),
    @vchCategoria VARCHAR(40),
    @vchSeveridad VARCHAR(20),
    @nvchTitulo NVARCHAR(250),
    @nvchResumen NVARCHAR(2000),
    @nvchPlan NVARCHAR(MAX),
    @vchHuella VARCHAR(64),
    @vchTokenHash VARCHAR(64) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @iIdAgente INT = (
        SELECT TOP 1 iIdAgente FROM OFIA.AgenteEstado
        WHERE iIdOficina = @iIdOficinaDestino AND vchCodigoAgente = @vchCodigoAgente);
    IF @iIdAgente IS NULL
    BEGIN
        SELECT CAST(0 AS BIT) AS bResult, N'Ese agente no es de esta oficina.' AS vchMessage, 0 AS iIdPropuesta, '' AS vchFolio;
        RETURN;
    END

    DECLARE @iNext INT = ISNULL((SELECT MAX(iIdPropuesta) FROM OFIA.Propuesta), 0) + 1;
    DECLARE @folio VARCHAR(30) = CONCAT('OFIA-', FORMAT(SYSDATETIME(), 'yyyyMMdd'), '-', RIGHT('0000' + CAST(@iNext AS VARCHAR(10)), 4));

    INSERT INTO OFIA.Propuesta (
        vchFolio, iIdAgenteAutor, iIdOficinaDestino, nvchProyecto, vchCategoria, vchSeveridad,
        nvchTitulo, nvchResumenEjecutivo, nvchPlanMaestroMarkdown, vchHuellaDeduplicacion, vchEstatus, dtEnvioCorreo)
    VALUES (
        @folio, @iIdAgente, @iIdOficinaDestino, @nvchProyecto, @vchCategoria, @vchSeveridad,
        @nvchTitulo, @nvchResumen, @nvchPlan, @vchHuella, 'PENDIENTE_FIRMA_PATRON', NULL);

    DECLARE @id INT = SCOPE_IDENTITY();
    IF @vchTokenHash IS NOT NULL AND LEN(@vchTokenHash) > 0
        INSERT INTO OFIA.TokenCorreo (iIdPropuesta, vchTokenHash, dtExpiracion)
        VALUES (@id, @vchTokenHash, DATEADD(HOUR, 72, SYSDATETIME()));

    INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
    VALUES (@iIdOficinaDestino, @iIdAgente, @id, 'PROPUESTA', LEFT(CONCAT(N'Propuesta ', @folio, N': ', @nvchTitulo), 300));

    SELECT CAST(1 AS BIT) AS bResult, N'Propuesta creada.' AS vchMessage, @id AS iIdPropuesta, @folio AS vchFolio;
END
GO

CREATE OR ALTER PROCEDURE OFIA.spSaveOfiaResultadoEjecucion
    @iIdOficina INT,
    @iIdPropuesta INT,
    @vchEstatus VARCHAR(40),
    @vchRamaGit VARCHAR(150) = '',
    @nvchRutaWorktree NVARCHAR(400) = N'',
    @nvchRutaScriptSqlPendiente NVARCHAR(400) = N'',
    @bCompilacionExitosa BIT = 0,
    @nvchResumenEjecucion NVARCHAR(MAX) = N''
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE OFIA.Propuesta
    SET vchEstatus = @vchEstatus,
        vchRamaGit = CASE WHEN LEN(ISNULL(@vchRamaGit,'')) > 0 THEN @vchRamaGit ELSE vchRamaGit END,
        nvchRutaWorktree = CASE WHEN LEN(ISNULL(@nvchRutaWorktree,N'')) > 0 THEN @nvchRutaWorktree ELSE nvchRutaWorktree END,
        nvchRutaScriptSqlPendiente = CASE WHEN LEN(ISNULL(@nvchRutaScriptSqlPendiente,N'')) > 0 THEN @nvchRutaScriptSqlPendiente ELSE nvchRutaScriptSqlPendiente END,
        bCompilacionExitosa = @bCompilacionExitosa,
        nvchResumenEjecucion = @nvchResumenEjecucion,
        dtFinEjecucion = CASE WHEN @vchEstatus IN ('COMPILADO_LISTO', 'ERROR_COMPILACION') THEN SYSDATETIME() ELSE dtFinEjecucion END
    WHERE iIdPropuesta = @iIdPropuesta AND iIdOficinaDestino = @iIdOficina;

    DECLARE @tipo VARCHAR(40) = CASE WHEN @vchEstatus = 'ERROR_COMPILACION' THEN 'ERROR' ELSE 'WORKTREE' END;
    DECLARE @ag INT = (SELECT TOP 1 iIdAgenteAutor FROM OFIA.Propuesta WHERE iIdPropuesta = @iIdPropuesta);
    IF @ag IS NOT NULL AND @vchEstatus IN ('PROGRAMANDO_WORKTREE', 'COMPILADO_LISTO', 'ERROR_COMPILACION')
        INSERT INTO OFIA.BitacoraEvento (iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto)
        VALUES (@iIdOficina, @ag, @iIdPropuesta, @tipo, LEFT(CONCAT(@vchEstatus, N' ', ISNULL(@nvchResumenEjecucion, N'')), 300));

    IF @vchEstatus = 'ERROR_COMPILACION'
        UPDATE OFIA.Oficina SET nvchUltimoError = LEFT(ISNULL(@nvchResumenEjecucion, N'Error de compilación'), 400) WHERE iIdOficina = @iIdOficina;

    SELECT CAST(1 AS BIT) AS bResult, N'Resultado guardado en OFIA.' AS vchMessage;
END
GO

-- Migración. No escribe en dbo.
IF NOT EXISTS (SELECT 1 FROM OFIA.Oficina WHERE iIdOficina = 1)
BEGIN
    SET IDENTITY_INSERT OFIA.Oficina ON;
    IF OBJECT_ID(N'dbo.Ofia_Configuracion', N'U') IS NOT NULL
       AND EXISTS (SELECT 1 FROM dbo.Ofia_Configuracion)
    BEGIN
        INSERT INTO OFIA.Oficina (iIdOficina, nvchNombre, nvchDueno, nvchHost, nvchRaizProyectos, vchRuntime, vchBridgeSharedKeyHash, nvchAvatarPatron, dtUltimoLatido, nvchUrlPublica)
        SELECT TOP 1 1, N'Oficina de Alan', nvchNombrePatron, ISNULL(nvchHostBridge, N''), N'D:\Proyectos', N'antigravity', vchBridgeSharedKeyHash, N'PATRON_ALAN', dtUltimaConexionBridge, N'http://localhost:5280'
        FROM dbo.Ofia_Configuracion
        ORDER BY iIdConfiguracion;
    END
    ELSE
    BEGIN
        INSERT INTO OFIA.Oficina (iIdOficina, nvchNombre, nvchDueno, nvchHost, nvchRaizProyectos, vchRuntime, nvchAvatarPatron, nvchUrlPublica)
        VALUES (1, N'Oficina de Alan', N'Alan', N'', N'D:\Proyectos', N'antigravity', N'PATRON_ALAN', N'http://localhost:5280');
    END
    SET IDENTITY_INSERT OFIA.Oficina OFF;

    IF OBJECT_ID(N'dbo.Ofia_Configuracion', N'U') IS NOT NULL
        INSERT INTO OFIA.OficinaCorreo (iIdOficina, nvchEmail, bRecibePropuestas, bRecibeDeLaOtraOficina)
        SELECT 1, nvchEmailPatron, 1, 0
        FROM dbo.Ofia_Configuracion
        WHERE LEN(LTRIM(RTRIM(nvchEmailPatron))) > 0;
END
GO

IF NOT EXISTS (SELECT 1 FROM OFIA.Oficina WHERE iIdOficina = 2)
BEGIN
    SET IDENTITY_INSERT OFIA.Oficina ON;
    INSERT INTO OFIA.Oficina (iIdOficina, nvchNombre, nvchDueno, nvchHost, nvchRaizProyectos, vchRuntime, vchBridgeSharedKeyHash, nvchAvatarPatron, nvchUrlPublica)
    VALUES (2, N'Oficina de Magdaleno', N'Magdaleno', N'', N'C:\AgenteConecta', N'cursor', N'6e7c5988c9b3f404db2866eb75d752431054a760730a5a7a59c09b0068bf2c8b', N'PATRON_MAGDALENO', N'http://localhost:5280');
    SET IDENTITY_INSERT OFIA.Oficina OFF;
END
GO

IF OBJECT_ID(N'dbo.Ofia_AgenteEstado', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM OFIA.AgenteEstado WHERE iIdOficina = 1)
BEGIN
    SET IDENTITY_INSERT OFIA.AgenteEstado ON;
    IF COL_LENGTH(N'dbo.Ofia_AgenteEstado', N'iMotivacion') IS NULL
        INSERT INTO OFIA.AgenteEstado (
            iIdAgente, iIdOficina, vchCodigoAgente, nvchNombreMostrar, nvchRolCorto, vchColorAvatar,
            nvchProyectoObjetivo, nvchRutaRepositorio, vchEsquemaObjetivo, bSoloLectura, vchZonaActual,
            iCubiculoX, iCubiculoY, iPosX, iPosY, vchEstadoAnimacion, nvchPensamientoActual, bAutonomoActivo,
            iMinutosIntervaloPatrulla, iPresupuestoTokensDiario, iTokensConsumidosHoy, iMotivacion,
            vchUltimoCommitEscaneado, dtUltimaPatrulla, dtUltimoLatido)
        SELECT iIdAgente, 1, vchCodigoAgente, nvchNombreMostrar, nvchRolCorto, vchColorAvatar,
            nvchProyectoObjetivo, nvchRutaRepositorio, vchEsquemaObjetivo,
            CASE WHEN vchCodigoAgente = 'agente-geoconecta' THEN 1 ELSE 0 END,
            vchZonaActual, iCubiculoX, iCubiculoY, iPosX, iPosY, vchEstadoAnimacion, nvchPensamientoActual, bAutonomoActivo,
            iMinutosIntervaloPatrulla, iPresupuestoTokensDiario, iTokensConsumidosHoy, 95,
            vchUltimoCommitEscaneado, dtUltimaPatrulla, dtUltimoLatido
        FROM dbo.Ofia_AgenteEstado;
    ELSE
        EXEC(N'
        INSERT INTO OFIA.AgenteEstado (
            iIdAgente, iIdOficina, vchCodigoAgente, nvchNombreMostrar, nvchRolCorto, vchColorAvatar,
            nvchProyectoObjetivo, nvchRutaRepositorio, vchEsquemaObjetivo, bSoloLectura, vchZonaActual,
            iCubiculoX, iCubiculoY, iPosX, iPosY, vchEstadoAnimacion, nvchPensamientoActual, bAutonomoActivo,
            iMinutosIntervaloPatrulla, iPresupuestoTokensDiario, iTokensConsumidosHoy, iMotivacion,
            vchUltimoCommitEscaneado, dtUltimaPatrulla, dtUltimoLatido)
        SELECT iIdAgente, 1, vchCodigoAgente, nvchNombreMostrar, nvchRolCorto, vchColorAvatar,
            nvchProyectoObjetivo, nvchRutaRepositorio, vchEsquemaObjetivo,
            CASE WHEN vchCodigoAgente = ''agente-geoconecta'' THEN 1 ELSE 0 END,
            vchZonaActual, iCubiculoX, iCubiculoY, iPosX, iPosY, vchEstadoAnimacion, nvchPensamientoActual, bAutonomoActivo,
            iMinutosIntervaloPatrulla, iPresupuestoTokensDiario, iTokensConsumidosHoy, iMotivacion,
            vchUltimoCommitEscaneado, dtUltimaPatrulla, dtUltimoLatido
        FROM dbo.Ofia_AgenteEstado;');
    SET IDENTITY_INSERT OFIA.AgenteEstado OFF;
END
GO

IF NOT EXISTS (SELECT 1 FROM OFIA.AgenteEstado WHERE iIdOficina = 1)
BEGIN
    INSERT INTO OFIA.AgenteEstado (iIdOficina, vchCodigoAgente, nvchNombreMostrar, nvchRolCorto, vchColorAvatar, nvchProyectoObjetivo, nvchRutaRepositorio, vchEsquemaObjetivo, bSoloLectura, iPosX, iPosY, iCubiculoX, iCubiculoY, nvchPensamientoActual)
    VALUES
    (1, 'agente-estratega-ia', N'Estratega IA', N'Arquitecto', '#F59E0B', N'Transversal', N'D:\Proyectos', NULL, 0, 700, 550, 700, 550, N'Oficina de Alan. Rutas conservadas.'),
    (1, 'agente-geoconecta', N'Ing. GeoConecta', N'GPS', '#10B981', N'GeoConecta', N'D:\Proyectos\GeoConecta', 'GCIA', 1, 925, 250, 925, 250, N'GeoConecta solo lectura.'),
    (1, 'agente-conectanegocios', N'Ing. Negocios', N'CNIA', '#3B82F6', N'ConectaNegocios', N'D:\Proyectos\ConectaNegocios', 'CNIA', 0, 925, 400, 925, 400, N'Ruta de Alan.'),
    (1, 'agente-conectalanding', N'Esp. Landing', N'SEO', '#EC4899', N'Repo Conecta Negocios Landing', N'D:\Proyectos\Repo Conecta Negocios Landing', NULL, 0, 925, 550, 925, 550, N'Ruta de Alan.'),
    (1, 'agente-santiagoia', N'Ing. SantiagoIA', N'SCIA', '#8B5CF6', N'SANTIAGOIA', N'D:\Proyectos\SANTIAGOIA', 'SCIA', 0, 700, 250, 700, 250, N'Santiago de la PC de Alan.'),
    (1, 'agente-qa-e2e', N'Inspector QA', N'E2E', '#EF4444', N'Test Proyecto', N'D:\Proyectos\Test Proyecto', NULL, 0, 700, 400, 700, 400, N'Ruta de Alan.');
END
GO

IF NOT EXISTS (SELECT 1 FROM OFIA.AgenteEstado WHERE iIdOficina = 2)
BEGIN
    INSERT INTO OFIA.AgenteEstado (iIdOficina, vchCodigoAgente, nvchNombreMostrar, nvchRolCorto, vchColorAvatar, nvchProyectoObjetivo, nvchRutaRepositorio, vchEsquemaObjetivo, bSoloLectura, iPosX, iPosY, iCubiculoX, iCubiculoY, nvchPensamientoActual)
    VALUES
    (2, 'agente-estratega-ia', N'Estratega IA', N'Arquitecto', '#F59E0B', N'Transversal', N'C:\AgenteConecta', NULL, 0, 400, 250, 400, 250, N'Raíz C:\AgenteConecta.'),
    (2, 'agente-geoconecta', N'Ing. GeoConecta', N'Solo lectura', '#10B981', N'GeoConecta', N'C:\ReposGithub\GeoConecta\GeoConecta', 'GCIA', 1, 175, 250, 175, 250, N'GeoConecta solo lectura. No se abre para escribir.'),
    (2, 'agente-conectanegocios', N'Ing. Negocios', N'CNIA', '#3B82F6', N'ConectaNegocios', N'C:\ReposGithub\ConectaSoftware\ConectaNegocios', 'CNIA', 0, 175, 400, 175, 400, N'Conecta\ConectaNegocios.'),
    (2, 'agente-conectalanding', N'Esp. Landing', N'Front', '#EC4899', N'ConectaNegociosFrontPage', N'C:\ReposGithub\ConectaSoftware\ConectaNegociosFrontPage', NULL, 0, 175, 550, 175, 550, N'Conecta\ConectaNegociosFrontPage.'),
    (2, 'agente-santiagoia', N'Ing. SantiagoIA', N'SCIA', '#8B5CF6', N'SantiagoConectaIA', N'C:\ReposGithub\Santiago\SantiagoConectaIA', 'SCIA', 0, 400, 400, 400, 400, N'Santiago de la PC de Magdaleno.'),
    (2, 'agente-qa-e2e', N'Inspector QA', N'E2E', '#EF4444', N'E2E', N'C:\ReposGithub\ConectaSoftware\e2e', NULL, 0, 400, 550, 400, 550, N'E2E (e2e y e2e-admin).'),
    (2, 'agente-conectacontrol', N'Ing. Control', N'Control', '#0EA5E9', N'ConectaControl', N'C:\ReposGithub\ConectaSoftware\ConectaControl', NULL, 0, 175, 680, 175, 680, N'Conecta Control.'),
    (2, 'agente-plantilla', N'Ing. Plantilla', N'TemplatePWA', '#14B8A6', N'TemplatePWA', N'C:\ReposGithub\Templates\TemplatePWA', NULL, 0, 400, 680, 400, 680, N'Metodologia\TemplatePWA.');
END
GO

IF OBJECT_ID(N'dbo.Ofia_Propuesta', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM OFIA.Propuesta)
   AND EXISTS (SELECT 1 FROM OFIA.AgenteEstado WHERE iIdOficina = 1)
BEGIN
    SET IDENTITY_INSERT OFIA.Propuesta ON;
    INSERT INTO OFIA.Propuesta (
        iIdPropuesta, vchFolio, iIdAgenteAutor, iIdOficinaDestino, bValidadoPorEstratega, nvchProyecto, vchCategoria, vchSeveridad,
        nvchTitulo, nvchResumenEjecutivo, nvchPlanMaestroMarkdown, nvchRutaArchivoPlan, vchHuellaDeduplicacion, vchEstatus,
        nvchNotaPatron, vchRamaGit, nvchRutaWorktree, nvchRutaScriptSqlPendiente, bCompilacionExitosa, nvchResumenEjecucion,
        dtCreacion, dtEnvioCorreo, dtDecisionPatron, dtFinEjecucion)
    SELECT p.iIdPropuesta, p.vchFolio, p.iIdAgenteAutor, 1, p.bValidadoPorEstratega, p.nvchProyecto, p.vchCategoria, p.vchSeveridad,
        p.nvchTitulo, p.nvchResumenEjecutivo, p.nvchPlanMaestroMarkdown, p.nvchRutaArchivoPlan, p.vchHuellaDeduplicacion, p.vchEstatus,
        p.nvchNotaPatron, p.vchRamaGit, p.nvchRutaWorktree, p.nvchRutaScriptSqlPendiente, p.bCompilacionExitosa, p.nvchResumenEjecucion,
        p.dtCreacion, p.dtEnvioCorreo, p.dtDecisionPatron, p.dtFinEjecucion
    FROM dbo.Ofia_Propuesta p
    WHERE EXISTS (SELECT 1 FROM OFIA.AgenteEstado a WHERE a.iIdAgente = p.iIdAgenteAutor);
    SET IDENTITY_INSERT OFIA.Propuesta OFF;
END
GO

IF OBJECT_ID(N'dbo.Ofia_TokenCorreo', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM OFIA.TokenCorreo)
   AND EXISTS (SELECT 1 FROM OFIA.Propuesta)
BEGIN
    SET IDENTITY_INSERT OFIA.TokenCorreo ON;
    INSERT INTO OFIA.TokenCorreo (iIdToken, iIdPropuesta, vchTokenHash, dtExpiracion, bUsado, dtUso, vchAccionAplicada)
    SELECT t.iIdToken, t.iIdPropuesta, t.vchTokenHash, t.dtExpiracion, t.bUsado, t.dtUso, t.vchAccionAplicada
    FROM dbo.Ofia_TokenCorreo t
    WHERE EXISTS (SELECT 1 FROM OFIA.Propuesta p WHERE p.iIdPropuesta = t.iIdPropuesta);
    SET IDENTITY_INSERT OFIA.TokenCorreo OFF;
END
GO

IF OBJECT_ID(N'dbo.Ofia_BitacoraEvento', N'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM OFIA.BitacoraEvento)
   AND EXISTS (SELECT 1 FROM OFIA.AgenteEstado WHERE iIdOficina = 1)
BEGIN
    SET IDENTITY_INSERT OFIA.BitacoraEvento ON;
    INSERT INTO OFIA.BitacoraEvento (iIdEvento, iIdOficina, iIdAgente, iIdPropuesta, vchTipoEvento, nvchMensajeCorto, nvchDetalleTecnico, dtFecha)
    SELECT e.iIdEvento, 1, e.iIdAgente, e.iIdPropuesta, e.vchTipoEvento, e.nvchMensajeCorto, e.nvchDetalleTecnico, e.dtFecha
    FROM dbo.Ofia_BitacoraEvento e
    WHERE EXISTS (SELECT 1 FROM OFIA.AgenteEstado a WHERE a.iIdAgente = e.iIdAgente);
    SET IDENTITY_INSERT OFIA.BitacoraEvento OFF;
END
GO

-- Correo de la oficina 2. Idempotente: no duplica si la fila ya está.
IF NOT EXISTS (SELECT 1 FROM OFIA.OficinaCorreo WHERE iIdOficina = 2 AND nvchEmail = N'iscmagdaleno@gmail.com')
   AND NOT EXISTS (SELECT 1 FROM OFIA.OficinaCorreo WHERE iIdOficina = 2 AND bRecibePropuestas = 1)
    INSERT INTO OFIA.OficinaCorreo (iIdOficina, nvchEmail, bRecibePropuestas, bRecibeDeLaOtraOficina)
    VALUES (2, N'iscmagdaleno@gmail.com', 1, 0);
ELSE
    UPDATE OFIA.OficinaCorreo
    SET bRecibePropuestas = 1
    WHERE iIdOficina = 2 AND nvchEmail = N'iscmagdaleno@gmail.com';
GO
