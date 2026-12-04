using Microsoft.Extensions.Configuration;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Estado de las dos oficinas. Lee y escribe solo el esquema OFIA. Si no hay cadena, se queda en memoria.
    /// </summary>
    public sealed class OfiaCampusStore
    {
        public const string HashPuenteMagdaleno = "6e7c5988c9b3f404db2866eb75d752431054a760730a5a7a59c09b0068bf2c8b";
        private readonly IConfiguration _config;
        private readonly object _gate = new();
        private readonly List<OfiaOficina> _oficinas = new();
        private readonly List<OfiaOficinaCorreo> _correos = new();
        private readonly List<OfiaAgenteEstado> _agentes = new();
        private readonly List<OfiaPropuesta> _propuestas = new();
        private readonly List<OfiaEventoBitacora> _eventos = new();
        private readonly List<OfiaMensaje> _mensajes = new();
        private int _seqProp = 1;
        private int _seqMsg = 1;
        private long _seqEv = 1;
        private bool _sqlActivo;
        private bool _correoOficina2Listo;
        private string? _huellaSql;

        public OfiaCampusStore(IConfiguration config)
        {
            _config = config;
            Sembrar();
            _ = IntentarCargarOifaAsync();
        }

        public bool SqlActivo { get { lock (_gate) return _sqlActivo; } }

        public OfiaSnapshotOficina Build(int iIdOficina, bool campus, int top)
        {
            lock (_gate)
            {
                MarcarPausa();
                var local = OfiaPcLocal.Id(_config);
                var oficinas = campus ? _oficinas.ToList() : _oficinas.Where(o => o.iIdOficina == (iIdOficina == 0 ? local : iIdOficina)).ToList();
                if (oficinas.Count == 0)
                    oficinas = _oficinas.Where(o => o.iIdOficina == local).ToList();

                var ids = oficinas.Select(o => o.iIdOficina).ToHashSet();
                var agentes = _agentes.Where(a => ids.Contains(a.iIdOficina)).Select(ClonarAgente).ToList();
                foreach (var a in agentes)
                {
                    var ofi = _oficinas.First(o => o.iIdOficina == a.iIdOficina);
                    a.nvchHostOficina = string.IsNullOrWhiteSpace(ofi.nvchHost) ? ofi.nvchDueno : ofi.nvchHost;
                }

                var compartida = Compartida();
                var propuestas = _propuestas.Where(p =>
                    ids.Contains(p.iIdOficinaDestino) ||
                    (compartida && !ids.Contains(p.iIdOficinaDestino) && campus == false && ids.Count == 1) ||
                    (compartida && campus)).ToList();
                if (!campus && ids.Count == 1)
                {
                    var id = ids.First();
                    propuestas = _propuestas.Where(p => p.iIdOficinaDestino == id || (compartida && p.iIdOficinaDestino != id)).ToList();
                }
                foreach (var p in propuestas)
                    p.bCompartida = compartida && p.iIdOficinaDestino != (ids.Count == 1 ? ids.First() : p.iIdOficinaDestino) && compartida;

                var vista = campus ? 0 : oficinas[0].iIdOficina;
                var ofiVista = oficinas.FirstOrDefault(o => o.iIdOficina == local) ?? oficinas[0];
                var eventos = _eventos
                    .Where(e => ids.Contains(e.iIdOficina) && e.vchTipoEvento is "PROPUESTA" or "PLAN_MAESTRO" or "ERROR" or "WORKTREE")
                    .OrderByDescending(e => e.dtFecha)
                    .Take(top > 0 ? top : 24)
                    .ToList();

                var pendientes = propuestas.Count(p => p.vchEstatus is "PENDIENTE_FIRMA_PATRON" or "EN_REVISION_PATRON" && (campus || p.iIdOficinaDestino == ofiVista.iIdOficina || p.bCompartida));

                return new OfiaSnapshotOficina
                {
                    Configuracion = new OfiaConfiguracion
                    {
                        nvchNombrePatron = ofiVista.nvchDueno,
                        nvchUrlPublicaAzure = ofiVista.nvchUrlPublica,
                        bPersistenciaSqlActiva = _sqlActivo,
                        bBridgeLocalEnLinea = ofiVista.bPuenteVivo,
                        dtUltimaConexionBridge = ofiVista.dtUltimoLatido,
                        nvchHostBridge = ofiVista.nvchHost
                    },
                    Oficinas = oficinas.Select(ClonarOficina).ToList(),
                    Agentes = agentes,
                    Propuestas = propuestas.Where(p => campus || p.iIdOficinaDestino == ofiVista.iIdOficina || p.bCompartida).ToList(),
                    EventosRecientes = eventos,
                    Mensajes = _mensajes.Where(m => ids.Contains(m.iIdOficinaDestino) || ids.Contains(m.iIdOficinaOrigen)).OrderByDescending(m => m.dtFecha).Take(12).ToList(),
                    iIdOficinaVista = vista,
                    bCampus = campus,
                    bEnPausa = oficinas.All(o => o.bEnPausa),
                    nvchRaizVisible = campus ? string.Join(" · ", oficinas.Select(o => o.nvchRaizProyectos)) : ofiVista.nvchRaizProyectos,
                    nvchEstadoPuente = string.Join(" · ", oficinas.Select(o => o.bEnPausa ? $"{o.nvchDueno} en pausa" : $"{o.nvchDueno} vivo")),
                    nvchEstadoRunner = string.Join(" | ", oficinas.Select(o => $"{o.nvchDueno}: {EstadoRunner(o)}")),
                    nvchMotivoEscritorio = Motivo(ofiVista),
                    iCarpetasPendientesPatron = pendientes,
                    iTrabajosEnEjecucion = propuestas.Count(p => p.vchEstatus is "APROBADO_EN_COLA" or "PROGRAMANDO_WORKTREE" or "VALIDANDO_QA" or "CORRIGIENDO_ERRORES"),
                    iTrabajosCompletados = propuestas.Count(p => p.vchEstatus is "COMPLETADO" or "COMPILADO_LISTO" or "APLICADO_MERGE"),
                    iAgentesEnVideojuegos = agentes.Count(a => a.vchZonaActual == "SALA_VIDEOJUEGOS"),
                    Departamentos = OfiaIncubadoraService.ObtenerDepartamentos(_config),
                    SesionesIncubacion = OfiaIncubadoraService.ObtenerSesiones(_config)
                };
            }
        }

        public bool LlaveValida(int iIdOficina, string? secreto)
        {
            lock (_gate)
            {
                var ofi = _oficinas.FirstOrDefault(o => o.iIdOficina == iIdOficina);
                if (ofi == null || string.IsNullOrWhiteSpace(secreto) || string.IsNullOrWhiteSpace(ofi.vchBridgeSharedKeyHash))
                    return false;
                return string.Equals(Sha(secreto), ofi.vchBridgeSharedKeyHash, StringComparison.OrdinalIgnoreCase);
            }
        }

        public void Latido(int iIdOficina, string host, IEnumerable<OfiaAgenteEstado>? cambios)
        {
            lock (_gate)
            {
                var ofi = _oficinas.FirstOrDefault(o => o.iIdOficina == iIdOficina);
                if (ofi == null) return;
                ofi.dtUltimoLatido = DateTime.UtcNow;
                if (!string.IsNullOrWhiteSpace(host)) ofi.nvchHost = host;
                if (cambios != null)
                {
                    foreach (var c in cambios)
                    {
                        var ag = _agentes.FirstOrDefault(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente == c.vchCodigoAgente);
                        if (ag == null) continue;
                        if (!string.IsNullOrWhiteSpace(c.vchZonaActual)) ag.vchZonaActual = c.vchZonaActual;
                        if (!string.IsNullOrWhiteSpace(c.vchEstadoAnimacion)) ag.vchEstadoAnimacion = c.vchEstadoAnimacion;
                        if (!string.IsNullOrWhiteSpace(c.nvchPensamientoActual)) ag.nvchPensamientoActual = c.nvchPensamientoActual;
                        if (c.iMotivacion > 0) ag.iMotivacion = c.iMotivacion;
                        ag.dtUltimoLatido = DateTime.UtcNow;
                    }
                }
                MarcarPausa();
            }
        }

        public OfiaPropuesta CrearPropuesta(int iIdOficina, string codigoAgente, string titulo, string instruccion, string modalidad, int iIdOficinaDestino = 0)
        {
            lock (_gate)
            {
                var ag = _agentes.FirstOrDefault(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente == codigoAgente)
                         ?? _agentes.First(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente != "agente-estratega-ia");
                var destino = iIdOficinaDestino > 0 ? iIdOficinaDestino : iIdOficina;
                ag.vchZonaActual = destino == iIdOficina ? "OFICINA_PATRON" : "SALA_JUNTAS";
                ag.vchEstadoAnimacion = destino == iIdOficina ? "WAITING_APPROVAL" : "WALKING";
                ag.nvchPensamientoActual = destino == iIdOficina
                    ? "Dejé la carpeta en la oficina de " + Dueno(iIdOficina) + "."
                    : "Cruzo la sala común hacia la oficina de " + Dueno(destino) + ".";
                var folio = $"OFIA-{DateTime.Now:yyyyMMdd}-{_seqProp:0000}";
                var prop = new OfiaPropuesta
                {
                    iIdPropuesta = _seqProp++,
                    vchFolio = folio,
                    iIdAgenteAutor = ag.iIdAgente,
                    iIdOficinaAutor = iIdOficina,
                    iIdOficinaDestino = destino,
                    vchCodigoAgente = ag.vchCodigoAgente,
                    nvchNombreAgente = ag.nvchNombreMostrar,
                    vchColorAvatar = ag.vchColorAvatar,
                    nvchProyecto = ag.nvchProyectoObjetivo,
                    vchCategoria = "ORDEN_PATRON",
                    vchSeveridad = "ALTA",
                    nvchTitulo = titulo,
                    nvchResumenEjecutivo = instruccion,
                    nvchPlanMaestroMarkdown = $"# {titulo}\n\nOficina destino: {destino} ({Dueno(destino)}).\n\n{instruccion}\n\nModalidad: {modalidad}. El plan no viaja en el correo.",
                    nvchRutaArchivoPlan = ag.nvchRutaRepositorio,
                    vchEstatus = modalidad == "MODO_TURBO" ? "APROBADO_EN_COLA" : "PENDIENTE_FIRMA_PATRON",
                    dtCreacion = DateTime.UtcNow
                };
                if (modalidad == "MODO_TURBO")
                    prop.dtDecisionPatron = DateTime.UtcNow;
                _propuestas.Add(prop);
                Evento(destino, ag, prop.iIdPropuesta, "PROPUESTA", $"Propuesta {folio}: {titulo}");
                var ofi = _oficinas.First(o => o.iIdOficina == destino);
                ofi.nvchMotivoEscritorio = "";
                return prop;
            }
        }

        public (OfiaPropuesta Propuesta, bool EsNueva) CrearOrdenEnSala(int iIdOficina, string codigoAgente, string titulo, string instruccion, string modalidad, int iIdOficinaDestino = 0)
        {
            lock (_gate)
            {
                var ag = _agentes.FirstOrDefault(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente == codigoAgente)
                         ?? _agentes.First(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente != "agente-estratega-ia");
                var est = _agentes.FirstOrDefault(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente == "agente-estratega-ia");
                var destino = iIdOficinaDestino > 0 ? iIdOficinaDestino : iIdOficina;
                var modo = string.IsNullOrWhiteSpace(modalidad) ? "PLAN_MAESTRO" : modalidad.Trim();
                var repetida = _propuestas
                    .Where(p => p.iIdOficinaAutor == iIdOficina
                        && string.Equals(p.vchCodigoAgente, ag.vchCodigoAgente, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(p.nvchTitulo, titulo, StringComparison.Ordinal)
                        && string.Equals(p.nvchResumenEjecutivo, instruccion, StringComparison.Ordinal)
                        && p.vchEstatus is "PLANEANDO" or "PENDIENTE_FIRMA_PATRON"
                        && (DateTime.UtcNow - p.dtCreacion).TotalMinutes < 3)
                    .OrderBy(p => p.dtCreacion)
                    .FirstOrDefault();
                if (repetida != null)
                    return (repetida, false);

                ag.vchZonaActual = "SALA_JUNTAS";
                ag.vchEstadoAnimacion = "MEETING";
                ag.nvchPensamientoActual = "En la sala de juntas, armando el plan maestro con el estratega.";
                if (est != null && est.iIdAgente != ag.iIdAgente)
                {
                    est.vchZonaActual = "SALA_JUNTAS";
                    est.vchEstadoAnimacion = "MEETING";
                    est.nvchPensamientoActual = "Mejorando la idea del patrón antes de llevarla a su oficina.";
                }
                var folio = $"OFIA-{DateTime.Now:yyyyMMdd}-{_seqProp:0000}";
                var prop = new OfiaPropuesta
                {
                    iIdPropuesta = _seqProp++,
                    vchFolio = folio,
                    iIdAgenteAutor = ag.iIdAgente,
                    iIdOficinaAutor = iIdOficina,
                    iIdOficinaDestino = destino,
                    vchCodigoAgente = ag.vchCodigoAgente,
                    nvchNombreAgente = ag.nvchNombreMostrar,
                    vchColorAvatar = ag.vchColorAvatar,
                    nvchProyecto = ag.nvchProyectoObjetivo,
                    vchCategoria = "ORDEN_PATRON",
                    vchSeveridad = "ALTA",
                    nvchTitulo = titulo,
                    nvchResumenEjecutivo = instruccion,
                    nvchPlanMaestroMarkdown = $"modalidad:{modo}\n\n{instruccion}",
                    nvchRutaArchivoPlan = "",
                    vchEstatus = "PLANEANDO",
                    dtCreacion = DateTime.UtcNow
                };
                _propuestas.Add(prop);
                Evento(destino, ag, prop.iIdPropuesta, "PLANEANDO", $"Sala de juntas {folio}: {titulo}");
                return (prop, true);
            }
        }

        public bool Decidir(int iIdPropuesta, string decision, string nota)
        {
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                if (p == null) return false;
                p.vchEstatus = decision;
                p.nvchNotaPatron = nota ?? "";
                p.dtDecisionPatron = DateTime.UtcNow;
                var ag = _agentes.FirstOrDefault(a => a.iIdAgente == p.iIdAgenteAutor);
                if (ag != null)
                    Evento(p.iIdOficinaDestino, ag, p.iIdPropuesta, "PROPUESTA", $"Decisión {decision} sobre {p.vchFolio}");
                return true;
            }
        }

        public OfiaPropuesta? Reclamar(int iIdOficina)
        {
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => PuedeReclamar(x, iIdOficina));
                if (p == null) return null;
                var ag = _agentes.First(a => a.iIdAgente == p.iIdAgenteAutor);
                p.vchEstatus = "PROGRAMANDO_WORKTREE";
                Evento(iIdOficina, ag, p.iIdPropuesta, "WORKTREE", $"Worktree reclamado {p.vchFolio}");
                return p;
            }
        }

        public void Reportar(int iIdOficina, int iIdPropuesta, string estatus, string rama, string worktree, string sql, bool ok, string resumen)
        {
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta && x.iIdOficinaDestino == iIdOficina);
                if (p == null) return;
                p.vchEstatus = estatus;
                p.vchRamaGit = rama;
                p.nvchRutaWorktree = worktree;
                p.nvchRutaScriptSqlPendiente = sql;
                p.bCompilacionExitosa = ok;
                p.nvchResumenEjecucion = resumen;
                p.dtFinEjecucion = string.Equals(estatus, "EN_REVISION_PATRON", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : DateTime.UtcNow;
                var ag = _agentes.FirstOrDefault(a => a.iIdAgente == p.iIdAgenteAutor);
                var tipo = estatus == "ERROR_COMPILACION" ? "ERROR" : "WORKTREE";
                if (ag != null)
                    Evento(iIdOficina, ag, p.iIdPropuesta, tipo, $"{estatus} {resumen}");
                var ofi = _oficinas.FirstOrDefault(o => o.iIdOficina == iIdOficina);
                if (ofi != null && estatus == "ERROR_COMPILACION")
                    ofi.nvchUltimoError = resumen ?? "";
            }
        }

        public IReadOnlyList<string> CorreosDe(int iIdOficinaDestino)
        {
            lock (_gate)
            {
                var lista = new List<string>();
                lista.AddRange(_correos.Where(c => c.iIdOficina == iIdOficinaDestino && c.bRecibePropuestas).Select(c => c.nvchEmail));
                if (Compartida())
                    lista.AddRange(_correos.Where(c => c.iIdOficina != iIdOficinaDestino && c.bRecibeDeLaOtraOficina).Select(c => c.nvchEmail));
                return lista.Where(e => !string.IsNullOrWhiteSpace(e)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        public OfiaMensaje EnviarMensaje(int origen, string codigoOrigen, int destino, string texto)
        {
            lock (_gate)
            {
                var agO = _agentes.First(a => a.iIdOficina == origen && a.vchCodigoAgente == codigoOrigen);
                var agD = _agentes.FirstOrDefault(a => a.iIdOficina == destino && a.vchCodigoAgente == codigoOrigen);
                var msg = new OfiaMensaje
                {
                    iIdMensaje = _seqMsg++,
                    iIdOficinaOrigen = origen,
                    iIdAgenteOrigen = agO.iIdAgente,
                    iIdOficinaDestino = destino,
                    iIdAgenteDestino = agD?.iIdAgente ?? 0,
                    nvchTexto = texto,
                    dtFecha = DateTime.UtcNow
                };
                _mensajes.Add(msg);
                return msg;
            }
        }

        public void MarcarSinHallazgo(int iIdOficina)
        {
            lock (_gate)
            {
                var ofi = _oficinas.FirstOrDefault(o => o.iIdOficina == iIdOficina);
                if (ofi != null)
                    ofi.nvchMotivoEscritorio = "Sin hallazgo nuevo.";
            }
        }

        public string ResolverUrlPublica(IConfiguration config, int iIdOficina)
        {
            var cfgUrl = config["OficinaIA:UrlPublica"]?.Trim();
            if (!string.IsNullOrWhiteSpace(cfgUrl)
                && !cfgUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase))
                return cfgUrl.TrimEnd('/');

            lock (_gate)
            {
                var ofiUrl = _oficinas.FirstOrDefault(o => o.iIdOficina == iIdOficina)?.nvchUrlPublica?.Trim();
                if (!string.IsNullOrWhiteSpace(ofiUrl))
                    return ofiUrl.TrimEnd('/');
            }

            return string.IsNullOrWhiteSpace(cfgUrl) ? "http://localhost:5180" : cfgUrl.TrimEnd('/');
        }

        public string Raiz(int iIdOficina)
        {
            lock (_gate) return _oficinas.First(o => o.iIdOficina == iIdOficina).nvchRaizProyectos;
        }

        public OfiaAgenteEstado? Agente(int iIdOficina, int iIdAgente)
        {
            lock (_gate) return _agentes.FirstOrDefault(a => a.iIdOficina == iIdOficina && a.iIdAgente == iIdAgente);
        }

        private void Sembrar()
        {
            _oficinas.Add(Ofi(1, "Oficina de Alan", "Alan", @"D:\Proyectos", "antigravity", null, "PATRON_ALAN"));
            _oficinas.Add(Ofi(2, "Oficina de Magdaleno", "Magdaleno", @"C:\AgenteConecta", "cursor", HashPuenteMagdaleno, "PATRON_MAGDALENO"));
            // Ala Este (Alan - Mega Campus 1600x1060: Suites Back + Front + Landing espaciadas)
            Ag(1, "agente-geoconecta", "Ing. GeoConecta Back", "GCIA · API/Worker", "#10B981", "GeoConecta", @"D:\Proyectos\GeoConecta", "GCIA", false, 1132, 318, "Depto GeoConecta Backend & Worker GPS.");
            Ag(1, "agente-geoconecta-front", "Esp. GeoConecta Front", "Visor GPS · UI", "#34D399", "GeoConecta", @"D:\Proyectos\GeoConecta", "GCIA", false, 1308, 318, "Depto GeoConecta Visor Público & Movilidad.");
            Ag(1, "agente-miradorlanding", "Esp. Mirador Landing", "CRO · WhatsApp B2B", "#F27A1A", "landing-mirador-prod", @"D:\Proyectos\landing-mirador-prod", "AMIA", false, 1484, 318, "Depto Aguas Mirador · Landing Comercial.");
            Ag(1, "agente-conectanegocios", "Ing. Negocios Back", "CNIA · API/Admin", "#3B82F6", "ConectaNegocios", @"D:\Proyectos\ConectaNegocios", "CNIA", false, 1132, 432, "Depto ConectaNegocios Backend & Admin.");
            Ag(1, "agente-conectanegocios-front", "Esp. Negocios Front", "SharedUI · MAUI", "#8B5CF6", "ConectaNegocios", @"D:\Proyectos\ConectaNegocios", "CNIA", false, 1308, 432, "Depto ConectaNegocios SharedUI, Client y MAUI.");
            Ag(1, "agente-conectalanding", "Esp. Negocios Landing", "CRO · SEO", "#EC4899", "Repo Conecta Negocios Landing", @"D:\Proyectos\Repo Conecta Negocios Landing", "", false, 1484, 432, "Depto ConectaNegocios Landing Marketing.");
            Ag(1, "agente-santiagoia", "Ing. Santiago Back", "SCIA · API/IA", "#7C3AED", "SANTIAGOIA", @"D:\Proyectos\SANTIAGOIA", "SCIA", false, 1132, 546, "Depto Santiago Conecta Backend, IA y WhatsApp.");
            Ag(1, "agente-santiagoia-front", "Esp. Santiago Front", "SharedUI · MAUI", "#F472B6", "SANTIAGOIA", @"D:\Proyectos\SANTIAGOIA", "SCIA", false, 1308, 546, "Depto Santiago Conecta UI Ciudadana & MAUI.");
            Ag(1, "agente-oficinaia", "Ing. OficinaIA", "Campus 3D · OFIA", "#06B6D4", "OficinaIA", @"D:\Proyectos\OficinaIA", "OFIA", false, 1484, 546, "Arquitectura en tiempo real de Conecta Software Oficina.");
            Ag(1, "agente-qa-e2e", "Inspector QA E2E", "Playwright · QA", "#EF4444", "Test Proyecto", @"D:\Proyectos\Test Proyecto", "", false, 1132, 646, "Certificación automatizada Playwright E2E.");
            Ag(1, "agente-estratega-ia", "Estratega IA", "Arquitecto 10x", "#F59E0B", "Transversal", @"D:\Proyectos", "", false, 1484, 646, "Investigación UX, Producto y Arquitectura IA.");

            // Ala Oeste (Magdaleno - Mega Campus 1600x1060: Suites Back + Front + Landing espaciadas)
            Ag(2, "agente-geoconecta", "Ing. GeoConecta Back", "GCIA · Lectura", "#10B981", "GeoConecta", @"C:\AgenteConecta\Conecta\GeoConecta", "GCIA", true, 116, 318, "GeoConecta solo lectura.");
            Ag(2, "agente-geoconecta-front", "Esp. GeoConecta Front", "Visor GPS · UI", "#34D399", "GeoConecta", @"C:\AgenteConecta\Conecta\GeoConecta", "GCIA", true, 292, 318, "Visor GeoConecta.");
            Ag(2, "agente-conectacontrol", "Ing. Control", "Control · Core", "#0EA5E9", "ConectaControl", @"C:\AgenteConecta\Conecta\ConectaControl", "", false, 468, 318, "Conecta Control.");
            Ag(2, "agente-conectanegocios", "Ing. Negocios Back", "CNIA · API/Admin", "#3B82F6", "ConectaNegocios", @"C:\AgenteConecta\Conecta\ConectaNegocios", "CNIA", false, 116, 432, "Depto ConectaNegocios Backend.");
            Ag(2, "agente-conectanegocios-front", "Esp. Negocios Front", "SharedUI · MAUI", "#8B5CF6", "ConectaNegocios", @"C:\AgenteConecta\Conecta\ConectaNegocios", "CNIA", false, 292, 432, "Depto ConectaNegocios SharedUI & MAUI.");
            Ag(2, "agente-conectalanding", "Esp. Negocios Landing", "Landing · CRO", "#EC4899", "ConectaNegociosFrontPage", @"C:\AgenteConecta\Conecta\LandingPages", "", false, 468, 432, "Landing ConectaNegocios.");
            Ag(2, "agente-santiagoia", "Ing. Santiago Back", "SCIA · API/IA", "#7C3AED", "SantiagoConectaIA", @"C:\AgenteConecta\Conecta\SantiagoConectaIA", "SCIA", false, 116, 546, "Depto Santiago Conecta Backend.");
            Ag(2, "agente-santiagoia-front", "Esp. Santiago Front", "SharedUI · MAUI", "#F472B6", "SantiagoConectaIA", @"C:\AgenteConecta\Conecta\SantiagoConectaIA", "SCIA", false, 292, 546, "Depto Santiago Conecta Front & MAUI.");
            Ag(2, "agente-miradorlanding", "Esp. Mirador Landing", "CRO · WhatsApp B2B", "#F27A1A", "ElMiradorLanding", @"C:\AgenteConecta\Conecta\ElMiradorLanding", "AMIA", false, 468, 546, "Depto Aguas Mirador · Landing Comercial.");
            Ag(2, "agente-qa-e2e", "Inspector QA E2E", "Playwright · QA", "#EF4444", "E2E", @"C:\AgenteConecta\E2E", "", false, 116, 646, "E2E y e2e-admin.");
            Ag(2, "agente-plantilla", "Ing. Plantilla", "TemplatePWA", "#14B8A6", "TemplatePWA", @"C:\AgenteConecta\Metodologia\TemplatePWA", "", false, 292, 646, "Molde oficial Engrama.");
            Ag(2, "agente-estratega-ia", "Estratega IA", "Arquitecto 10x", "#F59E0B", "Transversal", @"C:\AgenteConecta\Metodologia", "", false, 468, 646, "Arquitectura e Innovación IA.");
            AsegurarAgentesIncubadoraYDepartamentosEnMemoria();
        }

        private void AsegurarAgentesIncubadoraYDepartamentosEnMemoria()
        {
            foreach (var ofi in new[] { 1, 2 })
            {
                var inc = _agentes.FirstOrDefault(a => a.iIdOficina == ofi && a.vchCodigoAgente == "agente-incubadora");
                if (inc == null)
                {
                    _agentes.Add(new OfiaAgenteEstado
                    {
                        iIdAgente = 90 + ofi,
                        iIdOficina = ofi,
                        vchCodigoAgente = "agente-incubadora",
                        nvchNombreMostrar = "Arq. Incubadora Back",
                        nvchRolCorto = "Fundador Back",
                        vchColorAvatar = "#0EA5E9",
                        nvchProyectoObjetivo = "Incubadora Backend & PWA",
                        nvchRutaRepositorio = ofi == 1 ? @"D:\Proyectos\PlantillaPWA" : @"C:\AgenteConecta\Metodologia\TemplatePWA",
                        vchZonaActual = "ZONA_INCUBADORA",
                        iCubiculoX = 688,
                        iCubiculoY = 148,
                        iPosX = 688,
                        iPosY = 148,
                        vchEstadoAnimacion = "TYPING",
                        nvchPensamientoActual = "Listo en la Incubadora para entrevistarte y fundar nuevos proyectos Backend + Admin PWA.",
                        bAutonomoActivo = false,
                        iMotivacion = 100
                    });
                }
                else
                {
                    inc.iCubiculoX = 688;
                    inc.iCubiculoY = 148;
                    inc.vchZonaActual = "ZONA_INCUBADORA";
                }

                var fMaui = _agentes.FirstOrDefault(a => a.iIdOficina == ofi && a.vchCodigoAgente == "agente-frontend-maui");
                if (fMaui == null)
                {
                    _agentes.Add(new OfiaAgenteEstado
                    {
                        iIdAgente = 92 + ofi,
                        iIdOficina = ofi,
                        vchCodigoAgente = "agente-frontend-maui",
                        nvchNombreMostrar = "Arq. Frontend & MAUI",
                        nvchRolCorto = "SharedUI · MAUI",
                        vchColorAvatar = "#EC4899",
                        nvchProyectoObjetivo = "SharedUI + Web + MAUI",
                        nvchRutaRepositorio = ofi == 1 ? @"D:\Proyectos\SANTIAGOIA" : @"C:\AgenteConecta\Conecta\SantiagoConectaIA",
                        vchZonaActual = "ZONA_INCUBADORA",
                        iCubiculoX = 912,
                        iCubiculoY = 148,
                        iPosX = 912,
                        iPosY = 148,
                        vchEstadoAnimacion = "TYPING",
                        nvchPensamientoActual = "Especialista SharedUI + Web + App Móvil MAUI (1 cambio = Web + Móvil lista).",
                        bAutonomoActivo = false,
                        iMotivacion = 100
                    });
                }
                else
                {
                    fMaui.iCubiculoX = 912;
                    fMaui.iCubiculoY = 148;
                    fMaui.vchZonaActual = "ZONA_INCUBADORA";
                }
            }

            foreach (var dep in OfiaIncubadoraService.ObtenerDepartamentos(_config))
            {
                foreach (var agDep in OfiaIncubadoraService.ConstruirAgentesDepartamento(dep, dep.iIdOficinaSede))
                {
                    var existente = _agentes.FirstOrDefault(a => a.iIdOficina == agDep.iIdOficina && string.Equals(a.vchCodigoAgente, agDep.vchCodigoAgente, StringComparison.OrdinalIgnoreCase));
                    if (existente == null)
                    {
                        _agentes.Add(agDep);
                    }
                    else
                    {
                        existente.iCubiculoX = agDep.iCubiculoX;
                        existente.iCubiculoY = agDep.iCubiculoY;
                        if (existente.vchZonaActual == "SALA_VIDEOJUEGOS" || string.IsNullOrWhiteSpace(existente.vchZonaActual))
                            existente.vchZonaActual = dep.vchCodigoZona;
                    }
                }
            }
        }

        public void InyectarAgentesDepartamento(IEnumerable<OfiaAgenteEstado> nuevos)
        {
            lock (_gate)
            {
                foreach (var ag in nuevos)
                {
                    _agentes.RemoveAll(a => a.iIdOficina == ag.iIdOficina && string.Equals(a.vchCodigoAgente, ag.vchCodigoAgente, StringComparison.OrdinalIgnoreCase));
                    _agentes.Add(ag);
                }
                _huellaSql = null;
            }
        }

        public async Task AutodetectarRutasMagdalenoSiAplicaAsync(int oficinaLocal)
        {
            if (oficinaLocal != 2 || !Directory.Exists(@"C:\AgenteConecta"))
                return;

            List<OfiaAgenteEstado> agentesMag;
            lock (_gate)
            {
                agentesMag = _agentes.Where(a => a.iIdOficina == 2 && !a.bSoloLectura).Select(ClonarAgente).ToList();
            }

            foreach (var ag in agentesMag)
            {
                var real = OfiaPcLocal.ResolverRepositorioMagdaleno(ag.vchCodigoAgente, ag.nvchProyectoObjetivo, ag.nvchRutaRepositorio);
                if (!string.IsNullOrWhiteSpace(real) && !string.Equals(real, ag.nvchRutaRepositorio, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        await ActualizarRutaAsync(2, ag.vchCodigoAgente, real);
                    }
                    catch { }
                }
            }
        }

        private Task IntentarCargarOifaAsync() => RefrescarSiCambioAsync();

        public async Task<bool> RefrescarSiCambioAsync()
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return false;
            try
            {
                if (!_correoOficina2Listo)
                {
                    await OfiaCampusSql.AsegurarCorreoOficinaAsync(cs, 2, OfiaCampusSql.CorreoOficinaMagdaleno);
                    _correoOficina2Listo = true;
                    _huellaSql = null;
                }

                var huella = await OfiaCampusSql.HuellaAsync(cs);
                if (_sqlActivo && string.Equals(huella, _huellaSql, StringComparison.Ordinal))
                    return false;

                var carga = await OfiaCampusSql.CargarAsync(cs);
                if (carga == null)
                    return false;

                await OfiaPlanVersionStore.EnriquecerCargaAsync(cs, OfiaPcLocal.Id(_config), carga.Propuestas);
                await OfiaConsultaAgenteService.EnriquecerCargaAsync(cs, OfiaPcLocal.Id(_config), carga.Propuestas);

                lock (_gate)
                {
                    _oficinas.Clear();
                    _oficinas.AddRange(carga.Oficinas);
                    _correos.Clear();
                    _correos.AddRange(carga.Correos);
                    _agentes.Clear();
                    _agentes.AddRange(carga.Agentes);
                    AsegurarAgentesIncubadoraYDepartamentosEnMemoria();
                    _propuestas.Clear();
                    _propuestas.AddRange(carga.Propuestas);
                    _eventos.Clear();
                    _eventos.AddRange(carga.Eventos);
                    _seqProp = _propuestas.Count == 0 ? 1 : _propuestas.Max(p => p.iIdPropuesta) + 1;
                    _sqlActivo = true;
                    MarcarPausa();
                }

                _huellaSql = huella;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void LatidoSoloMemoria(int iIdOficina, string host) => Latido(iIdOficina, host, null);

        public async Task LatidoLocalAsync(int iIdOficina, string host)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            Latido(iIdOficina, host, null);
            if (cs == null) return;
            try
            {
                await OfiaCampusSql.LatidoOficinaAsync(cs, iIdOficina, host);
                await OfiaCampusSql.SincronizarZonasAgentesAsync(cs, iIdOficina);
                await OfiaCampusSql.SincronizarZonasAgentesAsync(cs, iIdOficina == 2 ? 1 : 2);
            }
            catch
            {
            }
        }

        public async Task PersistirLatidoAsync(int iIdOficina, string host, IEnumerable<OfiaAgenteEstado> cambios)
        {
            var lista = cambios?.ToList() ?? new List<OfiaAgenteEstado>();
            Latido(iIdOficina, host, lista);
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return;
            try
            {
                await OfiaCampusSql.LatidoOficinaAsync(cs, iIdOficina, host);
                foreach (var ag in lista.Where(a => !string.IsNullOrWhiteSpace(a.vchCodigoAgente)))
                    await OfiaCampusSql.MoverAgenteAsync(cs, iIdOficina, ag.vchCodigoAgente, ag.vchZonaActual, ag.vchEstadoAnimacion, ag.nvchPensamientoActual);
                _huellaSql = null;
            }
            catch
            {
            }
        }

        public async Task<string?> PersistirPropuestaNuevaAsync(OfiaPropuesta prop)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return null;
            if (string.IsNullOrWhiteSpace(prop.vchHuellaDeduplicacion))
                prop.vchHuellaDeduplicacion = OfiaCampusSql.Sha($"{prop.iIdOficinaAutor}|{prop.vchCodigoAgente}|{prop.nvchTitulo}|{prop.nvchResumenEjecutivo}");

            var creado = await OfiaCampusSql.InsertarPropuestaAsync(
                cs, prop.iIdAgenteAutor, prop.iIdOficinaDestino, prop.nvchProyecto, prop.vchCategoria, prop.vchSeveridad,
                prop.nvchTitulo, prop.nvchResumenEjecutivo, prop.nvchPlanMaestroMarkdown, prop.nvchRutaArchivoPlan,
                prop.vchHuellaDeduplicacion, prop.vchEstatus);

            lock (_gate)
            {
                prop.iIdPropuesta = creado.Id;
                prop.vchFolio = creado.Folio;
            }

            _huellaSql = null;
            return creado.Token;
        }

        internal async Task<List<OfiaOrdenCruda>> OrdenesPorPlanearAsync(int iIdOficina)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return new List<OfiaOrdenCruda>();
            return await OfiaCampusSql.ListarOrdenesPorPlanearAsync(cs, iIdOficina);
        }

        public async Task<string?> EntregarPlanAsync(
            int iIdPropuesta, string resumen, string planParaPropuesta, string ruta, string estatus,
            string rutaSql = "", int numeroVersion = 1, OfiaPropuestaPlanVersion? versionCreada = null)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return null;
            var token = await OfiaCampusSql.EntregarPlanAsync(cs, iIdPropuesta, resumen, planParaPropuesta, ruta, estatus, rutaSql, numeroVersion);
            if (token == null) return null;
            var limpio = OfiaPlanVersionStore.LimpiarManifest(planParaPropuesta);
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                if (p != null)
                {
                    p.nvchResumenEjecutivo = resumen.Length > 1800 ? resumen[..1800] : resumen;
                    p.nvchPlanMaestroMarkdown = limpio;
                    p.nvchRutaArchivoPlan = ruta;
                    if (!string.IsNullOrWhiteSpace(rutaSql))
                        p.nvchRutaScriptSqlPendiente = rutaSql;
                    p.vchEstatus = estatus;
                    p.bIterandoNuevaVersion = false;
                    p.nvchInstruccionIteracionPendiente = string.Empty;
                    p.iVersionActiva = Math.Max(1, numeroVersion);
                    if (versionCreada != null)
                    {
                        foreach (var v in p.VersionesPlan) v.bActivo = false;
                        p.VersionesPlan.RemoveAll(v => v.iNumeroVersion == versionCreada.iNumeroVersion || v.vchEstatusVersion != "LISTA");
                        p.VersionesPlan.Insert(0, versionCreada);
                        p.VersionesPlan = p.VersionesPlan.OrderByDescending(v => v.iNumeroVersion).ToList();
                        p.iTotalVersiones = Math.Max(1, p.VersionesPlan.Count(v => v.vchEstatusVersion == "LISTA"));
                    }
                }
            }
            _huellaSql = null;
            return token;
        }

        public async Task<bool> DecidirPersistiendoAsync(int iIdPropuesta, string decision, string nota, string? tokenPlano)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs != null)
            {
                var hash = string.IsNullOrWhiteSpace(tokenPlano) ? null : OfiaCampusSql.Sha(tokenPlano.Trim());
                if (!await OfiaCampusSql.DecidirAsync(cs, iIdPropuesta, decision, nota, hash))
                    return false;
                _huellaSql = null;
            }

            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                if (p != null)
                {
                    p.vchEstatus = decision;
                    p.nvchNotaPatron = nota ?? "";
                    p.dtDecisionPatron = DateTime.UtcNow;
                    if (!string.IsNullOrWhiteSpace(tokenPlano))
                        p.bTokenYaUsado = true;
                }
            }

            return true;
        }

        public async Task<OfiaPropuesta?> BuscarPorTokenAsync(string hash)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return null;
            var prop = await OfiaCampusSql.PorTokenAsync(cs, hash);
            if (prop != null)
            {
                var listaUnica = new List<OfiaPropuesta> { prop };
                await OfiaPlanVersionStore.EnriquecerCargaAsync(cs, OfiaPcLocal.Id(_config), listaUnica);
                await OfiaConsultaAgenteService.EnriquecerCargaAsync(cs, OfiaPcLocal.Id(_config), listaUnica);
            }
            return prop;
        }

        public async Task<List<OfiaPropuestaPlanVersion>> ObtenerVersionesPlanAsync(int iIdPropuesta)
        {
            OfiaPropuesta? prop;
            lock (_gate)
            {
                prop = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
            }
            return await OfiaPlanVersionStore.ObtenerVersionesAsync(_config, prop, iIdPropuesta);
        }

        public async Task GuardarAdjuntosOrdenNuevaAsync(OfiaPropuesta prop, IList<OfiaAdjuntoInput>? adjuntos)
        {
            if (adjuntos == null || adjuntos.Count == 0 || string.IsNullOrWhiteSpace(prop.vchFolio))
                return;

            var ofiLocal = OfiaPcLocal.Id(_config);
            var guardados = await OfiaAdjuntoService.GuardarAdjuntosAsync(
                _config, ofiLocal, prop.iIdPropuesta, prop.vchFolio,
                prop.iIdAgenteAutor, prop.iIdOficinaAutor > 0 ? prop.iIdOficinaAutor : prop.iIdOficinaDestino, adjuntos);

            if (guardados.Count == 0) return;

            lock (_gate)
            {
                var pMem = _propuestas.FirstOrDefault(x => x.iIdPropuesta == prop.iIdPropuesta);
                if (pMem != null)
                {
                    pMem.ArchivosAdjuntos = pMem.ArchivosAdjuntos.Concat(guardados).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                }
            }
            _huellaSql = null;
        }

        public async Task<(bool Ok, string Mensaje, int VersionDestino)> SolicitarIteracionPlanAsync(
            int iIdPropuesta, int? iVersionBase, int iIdOficinaSolicitante, string instruccionCambio, string? tokenPlano = null, IList<OfiaAdjuntoInput>? adjuntos = null)
        {
            OfiaPropuesta? prop;
            lock (_gate)
            {
                prop = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
            }
            if (prop == null)
            {
                await RefrescarSiCambioAsync();
                lock (_gate) prop = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
            }
            if (prop == null)
                return (false, "No se encontró la solicitud indicada.", 0);

            var instruccionFinal = (instruccionCambio ?? string.Empty).Trim();
            if (adjuntos != null && adjuntos.Count > 0)
            {
                var guardados = await OfiaAdjuntoService.GuardarAdjuntosAsync(
                    _config, OfiaPcLocal.Id(_config), prop.iIdPropuesta, prop.vchFolio,
                    prop.iIdAgenteAutor, prop.iIdOficinaAutor, adjuntos);
                if (string.IsNullOrWhiteSpace(instruccionFinal) && guardados.Count > 0)
                    instruccionFinal = "Ajusta el Plan Maestro tomando en cuenta las capturas de pantalla adjuntas.";
                instruccionFinal = OfiaAdjuntoService.AdjuntarEtiqueta(instruccionFinal, guardados);
            }

            var res = await OfiaPlanVersionStore.SolicitarIteracionAsync(
                _config, prop, iVersionBase, iIdOficinaSolicitante, instruccionFinal, tokenPlano);

            if (res.Ok)
            {
                lock (_gate)
                {
                    var pMem = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                    if (pMem != null)
                    {
                        pMem.vchEstatus = "PLANEANDO";
                        pMem.bIterandoNuevaVersion = true;
                        pMem.nvchInstruccionIteracionPendiente = instruccionCambio.Trim();
                    }
                }
                _huellaSql = null;
                await RefrescarSiCambioAsync();
            }

            return res;
        }

        public async Task<(bool Ok, string Mensaje)> ActivarVersionPlanAsync(
            int iIdPropuesta, int iNumeroVersion, string? tokenPlano = null)
        {
            OfiaPropuesta? prop;
            lock (_gate)
            {
                prop = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
            }
            if (prop == null)
            {
                await RefrescarSiCambioAsync();
                lock (_gate) prop = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
            }
            if (prop == null)
                return (false, "No se encontró la solicitud indicada.");

            if (prop.vchEstatus is not ("PENDIENTE_FIRMA_PATRON" or "POSPUESTO" or "RECHAZADO" or "ERROR_COMPILACION"))
                return (false, "Solo se puede cambiar la versión activa antes de enviar la solicitud a ejecución.");

            var res = await OfiaPlanVersionStore.ActivarVersionAsync(_config, prop, iNumeroVersion);
            if (res.Ok)
            {
                _huellaSql = null;
                await RefrescarSiCambioAsync();
            }

            return (res.Ok, res.Mensaje);
        }

        public void InvalidarHuellaSql() => _huellaSql = null;

        public async Task<(bool Ok, string Mensaje, string NuevoEstatus)> ResolverPruebasPatronAsync(
            int iIdPropuesta, bool aprobarCierre, string tipoIncidencia, string detalleIncidencia, string? tokenPlano = null, IList<OfiaAdjuntoInput>? adjuntos = null)
        {
            var tieneAdjuntos = adjuntos != null && adjuntos.Count > 0;
            var detalleFinal = (detalleIncidencia ?? string.Empty).Trim();
            if (!aprobarCierre && detalleFinal.Length < 3 && !tieneAdjuntos)
                return (false, "Describe el error o pega una captura de pantalla (Ctrl+V) para que el agente pueda corregirlo.", "");
            if (!aprobarCierre && string.IsNullOrWhiteSpace(detalleFinal) && tieneAdjuntos)
                detalleFinal = "Analiza y corrige el error o detalle visual mostrado en la(s) captura(s) de pantalla adjunta(s).";

            if (!aprobarCierre && tieneAdjuntos)
            {
                var pActual = PropuestaCompletaPorId(iIdPropuesta);
                if (pActual == null)
                {
                    await RefrescarSiCambioAsync();
                    pActual = PropuestaCompletaPorId(iIdPropuesta);
                }
                if (pActual != null)
                {
                    var guardados = await OfiaAdjuntoService.GuardarAdjuntosAsync(
                        _config, OfiaPcLocal.Id(_config), pActual.iIdPropuesta, pActual.vchFolio,
                        pActual.iIdAgenteAutor, pActual.iIdOficinaAutor, adjuntos);
                    detalleFinal = OfiaAdjuntoService.AdjuntarEtiqueta(detalleFinal, guardados);
                }
            }

            var cs = OfiaCampusSql.Cadena(_config);
            if (!string.IsNullOrWhiteSpace(cs))
            {
                var hash = string.IsNullOrWhiteSpace(tokenPlano) ? null : OfiaCampusSql.Sha(tokenPlano.Trim());
                var r = await OfiaCampusSql.ResolverPruebasPatronAsync(
                    cs!, iIdPropuesta, aprobarCierre, tipoIncidencia ?? "PRUEBAS", detalleFinal, hash);
                if (!r.Ok)
                    return (false, "No se pudo actualizar la solicitud (verifica su estado actual).", r.NuevoEstatus);

                _huellaSql = null;
                await RefrescarSiCambioAsync();

                var msgOk = aprobarCierre
                    ? $"Pruebas confirmadas en {r.Folio}. Caso cerrado y agente liberado a la Sala Recreativa."
                    : $"Incidencia registrada en {r.Folio}. El agente regresó a su estación para corregir el código/SQL.";
                if (aprobarCierre)
                    msgOk += " " + await IntegrarEntregaAutorizadaAsync(iIdPropuesta);
                return (true, msgOk, r.NuevoEstatus);
            }

            string folioMemoria = "";
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                if (p == null) return (false, "No se encontró la solicitud.", "");
                if (aprobarCierre)
                {
                    p.vchEstatus = "COMPLETADO";
                    p.dtFinEjecucion = DateTime.UtcNow;
                    folioMemoria = p.vchFolio;
                }
                else
                {
                    p.vchEstatus = "CORRIGIENDO_ERRORES";
                    p.dtFinEjecucion = null;
                    p.nvchNotaPatron = $"[INCIDENCIA DIRECCIÓN | {tipoIncidencia}]\n{detalleIncidencia}";
                    return (true, $"Solicitud {p.vchFolio} devuelta al agente para corrección.", "CORRIGIENDO_ERRORES");
                }
            }

            var entregaMemoria = await IntegrarEntregaAutorizadaAsync(iIdPropuesta);
            return (true, $"Caso {folioMemoria} confirmado y cerrado. {entregaMemoria}", "COMPLETADO");
        }

        private async Task<string> IntegrarEntregaAutorizadaAsync(int iIdPropuesta)
        {
            var prop = PropuestaCompletaPorId(iIdPropuesta);
            if (prop == null)
                return "No encontré la solicitud para pasarla al repo.";

            OfiaAgenteEstado? ag;
            lock (_gate)
                ag = _agentes.FirstOrDefault(a => a.iIdAgente == prop.iIdAgenteAutor);
            if (ag == null)
                return "No encontré el agente para pasar la entrega al repo.";
            if (ag.bSoloLectura)
                return "El agente es de solo lectura; su repo no se modificó.";

            var repo = ag.nvchRutaRepositorio ?? "";
            if (!OfiaPcLocal.EsRepoGit(repo) && ag.iIdOficina == 2)
            {
                var resuelto = OfiaPcLocal.ResolverRepositorioMagdaleno(ag.vchCodigoAgente, ag.nvchProyectoObjetivo, repo);
                if (!string.IsNullOrWhiteSpace(resuelto)) repo = resuelto;
            }

            var worktree = prop.nvchRutaWorktree;
            if (string.IsNullOrWhiteSpace(worktree) || !Directory.Exists(worktree))
                worktree = Path.Combine(OfiaPcLocal.Raiz(ag.iIdOficina), ".worktrees", ag.vchCodigoAgente);

            var entrega = await OfiaEntregaRepo.PasarAsync(repo, worktree, prop.vchFolio);
            return entrega.Detalle;
        }

        public OfiaPropuesta? PropuestaCompletaPorId(int iIdPropuesta)
        {
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                if (p == null) return null;
                return new OfiaPropuesta
                {
                    iIdPropuesta = p.iIdPropuesta,
                    vchFolio = p.vchFolio,
                    iIdAgenteAutor = p.iIdAgenteAutor,
                    iIdOficinaAutor = p.iIdOficinaAutor,
                    iIdOficinaDestino = p.iIdOficinaDestino,
                    vchCodigoAgente = p.vchCodigoAgente,
                    nvchNombreAgente = p.nvchNombreAgente,
                    nvchProyecto = p.nvchProyecto,
                    nvchTitulo = p.nvchTitulo,
                    nvchResumenEjecutivo = p.nvchResumenEjecutivo,
                    nvchPlanMaestroMarkdown = p.nvchPlanMaestroMarkdown,
                    nvchRutaArchivoPlan = p.nvchRutaArchivoPlan,
                    nvchRutaWorktree = p.nvchRutaWorktree,
                    nvchRutaScriptSqlPendiente = p.nvchRutaScriptSqlPendiente,
                    vchRamaGit = p.vchRamaGit,
                    nvchResumenEjecucion = p.nvchResumenEjecucion,
                    nvchNotaPatron = p.nvchNotaPatron,
                    vchEstatus = p.vchEstatus,
                    Consultas = p.Consultas.ToList()
                };
            }
        }

        public async Task<(bool Ok, string Mensaje)> PreguntarAgentePropuestaAsync(
            int iIdPropuesta,
            int iIdOficinaSolicitante,
            string categoria,
            string pregunta,
            string? tokenPlano = null,
            IList<OfiaAdjuntoInput>? adjuntos = null)
        {
            var prop = PropuestaCompletaPorId(iIdPropuesta);
            if (prop == null)
            {
                await RefrescarSiCambioAsync();
                prop = PropuestaCompletaPorId(iIdPropuesta);
            }
            if (prop == null)
                return (false, "No se encontró la solicitud indicada.");

            var res = await OfiaConsultaAgenteService.RegistrarPreguntaAsync(
                _config, prop, iIdOficinaSolicitante, categoria, pregunta, tokenPlano, adjuntos);

            if (!res.Ok)
                return (false, res.Mensaje);

            if (res.Consulta != null)
            {
                lock (_gate)
                {
                    var pMem = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                    if (pMem != null)
                    {
                        pMem.Consultas.Add(res.Consulta);
                        pMem.bConsultaEnCurso = true;
                    }
                    var ag = _agentes.FirstOrDefault(a => a.iIdAgente == prop.iIdAgenteAutor);
                    if (ag != null && ag.vchZonaActual == "OFICINA_PATRON")
                    {
                        ag.nvchPensamientoActual = $"Revisando código y BD en solo lectura para responder duda de Dirección sobre {prop.vchFolio}...";
                    }
                }
            }

            _huellaSql = null;
            await RefrescarSiCambioAsync();
            return (true, res.Mensaje);
        }

        public OfiaPropuesta? PropuestaPorId(int iIdPropuesta)
        {
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                if (p == null) return null;
                return new OfiaPropuesta
                {
                    iIdPropuesta = p.iIdPropuesta,
                    vchFolio = p.vchFolio,
                    iIdAgenteAutor = p.iIdAgenteAutor,
                    iIdOficinaAutor = p.iIdOficinaAutor,
                    iIdOficinaDestino = p.iIdOficinaDestino,
                    vchCodigoAgente = p.vchCodigoAgente,
                    nvchNombreAgente = p.nvchNombreAgente,
                    nvchProyecto = p.nvchProyecto,
                    nvchTitulo = p.nvchTitulo,
                    nvchResumenEjecutivo = p.nvchResumenEjecutivo,
                    nvchPlanMaestroMarkdown = p.nvchPlanMaestroMarkdown,
                    nvchRutaArchivoPlan = p.nvchRutaArchivoPlan,
                    nvchNotaPatron = p.nvchNotaPatron,
                    vchEstatus = p.vchEstatus
                };
            }
        }

        public int PeekReclamo(int iIdOficina)
        {
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => PuedeReclamar(x, iIdOficina));
                return p?.iIdPropuesta ?? 0;
            }
        }

        public async Task<bool> TryReclamarSqlAsync(int iIdOficina, int iIdPropuesta)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return true;
            var ok = await OfiaCampusSql.ReclamarAsync(cs, iIdOficina, iIdPropuesta);
            if (ok) _huellaSql = null;
            return ok;
        }

        public async Task ReportarSqlAsync(int iIdOficina, int iIdPropuesta, string estatus, string rama, string worktree, string sql, bool ok, string resumen)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return;
            await OfiaCampusSql.ReportarAsync(cs, iIdOficina, iIdPropuesta, estatus, rama, worktree, sql, ok, resumen);
            _huellaSql = null;
        }

        public async Task ActualizarRutaAsync(int iIdOficina, string codigo, string ruta)
        {
            lock (_gate)
            {
                var ag = _agentes.FirstOrDefault(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente == codigo);
                if (ag != null) ag.nvchRutaRepositorio = ruta;
            }

            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return;
            await OfiaCampusSql.ActualizarRutaAsync(cs, iIdOficina, codigo, ruta);
            _huellaSql = null;
        }

        public async Task<bool> EnfriamientoActivoAsync(int iIdOficina, int minutos)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return false;
            return await OfiaCampusSql.EnfriamientoActivoAsync(cs, iIdOficina, minutos);
        }

        public async Task<bool> HuellaOcupadaAsync(int iIdOficina, string codigo, string huella)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null)
            {
                lock (_gate)
                {
                    if (_propuestas.Any(p => p.vchHuellaDeduplicacion == huella)) return true;
                    return _propuestas.Any(p => p.iIdOficinaAutor == iIdOficina && p.vchCodigoAgente == codigo
                        && p.vchEstatus is "PLANEANDO" or "PENDIENTE_FIRMA_PATRON" or "APROBADO_EN_COLA" or "PROGRAMANDO_WORKTREE" or "POSPUESTO");
                }
            }

            return await OfiaCampusSql.HuellaOcupadaAsync(cs, huella, iIdOficina, codigo);
        }

        public async Task MarcarCorreoEnviadoAsync(int iIdPropuesta)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return;
            await OfiaCampusSql.MarcarCorreoEnviadoAsync(cs, iIdPropuesta);
            _huellaSql = null;
        }

        internal async Task<OfiaTrabajoLocal?> ReclamarSiguienteTrabajoLocalAsync(
            int iIdOficina,
            IReadOnlyCollection<string>? agentesOcupados = null)
        {
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return null;
            var t = await OfiaCampusSql.ReclamarSiguienteTrabajoLocalAsync(cs, iIdOficina, agentesOcupados);
            if (t != null) _huellaSql = null;
            return t;
        }

        public async Task ActualizarProgresoEjecucionAsync(
            int iIdOficina, int iIdPropuesta, int iIdAgente, string estatus,
            string rama, string worktree, string sqlPendiente, bool compilacionOk, string resumen, string mensajeEvento, bool finalizar = false)
        {
            lock (_gate)
            {
                var p = _propuestas.FirstOrDefault(x => x.iIdPropuesta == iIdPropuesta);
                if (p != null)
                {
                    p.vchEstatus = estatus;
                    if (!string.IsNullOrWhiteSpace(rama)) p.vchRamaGit = rama;
                    if (!string.IsNullOrWhiteSpace(worktree)) p.nvchRutaWorktree = worktree;
                    if (!string.IsNullOrWhiteSpace(sqlPendiente)) p.nvchRutaScriptSqlPendiente = sqlPendiente;
                    p.bCompilacionExitosa = compilacionOk;
                    p.nvchResumenEjecucion = resumen;
                    if (finalizar) p.dtFinEjecucion = DateTime.UtcNow;
                }
            }
            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return;
            await OfiaCampusSql.ActualizarProgresoEjecucionAsync(cs, iIdOficina, iIdPropuesta, iIdAgente, estatus, rama, worktree, sqlPendiente, compilacionOk, resumen, mensajeEvento, finalizar);
            _huellaSql = null;
        }

        public async Task MoverAgenteAsync(int iIdOficina, string codigo, string zona, string anim, string pensamiento)
        {
            lock (_gate)
            {
                var ag = _agentes.FirstOrDefault(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente == codigo);
                if (ag != null)
                {
                    ag.vchZonaActual = zona;
                    ag.vchEstadoAnimacion = anim;
                    ag.nvchPensamientoActual = pensamiento;
                    ag.dtUltimoLatido = DateTime.UtcNow;
                }
            }

            var cs = OfiaCampusSql.Cadena(_config);
            if (cs == null) return;
            await OfiaCampusSql.MoverAgenteAsync(cs, iIdOficina, codigo, zona, anim, pensamiento);
            _huellaSql = null;
        }

        public OfiaAgenteEstado? AgentePorCodigo(int iIdOficina, string codigo)
        {
            lock (_gate)
            {
                var ag = _agentes.FirstOrDefault(a => a.iIdOficina == iIdOficina && a.vchCodigoAgente == codigo);
                return ag == null ? null : ClonarAgente(ag);
            }
        }

        private bool PuedeReclamar(OfiaPropuesta x, int iIdOficina)
        {
            if (x.iIdOficinaDestino != iIdOficina || x.vchEstatus != "APROBADO_EN_COLA") return false;
            var autor = _agentes.FirstOrDefault(a => a.iIdAgente == x.iIdAgenteAutor);
            return autor != null && (!autor.bSoloLectura || iIdOficina == 1) && autor.iIdOficina == iIdOficina;
        }

        private void Evento(int oficina, OfiaAgenteEstado ag, int propuesta, string tipo, string texto)
        {
            if (tipo is not ("PROPUESTA" or "ERROR" or "WORKTREE")) return;
            _eventos.Insert(0, new OfiaEventoBitacora
            {
                iIdEvento = _seqEv++,
                iIdOficina = oficina,
                iIdAgente = ag.iIdAgente,
                vchCodigoAgente = ag.vchCodigoAgente,
                nvchNombreAgente = ag.nvchNombreMostrar,
                vchColorAvatar = ag.vchColorAvatar,
                iIdPropuesta = propuesta,
                vchTipoEvento = tipo,
                nvchMensajeCorto = texto.Length > 300 ? texto[..300] : texto,
                dtFecha = DateTime.UtcNow
            });
        }

        private void MarcarPausa()
        {
            foreach (var o in _oficinas)
            {
                o.bEnPausa = !o.dtUltimoLatido.HasValue || (DateTime.UtcNow - o.dtUltimoLatido.Value).TotalSeconds > 60;
                o.bPuenteVivo = !o.bEnPausa;
            }
        }

        private bool Compartida() =>
            _oficinas.All(o => _correos.Any(c => c.iIdOficina == o.iIdOficina && c.bRecibeDeLaOtraOficina));

        private string Dueno(int id) => _oficinas.First(o => o.iIdOficina == id).nvchDueno;

        private string Motivo(OfiaOficina ofi)
        {
            if (!string.IsNullOrWhiteSpace(ofi.nvchMotivoEscritorio)) return ofi.nvchMotivoEscritorio;
            if (ofi.bEnPausa) return "Sin latido del puente (pasó más de un minuto).";
            if (!RunnerExiste(ofi)) return "Sin runner en la raíz de esta oficina.";
            return "Sin hallazgo nuevo.";
        }

        private string EstadoRunner(OfiaOficina ofi)
        {
            var cli = ofi.vchRuntime == "cursor" ? "cursor-agent" : "agy";
            var runner = RunnerExiste(ofi) ? "runner listo" : "sin runner";
            var err = string.IsNullOrWhiteSpace(ofi.nvchUltimoError) ? "sin error" : ofi.nvchUltimoError;
            return $"{cli} · {runner} · {err}";
        }

        private static bool RunnerExiste(OfiaOficina ofi)
        {
            if (ofi.iIdOficina == 2)
                return File.Exists(@"C:\AgenteConecta\OficinaIA\Oficina-IA-Conecta\cursor\puente\ejecutar_orden_cursor.py")
                    || File.Exists(@"C:\AgenteConecta\AgentesConecta\AgentesConecta\agentes\herramientas\ejecutar_orden_agy.py")
                    || File.Exists(@"C:\AgenteConecta\agentes\herramientas\ejecutar_orden_agy.py");
            return File.Exists(Path.Combine(ofi.nvchRaizProyectos, "agentes", "herramientas", "ejecutar_orden_agy.py"));
        }

        private static OfiaOficina Ofi(int id, string nombre, string dueno, string raiz, string runtime, string? hash, string avatar) => new()
        {
            iIdOficina = id,
            nvchNombre = nombre,
            nvchDueno = dueno,
            nvchRaizProyectos = raiz,
            vchRuntime = runtime,
            vchBridgeSharedKeyHash = hash ?? "",
            nvchAvatarPatron = avatar,
            nvchUrlPublica = "http://localhost:5280",
            bEnPausa = true
        };

        private void Ag(int oficina, string codigo, string nombre, string rol, string color, string proyecto, string ruta, string esquema, bool soloLectura, int x, int y, string pensamiento)
        {
            _agentes.Add(new OfiaAgenteEstado
            {
                iIdAgente = _agentes.Count + 1,
                iIdOficina = oficina,
                vchCodigoAgente = codigo,
                nvchNombreMostrar = nombre,
                nvchRolCorto = rol,
                vchColorAvatar = color,
                nvchProyectoObjetivo = proyecto,
                nvchRutaRepositorio = ruta,
                vchEsquemaObjetivo = esquema,
                bSoloLectura = soloLectura,
                iPosX = x,
                iPosY = y,
                iCubiculoX = x,
                iCubiculoY = y,
                nvchPensamientoActual = pensamiento,
                vchZonaActual = "SALA_VIDEOJUEGOS",
                vchEstadoAnimacion = "PLAYING_GAMES"
            });
        }

        private static OfiaOficina ClonarOficina(OfiaOficina o) => new()
        {
            iIdOficina = o.iIdOficina,
            nvchNombre = o.nvchNombre,
            nvchDueno = o.nvchDueno,
            nvchHost = o.nvchHost,
            nvchRaizProyectos = o.nvchRaizProyectos,
            vchRuntime = o.vchRuntime,
            nvchAvatarPatron = o.nvchAvatarPatron,
            dtUltimoLatido = o.dtUltimoLatido,
            nvchUrlPublica = o.nvchUrlPublica,
            nvchUltimoError = o.nvchUltimoError,
            bEnPausa = o.bEnPausa,
            bPuenteVivo = o.bPuenteVivo
        };

        private static OfiaAgenteEstado ClonarAgente(OfiaAgenteEstado a) => new()
        {
            iIdAgente = a.iIdAgente,
            iIdOficina = a.iIdOficina,
            vchCodigoAgente = a.vchCodigoAgente,
            nvchNombreMostrar = a.nvchNombreMostrar,
            nvchRolCorto = a.nvchRolCorto,
            vchColorAvatar = a.vchColorAvatar,
            nvchProyectoObjetivo = a.nvchProyectoObjetivo,
            nvchRutaRepositorio = a.nvchRutaRepositorio,
            vchEsquemaObjetivo = a.vchEsquemaObjetivo,
            bSoloLectura = a.bSoloLectura,
            vchZonaActual = a.vchZonaActual,
            iPosX = a.iPosX,
            iPosY = a.iPosY,
            iCubiculoX = a.iCubiculoX,
            iCubiculoY = a.iCubiculoY,
            vchEstadoAnimacion = a.vchEstadoAnimacion,
            nvchPensamientoActual = a.nvchPensamientoActual,
            iMotivacion = a.iMotivacion,
            bAutonomoActivo = a.bAutonomoActivo
        };

        private static string Sha(string texto)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(texto));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }
}
