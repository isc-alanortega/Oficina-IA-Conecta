/**
 * Motor Gráfico Top-Down 2D en Tiempo Real (60 FPS) — OficinaIA (Vista aérea de la Oficina del Patrón y sus 6 Agentes)
 */
window.oficina2DEngine = (() => {
    let canvas = null;
    let ctx = null;
    let dotNetRef = null;
    let animId = null;
    let tick = 0;

    const WORLD_W = 1100;
    let worldH = 640;

    const ZONES = [
        { id: "ALA_MAG", x: 16, y: 206, w: 424, h: 418, title: "Ala Magdaleno", bg: "#172554", border: "#3B82F6", oficina: 2 },
        { id: "ALA_ALAN", x: 660, y: 206, w: 424, h: 418, title: "Ala Alan", bg: "#2E1065", border: "#8B5CF6", oficina: 1 },
        { id: "OFICINA_MAG", x: 16, y: 8, w: 424, h: 196, title: "Dirección · Magdaleno", bg: "#134E4A", border: "#14B8A6", oficina: 2 },
        { id: "OFICINA_ALAN", x: 660, y: 8, w: 424, h: 196, title: "Dirección · Alan", bg: "#78350F", border: "#F59E0B", oficina: 1 },
        { id: "ZONA_INCUBADORA", x: 452, y: 12, w: 196, h: 130, title: "Incubadora de Proyectos", bg: "#0C4A6E", border: "#0EA5E9", glow: true },
        { id: "SALA_JUNTAS", x: 452, y: 150, w: 196, h: 320, title: "Sala Común", bg: "#0F172A", border: "#38BDF8" },
        { id: "SALA_VIDEOJUEGOS", x: 446, y: 482, w: 206, h: 142, title: "Sala Recreativa y SQL", bg: "#1E1B4B", border: "#D946EF" }
    ];
    let dynamicZones = [];
    let dynamicDesks = [];

    let sprites = {};
    let vista = 0;
    let campus = true;
    let foldersByOffice = { 1: 0, 2: 0 };
    let totalByOffice = { 1: 0, 2: 0 };
    const BOSSES = [
        { oficina: 2, zone: "OFICINA_MAG", name: "Magdaleno", x: 228, y: 74, color: "#14B8A6" },
        { oficina: 1, zone: "OFICINA_ALAN", name: "Alan", x: 872, y: 74, color: "#F59E0B" }
    ];

    function oficinaVisible(id) {
        return campus || vista === 0 || vista === id;
    }

    const ESCRITORIOS = {
        "2:agente-geoconecta":      { x: 100, y: 310 },
        "2:agente-conectanegocios": { x: 230, y: 310 },
        "2:agente-conectalanding":  { x: 360, y: 310 },
        "2:agente-conectacontrol":  { x: 100, y: 460 },
        "2:agente-santiagoia":      { x: 230, y: 460 },
        "2:agente-estratega-ia":    { x: 360, y: 460 },
        "2:agente-qa-e2e":          { x: 150, y: 590 },
        "2:agente-plantilla":       { x: 310, y: 590 },
        "1:agente-geoconecta":      { x: 760, y: 310 },
        "1:agente-conectanegocios": { x: 900, y: 310 },
        "1:agente-conectalanding":  { x: 1030, y: 310 },
        "1:agente-santiagoia":      { x: 760, y: 470 },
        "1:agente-qa-e2e":          { x: 900, y: 470 },
        "1:agente-estratega-ia":    { x: 1030, y: 470 },
        "1:agente-incubadora":      { x: 498, y: 92 },
        "2:agente-incubadora":      { x: 498, y: 92 },
        "1:agente-frontend-maui":   { x: 602, y: 92 },
        "2:agente-frontend-maui":   { x: 602, y: 92 }
    };
    const SLOTS_PATRON = {
        1: [{ x: 804, y: 146 }, { x: 850, y: 146 }, { x: 896, y: 146 }, { x: 942, y: 146 }, { x: 827, y: 170 }, { x: 919, y: 170 }],
        2: [{ x: 160, y: 146 }, { x: 206, y: 146 }, { x: 252, y: 146 }, { x: 298, y: 146 }, { x: 183, y: 170 }, { x: 275, y: 170 }]
    };
    const SLOTS_ARCADE = [
        { x: 460, y: 506 }, { x: 496, y: 506 }, { x: 532, y: 506 }, { x: 568, y: 506 },
        { x: 458, y: 538 }, { x: 492, y: 538 }, { x: 526, y: 538 }, { x: 560, y: 538 }, { x: 588, y: 538 },
        { x: 460, y: 572 }, { x: 496, y: 572 }, { x: 532, y: 572 }, { x: 568, y: 572 },
        { x: 478, y: 604 }, { x: 522, y: 604 }, { x: 566, y: 604 }
    ];

    function destinoAgente(a, props, idx) {
        const oficina = a.iIdOficina || 2;
        const key = `${oficina}:${a.vchCodigoAgente}`;
        const desk = ESCRITORIOS[key] || { x: a.iCubiculoX || a.iPosX || 180, y: a.iCubiculoY || a.iPosY || 310 };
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
            return { x: 502 + (ns % 3) * 48, y: 268 + (ns % 2) * 84, anim: "MEETING" };
        }
        if (matchEst(["VALIDANDO_QA"]) || a.vchZonaActual === "ZONA_QA" || (a.vchCodigoAgente === "agente-qa-e2e" && ofiEst(["VALIDANDO_QA"]))) {
            const qaDesk = ESCRITORIOS[`${oficina}:agente-qa-e2e`] || (oficina === 1 ? { x: 900, y: 470 } : { x: 150, y: 590 });
            return a.vchCodigoAgente === "agente-qa-e2e"
                ? { x: qaDesk.x, y: qaDesk.y, anim: "TYPING" }
                : { x: qaDesk.x + (oficina === 2 ? 56 : -56), y: qaDesk.y - 8, anim: "QA_REVIEW" };
        }
        if (matchEst(["APROBADO_EN_COLA", "PROGRAMANDO_WORKTREE", "CORRIGIENDO_ERRORES"]) || (a.vchZonaActual === "CUBICULO" && a.vchEstadoAnimacion === "BUILDING")) {
            return { x: desk.x, y: desk.y, anim: "TYPING" };
        }
        const firma = matchEst(["PENDIENTE_FIRMA_PATRON", "ENTREGANDO_REPORTE", "EN_REVISION_PATRON"]);
        if (firma || a.vchZonaActual === "OFICINA_PATRON") {
            const destOfi = firma ? ((firma.iIdOficinaDestino ?? firma.IIdOficinaDestino) || oficina) : oficina;
            const slots = SLOTS_PATRON[destOfi] || SLOTS_PATRON[2];
            const p = slots[(idx ?? (a.iIdAgente || 0)) % slots.length];
            return { x: p.x, y: p.y, anim: "WAITING_APPROVAL" };
        }
        if (a.vchCodigoAgente === "agente-incubadora" || a.vchCodigoAgente === "agente-frontend-maui" || a.vchZonaActual === "ZONA_INCUBADORA") {
            return { x: desk.x, y: desk.y, anim: "TYPING" };
        }
        if (String(a.vchZonaActual || "").startsWith("DEPTO_")) {
            return { x: desk.x, y: desk.y, anim: "TYPING" };
        }
        const s = SLOTS_ARCADE[(idx ?? Math.max(0, (a.iIdAgente || 1) - 1)) % SLOTS_ARCADE.length];
        return { x: s.x, y: s.y, anim: "PLAYING_GAMES" };
    }

    function init(canvasId, netRef, initialSnapshot) {
        canvas = document.getElementById(canvasId);
        if (!canvas) return;
        ctx = canvas.getContext("2d");
        dotNetRef = netRef;
        canvas.width = WORLD_W;
        canvas.height = worldH;

        canvas.onclick = handleCanvasClick;

        if (initialSnapshot) {
            updateState(initialSnapshot);
        }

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
        let maxY = 640;
        deptos.forEach(d => {
            const rx = d.iRoomX ?? d.IRoomX ?? 660;
            const ry = d.iRoomY ?? d.IRoomY ?? 644;
            const rw = d.iRoomW ?? d.IRoomW ?? 424;
            const rh = d.iRoomH ?? d.IRoomH ?? 178;
            const sede = d.iIdOficinaSede ?? d.IIdOficinaSede ?? 1;
            const dual = !!(d.bIncluyeFrontendMaui ?? d.BIncluyeFrontendMaui);
            const col = d.vchColorHex || d.VchColorHex || "#0EA5E9";
            const deskBX = d.iDeskBackX ?? d.IDeskBackX ?? (rx + 98);
            const deskBY = d.iDeskBackY ?? d.IDeskBackY ?? (ry + 96);
            const deskFX = d.iDeskFrontX ?? d.IDeskFrontX ?? (rx + rw - 98);
            const deskFY = d.iDeskFrontY ?? d.IDeskFrontY ?? (ry + 96);
            const codB = d.vchCodigoAgenteBack || d.VchCodigoAgenteBack || "";
            const codF = d.vchCodigoAgenteFront || d.VchCodigoAgenteFront || "";

            if (codB) {
                ESCRITORIOS[`${sede}:${codB}`] = { x: deskBX, y: deskBY };
                dynamicDesks.push({ x: deskBX - 48, y: deskBY - 26, c: col, oficina: sede });
            }
            if (dual && codF) {
                ESCRITORIOS[`${sede}:${codF}`] = { x: deskFX, y: deskFY };
                dynamicDesks.push({ x: deskFX - 48, y: deskFY - 26, c: "#EC4899", oficina: sede, mobile: true });
            }
            dynamicZones.push({
                id: d.vchCodigoZona || d.VchCodigoZona || "DEPTO_NUEVO",
                x: rx, y: ry, w: rw, h: rh,
                title: d.nvchNombreDepartamento || d.NvchNombreDepartamento || "Nuevo Departamento",
                bg: "rgba(15, 23, 42, 0.86)",
                border: col,
                oficina: sede,
                glow: true
            });
            if (ry + rh + 24 > maxY) maxY = ry + rh + 24;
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

        list.forEach((a, idx) => {
            const ofi = a.iIdOficina || 2;
            const esHubIncubadora = (a.vchCodigoAgente === "agente-incubadora" || a.vchCodigoAgente === "agente-frontend-maui");
            if (esHubIncubadora && (campus ? ofi !== 1 : vista !== ofi)) return;
            if (!esHubIncubadora && !oficinaVisible(ofi)) return;

            const code = `${ofi}:${a.vchCodigoAgente}`;
            seen.add(code);
            const dest = destinoAgente(a, props, idx);
            const targetX = dest.x;
            const targetY = dest.y;
            const homeX = a.iPosX || 180;
            const homeY = a.iPosY || 180;

            if (!sprites[code]) {
                sprites[code] = {
                    code,
                    name: a.nvchRolCorto || a.nvchNombreMostrar,
                    role: a.nvchRolCorto,
                    color: a.vchColorAvatar || "#3B82F6",
                    x: homeX,
                    y: homeY,
                    tx: targetX,
                    ty: targetY,
                    anim: dest.anim,
                    thought: "",
                    active: a.bAutonomoActivo !== false
                };
            } else {
                sprites[code].name = a.nvchNombreMostrar;
                sprites[code].color = a.vchColorAvatar || "#3B82F6";
                sprites[code].tx = targetX;
                sprites[code].ty = targetY;
                sprites[code].anim = dest.anim;
                sprites[code].thought = "";
                sprites[code].name = a.nvchRolCorto || a.nvchNombreMostrar;
                sprites[code].active = a.bAutonomoActivo !== false;
            }
        });
        Object.keys(sprites).forEach(k => { if (!seen.has(k)) delete sprites[k]; });
    }

    function handleCanvasClick(evt) {
        if (!canvas || !dotNetRef) return;
        const rect = canvas.getBoundingClientRect();
        const scaleX = WORLD_W / rect.width;
        const scaleY = worldH / rect.height;
        const mx = (evt.clientX - rect.left) * scaleX;
        const my = (evt.clientY - rect.top) * scaleY;

        // 1. Check click on any Agent ("Monito")
        for (const key of Object.keys(sprites)) {
            const s = sprites[key];
            const dist = Math.hypot(mx - s.x, my - s.y);
            if (dist <= 30) {
                dotNetRef.invokeMethodAsync("OnAgenteClickedFromCanvas", key);
                return;
            }
        }

        const incub = ZONES.find(z => z.id === "ZONA_INCUBADORA" && mx >= z.x && mx <= z.x + z.w && my >= z.y && my <= z.y + z.h);
        if (incub) {
            dotNetRef.invokeMethodAsync("OnIncubadoraClickedFromCanvas");
            return;
        }

        // Buscar primero las oficinas ejecutivas (OFICINA_MAG / OFICINA_ALAN) antes que las alas grandes
        const boss = ZONES.find(z => z.id.startsWith("OFICINA_") && z.oficina && oficinaVisible(z.oficina) && mx >= z.x && mx <= z.x + z.w && my >= z.y && my <= z.y + z.h);
        if (boss) dotNetRef.invokeMethodAsync("OnOficinaPatronClickedFromCanvas", boss.oficina);
    }

    function loop() {
        tick++;
        stepPhysics();
        render();
        animId = requestAnimationFrame(loop);
    }

    function stepPhysics() {
        for (const key of Object.keys(sprites)) {
            const s = sprites[key];
            const dx = s.tx - s.x;
            const dy = s.ty - s.y;
            const dist = Math.hypot(dx, dy);
            if (dist > 1.8) {
                const speed = Math.min(3.4, dist * 0.09 + 1.1);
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

        // Floor background + subtle blueprint grid
        ctx.fillStyle = "#0B1120";
        ctx.fillRect(0, 0, WORLD_W, worldH);

        ctx.strokeStyle = "rgba(148, 163, 184, 0.06)";
        ctx.lineWidth = 1;
        for (let gx = 0; gx < WORLD_W; gx += 32) {
            ctx.beginPath(); ctx.moveTo(gx, 0); ctx.lineTo(gx, worldH); ctx.stroke();
        }
        for (let gy = 0; gy < worldH; gy += 32) {
            ctx.beginPath(); ctx.moveTo(0, gy); ctx.lineTo(WORLD_W, gy); ctx.stroke();
        }

        // Central corridors carpet
        ctx.fillStyle = "rgba(30, 41, 59, 0.55)";
        ctx.fillRect(312, 140, 72, worldH - 160);
        ctx.fillRect(720, 140, 68, worldH - 160);

        // Draw Rooms & Furniture
        ZONES.forEach(z => { if (!z.oficina || oficinaVisible(z.oficina)) drawZone(z); });
        dynamicZones.forEach(z => { if (!z.oficina || oficinaVisible(z.oficina)) drawZone(z); });
        drawFurniture();
        BOSSES.filter(b => oficinaVisible(b.oficina)).forEach(drawBoss);

        // Draw Agents sorted by Y (depth illusion)
        const ordered = Object.values(sprites).sort((a, b) => a.y - b.y);
        ordered.forEach(s => drawAgent(s));
    }

    function drawZone(z) {
        ctx.save();
        if (z.glow) {
            ctx.shadowColor = z.border;
            ctx.shadowBlur = 14;
        }
        roundRect(ctx, z.x, z.y, z.w, z.h, 12);
        ctx.fillStyle = z.bg;
        ctx.fill();
        ctx.shadowBlur = 0;
        ctx.lineWidth = 2;
        ctx.strokeStyle = z.border;
        ctx.stroke();

        // Header strip
        ctx.fillStyle = "rgba(15, 23, 42, 0.78)";
        roundRect(ctx, z.x + 6, z.y + 6, z.w - 12, 24, 6);
        ctx.fill();

        ctx.fillStyle = "#F8FAFC";
        ctx.font = "bold 11.5px 'Segoe UI', sans-serif";
        ctx.fillText(z.title, z.x + 14, z.y + 22);
        ctx.restore();
    }

    function drawBoss(b) {
        const active = foldersByOffice[b.oficina] || 0;
        const total = totalByOffice[b.oficina] || 0;
        ctx.fillStyle = b.oficina === 2 ? "#115E59" : "#78350F";
        roundRect(ctx, b.x - 82, b.y + 26, 164, 36, 9);
        ctx.fill();
        ctx.strokeStyle = b.color;
        ctx.stroke();
        ctx.fillStyle = active > 0 ? "#FBBF24" : "#E2E8F0";
        ctx.font = "600 11px -apple-system, BlinkMacSystemFont, 'Inter', sans-serif";
        ctx.textAlign = "center";
        const txt = active > 0 ? `${active} activa(s) · Ver (${total})` : (total > 0 ? `Bandeja (${total} casos)` : "Abrir bandeja");
        ctx.fillText(txt, b.x, b.y + 48);
        ctx.fillStyle = b.color;
        ctx.beginPath();
        ctx.arc(b.x, b.y, 15, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = "#F8FAFC";
        ctx.font = "600 11.5px -apple-system, BlinkMacSystemFont, 'Inter', sans-serif";
        ctx.fillText(b.name, b.x, b.y - 22);
        ctx.textAlign = "left";
    }

    function drawFurniture() {
        // Desks in the cubicles + Incubadora + Dynamic Departments
        const desks = [
            { x: 115, y: 192, c: "#10B981" },
            { x: 115, y: 342, c: "#3B82F6" },
            { x: 115, y: 492, c: "#EC4899" },
            { x: 462, y: 66, c: "#0EA5E9", w: 72 },
            { x: 566, y: 66, c: "#EC4899", w: 72, mobile: true },
            { x: 870, y: 192, c: "#8B5CF6" },
            { x: 870, y: 342, c: "#EF4444" },
            ...dynamicDesks.filter(d => !d.oficina || oficinaVisible(d.oficina))
        ];
        desks.forEach(d => {
            const dw = d.w || 110;
            ctx.fillStyle = "#334155";
            roundRect(ctx, d.x, d.y, dw, 26, 5);
            ctx.fill();
            // Dual glowing monitors
            ctx.fillStyle = d.c;
            ctx.fillRect(d.x + 12, d.y + 4, Math.floor((dw - 30) / 2), 8);
            ctx.fillRect(d.x + 18 + Math.floor((dw - 30) / 2), d.y + 4, Math.floor((dw - 30) / 2), 8);
            if (d.mobile) {
                ctx.fillStyle = "#F472B6";
                ctx.fillRect(d.x + dw - 10, d.y + 13, 6, 10);
            }
        });

        // War Room Oval Conference Table
        ctx.fillStyle = "#1E293B";
        ctx.strokeStyle = "#38BDF8";
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.ellipse(550, 375, 95, 38, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();

        // SQL Server Racks with blinking LEDs
        for (let r = 0; r < 3; r++) {
            const rx = 525 + r * 72;
            const ry = 505;
            ctx.fillStyle = "#0F172A";
            roundRect(ctx, rx, ry, 54, 42, 4);
            ctx.fill();
            ctx.strokeStyle = "#06B6D4";
            ctx.stroke();
            const ledOn = ((tick + r * 11) % 30) < 18;
            ctx.fillStyle = ledOn ? "#22D3EE" : "#0E7490";
            ctx.fillRect(rx + 8, ry + 10, 8, 5);
            ctx.fillRect(rx + 22, ry + 10, 8, 5);
            ctx.fillStyle = "#10B981";
            ctx.fillRect(rx + 8, ry + 22, 36, 4);
        }

        // Worktree Assembly Bench
        ctx.fillStyle = "#14532D";
        roundRect(ctx, 845, 495, 165, 34, 6);
        ctx.fill();
        ctx.strokeStyle = "#4ADE80";
        ctx.stroke();
    }

    function drawAgent(s) {
        const bob = s.walking
            ? Math.sin(tick * 0.35) * 3.5
            : (s.anim === "TYPING" || s.anim === "BUILDING" ? Math.sin(tick * 0.22) * 1.4 : 0);

        ctx.save();

        // Floor shadow
        ctx.fillStyle = "rgba(0,0,0,0.45)";
        ctx.beginPath();
        ctx.ellipse(s.x, s.y + 18, 15, 6, 0, 0, Math.PI * 2);
        ctx.fill();

        // Outer active ring
        ctx.strokeStyle = s.color;
        ctx.lineWidth = 2.5;
        ctx.beginPath();
        ctx.arc(s.x, s.y + bob, 17, 0, Math.PI * 2);
        ctx.stroke();

        // Character body/shoulders (Top-Down view)
        ctx.fillStyle = s.color;
        roundRect(ctx, s.x - 13, s.y - 6 + bob, 26, 18, 8);
        ctx.fill();

        // Head
        ctx.fillStyle = "#FDE68A";
        ctx.beginPath();
        ctx.arc(s.x, s.y - 7 + bob, 9.5, 0, Math.PI * 2);
        ctx.fill();
        ctx.strokeStyle = "#1E293B";
        ctx.lineWidth = 1.5;
        ctx.stroke();

        // Eyes
        ctx.fillStyle = "#0F172A";
        ctx.fillRect(s.x - 4, s.y - 9 + bob, 2.5, 2.5);
        ctx.fillRect(s.x + 2, s.y - 9 + bob, 2.5, 2.5);

        // Animated hands when typing or building
        if (s.anim === "TYPING" || s.anim === "BUILDING") {
            const hShift = Math.sin(tick * 0.5) * 2.5;
            ctx.fillStyle = "#FDE68A";
            ctx.beginPath(); ctx.arc(s.x - 9, s.y - 14 + hShift, 3.5, 0, Math.PI * 2); ctx.fill();
            ctx.beginPath(); ctx.arc(s.x + 9, s.y - 14 - hShift, 3.5, 0, Math.PI * 2); ctx.fill();
        }

        // Nameplate below sprite
        ctx.font = "bold 11px 'Segoe UI', sans-serif";
        const nameW = ctx.measureText(s.name).width + 14;
        ctx.fillStyle = "rgba(15, 23, 42, 0.9)";
        roundRect(ctx, s.x - nameW / 2, s.y + 21, nameW, 18, 6);
        ctx.fill();
        ctx.strokeStyle = s.color;
        ctx.lineWidth = 1;
        ctx.stroke();

        ctx.fillStyle = "#F8FAFC";
        ctx.textAlign = "center";
        ctx.fillText(s.name, s.x, s.y + 34);

        // Live speech/thought bubble above head
        if (s.thought) {
            const shortTxt = s.thought.length > 44 ? s.thought.substring(0, 42) + "…" : s.thought;
            ctx.font = "10.5px 'Segoe UI', sans-serif";
            const bw = Math.min(250, ctx.measureText(shortTxt).width + 16);
            const bx = Math.max(8, Math.min(WORLD_W - bw - 8, s.x - bw / 2));
            const by = s.y - 44 + bob;

            ctx.fillStyle = "rgba(255, 255, 255, 0.95)";
            roundRect(ctx, bx, by, bw, 20, 7);
            ctx.fill();
            ctx.fillStyle = "#0F172A";
            ctx.fillText(shortTxt, bx + bw / 2, by + 13.5);
        }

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
