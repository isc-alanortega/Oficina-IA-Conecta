/**
 * CONECTA SOFTWARE OFICINA — Motor Videojuego Isométrico 3D (Three.js WebGL + CSS2DRenderer)
 * - Campus colorido estilo Tycoon / The Sims / Two Point Studio
 * - Monito exclusivo de "El Patrón" (Alan) en su oficina + Modo Caminar Libremente (WASD / Clic en piso)
 * - Monitos 3D articulados realistas (cabeza con facciones, peinados, codos, rodillas, saco, corbata, control gamer)
 * - Nueva Sala de Videojuegos (Maquinitas Arcade RGB, TV Curva + Consola, Sillones Puff y Futbolito)
 * - Navegación ultra cómoda: Clic Izquierdo Arrastrar = Moverse, Clic Derecho = Girar, Rueda = Zoom, WASD/Flechas
 */
import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { CSS2DRenderer, CSS2DObject } from 'three/addons/renderers/CSS2DRenderer.js';

const SCALE = 0.042;
const to3DX = (x2d) => (x2d - 550) * SCALE;
const to3DZ = (y2d) => (y2d - 320) * SCALE;

const ZONES_DEF = [
    { id: 'OFICINA_PATRON',   x: 370, y: 12,  w: 360, h: 128, title: '👑 Oficina del Patrón',    floor: 'wood_vip',     accent: 0xf59e0b },
    { id: 'CUB_GEO',          x: 35,  y: 152, w: 270, h: 132, title: '🛰️ GeoConecta [GCIA]',     floor: 'wood_sunny',   accent: 0x10b981 },
    { id: 'CUB_NEG',          x: 35,  y: 302, w: 270, h: 132, title: '🏪 ConectaNegocios',       floor: 'carpet_azure', accent: 0x3b82f6 },
    { id: 'CUB_LAN',          x: 35,  y: 452, w: 270, h: 145, title: '🚀 ConectaLanding',        floor: 'carpet_coral', accent: 0xec4899 },
    { id: 'CUB_EST',          x: 405, y: 155, w: 290, h: 118, title: '🧠 Estratega IA',          floor: 'wood_sunny',   accent: 0xf59e0b },
    { id: 'SALA_JUNTAS',      x: 390, y: 288, w: 320, h: 150, title: '🤝 Sala de Juntas',        floor: 'carpet_azure', accent: 0x0ea5e9 },
    { id: 'SALA_VIDEOJUEGOS', x: 322, y: 452, w: 225, h: 155, title: '🎮 Sala de Videojuegos',   floor: 'arcade_neon',  accent: 0xd946ef },
    { id: 'SERVIDORES_SQL',   x: 560, y: 452, w: 215, h: 155, title: '🗄️ Racks SQL Read-Only',   floor: 'tech_cyber',   accent: 0x06b6d4 },
    { id: 'CUB_SAN',          x: 795, y: 152, w: 270, h: 132, title: '🏛️ SANTIAGOIA [SCIA]',     floor: 'carpet_royal', accent: 0x8b5cf6 },
    { id: 'CUB_QA',           x: 795, y: 302, w: 270, h: 132, title: '🧪 QA E2E Playwright',     floor: 'wood_sunny',   accent: 0xef4444 },
    { id: 'WORKTREE_LAB',     x: 795, y: 452, w: 270, h: 155, title: '⚙️ Worktree Lab',          floor: 'tech_cyber',   accent: 0x22c55e }
];

const CHARACTER_PROFILES = {
    'PATRON_ALAN':            { skin: 0xf5cba7, hair: 0x1c1917, suit: 0x1e1b4b, shirt: 0xffffff, tie: 0xf59e0b, pants: 0x0f172a, hairStyle: 'pompadour', beard: true,  crown: true,  glasses: false, headset: false },
    'agente-estratega-ia':    { skin: 0xfad7b8, hair: 0x334155, suit: 0xf59e0b, shirt: 0xfffbeb, tie: 0x78350f, pants: 0x1e293b, hairStyle: 'parted',    beard: false, crown: false, glasses: true,  headset: false },
    'agente-geoconecta':      { skin: 0xedbb99, hair: 0x451a03, suit: 0x10b981, shirt: 0xecfdf5, tie: 0x064e3b, pants: 0x1e293b, hairStyle: 'spiky',     beard: false, crown: false, glasses: false, headset: true  },
    'agente-conectanegocios': { skin: 0xf5cba7, hair: 0x0f172a, suit: 0x2563eb, shirt: 0xeff6ff, tie: 0x1e3a8a, pants: 0x1f2937, hairStyle: 'parted',    beard: true,  crown: false, glasses: true,  headset: false },
    'agente-conectalanding':  { skin: 0xfde2c8, hair: 0x9a3412, suit: 0xec4899, shirt: 0xfdf2f8, tie: null,     pants: 0x312e81, hairStyle: 'stylish',   beard: false, crown: false, glasses: true,  headset: false },
    'agente-santiagoia':      { skin: 0xf3c6a5, hair: 0x27272a, suit: 0x8b5cf6, shirt: 0xf5f3ff, tie: 0x4c1d95, pants: 0x1e1b4b, hairStyle: 'classic',   beard: false, crown: false, glasses: false, headset: false },
    'agente-qa-e2e':          { skin: 0xebbc9a, hair: 0x18181b, suit: 0xef4444, shirt: 0xfef2f2, tie: null,     pants: 0x111827, hairStyle: 'spiky',     beard: false, crown: false, glasses: false, headset: true  }
};

let container = null;
let scene = null;
let camera = null;
let renderer = null;
let labelRenderer = null;
let controls = null;
let resizeObserver = null;
let dotNetRef = null;
let animId = null;
let clock = new THREE.Clock();

let interactiveRoots = [];
let walkableFloorMesh = null;
let agentRigs = {};
let bossRig = null;
let walkBossMode = false;

let bossFoldersGroup = null;
let sqlLedMeshes = [];
let arcadeScreenMats = [];
let followTargetCode = null;
let dayBrightMode = true;
let ambientHemi = null;
let sunLight = null;

let flyActive = false;
let flyGoalTarget = new THREE.Vector3(0, 0, 0);
let flyGoalCamPos = new THREE.Vector3(24, 29, 31);

let pointerDownPos = { x: 0, y: 0 };
const pressedKeys = new Set();

function makeWoodTexture(baseHex, grainHex) {
    const c = document.createElement('canvas');
    c.width = 256; c.height = 256;
    const g = c.getContext('2d');
    g.fillStyle = baseHex;
    g.fillRect(0, 0, 256, 256);
    g.fillStyle = grainHex;
    for (let y = 0; y < 256; y += 28) {
        g.fillRect(0, y, 256, 2);
        for (let x = (y % 56); x < 256; x += 64) {
            g.fillRect(x, y, 2, 28);
        }
    }
    const tex = new THREE.CanvasTexture(c);
    tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
    tex.repeat.set(4, 3);
    tex.colorSpace = THREE.SRGBColorSpace;
    return tex;
}

function makePatternTexture(c1, c2, divisions = 4, glowLine = null) {
    const c = document.createElement('canvas');
    c.width = 128; c.height = 128;
    const g = c.getContext('2d');
    const step = 128 / divisions;
    for (let y = 0; y < divisions; y++) {
        for (let x = 0; x < divisions; x++) {
            g.fillStyle = (x + y) % 2 === 0 ? c1 : c2;
            g.fillRect(x * step, y * step, step, step);
        }
    }
    if (glowLine) {
        g.strokeStyle = glowLine;
        g.lineWidth = 2;
        g.strokeRect(1, 1, 126, 126);
    }
    const tex = new THREE.CanvasTexture(c);
    tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
    tex.repeat.set(4, 4);
    tex.colorSpace = THREE.SRGBColorSpace;
    return tex;
}

function makeScreenTexture(accentHex, isGame = false) {
    const c = document.createElement('canvas');
    c.width = 128; c.height = 80;
    const g = c.getContext('2d');
    if (isGame) {
        // Pantalla colorida de videojuego retro / carreras / pelea
        const grad = g.createLinearGradient(0, 0, 0, 80);
        grad.addColorStop(0, '#3b0764');
        grad.addColorStop(0.55, '#db2777');
        grad.addColorStop(1, '#1e1b4b');
        g.fillStyle = grad;
        g.fillRect(0, 0, 128, 80);
        g.fillStyle = '#fde047';
        g.fillRect(14, 10, 42, 7);
        g.fillStyle = '#22c55e';
        g.fillRect(72, 10, 42, 7);
        g.fillStyle = '#38bdf8';
        g.fillRect(32, 36, 18, 28);
        g.fillStyle = '#f97316';
        g.fillRect(76, 34, 18, 30);
    } else {
        g.fillStyle = '#0f172a';
        g.fillRect(0, 0, 128, 80);
        g.fillStyle = '#' + accentHex.toString(16).padStart(6, '0');
        g.fillRect(8, 10, 56, 7);
        g.fillStyle = '#38bdf8';
        g.fillRect(8, 24, 92, 5);
        g.fillRect(8, 34, 72, 5);
        g.fillStyle = '#4ade80';
        g.fillRect(8, 46, 98, 5);
        g.fillStyle = '#fbbf24';
        g.fillRect(78, 56, 40, 14);
    }
    const tex = new THREE.CanvasTexture(c);
    tex.colorSpace = THREE.SRGBColorSpace;
    return tex;
}

