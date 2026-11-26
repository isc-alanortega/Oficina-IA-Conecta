using EngramaCoreStandar.Dapper.Interfaces;
using EngramaCoreStandar.Dapper.Results;
using System;

namespace OficinaIA.API.EngramaLevels.Infrastructure.Entity.OficinaModulo
{
    public class spGetOfiaConfiguracion
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spGetOfiaConfiguracion";
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
            public int iIdConfiguracion { get; set; }
            public string nvchEmailPatron { get; set; } = string.Empty;
            public string nvchNombrePatron { get; set; } = string.Empty;
            public string nvchUrlPublicaAzure { get; set; } = string.Empty;
            public bool bPatrullaGlobalActiva { get; set; }
            public DateTime? dtUltimaConexionBridge { get; set; }
            public string nvchHostBridge { get; set; } = string.Empty;
            public DateTime dtActualizacion { get; set; }
        }
    }

    public class spSaveOfiaConfiguracion
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spSaveOfiaConfiguracion";
            public string nvchEmailPatron { get; set; } = string.Empty;
            public string nvchNombrePatron { get; set; } = string.Empty;
            public string nvchUrlPublicaAzure { get; set; } = string.Empty;
            public bool bPatrullaGlobalActiva { get; set; }
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
        }
    }

    public class spGetOfiaAgentes
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spGetOfiaAgentes";
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
            public int iIdAgente { get; set; }
            public string vchCodigoAgente { get; set; } = string.Empty;
            public string nvchNombreMostrar { get; set; } = string.Empty;
            public string nvchRolCorto { get; set; } = string.Empty;
            public string vchColorAvatar { get; set; } = string.Empty;
            public string nvchProyectoObjetivo { get; set; } = string.Empty;
            public string nvchRutaRepositorio { get; set; } = string.Empty;
            public string vchEsquemaObjetivo { get; set; } = string.Empty;
            public string vchZonaActual { get; set; } = string.Empty;
            public int iCubiculoX { get; set; }
            public int iCubiculoY { get; set; }
            public int iPosX { get; set; }
            public int iPosY { get; set; }
            public string vchEstadoAnimacion { get; set; } = string.Empty;
            public string nvchPensamientoActual { get; set; } = string.Empty;
            public bool bAutonomoActivo { get; set; }
            public int iMinutosIntervaloPatrulla { get; set; }
            public int iPresupuestoTokensDiario { get; set; }
            public int iTokensConsumidosHoy { get; set; }
            public int iMotivacion { get; set; } = 95;
            public string vchUltimoCommitEscaneado { get; set; } = string.Empty;
            public DateTime? dtUltimaPatrulla { get; set; }
            public DateTime dtUltimoLatido { get; set; }
        }
    }

    public class spSaveOfiaAgenteEstado
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spSaveOfiaAgenteEstado";
            public string vchCodigoAgente { get; set; } = string.Empty;
            public string vchZonaActual { get; set; } = string.Empty;
            public int iPosX { get; set; }
            public int iPosY { get; set; }
            public string vchEstadoAnimacion { get; set; } = string.Empty;
            public string nvchPensamientoActual { get; set; } = string.Empty;
            public bool? bAutonomoActivo { get; set; }
            public int? iMinutosIntervaloPatrulla { get; set; }
            public int iTokensSumar { get; set; }
            public bool bActualizarPatrulla { get; set; }
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
        }
    }

    public class spGetOfiaPropuestas
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spGetOfiaPropuestas";
            public string vchEstatus { get; set; } = string.Empty;
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
            public int iIdPropuesta { get; set; }
            public string vchFolio { get; set; } = string.Empty;
            public int iIdAgenteAutor { get; set; }
            public string vchCodigoAgente { get; set; } = string.Empty;
            public string nvchNombreAgente { get; set; } = string.Empty;
            public string vchColorAvatar { get; set; } = string.Empty;
            public bool bValidadoPorEstratega { get; set; }
            public string nvchProyecto { get; set; } = string.Empty;
            public string vchCategoria { get; set; } = string.Empty;
            public string vchSeveridad { get; set; } = string.Empty;
            public string nvchTitulo { get; set; } = string.Empty;
            public string nvchResumenEjecutivo { get; set; } = string.Empty;
            public string nvchPlanMaestroMarkdown { get; set; } = string.Empty;
            public string nvchRutaArchivoPlan { get; set; } = string.Empty;
            public string vchHuellaDeduplicacion { get; set; } = string.Empty;
            public string vchEstatus { get; set; } = string.Empty;
            public string nvchNotaPatron { get; set; } = string.Empty;
            public string vchRamaGit { get; set; } = string.Empty;
            public string nvchRutaScriptSqlPendiente { get; set; } = string.Empty;
            public bool bCompilacionExitosa { get; set; }
            public string nvchResumenEjecucion { get; set; } = string.Empty;
            public DateTime dtCreacion { get; set; }
            public DateTime? dtDecisionPatron { get; set; }
            public DateTime? dtFinEjecucion { get; set; }
        }
    }

    public class spGetOfiaPropuestaPorToken
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spGetOfiaPropuestaPorToken";
            public string vchTokenHash { get; set; } = string.Empty;
        }

        public class Result : spGetOfiaPropuestas.Result
        {
            public bool bTokenYaUsado { get; set; }
            public bool bTokenExpirado { get; set; }
        }
    }

    public class spSaveOfiaPropuesta
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spSaveOfiaPropuesta";
            public string vchCodigoAgente { get; set; } = string.Empty;
            public string nvchProyecto { get; set; } = string.Empty;
            public string vchCategoria { get; set; } = string.Empty;
            public string vchSeveridad { get; set; } = string.Empty;
            public string nvchTitulo { get; set; } = string.Empty;
            public string nvchResumenEjecutivo { get; set; } = string.Empty;
            public string nvchPlanMaestroMarkdown { get; set; } = string.Empty;
            public string nvchRutaArchivoPlan { get; set; } = string.Empty;
            public string vchHuellaDeduplicacion { get; set; } = string.Empty;
            public string vchTokenHash { get; set; } = string.Empty;
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
            public int iIdPropuesta { get; set; }
            public string vchFolio { get; set; } = string.Empty;
        }
    }

    public class spSaveOfiaDecisionPatron
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spSaveOfiaDecisionPatron";
            public int iIdPropuesta { get; set; }
            public string vchDecision { get; set; } = string.Empty;
            public string nvchNotaPatron { get; set; } = string.Empty;
            public string vchTokenHash { get; set; } = string.Empty;
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
            public int iIdPropuesta { get; set; }
        }
    }

    public class spSaveOfiaReclamarTrabajoLocal
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spSaveOfiaReclamarTrabajoLocal";
            public string nvchHostBridge { get; set; } = string.Empty;
        }

        public class Result : spGetOfiaPropuestas.Result
        {
        }
    }

    public class spSaveOfiaResultadoEjecucion
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spSaveOfiaResultadoEjecucion";
            public int iIdPropuesta { get; set; }
            public string vchEstatus { get; set; } = string.Empty;
            public string vchRamaGit { get; set; } = string.Empty;
            public string nvchRutaWorktree { get; set; } = string.Empty;
            public string nvchRutaScriptSqlPendiente { get; set; } = string.Empty;
            public bool bCompilacionExitosa { get; set; }
            public string nvchResumenEjecucion { get; set; } = string.Empty;
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
        }
    }

    public class spGetOfiaEventosRecientes
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spGetOfiaEventosRecientes";
            public int iTop { get; set; } = 35;
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
            public long iIdEvento { get; set; }
            public int iIdAgente { get; set; }
            public string vchCodigoAgente { get; set; } = string.Empty;
            public string nvchNombreAgente { get; set; } = string.Empty;
            public string vchColorAvatar { get; set; } = string.Empty;
            public int iIdPropuesta { get; set; }
            public string vchTipoEvento { get; set; } = string.Empty;
            public string nvchMensajeCorto { get; set; } = string.Empty;
            public DateTime dtFecha { get; set; }
        }
    }

    public class spSaveOfiaLatidoBridge
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spSaveOfiaLatidoBridge";
            public string nvchHostBridge { get; set; } = string.Empty;
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
        }
    }

    /// <summary>
    /// Reutiliza en modo lectura las credenciales Brevo ya configuradas en [GCIA].[spGetParametrosSmtp].
    /// </summary>
    public class spGetParametrosSmtp
    {
        public class Request : SpRequest
        {
            public string StoredProcedure => "spGetParametrosSmtp";
        }

        public class Result : DbResult
        {
            public bool bResult { get; set; }
            public string vchMessage { get; set; } = string.Empty;
            public string vchHost { get; set; } = string.Empty;
            public int iPort { get; set; } = 587;
            public string vchUser { get; set; } = string.Empty;
            public string vchPassword { get; set; } = string.Empty;
            public string vchFromEmail { get; set; } = string.Empty;
            public string vchFromName { get; set; } = string.Empty;
        }
    }
}
