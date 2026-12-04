/**
 * Motor Gráfico Top-Down 2D en Tiempo Real (60 FPS Optimizado) — Mega Campus Remodelado (1600 x 1060)
 * - Suites Departamentales Duales (Backend + Frontend SharedUI/MAUI + Landings) sin amontonamiento
 * - Mega Arena Gamer & Lounge Recreativo (1160 x 324) con 32 posiciones holgadas sin colisiones
 * - Pausa inteligente cuando la pestaña está en segundo plano (document.hidden)
 */
window.oficina2DEngine = (() => {
    let canvas = null;
    let ctx = null;
    let dotNetRef = null;
    let animId = null;
    let tick = 0;

    const WORLD_W = 1600;
    let worldH = 1060;

    const ZONES = [
        { id: "OFICINA_MAG",      x: 24,   y: 16,  w: 536,  h: 208, title: "Dirección · Magdaleno",              bg: "#134E4A", border: "#14B8A6", oficina: 2 },
        { id: "ZONA_INCUBADORA",  x: 584,  y: 16,  w: 432,  h: 208, title: "Incubadora de Proyectos (Back+Front)", bg: "#0C4A6E", border: "#0EA5E9", glow: true },
        { id: "OFICINA_ALAN",     x: 1040, y: 16,  w: 536,  h: 208, title: "Dirección · Alan",                   bg: "#78350F", border: "#F59E0B", oficina: 1 },
        { id: "ALA_MAG",          x: 24,   y: 248, w: 536,  h: 432, title: "Ala Departamental Magdaleno",        bg: "#172554", border: "#3B82F6", oficina: 2 },
        { id: "SALA_JUNTAS",      x: 584,  y: 248, w: 432,  h: 296, title: "Gran Sala Común & Estrategia IA",    bg: "#0F172A", border: "#38BDF8" },
        { id: "SERVIDORES_SQL",   x: 584,  y: 564, w: 432,  h: 116, title: "Centro de Datos SQL Read-Only",      bg: "#082F49", border: "#06B6D4" },
        { id: "ALA_ALAN",         x: 1040, y: 248, w: 536,  h: 432, title: "Ala Departamental Alan",             bg: "#2E1065", border: "#8B5CF6", oficina: 1 },
        { id: "SALA_VIDEOJUEGOS", x: 220,  y: 706, w: 1160, h: 324, title: "Mega Arena Gamer & Lounge Recreativo", bg: "#1E1B4B", border: "#D946EF", glow: true }
    ];

    let dynamicZones = [];
    let dynamicDesks = [];
    let sprites = {};
    let vista = 0;
    let campus = true;
    let foldersByOffice = { 1: 0, 2: 0 };
    let totalByOffice = { 1: 0, 2: 0 };

    const BOSSES = [
        { oficina: 2, zone: "OFICINA_MAG",  name: "Magdaleno", x: 292,  y: 78, color: "#14B8A6" },
        { oficina: 1, zone: "OFICINA_ALAN", name: "Alan",      x: 1308, y: 78, color: "#F59E0B" }
    ];

    function oficinaVisible(id) {
        return campus || vista === 0 || vista === id;
    }

    const ESCRITORIOS = {
        // Ala Oeste — Magdaleno (4 filas x 3 columnas espaciadas)
        "2:agente-geoconecta":           { x: 116, y: 318 },
        "2:agente-geoconecta-front":     { x: 292, y: 318 },
        "2:agente-conectacontrol":       { x: 468, y: 318 },
        "2:agente-conectanegocios":      { x: 116, y: 432 },
        "2:agente-conectanegocios-front":{ x: 292, y: 432 },
        "2:agente-conectalanding":       { x: 468, y: 432 },
        "2:agente-santiagoia":           { x: 116, y: 546 },
        "2:agente-santiagoia-front":     { x: 292, y: 546 },
        "2:agente-miradorlanding":       { x: 468, y: 546 },
        "2:agente-qa-e2e":               { x: 116, y: 646 },
        "2:agente-plantilla":            { x: 292, y: 646 },
        "2:agente-estratega-ia":         { x: 468, y: 646 },

        // Ala Este — Alan (4 filas x 3 columnas espaciadas)
        "1:agente-geoconecta":           { x: 1132, y: 318 },
        "1:agente-geoconecta-front":     { x: 1308, y: 318 },
        "1:agente-miradorlanding":       { x: 1484, y: 318 },
        "1:agente-conectanegocios":      { x: 1132, y: 432 },
        "1:agente-conectanegocios-front":{ x: 1308, y: 432 },
        "1:agente-conectalanding":       { x: 1484, y: 432 },
        "1:agente-santiagoia":           { x: 1132, y: 546 },
        "1:agente-santiagoia-front":     { x: 1308, y: 546 },
        "1:agente-oficinaia":            { x: 1484, y: 546 },
        "1:agente-qa-e2e":               { x: 1132, y: 646 },
        "1:agente-aguasmirador":         { x: 1308, y: 646 },
        "1:agente-estratega-ia":         { x: 1484, y: 646 },

        // Hub Central Incubadora Dual
        "1:agente-incubadora":           { x: 688, y: 148 },
        "2:agente-incubadora":           { x: 688, y: 148 },
        "1:agente-frontend-maui":        { x: 912, y: 148 },
        "2:agente-frontend-maui":        { x: 912, y: 148 }
    };

    const STATIC_DESKS = [
        // Magdaleno
        { x: 66,  y: 282, c: "#10B981", oficina: 2 },
        { x: 242, y: 282, c: "#34D399", oficina: 2, mobile: true },
        { x: 418, y: 282, c: "#0EA5E9", oficina: 2 },
        { x: 66,  y: 396, c: "#3B82F6", oficina: 2 },
        { x: 242, y: 396, c: "#8B5CF6", oficina: 2, mobile: true },
        { x: 418, y: 396, c: "#EC4899", oficina: 2 },
        { x: 66,  y: 510, c: "#7C3AED", oficina: 2 },
        { x: 242, y: 510, c: "#F472B6", oficina: 2, mobile: true },
        { x: 418, y: 510, c: "#F27A1A", oficina: 2 },
        { x: 66,  y: 610, c: "#EF4444", oficina: 2 },
        { x: 242, y: 610, c: "#14B8A6", oficina: 2 },
        { x: 418, y: 610, c: "#F59E0B", oficina: 2 },
        // Incubadora
        { x: 638, y: 110, c: "#0EA5E9", w: 100 },
        { x: 862, y: 110, c: "#EC4899", w: 100, mobile: true },
        // Alan
        { x: 1082, y: 282, c: "#10B981", oficina: 1 },
        { x: 1258, y: 282, c: "#34D399", oficina: 1, mobile: true },
        { x: 1434, y: 282, c: "#F27A1A", oficina: 1 },
        { x: 1082, y: 396, c: "#3B82F6", oficina: 1 },
        { x: 1258, y: 396, c: "#8B5CF6", oficina: 1, mobile: true },
        { x: 1434, y: 396, c: "#EC4899", oficina: 1 },
        { x: 1082, y: 510, c: "#7C3AED", oficina: 1 },
        { x: 1258, y: 510, c: "#F472B6", oficina: 1, mobile: true },
        { x: 1434, y: 510, c: "#06B6D4", oficina: 1 },
        { x: 1082, y: 610, c: "#EF4444", oficina: 1 },
        { x: 1258, y: 610, c: "#0EA5E9", oficina: 1 },
        { x: 1434, y: 610, c: "#F59E0B", oficina: 1 }
    ];

    const SLOTS_PATRON = {
        1: [
            { x: 1196, y: 152 }, { x: 1252, y: 152 }, { x: 1308, y: 152 }, { x: 1364, y: 152 }, { x: 1420, y: 152 },
            { x: 1224, y: 186 }, { x: 1280, y: 186 }, { x: 1336, y: 186 }, { x: 1392, y: 186 }
        ],
        2: [
            { x: 180, y: 152 }, { x: 236, y: 152 }, { x: 292, y: 152 }, { x: 348, y: 152 }, { x: 404, y: 152 },
            { x: 208, y: 186 }, { x: 264, y: 186 }, { x: 320, y: 186 }, { x: 376, y: 186 }
        ]
    };

    // 32 posiciones amplias dentro de la Mega Sala de Videojuegos (x: 260..1340, y: 770..985)
    const SLOTS_ARCADE = [
        { x: 280, y: 780 }, { x: 376, y: 780 }, { x: 472, y: 780 }, { x: 568, y: 780 }, { x: 664, y: 780 },
        { x: 760, y: 780 }, { x: 856, y: 780 }, { x: 952, y: 780 }, { x: 1048, y: 780 }, { x: 1144, y: 780 }, { x: 1240, y: 780 },
        { x: 310, y: 874 }, { x: 408, y: 874 }, { x: 506, y: 874 }, { x: 604, y: 874 }, { x: 702, y: 874 },
        { x: 800, y: 874 }, { x: 898, y: 874 }, { x: 996, y: 874 }, { x: 1094, y: 874 }, { x: 1192, y: 874 }, { x: 1290, y: 874 },
        { x: 300, y: 968 }, { x: 405, y: 968 }, { x: 510, y: 968 }, { x: 615, y: 968 }, { x: 720, y: 968 },
        { x: 825, y: 968 }, { x: 930, y: 968 }, { x: 1035, y: 968 }, { x: 1140, y: 968 }, { x: 1245, y: 968 }
    ];

    function destinoAgente(a, props, arcadeOrder) {
        const oficina = a.iIdOficina || 2;
        const key = `${oficina}:${a.vchCodigoAgente}`;
        const desk = ESCRITORIOS[key] || { x: a.iCubiculoX || a.iPosX || (oficina === 1 ? 1308 : 292), y: a.iCubiculoY || a.iPosY || 432 };

        const matchEst = (estados) => props.find(p => {
            const autor = p.iIdAgenteAutor ?? p.IIdAgenteAutor;
            const origen = p.iIdOficinaAutor ?? p.IIdOficinaAutor ?? oficina;
            const est = p.vchEstatus || p.VchEstatus || "";
            return autor === a.iIdAgente && origen === oficina && estados.includes(est);
        });
        const ofiEst = (estados) => props.some(p => {
            const origen = p.iIdOficinaAutor ?? p.IIdOficinaAutor;
            const est = p.vchEstatus || p.VchEstatus || "";
            return origen === oficina && estados.includes(est);
        });

        if (matchEst(["PLANEANDO"]) || a.vchZonaActual === "SALA_JUNTAS" || (a.vchCodigoAgente === "agente-estratega-ia" && ofiEst(["PLANEANDO"]))) {
            const ns = a.iIdAgente || 1;
            return { x: 688 + (ns % 5) * 56, y: ns % 2 === 0 ? 342 : 450, anim: "MEETING" };
        }
        if (matchEst(["VALIDANDO_QA"]) || a.vchZonaActual === "ZONA_QA" || (a.vchCodigoAgente === "agente-qa-e2e" && ofiEst(["VALIDANDO_QA"]))) {
            const qaDesk = ESCRITORIOS[`${oficina}:agente-qa-e2e`] || (oficina === 1 ? { x: 1132, y: 646 } : { x: 116, y: 646 });
            return a.vchCodigoAgente === "agente-qa-e2e"
                ? { x: qaDesk.x, y: qaDesk.y, anim: "TYPING" }
                : { x: qaDesk.x + 68, y: qaDesk.y - 6, anim: "QA_REVIEW" };
        }
        if (matchEst(["APROBADO_EN_COLA", "PROGRAMANDO_WORKTREE", "CORRIGIENDO_ERRORES"]) || (a.vchZonaActual === "CUBICULO" && (a.vchEstadoAnimacion === "BUILDING" || a.vchEstadoAnimacion === "FIXING"))) {
            return { x: desk.x, y: desk.y, anim: "TYPING" };
        }
        const firma = matchEst(["PENDIENTE_FIRMA_PATRON", "ENTREGANDO_REPORTE", "EN_REVISION_PATRON"]);
        if (firma || a.vchZonaActual === "OFICINA_PATRON") {
            const destOfi = firma ? ((firma.iIdOficinaDestino ?? firma.IIdOficinaDestino) || oficina) : oficina;
            const slots = SLOTS_PATRON[destOfi] || SLOTS_PATRON[2];
            const p = slots[(arcadeOrder ?? (a.iIdAgente || 0)) % slots.length];
            return { x: p.x, y: p.y, anim: "WAITING_APPROVAL" };
        }
        if (a.vchCodigoAgente === "agente-incubadora" || a.vchCodigoAgente === "agente-frontend-maui" || a.vchZonaActual === "ZONA_INCUBADORA") {
            return { x: desk.x, y: desk.y, anim: "TYPING" };
        }
        if (String(a.vchZonaActual || "").startsWith("DEPTO_")) {
            return { x: desk.x, y: desk.y, anim: "TYPING" };
        }
        const s = SLOTS_ARCADE[arcadeOrder % SLOTS_ARCADE.length];
        return { x: s.x, y: s.y, anim: "PLAYING_GAMES" };
    }

    function init(canvasId, netRef, initialSnapshot) {
        canvas = document.getElementById(canvasId);
        if (!canvas) return;
        ctx = canvas.getContext("2d", { alpha: false });
        dotNetRef = netRef;
        canvas.width = WORLD_W;
        canvas.height = worldH;
        canvas.onclick = handleCanvasClick;

        if (initialSnapshot) updateState(initialSnapshot);
        if (animId) cancelAnimationFrame(animId);
        loop();
    }

    function updateState(snapshot) {
        if (!snapshot) return;
        const rawVista = snapshot.iIdOficinaVista ?? snapshot.IIdOficinaVista;
        vista = typeof rawVista === "number" ? rawVista : 0;
        campus = !!(snapshot.bCampus ?? snapshot.BCampus) || vista === 0;

        const deptos = snapshot.departamentos || snapshot.Departamentos || [];
        dynamicZones = [];
        dynamicDesks = [];
        let maxY = 1060;
        deptos.forEach(d => {
            const rx = d.iRoomX ?? d.IRoomX ?? 1040;
            const ry = d.iRoomY ?? d.IRoomY ?? 1056;
            const rw = d.iRoomW ?? d.IRoomW ?? 536;
            const rh = d.iRoomH ?? d.IRoomH ?? 188;
            const sede = d.iIdOficinaSede ?? d.IIdOficinaSede ?? 1;
            const dual = !!(d.bIncluyeFrontendMaui ?? d.BIncluyeFrontendMaui);
            const col = d.vchColorHex || d.VchColorHex || "#0EA5E9";
            const deskBX = d.iDeskBackX ?? d.IDeskBackX ?? (rx + 128);
            const deskBY = d.iDeskBackY ?? d.IDeskBackY ?? (ry + 104);
            const deskFX = d.iDeskFrontX ?? d.IDeskFrontX ?? (rx + rw - 128);
            const deskFY = d.iDeskFrontY ?? d.IDeskFrontY ?? (ry + 104);
            const codB = d.vchCodigoAgenteBack || d.VchCodigoAgenteBack || "";
            const codF = d.vchCodigoAgenteFront || d.VchCodigoAgenteFront || "";

            if (codB) {
                ESCRITORIOS[`${sede}:${codB}`] = { x: deskBX, y: deskBY };
                dynamicDesks.push({ x: deskBX - 50, y: deskBY - 34, c: col, oficina: sede });
            }
            if (dual && codF) {
                ESCRITORIOS[`${sede}:${codF}`] = { x: deskFX, y: deskFY };
                dynamicDesks.push({ x: deskFX - 50, y: deskFY - 34, c: "#EC4899", oficina: sede, mobile: true });
            }
            dynamicZones.push({
                id: d.vchCodigoZona || d.VchCodigoZona || "DEPTO_NUEVO",
                x: rx, y: ry, w: rw, h: rh,
                title: d.nvchNombreDepartamento || d.NvchNombreDepartamento || "Nuevo Departamento",
                bg: "rgba(15, 23, 42, 0.88)",
                border: col,
                oficina: sede,
                glow: true
            });
            if (ry + rh + 28 > maxY) maxY = ry + rh + 28;
        });
        if (maxY !== worldH) {
            worldH = maxY;
            if (canvas) canvas.height = worldH;
        }

        const props = snapshot.propuestas || snapshot.Propuestas || [];
        foldersByOffice = { 1: 0, 2: 0 };
        totalByOffice = { 1: 0, 2: 0 };
        props.forEach(p => {
            const dest = p.iIdOficinaDestino ?? p.IIdOficinaDestino;
            const est = p.vchEstatus || p.VchEstatus || "";
            if (dest === 1 || dest === 2) {
                totalByOffice[dest]++;
                if (est === "PENDIENTE_FIRMA_PATRON" || est === "POSPUESTO" || est === "ERROR_COMPILACION" || est === "EN_REVISION_PATRON") foldersByOffice[dest]++;
            }
        });

        const list = snapshot.agentes || snapshot.Agentes || [];
        const seen = new Set();
        let arcadeCounter = 0;

        list.forEach((a) => {
            const ofi = a.iIdOficina || 2;
            const esHubIncubadora = (a.vchCodigoAgente === "agente-incubadora" || a.vchCodigoAgente === "agente-frontend-maui");
            if (esHubIncubadora && (campus ? ofi !== 1 : vista !== ofi)) return;
            if (!esHubIncubadora && !oficinaVisible(ofi)) return;

            const code = `${ofi}:${a.vchCodigoAgente}`;
            seen.add(code);
            const dest = destinoAgente(a, props, arcadeCounter++);
            const deskFallback = ESCRITORIOS[code] || { x: dest.x, y: dest.y };

            if (!sprites[code]) {
                sprites[code] = {
                    code,
                    name: a.nvchRolCorto || a.nvchNombreMostrar,
                    color: a.vchColorAvatar || "#3B82F6",
                    x: deskFallback.x,
                    y: deskFallback.y,
                    tx: dest.x,
                    ty: dest.y,
                    anim: dest.anim,
                    active: a.bAutonomoActivo !== false
                };
            } else {
                sprites[code].name = a.nvchRolCorto || a.nvchNombreMostrar;
                sprites[code].color = a.vchColorAvatar || "#3B82F6";
                sprites[code].tx = dest.x;
                sprites[code].ty = dest.y;
                sprites[code].anim = dest.anim;
                sprites[code].active = a.bAutonomoActivo !== false;
            }
        });
        Object.keys(sprites).forEach(k => { if (!seen.has(k)) delete sprites[k]; });
    }

    function handleCanvasClick(evt) {
        if (!canvas || !dotNetRef) return;
        const rect = canvas.getBoundingClientRect();
        const mx = (evt.clientX - rect.left) * (WORLD_W / rect.width);
        const my = (evt.clientY - rect.top) * (worldH / rect.height);

        for (const key of Object.keys(sprites)) {
            const s = sprites[key];
            if (Math.hypot(mx - s.x, my - s.y) <= 28) {
                dotNetRef.invokeMethodAsync("OnAgenteClickedFromCanvas", key);
                return;
            }
        }
        const incub = ZONES.find(z => z.id === "ZONA_INCUBADORA" && mx >= z.x && mx <= z.x + z.w && my >= z.y && my <= z.y + z.h);
        if (incub) {
            dotNetRef.invokeMethodAsync("OnIncubadoraClickedFromCanvas");
            return;
        }
        const boss = ZONES.find(z => z.id.startsWith("OFICINA_") && z.oficina && oficinaVisible(z.oficina) && mx >= z.x && mx <= z.x + z.w && my >= z.y && my <= z.y + z.h);
        if (boss) dotNetRef.invokeMethodAsync("OnOficinaPatronClickedFromCanvas", boss.oficina);
    }

    function loop() {
        animId = requestAnimationFrame(loop);
        if (document.hidden) return;
        tick++;
        stepPhysics();
        render();
    }

    function stepPhysics() {
        for (const key of Object.keys(sprites)) {
            const s = sprites[key];
            const dx = s.tx - s.x;
            const dy = s.ty - s.y;
            const dist = Math.hypot(dx, dy);
            if (dist > 1.8) {
                const speed = Math.min(4.2, dist * 0.09 + 1.2);
                s.x += (dx / dist) * speed;
                s.y += (dy / dist) * speed;
                s.walking = true;
            } else {
                s.x = s.tx;
                s.y = s.ty;
                s.walking = false;
            }
        }
    }

    function render() {
        if (!ctx) return;
        ctx.fillStyle = "#0B1120";
        ctx.fillRect(0, 0, WORLD_W, worldH);

        ctx.strokeStyle = "rgba(148, 163, 184, 0.05)";
        ctx.lineWidth = 1;
        for (let gx = 0; gx < WORLD_W; gx += 40) {
            ctx.beginPath(); ctx.moveTo(gx, 0); ctx.lineTo(gx, worldH); ctx.stroke();
        }
        for (let gy = 0; gy < worldH; gy += 40) {
            ctx.beginPath(); ctx.moveTo(0, gy); ctx.lineTo(WORLD_W, gy); ctx.stroke();
        }

        ZONES.forEach(z => { if (!z.oficina || oficinaVisible(z.oficina)) drawZone(z); });
        dynamicZones.forEach(z => { if (!z.oficina || oficinaVisible(z.oficina)) drawZone(z); });
        drawFurniture();
        BOSSES.filter(b => oficinaVisible(b.oficina)).forEach(drawBoss);

        const ordered = Object.values(sprites).sort((a, b) => a.y - b.y);
        ordered.forEach(s => drawAgent(s));
    }

    function drawZone(z) {
        ctx.save();
        roundRect(ctx, z.x, z.y, z.w, z.h, 14);
        ctx.fillStyle = z.bg;
        ctx.fill();
        ctx.lineWidth = z.glow ? 2.5 : 2;
        ctx.strokeStyle = z.border;
        ctx.stroke();

        ctx.fillStyle = "rgba(15, 23, 42, 0.80)";
        roundRect(ctx, z.x + 8, z.y + 8, z.w - 16, 26, 7);
        ctx.fill();

        ctx.fillStyle = "#F8FAFC";
        ctx.font = "bold 12px 'Inter', 'Segoe UI', sans-serif";
        ctx.fillText(z.title, z.x + 16, z.y + 25);
        ctx.restore();
    }

    function drawBoss(b) {
        const active = foldersByOffice[b.oficina] || 0;
        const total = totalByOffice[b.oficina] || 0;
        ctx.fillStyle = b.oficina === 2 ? "#115E59" : "#78350F";
        roundRect(ctx, b.x - 95, b.y + 26, 190, 38, 10);
        ctx.fill();
        ctx.strokeStyle = b.color;
        ctx.stroke();
        ctx.fillStyle = active > 0 ? "#FBBF24" : "#E2E8F0";
        ctx.font = "600 11.5px 'Inter', sans-serif";
        ctx.textAlign = "center";
        const txt = active > 0 ? `${active} activa(s) · Ver (${total})` : (total > 0 ? `Bandeja (${total} casos)` : "Abrir bandeja");
        ctx.fillText(txt, b.x, b.y + 49);
        ctx.fillStyle = b.color;
        ctx.beginPath();
        ctx.arc(b.x, b.y, 16, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = "#F8FAFC";
        ctx.font = "700 12px 'Inter', sans-serif";
        ctx.fillText(b.name, b.x, b.y - 22);
        ctx.textAlign = "left";
    }

    function drawFurniture() {
        const desks = [
            ...STATIC_DESKS.filter(d => !d.oficina || oficinaVisible(d.oficina)),
            ...dynamicDesks.filter(d => !d.oficina || oficinaVisible(d.oficina))
        ];
        desks.forEach(d => {
            const dw = d.w || 100;
            ctx.fillStyle = "#334155";
            roundRect(ctx, d.x, d.y, dw, 24, 5);
            ctx.fill();
            ctx.fillStyle = d.c;
            ctx.fillRect(d.x + 10, d.y + 4, Math.floor((dw - 26) / 2), 7);
            ctx.fillRect(d.x + 16 + Math.floor((dw - 26) / 2), d.y + 4, Math.floor((dw - 26) / 2), 7);
            if (d.mobile) {
                ctx.fillStyle = "#F472B6";
                ctx.fillRect(d.x + dw - 10, d.y + 12, 6, 9);
            }
        });

        // Mesa ovalada XL Sala de Juntas
        ctx.fillStyle = "#1E293B";
        ctx.strokeStyle = "#38BDF8";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.ellipse(800, 396, 130, 44, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();

        // 4 Racks SQL
        for (let r = 0; r < 4; r++) {
            const rx = 626 + r * 92;
            const ry = 606;
            ctx.fillStyle = "#0F172A";
            roundRect(ctx, rx, ry, 68, 48, 5);
            ctx.fill();
            ctx.strokeStyle = "#06B6D4";
            ctx.stroke();
            const ledOn = ((tick + r * 9) % 30) < 18;
            ctx.fillStyle = ledOn ? "#22D3EE" : "#0E7490";
            ctx.fillRect(rx + 10, ry + 12, 12, 6);
            ctx.fillRect(rx + 28, ry + 12, 12, 6);
            ctx.fillStyle = "#10B981";
            ctx.fillRect(rx + 10, ry + 28, 48, 5);
        }

        // Mega Sala de Videojuegos: 6 Arcades + 2 Pantallas Lounge + Air Hockey + Futbolito
        const arcCols = ["#EC4899", "#06B6D4", "#84CC16", "#F59E0B", "#8B5CF6", "#F43F5E"];
        arcCols.forEach((ac, idx) => {
            const ax = 258 + idx * 62;
            ctx.fillStyle = "#0F172A";
            roundRect(ctx, ax, 744, 46, 24, 4);
            ctx.fill();
            ctx.strokeStyle = ac;
            ctx.stroke();
        });

        // 2 Islas de Consolas Gigantes
        [720, 910].forEach(lx => {
            ctx.fillStyle = "#312E81";
            roundRect(ctx, lx, 744, 130, 20, 4);
            ctx.fill();
            ctx.strokeStyle = "#F472B6";
            ctx.stroke();
        });

        // Mesas Air-Hockey y Futbolito
        ctx.fillStyle = "#0284C7";
        roundRect(ctx, 1120, 748, 105, 52, 6);
        ctx.fill();
        ctx.fillStyle = "#15803D";
        roundRect(ctx, 1245, 748, 105, 52, 6);
        ctx.fill();
    }

    function drawAgent(s) {
        const bob = s.walking
            ? Math.sin(tick * 0.35) * 3.2
            : (s.anim === "TYPING" || s.anim === "BUILDING" ? Math.sin(tick * 0.22) * 1.2 : 0);

        ctx.save();
        ctx.fillStyle = "rgba(0,0,0,0.42)";
        ctx.beginPath();
        ctx.ellipse(s.x, s.y + 17, 14, 5.5, 0, 0, Math.PI * 2);
        ctx.fill();

        ctx.strokeStyle = s.color;
        ctx.lineWidth = 2.2;
        ctx.beginPath();
        ctx.arc(s.x, s.y + bob, 16, 0, Math.PI * 2);
        ctx.stroke();

        ctx.fillStyle = s.color;
        roundRect(ctx, s.x - 12, s.y - 5 + bob, 24, 17, 7);
        ctx.fill();

        ctx.fillStyle = "#FDE68A";
        ctx.beginPath();
        ctx.arc(s.x, s.y - 7 + bob, 9, 0, Math.PI * 2);
        ctx.fill();

        ctx.fillStyle = "#0F172A";
        ctx.fillRect(s.x - 4, s.y - 9 + bob, 2.3, 2.3);
        ctx.fillRect(s.x + 2, s.y - 9 + bob, 2.3, 2.3);

        ctx.font = "600 10.5px 'Inter', 'Segoe UI', sans-serif";
        const nameW = ctx.measureText(s.name).width + 12;
        ctx.fillStyle = "rgba(15, 23, 42, 0.92)";
        roundRect(ctx, s.x - nameW / 2, s.y + 20, nameW, 17, 5);
        ctx.fill();
        ctx.strokeStyle = s.color;
        ctx.lineWidth = 1;
        ctx.stroke();

        ctx.fillStyle = "#F8FAFC";
        ctx.textAlign = "center";
        ctx.fillText(s.name, s.x, s.y + 32);
        ctx.restore();
    }

    function roundRect(context, x, y, w, h, r) {
        context.beginPath();
        context.moveTo(x + r, y);
        context.arcTo(x + w, y, x + w, y + h, r);
        context.arcTo(x + w, y + h, x, y + h, r);
        context.arcTo(x, y + h, x, y, r);
        context.arcTo(x, y, x + w, y, r);
        context.closePath();
    }

    function dispose() {
        if (animId) cancelAnimationFrame(animId);
        animId = null;
    }

    return { init, updateState, dispose };
})();