function init(containerId, netRef, initialSnapshot) {
    dispose();
    container = document.getElementById(containerId);
    if (!container) return;
    dotNetRef = netRef;

    const width = container.clientWidth || 1050;
    const height = container.clientHeight || 640;

    scene = new THREE.Scene();
    scene.background = new THREE.Color(dayBrightMode ? 0x8ecae6 : 0x0f172a);
    scene.fog = new THREE.FogExp2(dayBrightMode ? 0x8ecae6 : 0x0f172a, 0.0045);

    camera = new THREE.PerspectiveCamera(28, width / height, 0.5, 250);
    camera.position.set(24, 29, 31);

    renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));
    renderer.setSize(width, height);
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 1.16;
    container.innerHTML = '';
    container.appendChild(renderer.domElement);

    labelRenderer = new CSS2DRenderer();
    labelRenderer.setSize(width, height);
    labelRenderer.domElement.style.position = 'absolute';
    labelRenderer.domElement.style.top = '0';
    labelRenderer.domElement.style.left = '0';
    labelRenderer.domElement.style.pointerEvents = 'none';
    container.appendChild(labelRenderer.domElement);

    controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true;
    controls.dampingFactor = 0.08;
    controls.screenSpacePanning = false; // Panning sobre el plano horizontal del piso como en Los Sims / Age of Empires!
    controls.panSpeed = 1.25;
    controls.rotateSpeed = 0.75;
    controls.zoomSpeed = 1.2;
    controls.minDistance = 6.2;
    controls.maxDistance = 68;
    controls.maxPolarAngle = Math.PI / 2.18;
    controls.minPolarAngle = 0.25;
    controls.target.set(0, 0.5, 0.5);

    // CONTROLES SÚPER CÓMODOS ESTILO VIDEOJUEGO TYCOON:
    // Clic Izquierdo + Arrastrar = MOVERSE por la oficina | Clic Derecho + Arrastrar = GIRAR cámara
    controls.mouseButtons = {
        LEFT: THREE.MOUSE.PAN,
        MIDDLE: THREE.MOUSE.DOLLY,
        RIGHT: THREE.MOUSE.ROTATE
    };
    controls.touches = {
        ONE: THREE.TOUCH.PAN,
        TWO: THREE.TOUCH.DOLLY_ROTATE
    };

    controls.addEventListener('start', () => {
        flyActive = false;
        if (!walkBossMode) followTargetCode = null;
    });

    setupLights();
    buildVibrantGameWorld();
    spawnBossCharacter();

    renderer.domElement.addEventListener('pointerdown', onPointerDown);
    renderer.domElement.addEventListener('pointerup', onPointerUp);
    window.addEventListener('keydown', onKeyDown);
    window.addEventListener('keyup', onKeyUp);

    resizeObserver = new ResizeObserver(() => onResize());
    resizeObserver.observe(container);

    if (initialSnapshot) {
        updateState(initialSnapshot);
    }

    clock.start();
    animate();
}

function setupLights() {
    ambientHemi = new THREE.HemisphereLight(0xfffbeb, 0x38bdf8, dayBrightMode ? 1.25 : 0.68);
    ambientHemi.position.set(0, 35, 0);
    scene.add(ambientHemi);

    sunLight = new THREE.DirectionalLight(0xfff7ed, dayBrightMode ? 1.85 : 1.05);
    sunLight.position.set(20, 36, 18);
    sunLight.castShadow = true;
    sunLight.shadow.mapSize.set(2048, 2048);
    sunLight.shadow.camera.near = 5;
    sunLight.shadow.camera.far = 95;
    sunLight.shadow.camera.left = -28;
    sunLight.shadow.camera.right = 28;
    sunLight.shadow.camera.top = 20;
    sunLight.shadow.camera.bottom = -20;
    sunLight.shadow.bias = -0.0004;
    scene.add(sunLight);

    const bounceLight = new THREE.DirectionalLight(0xfde68a, 0.48);
    bounceLight.position.set(-24, 16, -16);
    scene.add(bounceLight);
}

function buildVibrantGameWorld() {
    interactiveRoots = [];
    sqlLedMeshes = [];
    arcadeScreenMats = [];

    // 1. Parque Exterior Verde Estilo Juego Tycoon (Césped + Arbolitos Alegres + Vereda)
    const grassGeo = new THREE.CylinderGeometry(58, 60, 0.9, 48);
    const grassMat = new THREE.MeshStandardMaterial({ color: dayBrightMode ? 0x4ade80 : 0x14532d, roughness: 0.85 });
    const grassIsland = new THREE.Mesh(grassGeo, grassMat);
    grassIsland.position.set(0, -1.15, 0);
    grassIsland.receiveShadow = true;
    scene.add(grassIsland);

    // Árboles estilizados alrededor del campus
    [
        [-27, -14], [-28, 2], [-26, 14],
        [27, -13],  [28, 3],  [26, 14],
        [-14, -17], [14, -17], [0, -18]
    ].forEach(([tx, tz], i) => buildStylizedTree(tx, tz, 0.9 + (i % 3) * 0.2));

    // Losa arquitectónica del edificio
    const foundation = new THREE.Mesh(
        new THREE.BoxGeometry(47.8, 0.9, 28.4),
        new THREE.MeshStandardMaterial({ color: 0xf8fafc, roughness: 0.45 })
    );
    foundation.position.set(0, -0.52, 0);
    foundation.receiveShadow = true;
    foundation.castShadow = true;
    scene.add(foundation);

    // Piso caminable general (pasillos luminosos crema/madera clara)
    walkableFloorMesh = new THREE.Mesh(
        new THREE.BoxGeometry(46.8, 0.14, 27.4),
        new THREE.MeshStandardMaterial({ map: makeWoodTexture('#f1e4d1', '#e2ccb0'), roughness: 0.5 })
    );
    walkableFloorMesh.position.set(0, -0.06, 0);
    walkableFloorMesh.receiveShadow = true;
    scene.add(walkableFloorMesh);

    const floorMats = {
        wood_sunny:   new THREE.MeshStandardMaterial({ map: makeWoodTexture('#eab676', '#d29450'), roughness: 0.45 }),
        wood_vip:     new THREE.MeshStandardMaterial({ map: makeWoodTexture('#9a5828', '#743e18'), roughness: 0.35 }),
        carpet_azure: new THREE.MeshStandardMaterial({ map: makePatternTexture('#2563eb', '#1d4ed8', 4), roughness: 0.8 }),
        carpet_coral: new THREE.MeshStandardMaterial({ map: makePatternTexture('#ec4899', '#db2777', 4), roughness: 0.8 }),
        carpet_royal: new THREE.MeshStandardMaterial({ map: makePatternTexture('#7c3aed', '#6d28d9', 4), roughness: 0.8 }),
        arcade_neon:  new THREE.MeshStandardMaterial({ map: makePatternTexture('#3b0764', '#1e1b4b', 4, '#f472b6'), roughness: 0.32 }),
        tech_cyber:   new THREE.MeshStandardMaterial({ map: makePatternTexture('#0f172a', '#164e63', 4, '#22d3ee'), roughness: 0.38 })
    };

    // Paredes exteriores blancas luminosas con ventanales cielo
    const extWallMat = new THREE.MeshStandardMaterial({ color: 0xf8fafc, roughness: 0.45 });
    const winGlassMat = new THREE.MeshStandardMaterial({
        color: 0xbae6fd,
        emissive: 0x38bdf8,
        emissiveIntensity: 0.42,
        roughness: 0.1
    });
    const frameMat = new THREE.MeshStandardMaterial({ color: 0x334155, metalness: 0.4, roughness: 0.35 });

    const wallNorth = new THREE.Mesh(new THREE.BoxGeometry(47.0, 3.5, 0.36), extWallMat);
    wallNorth.position.set(0, 1.75, -13.6);
    wallNorth.castShadow = true; wallNorth.receiveShadow = true;
    scene.add(wallNorth);

    const wallWest = new THREE.Mesh(new THREE.BoxGeometry(0.36, 3.5, 27.6), extWallMat);
    wallWest.position.set(-23.4, 1.75, 0);
    wallWest.castShadow = true; wallWest.receiveShadow = true;
    scene.add(wallWest);

    [-16.5, -9.2, 9.2, 16.5].forEach(wx => addWindowPanel(wx, 1.9, -13.38, 5.4, 1.95, 0, winGlassMat, frameMat));
    [-8.0, -1.5, 5.5].forEach(wz => addWindowPanel(-23.18, 1.9, wz, 4.6, 1.95, Math.PI / 2, winGlassMat, frameMat));

    const glassPartMat = new THREE.MeshPhysicalMaterial({
        color: 0xe0f2fe,
        transparent: true,
        opacity: 0.36,
        roughness: 0.08
    });

    // Construir cada Sala Colorida
    ZONES_DEF.forEach(z => {
        const cx = to3DX(z.x + z.w / 2);
        const cz = to3DZ(z.y + z.h / 2);
        const w3 = z.w * SCALE;
        const d3 = z.h * SCALE;

        const roomGroup = new THREE.Group();
        roomGroup.userData = { type: 'ZONE', zoneId: z.id };

        const rFloor = new THREE.Mesh(new THREE.BoxGeometry(w3, 0.07, d3), floorMats[z.floor] || floorMats.wood_sunny);
        rFloor.position.set(cx, 0.035, cz);
        rFloor.receiveShadow = true;
        roomGroup.add(rFloor);

        const trim = new THREE.Mesh(
            new THREE.BoxGeometry(w3 + 0.1, 0.05, d3 + 0.1),
            new THREE.MeshStandardMaterial({ color: z.accent, emissive: z.accent, emissiveIntensity: 0.2, roughness: 0.3 })
        );
        trim.position.set(cx, 0.015, cz);
        roomGroup.add(trim);

        const wallH = z.id === 'OFICINA_PATRON' ? 2.55 : 2.0;
        addGlassPartition(roomGroup, cx, wallH / 2, cz - d3 / 2, w3, wallH, 0.08, glassPartMat, frameMat, z.accent);

        if (z.x < 300) {
            addGlassPartition(roomGroup, cx, wallH / 2, cz + d3 / 2, w3, wallH, 0.08, glassPartMat, frameMat, z.accent);
            addGlassPartition(roomGroup, cx + w3 / 2, wallH / 2, cz - d3 * 0.28, 0.08, wallH, d3 * 0.42, glassPartMat, frameMat, z.accent);
        } else if (z.x > 750) {
            addGlassPartition(roomGroup, cx + w3 / 2, wallH / 2, cz, 0.08, wallH, d3, glassPartMat, frameMat, z.accent);
            addGlassPartition(roomGroup, cx, wallH / 2, cz + d3 / 2, w3, wallH, 0.08, glassPartMat, frameMat, z.accent);
            addGlassPartition(roomGroup, cx - w3 / 2, wallH / 2, cz - d3 * 0.28, 0.08, wallH, d3 * 0.42, glassPartMat, frameMat, z.accent);
        } else {
            addGlassPartition(roomGroup, cx - w3 / 2, wallH / 2, cz + 0.2, 0.08, wallH, d3 * 0.78, glassPartMat, frameMat, z.accent);
            addGlassPartition(roomGroup, cx + w3 / 2, wallH / 2, cz + 0.2, 0.08, wallH, d3 * 0.78, glassPartMat, frameMat, z.accent);
        }

        const roomTagEl = document.createElement('div');
        roomTagEl.className = 'ofia-room-tag';
        roomTagEl.style.borderColor = '#' + z.accent.toString(16).padStart(6, '0');
        roomTagEl.textContent = z.title;
        const roomLabel = new CSS2DObject(roomTagEl);
        roomLabel.position.set(cx, wallH + 0.35, cz - d3 / 2 + 0.2);
        roomGroup.add(roomLabel);

        scene.add(roomGroup);
        interactiveRoots.push(roomGroup);
    });

    // Mobiliario por Sala
    buildBossOfficeSuite(to3DX(550), to3DZ(74));

    [
        { x2d: 175, y2d: 215, accent: 0x10b981 },
        { x2d: 175, y2d: 365, accent: 0x3b82f6 },
        { x2d: 175, y2d: 515, accent: 0xec4899 },
        { x2d: 550, y2d: 215, accent: 0xf59e0b },
        { x2d: 925, y2d: 215, accent: 0x8b5cf6 },
        { x2d: 925, y2d: 365, accent: 0xef4444 }
    ].forEach(ws => buildModernWorkstation(to3DX(ws.x2d), to3DZ(ws.y2d), ws.accent));

    buildWarRoom(to3DX(550), to3DZ(365));
    buildArcadeGameRoom(to3DX(434), to3DZ(530));
    buildSqlServerRoom(to3DX(668), to3DZ(530));
    buildWorktreeLab(to3DX(930), to3DZ(530));

    [
        [-21.8, -12.2], [-21.8, -0.5], [-21.8, 12.0],
        [-6.5, -12.2],  [6.5, -12.2],  [21.8, -12.2], [21.8, 4.8]
    ].forEach(([px, pz]) => buildPottedPlant(px, pz));
}

