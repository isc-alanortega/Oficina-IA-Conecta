using System;
using System.Collections.Generic;

namespace OficinaIA.Share.Objects.OficinaModulo
{
    /// <summary>
    /// Configuración global de Conecta Software Oficina y datos del Patrón / Azure.
    /// </summary>
    public class OfiaConfiguracion
    {
        public int iIdConfiguracion { get; set; } = 1;
        public string nvchEmailPatron { get; set; } = string.Empty;
        public string nvchNombrePatron { get; set; } = "Alan (El Patrón)";
        public string nvchUrlPublicaAzure { get; set; } = "http://localhost:5180";
        public bool bPatrullaGlobalActiva { get; set; } = true;
        public DateTime? dtUltimaConexionBridge { get; set; }
        public string nvchHostBridge { get; set; } = string.Empty;
        public DateTime dtActualizacion { get; set; } = DateTime.UtcNow;
        public bool bBridgeLocalEnLinea { get; set; }
        public bool bPersistenciaSqlActiva { get; set; }
    }

    public class OfiaOficina
    {
        public int iIdOficina { get; set; }
        public string nvchNombre { get; set; } = string.Empty;
        public string nvchDueno { get; set; } = string.Empty;
        public string nvchHost { get; set; } = string.Empty;
        public string nvchRaizProyectos { get; set; } = string.Empty;
        public string vchRuntime { get; set; } = "cursor";
        public string vchBridgeSharedKeyHash { get; set; } = string.Empty;
        public string nvchAvatarPatron { get; set; } = string.Empty;
        public DateTime? dtUltimoLatido { get; set; }
        public string nvchUrlPublica { get; set; } = string.Empty;
        public string nvchUltimoError { get; set; } = string.Empty;
        public string nvchMotivoEscritorio { get; set; } = string.Empty;
        public bool bEnPausa { get; set; } = true;
        public bool bPuenteVivo { get; set; }
    }

    public class OfiaOficinaCorreo
    {
        public int iIdOficina { get; set; }
        public string nvchEmail { get; set; } = string.Empty;
        public bool bRecibePropuestas { get; set; } = true;
        public bool bRecibeDeLaOtraOficina { get; set; }
    }

    public class OfiaMensaje
    {
        public int iIdMensaje { get; set; }
        public int iIdOficinaOrigen { get; set; }
        public int iIdAgenteOrigen { get; set; }
        public int iIdOficinaDestino { get; set; }
        public int iIdAgenteDestino { get; set; }
        public int iIdPropuesta { get; set; }
        public string nvchTexto { get; set; } = string.Empty;
        public DateTime dtFecha { get; set; } = DateTime.UtcNow;
        public bool bLeido { get; set; }
    }

