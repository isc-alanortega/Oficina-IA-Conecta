# Handoff UI — `Conecta Software Oficina` (v2.0 Edición Videojuego 3D + Órdenes del Patrón + Sala Gamer)

- **Fecha (`America/Mexico_City`):** `2026-11-26`
- **Nombre Oficial del Producto:** **Conecta Software Oficina**
- **Estado:** `ui-lista`

## Novedades Implementadas en v2.0
1. **Identidad y Estética Videojuego Tycoon (`Conecta Software Oficina`):**
   - Tipografía gamer (`Fredoka` + `Plus Jakarta Sans`), campus exterior con césped verde y árboles 3D, cielo luminoso, tarjetas coloridas, barras de motivación `⚡%` por agente y dock rápido de salas.
2. **Órdenes Directas del Patrón (`📢 Pedir Tarea a un Agente`):**
   - Modal directo desde el HUD o desde cada agente para encargarle cualquier desarrollo en `PLAN_MAESTRO` o `MODO_TURBO` conectado a `Regla-MetodologiaEngrama`, `PlantillaPWA` y BD Read-Only.
3. **Cero Repetición de Planes Rechazados (Doble Blindaje C# + SQL):**
   - Si el Patrón rechaza un plan, ni el patrullero C# ni `dbo.spSaveOfiaPropuesta` vuelven a proponer jamás esa huella/título.
4. **Monito Exclusivo de Alan (`👑 El Patrón`) + Monitos 3D Realistas:**
   - Anatomía humana estilizada con cuello, nariz, orejas, ojos con iris/pupila, cejas, barba, corona ejecutiva, saco, corbata y extremidades de 2 segmentos (codos y rodillas).
   - Botón **`🕹️ Mover a mi Monito (Patrón)`** para pasear al personaje de Alan por toda la oficina con clic en el piso o `WASD`.
5. **Nueva `🎮 Sala de Videojuegos` + Navegación Ultra Fácil:**
   - 3 maquinitas Arcade RGB, TV curva con consola, sillones puff y mesa de air-hockey donde los agentes van a jugar y subir motivación al 100% cuando no tienen pendientes.
   - Clic izquierdo + arrastrar desplaza el mapa, `WASD`/flechas + cruceta en pantalla mueven la cámara suavemente y rueda acerca zoom.