function buildStylizedTree(x, z, scale) {
    const g = new THREE.Group();
    const trunk = new THREE.Mesh(
        new THREE.CylinderGeometry(0.28 * scale, 0.42 * scale, 1.8 * scale, 10),
        new THREE.MeshStandardMaterial({ color: 0x78350f, roughness: 0.8 })
    );
    trunk.position.y = 0.2;
    trunk.castShadow = true;
    g.add(trunk);

    const colors = [0x22c55e, 0x16a34a, 0x4ade80];
    [[0, 1.6, 0, 1.25], [-0.55, 1.3, 0.35, 0.9], [0.55, 1.35, -0.3, 0.95]].forEach(([lx, ly, lz, r], idx) => {
        const crown = new THREE.Mesh(
            new THREE.SphereGeometry(r * scale, 14, 14),
            new THREE.MeshStandardMaterial({ color: colors[idx], roughness: 0.65 })
        );
        crown.position.set(lx * scale, ly * scale, lz * scale);
        crown.castShadow = true;
        g.add(crown);
    });
    g.position.set(x, -0.6, z);
    scene.add(g);
}

function addWindowPanel(x, y, z, w, h, rotY, glassMat, frameMat) {
    const g = new THREE.Group();
    g.add(new THREE.Mesh(new THREE.BoxGeometry(w, h, 0.08), glassMat));
    const barH = new THREE.Mesh(new THREE.BoxGeometry(w + 0.12, 0.09, 0.14), frameMat);
    const barV1 = new THREE.Mesh(new THREE.BoxGeometry(0.09, h + 0.12, 0.14), frameMat);
    barV1.position.x = -w * 0.25;
    const barV2 = barV1.clone(); barV2.position.x = w * 0.25;
    const topB = barH.clone(); topB.position.y = h / 2;
    const botB = barH.clone(); botB.position.y = -h / 2;
    g.add(barH, barV1, barV2, topB, botB);
    g.position.set(x, y, z);
    g.rotation.y = rotY;
    scene.add(g);
}

function addGlassPartition(parent, x, y, z, w, h, d, glassMat, frameMat, accentHex) {
    const glass = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), glassMat);
    glass.position.set(x, y, z);
    parent.add(glass);

    const topRail = new THREE.Mesh(
        new THREE.BoxGeometry(w + 0.04, 0.07, d + 0.04),
        new THREE.MeshStandardMaterial({ color: accentHex || 0x334155, roughness: 0.35 })
    );
    topRail.position.set(x, y + h / 2, z);
    parent.add(topRail);
}

/**
 * SALA DE VIDEOJUEGOS 3D: 3 Maquinitas Arcade Retro-Neón + TV Curva Gigante + Sillones Puff + Futbolito
 */
function buildArcadeGameRoom(cx, cz) {
    const g = new THREE.Group();
    const cabinetColors = [0xec4899, 0x06b6d4, 0x84cc16];

    // 3 Máquinas Arcade contra la pared Norte de la Sala Gamer
    cabinetColors.forEach((col, idx) => {
        const ax = cx - 2.6 + idx * 1.45;
        const az = cz - 2.3;
        const cab = new THREE.Group();

        const body = new THREE.Mesh(
            new THREE.BoxGeometry(1.05, 1.95, 0.85),
            new THREE.MeshStandardMaterial({ color: 0x1e1b4b, roughness: 0.35 })
        );
        body.position.y = 0.98;
        body.castShadow = true;
        cab.add(body);

        // Costados neón brillantes
        const trim = new THREE.Mesh(
            new THREE.BoxGeometry(1.09, 2.0, 0.12),
            new THREE.MeshStandardMaterial({ color: col, emissive: col, emissiveIntensity: 0.65 })
        );
        trim.position.set(0, 1.0, 0.35);
        cab.add(trim);

        // Pantalla de videojuego animada
        const scrMat = new THREE.MeshStandardMaterial({
            map: makeScreenTexture(col, true),
            emissive: col,
            emissiveIntensity: 0.55
        });
        arcadeScreenMats.push(scrMat);
        const scr = new THREE.Mesh(new THREE.PlaneGeometry(0.82, 0.58), scrMat);
        scr.position.set(0, 1.35, 0.44);
        scr.rotation.x = -0.18;
        cab.add(scr);

        // Tablero de palancas y botones arcade
        const deck = new THREE.Mesh(
            new THREE.BoxGeometry(0.96, 0.12, 0.42),
            new THREE.MeshStandardMaterial({ color: 0x0f172a })
        );
        deck.position.set(0, 0.95, 0.52);
        cab.add(deck);

        const joy = new THREE.Mesh(
            new THREE.SphereGeometry(0.06, 10, 10),
            new THREE.MeshStandardMaterial({ color: 0xfef08a, emissive: 0xfacc15, emissiveIntensity: 0.5 })
        );
        joy.position.set(-0.22, 1.06, 0.55);
        cab.add(joy);

        cab.position.set(ax, 0, az);
        g.add(cab);
    });

    // Zona Consola: TV 75" + Mueble RGB + 2 Sillones Puff (Beanbags) súper coloridos
    const tvStand = new THREE.Mesh(
        new THREE.BoxGeometry(2.3, 0.45, 0.6),
        new THREE.MeshStandardMaterial({ color: 0x0f172a })
    );
    tvStand.position.set(cx + 2.3, 0.24, cz - 2.2);
    g.add(tvStand);

    const bigTv = new THREE.Mesh(
        new THREE.BoxGeometry(2.2, 1.2, 0.08),
        new THREE.MeshStandardMaterial({ map: makeScreenTexture(0xf43f5e, true), emissive: 0xd946ef, emissiveIntensity: 0.35 })
    );
    bigTv.position.set(cx + 2.3, 1.25, cz - 2.3);
    g.add(bigTv);

    // Sillones Puff Gamer (Amarillo y Cian)
    [
        [cx + 1.65, cz - 0.35, 0xfacc15],
        [cx + 2.95, cz - 0.35, 0x38bdf8]
    ].forEach(([bx, bz, bcol]) => {
        const puff = new THREE.Mesh(
            new THREE.SphereGeometry(0.55, 16, 14),
            new THREE.MeshStandardMaterial({ color: bcol, roughness: 0.6 })
        );
        puff.scale.set(1.1, 0.68, 1.1);
        puff.position.set(bx, 0.36, bz);
        puff.castShadow = true;
        g.add(puff);
    });

    // Mesa de Air-Hockey / Futbolito luminosa abajo
    const hockey = new THREE.Mesh(
        new THREE.BoxGeometry(2.4, 0.16, 1.3),
        new THREE.MeshStandardMaterial({ color: 0x38bdf8, emissive: 0x0284c7, emissiveIntensity: 0.35 })
    );
    hockey.position.set(cx - 1.1, 0.85, cz + 1.55);
    hockey.castShadow = true;
    g.add(hockey);

    const hBase = new THREE.Mesh(
        new THREE.BoxGeometry(2.0, 0.8, 0.95),
        new THREE.MeshStandardMaterial({ color: 0x1e293b })
    );
    hBase.position.set(cx - 1.1, 0.4, cz + 1.55);
    g.add(hBase);

    scene.add(g);
}

