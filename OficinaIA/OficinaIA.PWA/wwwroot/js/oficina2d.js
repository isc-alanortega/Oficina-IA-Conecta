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
    const WORLD_H = 640;

    const ZONES = [
        { id: "OFICINA_PATRON", x: 380, y: 18, w: 340, h: 120, title: "👑 OFICINA DEL PATRÓN (ALAN)", bg: "#1E1B4B", border: "#F59E0B", glow: "rgba(245,158,11,0.22)" },
        { id: "CUB_GEO", x: 40, y: 155, w: 265, h: 130, title: "🛰️ GeoConecta [GCIA]", bg: "#0F2922", border: "#10B981" },
        { id: "CUB_NEG", x: 40, y: 305, w: 265, h: 130, title: "🏪 ConectaNegocios [CNIA]", bg: "#0F213A", border: "#3B82F6" },
        { id: "CUB_LAN", x: 40, y: 455, w: 265, h: 130, title: "🚀 ConectaLanding [CRO/SEO]", bg: "#2D1228", border: "#EC4899" },
        { id: "CUB_EST", x: 410, y: 155, w: 280, h: 115, title: "🧠 Estratega IA (Arquitectura)", bg: "#291D09", border: "#F59E0B" },
        { id: "SALA_JUNTAS", x: 390, y: 290, w: 320, h: 155, title: "🤝 SALA DE JUNTAS (WAR ROOM)", bg: "#172033", border: "#38BDF8" },
        { id: "CAFETERIA", x: 330, y: 470, w: 155, h: 135, title: "☕ CAFETERÍA", bg: "#1F242D", border: "#94A3B8" },
        { id: "SERVIDORES_SQL", x: 500, y: 470, w: 255, h: 135, title: "🗄️ SERVIDORES SQL (READ-ONLY)", bg: "#091E26", border: "#06B6D4" },
        { id: "CUB_SAN", x: 795, y: 155, w: 265, h: 130, title: "🏛️ SANTIAGOIA [SCIA]", bg: "#1E1538", border: "#8B5CF6" },
        { id: "CUB_QA", x: 795, y: 305, w: 265, h: 130, title: "🧪 QA E2E (Playwright)", bg: "#2C1219", border: "#EF4444" },
        { id: "WORKTREE_LAB", x: 795, y: 455, w: 265, h: 150, title: "⚙️ WORKTREE LAB (BUILD)", bg: "#132A1C", border: "#22C55E" }
    ];

    let sprites = {};
    let pendingFolders = 0;

    function init(canvasId, netRef, initialSnapshot) {
        canvas = document.getElementById(canvasId);
        if (!canvas) return;
        ctx = canvas.getContext("2d");
        dotNetRef = netRef;
        canvas.width = WORLD_W;
        canvas.height = WORLD_H;

        canvas.onclick = handleCanvasClick;

        if (initialSnapshot) {
            updateState(initialSnapshot);
        }

        if (animId) cancelAnimationFrame(animId);
        loop();
    }

    function updateState(snapshot) {
        if (!snapshot) return;
        pendingFolders = snapshot.iCarpetasPendientesPatron || 0;
        const list = snapshot.agentes || snapshot.Agentes || [];

        list.forEach(a => {
            const code = a.vchCodigoAgente;
            const targetX = a.iPosX || 180;
            const targetY = a.iPosY || 180;

            if (!sprites[code]) {
                sprites[code] = {
                    code,
                    name: a.nvchNombreMostrar,
                    role: a.nvchRolCorto,
                    color: a.vchColorAvatar || "#3B82F6",
                    x: targetX,
                    y: targetY,
                    tx: targetX,
                    ty: targetY,
                    anim: a.vchEstadoAnimacion || "TYPING",
                    thought: a.nvchPensamientoActual || "",
                    active: a.bAutonomoActivo !== false
                };
            } else {
                sprites[code].name = a.nvchNombreMostrar;
                sprites[code].color = a.vchColorAvatar || "#3B82F6";
                sprites[code].tx = targetX;
                sprites[code].ty = targetY;
                sprites[code].anim = a.vchEstadoAnimacion || "TYPING";
                sprites[code].thought = a.nvchPensamientoActual || "";
                sprites[code].active = a.bAutonomoActivo !== false;
            }
        });
    }

    function handleCanvasClick(evt) {
        if (!canvas || !dotNetRef) return;
        const rect = canvas.getBoundingClientRect();
        const scaleX = WORLD_W / rect.width;
        const scaleY = WORLD_H / rect.height;
        const mx = (evt.clientX - rect.left) * scaleX;
        const my = (evt.clientY - rect.top) * scaleY;

        // 1. Check click on any Agent ("Monito")
        for (const key of Object.keys(sprites)) {
            const s = sprites[key];
            const dist = Math.hypot(mx - s.x, my - s.y);
            if (dist <= 30) {
                dotNetRef.invokeMethodAsync("OnAgenteClickedFromCanvas", s.code);
                return;
            }
        }

        // 2. Check click on Boss Office
        const boss = ZONES[0];
        if (mx >= boss.x && mx <= boss.x + boss.w && my >= boss.y && my <= boss.y + boss.h) {
            dotNetRef.invokeMethodAsync("OnOficinaPatronClickedFromCanvas");
        }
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
        ctx.fillRect(0, 0, WORLD_W, WORLD_H);

        ctx.strokeStyle = "rgba(148, 163, 184, 0.06)";
        ctx.lineWidth = 1;
        for (let gx = 0; gx < WORLD_W; gx += 32) {
            ctx.beginPath(); ctx.moveTo(gx, 0); ctx.lineTo(gx, WORLD_H); ctx.stroke();
        }
        for (let gy = 0; gy < WORLD_H; gy += 32) {
            ctx.beginPath(); ctx.moveTo(0, gy); ctx.lineTo(WORLD_W, gy); ctx.stroke();
        }

        // Central corridors carpet
        ctx.fillStyle = "rgba(30, 41, 59, 0.55)";
        ctx.fillRect(312, 140, 72, 465);
        ctx.fillRect(720, 140, 68, 465);

        // Draw Rooms & Furniture
        ZONES.forEach(z => drawZone(z));
        drawFurniture();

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

    function drawFurniture() {
        // Boss executive desk + golden folders
        ctx.fillStyle = "#78350F";
        roundRect(ctx, 470, 54, 160, 42, 8);
        ctx.fill();
        ctx.strokeStyle = "#F59E0B";
        ctx.stroke();

        // Golden blinking folders on Boss desk
        if (pendingFolders > 0) {
            const pulse = 0.65 + 0.35 * Math.sin(tick * 0.12);
            ctx.save();
            ctx.globalAlpha = pulse;
            ctx.fillStyle = "#FBBF24";
            roundRect(ctx, 592, 60, 28, 22, 4);
            ctx.fill();
            ctx.restore();

            ctx.fillStyle = "#EF4444";
            ctx.beginPath();
            ctx.arc(622, 60, 11, 0, Math.PI * 2);
            ctx.fill();
            ctx.fillStyle = "#FFF";
            ctx.font = "bold 11px sans-serif";
            ctx.textAlign = "center";
            ctx.fillText(String(pendingFolders), 622, 64);
            ctx.textAlign = "left";
        } else {
            ctx.fillStyle = "#94A3B8";
            ctx.font = "11px sans-serif";
            ctx.fillText("Clic aquí para abrir Centro de Firmas", 462, 125);
        }

        // Desks in the 6 cubicles
        const desks = [
            { x: 115, y: 192, c: "#10B981" },
            { x: 115, y: 342, c: "#3B82F6" },
            { x: 115, y: 492, c: "#EC4899" },
            { x: 495, y: 192, c: "#F59E0B" },
            { x: 870, y: 192, c: "#8B5CF6" },
            { x: 870, y: 342, c: "#EF4444" }
        ];
        desks.forEach(d => {
            ctx.fillStyle = "#334155";
            roundRect(ctx, d.x, d.y, 110, 26, 5);
            ctx.fill();
            // Dual glowing monitors
            ctx.fillStyle = d.c;
            ctx.fillRect(d.x + 18, d.y + 4, 30, 8);
            ctx.fillRect(d.x + 58, d.y + 4, 30, 8);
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
