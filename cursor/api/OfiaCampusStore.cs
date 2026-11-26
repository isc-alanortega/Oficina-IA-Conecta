using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
                var oficinas = campus ? _oficinas.ToList() : _oficinas.Where(o => o.iIdOficina == (iIdOficina == 0 ? 2 : iIdOficina)).ToList();
                if (oficinas.Count == 0)
                    oficinas = _oficinas.Where(o => o.iIdOficina == 2).ToList();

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
                var ofiVista = oficinas[0];
                var eventos = _eventos
                    .Where(e => ids.Contains(e.iIdOficina) && e.vchTipoEvento is "PROPUESTA" or "ERROR" or "WORKTREE")
                    .OrderByDescending(e => e.dtFecha)
                    .Take(top > 0 ? top : 24)
                    .ToList();

                var pendientes = propuestas.Count(p => p.vchEstatus == "PENDIENTE_FIRMA_PATRON" && (campus || p.iIdOficinaDestino == ofiVista.iIdOficina || p.bCompartida));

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
                    iTrabajosEnEjecucion = propuestas.Count(p => p.vchEstatus is "APROBADO_EN_COLA" or "PROGRAMANDO_WORKTREE"),
                    iTrabajosCompletados = propuestas.Count(p => p.vchEstatus == "COMPILADO_LISTO"),
                    iAgentesEnVideojuegos = agentes.Count(a => a.vchZonaActual == "SALA_VIDEOJUEGOS")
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
                var p = _propuestas.FirstOrDefault(x =>
                {
                    if (x.iIdOficinaDestino != iIdOficina || x.vchEstatus != "APROBADO_EN_COLA") return false;
                    var autor = _agentes.FirstOrDefault(a => a.iIdAgente == x.iIdAgenteAutor);
                    return autor != null && !autor.bSoloLectura && autor.iIdOficina == iIdOficina;
                });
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
                p.dtFinEjecucion = DateTime.UtcNow;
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
            Ag(1, "agente-geoconecta", "Ing. GeoConecta", "Geo", "#10B981", "GeoConecta", @"D:\Proyectos\GeoConecta", "GCIA", true, 760, 310, "GeoConecta solo lectura.");
            Ag(1, "agente-conectanegocios", "Ing. Negocios", "Negocios", "#3B82F6", "ConectaNegocios", @"D:\Proyectos\ConectaNegocios", "CNIA", false, 900, 310, "Ala de Alan. ConectaNegocios.");
            Ag(1, "agente-conectalanding", "Esp. Landing", "Landing", "#EC4899", "Landing", @"D:\Proyectos\Repo Conecta Negocios Landing", "", false, 1030, 310, "Ala de Alan. Landing.");
            Ag(1, "agente-santiagoia", "Ing. SantiagoIA", "Santiago", "#8B5CF6", "Santiago", @"D:\Proyectos\SANTIAGOIA", "SCIA", false, 760, 470, "Santiago de la oficina de Alan.");
            Ag(1, "agente-qa-e2e", "Inspector QA", "QA", "#EF4444", "QA", @"D:\Proyectos\Test Proyecto", "", false, 900, 470, "Ala de Alan. QA.");
            Ag(1, "agente-estratega-ia", "Estratega IA", "Estratega", "#F59E0B", "Estratega", @"D:\Proyectos", "", false, 1030, 470, "Oficina de Alan.");
            Ag(2, "agente-geoconecta", "Ing. GeoConecta", "Geo", "#10B981", "GeoConecta", @"C:\ReposGithub\GeoConecta\GeoConecta", "GCIA", true, 100, 310, "GeoConecta solo lectura. No se abre para escribir.");
            Ag(2, "agente-conectanegocios", "Ing. Negocios", "Negocios", "#3B82F6", "Negocios", @"C:\ReposGithub\ConectaSoftware\ConectaNegocios", "CNIA", false, 230, 310, "Ala de Magdaleno. ConectaNegocios.");
            Ag(2, "agente-conectalanding", "Esp. Landing", "Landing", "#EC4899", "Landing", @"C:\ReposGithub\ConectaSoftware\ConectaNegociosFrontPage", "", false, 360, 310, "Ala de Magdaleno. Landing.");
            Ag(2, "agente-conectacontrol", "Ing. Control", "Control", "#0EA5E9", "Control", @"C:\ReposGithub\ConectaSoftware\ConectaControl", "", false, 100, 460, "Conecta Control.");
            Ag(2, "agente-santiagoia", "Ing. SantiagoIA", "Santiago", "#8B5CF6", "Santiago", @"C:\ReposGithub\Santiago\SantiagoConectaIA", "SCIA", false, 230, 460, "Santiago de la oficina de Magdaleno.");
            Ag(2, "agente-estratega-ia", "Estratega IA", "Estratega", "#F59E0B", "Estratega", @"C:\AgenteConecta", "", false, 360, 460, "Raíz C:\\AgenteConecta.");
            Ag(2, "agente-qa-e2e", "Inspector QA", "QA", "#EF4444", "QA", @"C:\ReposGithub\ConectaSoftware\e2e", "", false, 150, 590, "E2E (e2e y e2e-admin).");
            Ag(2, "agente-plantilla", "Ing. Plantilla", "Plantilla", "#14B8A6", "Plantilla", @"C:\ReposGithub\Templates\TemplatePWA", "", false, 310, 590, "Metodologia\\TemplatePWA.");
        }

        private async Task IntentarCargarOifaAsync()
        {
            var cs = _config.GetConnectionString("EngramaCloudConnection");
            if (string.IsNullOrWhiteSpace(cs)) return;
            try
            {
                await using var conn = new SqlConnection(cs);
                await conn.OpenAsync();
                await using var cmd = new SqlCommand("SELECT iIdOficina, nvchDueno, nvchRaizProyectos, vchRuntime, dtUltimoLatido FROM OFIA.Oficina", conn);
                await using var reader = await cmd.ExecuteReaderAsync();
                var vistos = new List<int>();
                while (await reader.ReadAsync())
                    vistos.Add(reader.GetInt32(0));
                if (vistos.Count > 0)
                {
                    lock (_gate) _sqlActivo = true;
                }
            }
            catch
            {
                lock (_gate) _sqlActivo = false;
            }
        }

        public async Task PersistirLatidoAsync(int iIdOficina, string host, IEnumerable<OfiaAgenteEstado> cambios)
        {
            var cs = _config.GetConnectionString("EngramaCloudConnection");
            if (string.IsNullOrWhiteSpace(cs)) return;
            var json = JsonSerializer.Serialize(cambios.Select(a => new
            {
                codigo = a.vchCodigoAgente,
                zona = a.vchZonaActual,
                anim = a.vchEstadoAnimacion,
                pensamiento = a.nvchPensamientoActual,
                motivacion = a.iMotivacion
            }));
            try
            {
                await using var conn = new SqlConnection(cs);
                await conn.OpenAsync();
                await using var cmd = new SqlCommand("OFIA.spSaveOfiaLatidoOficina", conn) { CommandType = System.Data.CommandType.StoredProcedure };
                cmd.Parameters.AddWithValue("@iIdOficina", iIdOficina);
                cmd.Parameters.AddWithValue("@nvchHost", host ?? "");
                cmd.Parameters.AddWithValue("@nvchAgentesJson", json);
                await cmd.ExecuteNonQueryAsync();
                lock (_gate) _sqlActivo = true;
            }
            catch
            {
                lock (_gate) _sqlActivo = false;
            }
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
                return File.Exists(@"C:\AgenteConecta\OficinaIA\Oficina-IA-Conecta\cursor\puente\ejecutar_orden_cursor.py");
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
                vchZonaActual = "CUBICULO",
                vchEstadoAnimacion = "IDLE"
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