function buildBossOfficeSuite(cx, cz) {
    const g = new THREE.Group();

    // Alfombra Roja/Dorada Presidencial
    const vipRug = new THREE.Mesh(
        new THREE.BoxGeometry(6.8, 0.03, 3.6),
        new THREE.MeshStandardMaterial({ color: 0x991b1b, roughness: 0.85 })
    );
    vipRug.position.set(cx, 0.08, cz);
    vipRug.receiveShadow = true;
    g.add(vipRug);

    const walnutMat = new THREE.MeshStandardMaterial({ color: 0x451a03, roughness: 0.3 });
    const goldMat = new THREE.MeshStandardMaterial({ color: 0xfbbf24, metalness: 0.75, roughness: 0.2 });

    // Gran Escritorio del Patrón (orientado mirando hacia toda su empresa al Sur +Z)
    const desk = new THREE.Mesh(new THREE.BoxGeometry(4.8, 0.15, 1.7), walnutMat);
    desk.position.set(cx, 1.02, cz + 0.2);
    desk.castShadow = true; desk.receiveShadow = true;
    g.add(desk);

    const frontShield = new THREE.Mesh(new THREE.BoxGeometry(4.6, 0.96, 0.14), walnutMat);
    frontShield.position.set(cx, 0.52, cz + 0.98);
    frontShield.castShadow = true;
    g.add(frontShield);

    const goldCrest = new THREE.Mesh(new THREE.BoxGeometry(4.65, 0.1, 0.16), goldMat);
    goldCrest.position.set(cx, 0.85, cz + 0.99);
    g.add(goldCrest);

    // Monitor Ultrawide Curvo del Patrón (de espaldas a la entrada para que Alan lo vea frente a su monito)
    const ultraMon = new THREE.Mesh(
        new THREE.BoxGeometry(1.9, 0.62, 0.06),
        new THREE.MeshStandardMaterial({ map: makeScreenTexture(0xf59e0b), emissive: 0xf59e0b, emissiveIntensity: 0.25 })
    );
    ultraMon.position.set(cx - 0.65, 1.44, cz + 0.55);
    ultraMon.rotation.y = Math.PI + 0.15;
    g.add(ultraMon);

    // Sillón Trono Ejecutivo Negro y Oro detrás del escritorio (mirando al Sur)
    buildOfficeChair(g, cx, cz - 0.88, 0xf59e0b, true);

    bossFoldersGroup = new THREE.Group();
    bossFoldersGroup.position.set(cx + 1.45, 1.12, cz + 0.25);
    g.add(bossFoldersGroup);

    scene.add(g);
}

/**
 * Crea el Monito 3D Exclusivo de Alan ("👑 EL PATRÓN") en su oficina (y caminable por todo el mapa!)
 */
function spawnBossCharacter() {
    const startX = to3DX(550);
    const startZ = to3DZ(53); // Justo en el sillón presidencial detrás de su escritorio

    bossRig = createRealisticHuman3D({
        code: 'PATRON_ALAN',
        name: '👑 Alan (El Patrón)',
        thought: 'Supervisando Conecta Software Oficina 🚀',
        badgeColor: '#F59E0B',
        isBoss: true,
        startX,
        startZ
    });
    bossRig.tx = startX;
    bossRig.tz = startZ;
    bossRig.defaultHomeX = startX;
    bossRig.defaultHomeZ = startZ;
}

function buildModernWorkstation(cx, cz, accentHex) {
    const g = new THREE.Group();
    const whiteMat = new THREE.MeshStandardMaterial({ color: 0xffffff, roughness: 0.3 });
    const legMat = new THREE.MeshStandardMaterial({ color: 0x64748b, metalness: 0.6, roughness: 0.3 });
    const darkMat = new THREE.MeshStandardMaterial({ color: 0x0f172a, roughness: 0.4 });
    const screenMat = new THREE.MeshStandardMaterial({
        map: makeScreenTexture(accentHex),
        emissive: accentHex,
        emissiveIntensity: 0.28,
        roughness: 0.2
    });

    const deskZ = cz - 0.88;
    const top = new THREE.Mesh(new THREE.BoxGeometry(3.4, 0.11, 1.38), whiteMat);
    top.position.set(cx, 0.98, deskZ);
    top.castShadow = true; top.receiveShadow = true;
    g.add(top);

    [-1.52, 1.52].forEach(dx => {
        const leg = new THREE.Mesh(new THREE.BoxGeometry(0.1, 0.96, 1.22), legMat);
        leg.position.set(cx + dx, 0.48, deskZ);
        leg.castShadow = true;
        g.add(leg);
    });

    [-0.6, 0.54].forEach((mx, idx) => {
        const monGroup = new THREE.Group();
        const bezel = new THREE.Mesh(new THREE.BoxGeometry(1.06, 0.66, 0.05), darkMat);
        const lcd = new THREE.Mesh(new THREE.PlaneGeometry(0.98, 0.58), screenMat);
        lcd.position.z = 0.03;
        const stand = new THREE.Mesh(new THREE.BoxGeometry(0.1, 0.32, 0.08), legMat);
        stand.position.set(0, -0.36, -0.03);
        monGroup.add(bezel, lcd, stand);
        monGroup.position.set(cx + mx, 1.46, deskZ - 0.25);
        monGroup.rotation.y = idx === 0 ? 0.18 : -0.18;
        bezel.castShadow = true;
        g.add(monGroup);
    });

    const kb = new THREE.Mesh(new THREE.BoxGeometry(0.7, 0.03, 0.25), darkMat);
    kb.position.set(cx - 0.05, 1.05, deskZ + 0.28);
    g.add(kb);

    const mug = new THREE.Mesh(
        new THREE.CylinderGeometry(0.085, 0.075, 0.19, 12),
        new THREE.MeshStandardMaterial({ color: accentHex, roughness: 0.25 })
    );
    mug.position.set(cx + 1.2, 1.13, deskZ + 0.25);
    g.add(mug);

    buildOfficeChair(g, cx, cz, accentHex, false);
    scene.add(g);
}

function buildOfficeChair(parent, x, z, colorHex, facingSouth = false) {
    const chair = new THREE.Group();
    const cushionMat = new THREE.MeshStandardMaterial({ color: colorHex, roughness: 0.45 });
    const frameMat = new THREE.MeshStandardMaterial({ color: 0x1e293b, metalness: 0.5, roughness: 0.4 });

    const seat = new THREE.Mesh(new THREE.BoxGeometry(0.82, 0.11, 0.8), cushionMat);
    seat.position.y = 0.58;
    seat.castShadow = true;

    const backrest = new THREE.Mesh(new THREE.BoxGeometry(0.78, facingSouth ? 1.15 : 0.88, 0.11), cushionMat);
    backrest.position.set(0, facingSouth ? 1.18 : 1.05, facingSouth ? -0.36 : 0.36);
    backrest.castShadow = true;

    const pole = new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.06, 0.5, 10), frameMat);
    pole.position.y = 0.3;

    const baseCross1 = new THREE.Mesh(new THREE.BoxGeometry(0.88, 0.05, 0.1), frameMat);
    baseCross1.position.y = 0.08;
    const baseCross2 = baseCross1.clone();
    baseCross2.rotation.y = Math.PI / 2;

    chair.add(seat, backrest, pole, baseCross1, baseCross2);
    chair.position.set(x, 0, z);
    parent.add(chair);
}

function updateBossFolders3D(count) {
    if (!bossFoldersGroup) return;
    while (bossFoldersGroup.children.length > 0) {
        bossFoldersGroup.remove(bossFoldersGroup.children[0]);
    }
    const visibleCount = Math.min(8, Math.max(0, count));
    const folderMat = new THREE.MeshStandardMaterial({
        color: 0xfbbf24,
        emissive: 0xf59e0b,
        emissiveIntensity: 0.5,
        roughness: 0.25
    });
    for (let i = 0; i < visibleCount; i++) {
        const f = new THREE.Mesh(new THREE.BoxGeometry(0.68, 0.075, 0.5), folderMat);
        f.position.set(0, i * 0.09, 0);
        f.rotation.y = (i % 2 === 0 ? 0.08 : -0.06);
        f.castShadow = true;
        bossFoldersGroup.add(f);
    }
}

