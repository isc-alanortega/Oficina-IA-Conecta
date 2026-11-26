namespace OficinaIA.Share.DtoModels.OficinaModulo
{
    public class DtoGetEstadoOficina
    {
        public int iTopEventos { get; set; } = 35;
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
        public string vchCodigoAgente { get; set; } = string.Empty;
    }

    /// <summary>
    /// Orden Directa enviada por Alan (El Patrón) a un agente específico para diseñar un Plan Maestro
    /// o ejecutar directo en Modo Turbo según la Metodología Engrama y PlantillaPWA.
    /// </summary>
    public class DtoOrdenDirectaPatron
    {
        public string vchCodigoAgente { get; set; } = "agente-geoconecta";
        public string nvchTituloCorto { get; set; } = string.Empty;
        public string nvchInstruccion { get; set; } = string.Empty;
        /// <summary>
        /// Valores: "PLAN_MAESTRO" (deja carpeta en Oficina del Patrón para revisión) | "MODO_TURBO" (aprueba y pasa directo a Worktree Lab).
        /// </summary>
        public string vchModalidad { get; set; } = "PLAN_MAESTRO";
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
        public string nvchHostBridge { get; set; } = string.Empty;
        public string vchBridgeSecret { get; set; } = string.Empty;
    }

    public class DtoBridgeReporteEjecucion
    {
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
}
