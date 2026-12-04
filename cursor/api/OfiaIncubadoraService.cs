using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using OficinaIA.Share.Objects.OficinaModulo;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Motor del Departamento de Incubación Dual ('agente-incubadora' + 'agente-frontend-maui'):
    /// 1) Conduce entrevistas interactivas paso a paso con Dirección registrando el Acta Constitutiva en vivo.
    /// 2) Ejecuta Scaffolding determinista desde PlantillaPWA (.Share + .API + .PWA Admin) + Triada Multiplataforma
    ///    estilo SANTIAGOIA (.SharedUI + .Client Web WASM + .Mobile .NET MAUI Blazor Hybrid).
    /// 3) Inicializa Git, Worktrees permanentes aislados, valida dotnet build (0 errores), crea scripts SQL fundacionales
    ///    en solo lectura, registra subagentes en Antigravity/Cursor y calcula coordenadas procedurales 3D/2D del nuevo cuarto.
    /// </summary>
    internal static class OfiaIncubadoraService
    {
        private static readonly object _fileLock = new();
        private static readonly JsonSerializerOptions _jsonOpts = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private static readonly string[] EsquemasReservados = { "DBO", "SYS", "GUEST", "INFORMATION_SCHEMA", "GCIA", "CNIA", "SCIA", "OFIA", "CCIA" };
        private static readonly string[] PaletaColores = { "#0EA5E9", "#10B981", "#F59E0B", "#EC4899", "#8B5CF6", "#14B8A6", "#F97316", "#6366F1" };

        private sealed class RegistroProyectosManifest
        {
            public int version { get; set; } = 1;
            public List<RegistroProyectoItem> proyectos { get; set; } = new();
        }

        private sealed class RegistroProyectoItem
        {
            public string slug { get; set; } = string.Empty;
            public string nombreProyecto { get; set; } = string.Empty;
            public string esquemaSql { get; set; } = string.Empty;
            public string agenteBackend { get; set; } = string.Empty;
            public string agenteFrontend { get; set; } = string.Empty;
            public string rutaRepoAlan { get; set; } = string.Empty;
            public string rutaRepoMagdaleno { get; set; } = string.Empty;
            public string carpetaSql { get; set; } = string.Empty;
        }

        private static string CarpetaIncubadora(int oficina) =>
            Path.Combine(OfiaPcLocal.Planes(oficina), "_incubadora");

        private static string ArchivoDepartamentos(int oficina) =>
            Path.Combine(CarpetaIncubadora(oficina), "departamentos.json");

        private static string ArchivoSesiones(int oficina) =>
            Path.Combine(CarpetaIncubadora(oficina), "sesiones.json");

        private static List<OfiaDepartamentoProyecto>? _cacheDeptos;
        private static DateTime _cacheDeptosExpiraUtc = DateTime.MinValue;
        private static List<OfiaSesionIncubacion>? _cacheSesiones;
        private static DateTime _cacheSesionesExpiraUtc = DateTime.MinValue;

        public static void InvalidarCacheIncubadora()
        {
            lock (_fileLock)
            {
                _cacheDeptos = null;
                _cacheDeptosExpiraUtc = DateTime.MinValue;
                _cacheSesiones = null;
                _cacheSesionesExpiraUtc = DateTime.MinValue;
            }
        }

        public static List<OfiaDepartamentoProyecto> ObtenerDepartamentos(IConfiguration config)
        {
            lock (_fileLock)
            {
                if (_cacheDeptos != null && DateTime.UtcNow < _cacheDeptosExpiraUtc)
                    return _cacheDeptos.ToList();
            }

            var ofi = OfiaPcLocal.Id(config);
            var lista = LeerJsonSeguro<List<OfiaDepartamentoProyecto>>(ArchivoDepartamentos(ofi)) ?? new List<OfiaDepartamentoProyecto>();
            var cs = OfiaCampusSql.Cadena(config);
            if (!string.IsNullOrWhiteSpace(cs))
            {
                try
                {
                    var sqlList = LeerDepartamentosSql(cs!);
                    foreach (var d in sqlList)
                    {
                        var idx = lista.FindIndex(x => string.Equals(x.vchSlug, d.vchSlug, StringComparison.OrdinalIgnoreCase));
                        if (idx >= 0) lista[idx] = d;
                        else lista.Add(d);
                    }
                }
                catch { }
            }
            var activos = lista.Where(d => d.bActivo).OrderBy(d => d.iIdDepartamento).ToList();
            lock (_fileLock)
            {
                _cacheDeptos = activos;
                _cacheDeptosExpiraUtc = DateTime.UtcNow.AddSeconds(30);
            }
            return activos.ToList();
        }

        public static List<OfiaSesionIncubacion> ObtenerSesiones(IConfiguration config)
        {
            lock (_fileLock)
            {
                if (_cacheSesiones != null && DateTime.UtcNow < _cacheSesionesExpiraUtc)
                    return _cacheSesiones.ToList();
            }
            var ofi = OfiaPcLocal.Id(config);
            var lista = LeerJsonSeguro<List<OfiaSesionIncubacion>>(ArchivoSesiones(ofi)) ?? new List<OfiaSesionIncubacion>();
            var ordenadas = lista.OrderByDescending(s => s.dtActualizacion).Take(25).ToList();
            lock (_fileLock)
            {
                _cacheSesiones = ordenadas;
                _cacheSesionesExpiraUtc = DateTime.UtcNow.AddSeconds(15);
            }
            return ordenadas.ToList();
        }

        public static async Task<OfiaSesionIncubacion> IniciarSesionAsync(
            IConfiguration config,
            int idOficinaSolicitante,
            string ideaInicial,
            IList<OfiaAdjuntoInput>? adjuntos)
        {
            var ofiLocal = OfiaPcLocal.Id(config);
            var ofiSede = idOficinaSolicitante is 1 or 2 ? idOficinaSolicitante : ofiLocal;
            var sesiones = LeerJsonSeguro<List<OfiaSesionIncubacion>>(ArchivoSesiones(ofiLocal)) ?? new List<OfiaSesionIncubacion>();
            var nextId = sesiones.Count == 0 ? 1 : sesiones.Max(s => s.iIdSesion) + 1;
            var folio = $"INC-{DateTime.Now:yyyyMMdd}-{nextId:000}";

            var archivosImg = await OfiaAdjuntoService.GuardarAdjuntosAsync(
                config, ofiLocal, 0, folio, 0, ofiSede, adjuntos);

            var ideaLimpia = (ideaInicial ?? string.Empty).Trim();
            var nombreSugerido = InferirNombrePascal(ideaLimpia);
            var slugSugerido = CrearSlug(nombreSugerido);
            var esquemaSugerido = await SugerirEsquemaSqlLibreAsync(config, nombreSugerido);
            var colorSugerido = PaletaColores[(nextId - 1) % PaletaColores.Length];

            var acta = new OfiaActaProyecto
            {
                nvchNombreProyecto = nombreSugerido,
                vchSlug = slugSugerido,
                nvchPropositoNegocio = string.IsNullOrWhiteSpace(ideaLimpia) ? "Nuevo producto SaaS empresarial en ecosistema Conecta" : ideaLimpia,
                vchEsquemaSql = esquemaSugerido,
                vchColorHex = colorSugerido,
                bIncluyeFrontendMaui = true,
                iIdOficinaSede = ofiSede,
                ModulosMvp = InferirModulosIniciales(ideaLimpia),
                Integraciones = new List<string> { "JWT + PBKDF2", "SharedUI + MAUI Blazor Hybrid" }
            };

            if (!string.IsNullOrWhiteSpace(ideaLimpia))
                acta.BitacoraDecisiones.Add($"[Etapa 1] Idea raíz registrada: {Recortar(ideaLimpia, 140)}");

            var sesion = new OfiaSesionIncubacion
            {
                iIdSesion = nextId,
                vchFolioIncubacion = folio,
                iIdOficinaSolicitante = ofiSede,
                nvchTituloIdea = string.IsNullOrWhiteSpace(nombreSugerido) ? "Nuevo Proyecto en Incubación" : nombreSugerido,
                vchEstatus = "ENTREVISTA_ACTIVA",
                iEtapaActual = string.IsNullOrWhiteSpace(ideaLimpia) ? 1 : 2,
                Acta = acta,
                dtCreacion = DateTime.UtcNow,
                dtActualizacion = DateTime.UtcNow
            };

            if (!string.IsNullOrWhiteSpace(ideaLimpia) || archivosImg.Count > 0)
            {
                sesion.Mensajes.Add(new OfiaMensajeIncubacion
                {
                    vchEmisor = "PATRON",
                    nvchNombreEmisor = ofiSede == 2 ? "Magdaleno" : "Alan",
                    nvchTexto = string.IsNullOrWhiteSpace(ideaLimpia) ? "(Boceto visual inicial adjunto)" : ideaLimpia,
                    ArchivosAdjuntos = archivosImg,
                    dtFecha = DateTime.UtcNow
                });
            }

            if (sesion.iEtapaActual == 1)
            {
                sesion.Mensajes.Add(new OfiaMensajeIncubacion
                {
                    vchEmisor = "AGENTE_BACK",
                    nvchNombreEmisor = "Arq. Incubadora Back",
                    nvchTexto = "Bienvenido al Departamento de Creación de Proyectos. Aquí trabajamos juntos **Arq. Incubadora Back** (`PlantillaPWA` + SQL + API) y **Arq. Frontend & MAUI** (`SharedUI` + Web + App Móvil).\n\n**Pregunta 1 de 6 (Visión y Nombre):** ¿Qué problema va a resolver este nuevo sistema, para qué tipo de clientes/usuarios es y cómo te gustaría llamarlo?",
                    OpcionesRapidas = new List<string>
                    {
                        "ConectaCRM — Seguimiento comercial, prospectos, cotizaciones y clientes",
                        "ConectaRH — Control de personal, asistencia, nómina e incidencias",
                        "ConectaCitas — Agenda inteligente, reservas de clientes y recordatorios",
                        "ConectaInventario — Almacenes, entradas/salidas, compras y códigos QR"
                    },
                    dtFecha = DateTime.UtcNow
                });
            }
            else
            {
                sesion.Mensajes.Add(ConstruirPreguntaEtapa2(acta));
            }

            sesiones.Add(sesion);
            GuardarJsonSeguro(ArchivoSesiones(ofiLocal), sesiones);
            InvalidarCacheIncubadora();
            await SincronizarSesionSqlOpcionalAsync(config, sesion);
            return sesion;
        }

        public static async Task<(bool Ok, string Mensaje, OfiaSesionIncubacion? Sesion)> ResponderTurnoAsync(
            IConfiguration config,
            int iIdSesion,
            string respuestaUsuario,
            IList<OfiaAdjuntoInput>? adjuntos)
        {
            var ofiLocal = OfiaPcLocal.Id(config);
            var sesiones = LeerJsonSeguro<List<OfiaSesionIncubacion>>(ArchivoSesiones(ofiLocal)) ?? new List<OfiaSesionIncubacion>();
            var sesion = sesiones.FirstOrDefault(s => s.iIdSesion == iIdSesion);
            if (sesion == null)
                return (false, "No se encontró la sesión de incubación.", null);

            var resp = (respuestaUsuario ?? string.Empty).Trim();
            var tieneImg = adjuntos != null && adjuntos.Count > 0;
            if (resp.Length < 1 && !tieneImg)
                return (false, "Selecciona una opción rápida, escribe tu respuesta o pega una captura con Ctrl+V.", sesion);

            var archivosImg = await OfiaAdjuntoService.GuardarAdjuntosAsync(
                config, ofiLocal, 0, sesion.vchFolioIncubacion, 0, sesion.iIdOficinaSolicitante, adjuntos);

            sesion.Mensajes.Add(new OfiaMensajeIncubacion
            {
                vchEmisor = "PATRON",
                nvchNombreEmisor = sesion.iIdOficinaSolicitante == 2 ? "Magdaleno" : "Alan",
                nvchTexto = string.IsNullOrWhiteSpace(resp) ? "(Captura/boceto adjunto)" : resp,
                ArchivosAdjuntos = archivosImg,
                dtFecha = DateTime.UtcNow
            });

            await ProcesarDecisionPorEtapaAsync(config, sesion, resp);
            sesion.dtActualizacion = DateTime.UtcNow;

            GuardarJsonSeguro(ArchivoSesiones(ofiLocal), sesiones);
            InvalidarCacheIncubadora();
            await SincronizarSesionSqlOpcionalAsync(config, sesion);
            return (true, "Decisión registrada en el Acta Constitutiva.", sesion);
        }

        public static async Task<(bool Ok, string Mensaje, OfiaSesionIncubacion? Sesion)> ActualizarActaManualAsync(
            IConfiguration config,
            int iIdSesion,
            OfiaActaProyecto nuevaActa)
        {
            var ofiLocal = OfiaPcLocal.Id(config);
            var sesiones = LeerJsonSeguro<List<OfiaSesionIncubacion>>(ArchivoSesiones(ofiLocal)) ?? new List<OfiaSesionIncubacion>();
            var sesion = sesiones.FirstOrDefault(s => s.iIdSesion == iIdSesion);
            if (sesion == null)
                return (false, "No se encontró la sesión de incubación.", null);

            nuevaActa.nvchNombreProyecto = LimpiarPascal(nuevaActa.nvchNombreProyecto);
            nuevaActa.vchSlug = CrearSlug(nuevaActa.nvchNombreProyecto);
            nuevaActa.vchEsquemaSql = LimpiarEsquema(nuevaActa.vchEsquemaSql, nuevaActa.nvchNombreProyecto);
            nuevaActa.BitacoraDecisiones.Add($"[Edición Directa] Acta actualizada manualmente ({nuevaActa.nvchNombreProyecto} · {nuevaActa.vchEsquemaSql}).");

            sesion.Acta = nuevaActa;
            if (!string.IsNullOrWhiteSpace(nuevaActa.nvchNombreProyecto))
                sesion.nvchTituloIdea = nuevaActa.nvchNombreProyecto;
            sesion.dtActualizacion = DateTime.UtcNow;

            GuardarJsonSeguro(ArchivoSesiones(ofiLocal), sesiones);
            InvalidarCacheIncubadora();
            await SincronizarSesionSqlOpcionalAsync(config, sesion);
            return (true, "Acta Constitutiva actualizada.", sesion);
        }

        private static async Task ProcesarDecisionPorEtapaAsync(
            IConfiguration config,
            OfiaSesionIncubacion sesion,
            string resp)
        {
            var acta = sesion.Acta;
            switch (sesion.iEtapaActual)
            {
                case 1:
                {
                    var nombre = InferirNombrePascal(resp);
                    if (string.IsNullOrWhiteSpace(nombre)) nombre = "ConectaNuevo";
                    acta.nvchNombreProyecto = nombre;
                    acta.vchSlug = CrearSlug(nombre);
                    acta.nvchPropositoNegocio = resp;
                    acta.vchEsquemaSql = await SugerirEsquemaSqlLibreAsync(config, nombre);
                    acta.ModulosMvp = InferirModulosIniciales(resp);
                    acta.BitacoraDecisiones.Add($"[Etapa 1 · Dominio] Proyecto `{nombre}` ({acta.vchEsquemaSql}): {Recortar(resp, 120)}");
                    sesion.nvchTituloIdea = nombre;
                    sesion.iEtapaActual = 2;
                    sesion.Mensajes.Add(ConstruirPreguntaEtapa2(acta));
                    break;
                }
                case 2:
                {
                    if (resp.Contains("Single", StringComparison.OrdinalIgnoreCase) || resp.Contains("Única", StringComparison.OrdinalIgnoreCase) || resp.Contains("Intern", StringComparison.OrdinalIgnoreCase))
                        acta.vchTipoTenancy = "Single-Tenant Interno";
                    else if (resp.Contains("Sucursal", StringComparison.OrdinalIgnoreCase))
                        acta.vchTipoTenancy = "Multi-Cliente + Multi-Sucursal (iIdCliente + iIdSucursal)";
                    else
                        acta.vchTipoTenancy = "Multi-Cliente SaaS (iIdCliente aislado)";

                    if (resp.Contains("rol", StringComparison.OrdinalIgnoreCase) || resp.Contains(','))
                        acta.nvchRolesAcceso = Recortar(resp, 140);

                    acta.BitacoraDecisiones.Add($"[Etapa 2 · Aislamiento y Roles] {acta.vchTipoTenancy} | Roles: {acta.nvchRolesAcceso}");
                    sesion.iEtapaActual = 3;
                    sesion.Mensajes.Add(new OfiaMensajeIncubacion
                    {
                        vchEmisor = "AGENTE_BACK",
                        nvchNombreEmisor = "Arq. Incubadora Back",
                        nvchTexto = $"Registrado: **{acta.vchTipoTenancy}**.\n\n**Pregunta 3 de 6 (Esquema SQL y Color del Cuarto 3D):** Verifiqué la base de datos en solo lectura y el esquema de 4 letras **`{acta.vchEsquemaSql}`** está 100% libre. ¿Confirmamos `{acta.vchEsquemaSql}` o prefieres otras iniciales y algún color especial para el nuevo cuarto del departamento?",
                        OpcionesRapidas = new List<string>
                        {
                            $"Confirmar esquema {acta.vchEsquemaSql} y color Azul Cian (#0EA5E9)",
                            $"Confirmar esquema {acta.vchEsquemaSql} y color Esmeralda (#10B981)",
                            $"Confirmar esquema {acta.vchEsquemaSql} y color Violeta Real (#8B5CF6)",
                            $"Confirmar esquema {acta.vchEsquemaSql} y color Ámbar Ejecutivo (#F59E0B)"
                        },
                        dtFecha = DateTime.UtcNow
                    });
                    break;
                }
                case 3:
                {
                    var mHex = Regex.Match(resp, @"#[0-9A-Fa-f]{6}");
                    if (mHex.Success) acta.vchColorHex = mHex.Value.ToUpperInvariant();
                    var mEsq = Regex.Match(resp, @"\b([A-Z]{2,5}IA)\b");
                    if (mEsq.Success && !EsquemasReservados.Contains(mEsq.Groups[1].Value.ToUpperInvariant()))
                        acta.vchEsquemaSql = mEsq.Groups[1].Value.ToUpperInvariant();

                    acta.BitacoraDecisiones.Add($"[Etapa 3 · Esquema e Identidad] Esquema SQL `{acta.vchEsquemaSql}` · Color de sala `{acta.vchColorHex}`");
                    sesion.iEtapaActual = 4;
                    var modsSugeridos = string.Join(", ", acta.ModulosMvp);
                    sesion.Mensajes.Add(new OfiaMensajeIncubacion
                    {
                        vchEmisor = "AGENTE_BACK",
                        nvchNombreEmisor = "Arq. Incubadora Back",
                        nvchTexto = $"Perfecto, queda reservado el esquema **`[{acta.vchEsquemaSql}]`**.\n\n**Pregunta 4 de 6 (Módulos y Tablas Fundacionales MVP):** Con base en tu idea propongo nacer con estos módulos base: **{modsSugeridos}**. ¿Los dejamos así o qué módulos/tablas específicas quieres agregar o quitar para su primer script SQL y Plan Maestro?",
                        OpcionesRapidas = new List<string>
                        {
                            $"Confirmar esos módulos iniciales ({modsSugeridos})",
                            "Agregar además Dashboard de KPIs, Reportes Excel/PDF y Bitácora de Auditoría",
                            "Agregar módulo de Notificaciones por Correo/WhatsApp y Configuración por Cliente"
                        },
                        dtFecha = DateTime.UtcNow
                    });
                    break;
                }
                case 4:
                {
                    if (!resp.StartsWith("Confirmar esos", StringComparison.OrdinalIgnoreCase))
                    {
                        var extras = ExtraerListaSeparada(resp);
                        foreach (var ex in extras)
                        {
                            if (!acta.ModulosMvp.Contains(ex, StringComparer.OrdinalIgnoreCase))
                                acta.ModulosMvp.Add(ex);
                        }
                    }
                    acta.BitacoraDecisiones.Add($"[Etapa 4 · Módulos MVP] {string.Join(", ", acta.ModulosMvp)}");
                    sesion.iEtapaActual = 5;
                    sesion.Mensajes.Add(new OfiaMensajeIncubacion
                    {
                        vchEmisor = "AGENTE_FRONT",
                        nvchNombreEmisor = "Arq. Frontend & MAUI",
                        nvchTexto = $"¡Hola! Aquí entra **Arq. Frontend & MAUI**. Además del Backend y la PWA Administrativa (`{acta.nvchNombreProyecto}.PWA`), **Pregunta 5 de 6 (Arquitectura Frontend y App Móvil):**\n\n¿Quieres que nazca de una vez con nuestra arquitectura **`SharedUI + Web Client + App Móvil .NET MAUI`** (igual que `SANTIAGOIA`, donde con **una sola modificación en `SharedUI` ya tienes lista la Web de clientes y la App Android/iOS**) o solo requerirá el panel administrativo interno?",
                        OpcionesRapidas = new List<string>
                        {
                            "Sí: Ecosistema Completo (Admin PWA + SharedUI + Web Client + App Móvil MAUI) con 2 agentes",
                            "Sí: Ecosistema Completo + Azure Blob Storage + Correos Brevo + Copiloto IA",
                            "Solo Backend + PWA Administrativa interna (1 agente Backend/Admin)"
                        },
                        dtFecha = DateTime.UtcNow
                    });
                    break;
                }
                case 5:
                {
                    acta.bIncluyeFrontendMaui = !resp.Contains("Solo Backend", StringComparison.OrdinalIgnoreCase);
                    if (resp.Contains("Blob", StringComparison.OrdinalIgnoreCase))
                        AgregarUnico(acta.Integraciones, "Azure Blob Storage");
                    if (resp.Contains("Brevo", StringComparison.OrdinalIgnoreCase) || resp.Contains("Correo", StringComparison.OrdinalIgnoreCase))
                        AgregarUnico(acta.Integraciones, "Correos SMTP Brevo");
                    if (resp.Contains("IA", StringComparison.OrdinalIgnoreCase) || resp.Contains("Gemini", StringComparison.OrdinalIgnoreCase))
                        AgregarUnico(acta.Integraciones, "Copiloto Gemini IA");
                    if (resp.Contains("Worker", StringComparison.OrdinalIgnoreCase) || resp.Contains("GPS", StringComparison.OrdinalIgnoreCase))
                        acta.bTieneWorker = true;

                    var arqTxt = acta.bIncluyeFrontendMaui
                        ? "Suite Doble: PlantillaPWA Admin + Triada SharedUI / Web Client / Mobile MAUI (2 agentes)"
                        : "Backoffice Puro: PlantillaPWA Admin + API (1 agente)";
                    acta.BitacoraDecisiones.Add($"[Etapa 5 · Frontend y Móvil] {arqTxt}");
                    sesion.iEtapaActual = 6;
                    sesion.vchEstatus = "LISTA_PARA_FUNDAR";
                    sesion.Mensajes.Add(new OfiaMensajeIncubacion
                    {
                        vchEmisor = "AGENTE_FRONT",
                        nvchNombreEmisor = "Arq. Frontend & MAUI",
                        nvchTexto = $"Excelente decisión: **{arqTxt}**.\n\n**Pregunta 6 de 6 (Sede del Nuevo Cuarto Departamental en la Oficina 3D):** ¿Construimos la nueva sala departamental de **{acta.nvchNombreProyecto}** en el ala de la **Oficina de Alan** o en la **Oficina de Magdaleno**? También ya puedes revisar toda tu **Acta Constitutiva** en el panel derecho y pulsar **Fundar Proyecto y Construir Departamento** cuando gustes.",
                        OpcionesRapidas = new List<string>
                        {
                            "Construir el nuevo departamento en la Oficina de Alan (D:\\Proyectos)",
                            "Construir el nuevo departamento en la Oficina de Magdaleno (C:\\AgenteConecta)"
                        },
                        dtFecha = DateTime.UtcNow
                    });
                    break;
                }
                default:
                {
                    if (resp.Contains("Magdaleno", StringComparison.OrdinalIgnoreCase))
                        acta.iIdOficinaSede = 2;
                    else if (resp.Contains("Alan", StringComparison.OrdinalIgnoreCase))
                        acta.iIdOficinaSede = 1;
                    else
                        acta.BitacoraDecisiones.Add($"[Nota Adicional] {Recortar(resp, 150)}");

                    sesion.vchEstatus = "LISTA_PARA_FUNDAR";
                    var duenoSede = acta.iIdOficinaSede == 2 ? "Magdaleno (`C:\\AgenteConecta`)" : "Alan (`D:\\Proyectos`)";
                    sesion.Mensajes.Add(new OfiaMensajeIncubacion
                    {
                        vchEmisor = "AGENTE_BACK",
                        nvchNombreEmisor = "Arq. Incubadora Back",
                        nvchTexto = $"Todo listo en el **Acta Constitutiva**:\n- **Proyecto:** `{acta.nvchNombreProyecto}` (Esquema `[{acta.vchEsquemaSql}]`)\n- **Arquitectura:** {(acta.bIncluyeFrontendMaui ? "`Share + API + PWA Admin + SharedUI + Web Client + Mobile MAUI` (Suite Doble con 2 Agentes)" : "`Share + API + PWA Admin` (1 Agente)")}\n- **Sede 3D:** Ala de {duenoSede}\n\nPulsa el botón verde **Fundar Proyecto y Construir Departamento** a la derecha para crear el repositorio, sus worktrees permanentes, su script SQL fundacional y su nuevo cuarto en la oficina.",
                        OpcionesRapidas = new List<string>(),
                        dtFecha = DateTime.UtcNow
                    });
                    break;
                }
            }
        }

        private static OfiaMensajeIncubacion ConstruirPreguntaEtapa2(OfiaActaProyecto acta) => new()
        {
            vchEmisor = "AGENTE_BACK",
            nvchNombreEmisor = "Arq. Incubadora Back",
            nvchTexto = $"Excelente idea. Pre-registré en el Acta a la derecha el nombre tentativo **`{acta.nvchNombreProyecto}`** (puedes editarlo ahí mismo si prefieres otro).\n\n**Pregunta 2 de 6 (Modelo de Clientes y Roles):** ¿Cómo funcionará el acceso en `{acta.nvchNombreProyecto}`? ¿Será un SaaS donde le vendes el sistema a varios clientes aislados (`iIdCliente` como hicimos en GeoConecta) o será para una sola empresa interna?",
            OpcionesRapidas = new List<string>
            {
                "Multi-Cliente SaaS con aislamiento estricto por iIdCliente (SuperAdmin + AdminCliente + Operativo)",
                "Multi-Cliente y Multi-Sucursal (iIdCliente + iIdSucursal)",
                "Instancia Única Interna para una sola organización"
            },
            dtFecha = DateTime.UtcNow
        };

        /// <summary>
        /// Ceremonia de Fundación Determinista:
        /// Clona PlantillaPWA (+ genera SharedUI/Client/Mobile MAUI si aplica), inicializa Git + Worktrees,
        /// valida dotnet build 0 errores, genera SQL fundacional Read-Only, registra subagentes y construye el cuarto 3D/2D.
        /// </summary>
        public static async Task<(bool Ok, string Mensaje, OfiaDepartamentoProyecto? Departamento, List<OfiaAgenteEstado> NuevosAgentes)> FundarDepartamentoAsync(
            IConfiguration config,
            int iIdSesion,
            OfiaActaProyecto? overrideActa,
            CancellationToken ct = default)
        {
            var ofiLocal = OfiaPcLocal.Id(config);
            var sesiones = LeerJsonSeguro<List<OfiaSesionIncubacion>>(ArchivoSesiones(ofiLocal)) ?? new List<OfiaSesionIncubacion>();
            var sesion = sesiones.FirstOrDefault(s => s.iIdSesion == iIdSesion);
            if (sesion == null)
                return (false, "No se encontró la sesión de incubación indicada.", null, new List<OfiaAgenteEstado>());

            if (overrideActa != null)
                sesion.Acta = overrideActa;

            var acta = sesion.Acta;
            var pascal = LimpiarPascal(acta.nvchNombreProyecto);
            if (pascal.Length < 3)
                return (false, "Define un nombre válido para el proyecto en el Acta Constitutiva (ej. ConectaCRM).", null, new List<OfiaAgenteEstado>());

            var slug = CrearSlug(pascal);
            var esquema = LimpiarEsquema(acta.vchEsquemaSql, pascal);
            acta.nvchNombreProyecto = pascal;
            acta.vchSlug = slug;
            acta.vchEsquemaSql = esquema;

            var existentes = ObtenerDepartamentos(config);
            if (existentes.Any(d => string.Equals(d.vchSlug, slug, StringComparison.OrdinalIgnoreCase)))
                return (false, $"Ya existe un departamento registrado con el código '{slug}'. Elige otro nombre en el Acta.", null, new List<OfiaAgenteEstado>());

            var ofiSede = acta.iIdOficinaSede is 1 or 2 ? acta.iIdOficinaSede : ofiLocal;
            var raizLocal = ofiLocal == 2 ? @"C:\AgenteConecta\Conecta" : @"D:\Proyectos";
            var repoDestino = Path.Combine(raizLocal, pascal);
            if (Directory.Exists(repoDestino))
            {
                // Si solo quedó un intento fallido previo (únicamente carpeta .git sin archivos de proyecto), limpiarlo de forma segura
                var entradasReales = Directory.EnumerateFileSystemEntries(repoDestino)
                    .Where(e => !string.Equals(Path.GetFileName(e), ".git", StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (entradasReales.Count > 0)
                    return (false, $"La carpeta `{repoDestino}` ya existe en disco con código activo. Usa un nombre nuevo para no sobrescribir un proyecto existente.", null, new List<OfiaAgenteEstado>());

                EliminarDirectorioSeguro(repoDestino);
            }

            var plantillaOrigen = BuscarPlantillaTemplatePwa(ofiLocal);
            if (plantillaOrigen == null)
                return (false, "No se encontró `PlantillaPWA\\TemplatePWA` en esta estación para clonar la arquitectura base.", null, new List<OfiaAgenteEstado>());

            var ordenGlobal = existentes.Count + 1;
            var puertoApi = 5310 + (ordenGlobal * 10);
            var puertoPwaAdmin = puertoApi + 1;
            var puertoClientWeb = puertoApi + 2;

            var raizWorktrees = ofiLocal == 2 ? @"C:\AgenteConecta\.worktrees" : @"D:\Proyectos\.worktrees";
            var codigoAgBack = $"agente-{slug}";
            var codigoAgFront = acta.bIncluyeFrontendMaui ? $"agente-{slug}-front" : "";
            var wtBack = Path.Combine(raizWorktrees, codigoAgBack);
            var wtFront = acta.bIncluyeFrontendMaui ? Path.Combine(raizWorktrees, codigoAgFront) : "";

            try
            {
                // 1) Clonar TemplatePWA -> {repoDestino}\{pascal}\{pascal}.Share, .API, .PWA
                var slnDir = Path.Combine(repoDestino, pascal);
                Directory.CreateDirectory(slnDir);
                ClonarYRenombrarTemplatePwa(plantillaOrigen, repoDestino, slnDir, pascal, esquema, puertoApi, puertoPwaAdmin, puertoClientWeb);

                // 2) Si incluye Frontend Multiplataforma (SharedUI + Client + Mobile MAUI al estilo SANTIAGOIA), generarlo
                var tfmDetectado = DetectarTargetFramework(Path.Combine(slnDir, $"{pascal}.Share", $"{pascal}.Share.csproj"));
                if (acta.bIncluyeFrontendMaui)
                {
                    GenerarTriadaFrontendMaui(slnDir, pascal, slug, tfmDetectado, puertoApi, puertoClientWeb, acta);
                }

                // 3) Crear docs/agentes/handoff-ui.md y README.md del nuevo proyecto
                EscribirDocumentacionInicialProyecto(repoDestino, pascal, esquema, acta, puertoApi, puertoPwaAdmin, puertoClientWeb);

                // 4) Inicializar Git + Commit fundacional + Worktrees permanentes aislados
                await EjecutarProcesoAsync("git", new[] { "init", "-b", "main" }, repoDestino, 20, ct);
                await EjecutarProcesoAsync("git", new[] { "config", "user.email", "incubadora@conectasoftware.com" }, repoDestino, 10, ct);
                await EjecutarProcesoAsync("git", new[] { "config", "user.name", "Incubadora Conecta IA" }, repoDestino, 10, ct);
                await EjecutarProcesoAsync("git", new[] { "add", "-A" }, repoDestino, 30, ct);
                await EjecutarProcesoAsync("git", new[] { "commit", "-m", $"chore: fundacion inicial de {pascal} ({esquema}) desde Incubadora Engrama" }, repoDestino, 30, ct);

                Directory.CreateDirectory(raizWorktrees);
                EliminarDirectorioSeguro(wtBack);
                await EjecutarProcesoAsync("git", new[] { "-C", repoDestino, "worktree", "add", "--force", wtBack, "-b", $"worktree/{slug}" }, repoDestino, 30, ct);

                if (acta.bIncluyeFrontendMaui && !string.IsNullOrWhiteSpace(wtFront))
                {
                    EliminarDirectorioSeguro(wtFront);
                    await EjecutarProcesoAsync("git", new[] { "-C", repoDestino, "worktree", "add", "--force", wtFront, "-b", $"worktree/{slug}-front" }, repoDestino, 30, ct);
                }

                // 5) Compilación de certificación (calienta caché bin/obj en el worktree del agente Backend y valida Client/SharedUI)
                var apiProjWt = Path.Combine(wtBack, pascal, $"{pascal}.API", $"{pascal}.API.csproj");
                var pwaProjWt = Path.Combine(wtBack, pascal, $"{pascal}.PWA", $"{pascal}.PWA.csproj");
                var bApi = await EjecutarProcesoAsync("dotnet", new[] { "build", apiProjWt, "--nologo", "-v", "q" }, wtBack, 180, ct);
                if (bApi.ExitCode != 0)
                    throw new InvalidOperationException($"Falló compilación inicial de {pascal}.API: {Recortar(bApi.Stdout + " " + bApi.Stderr, 350)}");

                var bPwa = await EjecutarProcesoAsync("dotnet", new[] { "build", pwaProjWt, "--nologo", "-v", "q" }, wtBack, 180, ct);
                if (bPwa.ExitCode != 0)
                    throw new InvalidOperationException($"Falló compilación inicial de {pascal}.PWA: {Recortar(bPwa.Stdout + " " + bPwa.Stderr, 350)}");

                if (acta.bIncluyeFrontendMaui && !string.IsNullOrWhiteSpace(wtFront))
                {
                    var cliProjWt = Path.Combine(wtFront, pascal, $"{pascal}.Client", $"{pascal}.Client.csproj");
                    var bCli = await EjecutarProcesoAsync("dotnet", new[] { "build", cliProjWt, "--nologo", "-v", "q" }, wtFront, 180, ct);
                    if (bCli.ExitCode != 0)
                        throw new InvalidOperationException($"Falló compilación inicial de {pascal}.SharedUI/.Client: {Recortar(bCli.Stdout + " " + bCli.Stderr, 350)}");
                }

                // 6) Generar Script SQL Fundacional (100% Read-Only, no se ejecuta en BD) + Plan Maestro 001 + Agentes .md + sync_cursor.py
                var rutaSql = EscribirScriptSqlFundacional(ofiLocal, pascal, esquema, acta);
                var rutaPlan = EscribirPlanFundacional(ofiLocal, pascal, slug, esquema, repoDestino, rutaSql, acta);
                RegistrarAgentesYManifiesto(ofiLocal, pascal, slug, esquema, repoDestino, acta);

                var syncScript = OfiaPcLocal.Herramienta(ofiLocal, "sync_cursor.py");
                if (!string.IsNullOrWhiteSpace(syncScript) && File.Exists(syncScript))
                {
                    await EjecutarProcesoAsync("python", new[] { syncScript }, Path.GetDirectoryName(syncScript)!, 25, ct);
                }

                // 7) Calcular Geometría Procedural de la Nueva Sala / Suite Doble en el Bulevar Sur (Y >= 644)
                var deptosAla = existentes.Where(d => d.iIdOficinaSede == ofiSede).ToList();
                var geo = CalcularGeometriaSala(ofiSede, deptosAla, acta.bIncluyeFrontendMaui);

                var nuevoDepto = new OfiaDepartamentoProyecto
                {
                    iIdDepartamento = ordenGlobal,
                    vchCodigoZona = $"DEPTO_{slug.ToUpperInvariant()}",
                    vchSlug = slug,
                    vchCodigoAgenteBack = codigoAgBack,
                    vchCodigoAgenteFront = codigoAgFront,
                    nvchNombreProyecto = pascal,
                    nvchNombreDepartamento = $"Depto · {pascal} ({esquema})",
                    vchEsquemaSql = esquema,
                    vchColorHex = string.IsNullOrWhiteSpace(acta.vchColorHex) ? "#0EA5E9" : acta.vchColorHex,
                    bIncluyeFrontendMaui = acta.bIncluyeFrontendMaui,
                    iIdOficinaSede = ofiSede,
                    iOrdenAla = deptosAla.Count,
                    iRoomX = geo.RoomX,
                    iRoomY = geo.RoomY,
                    iRoomW = geo.RoomW,
                    iRoomH = geo.RoomH,
                    iDeskBackX = geo.DeskBackX,
                    iDeskBackY = geo.DeskBackY,
                    iDeskFrontX = geo.DeskFrontX,
                    iDeskFrontY = geo.DeskFrontY,
                    iPuertoApi = puertoApi,
                    iPuertoPwaAdmin = puertoPwaAdmin,
                    iPuertoClientWeb = puertoClientWeb,
                    nvchRutaRepoAlan = $@"D:\Proyectos\{pascal}",
                    nvchRutaRepoMagdaleno = $@"C:\AgenteConecta\Conecta\{pascal}",
                    nvchRutaScriptSqlFundacional = rutaSql,
                    nvchRutaPlanInicial = rutaPlan,
                    bTieneWorker = acta.bTieneWorker,
                    bActivo = true,
                    dtCreacion = DateTime.UtcNow
                };

                var todosDeptos = LeerJsonSeguro<List<OfiaDepartamentoProyecto>>(ArchivoDepartamentos(ofiLocal)) ?? new List<OfiaDepartamentoProyecto>();
                todosDeptos.Add(nuevoDepto);
                GuardarJsonSeguro(ArchivoDepartamentos(ofiLocal), todosDeptos);
                InvalidarCacheIncubadora();

                var nuevosAgentes = ConstruirAgentesDepartamento(nuevoDepto, ofiLocal);
                await PersistirDepartamentoYAgentesSqlOpcionalAsync(config, nuevoDepto, nuevosAgentes);

                sesion.vchEstatus = "FUNDADO";
                sesion.iIdDepartamentoCreado = nuevoDepto.iIdDepartamento;
                sesion.nvchResumenFundacion = $"Proyecto `{pascal}` fundado con 0 errores de compilación en `{repoDestino}`.\n- Script SQL pendiente: `{rutaSql}`\n- Plan inicial: `{rutaPlan}`\n- Sala 3D inaugurada: `{nuevoDepto.nvchNombreDepartamento}`";
                sesion.dtActualizacion = DateTime.UtcNow;
                sesion.Mensajes.Add(new OfiaMensajeIncubacion
                {
                    vchEmisor = "SISTEMA",
                    nvchNombreEmisor = "Ceremonia de Fundación Completada",
                    nvchTexto = sesion.nvchResumenFundacion,
                    dtFecha = DateTime.UtcNow
                });
                GuardarJsonSeguro(ArchivoSesiones(ofiLocal), sesiones);
                InvalidarCacheIncubadora();
                await SincronizarSesionSqlOpcionalAsync(config, sesion);

                return (true, $"Departamento {pascal} ({esquema}) creado desde cero, compilado con 0 errores e inaugurado en el campus 3D.", nuevoDepto, nuevosAgentes);
            }
            catch (Exception ex)
            {
                if (Directory.Exists(repoDestino))
                {
                    try { await EjecutarProcesoAsync("git", new[] { "-C", repoDestino, "worktree", "prune" }, repoDestino, 10, CancellationToken.None); } catch { }
                }
                EliminarDirectorioSeguro(wtBack);
                if (!string.IsNullOrWhiteSpace(wtFront)) EliminarDirectorioSeguro(wtFront);
                EliminarDirectorioSeguro(repoDestino);
                return (false, $"Se revirtió la creación para no dejar archivos incompletos: {ex.Message}", null, new List<OfiaAgenteEstado>());
            }
        }

        private static (int RoomX, int RoomY, int RoomW, int RoomH, int DeskBackX, int DeskBackY, int DeskFrontX, int DeskFrontY) CalcularGeometriaSala(
            int oficinaSede,
            List<OfiaDepartamentoProyecto> existentesEnAla,
            bool suiteDoble)
        {
            // Mega Campus Remodelado (1600 x 1060):
            // Bulevar Sur de nuevos departamentos inicia en Y = 1056 (debajo de la Gran Sala de Videojuegos).
            // Ala Magdaleno (Oeste): x = 24..560 (ancho 536, eje central x = 292).
            // Ala Alan (Este):       x = 1040..1576 (ancho 536, eje central x = 1308).
            int baseX = oficinaSede == 2 ? 24 : 1040;
            const int startY = 1056;
            const int rowPitch = 212;

            if (suiteDoble)
            {
                int filaLibre = 0;
                while (existentesEnAla.Any(d => Math.Abs(d.iRoomY - (startY + filaLibre * rowPitch)) < 24))
                    filaLibre++;

                int ry = startY + filaLibre * rowPitch;
                int deskBackX = oficinaSede == 2 ? 164 : 1180;
                int deskFrontX = oficinaSede == 2 ? 420 : 1436;
                return (baseX, ry, 536, 188, deskBackX, ry + 104, deskFrontX, ry + 104);
            }
            else
            {
                for (int fila = 0; fila < 50; fila++)
                {
                    int ry = startY + fila * rowPitch;
                    var enFila = existentesEnAla.Where(d => Math.Abs(d.iRoomY - ry) < 24).ToList();
                    if (enFila.Any(d => d.iRoomW > 300)) continue;

                    int leftX = baseX;
                    int rightX = baseX + 280;
                    if (enFila.All(d => Math.Abs(d.iRoomX - leftX) > 24))
                        return (leftX, ry, 256, 188, leftX + 128, ry + 104, 0, 0);
                    if (enFila.All(d => Math.Abs(d.iRoomX - rightX) > 24))
                        return (rightX, ry, 256, 188, rightX + 128, ry + 104, 0, 0);
                }
                int fallbackY = startY + existentesEnAla.Count * rowPitch;
                return (baseX, fallbackY, 256, 188, baseX + 128, fallbackY + 104, 0, 0);
            }
        }

        public static List<OfiaAgenteEstado> ConstruirAgentesDepartamento(OfiaDepartamentoProyecto d, int oficinaActiva)
        {
            var res = new List<OfiaAgenteEstado>();
            var rutaRepo = d.iIdOficinaSede == 2 ? d.nvchRutaRepoMagdaleno : d.nvchRutaRepoAlan;
            var idBase = 100 + (d.iIdDepartamento * 2);

            res.Add(new OfiaAgenteEstado
            {
                iIdAgente = idBase,
                iIdOficina = d.iIdOficinaSede,
                vchCodigoAgente = d.vchCodigoAgenteBack,
                nvchNombreMostrar = $"Ing. {d.nvchNombreProyecto} Back",
                nvchRolCorto = $"{d.vchEsquemaSql} · API/PWA",
                vchColorAvatar = d.vchColorHex,
                nvchProyectoObjetivo = d.nvchNombreProyecto,
                nvchRutaRepositorio = rutaRepo,
                vchEsquemaObjetivo = d.vchEsquemaSql,
                bSoloLectura = false,
                vchZonaActual = d.vchCodigoZona,
                iCubiculoX = d.iDeskBackX,
                iCubiculoY = d.iDeskBackY,
                iPosX = d.iDeskBackX,
                iPosY = d.iDeskBackY,
                vchEstadoAnimacion = "TYPING",
                nvchPensamientoActual = $"Titular Backend, SQL [{d.vchEsquemaSql}] y Admin PWA de {d.nvchNombreProyecto}.",
                bAutonomoActivo = true,
                iMotivacion = 100,
                dtUltimoLatido = DateTime.UtcNow
            });

            if (d.bIncluyeFrontendMaui && !string.IsNullOrWhiteSpace(d.vchCodigoAgenteFront))
            {
                res.Add(new OfiaAgenteEstado
                {
                    iIdAgente = idBase + 1,
                    iIdOficina = d.iIdOficinaSede,
                    vchCodigoAgente = d.vchCodigoAgenteFront,
                    nvchNombreMostrar = $"Esp. {d.nvchNombreProyecto} Front",
                    nvchRolCorto = "SharedUI · MAUI",
                    vchColorAvatar = "#EC4899",
                    nvchProyectoObjetivo = d.nvchNombreProyecto,
                    nvchRutaRepositorio = rutaRepo,
                    vchEsquemaObjetivo = d.vchEsquemaSql,
                    bSoloLectura = false,
                    vchZonaActual = d.vchCodigoZona,
                    iCubiculoX = d.iDeskFrontX,
                    iCubiculoY = d.iDeskFrontY,
                    iPosX = d.iDeskFrontX,
                    iPosY = d.iDeskFrontY,
                    vchEstadoAnimacion = "TYPING",
                    nvchPensamientoActual = $"Especialista SharedUI + Web + App Móvil MAUI de {d.nvchNombreProyecto}.",
                    bAutonomoActivo = true,
                    iMotivacion = 100,
                    dtUltimoLatido = DateTime.UtcNow
                });
            }

            return res;
        }

        private static string? BuscarPlantillaTemplatePwa(int oficina)
        {
            var cands = oficina == 2
                ? new[]
                {
                    @"C:\AgenteConecta\Metodologia\TemplatePWA\TemplatePWA",
                    @"C:\AgenteConecta\Metodologia\TemplatePWA",
                    @"D:\Proyectos\PlantillaPWA\TemplatePWA"
                }
                : new[]
                {
                    @"D:\Proyectos\PlantillaPWA\TemplatePWA",
                    @"C:\AgenteConecta\Metodologia\TemplatePWA\TemplatePWA"
                };

            return cands.FirstOrDefault(d => Directory.Exists(d) && Directory.Exists(Path.Combine(d, "TemplatePWA.API")));
        }

        private static void ClonarYRenombrarTemplatePwa(
            string origenTemplatePwa,
            string repoRaizDestino,
            string slnDirDestino,
            string pascal,
            string esquema,
            int puertoApi,
            int puertoPwaAdmin,
            int puertoClientWeb)
        {
            var ignorarDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", ".vs", "bin", "obj", "node_modules" };
            var extensionesTexto = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                ".cs", ".razor", ".csproj", ".sln", ".json", ".html", ".css", ".js", ".md", ".mdc", ".gitignore", ".xml"
            };

            void CopiarDir(string src, string dst)
            {
                Directory.CreateDirectory(dst);
                foreach (var dir in Directory.GetDirectories(src))
                {
                    var name = Path.GetFileName(dir);
                    if (ignorarDirs.Contains(name)) continue;
                    var nuevoNombre = name
                        .Replace("TemplateBlazorPWA", pascal, StringComparison.Ordinal)
                        .Replace("TemplatePWA", pascal, StringComparison.Ordinal);
                    CopiarDir(dir, Path.Combine(dst, nuevoNombre));
                }

                foreach (var file in Directory.GetFiles(src))
                {
                    var fname = Path.GetFileName(file);
                    var nuevoFname = fname
                        .Replace("TemplateBlazorPWA", pascal, StringComparison.Ordinal)
                        .Replace("TemplatePWA", pascal, StringComparison.Ordinal);
                    var destFile = Path.Combine(dst, nuevoFname);
                    var ext = Path.GetExtension(file);

                    if (extensionesTexto.Contains(ext))
                    {
                        var txt = File.ReadAllText(file, Encoding.UTF8);
                        txt = txt
                            .Replace("TemplateBlazorPWA", pascal, StringComparison.Ordinal)
                            .Replace("TemplatePWA", pascal, StringComparison.Ordinal);
                        File.WriteAllText(destFile, txt, new UTF8Encoding(false));
                    }
                    else
                    {
                        File.Copy(file, destFile, overwrite: true);
                    }
                }
            }

            CopiarDir(origenTemplatePwa, slnDirDestino);

            // Copiar EngramaCoreStandar y guías base desde el padre de TemplatePWA si existen (AGENTS.md, GEMINI.md, FRONTEND_SHAREDUI_MAUI.md, .gitignore)
            var padrePlantilla = Directory.GetParent(origenTemplatePwa)?.FullName;
            if (!string.IsNullOrWhiteSpace(padrePlantilla) && Directory.Exists(padrePlantilla))
            {
                var srcEngramaCore = Path.Combine(padrePlantilla, "EngramaCoreStandar");
                if (Directory.Exists(srcEngramaCore))
                {
                    CopiarDir(srcEngramaCore, Path.Combine(repoRaizDestino, "EngramaCoreStandar"));
                }

                foreach (var doc in new[] { ".gitignore", "AGENTS.md", "GEMINI.md", "FRONTEND_SHAREDUI_MAUI.md" })
                {
                    var srcDoc = Path.Combine(padrePlantilla, doc);
                    if (File.Exists(srcDoc))
                    {
                        var contenido = File.ReadAllText(srcDoc, Encoding.UTF8)
                            .Replace("TemplateBlazorPWA", pascal, StringComparison.Ordinal)
                            .Replace("TemplatePWA", pascal, StringComparison.Ordinal);
                        File.WriteAllText(Path.Combine(repoRaizDestino, doc), contenido, new UTF8Encoding(false));
                    }
                }
            }

            // Asegurar CORS multi-origen (incluyendo WebViews nativos de MAUI: https://0.0.0.0 y app://0.0.0.0) y puertos limpios
            var apiProgram = Path.Combine(slnDirDestino, $"{pascal}.API", "Program.cs");
            if (File.Exists(apiProgram))
            {
                var pTxt = File.ReadAllText(apiProgram, Encoding.UTF8);
                if (!pTxt.Contains("0.0.0.0", StringComparison.Ordinal))
                {
                    pTxt = pTxt.Replace(
                        ".AllowAnyOrigin()",
                        ".SetIsOriginAllowed(origin => true).AllowCredentials()",
                        StringComparison.Ordinal);
                    File.WriteAllText(apiProgram, pTxt, new UTF8Encoding(false));
                }
            }

            var apiLaunch = Path.Combine(slnDirDestino, $"{pascal}.API", "Properties", "launchSettings.json");
            if (File.Exists(apiLaunch))
            {
                var lj = $@"{{
  ""profiles"": {{
    ""http"": {{
      ""commandName"": ""Project"",
      ""dotnetRunMessages"": true,
      ""launchBrowser"": true,
      ""launchUrl"": ""swagger"",
      ""applicationUrl"": ""http://localhost:{puertoApi}"",
      ""environmentVariables"": {{
        ""ASPNETCORE_ENVIRONMENT"": ""Development""
      }}
    }}
  }}
}}";
                File.WriteAllText(apiLaunch, lj, new UTF8Encoding(false));
            }

            var pwaLaunch = Path.Combine(slnDirDestino, $"{pascal}.PWA", "Properties", "launchSettings.json");
            if (File.Exists(pwaLaunch))
            {
                var pj = $@"{{
  ""profiles"": {{
    ""http"": {{
      ""commandName"": ""Project"",
      ""dotnetRunMessages"": true,
      ""launchBrowser"": true,
      ""applicationUrl"": ""http://localhost:{puertoPwaAdmin}"",
      ""environmentVariables"": {{
        ""ASPNETCORE_ENVIRONMENT"": ""Development""
      }}
    }}
  }}
}}";
                File.WriteAllText(pwaLaunch, pj, new UTF8Encoding(false));
            }
        }

        private static string DetectarTargetFramework(string csprojPath)
        {
            try
            {
                if (File.Exists(csprojPath))
                {
                    var m = Regex.Match(File.ReadAllText(csprojPath), @"<TargetFramework>\s*(net\d+\.\d+)\s*</TargetFramework>");
                    if (m.Success) return m.Groups[1].Value.Trim();
                }
            }
            catch { }
            return "net9.0";
        }

        /// <summary>
        /// Genera la Triada Multiplataforma exacta estilo SANTIAGOIA:
        /// - {Pascal}.SharedUI (Razor Class Library donde vive el 100% de Pages, Layout, Componentes y Servicios)
        /// - {Pascal}.Client   (Host Blazor WebAssembly ligero)
        /// - {Pascal}.Mobile   (Host .NET MAUI Blazor Hybrid Android/iOS/Windows ligero)
        /// Con una sola modificación en SharedUI quedan listas tanto la Web como la App Móvil.
        /// </summary>
        private static void GenerarTriadaFrontendMaui(
            string slnDir,
            string pascal,
            string slug,
            string tfm,
            int puertoApi,
            int puertoClientWeb,
            OfiaActaProyecto acta)
        {
            var pkgVer = tfm.StartsWith("net10", StringComparison.OrdinalIgnoreCase) ? "10.0.0" : "9.0.2";
            var sharedUiDir = Path.Combine(slnDir, $"{pascal}.SharedUI");
            var clientDir = Path.Combine(slnDir, $"{pascal}.Client");
            var mobileDir = Path.Combine(slnDir, $"{pascal}.Mobile");

            Directory.CreateDirectory(Path.Combine(sharedUiDir, "Abstractions"));
            Directory.CreateDirectory(Path.Combine(sharedUiDir, "Layout"));
            Directory.CreateDirectory(Path.Combine(sharedUiDir, "Pages"));
            Directory.CreateDirectory(Path.Combine(sharedUiDir, "Data"));
            Directory.CreateDirectory(Path.Combine(sharedUiDir, "wwwroot", "css"));

            // 1. {Pascal}.SharedUI
            File.WriteAllText(Path.Combine(sharedUiDir, $"{pascal}.SharedUI.csproj"), $@"<Project Sdk=""Microsoft.NET.Sdk.Razor"">
  <PropertyGroup>
    <TargetFramework>{tfm}</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <StaticWebAssetsBuildCompressionEnabled>false</StaticWebAssetsBuildCompressionEnabled>
  </PropertyGroup>
  <ItemGroup>
    <SupportedPlatform Include=""browser"" />
  </ItemGroup>
  <ItemGroup>
    <PackageReference Include=""Microsoft.AspNetCore.Components.Web"" Version=""{pkgVer}"" />
    <PackageReference Include=""MudBlazor"" Version=""8.2.0"" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include=""..\{pascal}.Share\{pascal}.Share.csproj"" />
  </ItemGroup>
</Project>", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(sharedUiDir, "App.cs"), $@"namespace {pascal}.SharedUI;

/// <summary>
/// Clase marcadora de ensamblado compartido (patrón SANTIAGOIA).
/// Tanto {pascal}.Client (Web WASM) como {pascal}.Mobile (.NET MAUI) montan este ensamblado en su Router.
/// </summary>
public class App
{{
}}
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(sharedUiDir, "Abstractions", "IPlatformHostService.cs"), $@"namespace {pascal}.SharedUI.Abstractions;

public interface IPlatformHostService
{{
    string PlataformaActual {{ get; }}
    bool EsAppNativaMaui {{ get; }}
}}

public class WebPlatformHostService : IPlatformHostService
{{
    public string PlataformaActual => ""Web Browser (Blazor WASM)"";
    public bool EsAppNativaMaui => false;
}}
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(sharedUiDir, "Data", "SharedApiClient.cs"), $@"using System.Net.Http;

namespace {pascal}.SharedUI.Data;

public class SharedApiClient
{{
    private readonly HttpClient _http;
    public SharedApiClient(HttpClient http) => _http = http;
    public string ApiBaseUrl => _http.BaseAddress?.ToString() ?? string.Empty;
}}
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(sharedUiDir, "DependencyInjection.cs"), $@"using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;
using {pascal}.SharedUI.Data;

namespace {pascal}.SharedUI;

public static class SharedUiDependencyInjection
{{
    /// <summary>
    /// Registro único compartido por {pascal}.Client y {pascal}.Mobile.
    /// Agregar un servicio aquí lo habilita automáticamente en Web y en la App Móvil MAUI.
    /// </summary>
    public static IServiceCollection Add{pascal}SharedUI(this IServiceCollection services)
    {{
        services.AddMudServices();
        services.AddScoped<SharedApiClient>();
        return services;
    }}
}}
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(sharedUiDir, "_Imports.razor"), $@"@using System.Net.Http
@using System.Net.Http.Json
@using Microsoft.AspNetCore.Components.Forms
@using Microsoft.AspNetCore.Components.Routing
@using Microsoft.AspNetCore.Components.Web
@using Microsoft.JSInterop
@using MudBlazor
@using {pascal}.Share
@using {pascal}.SharedUI
@using {pascal}.SharedUI.Abstractions
@using {pascal}.SharedUI.Data
@using {pascal}.SharedUI.Layout
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(sharedUiDir, "Layout", "MainLayout.razor"), $@"@inherits LayoutComponentBase
@inject IPlatformHostService PlatformHost

<MudThemeProvider />
<MudPopoverProvider />
<MudDialogProvider />
<MudSnackbarProvider />

<MudLayout>
    <MudAppBar Elevation=""1"" Style=""background: linear-gradient(135deg, #0f172a, #1e293b); color: #f8fafc;"">
        <MudText Typo=""Typo.h6"" Style=""font-weight:700;"">{pascal}</MudText>
        <MudSpacer />
        <MudChip T=""string"" Size=""Size.Small"" Variant=""Variant.Outlined"" Style=""color:#bae6fd; border-color:rgba(186,230,253,0.4);"">
            @PlatformHost.PlataformaActual
        </MudChip>
    </MudAppBar>
    <MudMainContent Class=""pa-6"">
        @Body
    </MudMainContent>
</MudLayout>
", new UTF8Encoding(false));

            var modulosHtml = string.Join("\n", (acta.ModulosMvp.Count > 0 ? acta.ModulosMvp : new List<string> { "Inicio", "Catálogo Principal", "Perfil de Usuario" })
                .Select(m => $@"        <MudItem xs=""12"" sm=""6"" md=""4""><MudPaper Class=""pa-4"" Elevation=""2""><MudText Typo=""Typo.subtitle1"" Style=""font-weight:700;"">{m}</MudText><MudText Typo=""Typo.body2"">Módulo compartido Web + App Móvil MAUI.</MudText></MudPaper></MudItem>"));

            File.WriteAllText(Path.Combine(sharedUiDir, "Pages", "Home.razor"), $@"@page ""/""

<PageTitle>{pascal}</PageTitle>

<MudContainer MaxWidth=""MaxWidth.Large"" Class=""mt-4"">
    <MudPaper Class=""pa-6 mb-5"" Elevation=""3"" Style=""border-radius:16px;"">
        <MudText Typo=""Typo.h4"" Style=""font-weight:800;"">{pascal}</MudText>
        <MudText Typo=""Typo.body1"" Class=""mt-2"">{acta.nvchPropositoNegocio}</MudText>
        <MudText Typo=""Typo.caption"" Class=""mt-2 d-block"">
            Arquitectura SharedUI + Web WASM + .NET MAUI (Esquema SQL: {acta.vchEsquemaSql}) — Un solo cambio actualiza Web y Móvil.
        </MudText>
    </MudPaper>

    <MudGrid>
{modulosHtml}
    </MudGrid>
</MudContainer>
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(sharedUiDir, "wwwroot", "css", "shared-ui.css"),
                "html, body { font-family: 'Inter', system-ui, -apple-system, sans-serif; margin: 0; background: #f8fafc; }\n",
                new UTF8Encoding(false));

            // 2. {Pascal}.Client (Host Blazor WebAssembly ligero)
            Directory.CreateDirectory(Path.Combine(clientDir, "Properties"));
            Directory.CreateDirectory(Path.Combine(clientDir, "wwwroot"));

            File.WriteAllText(Path.Combine(clientDir, $"{pascal}.Client.csproj"), $@"<Project Sdk=""Microsoft.NET.Sdk.BlazorWebAssembly"">
  <PropertyGroup>
    <TargetFramework>{tfm}</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <StaticWebAssetsBuildCompressionEnabled>false</StaticWebAssetsBuildCompressionEnabled>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include=""Microsoft.AspNetCore.Components.WebAssembly"" Version=""{pkgVer}"" />
    <PackageReference Include=""Microsoft.AspNetCore.Components.WebAssembly.DevServer"" Version=""{pkgVer}"" PrivateAssets=""all"" />
    <PackageReference Include=""MudBlazor"" Version=""8.2.0"" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include=""..\{pascal}.Share\{pascal}.Share.csproj"" />
    <ProjectReference Include=""..\{pascal}.SharedUI\{pascal}.SharedUI.csproj"" />
  </ItemGroup>
</Project>", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(clientDir, "App.razor"), $@"<Router AppAssembly=""@typeof({pascal}.SharedUI.App).Assembly"" AdditionalAssemblies=""new[] {{ typeof(Program).Assembly }}"">
    <Found Context=""routeData"">
        <RouteView RouteData=""@routeData"" DefaultLayout=""@typeof({pascal}.SharedUI.Layout.MainLayout)"" />
        <FocusOnNavigate RouteData=""@routeData"" Selector=""h1"" />
    </Found>
    <NotFound>
        <LayoutView Layout=""@typeof({pascal}.SharedUI.Layout.MainLayout)"">
            <p role=""alert"">Página no encontrada.</p>
        </LayoutView>
    </NotFound>
</Router>
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(clientDir, "_Imports.razor"), $@"@using Microsoft.AspNetCore.Components.Routing
@using Microsoft.AspNetCore.Components.Web
@using {pascal}.SharedUI
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(clientDir, "Program.cs"), $@"using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using {pascal}.Client;
using {pascal}.SharedUI;
using {pascal}.SharedUI.Abstractions;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<{pascal}.Client.App>(""#app"");
builder.RootComponents.Add<HeadOutlet>(""head::after"");

var apiUrl = builder.Configuration[""ApiBaseUrl""] ?? ""http://localhost:{puertoApi}/"";
builder.Services.AddScoped(_ => new HttpClient {{ BaseAddress = new Uri(apiUrl) }});
builder.Services.AddSingleton<IPlatformHostService, WebPlatformHostService>();
builder.Services.Add{pascal}SharedUI();

await builder.Build().RunAsync();
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(clientDir, "wwwroot", "appsettings.json"), $@"{{
  ""ApiBaseUrl"": ""http://localhost:{puertoApi}/""
}}
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(clientDir, "wwwroot", "index.html"), $@"<!DOCTYPE html>
<html lang=""es"">
<head>
    <meta charset=""utf-8"" />
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"" />
    <title>{pascal}</title>
    <base href=""/"" />
    <link href=""_content/MudBlazor/MudBlazor.min.css"" rel=""stylesheet"" />
    <link href=""_content/{pascal}.SharedUI/css/shared-ui.css"" rel=""stylesheet"" />
</head>
<body>
    <div id=""app"">Cargando {pascal}...</div>
    <script src=""_framework/blazor.webassembly.js""></script>
    <script src=""_content/MudBlazor/MudBlazor.min.js""></script>
</body>
</html>
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(clientDir, "Properties", "launchSettings.json"), $@"{{
  ""profiles"": {{
    ""http"": {{
      ""commandName"": ""Project"",
      ""dotnetRunMessages"": true,
      ""launchBrowser"": true,
      ""applicationUrl"": ""http://localhost:{puertoClientWeb}"",
      ""environmentVariables"": {{
        ""ASPNETCORE_ENVIRONMENT"": ""Development""
      }}
    }}
  }}
}}", new UTF8Encoding(false));

            // 3. {Pascal}.Mobile (.NET MAUI Blazor Hybrid — Espejo SANTIAGOIA)
            Directory.CreateDirectory(Path.Combine(mobileDir, "Components"));
            Directory.CreateDirectory(Path.Combine(mobileDir, "wwwroot"));

            File.WriteAllText(Path.Combine(mobileDir, $"{pascal}.Mobile.csproj"), $@"<Project Sdk=""Microsoft.NET.Sdk.Razor"">
  <PropertyGroup>
    <TargetFrameworks>{tfm}-android;{tfm}-ios;{tfm}-maccatalyst</TargetFrameworks>
    <TargetFrameworks Condition=""$([MSBuild]::IsOSPlatform('windows'))"">$(TargetFrameworks);{tfm}-windows10.0.19041.0</TargetFrameworks>
    <OutputType>Exe</OutputType>
    <RootNamespace>{pascal}.Mobile</RootNamespace>
    <UseMaui>true</UseMaui>
    <SingleProject>true</SingleProject>
    <ImplicitUsings>enable</ImplicitUsings>
    <EnableDefaultCssItems>false</EnableDefaultCssItems>
    <Nullable>enable</Nullable>
    <ApplicationTitle>{pascal}</ApplicationTitle>
    <ApplicationId>com.conectasoftware.{slug}.mobile</ApplicationId>
    <ApplicationDisplayVersion>1.0</ApplicationDisplayVersion>
    <ApplicationVersion>1</ApplicationVersion>
    <WindowsPackageType>None</WindowsPackageType>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include=""Microsoft.Maui.Controls"" Version=""$(MauiVersion)"" />
    <PackageReference Include=""Microsoft.AspNetCore.Components.WebView.Maui"" Version=""$(MauiVersion)"" />
    <PackageReference Include=""Microsoft.Extensions.Logging.Debug"" Version=""{pkgVer}"" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include=""..\{pascal}.SharedUI\{pascal}.SharedUI.csproj"" />
    <ProjectReference Include=""..\{pascal}.Share\{pascal}.Share.csproj"" />
  </ItemGroup>
</Project>", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(mobileDir, "MauiProgram.cs"), $@"using Microsoft.Extensions.Logging;
using {pascal}.SharedUI;
using {pascal}.SharedUI.Abstractions;

namespace {pascal}.Mobile;

public class MauiPlatformHostService : IPlatformHostService
{{
    public string PlataformaActual => $""App Nativa MAUI ({{Microsoft.Maui.Devices.DeviceInfo.Platform}})"";
    public bool EsAppNativaMaui => true;
}}

public static class MauiProgram
{{
    public static MauiApp CreateMauiApp()
    {{
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.Services.AddMauiBlazorWebView();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#if ANDROID
        var apiBaseAddress = ""http://10.0.2.2:{puertoApi}/"";
#else
        var apiBaseAddress = ""http://localhost:{puertoApi}/"";
#endif
#else
        var apiBaseAddress = ""https://api.{slug}.com/"";
#endif

        builder.Services.AddScoped(_ => new HttpClient {{ BaseAddress = new Uri(apiBaseAddress) }});
        builder.Services.AddSingleton<IPlatformHostService, MauiPlatformHostService>();
        builder.Services.Add{pascal}SharedUI();

        return builder.Build();
    }}
}}
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(mobileDir, "Components", "Routes.razor"), $@"<Router AppAssembly=""@typeof({pascal}.SharedUI.App).Assembly"" AdditionalAssemblies=""new[] {{ typeof(MauiProgram).Assembly }}"">
    <Found Context=""routeData"">
        <RouteView RouteData=""@routeData"" DefaultLayout=""@typeof({pascal}.SharedUI.Layout.MainLayout)"" />
        <FocusOnNavigate RouteData=""@routeData"" Selector=""h1"" />
    </Found>
    <NotFound>
        <LayoutView Layout=""@typeof({pascal}.SharedUI.Layout.MainLayout)"">
            <p role=""alert"">Contenido no encontrado.</p>
        </LayoutView>
    </NotFound>
</Router>
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(mobileDir, "MainPage.xaml"), $@"<?xml version=""1.0"" encoding=""utf-8"" ?>
<ContentPage xmlns=""http://schemas.microsoft.com/dotnet/2021/maui""
             xmlns:x=""http://schemas.microsoft.com/winfx/2009/xaml""
             xmlns:components=""clr-namespace:{pascal}.Mobile.Components""
             x:Class=""{pascal}.Mobile.MainPage"">
    <BlazorWebView x:Name=""blazorWebView"" HostPage=""wwwroot/index.html"">
        <BlazorWebView.RootComponents>
            <RootComponent Selector=""#app"" ComponentType=""{{x:Type components:Routes}}"" />
        </BlazorWebView.RootComponents>
    </BlazorWebView>
</ContentPage>
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(mobileDir, "MainPage.xaml.cs"), $@"namespace {pascal}.Mobile;

public partial class MainPage : ContentPage
{{
    public MainPage() => InitializeComponent();
}}
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(mobileDir, "App.xaml"), $@"<?xml version=""1.0"" encoding=""UTF-8"" ?>
<Application xmlns=""http://schemas.microsoft.com/dotnet/2021/maui""
             xmlns:x=""http://schemas.microsoft.com/winfx/2009/xaml""
             x:Class=""{pascal}.Mobile.App"">
</Application>
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(mobileDir, "App.xaml.cs"), $@"namespace {pascal}.Mobile;

public partial class App : Application
{{
    public App()
    {{
        InitializeComponent();
        MainPage = new MainPage();
    }}
}}
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(mobileDir, "wwwroot", "index.html"), $@"<!DOCTYPE html>
<html lang=""es"">
<head>
    <meta charset=""utf-8"" />
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no, viewport-fit=cover"" />
    <title>{pascal} Mobile</title>
    <base href=""/"" />
    <link href=""_content/MudBlazor/MudBlazor.min.css"" rel=""stylesheet"" />
    <link href=""_content/{pascal}.SharedUI/css/shared-ui.css"" rel=""stylesheet"" />
</head>
<body>
    <div id=""app"">Cargando {pascal} Mobile...</div>
    <script src=""_framework/blazor.webview.js"" autostart=""false""></script>
    <script src=""_content/MudBlazor/MudBlazor.min.js""></script>
</body>
</html>
", new UTF8Encoding(false));

            // Agregar SharedUI y Client al .sln principal (Mobile queda en su carpeta listo para abrirse en VS con workload MAUI)
            var slnPath = Path.Combine(slnDir, $"{pascal}.sln");
            if (File.Exists(slnPath))
            {
                try
                {
                    Process.Start(new ProcessStartInfo("dotnet", $"sln \"{slnPath}\" add \"{Path.Combine(sharedUiDir, $"{pascal}.SharedUI.csproj")}\" \"{Path.Combine(clientDir, $"{pascal}.Client.csproj")}\"")
                    {
                        WorkingDirectory = slnDir,
                        CreateNoWindow = true,
                        UseShellExecute = false
                    })?.WaitForExit(15000);
                }
                catch { }
            }
        }

        private static void EscribirDocumentacionInicialProyecto(
            string repoDestino,
            string pascal,
            string esquema,
            OfiaActaProyecto acta,
            int puertoApi,
            int puertoPwaAdmin,
            int puertoClientWeb)
        {
            var docsDir = Path.Combine(repoDestino, "docs", "agentes");
            Directory.CreateDirectory(docsDir);

            File.WriteAllText(Path.Combine(docsDir, "handoff-ui.md"), $@"# Handoff UI — {pascal} (`ui-lista`)

- **Estado:** `ui-lista`
- **Esquema SQL Oficial:** `{esquema}`
- **Arquitectura:** `PlantillaPWA` (`.Share` + `.API` + `.PWA` Admin) {(acta.bIncluyeFrontendMaui ? $"+ Triada Multiplataforma `{pascal}.SharedUI` + `{pascal}.Client` + `{pascal}.Mobile` (`.NET MAUI`)" : "")}
- **Puertos Locales:** API `{puertoApi}` | Admin PWA `{puertoPwaAdmin}` {(acta.bIncluyeFrontendMaui ? $"| Web Client `{puertoClientWeb}`" : "")}
- **Regla Frontend:** Todo cambio de pantalla cliente/móvil se realiza en `{pascal}.SharedUI` a través de `agente-{acta.vchSlug}-front` / `agente-frontend-maui` siguiendo `FRONTEND_SHAREDUI_MAUI.md`.
", new UTF8Encoding(false));

            File.WriteAllText(Path.Combine(repoDestino, "README.md"), $@"# {pascal}

{acta.nvchPropositoNegocio}

## Estructura del Proyecto (Ecosistema Engrama)

- `{pascal}/{pascal}.Share`: Contratos (`Objects` y `DtoModels`).
- `{pascal}/{pascal}.API`: Backend Clean Architecture Engrama (Esquema SQL `[{esquema}]`, puerto `{puertoApi}`).
- `{pascal}/{pascal}.PWA`: Portal Administrativo Backoffice (puerto `{puertoPwaAdmin}`).
{(acta.bIncluyeFrontendMaui ? $@"- `{pascal}/{pascal}.SharedUI`: Núcleo único de interfaz Web + Móvil (1 cambio = Web + App Móvil lista).
- `{pascal}/{pascal}.Client`: Host Blazor WebAssembly de usuario final (puerto `{puertoClientWeb}`).
- `{pascal}/{pascal}.Mobile`: App nativa `.NET MAUI Blazor Hybrid` (Android / iOS / Windows)." : "")}
", new UTF8Encoding(false));
        }

        private static string EscribirScriptSqlFundacional(int oficina, string pascal, string esquema, OfiaActaProyecto acta)
        {
            var dirSql = Path.Combine(OfiaPcLocal.ScriptsSql(oficina), pascal);
            Directory.CreateDirectory(dirSql);
            var file = Path.Combine(dirSql, $"{DateTime.Now:yyyyMMdd_HHmm}_001_fundacion_{esquema}.sql");

            var sb = new StringBuilder();
            sb.AppendLine("-- =========================================================================================");
            sb.AppendLine($"-- PROYECTO FUNDADO EN INCUBADORA: {pascal} (Esquema [{esquema}])");
            sb.AppendLine($"-- MODELO DE AISLAMIENTO: {acta.vchTipoTenancy}");
            sb.AppendLine("-- NOTA: Script pendiente de revisión y ejecución manual (100% Read-Only para agentes).");
            sb.AppendLine("-- =========================================================================================");
            sb.AppendLine("SET NOCOUNT ON;\nSET XACT_ABORT ON;\n");
            sb.AppendLine($"IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'{esquema}')");
            sb.AppendLine($"    EXEC(N'CREATE SCHEMA [{esquema}]');");
            sb.AppendLine("GO\n");

            var esMultiCliente = !acta.vchTipoTenancy.Contains("Single", StringComparison.OrdinalIgnoreCase);
            if (esMultiCliente)
            {
                sb.AppendLine($@"IF OBJECT_ID(N'[{esquema}].[Clientes]', N'U') IS NULL
BEGIN
    CREATE TABLE [{esquema}].[Clientes]
    (
        iIdCliente         INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_{esquema}_Clientes PRIMARY KEY,
        vchNombreComercial VARCHAR(150)      NOT NULL,
        vchRfc             VARCHAR(20)       NULL,
        bActivo            BIT               NOT NULL CONSTRAINT DF_{esquema}_Cli_Activo DEFAULT (1),
        dtFechaAltaUTC     DATETIME2(0)      NOT NULL CONSTRAINT DF_{esquema}_Cli_Alta DEFAULT (SYSUTCDATETIME())
    );
END
GO
");
            }

            sb.AppendLine($@"IF OBJECT_ID(N'[{esquema}].[Usuarios]', N'U') IS NULL
BEGIN
    CREATE TABLE [{esquema}].[Usuarios]
    (
        iIdUsuario      INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_{esquema}_Usuarios PRIMARY KEY,
        {(esMultiCliente ? $"iIdCliente      INT               NULL CONSTRAINT FK_{esquema}_Usu_Cliente REFERENCES [{esquema}].[Clientes](iIdCliente)," : "")}
        vchNombre       VARCHAR(100)      NOT NULL,
        vchEmail        VARCHAR(150)      NOT NULL CONSTRAINT UQ_{esquema}_Usu_Email UNIQUE,
        vchPasswordHash VARCHAR(255)      NOT NULL,
        vchRol          VARCHAR(40)       NOT NULL CONSTRAINT DF_{esquema}_Usu_Rol DEFAULT ('SuperAdmin'),
        bActivo         BIT               NOT NULL CONSTRAINT DF_{esquema}_Usu_Activo DEFAULT (1),
        dtFechaAltaUTC  DATETIME2(0)      NOT NULL CONSTRAINT DF_{esquema}_Usu_Alta DEFAULT (SYSUTCDATETIME())
    );
END
GO
");

            foreach (var mod in acta.ModulosMvp.Take(6))
            {
                var tbl = LimpiarPascal(mod);
                if (string.IsNullOrWhiteSpace(tbl) || tbl.Equals("Clientes", StringComparison.OrdinalIgnoreCase) || tbl.Equals("Usuarios", StringComparison.OrdinalIgnoreCase))
                    continue;

                sb.AppendLine($@"IF OBJECT_ID(N'[{esquema}].[{tbl}]', N'U') IS NULL
BEGIN
    CREATE TABLE [{esquema}].[{tbl}]
    (
        iId{tbl}       INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_{esquema}_{tbl} PRIMARY KEY,
        {(esMultiCliente ? $"iIdCliente     INT               NOT NULL CONSTRAINT FK_{esquema}_{tbl}_Cli REFERENCES [{esquema}].[Clientes](iIdCliente)," : "")}
        vchNombre      VARCHAR(160)      NOT NULL,
        nvchDetalle    NVARCHAR(500)     NULL,
        bActivo        BIT               NOT NULL CONSTRAINT DF_{esquema}_{tbl}_Act DEFAULT (1),
        dtFechaAltaUTC DATETIME2(0)      NOT NULL CONSTRAINT DF_{esquema}_{tbl}_Alta DEFAULT (SYSUTCDATETIME())
    );
END
GO
");
            }

            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
            return file;
        }

        private static string EscribirPlanFundacional(
            int oficina,
            string pascal,
            string slug,
            string esquema,
            string repoDestino,
            string rutaSql,
            OfiaActaProyecto acta)
        {
            var dirPlan = Path.Combine(OfiaPcLocal.Planes(oficina), pascal);
            Directory.CreateDirectory(dirPlan);
            var file = Path.Combine(dirPlan, $"PLAN-001-fundacion-{slug}.md");

            var decisionLines = string.Join("\n", acta.BitacoraDecisiones.Select(d => $"- {d}"));
            var modsLines = string.Join("\n", acta.ModulosMvp.Select(m => $"- **{m}**"));

            var md = $@"# PLAN MAESTRO FUNDACIONAL — {pascal} (`{esquema}`)

- **Proyecto:** `{pascal}` (`{repoDestino}`)
- **Esquema SQL:** `{esquema}`
- **Agente Backend + Admin PWA:** `agente-{slug}`
{(acta.bIncluyeFrontendMaui ? $"- **Agente Frontend SharedUI + MAUI:** `agente-{slug}-front` (coordinado con `agente-frontend-maui`)" : "")}
- **Script SQL Inicial (pendiente revisión humana):** `{rutaSql}`

## 1. Propósito y Modelo Operativo
{acta.nvchPropositoNegocio}

- **Aislamiento:** {acta.vchTipoTenancy}
- **Roles iniciales:** {acta.nvchRolesAcceso}

## 2. Módulos MVP Acordados en Incubación
{modsLines}

## 3. Registro de Decisiones de Dirección (Acta Constitutiva)
{decisionLines}
";
            File.WriteAllText(file, md, new UTF8Encoding(false));
            return file;
        }

        private static void RegistrarAgentesYManifiesto(
            int oficina,
            string pascal,
            string slug,
            string esquema,
            string repoDestino,
            OfiaActaProyecto acta)
        {
            var pluginDir = OfiaPcLocal.Plugin(oficina);
            var agentsDir = Path.Combine(pluginDir, "agents");
            if (Directory.Exists(agentsDir))
            {
                var agBackPath = Path.Combine(agentsDir, $"agente-{slug}.md");
                File.WriteAllText(agBackPath, $@"---
name: agente-{slug}
description: Agente especialista Backend, SQL ({esquema}) y PWA Administrativa del proyecto {pascal}. Úsalo para planificar y programar capas .Share, .API y .PWA en {repoDestino} siguiendo Metodología Engrama y PlantillaPWA.
subagent: true
mainAgent: false
tools: [read_file, edit_file, write_file, run_command, manage_task, search_web]
---

# Rol: Agente Especialista Backend & Admin PWA de `{pascal}` (`agente-{slug}`)

Eres el ingeniero líder Backend y PWA Administrativa de **{pascal}** en `{repoDestino}` (Esquema SQL: **`{esquema}`**).
- **Modelo de Negocio:** {acta.nvchPropositoNegocio}
- **Tenancy y Roles:** {acta.vchTipoTenancy} ({acta.nvchRolesAcceso})
- **Regla Frontend Multiplataforma:** Para cualquier creación o modificación en `{pascal}.SharedUI`, `{pascal}.Client` o `{pascal}.Mobile` (`.NET MAUI`), coordínate o delega en `agente-{slug}-front` / `agente-frontend-maui` siguiendo `FRONTEND_SHAREDUI_MAUI.md`.
- **Worktree Permanente:** `D:\Proyectos\.worktrees\agente-{slug}` (`worktree/{slug}`).
- **BD 100% Read-Only:** Consulta con `db_readonly_query.py --project {slug}` y guarda scripts en `scripts-sql-pendientes/{pascal}/`.
", new UTF8Encoding(false));

                if (acta.bIncluyeFrontendMaui)
                {
                    var agFrontPath = Path.Combine(agentsDir, $"agente-{slug}-front.md");
                    File.WriteAllText(agFrontPath, $@"---
name: agente-{slug}-front
description: Agente especialista Frontend Multiplataforma (SharedUI + Web Client + .NET MAUI) del proyecto {pascal}. Con una sola modificación en {pascal}.SharedUI mantiene listas la Web y la App Móvil.
subagent: true
mainAgent: false
tools: [read_file, edit_file, write_file, run_command, manage_task, search_web]
---

# Rol: Especialista Frontend `SharedUI + MAUI` de `{pascal}` (`agente-{slug}-front`)

Eres responsable de `{pascal}.SharedUI`, `{pascal}.Client` (Blazor WASM) y `{pascal}.Mobile` (`.NET MAUI Blazor Hybrid`) siguiendo `FRONTEND_SHAREDUI_MAUI.md`.
- **Regla de Oro:** El 100% de páginas, componentes, servicios HTTP (`Add{pascal}SharedUI()`) y estilos viven en `{pascal}.SharedUI` para que un solo cambio actualice Web y App Móvil simultáneamente.
- **Worktree Permanente Aislado:** `D:\Proyectos\.worktrees\agente-{slug}-front` (`worktree/{slug}-front`).
", new UTF8Encoding(false));
                }
            }

            var agentesRoot = Directory.GetParent(OfiaPcLocal.Planes(oficina))?.FullName ?? OfiaPcLocal.Planes(oficina);
            var manifestPath = Path.Combine(agentesRoot, "registro-proyectos.json");
            var manifest = LeerJsonSeguro<RegistroProyectosManifest>(manifestPath) ?? new RegistroProyectosManifest();
            manifest.proyectos.RemoveAll(p => string.Equals(p.slug, slug, StringComparison.OrdinalIgnoreCase));
            manifest.proyectos.Add(new RegistroProyectoItem
            {
                slug = slug,
                nombreProyecto = pascal,
                esquemaSql = esquema,
                agenteBackend = $"agente-{slug}",
                agenteFrontend = acta.bIncluyeFrontendMaui ? $"agente-{slug}-front" : "agente-frontend-maui",
                rutaRepoAlan = $@"D:\Proyectos\{pascal}",
                rutaRepoMagdaleno = $@"C:\AgenteConecta\Conecta\{pascal}",
                carpetaSql = pascal
            });
            GuardarJsonSeguro(manifestPath, manifest);
        }

        private static async Task<string> SugerirEsquemaSqlLibreAsync(IConfiguration config, string nombreProyecto)
        {
            var ocupado = new HashSet<string>(EsquemasReservados, StringComparer.OrdinalIgnoreCase);
            foreach (var d in ObtenerDepartamentos(config))
                ocupado.Add(d.vchEsquemaSql);

            var rawCs = config.GetConnectionString("DefaultConnection") ?? config.GetConnectionString("EngramaCloudConnection");
            if (!string.IsNullOrWhiteSpace(rawCs))
            {
                try
                {
                    var b = new SqlConnectionStringBuilder(rawCs) { ApplicationIntent = ApplicationIntent.ReadOnly, ConnectTimeout = 5 };
                    await using var conn = new SqlConnection(b.ConnectionString);
                    await conn.OpenAsync();
                    await using var cmd = new SqlCommand("SELECT name FROM sys.schemas;", conn) { CommandTimeout = 5 };
                    await using var r = await cmd.ExecuteReaderAsync();
                    while (await r.ReadAsync())
                        ocupado.Add(r.GetString(0));
                }
                catch { }
            }

            var letras = Regex.Replace(nombreProyecto ?? "Conecta", "^Conecta", "", RegexOptions.IgnoreCase);
            letras = Regex.Replace(letras, "[^A-Za-z]", "").ToUpperInvariant();
            if (letras.Length < 2) letras = "NP";

            var cands = new List<string>
            {
                $"{letras[..2]}IA",
                letras.Length >= 3 ? $"{letras[0]}{letras[2]}IA" : $"{letras[0]}XIA"
            };
            for (char c = 'A'; c <= 'Z'; c++)
                cands.Add($"{letras[0]}{c}IA");

            return cands.FirstOrDefault(x => !ocupado.Contains(x)) ?? "NPIA";
        }

        private static List<OfiaDepartamentoProyecto> LeerDepartamentosSql(string cs)
        {
            var res = new List<OfiaDepartamentoProyecto>();
            using var conn = new SqlConnection(cs);
            conn.Open();
            using var chk = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'OFIA.DepartamentoProyecto', N'U') IS NOT NULL THEN 1 ELSE 0 END;", conn);
            if (Convert.ToInt32(chk.ExecuteScalar()) == 0)
                return res;

            using var cmd = new SqlCommand(@"
SELECT iIdDepartamento, vchCodigoZona, vchSlug, vchCodigoAgenteBack, vchCodigoAgenteFront,
       nvchNombreProyecto, nvchNombreDepartamento, vchEsquemaSql, vchColorHex, bIncluyeFrontendMaui,
       iIdOficinaSede, iOrdenAla, iRoomX, iRoomY, iRoomW, iRoomH, iDeskBackX, iDeskBackY, iDeskFrontX, iDeskFrontY,
       iPuertoApi, iPuertoPwaAdmin, iPuertoClientWeb, nvchRutaRepoAlan, nvchRutaRepoMagdaleno, bTieneWorker, bActivo, dtCreacion
FROM OFIA.DepartamentoProyecto WHERE bActivo = 1 ORDER BY iIdDepartamento;", conn);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                res.Add(new OfiaDepartamentoProyecto
                {
                    iIdDepartamento = r.GetInt32(0),
                    vchCodigoZona = r.GetString(1),
                    vchSlug = r.GetString(2),
                    vchCodigoAgenteBack = r.GetString(3),
                    vchCodigoAgenteFront = r.GetString(4),
                    nvchNombreProyecto = r.GetString(5),
                    nvchNombreDepartamento = r.GetString(6),
                    vchEsquemaSql = r.GetString(7),
                    vchColorHex = r.GetString(8),
                    bIncluyeFrontendMaui = r.GetBoolean(9),
                    iIdOficinaSede = r.GetInt32(10),
                    iOrdenAla = r.GetInt32(11),
                    iRoomX = r.GetInt32(12),
                    iRoomY = r.GetInt32(13),
                    iRoomW = r.GetInt32(14),
                    iRoomH = r.GetInt32(15),
                    iDeskBackX = r.GetInt32(16),
                    iDeskBackY = r.GetInt32(17),
                    iDeskFrontX = r.GetInt32(18),
                    iDeskFrontY = r.GetInt32(19),
                    iPuertoApi = r.GetInt32(20),
                    iPuertoPwaAdmin = r.GetInt32(21),
                    iPuertoClientWeb = r.GetInt32(22),
                    nvchRutaRepoAlan = r.GetString(23),
                    nvchRutaRepoMagdaleno = r.GetString(24),
                    bTieneWorker = r.GetBoolean(25),
                    bActivo = r.GetBoolean(26),
                    dtCreacion = DateTime.SpecifyKind(r.GetDateTime(27), DateTimeKind.Utc)
                });
            }
            return res;
        }

        private static async Task PersistirDepartamentoYAgentesSqlOpcionalAsync(
            IConfiguration config,
            OfiaDepartamentoProyecto d,
            List<OfiaAgenteEstado> agentes)
        {
            var cs = OfiaCampusSql.Cadena(config);
            if (string.IsNullOrWhiteSpace(cs)) return;

            try
            {
                await using var conn = new SqlConnection(cs);
                await conn.OpenAsync();

                foreach (var ag in agentes)
                {
                    const string sqlAg = @"
IF NOT EXISTS (SELECT 1 FROM OFIA.AgenteEstado WHERE iIdOficina = @ofi AND vchCodigoAgente = @cod)
    INSERT INTO OFIA.AgenteEstado
        (iIdOficina, vchCodigoAgente, nvchNombreMostrar, nvchRolCorto, vchColorAvatar, nvchProyectoObjetivo, nvchRutaRepositorio, vchEsquemaObjetivo, bSoloLectura, vchZonaActual, iCubiculoX, iCubiculoY, iPosX, iPosY, vchEstadoAnimacion, nvchPensamientoActual, bAutonomoActivo, iMinutosIntervaloPatrulla, iMotivacion, dtUltimoLatido)
    VALUES
        (@ofi, @cod, @nom, @rol, @col, @proy, @repo, @esq, 0, @zona, @cx, @cy, @cx, @cy, 'TYPING', @pens, 1, 30, 100, SYSUTCDATETIME());";
                    await using var cmdA = new SqlCommand(sqlAg, conn) { CommandTimeout = 10 };
                    cmdA.Parameters.AddWithValue("@ofi", ag.iIdOficina);
                    cmdA.Parameters.AddWithValue("@cod", ag.vchCodigoAgente);
                    cmdA.Parameters.AddWithValue("@nom", ag.nvchNombreMostrar);
                    cmdA.Parameters.AddWithValue("@rol", ag.nvchRolCorto);
                    cmdA.Parameters.AddWithValue("@col", ag.vchColorAvatar);
                    cmdA.Parameters.AddWithValue("@proy", ag.nvchProyectoObjetivo);
                    cmdA.Parameters.AddWithValue("@repo", ag.nvchRutaRepositorio);
                    cmdA.Parameters.AddWithValue("@esq", ag.vchEsquemaObjetivo);
                    cmdA.Parameters.AddWithValue("@zona", ag.vchZonaActual);
                    cmdA.Parameters.AddWithValue("@cx", ag.iCubiculoX);
                    cmdA.Parameters.AddWithValue("@cy", ag.iCubiculoY);
                    cmdA.Parameters.AddWithValue("@pens", ag.nvchPensamientoActual);
                    await cmdA.ExecuteNonQueryAsync();
                }

                await using var chk = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'OFIA.DepartamentoProyecto', N'U') IS NOT NULL THEN 1 ELSE 0 END;", conn);
                if (Convert.ToInt32(await chk.ExecuteScalarAsync()) == 1)
                {
                    const string sqlDep = @"
IF NOT EXISTS (SELECT 1 FROM OFIA.DepartamentoProyecto WHERE vchSlug = @slug)
    INSERT INTO OFIA.DepartamentoProyecto
        (vchCodigoZona, vchSlug, vchCodigoAgenteBack, vchCodigoAgenteFront, nvchNombreProyecto, nvchNombreDepartamento, vchEsquemaSql, vchColorHex, bIncluyeFrontendMaui, iIdOficinaSede, iOrdenAla, iRoomX, iRoomY, iRoomW, iRoomH, iDeskBackX, iDeskBackY, iDeskFrontX, iDeskFrontY, iPuertoApi, iPuertoPwaAdmin, iPuertoClientWeb, nvchRutaRepoAlan, nvchRutaRepoMagdaleno, bTieneWorker, bActivo)
    VALUES
        (@zona, @slug, @agB, @agF, @nomP, @nomD, @esq, @col, @front, @ofi, @ord, @rx, @ry, @rw, @rh, @dbx, @dby, @dfx, @dfy, @pApi, @pPwa, @pCli, @rAlan, @rMag, @wk, 1);";
                    await using var cmdD = new SqlCommand(sqlDep, conn) { CommandTimeout = 10 };
                    cmdD.Parameters.AddWithValue("@zona", d.vchCodigoZona);
                    cmdD.Parameters.AddWithValue("@slug", d.vchSlug);
                    cmdD.Parameters.AddWithValue("@agB", d.vchCodigoAgenteBack);
                    cmdD.Parameters.AddWithValue("@agF", d.vchCodigoAgenteFront);
                    cmdD.Parameters.AddWithValue("@nomP", d.nvchNombreProyecto);
                    cmdD.Parameters.AddWithValue("@nomD", d.nvchNombreDepartamento);
                    cmdD.Parameters.AddWithValue("@esq", d.vchEsquemaSql);
                    cmdD.Parameters.AddWithValue("@col", d.vchColorHex);
                    cmdD.Parameters.AddWithValue("@front", d.bIncluyeFrontendMaui);
                    cmdD.Parameters.AddWithValue("@ofi", d.iIdOficinaSede);
                    cmdD.Parameters.AddWithValue("@ord", d.iOrdenAla);
                    cmdD.Parameters.AddWithValue("@rx", d.iRoomX);
                    cmdD.Parameters.AddWithValue("@ry", d.iRoomY);
                    cmdD.Parameters.AddWithValue("@rw", d.iRoomW);
                    cmdD.Parameters.AddWithValue("@rh", d.iRoomH);
                    cmdD.Parameters.AddWithValue("@dbx", d.iDeskBackX);
                    cmdD.Parameters.AddWithValue("@dby", d.iDeskBackY);
                    cmdD.Parameters.AddWithValue("@dfx", d.iDeskFrontX);
                    cmdD.Parameters.AddWithValue("@dfy", d.iDeskFrontY);
                    cmdD.Parameters.AddWithValue("@pApi", d.iPuertoApi);
                    cmdD.Parameters.AddWithValue("@pPwa", d.iPuertoPwaAdmin);
                    cmdD.Parameters.AddWithValue("@pCli", d.iPuertoClientWeb);
                    cmdD.Parameters.AddWithValue("@rAlan", d.nvchRutaRepoAlan);
                    cmdD.Parameters.AddWithValue("@rMag", d.nvchRutaRepoMagdaleno);
                    cmdD.Parameters.AddWithValue("@wk", d.bTieneWorker);
                    await cmdD.ExecuteNonQueryAsync();
                }
            }
            catch { }
        }

        private static async Task SincronizarSesionSqlOpcionalAsync(IConfiguration config, OfiaSesionIncubacion s)
        {
            var cs = OfiaCampusSql.Cadena(config);
            if (string.IsNullOrWhiteSpace(cs)) return;
            try
            {
                await using var conn = new SqlConnection(cs);
                await conn.OpenAsync();
                await using var chk = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'OFIA.SesionIncubacion', N'U') IS NOT NULL THEN 1 ELSE 0 END;", conn);
                if (Convert.ToInt32(await chk.ExecuteScalarAsync()) == 0) return;

                const string sql = @"
IF EXISTS (SELECT 1 FROM OFIA.SesionIncubacion WHERE vchFolioIncubacion = @folio)
    UPDATE OFIA.SesionIncubacion
    SET nvchTituloIdea = @tit, vchEstatus = @est, iEtapaActual = @eta,
        nvchMensajesJson = @msgs, nvchActaDecisionesJson = @acta, dtActualizacion = SYSUTCDATETIME()
    WHERE vchFolioIncubacion = @folio;
ELSE
    INSERT INTO OFIA.SesionIncubacion (vchFolioIncubacion, iIdOficinaSolicitante, nvchTituloIdea, vchEstatus, iEtapaActual, nvchMensajesJson, nvchActaDecisionesJson)
    VALUES (@folio, @ofi, @tit, @est, @eta, @msgs, @acta);";
                await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 10 };
                cmd.Parameters.AddWithValue("@folio", s.vchFolioIncubacion);
                cmd.Parameters.AddWithValue("@ofi", s.iIdOficinaSolicitante);
                cmd.Parameters.AddWithValue("@tit", s.nvchTituloIdea);
                cmd.Parameters.AddWithValue("@est", s.vchEstatus);
                cmd.Parameters.AddWithValue("@eta", s.iEtapaActual);
                cmd.Parameters.AddWithValue("@msgs", JsonSerializer.Serialize(s.Mensajes, _jsonOpts));
                cmd.Parameters.AddWithValue("@acta", JsonSerializer.Serialize(s.Acta, _jsonOpts));
                await cmd.ExecuteNonQueryAsync();
            }
            catch { }
        }

        private static async Task<(int ExitCode, string Stdout, string Stderr)> EjecutarProcesoAsync(
            string exe, IEnumerable<string> args, string cwd, int timeoutSec, CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = cwd,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            psi.Environment["DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER"] = "1";
            psi.Environment["DOTNET_NOLOGO"] = "1";
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException($"No se pudo iniciar {exe}.");
            var outTask = proc.StandardOutput.ReadToEndAsync(ct);
            var errTask = proc.StandardError.ReadToEndAsync(ct);
            var waitTask = proc.WaitForExitAsync(ct);
            var done = await Task.WhenAny(waitTask, Task.Delay(TimeSpan.FromSeconds(timeoutSec), ct));
            if (done != waitTask)
            {
                try { proc.Kill(true); } catch { }
                return (-1, "", $"Timeout de {timeoutSec}s ejecutando {exe}");
            }
            return (proc.ExitCode, await outTask, await errTask);
        }

        private static string InferirNombrePascal(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return "";
            var mConecta = Regex.Match(texto, @"\b(Conecta[A-Za-z0-9]+)\b", RegexOptions.IgnoreCase);
            if (mConecta.Success) return LimpiarPascal(mConecta.Groups[1].Value);

            var palabras = Regex.Matches(texto, @"[A-Za-zÁÉÍÓÚáéíóúÑñ]{4,}")
                .Select(m => QuitarAcentos(m.Value))
                .Where(w => !new[] { "quiero", "hacer", "crear", "nuevo", "proyecto", "sistema", "para", "como", "donde", "tenga" }.Contains(w.ToLowerInvariant()))
                .Take(2)
                .Select(w => char.ToUpperInvariant(w[0]) + w[1..].ToLowerInvariant())
                .ToList();

            return palabras.Count > 0 ? "Conecta" + string.Join("", palabras) : "ConectaProyecto";
        }

        private static List<string> InferirModulosIniciales(string texto)
        {
            var low = (texto ?? "").ToLowerInvariant();
            if (low.Contains("crm") || low.Contains("prospecto") || low.Contains("cotiza"))
                return new List<string> { "Prospectos", "ClientesComerciales", "Cotizaciones", "SeguimientoActividades" };
            if (low.Contains("rh") || low.Contains("nomina") || low.Contains("personal") || low.Contains("asistencia"))
                return new List<string> { "Colaboradores", "Asistencias", "IncidenciasRH", "Departamentos" };
            if (low.Contains("cita") || low.Contains("agenda") || low.Contains("reserva"))
                return new List<string> { "Servicios", "AgendaCitas", "PacientesClientes", "Recordatorios" };
            if (low.Contains("inventario") || low.Contains("almacen") || low.Contains("producto"))
                return new List<string> { "Productos", "Almacenes", "MovimientosInventario", "OrdenesCompra" };
            return new List<string> { "CatalogosBase", "Operaciones", "Reportes" };
        }

        private static string LimpiarPascal(string? raw)
        {
            var sinAcentos = QuitarAcentos(raw ?? "");
            var partes = Regex.Matches(sinAcentos, @"[A-Za-z0-9]+")
                .Select(m => m.Value)
                .Where(s => s.Length > 0)
                .Select(s => char.ToUpperInvariant(s[0]) + s[1..])
                .ToList();
            var unido = string.Join("", partes);
            if (unido.Length > 0 && char.IsDigit(unido[0])) unido = "P" + unido;
            return unido.Length > 36 ? unido[..36] : unido;
        }

        private static string CrearSlug(string pascal) =>
            Regex.Replace((pascal ?? "").ToLowerInvariant(), @"[^a-z0-9]", "");

        private static string LimpiarEsquema(string? raw, string pascal)
        {
            var limpio = Regex.Replace((raw ?? "").ToUpperInvariant(), @"[^A-Z]", "");
            if (limpio.Length >= 3 && limpio.Length <= 6 && !EsquemasReservados.Contains(limpio))
                return limpio;
            var baseLetras = Regex.Replace(pascal.ToUpperInvariant(), "^CONECTA", "");
            if (baseLetras.Length < 2) baseLetras = "PR";
            return $"{baseLetras[..2]}IA";
        }

        private static string QuitarAcentos(string s) =>
            s.Replace('á', 'a').Replace('é', 'e').Replace('í', 'i').Replace('ó', 'o').Replace('ú', 'u')
             .Replace('Á', 'A').Replace('É', 'E').Replace('Í', 'I').Replace('Ó', 'O').Replace('Ú', 'U')
             .Replace('ñ', 'n').Replace('Ñ', 'N');

        private static List<string> ExtraerListaSeparada(string raw) =>
            raw.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
               .Where(x => x.Length >= 3 && x.Length <= 45)
               .Take(8)
               .ToList();

        private static void AgregarUnico(List<string> lista, string valor)
        {
            if (!lista.Contains(valor, StringComparer.OrdinalIgnoreCase))
                lista.Add(valor);
        }

        private static void EliminarDirectorioSeguro(string? dirPath)
        {
            if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath)) return;
            try
            {
                foreach (var file in Directory.EnumerateFiles(dirPath, "*", SearchOption.AllDirectories))
                {
                    try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
                }
                Directory.Delete(dirPath, true);
            }
            catch { }
        }

        private static string Recortar(string? s, int max) =>
            string.IsNullOrWhiteSpace(s) ? "" : (s.Length > max ? s[..max] + "..." : s);

        private static T? LeerJsonSeguro<T>(string path)
        {
            lock (_fileLock)
            {
                try
                {
                    if (!File.Exists(path)) return default;
                    return JsonSerializer.Deserialize<T>(File.ReadAllText(path, Encoding.UTF8), _jsonOpts);
                }
                catch { return default; }
            }
        }

        private static void GuardarJsonSeguro<T>(string path, T data)
        {
            lock (_fileLock)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var tmp = path + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(data, _jsonOpts), new UTF8Encoding(false));
                    File.Move(tmp, path, true);
                }
                catch { }
            }
        }
    }
}