function buildWarRoom(cx, cz) {
    const g = new THREE.Group();
    const tableTop = new THREE.Mesh(
        new THREE.CylinderGeometry(1.95, 1.95, 0.13, 32),
        new THREE.MeshStandardMaterial({ color: 0xffffff, roughness: 0.25 })
    );
    tableTop.scale.set(1.55, 1, 0.85);
    tableTop.position.set(cx, 0.96, cz);
    tableTop.castShadow = true; tableTop.receiveShadow = true;
    g.add(tableTop);

    const pedestal = new THREE.Mesh(
        new THREE.CylinderGeometry(0.45, 0.65, 0.92, 16),
        new THREE.MeshStandardMaterial({ color: 0x0284c7, metalness: 0.5 })
    );
    pedestal.position.set(cx, 0.46, cz);
    g.add(pedestal);

    const board = new THREE.Mesh(
        new THREE.BoxGeometry(4.4, 1.4, 0.08),
        new THREE.MeshStandardMaterial({ map: makeScreenTexture(0x38bdf8), emissive: 0x0284c7, emissiveIntensity: 0.25 })
    );
    board.position.set(cx, 1.58, cz - 2.85);
    g.add(board);

    scene.add(g);
}

function buildSqlServerRoom(cx, cz) {
    const rackMat = new THREE.MeshStandardMaterial({ color: 0x0f172a, metalness: 0.65, roughness: 0.35 });
    for (let i = -1; i <= 1; i++) {
        const rx = cx + i * 2.05;
        const rz = cz - 1.35;
        const rack = new THREE.Mesh(new THREE.BoxGeometry(1.38, 2.35, 1.1), rackMat);
        rack.position.set(rx, 1.18, rz);
        rack.castShadow = true;
        scene.add(rack);

        for (let row = 0; row < 4; row++) {
            const ledMat = new THREE.MeshStandardMaterial({ color: 0x22d3ee, emissive: 0x06b6d4, emissiveIntensity: 0.9 });
            const led = new THREE.Mesh(new THREE.BoxGeometry(0.92, 0.08, 0.04), ledMat);
            led.position.set(rx, 0.65 + row * 0.42, rz + 0.57);
            scene.add(led);
            sqlLedMeshes.push({ mesh: led, mat: ledMat, phase: i * 3 + row });
        }
    }
}

function buildWorktreeLab(cx, cz) {
    const bench = new THREE.Mesh(
        new THREE.BoxGeometry(4.6, 0.13, 1.5),
        new THREE.MeshStandardMaterial({ color: 0x15803d, roughness: 0.35 })
    );
    bench.position.set(cx, 0.98, cz - 0.95);
    bench.castShadow = true;
    scene.add(bench);

    const holoScreen = new THREE.Mesh(
        new THREE.BoxGeometry(2.8, 0.95, 0.06),
        new THREE.MeshStandardMaterial({ map: makeScreenTexture(0x22c55e), emissive: 0x22c55e, emissiveIntensity: 0.4 })
    );
    holoScreen.position.set(cx, 1.62, cz - 1.4);
    scene.add(holoScreen);
}

function buildPottedPlant(x, z) {
    const g = new THREE.Group();
    const pot = new THREE.Mesh(
        new THREE.CylinderGeometry(0.44, 0.34, 0.6, 14),
        new THREE.MeshStandardMaterial({ color: 0xfef3c7, roughness: 0.4 })
    );
    pot.position.y = 0.3;
    pot.castShadow = true;
    g.add(pot);

    const leafMat = new THREE.MeshStandardMaterial({ color: 0x22c55e, roughness: 0.45 });
    for (let i = 0; i < 6; i++) {
        const leaf = new THREE.Mesh(new THREE.SphereGeometry(0.38, 12, 12), leafMat);
        const ang = (i / 6) * Math.PI * 2;
        leaf.scale.set(1.15, 0.68, 0.85);
        leaf.position.set(Math.cos(ang) * 0.28, 0.8 + (i % 2) * 0.22, Math.sin(ang) * 0.28);
        leaf.castShadow = true;
        g.add(leaf);
    }
    g.position.set(x, 0, z);
    scene.add(g);
}

/**
 * MODELO HUMANO 3D ESTILIZADO REALISTA (Cabeza con facciones, cuello, saco con solapas, corbata,
 * codos y rodillas articulados, calzado detallado y control de videojuego cuando está en Sala Gamer)
 */
