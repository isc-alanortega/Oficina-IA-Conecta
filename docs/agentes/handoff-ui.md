# Handoff UI — Conecta Software Oficina (`ui-lista`)

- **Estado:** `ui-lista`
- **Fecha (`America/Mexico_City`):** `2026-11-27`
- **Actualización:** Refactorización integral **Apple iPhone / iOS 18 Glassmorphism** con **cero emojis en toda la plataforma**, tarjetas de agente tipográficas con monogramas, cliente de tareas estilo **Apple Mail** con 8 buzones + ciclo de vida de 5 etapas y correcciones geométricas/interactivas 3D y 2D.

## Pantallas, Componentes y Motores Validados

1. **Centro Ejecutivo (`/`) — [Index.razor](file:///D:/Proyectos/OficinaIA/OficinaIA/OficinaIA.PWA/Pages/Index.razor) y [app.css](file:///D:/Proyectos/OficinaIA/OficinaIA/OficinaIA.PWA/wwwroot/css/app.css)**:
   - **Estética Espacial iOS 18 / visionOS**: Superficies esmeriladas multicapa (`backdrop-filter: blur(30px) saturate(190%)`), bordes especulares cenitales (`inset 0 1px 0 rgba(255,255,255,0.20)`), tipografía limpia SF Pro / Inter y números tabulares (`tabular-nums`) con **cero emojis**.
   - **Nuevas Tarjetas de Agentes (`.ios-agent-card`)**: Monograma tipográfico de 2 letras (`GC`, `CN`, `CL`, `SI`, `QA`, `EI`, `CC`, `PL`), indicador luminoso de disponibilidad, ubicación operativa, tarea activa limpia, barra minimalista de energía y acciones directas `Ubicar` / `Asignar`.
   - **Cliente de Tareas Estilo Apple Mail (`.ios-mail-shell`)**:
     - **8 Buzones con Contadores en Vivo**: `Por Aprobar`, `Pendientes en Cola`, `En Planeación`, `En Ejecución`, `Completadas`, `Con Atención`, `Rechazadas` y `Todas las Tareas`.
     - **Filtros y Ordenamiento**: Segmentación por Oficina (`Ambas`, `Alan`, `Magdaleno`), selector de `Proyecto`, selector de `Agente`, ordenamiento (`Más recientes`, `Atención prioritaria`, `Proyecto A-Z`) y búsqueda instantánea.
     - **Visor Detallado Tipo Correo**: Encabezados formales (`De`, `Para`, `Folio`, `Fecha`), **Línea de Tiempo de Ciclo de Vida de 5 Etapas** (`Planeación` -> `Aprobación` -> `Worktree` -> `QA E2E` -> `Entrega`), nota opcional de autorización, botón `Reintentar en Cola` para casos con error, `Ubicar Agente en 3D` y botones de copiado rápido para rama Git, worktree y script SQL pendiente.
     - **Responsividad Móvil iPhone (`<= 980px`)**: Navegación Drill-Down nativa entre lista de hilos y lector con botón `Volver a la lista`.

2. **Escenario 3D y Plano 2D — [oficina3d.js](file:///D:/Proyectos/OficinaIA/cursor/vista/oficina3d.js) y [oficina2d.js](file:///D:/Proyectos/OficinaIA/cursor/vista/oficina2d.js)**:
   - **Pisos de Direcciones sin Z-fighting ni rebordes rotos**: Partición disjunta en planta entre `OFICINA_MAG` / `ALA_MAG` y `OFICINA_ALAN` / `ALA_ALAN`, cotas `Y` escalonadas sin caras coplanares y muros retranqueados al ras exacto de la losa.
   - **Selección de Carpeta y Casos en Oficina de Magdaleno y Alan**: Porta-expedientes ejecutivo permanente con carpetas codificadas por estado (`Por aprobar`, `Con atención`, `En curso`), botón flotante `.ofia-folder-btn` aislado de transformaciones de `CSS2DRenderer` y de `OrbitControls`, y sincronización inmediata al conectar SignalR (`OficinaHub.SuscribirOficina`).

3. **Pantallas Secundarias y Notificaciones**:
   - **Autorización por Enlace (`/aprobacion-patron/{Token}`)**: Interfaz Glassmorphism limpia libre de emojis.
   - **Guía de Arquitectura (`/guia-engrama-core`), `MainLayout.razor`, `ToolbarSuperior.razor` y `BossSmtpNotificationService.cs`**: Unificados bajo el mismo sistema visual y 100% libres de emojis.
