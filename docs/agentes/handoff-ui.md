# Handoff UI — Conecta Software Oficina (`ui-lista`)

- **Estado:** `ui-lista`
- **Fecha (`America/Mexico_City`):** `2026-12-01`
- **Actualización:** Refactorización integral **Apple iPhone / iOS 18 Glassmorphism** con **cero emojis en toda la plataforma**, soporte Dual-Office (`Antigravity CLI` en Oficina Alan + `Cursor CLI` en Oficina Magdaleno) y nuevo **Sistema de Refinamiento Iterativo y Versionado de Planes Maestros (`v1` -> `v2` -> `v3`)**.

## Pantallas, Componentes y Motores Validados

1. **Centro Ejecutivo (`/`) — [Index.razor](file:///D:/Proyectos/OficinaIA/OficinaIA/OficinaIA.PWA/Pages/Index.razor) y [app.css](file:///D:/Proyectos/OficinaIA/OficinaIA/OficinaIA.PWA/wwwroot/css/app.css)**:
   - **Estética Espacial iOS 18 / visionOS**: Superficies esmeriladas multicapa (`backdrop-filter: blur(30px) saturate(190%)`), bordes especulares cenitales (`inset 0 1px 0 rgba(255,255,255,0.20)`), tipografía limpia SF Pro / Inter y números tabulares (`tabular-nums`) con **cero emojis**.
   - **Nuevas Tarjetas de Agentes (`.ios-agent-card`)**: Monograma tipográfico de 2 letras (`GC`, `CN`, `CL`, `SI`, `QA`, `EI`, `CC`, `PL`), indicador luminoso de disponibilidad, ubicación operativa, tarea activa limpia, barra minimalista de energía y acciones directas `Ubicar` / `Asignar`.
   - **Cliente de Tareas Estilo Apple Mail (`.ios-mail-shell`)**:
     - **9 Buzones con Contadores en Vivo**: `Por Aprobar`, `En Pruebas` (`EN_REVISION_PATRON`), `Pendientes en Cola`, `En Planeación`, `En Ejecución`, `Completadas`, `Con Atención`, `Rechazadas` y `Todas las Tareas`.
     - **Filtros y Ordenamiento**: Segmentación por Oficina (`Ambas`, `Alan`, `Magdaleno`), selector de `Proyecto`, selector de `Agente`, ordenamiento (`Más recientes`, `Atención prioritaria`, `Proyecto A-Z`) y búsqueda instantánea.
     - **Visor Detallado Tipo Correo**: Encabezados formales (`De`, `Para`, `Folio`, `Fecha`), **Línea de Tiempo de Ciclo de Vida de 5 Etapas** (`Planeación` -> `Aprobación` -> `Worktree` -> `QA E2E` -> `Entrega`), nota opcional de autorización, botón `Reintentar en Cola` para casos con error, `Ubicar Agente en 3D` y botones de copiado rápido para rama Git, worktree y script SQL pendiente.
     - **Responsividad Móvil iPhone (`<= 980px`)**: Navegación Drill-Down nativa entre lista de hilos y lector con botón `Volver a la lista`.

   - **Visibilidad Cross-Office en Planeación**: Cuando una orden está en `PLANEANDO`, la tarjeta en la lista y el lector de correo muestran en qué oficina y motor se arma (`Antigravity` en PC de Alan o `Cursor` en PC de Magdaleno) y si espera conexión de la otra oficina.
   - **Refinamiento Iterativo y Versionado de Planes Maestros (`v1` -> `v2` -> `v3`)**:
     - Compositor desplegable `.ios-refine-composer` (`Ajustar / Iterar Plan`) independiente de la nota operativa de ejecución, con selección de versión base y generación automática de nueva versión activa deshabilitando versiones previas (`bActivo = 0`).
     - Barra `.ios-version-rail` con píldoras interactivas (`vN · Activa` / `vK · Inactiva`), tarjeta de trazabilidad `.ios-lineage-card` (*Ajuste solicitado* + *Cambios aplicados*), banner `.ios-inactive-banner` con botón `Restaurar vK como Activa` y bloqueo preventivo del botón `Aprobar vN y Ejecutar` mientras se inspecciona una versión histórica inactiva.
   - **Mesa de Pruebas de Dirección (`EN_REVISION_PATRON` — `.ios-uat-gate`), Consultas Rápidas y Chat Multimodal con Imágenes**:
     - Al concluir compilación y QA, el agente permanece en guardia en `OFICINA_PATRON` sin cerrar el caso ni ir a la Sala Recreativa hasta que Dirección ejecute el script `.sql`, pruebe las pantallas y pulse `Confirmar 100% Probado y Cerrar Caso`.
     - **Captura Multimodal Estilo Antigravity (`ofiaAttachments.js` + `.ios-dropzone`)**: En las 4 cajas interactivas (`Consultar Duda`, `Reportar Error`, `Iterar Plan Maestro` y `Nueva Solicitud`), Dirección puede pegar recortes directo con **`Ctrl+V`**, arrastrar y soltar imágenes o pulsar `Adjuntar Captura` (compresión automática Canvas `1500px` WebP/JPEG, tira de miniaturas previas con borrado individual y visor **Lightbox iOS 18** a pantalla completa).
     - **Visión Real del Agente (`OfiaAdjuntoService.cs`)**: Las capturas validadas por Magic Bytes (`PNG/JPEG/WEBP`) se sincronizan entre oficinas sin DDL y se inyectan con `--add-dir` / espejo `.ofia-adjuntos` para que `agy.exe` y `cursor-agent` las inspeccionen visualmente con `read_file`.
     - **Segmented Control Dual**:
       1. **`Consultar Duda (Sin Reprogramar)`**: Plantillas rápidas de 1 clic (`.ios-qa-chip`) + capturas visuales + hilo conversacional `.ios-qa-thread` con bloques copiables de SQL/código sin cambiar `vchEstatus`, sin reprogramar y sin consumir tokens de correo.
       2. **`Reportar Error (Devolver a Programar)`**: Consola de fallos reales con soporte de capturas que devuelve al agente a `CORRIGIENDO_ERRORES`, además de opciones `Consultar Duda (Sin Reabrir)` y `Reabrir por Error en Pruebas` en tareas ya cerradas.

2. **Escenario 3D y Plano 2D — [oficina3d.js](file:///D:/Proyectos/OficinaIA/cursor/vista/oficina3d.js) y [oficina2d.js](file:///D:/Proyectos/OficinaIA/cursor/vista/oficina2d.js)**:
   - **Pisos de Direcciones sin Z-fighting ni rebordes rotos**: Partición disjunta en planta entre `OFICINA_MAG` / `ALA_MAG` y `OFICINA_ALAN` / `ALA_ALAN`, cotas `Y` escalonadas sin caras coplanares y muros retranqueados al ras exacto de la losa.
   - **Selección de Carpeta y Casos en Oficina de Magdaleno y Alan**: Porta-expedientes ejecutivo permanente con carpetas codificadas por estado (`Por aprobar`, `Con atención`, `En curso`), botón flotante `.ofia-folder-btn` aislado de transformaciones de `CSS2DRenderer` y de `OrbitControls`, y sincronización inmediata al conectar SignalR (`OficinaHub.SuscribirOficina`).

3. **Pantallas Secundarias y Notificaciones**:
   - **Autorización por Enlace (`/aprobacion-patron/{Token}`)**: Interfaz Glassmorphism limpia libre de emojis.
   - **Guía de Arquitectura (`/guia-engrama-core`), `MainLayout.razor`, `ToolbarSuperior.razor` y `BossSmtpNotificationService.cs`**: Unificados bajo el mismo sistema visual y 100% libres de emojis.