function createRealisticHuman3D({ code, name, thought, badgeColor, isBoss = false, startX = 0, startZ = 0 }) {
    const p = CHARACTER_PROFILES[code] || CHARACTER_PROFILES['agente-geoconecta'];

    const root = new THREE.Group();
    root.userData = { type: isBoss ? 'BOSS' : 'AGENT', code };

    const bodyPivot = new THREE.Group();
    root.add(bodyPivot);

    const skinMat  = new THREE.MeshStandardMaterial({ color: p.skin, roughness: 0.48 });
    const suitMat  = new THREE.MeshStandardMaterial({ color: p.suit, roughness: 0.42 });
    const shirtMat = new THREE.MeshStandardMaterial({ color: p.shirt, roughness: 0.35 });
    const pantsMat = new THREE.MeshStandardMaterial({ color: p.pants, roughness: 0.6 });
    const hairMat  = new THREE.MeshStandardMaterial({ color: p.hair, roughness: 0.65 });
    const darkMat  = new THREE.MeshStandardMaterial({ color: 0x0f172a, roughness: 0.3 });
    const whiteMat = new THREE.MeshStandardMaterial({ color: 0xffffff, roughness: 0.2 });

    // 1. Pelvis y Cinturón con hebilla
    const pelvis = new THREE.Mesh(new THREE.BoxGeometry(0.52, 0.22, 0.32), pantsMat);
    pelvis.position.y = 0.78;
    pelvis.castShadow = true;
    bodyPivot.add(pelvis);

    const belt = new THREE.Mesh(new THREE.BoxGeometry(0.54, 0.07, 0.34), darkMat);
    belt.position.y = 0.89;
    bodyPivot.add(belt);

    const buckle = new THREE.Mesh(
        new THREE.BoxGeometry(0.12, 0.08, 0.04),
        new THREE.MeshStandardMaterial({ color: 0xfbbf24, metalness: 0.8, roughness: 0.2 })
    );
    buckle.position.set(0, 0.89, 0.17);
    bodyPivot.add(buckle);

    // 2. Torso Anatómico (Saco / Blazer + Camisa Interior + Solapas + Corbata)
    const chest = new THREE.Mesh(new THREE.BoxGeometry(0.58, 0.62, 0.34), suitMat);
    chest.position.y = 1.22;
    chest.castShadow = true;
    bodyPivot.add(chest);

    const shirtFront = new THREE.Mesh(new THREE.BoxGeometry(0.24, 0.56, 0.04), shirtMat);
    shirtFront.position.set(0, 1.23, 0.165);
    bodyPivot.add(shirtFront);

    if (p.tie) {
        const tieMesh = new THREE.Mesh(
            new THREE.BoxGeometry(0.08, 0.42, 0.03),
            new THREE.MeshStandardMaterial({ color: p.tie, roughness: 0.35 })
        );
        tieMesh.position.set(0, 1.21, 0.19);
        bodyPivot.add(tieMesh);
    }

    // Cuello humano
    const neck = new THREE.Mesh(new THREE.CylinderGeometry(0.11, 0.12, 0.18, 12), skinMat);
    neck.position.y = 1.58;
    bodyPivot.add(neck);

    // 3. Cabeza Realista Estilizada (Cara, Orejas, Nariz, Ojos con Iris/Pupila, Cejas, Boca, Barba, Peinado)
    const headGroup = new THREE.Group();
    headGroup.position.set(0, 1.86, 0);

    const cranium = new THREE.Mesh(new THREE.SphereGeometry(0.3, 24, 24), skinMat);
    cranium.scale.set(0.96, 1.06, 0.95);
    cranium.castShadow = true;
    headGroup.add(cranium);

    // Orejas
    [-0.28, 0.28].forEach(ex => {
        const ear = new THREE.Mesh(new THREE.SphereGeometry(0.065, 10, 10), skinMat);
        ear.scale.set(0.5, 1.0, 0.7);
        ear.position.set(ex, -0.01, 0);
        headGroup.add(ear);
    });

    // Nariz 3D
    const nose = new THREE.Mesh(new THREE.ConeGeometry(0.045, 0.11, 10), skinMat);
    nose.rotation.x = Math.PI / 2;
    nose.position.set(0, -0.01, 0.3);
    headGroup.add(nose);

    // Ojos realistas (Esclerótica blanca + Pupila + Brillo + Cejas)
    [-0.1, 0.1].forEach(ox => {
        const sclera = new THREE.Mesh(new THREE.SphereGeometry(0.055, 12, 12), whiteMat);
        sclera.scale.set(1, 1.1, 0.5);
        sclera.position.set(ox, 0.05, 0.255);
        headGroup.add(sclera);

        const pupil = new THREE.Mesh(new THREE.SphereGeometry(0.032, 10, 10), darkMat);
        pupil.position.set(ox, 0.05, 0.282);
        headGroup.add(pupil);

        const brow = new THREE.Mesh(new THREE.BoxGeometry(0.1, 0.025, 0.03), hairMat);
        brow.position.set(ox, 0.13, 0.275);
        headGroup.add(brow);
    });

    // Sonrisa cálida
    const smile = new THREE.Mesh(
        new THREE.TorusGeometry(0.065, 0.014, 8, 16, Math.PI),
        new THREE.MeshStandardMaterial({ color: 0x7f1d1d })
    );
    smile.rotation.z = Math.PI;
    smile.position.set(0, -0.08, 0.268);
    headGroup.add(smile);

    // Barba ejecutiva estilizada (para El Patrón y algunos perfiles)
    if (p.beard) {
        const beard = new THREE.Mesh(new THREE.SphereGeometry(0.285, 18, 14, 0, Math.PI * 2, Math.PI * 0.52, Math.PI * 0.45), hairMat);
        beard.scale.set(0.95, 0.92, 0.98);
        beard.position.set(0, -0.03, 0.03);
        headGroup.add(beard);
    }

    // Peinado 3D Volumétrico
    const hairBack = new THREE.Mesh(new THREE.SphereGeometry(0.312, 20, 16, 0, Math.PI * 2, 0, Math.PI * 0.58), hairMat);
    hairBack.position.y = 0.03;
    hairBack.rotation.x = -0.22;
    headGroup.add(hairBack);

    if (p.hairStyle === 'pompadour' || p.hairStyle === 'stylish') {
        const quiff = new THREE.Mesh(new THREE.BoxGeometry(0.42, 0.14, 0.26), hairMat);
        quiff.position.set(0, 0.29, 0.12);
        quiff.rotation.x = -0.2;
        headGroup.add(quiff);
    } else if (p.hairStyle === 'spiky') {
        [-0.12, 0, 0.12].forEach(sx => {
            const spike = new THREE.Mesh(new THREE.ConeGeometry(0.09, 0.22, 8), hairMat);
            spike.position.set(sx, 0.34, 0.05);
            spike.rotation.z = -sx * 1.2;
            headGroup.add(spike);
        });
    }

    // Corona Dorada Ejecutiva para El Patrón (Alan)
    if (p.crown) {
        const crownMat = new THREE.MeshStandardMaterial({ color: 0xfbbf24, emissive: 0xf59e0b, emissiveIntensity: 0.4, metalness: 0.85, roughness: 0.15 });
        const crownRing = new THREE.Mesh(new THREE.CylinderGeometry(0.2, 0.17, 0.13, 12), crownMat);
        crownRing.position.set(0, 0.41, 0.02);
        headGroup.add(crownRing);
    }

    if (p.glasses) {
        const rimMat = new THREE.MeshStandardMaterial({ color: 0x0f172a, metalness: 0.7, roughness: 0.2 });
        [-0.1, 0.1].forEach(gx => {
            const frame = new THREE.Mesh(new THREE.BoxGeometry(0.13, 0.085, 0.025), rimMat);
            frame.position.set(gx, 0.05, 0.295);
            headGroup.add(frame);
        });
        const bridge = new THREE.Mesh(new THREE.BoxGeometry(0.08, 0.02, 0.025), rimMat);
        bridge.position.set(0, 0.06, 0.295);
        headGroup.add(bridge);
    }

    if (p.headset) {
        const hsMat = new THREE.MeshStandardMaterial({ color: 0x22d3ee, emissive: 0x06b6d4, emissiveIntensity: 0.35 });
        const band = new THREE.Mesh(new THREE.TorusGeometry(0.32, 0.032, 8, 20, Math.PI), hsMat);
        band.position.y = 0.03;
        headGroup.add(band);
        [-0.31, 0.31].forEach(cx => {
            const cup = new THREE.Mesh(new THREE.CylinderGeometry(0.09, 0.09, 0.06, 12), hsMat);
            cup.rotation.z = Math.PI / 2;
            cup.position.set(cx, 0.01, 0);
            headGroup.add(cup);
        });
    }

    bodyPivot.add(headGroup);

    // 4. Brazos Articulados de 2 Segmentos (Hombro -> Brazo -> Codo -> Antebrazo -> Mano + Control Gamer ocultable)
    let rightHandController = null;
    const buildArticulatedArm = (side) => {
        const shoulderPivot = new THREE.Group();
        shoulderPivot.position.set(side * 0.36, 1.46, 0);

        const upperArm = new THREE.Mesh(new THREE.CapsuleGeometry(0.082, 0.24, 8, 12), suitMat);
        upperArm.position.y = -0.15;
        upperArm.castShadow = true;
        shoulderPivot.add(upperArm);

        const elbowPivot = new THREE.Group();
        elbowPivot.position.set(0, -0.31, 0);
        shoulderPivot.add(elbowPivot);

        const foreArm = new THREE.Mesh(new THREE.CapsuleGeometry(0.072, 0.22, 8, 12), suitMat);
        foreArm.position.y = -0.14;
        foreArm.castShadow = true;
        elbowPivot.add(foreArm);

        const hand = new THREE.Mesh(new THREE.SphereGeometry(0.08, 12, 12), skinMat);
        hand.position.y = -0.3;
        elbowPivot.add(hand);

        if (side === 1) {
            // Control de Videojuego 3D (visible cuando está jugando en la Sala Gamer!)
            rightHandController = new THREE.Mesh(
                new THREE.BoxGeometry(0.24, 0.06, 0.14),
                new THREE.MeshStandardMaterial({ color: 0xf43f5e, emissive: 0xe11d48, emissiveIntensity: 0.3 })
            );
            rightHandController.position.set(-0.08, -0.32, 0.08);
            rightHandController.visible = false;
            elbowPivot.add(rightHandController);
        }

        bodyPivot.add(shoulderPivot);
        return { shoulderPivot, elbowPivot };
    };

    const leftArm = buildArticulatedArm(-1);
    const rightArm = buildArticulatedArm(1);

    // 5. Piernas Articuladas de 2 Segmentos (Cadera -> Muslo -> Rodilla -> Pantorrilla -> Zapato/Tenis con Suela)
    const buildArticulatedLeg = (side) => {
        const hipPivot = new THREE.Group();
        hipPivot.position.set(side * 0.15, 0.72, 0);

        const thigh = new THREE.Mesh(new THREE.CapsuleGeometry(0.098, 0.26, 8, 12), pantsMat);
        thigh.position.y = -0.17;
        thigh.castShadow = true;
        hipPivot.add(thigh);

        const kneePivot = new THREE.Group();
        kneePivot.position.set(0, -0.35, 0);
        hipPivot.add(kneePivot);

        const shin = new THREE.Mesh(new THREE.CapsuleGeometry(0.085, 0.26, 8, 12), pantsMat);
        shin.position.y = -0.16;
        shin.castShadow = true;
        kneePivot.add(shin);

        const shoe = new THREE.Mesh(new THREE.BoxGeometry(0.19, 0.1, 0.32), darkMat);
        shoe.position.set(0, -0.33, 0.06);
        shoe.castShadow = true;
        kneePivot.add(shoe);

        const sole = new THREE.Mesh(new THREE.BoxGeometry(0.2, 0.035, 0.33), whiteMat);
        sole.position.set(0, -0.37, 0.06);
        kneePivot.add(sole);

        bodyPivot.add(hipPivot);
        return { hipPivot, kneePivot };
    };

    const leftLeg = buildArticulatedLeg(-1);
    const rightLeg = buildArticulatedLeg(1);

    // Etiqueta Videojuego Flotante (Nombre + Barra Motivación + Globo Pensamiento)
    const labelWrap = document.createElement('div');
    labelWrap.className = 'ofia-agent-label';
    labelWrap.innerHTML = `
        <div class="ofia-thought-bubble"></div>
        <div class="ofia-name-badge ${isBoss ? 'ofia-boss-badge' : ''}" style="border-color:${badgeColor}">
            <span class="ofia-dot" style="background:${badgeColor}"></span>
            <span class="ofia-name-txt"></span>
        </div>
    `;
    const thoughtEl = labelWrap.querySelector('.ofia-thought-bubble');
    const nameEl = labelWrap.querySelector('.ofia-name-txt');
    nameEl.textContent = name;
    thoughtEl.textContent = thought || '';

    const cssLabel = new CSS2DObject(labelWrap);
    cssLabel.position.set(0, 2.52, 0);
    root.add(cssLabel);

    root.position.set(startX, 0, startZ);
    if (isBoss) root.scale.setScalar(1.08); // El Patrón impone presencia ejecutiva

    scene.add(root);
    interactiveRoots.push(root);

    return {
        code,
        isBoss,
        root,
        bodyPivot,
        headGroup,
        leftArm,
        rightArm,
        leftLeg,
        rightLeg,
        gamepad: rightHandController,
        thoughtEl,
        nameEl,
        tx: startX,
        tz: startZ,
        zone: isBoss ? 'OFICINA_PATRON' : 'CUBICULO',
        anim: isBoss ? 'BOSS_SUPERVISE' : 'TYPING',
        phaseOffset: Math.random() * Math.PI * 2
    };
}

function updateState(snapshot) {
    if (!snapshot || !scene) return;
    const folders = snapshot.iCarpetasPendientesPatron ?? snapshot.ICarpetasPendientesPatron ?? 0;
    updateBossFolders3D(folders);

    if (bossRig) {
        const patronName = snapshot.configuracion?.nvchNombrePatron || snapshot.Configuracion?.nvchNombrePatron || 'Alan (El Patrón)';
        bossRig.nameEl.textContent = `👑 ${patronName}`;
        if (!walkBossMode) {
            bossRig.thoughtEl.textContent = folders > 0
                ? `📋 Tengo ${folders} carpeta(s) dorada(s) listas en mi escritorio`
                : 'Supervisando mi equipo en Conecta Software Oficina 🚀';
        }
    }

    const list = snapshot.agentes || snapshot.Agentes || [];
    list.forEach(a => {
        const code = a.vchCodigoAgente;
        let rig = agentRigs[code];
        if (!rig) {
            rig = createRealisticHuman3D({
                code,
                name: a.nvchNombreMostrar || code,
                thought: a.nvchPensamientoActual || '',
                badgeColor: a.vchColorAvatar || '#3B82F6',
                isBoss: false,
                startX: to3DX(a.iPosX || 180),
                startZ: to3DZ(a.iPosY || 180)
            });
            agentRigs[code] = rig;
        }
        rig.tx = to3DX(a.iPosX || 180);
        rig.tz = to3DZ(a.iPosY || 180);
        rig.zone = a.vchZonaActual || 'CUBICULO';
        rig.anim = a.vchEstadoAnimacion || 'TYPING';
        const mot = a.iMotivacion ?? 95;
        rig.nameEl.textContent = `${a.nvchNombreMostrar || code} ⚡${mot}%`;

        const thought = a.nvchPensamientoActual || '';
        rig.thoughtEl.textContent = thought.length > 58 ? thought.substring(0, 56) + '…' : thought;
        rig.thoughtEl.style.display = thought ? 'block' : 'none';
    });
}

