using System.Collections.Generic;

namespace OficinaIA.Share.DtoModels.OficinaModulo
{
    public class DtoGetEstadoOficina
    {
        public int iTopEventos { get; set; } = 35;
        public int iIdOficina { get; set; }
        public bool bCampus { get; set; }
    }

    public class DtoSaveConfiguracionOficina
    {
        public string nvchEmailPatron { get; set; } = string.Empty;
        public string nvchNombrePatron { get; set; } = "Alan (El Patrón)";
        public string nvchUrlPublicaAzure { get; set; } = string.Empty;
        public bool bPatrullaGlobalActiva { get; set; } = true;
    }

    public class DtoSaveConfigAgente
    {
        public string vchCodigoAgente { get; set; } = string.Empty;
        public bool bAutonomoActivo { get; set; } = true;
        public int iMinutosIntervaloPatrulla { get; set; } = 30;
    }

    public class DtoForzarPatrulla
    {
        public int iIdOficina { get; set; }
        public string vchCodigoAgente { get; set; } = string.Empty;
    }

    /// <summary>
    /// Orden Directa enviada por Alan (El Patrón) a un agente específico para diseñar un Plan Maestro
    /// o ejecutar directo en Modo Turbo según la Metodología Engrama y PlantillaPWA.
    /// </summary>
    public class DtoOrdenDirectaPatron
    {
        public int iIdOficina { get; set; }
        public int iIdOficinaDestino { get; set; }
        public string vchCodigoAgente { get; set; } = "agente-geoconecta";
        public string nvchTituloCorto { get; set; } = string.Empty;
        public string nvchInstruccion { get; set; } = string.Empty;
        /// <summary>
        /// Valores: "PLAN_MAESTRO" (deja carpeta en Oficina del Patrón para revisión) | "MODO_TURBO" (aprueba y pasa directo a Worktree Lab).
        /// </summary>
        public string vchModalidad { get; set; } = "PLAN_MAESTRO";
        public List<OficinaIA.Share.Objects.OficinaModulo.OfiaAdjuntoInput> Adjuntos { get; set; } = new();
    }

    public class DtoGetPropuestas
    {
        public string vchEstatus { get; set; } = string.Empty;
    }

    public class DtoGetPropuestaPorToken
    {
        public string vchTokenPlano { get; set; } = string.Empty;
    }

    public class DtoSaveDecisionPatron
    {
        public int iIdPropuesta { get; set; }
        public string vchDecision { get; set; } = "APROBADO_EN_COLA";
        public string nvchNotaPatron { get; set; } = string.Empty;
        public string vchTokenPlano { get; set; } = string.Empty;
    }

    public class DtoBridgeLatido
    {
        public int iIdOficina { get; set; }
        public string nvchHostBridge { get; set; } = string.Empty;
        public string vchBridgeSecret { get; set; } = string.Empty;
        public List<OficinaIA.Share.Objects.OficinaModulo.OfiaAgenteEstado> Agentes { get; set; } = new();
    }

    public class DtoMensajeOficina
    {
        public int iIdOficinaOrigen { get; set; } = 2;
        public string vchCodigoAgente { get; set; } = "agente-santiagoia";
        public int iIdOficinaDestino { get; set; } = 1;
        public string nvchTexto { get; set; } = string.Empty;
    }

    public class DtoBridgeReporteEjecucion
    {
        public int iIdOficina { get; set; }
        public string vchBridgeSecret { get; set; } = string.Empty;
        public int iIdPropuesta { get; set; }
        public string vchCodigoAgente { get; set; } = string.Empty;
        public string vchEstatus { get; set; } = string.Empty;
        public string vchZonaActual { get; set; } = "WORKTREE_LAB";
        public string vchEstadoAnimacion { get; set; } = "BUILDING";
        public string nvchPensamientoActual { get; set; } = string.Empty;
        public string vchRamaGit { get; set; } = string.Empty;
        public string nvchRutaWorktree { get; set; } = string.Empty;
        public string nvchRutaScriptSqlPendiente { get; set; } = string.Empty;
        public bool bCompilacionExitosa { get; set; }
        public string nvchResumenEjecucion { get; set; } = string.Empty;
    }

    public class DtoGetVersionesPlan
    {
        public int iIdPropuesta { get; set; }
    }

    public class DtoSolicitarIteracionPlan
    {
        public int iIdPropuesta { get; set; }
        public int? iVersionBase { get; set; }
        public int iIdOficinaSolicitante { get; set; }
        public string nvchInstruccionCambio { get; set; } = string.Empty;
        public string vchTokenPlano { get; set; } = string.Empty;
        public List<OficinaIA.Share.Objects.OficinaModulo.OfiaAdjuntoInput> Adjuntos { get; set; } = new();
    }

    public class DtoActivarVersionPlan
    {
        public int iIdPropuesta { get; set; }
        public int iNumeroVersion { get; set; }
        public string vchTokenPlano { get; set; } = string.Empty;
    }

    public class DtoResolverPruebasPatron
    {
        public int iIdPropuesta { get; set; }
        public bool bAprobarCierre { get; set; }
        public string vchTipoIncidencia { get; set; } = "SQL";
        public string nvchDetalleIncidencia { get; set; } = string.Empty;
        public string vchTokenPlano { get; set; } = string.Empty;
        public List<OficinaIA.Share.Objects.OficinaModulo.OfiaAdjuntoInput> Adjuntos { get; set; } = new();
    }

    /// <summary>
    /// Consulta rápida en modo Solo Lectura al agente responsable de una propuesta
    /// (no modifica archivos ni devuelve la solicitud a programación).
    /// </summary>
    public class DtoPreguntarAgentePropuesta
    {
        public int iIdPropuesta { get; set; }
        public int iIdOficinaSolicitante { get; set; } = 1;
        public string vchCategoriaPregunta { get; set; } = "ACCESO";
        public string nvchPregunta { get; set; } = string.Empty;
        public string vchTokenPlano { get; set; } = string.Empty;
        public List<OficinaIA.Share.Objects.OficinaModulo.OfiaAdjuntoInput> Adjuntos { get; set; } = new();
    }

    public class DtoIniciarIncubacion
    {
        public int iIdOficinaSolicitante { get; set; } = 1;
        public string nvchIdeaInicial { get; set; } = string.Empty;
        public List<OficinaIA.Share.Objects.OficinaModulo.OfiaAdjuntoInput> Adjuntos { get; set; } = new();
    }

    public class DtoResponderIncubacion
    {
        public int iIdSesion { get; set; }
        public string nvchRespuesta { get; set; } = string.Empty;
        public List<OficinaIA.Share.Objects.OficinaModulo.OfiaAdjuntoInput> Adjuntos { get; set; } = new();
    }

    public class DtoActualizarActaIncubacion
    {
        public int iIdSesion { get; set; }
        public OficinaIA.Share.Objects.OficinaModulo.OfiaActaProyecto Acta { get; set; } = new();
    }

    public class DtoFundarProyectoIncubado
    {
        public int iIdSesion { get; set; }
        public OficinaIA.Share.Objects.OficinaModulo.OfiaActaProyecto? ActaFinalOverride { get; set; }
    }
}