    /// <summary>
    /// Estado vivo de cada agente. iIdOficina separa la oficina de Alan de la de Magdaleno.
    /// </summary>
    public class OfiaAgenteEstado
    {
        public int iIdAgente { get; set; }
        public int iIdOficina { get; set; }
        public string nvchHostOficina { get; set; } = string.Empty;
        public bool bSoloLectura { get; set; }
        public string vchCodigoAgente { get; set; } = string.Empty;
        public string nvchNombreMostrar { get; set; } = string.Empty;
        public string nvchRolCorto { get; set; } = string.Empty;
        public string vchColorAvatar { get; set; } = "#3B82F6";
        public string nvchProyectoObjetivo { get; set; } = string.Empty;
        public string nvchRutaRepositorio { get; set; } = string.Empty;
        public string vchEsquemaObjetivo { get; set; } = string.Empty;
        public string vchZonaActual { get; set; } = "CUBICULO";
        public int iCubiculoX { get; set; }
        public int iCubiculoY { get; set; }
        public int iPosX { get; set; }
        public int iPosY { get; set; }
        public string vchEstadoAnimacion { get; set; } = "TYPING";
        public string nvchPensamientoActual { get; set; } = string.Empty;
        public bool bAutonomoActivo { get; set; } = true;
        public int iMinutosIntervaloPatrulla { get; set; } = 30;
        public int iPresupuestoTokensDiario { get; set; } = 150000;
        public int iTokensConsumidosHoy { get; set; }
        public int iMotivacion { get; set; } = 95;
        public string vchUltimoCommitEscaneado { get; set; } = string.Empty;
        public DateTime? dtUltimaPatrulla { get; set; }
        public DateTime dtUltimoLatido { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Propuesta de mejora, vulnerabilidad u Orden Directa generada para revisión/ejecución del Patrón.
    /// </summary>
    public class OfiaPropuesta
    {
        public int iIdPropuesta { get; set; }
        public string vchFolio { get; set; } = string.Empty;
        public int iIdAgenteAutor { get; set; }
        public int iIdOficinaAutor { get; set; }
        public int iIdOficinaDestino { get; set; }
        public bool bCompartida { get; set; }
        public string vchCodigoAgente { get; set; } = string.Empty;
        public string nvchNombreAgente { get; set; } = string.Empty;
        public string vchColorAvatar { get; set; } = "#3B82F6";
        public bool bValidadoPorEstratega { get; set; } = true;
        public string nvchProyecto { get; set; } = string.Empty;
        public string vchCategoria { get; set; } = "MEJORA_PRO";
        public string vchSeveridad { get; set; } = "ALTA";
        public string nvchTitulo { get; set; } = string.Empty;
        public string nvchResumenEjecutivo { get; set; } = string.Empty;
        public string nvchPlanMaestroMarkdown { get; set; } = string.Empty;
        public string nvchRutaArchivoPlan { get; set; } = string.Empty;
        public string vchHuellaDeduplicacion { get; set; } = string.Empty;
        public string vchEstatus { get; set; } = "PENDIENTE_FIRMA_PATRON";
        public string nvchNotaPatron { get; set; } = string.Empty;
        public string vchRamaGit { get; set; } = string.Empty;
        public string nvchRutaWorktree { get; set; } = string.Empty;
        public string nvchRutaScriptSqlPendiente { get; set; } = string.Empty;
        public bool bCompilacionExitosa { get; set; }
        public string nvchResumenEjecucion { get; set; } = string.Empty;
        public DateTime dtCreacion { get; set; } = DateTime.UtcNow;
        public DateTime? dtDecisionPatron { get; set; }
        public DateTime? dtFinEjecucion { get; set; }
        public bool bTokenYaUsado { get; set; }
        public bool bTokenExpirado { get; set; }
        public int iVersionActiva { get; set; } = 1;
        public int iTotalVersiones { get; set; } = 1;
        public bool bIterandoNuevaVersion { get; set; }
        public string nvchInstruccionIteracionPendiente { get; set; } = string.Empty;
        public List<OfiaPropuestaPlanVersion> VersionesPlan { get; set; } = new();
        public bool bConsultaEnCurso { get; set; }
        public List<OfiaConsultaPropuesta> Consultas { get; set; } = new();
        public List<string> ArchivosAdjuntos { get; set; } = new();
    }

    /// <summary>
    /// Imagen comprimida en cliente (Ctrl+V, Drag & Drop o Selector) lista para adjuntarse a una consulta o petición.
    /// </summary>
    public class OfiaAdjuntoInput
    {
        public string vchNombreOriginal { get; set; } = "captura.webp";
        public string vchMimeType { get; set; } = "image/webp";
        public string vchBase64Data { get; set; } = string.Empty;
        public int iBytes { get; set; }
    }

    /// <summary>
    /// Pregunta rápida en modo 100% Solo Lectura realizada por Dirección al agente en guardia,
    /// sin cambiar el estatus del folio ni enviar al agente a reprogramar en su worktree.
    /// </summary>
    public class OfiaConsultaPropuesta
    {
        public string vchConsultaId { get; set; } = string.Empty;
        public int iIdPropuesta { get; set; }
        public int iIdOficinaSolicitante { get; set; } = 1;
        public string nvchAutorPregunta { get; set; } = string.Empty;
        public string vchCategoriaPregunta { get; set; } = "ACCESO";
        public string nvchPregunta { get; set; } = string.Empty;
        public string nvchRespuestaAgente { get; set; } = string.Empty;
        public string vchMotorIa { get; set; } = string.Empty;
        public bool bPendienteRespuesta { get; set; }
        public DateTime dtPregunta { get; set; } = DateTime.UtcNow;
        public DateTime? dtRespuesta { get; set; }
        public List<string> ArchivosAdjuntos { get; set; } = new();
    }

    /// <summary>
    /// Versión numerada e inmutable de un Plan Maestro (v1 -> v2 -> v3).
    /// Solo una versión por propuesta puede tener bActivo = true (la que se usará al aprobar y ejecutar).
    /// </summary>
    public class OfiaPropuestaPlanVersion
    {
        public int iIdVersion { get; set; }
        public int iIdPropuesta { get; set; }
        public int iNumeroVersion { get; set; } = 1;
        public int? iVersionBase { get; set; }
        public bool bActivo { get; set; } = true;
        public string vchEstatusVersion { get; set; } = "LISTA";
        public string vchOrigen { get; set; } = "INICIAL";
        public int iIdOficinaSolicitante { get; set; } = 1;
        public string nvchAutorSolicitud { get; set; } = string.Empty;
        public string nvchInstruccionCambio { get; set; } = string.Empty;
        public string nvchResumenCambios { get; set; } = string.Empty;
        public string nvchResumenEjecutivo { get; set; } = string.Empty;
        public string nvchPlanMaestroMarkdown { get; set; } = string.Empty;
        public string nvchRutaArchivoPlan { get; set; } = string.Empty;
        public string nvchRutaScriptSql { get; set; } = string.Empty;
        public string vchMotorIa { get; set; } = string.Empty;
        public DateTime dtCreacion { get; set; } = DateTime.UtcNow;
        public DateTime? dtActivacion { get; set; }
    }

    /// <summary>
    /// Evento reciente del feed en vivo (movimientos, videojuegos, juntas, órdenes del Patrón y compilaciones).
    /// </summary>
    public class OfiaEventoBitacora
    {
        public long iIdEvento { get; set; }
        public int iIdOficina { get; set; }
        public int iIdAgente { get; set; }
        public string vchCodigoAgente { get; set; } = string.Empty;
        public string nvchNombreAgente { get; set; } = string.Empty;
        public string vchColorAvatar { get; set; } = "#3B82F6";
        public int iIdPropuesta { get; set; }
        public string vchTipoEvento { get; set; } = string.Empty;
        public string nvchMensajeCorto { get; set; } = string.Empty;
        public DateTime dtFecha { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Respuesta simple con constructor sin parámetros compatible con IValidaServicioService de EngramaCoreStandar.
    /// </summary>
    public class OfiaOperacionResult
    {
        public bool bExito { get; set; } = true;
        public string vchEstado { get; set; } = "OK";
    }

    /// <summary>
    /// Fotografía completa en tiempo real de Conecta Software Oficina.
    /// </summary>
    public class OfiaSnapshotOficina
    {
        public OfiaConfiguracion Configuracion { get; set; } = new();
        public List<OfiaOficina> Oficinas { get; set; } = new();
        public List<OfiaAgenteEstado> Agentes { get; set; } = new();
        public List<OfiaPropuesta> Propuestas { get; set; } = new();
        public List<OfiaEventoBitacora> EventosRecientes { get; set; } = new();
        public List<OfiaMensaje> Mensajes { get; set; } = new();
        public int iIdOficinaVista { get; set; }
        public bool bCampus { get; set; }
        public bool bEnPausa { get; set; } = true;
        public string nvchRaizVisible { get; set; } = string.Empty;
        public string nvchEstadoPuente { get; set; } = string.Empty;
        public string nvchEstadoRunner { get; set; } = string.Empty;
        public string nvchMotivoEscritorio { get; set; } = string.Empty;
        public int iCarpetasPendientesPatron { get; set; }
        public int iVulnerabilidadesAbiertas { get; set; }
        public int iTrabajosEnEjecucion { get; set; }
        public int iTrabajosCompletados { get; set; }
        public int iAgentesEnVideojuegos { get; set; }
        public List<OfiaDepartamentoProyecto> Departamentos { get; set; } = new();
        public List<OfiaSesionIncubacion> SesionesIncubacion { get; set; } = new();
    }

    /// <summary>
    /// Departamento y espacio físico (cuarto o suite doble en 3D/2D) creado dinámicamente desde cero por la Incubadora.
    /// </summary>
    public class OfiaDepartamentoProyecto
    {
        public int iIdDepartamento { get; set; }
        public string vchCodigoZona { get; set; } = string.Empty;
        public string vchSlug { get; set; } = string.Empty;
        public string vchCodigoAgenteBack { get; set; } = string.Empty;
        public string vchCodigoAgenteFront { get; set; } = string.Empty;
        public string nvchNombreProyecto { get; set; } = string.Empty;
        public string nvchNombreDepartamento { get; set; } = string.Empty;
        public string vchEsquemaSql { get; set; } = string.Empty;
        public string vchColorHex { get; set; } = "#0EA5E9";
        public bool bIncluyeFrontendMaui { get; set; } = true;
        public int iIdOficinaSede { get; set; } = 1;
        public int iOrdenAla { get; set; }
        public int iRoomX { get; set; }
        public int iRoomY { get; set; }
        public int iRoomW { get; set; } = 196;
        public int iRoomH { get; set; } = 178;
        public int iDeskBackX { get; set; }
        public int iDeskBackY { get; set; }
        public int iDeskFrontX { get; set; }
        public int iDeskFrontY { get; set; }
        public int iPuertoApi { get; set; } = 5310;
        public int iPuertoPwaAdmin { get; set; } = 5311;
        public int iPuertoClientWeb { get; set; } = 5312;
        public string nvchRutaRepoAlan { get; set; } = string.Empty;
        public string nvchRutaRepoMagdaleno { get; set; } = string.Empty;
        public string nvchRutaScriptSqlFundacional { get; set; } = string.Empty;
        public string nvchRutaPlanInicial { get; set; } = string.Empty;
        public bool bTieneWorker { get; set; }
        public bool bActivo { get; set; } = true;
        public DateTime dtCreacion { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Acta Constitutiva estructurada en tiempo real donde se registra cada decisión tomada por Dirección en la entrevista.
    /// </summary>
    public class OfiaActaProyecto
    {
        public string nvchNombreProyecto { get; set; } = string.Empty;
        public string vchSlug { get; set; } = string.Empty;
        public string nvchPropositoNegocio { get; set; } = string.Empty;
        public string vchTipoTenancy { get; set; } = "MultiCliente SaaS (iIdCliente aislado)";
        public string nvchRolesAcceso { get; set; } = "SuperAdmin, AdminCliente, Operativo";
        public string vchEsquemaSql { get; set; } = string.Empty;
        public string vchColorHex { get; set; } = "#0EA5E9";
        public bool bIncluyeFrontendMaui { get; set; } = true;
        public bool bTieneWorker { get; set; }
        public int iIdOficinaSede { get; set; } = 1;
        public List<string> ModulosMvp { get; set; } = new();
        public List<string> Integraciones { get; set; } = new();
        public List<string> BitacoraDecisiones { get; set; } = new();
    }

    /// <summary>
    /// Mensaje individual dentro de la entrevista interactiva de creación de proyectos.
    /// </summary>
    public class OfiaMensajeIncubacion
    {
        public string vchEmisor { get; set; } = "AGENTE_BACK"; // PATRON | AGENTE_BACK | AGENTE_FRONT | SISTEMA
        public string nvchNombreEmisor { get; set; } = "Arq. Incubadora Back";
        public string nvchTexto { get; set; } = string.Empty;
        public List<string> OpcionesRapidas { get; set; } = new();
        public List<string> ArchivosAdjuntos { get; set; } = new();
        public DateTime dtFecha { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Sesión persistente de entrevista e incubación de un nuevo proyecto y departamento desde cero.
    /// </summary>
    public class OfiaSesionIncubacion
    {
        public int iIdSesion { get; set; }
        public string vchFolioIncubacion { get; set; } = string.Empty;
        public int iIdOficinaSolicitante { get; set; } = 1;
        public string nvchTituloIdea { get; set; } = string.Empty;
        public string vchEstatus { get; set; } = "ENTREVISTA_ACTIVA"; // ENTREVISTA_ACTIVA | LISTA_PARA_FUNDAR | FUNDADO
        public int iEtapaActual { get; set; } = 1;
        public OfiaActaProyecto Acta { get; set; } = new();
        public List<OfiaMensajeIncubacion> Mensajes { get; set; } = new();
        public int? iIdDepartamentoCreado { get; set; }
        public string nvchResumenFundacion { get; set; } = string.Empty;
        public DateTime dtCreacion { get; set; } = DateTime.UtcNow;
        public DateTime dtActualizacion { get; set; } = DateTime.UtcNow;
    }
}