function animateCharacterRig(rig, dt, elapsed) {
    const dx = rig.tx - rig.root.position.x;
    const dz = rig.tz - rig.root.position.z;
    const dist = Math.hypot(dx, dz);

    if (rig.gamepad) {
        rig.gamepad.visible = (!rig.isBoss && rig.zone === 'SALA_VIDEOJUEGOS' && dist <= 0.12);
    }

    if (dist > 0.08) {
        // CAMINATA HUMANA NATURAL DE 2 SEGMENTOS (MUSLOS + RODILLAS + CODOS)
        const speed = Math.min(5.6, dist * 2.4 + 1.8) * dt;
        rig.root.position.x += (dx / dist) * Math.min(dist, speed);
        rig.root.position.z += (dz / dist) * Math.min(dist, speed);

        const targetYaw = Math.atan2(dx, dz);
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, targetYaw, 0.2);

        const w = elapsed * 10.5 + rig.phaseOffset;
        rig.bodyPivot.position.y = Math.abs(Math.sin(w)) * 0.075;
        rig.leftLeg.hipPivot.rotation.x = Math.sin(w) * 0.58;
        rig.leftLeg.kneePivot.rotation.x = Math.max(0, -Math.cos(w) * 0.65);
        rig.rightLeg.hipPivot.rotation.x = -Math.sin(w) * 0.58;
        rig.rightLeg.kneePivot.rotation.x = Math.max(0, Math.cos(w) * 0.65);

        rig.leftArm.shoulderPivot.rotation.x = -Math.sin(w) * 0.48;
        rig.leftArm.elbowPivot.rotation.x = -0.35;
        rig.rightArm.shoulderPivot.rotation.x = Math.sin(w) * 0.48;
        rig.rightArm.elbowPivot.rotation.x = -0.35;
        rig.headGroup.rotation.y = 0;
        return;
    }

    rig.root.position.x = rig.tx;
    rig.root.position.z = rig.tz;

    if (rig.isBoss) {
        if (!walkBossMode && Math.hypot(rig.tx - rig.defaultHomeX, rig.tz - rig.defaultHomeZ) < 0.25) {
            // El Patrón sentado en su sillón presidencial mirando hacia toda la empresa (+Z)
            rig.root.rotation.y = lerpAngle(rig.root.rotation.y, 0, 0.12);
            rig.bodyPivot.position.y = -0.22;
            rig.leftLeg.hipPivot.rotation.x = -1.25;
            rig.leftLeg.kneePivot.rotation.x = 1.25;
            rig.rightLeg.hipPivot.rotation.x = -1.25;
            rig.rightLeg.kneePivot.rotation.x = 1.25;
            rig.leftArm.shoulderPivot.rotation.x = -0.65;
            rig.leftArm.elbowPivot.rotation.x = -0.75 + Math.sin(elapsed * 2.5) * 0.08;
            rig.rightArm.shoulderPivot.rotation.x = -0.65;
            rig.rightArm.elbowPivot.rotation.x = -0.75 - Math.sin(elapsed * 2.5) * 0.08;
            rig.headGroup.rotation.y = Math.sin(elapsed * 1.1) * 0.22;
        } else {
            // El Patrón de pie en modo paseo libre
            rig.bodyPivot.position.y = Math.sin(elapsed * 2.2) * 0.02;
            rig.leftLeg.hipPivot.rotation.x = 0; rig.leftLeg.kneePivot.rotation.x = 0;
            rig.rightLeg.hipPivot.rotation.x = 0; rig.rightLeg.kneePivot.rotation.x = 0;
            rig.leftArm.shoulderPivot.rotation.x = -0.15; rig.leftArm.elbowPivot.rotation.x = -0.25;
            rig.rightArm.shoulderPivot.rotation.x = -0.15; rig.rightArm.elbowPivot.rotation.x = -0.25;
            rig.headGroup.rotation.y = Math.sin(elapsed * 1.6) * 0.2;
        }
        return;
    }

    if (rig.zone === 'SALA_VIDEOJUEGOS' || rig.anim === 'PLAYING_GAMES') {
        // ¡JUGANDO VIDEOJUEGOS EN EL ARCADE CON EMOCIÓN!
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, Math.PI, 0.15);
        const gBeat = elapsed * 14 + rig.phaseOffset;
        rig.bodyPivot.position.y = Math.abs(Math.sin(gBeat * 0.5)) * 0.06;
        rig.leftLeg.hipPivot.rotation.x = -0.12; rig.leftLeg.kneePivot.rotation.x = 0.22;
        rig.rightLeg.hipPivot.rotation.x = -0.12; rig.rightLeg.kneePivot.rotation.x = 0.22;
        rig.leftArm.shoulderPivot.rotation.x = -0.75 + Math.sin(gBeat) * 0.18;
        rig.leftArm.elbowPivot.rotation.x = -0.85;
        rig.rightArm.shoulderPivot.rotation.x = -0.75 - Math.sin(gBeat) * 0.18;
        rig.rightArm.elbowPivot.rotation.x = -0.85;
        rig.headGroup.rotation.z = Math.sin(gBeat * 0.5) * 0.08;
    } else if (rig.zone === 'CUBICULO' || rig.anim === 'TYPING' || rig.anim === 'BUILDING') {
        // SENTADO EN SU SILLA CON RODILLAS A 90° Y CODOS TECLEANDO REALISTA
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, Math.PI, 0.15);
        rig.bodyPivot.position.y = -0.22;
        rig.leftLeg.hipPivot.rotation.x = -1.28;
        rig.leftLeg.kneePivot.rotation.x = 1.28;
        rig.rightLeg.hipPivot.rotation.x = -1.28;
        rig.rightLeg.kneePivot.rotation.x = 1.28;

        const tCycle = elapsed * 16 + rig.phaseOffset;
        rig.leftArm.shoulderPivot.rotation.x = -0.68;
        rig.leftArm.elbowPivot.rotation.x = -0.82 + Math.sin(tCycle) * 0.16;
        rig.rightArm.shoulderPivot.rotation.x = -0.68;
        rig.rightArm.elbowPivot.rotation.x = -0.82 + Math.cos(tCycle) * 0.16;
        rig.headGroup.rotation.y = Math.sin(elapsed * 1.4 + rig.phaseOffset) * 0.15;
        rig.headGroup.rotation.z = 0;
    } else {
        // DE PIE EN JUNTA / RACKS SQL / OFICINA DEL PATRÓN
        const lookCenterYaw = rig.zone === 'OFICINA_PATRON' ? Math.PI : Math.atan2(-rig.root.position.x, -rig.root.position.z);
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, lookCenterYaw, 0.12);
        rig.bodyPivot.position.y = 0;
        rig.leftLeg.hipPivot.rotation.x = 0; rig.leftLeg.kneePivot.rotation.x = 0;
        rig.rightLeg.hipPivot.rotation.x = 0; rig.rightLeg.kneePivot.rotation.x = 0;
        rig.leftArm.shoulderPivot.rotation.x = -0.35 + Math.sin(elapsed * 4 + rig.phaseOffset) * 0.2;
        rig.leftArm.elbowPivot.rotation.x = -0.65;
        rig.rightArm.shoulderPivot.rotation.x = -0.25;
        rig.rightArm.elbowPivot.rotation.x = -0.5 + Math.cos(elapsed * 3.5) * 0.15;
        rig.headGroup.rotation.z = 0;
    }
}

function handleKeyboardNavigation(dt) {
    if (pressedKeys.size === 0 || !camera || !controls) return;

    const forward = new THREE.Vector3();
    camera.getWorldDirection(forward);
    forward.y = 0;
    forward.normalize();

    const right = new THREE.Vector3().crossVectors(forward, new THREE.Vector3(0, 1, 0)).normalize();
    const moveVec = new THREE.Vector3();

    if (pressedKeys.has('KeyW') || pressedKeys.has('ArrowUp')) moveVec.add(forward);
    if (pressedKeys.has('KeyS') || pressedKeys.has('ArrowDown')) moveVec.sub(forward);
    if (pressedKeys.has('KeyD') || pressedKeys.has('ArrowRight')) moveVec.add(right);
    if (pressedKeys.has('KeyA') || pressedKeys.has('ArrowLeft')) moveVec.sub(right);

    if (moveVec.lengthSq() > 0) {
        moveVec.normalize();
        flyActive = false;

        if (walkBossMode && bossRig) {
            // ¡Mover directamente al monito de Alan (El Patrón) con WASD / Flechas!
            const step = 7.5 * dt;
            bossRig.tx = THREE.MathUtils.clamp(bossRig.root.position.x + moveVec.x * step * 2.2, -21.5, 21.5);
            bossRig.tz = THREE.MathUtils.clamp(bossRig.root.position.z + moveVec.z * step * 2.2, -12.0, 12.2);
            bossRig.thoughtEl.textContent = '🕹️ Recorriendo mi empresa en vivo...';
        } else {
            // Desplazar cámara suavemente por el mapa
            const camSpeed = 18.0 * dt;
            camera.position.addScaledVector(moveVec, camSpeed);
            controls.target.addScaledVector(moveVec, camSpeed);
        }
    }

    if (pressedKeys.has('KeyQ')) rotateOrbitBy(1.6 * dt);
    if (pressedKeys.has('KeyE')) rotateOrbitBy(-1.6 * dt);
}

