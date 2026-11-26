using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Estado reactivo en vivo de Conecta Software Oficina (posiciones 3D, motivación gamer y anti-duplicados).
    /// </summary>
    public sealed class OficinaLiveStateService
    {
        private readonly object _gate = new();
        private long _eventoSeq = 1;
        private int _propuestaSeq = 1;

        public OfiaConfiguracion Configuracion { get; private set; } = new()
        {
            iIdConfiguracion = 1,
            nvchEmailPatron = string.Empty,
            nvchNombrePatron = "Alan (El Patrón)",
            nvchUrlPublicaAzure = "http://localhost:5180",
            bPatrullaGlobalActiva = true,
            bPersistenciaSqlActiva = false
        };

        public List<OfiaAgenteEstado> Agentes { get; } = CrearAgentesIniciales();
        public List<OfiaPropuesta> Propuestas { get; } = new();
        public List<OfiaEventoBitacora> Eventos { get; } = new();
        public ConcurrentDictionary<string, (int IdPropuesta, DateTime Expiracion, bool Usado)> TokensMemoria { get; } = new();
        public ConcurrentDictionary<string, int> MotivacionPorAgente { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> HuellasBloqueadas { get; } = new(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> TitulosBloqueados { get; } = new(StringComparer.OrdinalIgnoreCase);

        public OficinaLiveStateService()
        {
            foreach (var a in Agentes)
            {
                MotivacionPorAgente[a.vchCodigoAgente] = 96;
            }
            RegistrarEvento("agente-estratega-ia", "SISTEMA", "¡Bienvenido a Conecta Software Oficina! Tus 6 agentes y la Sala Gamer están listos.", 0);
        }

        public static (int X, int Y) CoordenadasDeZona(string zona, OfiaAgenteEstado agente, int offsetIdx = 0)
        {
            return (zona?.ToUpperInvariant()) switch
            {
                "OFICINA_PATRON" => (515 + (offsetIdx % 3) * 35, 96),
                "SALA_JUNTAS" => (505 + (offsetIdx % 3) * 44, 355 + (offsetIdx / 3) * 34),
                "SALA_VIDEOJUEGOS" => (362 + (offsetIdx % 3) * 36, 520 + (offsetIdx / 3) * 32),
                "CAFETERIA" => (355 + (offsetIdx % 2) * 34, 468),
                "SERVIDORES_SQL" => (625 + (offsetIdx % 2) * 46, 535),
                "WORKTREE_LAB" => (925, 520),
                _ => (agente.iCubiculoX, agente.iCubiculoY)
            };
        }

        public int ObtenerMotivacion(string codigoAgente, int valorBd = 95)
        {
            if (MotivacionPorAgente.TryGetValue(codigoAgente, out var m))
                return m;
            return valorBd > 0 ? valorBd : 95;
        }

        public void RegistrarHuellaBloqueada(string? huella, string? titulo)
        {
            lock (_gate)
            {
                if (!string.IsNullOrWhiteSpace(huella))
                    HuellasBloqueadas.Add(huella.Trim());
                if (!string.IsNullOrWhiteSpace(titulo))
                    TitulosBloqueados.Add(titulo.Trim());
            }
        }

        public bool EstaBloqueadaEnMemoria(string? huella, string? titulo)
        {
            lock (_gate)
            {
                if (!string.IsNullOrWhiteSpace(huella) && HuellasBloqueadas.Contains(huella.Trim()))
                    return true;
                if (!string.IsNullOrWhiteSpace(titulo) && TitulosBloqueados.Contains(titulo.Trim()))
                    return true;
                return false;
            }
        }

        public void ActualizarAgenteMemoria(
            string codigoAgente,
            string zona,
            string estadoAnimacion,
            string pensamiento,
            bool? autonomoActivo = null,
            int? intervaloMin = null,
            int tokensSumar = 0,
            bool actualizarPatrulla = false,
            int? nuevaMotivacion = null)
        {
            lock (_gate)
            {
                var ag = Agentes.FirstOrDefault(x => x.vchCodigoAgente.Equals(codigoAgente, StringComparison.OrdinalIgnoreCase));
                if (ag == null) return;

                if (!string.IsNullOrWhiteSpace(zona))
                {
                    ag.vchZonaActual = zona;
                    var (tx, ty) = CoordenadasDeZona(zona, ag, ag.iIdAgente);
                    ag.iPosX = tx;
                    ag.iPosY = ty;
                }

                if (!string.IsNullOrWhiteSpace(estadoAnimacion))
                    ag.vchEstadoAnimacion = estadoAnimacion;

                if (!string.IsNullOrWhiteSpace(pensamiento))
                    ag.nvchPensamientoActual = pensamiento;

                if (autonomoActivo.HasValue)
                    ag.bAutonomoActivo = autonomoActivo.Value;

                if (intervaloMin.HasValue && intervaloMin.Value >= 5)
                    ag.iMinutosIntervaloPatrulla = intervaloMin.Value;

                if (nuevaMotivacion.HasValue)
                {
                    var clamped = Math.Clamp(nuevaMotivacion.Value, 25, 100);
                    ag.iMotivacion = clamped;
                    MotivacionPorAgente[ag.vchCodigoAgente] = clamped;
                }
                else if (zona == "SALA_VIDEOJUEGOS")
                {
                    ag.iMotivacion = 100;
                    MotivacionPorAgente[ag.vchCodigoAgente] = 100;
                }

                ag.iTokensConsumidosHoy += Math.Max(0, tokensSumar);
                if (actualizarPatrulla)
                    ag.dtUltimaPatrulla = DateTime.UtcNow;

                ag.dtUltimoLatido = DateTime.UtcNow;

                if (!string.IsNullOrWhiteSpace(pensamiento))
                    RegistrarEventoInterno(ag, estadoAnimacion, pensamiento, 0);
            }
        }

        public void RegistrarEvento(string codigoAgente, string tipoEvento, string mensaje, int idPropuesta = 0)
        {
            lock (_gate)
            {
                var ag = Agentes.FirstOrDefault(x => x.vchCodigoAgente.Equals(codigoAgente, StringComparison.OrdinalIgnoreCase)) ?? Agentes[0];
                RegistrarEventoInterno(ag, tipoEvento, mensaje, idPropuesta);
            }
        }

        private void RegistrarEventoInterno(OfiaAgenteEstado ag, string tipoEvento, string mensaje, int idPropuesta)
        {
            Eventos.Insert(0, new OfiaEventoBitacora
            {
                iIdEvento = _eventoSeq++,
                iIdAgente = ag.iIdAgente,
                vchCodigoAgente = ag.vchCodigoAgente,
                nvchNombreAgente = ag.nvchNombreMostrar,
                vchColorAvatar = ag.vchColorAvatar,
                iIdPropuesta = idPropuesta,
                vchTipoEvento = tipoEvento,
                nvchMensajeCorto = mensaje,
                dtFecha = DateTime.UtcNow
            });

            if (Eventos.Count > 80)
                Eventos.RemoveRange(80, Eventos.Count - 80);
        }

        public (bool Ok, string Msg, int Id, string Folio) CrearPropuestaMemoria(
            string codigoAgente,
            string proyecto,
            string categoria,
            string severidad,
            string titulo,
            string resumen,
            string markdown,
            string rutaPlan,
            string huella,
            string tokenHash,
            bool ignorarDeduplicacion = false)
        {
            lock (_gate)
            {
                if (!ignorarDeduplicacion && (HuellasBloqueadas.Contains(huella) || TitulosBloqueados.Contains(titulo)))
                    return (false, "Propuesta omitida (ya registrada o rechazada previamente por el Patrón).", 0, string.Empty);

                var ag = Agentes.FirstOrDefault(x => x.vchCodigoAgente.Equals(codigoAgente, StringComparison.OrdinalIgnoreCase)) ?? Agentes[0];
                var id = _propuestaSeq++;
                var folio = $"CSO-{DateTime.Now:yyyyMMdd}-{id:0000}";

                var prop = new OfiaPropuesta
                {
                    iIdPropuesta = id,
                    vchFolio = folio,
                    iIdAgenteAutor = ag.iIdAgente,
                    vchCodigoAgente = ag.vchCodigoAgente,
                    nvchNombreAgente = ag.nvchNombreMostrar,
                    vchColorAvatar = ag.vchColorAvatar,
                    bValidadoPorEstratega = true,
                    nvchProyecto = proyecto,
                    vchCategoria = categoria,
                    vchSeveridad = severidad,
                    nvchTitulo = titulo,
                    nvchResumenEjecutivo = resumen,
                    nvchPlanMaestroMarkdown = markdown,
                    nvchRutaArchivoPlan = rutaPlan,
                    vchHuellaDeduplicacion = huella,
                    vchEstatus = "PENDIENTE_FIRMA_PATRON",
                    dtCreacion = DateTime.UtcNow
                };

                Propuestas.Insert(0, prop);
                HuellasBloqueadas.Add(huella);
                TitulosBloqueados.Add(titulo);

                if (!string.IsNullOrWhiteSpace(tokenHash))
                    TokensMemoria[tokenHash] = (id, DateTime.UtcNow.AddHours(72), false);

                RegistrarEventoInterno(ag, "CARPETA_PATRON", $"Dejó carpeta {folio} en la Oficina del Patrón: {titulo}", id);
                return (true, "Propuesta creada.", id, folio);
            }
        }

        public (bool Ok, string Msg, int IdPropuesta) AplicarDecisionMemoria(int idPropuesta, string decision, string nota, string tokenHash)
        {
            lock (_gate)
            {
                if (!string.IsNullOrWhiteSpace(tokenHash))
                {
                    if (!TokensMemoria.TryGetValue(tokenHash, out var tk) || tk.Usado || tk.Expiracion <= DateTime.UtcNow)
                        return (false, "Este enlace de correo ya fue utilizado o expiró.", 0);

                    idPropuesta = tk.IdPropuesta;
                    TokensMemoria[tokenHash] = (tk.IdPropuesta, tk.Expiracion, true);
                }

                var prop = Propuestas.FirstOrDefault(x => x.iIdPropuesta == idPropuesta);
                if (prop == null)
                    return (false, "No se encontró la propuesta.", 0);

                prop.vchEstatus = decision;
                prop.nvchNotaPatron = nota ?? string.Empty;
                prop.dtDecisionPatron = DateTime.UtcNow;

                if (!string.IsNullOrWhiteSpace(prop.vchHuellaDeduplicacion))
                    HuellasBloqueadas.Add(prop.vchHuellaDeduplicacion);
                if (!string.IsNullOrWhiteSpace(prop.nvchTitulo))
                    TitulosBloqueados.Add(prop.nvchTitulo);

                var ag = Agentes.FirstOrDefault(x => x.vchCodigoAgente == prop.vchCodigoAgente) ?? Agentes[0];
                RegistrarEventoInterno(ag, "DECISION_PATRON", $"El Patrón dictaminó '{decision}' sobre {prop.vchFolio}", prop.iIdPropuesta);
                return (true, "Decisión registrada.", prop.iIdPropuesta);
            }
        }

        public OfiaPropuesta? ReclamarColaMemoria(string hostBridge)
        {
            lock (_gate)
            {
                Configuracion.dtUltimaConexionBridge = DateTime.UtcNow;
                Configuracion.nvchHostBridge = hostBridge;

                var next = Propuestas.FirstOrDefault(x => x.vchEstatus == "APROBADO_EN_COLA");
                if (next == null) return null;

                next.vchEstatus = "PROGRAMANDO_WORKTREE";
                return next;
            }
        }

        public void ActualizarResultadoMemoria(int idPropuesta, string estatus, string rama, string rutaSql, bool exito, string resumen)
        {
            lock (_gate)
            {
                var prop = Propuestas.FirstOrDefault(x => x.iIdPropuesta == idPropuesta);
                if (prop == null) return;

                prop.vchEstatus = estatus;
                if (!string.IsNullOrWhiteSpace(rama)) prop.vchRamaGit = rama;
                if (!string.IsNullOrWhiteSpace(rutaSql)) prop.nvchRutaScriptSqlPendiente = rutaSql;
                prop.bCompilacionExitosa = exito;
                prop.nvchResumenEjecucion = resumen;
                if (estatus is "COMPILADO_LISTO" or "ERROR_COMPILACION")
                    prop.dtFinEjecucion = DateTime.UtcNow;
            }
        }

        private static List<OfiaAgenteEstado> CrearAgentesIniciales() => new()
        {
            new() { iIdAgente = 1, vchCodigoAgente = "agente-estratega-ia", nvchNombreMostrar = "Estratega IA", nvchRolCorto = "Arquitecto Principal & UX", vchColorAvatar = "#F59E0B", nvchProyectoObjetivo = "Transversal", nvchRutaRepositorio = @"D:\Proyectos", vchZonaActual = "CUBICULO", iCubiculoX = 550, iCubiculoY = 215, iPosX = 550, iPosY = 215, iMotivacion = 98, vchEstadoAnimacion = "TYPING", nvchPensamientoActual = "Diseñando mejoras empresariales y UX nivel pro..." },
            new() { iIdAgente = 2, vchCodigoAgente = "agente-geoconecta", nvchNombreMostrar = "Ing. GeoConecta", nvchRolCorto = "Telemetría GPS & Flotillas", vchColorAvatar = "#10B981", nvchProyectoObjetivo = "GeoConecta", nvchRutaRepositorio = @"D:\Proyectos\GeoConecta", vchEsquemaObjetivo = "GCIA", vchZonaActual = "CUBICULO", iCubiculoX = 175, iCubiculoY = 215, iPosX = 175, iPosY = 215, iMotivacion = 95, vchEstadoAnimacion = "TYPING", nvchPensamientoActual = "Vigilando multi-tenancy y SPs en esquema GCIA..." },
            new() { iIdAgente = 3, vchCodigoAgente = "agente-conectanegocios", nvchNombreMostrar = "Ing. Negocios", nvchRolCorto = "Multi-Cliente .NET 9", vchColorAvatar = "#3B82F6", nvchProyectoObjetivo = "ConectaNegocios", nvchRutaRepositorio = @"D:\Proyectos\ConectaNegocios", vchEsquemaObjetivo = "CNIA", vchZonaActual = "CUBICULO", iCubiculoX = 175, iCubiculoY = 365, iPosX = 175, iPosY = 365, iMotivacion = 94, vchEstadoAnimacion = "TYPING", nvchPensamientoActual = "Auditando sincronía de contratos API y 5 clientes en CNIA..." },
            new() { iIdAgente = 4, vchCodigoAgente = "agente-conectalanding", nvchNombreMostrar = "Esp. Landing CRO", nvchRolCorto = "Marketing, SEO & Web", vchColorAvatar = "#EC4899", nvchProyectoObjetivo = "Repo Conecta Negocios Landing", nvchRutaRepositorio = @"D:\Proyectos\Repo Conecta Negocios Landing", vchZonaActual = "CUBICULO", iCubiculoX = 175, iCubiculoY = 515, iPosX = 175, iPosY = 515, iMotivacion = 97, vchEstadoAnimacion = "TYPING", nvchPensamientoActual = "Analizando embudo de conversión, SEO y velocidad web..." },
            new() { iIdAgente = 5, vchCodigoAgente = "agente-santiagoia", nvchNombreMostrar = "Ing. SantiagoIA", nvchRolCorto = "Gobierno Digital & IA", vchColorAvatar = "#8B5CF6", nvchProyectoObjetivo = "SANTIAGOIA", nvchRutaRepositorio = @"D:\Proyectos\SANTIAGOIA", vchEsquemaObjetivo = "SCIA", vchZonaActual = "CUBICULO", iCubiculoX = 925, iCubiculoY = 215, iPosX = 925, iPosY = 215, iMotivacion = 93, vchEstadoAnimacion = "TYPING", nvchPensamientoActual = "Revisando trámites ciudadanos, scrapers y esquema SCIA..." },
            new() { iIdAgente = 6, vchCodigoAgente = "agente-qa-e2e", nvchNombreMostrar = "Inspector QA E2E", nvchRolCorto = "Playwright & e2e-admin", vchColorAvatar = "#EF4444", nvchProyectoObjetivo = "Test Proyecto", nvchRutaRepositorio = @"D:\Proyectos\Test Proyecto", vchZonaActual = "CUBICULO", iCubiculoX = 925, iCubiculoY = 365, iPosX = 925, iPosY = 365, iMotivacion = 96, vchEstadoAnimacion = "TYPING", nvchPensamientoActual = "Verificando cobertura de suites E2E Playwright..." }
        };
    }
}