function rotateOrbitBy(angleDelta) {
    if (!camera || !controls) return;
    const offset = new THREE.Vector3().subVectors(camera.position, controls.target);
    offset.applyAxisAngle(new THREE.Vector3(0, 1, 0), angleDelta);
    camera.position.copy(controls.target).add(offset);
}

function animate() {
    animId = requestAnimationFrame(animate);
    const dt = Math.min(clock.getDelta(), 0.05);
    const elapsed = clock.elapsedTime;

    handleKeyboardNavigation(dt);

    sqlLedMeshes.forEach(item => {
        item.mat.emissiveIntensity = Math.sin(elapsed * 6 + item.phase) > -0.2 ? 1.15 : 0.15;
    });
    arcadeScreenMats.forEach((mat, i) => {
        mat.emissiveIntensity = 0.45 + Math.sin(elapsed * 8 + i * 2) * 0.22;
    });
    if (bossFoldersGroup && bossFoldersGroup.children.length > 0) {
        bossFoldersGroup.position.y = 1.12 + Math.sin(elapsed * 3.8) * 0.045;
    }

    if (bossRig) animateCharacterRig(bossRig, dt, elapsed);
    Object.values(agentRigs).forEach(rig => animateCharacterRig(rig, dt, elapsed));

    if (walkBossMode && bossRig) {
        const p = bossRig.root.position;
        const delta = new THREE.Vector3(p.x, 1.2, p.z).sub(controls.target);
        controls.target.addScaledVector(delta, 0.1);
        camera.position.addScaledVector(delta, 0.1);
    } else if (followTargetCode && agentRigs[followTargetCode]) {
        const p = agentRigs[followTargetCode].root.position;
        controls.target.lerp(new THREE.Vector3(p.x, 1.1, p.z), 0.09);
    } else if (flyActive) {
        controls.target.lerp(flyGoalTarget, 0.095);
        camera.position.lerp(flyGoalCamPos, 0.095);
        if (camera.position.distanceTo(flyGoalCamPos) < 0.12 && controls.target.distanceTo(flyGoalTarget) < 0.08) {
            flyActive = false;
        }
    }

    controls.update();
    renderer.render(scene, camera);
    labelRenderer.render(scene, camera);
}

function lerpAngle(a, b, t) {
    let diff = ((b - a + Math.PI) % (Math.PI * 2)) - Math.PI;
    if (diff < -Math.PI) diff += Math.PI * 2;
    return a + diff * t;
}

function isTypingInInput() {
    const tag = document.activeElement?.tagName?.toLowerCase();
    return tag === 'input' || tag === 'textarea' || document.activeElement?.isContentEditable;
}

function onKeyDown(e) {
    if (isTypingInInput()) return;
    if (['KeyW', 'KeyA', 'KeyS', 'KeyD', 'KeyQ', 'KeyE', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight'].includes(e.code)) {
        pressedKeys.add(e.code);
    }
}

function onKeyUp(e) {
    pressedKeys.delete(e.code);
}

function onPointerDown(e) {
    pointerDownPos = { x: e.clientX, y: e.clientY };
}

function onPointerUp(e) {
    if (!renderer || !camera) return;
    if (Math.hypot(e.clientX - pointerDownPos.x, e.clientY - pointerDownPos.y) > 6) return;

    const rect = renderer.domElement.getBoundingClientRect();
    const mouse = new THREE.Vector2(
        ((e.clientX - rect.left) / rect.width) * 2 - 1,
        -((e.clientY - rect.top) / rect.height) * 2 + 1
    );

    const raycaster = new THREE.Raycaster();
    raycaster.setFromCamera(mouse, camera);

    // Si Alan activó "Caminar con mi Monito", un clic en cualquier piso mueve a su personaje hasta allá!
    if (walkBossMode && bossRig && walkableFloorMesh) {
        const floorHits = raycaster.intersectObject(walkableFloorMesh, false);
        if (floorHits.length > 0) {
            const pt = floorHits[0].point;
            bossRig.tx = THREE.MathUtils.clamp(pt.x, -21.5, 21.5);
            bossRig.tz = THREE.MathUtils.clamp(pt.z, -12.0, 12.2);
            bossRig.thoughtEl.textContent = '👑 Supervisando en persona...';
            return;
        }
    }

    const hits = raycaster.intersectObjects(interactiveRoots, true);
    for (const hit of hits) {
        let cur = hit.object;
        while (cur && !cur.userData?.type) cur = cur.parent;
        if (!cur) continue;

        if (cur.userData.type === 'BOSS') {
            focusZone('OFICINA_PATRON');
            if (dotNetRef) dotNetRef.invokeMethodAsync('OnOficinaPatronClickedFromCanvas');
            return;
        }
        if (cur.userData.type === 'AGENT') {
            focusAgent(cur.userData.code);
            if (dotNetRef) dotNetRef.invokeMethodAsync('OnAgenteClickedFromCanvas', cur.userData.code);
            return;
        }
        if (cur.userData.type === 'ZONE') {
            focusZone(cur.userData.zoneId);
            if (cur.userData.zoneId === 'OFICINA_PATRON' && dotNetRef) {
                dotNetRef.invokeMethodAsync('OnOficinaPatronClickedFromCanvas');
            }
            return;
        }
    }
}

function focusZone(zoneId) {
    followTargetCode = null;
    walkBossMode = false;
    if (zoneId === 'OVERVIEW') {
        flyGoalTarget.set(0, 0.5, 0.5);
        flyGoalCamPos.set(24, 29, 31);
        flyActive = true;
        return;
    }
    const z = ZONES_DEF.find(item => item.id === zoneId);
    if (!z) return;
    const tx = to3DX(z.x + z.w / 2);
    const tz = to3DZ(z.y + z.h / 2);
    flyGoalTarget.set(tx, 1.0, tz);
    flyGoalCamPos.set(tx + 8.5, 9.8, tz + 10.5);
    flyActive = true;
}

function focusAgent(code) {
    walkBossMode = false;
    const rig = agentRigs[code];
    if (!rig) return;
    followTargetCode = code;
    const p = rig.root.position;
    flyGoalTarget.set(p.x, 1.2, p.z);
    flyGoalCamPos.set(p.x + 6.5, 7.2, p.z + 8.0);
    flyActive = true;
}

function toggleWalkBossMode() {
    walkBossMode = !walkBossMode;
    followTargetCode = null;
    if (bossRig) {
        if (walkBossMode) {
            const p = bossRig.root.position;
            flyGoalTarget.set(p.x, 1.2, p.z);
            flyGoalCamPos.set(p.x + 7.5, 8.8, p.z + 9.5);
            flyActive = true;
            bossRig.thoughtEl.textContent = '🕹️ Haz clic en cualquier piso o usa WASD para caminar conmigo';
        } else {
            bossRig.tx = bossRig.defaultHomeX;
            bossRig.tz = bossRig.defaultHomeZ;
            bossRig.thoughtEl.textContent = 'De regreso a mi sillón presidencial 👑';
        }
    }
    return walkBossMode;
}

function panStep(dx, dz) {
    if (!camera || !controls) return;
    flyActive = false;
    const forward = new THREE.Vector3();
    camera.getWorldDirection(forward);
    forward.y = 0; forward.normalize();
    const right = new THREE.Vector3().crossVectors(forward, new THREE.Vector3(0, 1, 0)).normalize();

    const shift = new THREE.Vector3().addScaledVector(right, dx * 3.5).addScaledVector(forward, dz * 3.5);
    camera.position.add(shift);
    controls.target.add(shift);
}

function zoomStep(deltaFactor) {
    if (!camera || !controls) return;
    flyActive = false;
    const dir = new THREE.Vector3().subVectors(camera.position, controls.target);
    const nextLen = THREE.MathUtils.clamp(dir.length() * deltaFactor, controls.minDistance, controls.maxDistance);
    dir.setLength(nextLen);
    camera.position.copy(controls.target).add(dir);
}

function toggleLightingTheme() {
    dayBrightMode = !dayBrightMode;
    if (scene) {
        scene.background = new THREE.Color(dayBrightMode ? 0x8ecae6 : 0x0f172a);
        scene.fog = new THREE.FogExp2(dayBrightMode ? 0x8ecae6 : 0x0f172a, 0.0045);
    }
    if (ambientHemi) ambientHemi.intensity = dayBrightMode ? 1.25 : 0.68;
    if (sunLight) sunLight.intensity = dayBrightMode ? 1.85 : 1.05;
    return dayBrightMode;
}

function onResize() {
    if (!container || !renderer || !camera || !labelRenderer) return;
    const w = container.clientWidth || 1050;
    const h = container.clientHeight || 640;
    camera.aspect = w / h;
    camera.updateProjectionMatrix();
    renderer.setSize(w, h);
    labelRenderer.setSize(w, h);
}

function dispose() {
    if (animId) cancelAnimationFrame(animId);
    animId = null;
    window.removeEventListener('keydown', onKeyDown);
    window.removeEventListener('keyup', onKeyUp);
    pressedKeys.clear();
    if (resizeObserver) {
        resizeObserver.disconnect();
        resizeObserver = null;
    }
    if (renderer) {
        renderer.dispose();
        renderer = null;
    }
    agentRigs = {};
    bossRig = null;
    interactiveRoots = [];
}

window.oficina3DEngine = {
    init,
    updateState,
    focusZone,
    focusAgent,
    toggleWalkBossMode,
    panStep,
    zoomStep,
    toggleLightingTheme,
    dispose
};
