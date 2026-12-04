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
    { id: 'ALA_MAG',          x: 16,  y: 206, w: 424, h: 418, title: 'Ala Magdaleno',            floor: 'ala_azul',    accent: 0x2563eb, kind: 'ala' },
    { id: 'ALA_ALAN',         x: 660, y: 206, w: 424, h: 418, title: 'Ala Alan',                 floor: 'ala_morado',  accent: 0x6d28d9, kind: 'ala' },
    { id: 'OFICINA_MAG',      x: 16,  y: 8,   w: 424, h: 196, title: 'Dirección · Magdaleno',    floor: 'wood_vip',    accent: 0x0f766e },
    { id: 'OFICINA_ALAN',     x: 660, y: 8,   w: 424, h: 196, title: 'Dirección · Alan',         floor: 'wood_vip',    accent: 0xb45309 },
    { id: 'ZONA_INCUBADORA',  x: 452, y: 12,  w: 196, h: 130, title: 'Incubadora de Proyectos',  floor: 'tech_cyber',  accent: 0x0ea5e9 },
    { id: 'SALA_JUNTAS',      x: 452, y: 150, w: 196, h: 320, title: 'Sala Común',               floor: 'sala_clara',  accent: 0x0284c7 },
    { id: 'SALA_VIDEOJUEGOS', x: 446, y: 482, w: 152, h: 142, title: 'Sala Recreativa',          floor: 'arcade_neon', accent: 0xd946ef },
    { id: 'SERVIDORES_SQL',   x: 602, y: 482, w: 50,  h: 142, title: '', floor: 'tech_cyber',  accent: 0x06b6d4, rotulo: false }
];

const SALA_CENTRO = { x: 550, y: 310 };
const PUERTA_PATRON_EXT = { 1: { x: 872, y: 224 }, 2: { x: 228, y: 224 } };
const PUERTA_PATRON_INT = { 1: { x: 872, y: 182 }, 2: { x: 228, y: 182 } };
const SLOTS_OFICINA_PATRON = {
    1: [
        { x: 804, y: 146 },
        { x: 850, y: 146 },
        { x: 896, y: 146 },
        { x: 942, y: 146 },
        { x: 827, y: 170 },
        { x: 919, y: 170 }
    ],
    2: [
        { x: 160, y: 146 },
        { x: 206, y: 146 },
        { x: 252, y: 146 },
        { x: 298, y: 146 },
        { x: 183, y: 170 },
        { x: 275, y: 170 }
    ]
};
const ESCRITORIOS_AGENTE = {
    '2:agente-geoconecta':      { x: 100, y: 310 },
    '2:agente-conectanegocios': { x: 230, y: 310 },
    '2:agente-conectalanding':  { x: 360, y: 310 },
    '2:agente-conectacontrol':  { x: 100, y: 460 },
    '2:agente-santiagoia':      { x: 230, y: 460 },
    '2:agente-estratega-ia':    { x: 360, y: 460 },
    '2:agente-qa-e2e':          { x: 150, y: 590 },
    '2:agente-plantilla':       { x: 310, y: 590 },
    '1:agente-geoconecta':      { x: 760, y: 310 },
    '1:agente-conectanegocios': { x: 900, y: 310 },
    '1:agente-conectalanding':  { x: 1030, y: 310 },
    '1:agente-santiagoia':      { x: 760, y: 470 },
    '1:agente-qa-e2e':          { x: 900, y: 470 },
    '1:agente-estratega-ia':    { x: 1030, y: 470 },
    '1:agente-incubadora':      { x: 498, y: 92 },
    '2:agente-incubadora':      { x: 498, y: 92 },
    '1:agente-frontend-maui':   { x: 602, y: 92 },
    '2:agente-frontend-maui':   { x: 602, y: 92 }
};
const SLOTS_ARCADE = [
    { x: 460, y: 506 }, { x: 496, y: 506 }, { x: 532, y: 506 }, { x: 568, y: 506 },
    { x: 458, y: 538 }, { x: 492, y: 538 }, { x: 526, y: 538 }, { x: 560, y: 538 }, { x: 588, y: 538 },
    { x: 460, y: 572 }, { x: 496, y: 572 }, { x: 532, y: 572 }, { x: 568, y: 572 },
    { x: 478, y: 604 }, { x: 522, y: 604 }, { x: 566, y: 604 }
];
const SILLAS_SALA_JUNTAS = [
    { x: 492, y: 266 }, { x: 550, y: 256 }, { x: 608, y: 266 },
    { x: 492, y: 354 }, { x: 550, y: 364 }, { x: 608, y: 354 }
];
let seleccionadoKey = null;

const CHARACTER_PROFILES = {
    'PATRON_ALAN':            { skin: 0xf5cba7, hair: 0x1c1917, suit: 0x1e1b4b, shirt: 0xffffff, tie: 0xf59e0b, pants: 0x0f172a, hairStyle: 'pompadour', beard: true,  crown: true,  glasses: false, headset: false },
    'PATRON_MAGDALENO':       { skin: 0xe8c4a8, hair: 0x3f2a1d, suit: 0x0f766e, shirt: 0xecfdf5, tie: 0x134e4a, pants: 0x1c1917, hairStyle: 'classic',   beard: false, crown: false, glasses: true,  headset: false },
    'agente-estratega-ia':    { skin: 0xfad7b8, hair: 0x334155, suit: 0xf59e0b, shirt: 0xfffbeb, tie: 0x78350f, pants: 0x1e293b, hairStyle: 'parted',    beard: false, crown: false, glasses: true,  headset: false },
    'agente-geoconecta':      { skin: 0xedbb99, hair: 0x451a03, suit: 0x10b981, shirt: 0xecfdf5, tie: 0x064e3b, pants: 0x1e293b, hairStyle: 'spiky',     beard: false, crown: false, glasses: false, headset: true  },
    'agente-conectanegocios': { skin: 0xf5cba7, hair: 0x0f172a, suit: 0x2563eb, shirt: 0xeff6ff, tie: 0x1e3a8a, pants: 0x1f2937, hairStyle: 'parted',    beard: true,  crown: false, glasses: true,  headset: false },
    'agente-conectalanding':  { skin: 0xfde2c8, hair: 0x9a3412, suit: 0xec4899, shirt: 0xfdf2f8, tie: null,     pants: 0x312e81, hairStyle: 'stylish',   beard: false, crown: false, glasses: true,  headset: false },
    'agente-santiagoia':      { skin: 0xf3c6a5, hair: 0x27272a, suit: 0x8b5cf6, shirt: 0xf5f3ff, tie: 0x4c1d95, pants: 0x1e1b4b, hairStyle: 'classic',   beard: false, crown: false, glasses: false, headset: false },
    'agente-qa-e2e':          { skin: 0xebbc9a, hair: 0x18181b, suit: 0xef4444, shirt: 0xfef2f2, tie: null,     pants: 0x111827, hairStyle: 'spiky',     beard: false, crown: false, glasses: false, headset: true  },
    'agente-conectacontrol':  { skin: 0xf2c9a6, hair: 0x0f172a, suit: 0x0ea5e9, shirt: 0xf0f9ff, tie: 0x0369a1, pants: 0x1e293b, hairStyle: 'parted',    beard: false, crown: false, glasses: true,  headset: false },
    'agente-plantilla':       { skin: 0xefc09f, hair: 0x292524, suit: 0x14b8a6, shirt: 0xf0fdfa, tie: 0x0f766e, pants: 0x1f2937, hairStyle: 'stylish',   beard: false, crown: false, glasses: false, headset: false },
    'agente-incubadora':      { skin: 0xf5cba7, hair: 0x0f172a, suit: 0x0284c7, shirt: 0xf0f9ff, tie: 0x0369a1, pants: 0x0f172a, hairStyle: 'parted',    beard: false, crown: false, glasses: true,  headset: false },
    'agente-frontend-maui':   { skin: 0xfde2c8, hair: 0x451a03, suit: 0xdb2777, shirt: 0xfdf2f8, tie: null,     pants: 0x1e1b4b, hairStyle: 'stylish',   beard: false, crown: false, glasses: false, headset: true  }
};

function parseHexColor(hexStr, fallback = 0x0ea5e9) {
    if (!hexStr) return fallback;
    const clean = String(hexStr).trim().replace(/^#/, '');
    const parsed = parseInt(clean, 16);
    return Number.isFinite(parsed) ? parsed : fallback;
}

function resolveCharacterProfile(code, badgeColor) {
    if (CHARACTER_PROFILES[code]) return CHARACTER_PROFILES[code];
    const str = String(code || 'agente');
    let h = 0;
    for (let i = 0; i < str.length; i++) h = ((h << 5) - h + str.charCodeAt(i)) | 0;
    const absH = Math.abs(h);
    const skins = [0xf5cba7, 0xedbb99, 0xfde2c8, 0xf3c6a5, 0xe8c4a8];
    const hairs = [0x0f172a, 0x3f2a1d, 0x451a03, 0x27272a, 0x334155];
    const styles = ['parted', 'classic', 'stylish', 'spiky'];
    const isFront = str.endsWith('-front');
    const suit = parseHexColor(badgeColor, isFront ? 0xec4899 : 0x0ea5e9);
    return {
        skin: skins[absH % skins.length],
        hair: hairs[(absH >> 2) % hairs.length],
        suit,
        shirt: 0xf8fafc,
        tie: isFront ? null : 0x1e293b,
        pants: 0x0f172a,
        hairStyle: isFront ? 'stylish' : styles[absH % styles.length],
        beard: !isFront && (absH % 3 === 0),
        crown: false,
        glasses: !isFront && (absH % 2 === 0),
        headset: isFront
    };
}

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
let foundationMesh = null;
let grassIslandMesh = null;
let wallWestMesh = null;
let dynamicDeptGroup = null;
let dynamicSignature = '';
let dynamicZoneMap = {};
let maxBossZ = 12.2;
let holoBlueprints = [];
let agentRigs = {};
let bossRig = null;
let bossMag = null;
let bossAlan = null;
let ofiaPausa = false;
let walkBossMode = false;

let bossDesks = [];
let sqlLedMeshes = [];
let arcadeScreenMats = [];
let followTargetCode = null;
let dayBrightMode = true;
let ambientHemi = null;
let sunLight = null;

let flyActive = false;
let flyGoalTarget = new THREE.Vector3(0, 0.3, -1);
let flyGoalCamPos = new THREE.Vector3(12, 56, 44);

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

    camera = new THREE.PerspectiveCamera(28, width / height, 1.5, 185);
    camera.position.set(12, 56, 44);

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
    controls.maxDistance = 120;
    controls.maxPolarAngle = Math.PI / 2.18;
    controls.minPolarAngle = 0.25;
    controls.target.set(0, 0.3, -1);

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
    bossMag = spawnPatron('PATRON_MAGDALENO', 'Magdaleno', to3DX(228), to3DZ(70), '#0F766E');
    bossAlan = spawnPatron('PATRON_ALAN', 'Alan', to3DX(872), to3DZ(70), '#B45309');
    bossRig = bossMag;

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
    sunLight.shadow.bias = -0.0003;
    sunLight.shadow.normalBias = 0.02;
    scene.add(sunLight);

    const bounceLight = new THREE.DirectionalLight(0xfde68a, 0.48);
    bounceLight.position.set(-24, 16, -16);
    scene.add(bounceLight);
}

function buildVibrantGameWorld() {
    interactiveRoots = [];
    bossDesks = [];
    sqlLedMeshes = [];
    arcadeScreenMats = [];
    holoBlueprints = [];
    dynamicSignature = '';
    dynamicZoneMap = {};

    // 1. Parque Exterior Verde Estilo Juego Tycoon (Césped + Arbolitos Alegres + Vereda)
    const grassGeo = new THREE.CylinderGeometry(58, 60, 0.9, 48);
    const grassMat = new THREE.MeshStandardMaterial({ color: dayBrightMode ? 0x4ade80 : 0x14532d, roughness: 0.85 });
    grassIslandMesh = new THREE.Mesh(grassGeo, grassMat);
    grassIslandMesh.position.set(0, -1.15, 0);
    grassIslandMesh.receiveShadow = true;
    scene.add(grassIslandMesh);

    // Árboles estilizados alrededor del campus
    [
        [-27, -14], [-28, 2], [-26, 14],
        [27, -13],  [28, 3],  [26, 14],
        [-14, -17], [14, -17], [0, -18]
    ].forEach(([tx, tz], i) => buildStylizedTree(tx, tz, 0.9 + (i % 3) * 0.2));

    // Losa arquitectónica del edificio
    foundationMesh = new THREE.Mesh(
        new THREE.BoxGeometry(47.8, 0.9, 28.4),
        new THREE.MeshStandardMaterial({ color: 0xf8fafc, roughness: 0.45 })
    );
    foundationMesh.position.set(0, -0.54, 0);
    foundationMesh.receiveShadow = true;
    foundationMesh.castShadow = true;
    scene.add(foundationMesh);

    // Piso caminable general con cara superior en y = -0.018 (1.8 cm debajo de las salas para cero Z-fighting)
    walkableFloorMesh = new THREE.Mesh(
        new THREE.BoxGeometry(46.8, 0.14, 27.4),
        new THREE.MeshStandardMaterial({ map: makeWoodTexture('#f1e4d1', '#e2ccb0'), roughness: 0.5 })
    );
    walkableFloorMesh.position.set(0, -0.088, 0);
    walkableFloorMesh.receiveShadow = true;
    scene.add(walkableFloorMesh);

    const floorMats = {
        wood_sunny:   new THREE.MeshStandardMaterial({ map: makeWoodTexture('#eab676', '#d29450'), roughness: 0.45 }),
        wood_vip:     new THREE.MeshStandardMaterial({ map: makeWoodTexture('#9a5828', '#743e18'), roughness: 0.35 }),
        carpet_azure: new THREE.MeshStandardMaterial({ map: makePatternTexture('#2563eb', '#1d4ed8', 4), roughness: 0.8 }),
        carpet_coral: new THREE.MeshStandardMaterial({ map: makePatternTexture('#ec4899', '#db2777', 4), roughness: 0.8 }),
        carpet_royal: new THREE.MeshStandardMaterial({ map: makePatternTexture('#7c3aed', '#6d28d9', 4), roughness: 0.8 }),
        ala_azul:     new THREE.MeshStandardMaterial({ color: 0x1e40af, roughness: 0.80 }),
        ala_morado:   new THREE.MeshStandardMaterial({ color: 0x5b21b6, roughness: 0.80 }),
        sala_clara:   new THREE.MeshStandardMaterial({ color: 0xe0f2fe, roughness: 0.55 }),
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

    wallWestMesh = new THREE.Mesh(new THREE.BoxGeometry(0.36, 3.5, 27.6), extWallMat);
    wallWestMesh.position.set(-23.4, 1.75, 0);
    wallWestMesh.castShadow = true; wallWestMesh.receiveShadow = true;
    scene.add(wallWestMesh);

    [-16.5, -9.2, 9.2, 16.5].forEach(wx => addWindowPanel(wx, 1.9, -13.38, 5.4, 1.95, 0, winGlassMat, frameMat));
    [-8.0, -1.5, 5.5].forEach(wz => addWindowPanel(-23.18, 1.9, wz, 4.6, 1.95, Math.PI / 2, winGlassMat, frameMat));

    const glassPartMat = new THREE.MeshPhysicalMaterial({
        color: 0xe0f2fe,
        transparent: true,
        opacity: 0.36,
        roughness: 0.08
    });

    // Construir cada Sala sin ningún solapamiento en planta ni coplanaridad en Y
    ZONES_DEF.forEach(z => {
        const cx = to3DX(z.x + z.w / 2);
        const cz = to3DZ(z.y + z.h / 2);
        const w3 = z.w * SCALE;
        const d3 = z.h * SCALE;

        const roomGroup = new THREE.Group();
        roomGroup.userData = { type: 'ZONE', zoneId: z.id };

        const isWing = z.kind === 'ala';
        const isExec = z.id.startsWith('OFICINA_');
        const floorH = isExec ? 0.048 : 0.042;
        const floorY = floorH / 2;

        // Zócalo inferior ligeramente remetido en altura (0.000..0.028) sobre pasillo (-0.018)
        const trim = new THREE.Mesh(
            new THREE.BoxGeometry(w3 + 0.04, 0.028, d3 + 0.04),
            new THREE.MeshStandardMaterial({ color: z.accent, emissive: z.accent, emissiveIntensity: 0.14, roughness: 0.38 })
        );
        trim.position.set(cx, 0.014, cz);
        roomGroup.add(trim);

        const rFloor = new THREE.Mesh(new THREE.BoxGeometry(w3, floorH, d3), floorMats[z.floor] || floorMats.wood_sunny);
        rFloor.position.set(cx, floorY, cz);
        rFloor.receiveShadow = true;
        roomGroup.add(rFloor);

        const wallH = 2.0;
        if (isWing) {
            // El ala operativa inicia limpiamente al sur de la Dirección Ejecutiva sin encimarse debajo.
        } else if (isExec) {
            encloseBossRoom(roomGroup, cx, cz, w3, d3, floorH, z.accent, z.id === 'OFICINA_MAG' ? 0x134e4a : 0x78350f);
        } else {
            addGlassPartition(roomGroup, cx, floorH + wallH / 2, cz - d3 / 2, w3, wallH, 0.08, glassPartMat, frameMat, z.accent);
            addGlassPartition(roomGroup, cx - w3 / 2, floorH + wallH / 2, cz + 0.2, 0.08, wallH, d3 * 0.78, glassPartMat, frameMat, z.accent);
            addGlassPartition(roomGroup, cx + w3 / 2, floorH + wallH / 2, cz + 0.2, 0.08, wallH, d3 * 0.78, glassPartMat, frameMat, z.accent);
        }

        if (z.rotulo !== false && z.title) {
            const roomTagEl = document.createElement('div');
            roomTagEl.className = 'ofia-room-tag';
            roomTagEl.style.borderColor = '#' + z.accent.toString(16).padStart(6, '0');
            roomTagEl.textContent = z.title;
            const roomLabel = new CSS2DObject(roomTagEl);
            const alto = isExec ? 2.95 : (isWing ? 1.85 : 1.70);
            const signZ = isWing ? to3DZ(248) : (cz - d3 / 2 + 0.36);
            roomLabel.position.set(cx, alto, signZ);
            roomGroup.add(roomLabel);
        }

        scene.add(roomGroup);
        interactiveRoots.push(roomGroup);
    });

    buildBossOfficeSuite(ZONES_DEF.find(z => z.id === 'OFICINA_MAG'), 0x0f766e, 0xfbbf24);
    buildBossOfficeSuite(ZONES_DEF.find(z => z.id === 'OFICINA_ALAN'), 0xb45309, 0xf59e0b);
    buildIncubadoraHub();

    [
        { x2d: 100, y2d: 310, accent: 0x10b981 },
        { x2d: 230, y2d: 310, accent: 0x3b82f6 },
        { x2d: 360, y2d: 310, accent: 0xec4899 },
        { x2d: 100, y2d: 460, accent: 0x0ea5e9 },
        { x2d: 230, y2d: 460, accent: 0x8b5cf6 },
        { x2d: 360, y2d: 460, accent: 0xf59e0b },
        { x2d: 150, y2d: 590, accent: 0xef4444 },
        { x2d: 310, y2d: 590, accent: 0x14b8a6 },
        { x2d: 760, y2d: 310, accent: 0x10b981 },
        { x2d: 900, y2d: 310, accent: 0x3b82f6 },
        { x2d: 1030, y2d: 310, accent: 0xec4899 },
        { x2d: 760, y2d: 470, accent: 0x8b5cf6 },
        { x2d: 900, y2d: 470, accent: 0xef4444 },
        { x2d: 1030, y2d: 470, accent: 0xf59e0b }
    ].forEach(ws => buildModernWorkstation(to3DX(ws.x2d), to3DZ(ws.y2d), ws.accent));

    buildWarRoom(to3DX(550), to3DZ(310));
    buildArcadeGameRoom(to3DX(522), to3DZ(554));
    buildSqlServerRoom(to3DX(627), to3DZ(554));

    dynamicDeptGroup = new THREE.Group();
    scene.add(dynamicDeptGroup);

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

function encloseBossRoom(parent, cx, cz, w3, d3, baseY, accent, wallColor) {
    const h = 2.58;
    const t = 0.16;
    const mat = new THREE.MeshStandardMaterial({ color: wallColor, roughness: 0.62 });
    const glassMat = new THREE.MeshPhysicalMaterial({
        color: 0xe0f2fe,
        transparent: true,
        opacity: 0.28,
        roughness: 0.08
    });
    const accentMat = new THREE.MeshStandardMaterial({ color: accent, emissive: accent, emissiveIntensity: 0.24, roughness: 0.35 });
    const add = (w, hh, d, x, y, z, material) => {
        const mesh = new THREE.Mesh(new THREE.BoxGeometry(w, hh, d), material || mat);
        mesh.position.set(x, baseY + y, z);
        mesh.castShadow = material !== glassMat;
        mesh.receiveShadow = true;
        parent.add(mesh);
        return mesh;
    };
    // Muros retranqueados t/2 hacia el interior para quedar 100% al ras del borde de la losa sin sangrado en orillas
    const northZ = cz - d3 / 2 + t / 2;
    const southZ = cz + d3 / 2 - t / 2;
    const westX  = cx - w3 / 2 + t / 2;
    const eastX  = cx + w3 / 2 - t / 2;

    add(w3, h, t, cx, h / 2, northZ);
    add(t, h, d3 - t * 2, westX, h / 2, cz);
    add(t, h, d3 - t * 2, eastX, h / 2, cz);

    const door = 3.8;
    const innerSpan = w3 - t * 2;
    const side = Math.max(0.4, (innerSpan - door) / 2);
    const lowH = 0.72;
    const glassH = 1.18;
    const leftCenterX = cx - (door / 2 + side / 2);
    const rightCenterX = cx + (door / 2 + side / 2);

    add(side, lowH, t, leftCenterX, lowH / 2, southZ);
    add(side, lowH, t, rightCenterX, lowH / 2, southZ);
    add(side - 0.06, glassH, 0.06, leftCenterX, lowH + glassH / 2, southZ, glassMat);
    add(side - 0.06, glassH, 0.06, rightCenterX, lowH + glassH / 2, southZ, glassMat);
    add(side, 0.08, t + 0.02, leftCenterX, lowH + glassH + 0.04, southZ, accentMat);
    add(side, 0.08, t + 0.02, rightCenterX, lowH + glassH + 0.04, southZ, accentMat);
    add(0.15, 1.98, 0.20, cx - door / 2, 0.99, southZ, accentMat);
    add(0.15, 1.98, 0.20, cx + door / 2, 0.99, southZ, accentMat);
    add(w3, 0.12, t + 0.02, cx, h - 0.06, northZ, accentMat);
}

function buildBossOfficeSuite(zone, rugColor, screenColor) {
    const cx = to3DX(zone.x + zone.w / 2);
    const cz = to3DZ(zone.y + zone.h / 2);
    const w3 = zone.w * SCALE;
    const d3 = zone.h * SCALE;
    const oficinaId = zone.id === 'OFICINA_ALAN' ? 1 : 2;
    const g = new THREE.Group();
    g.userData = { type: 'BOSS_DESK', oficinaId, zoneId: zone.id };

    const rug = new THREE.Mesh(
        new THREE.BoxGeometry(w3 - 1.8, 0.016, d3 - 1.6),
        new THREE.MeshStandardMaterial({ color: rugColor, roughness: 0.85 })
    );
    rug.position.set(cx, 0.058, cz + 0.12);
    rug.receiveShadow = true;
    g.add(rug);

    const walnut = new THREE.MeshStandardMaterial({ color: 0x451a03, roughness: 0.32 });
    const metal = new THREE.MeshStandardMaterial({ color: screenColor, metalness: 0.72, roughness: 0.22 });
    const deskZ = cz - 0.18;
    const desk = new THREE.Mesh(new THREE.BoxGeometry(5.5, 0.16, 1.88), walnut);
    desk.position.set(cx, 1.05, deskZ);
    desk.castShadow = true;
    desk.receiveShadow = true;
    g.add(desk);

    const front = new THREE.Mesh(new THREE.BoxGeometry(5.3, 0.92, 0.12), walnut);
    front.position.set(cx, 0.53, deskZ + 0.86);
    g.add(front);
    const crest = new THREE.Mesh(new THREE.BoxGeometry(5.35, 0.08, 0.14), metal);
    crest.position.set(cx, 0.95, deskZ + 0.9);
    g.add(crest);

    // Hitbox amplio y prioritario sobre escritorio + porta-expedientes de Alan y Magdaleno
    const hitBox = new THREE.Mesh(
        new THREE.BoxGeometry(6.8, 2.3, 3.4),
        new THREE.MeshBasicMaterial({ transparent: true, opacity: 0, depthWrite: false })
    );
    hitBox.position.set(cx + 0.2, 1.15, deskZ + 0.15);
    g.add(hitBox);

    const screen = new THREE.Mesh(
        new THREE.BoxGeometry(2.15, 0.72, 0.06),
        new THREE.MeshStandardMaterial({ map: makeScreenTexture(screenColor), emissive: screenColor, emissiveIntensity: 0.28 })
    );
    screen.position.set(cx - 1.15, 1.53, deskZ + 0.35);
    screen.rotation.y = Math.PI;
    g.add(screen);

    buildOfficeChair(g, cx - 0.35, deskZ - 1.15, screenColor, true);
    buildOfficeChair(g, cx - 1.35, deskZ + 1.55, 0xe2e8f0, false);
    buildOfficeChair(g, cx + 0.15, deskZ + 1.55, 0xe2e8f0, false);

    const shelf = new THREE.Mesh(new THREE.BoxGeometry(0.55, 1.7, 2.2), walnut);
    shelf.position.set(cx - w3 / 2 + 0.78, 0.95, cz - 0.2);
    shelf.castShadow = true;
    g.add(shelf);

    const folders = new THREE.Group();
    folders.position.set(cx + 1.55, 1.18, deskZ + 0.15);
    g.add(folders);

    // Contenedor neutro para CSS2DRenderer + botón interno interactivo inmune a transformaciones y OrbitControls
    const badgeWrap = document.createElement('div');
    badgeWrap.className = 'ofia-folder-anchor';
    const badgeBtn = document.createElement('button');
    badgeBtn.type = 'button';
    badgeBtn.className = 'ofia-folder-btn';
    badgeBtn.style.borderColor = '#' + screenColor.toString(16).padStart(6, '0');
    badgeBtn.textContent = 'Abrir bandeja';
    const triggerInbox = (ev) => {
        ev.preventDefault();
        ev.stopPropagation();
        focusZone(zone.id);
        if (dotNetRef) dotNetRef.invokeMethodAsync('OnOficinaPatronClickedFromCanvas', oficinaId);
    };
    badgeBtn.addEventListener('pointerdown', (ev) => ev.stopPropagation());
    badgeBtn.addEventListener('pointerup', (ev) => ev.stopPropagation());
    badgeBtn.addEventListener('click', triggerInbox);
    badgeWrap.appendChild(badgeBtn);

    const badge = new CSS2DObject(badgeWrap);
    badge.position.set(cx + 1.55, 1.72, deskZ + 0.15);
    g.add(badge);

    scene.add(g);
    interactiveRoots.push(g);
    bossDesks.push({ zoneId: zone.id, oficinaId, folders, baseY: 1.18, badge: badgeBtn, count: 0 });
    renderDeskFolderStack(bossDesks[bossDesks.length - 1], { porAprobar: 0, conAtencion: 0, enCurso: 0, total: 0 });
}

function spawnPatron(code, nombre, startX, startZ, badge) {
    const rig = createRealisticHuman3D({
        code,
        name: nombre,
        thought: 'En su oficina',
        badgeColor: badge,
        isBoss: true,
        startX,
        startZ
    });
    rig.tx = startX;
    rig.tz = startZ;
    rig.defaultHomeX = startX;
    rig.defaultHomeZ = startZ;
    rig.avatar = code;
    return rig;
}

function buildModernWorkstation(cx, cz, accentHex, parent = null, withMobileProp = false, deskWidth = 3.4) {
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
    const top = new THREE.Mesh(new THREE.BoxGeometry(deskWidth, 0.11, 1.38), whiteMat);
    top.position.set(cx, 0.98, deskZ);
    top.castShadow = true; top.receiveShadow = true;
    g.add(top);

    const legOffset = Math.max(0.95, deskWidth / 2 - 0.18);
    [-legOffset, legOffset].forEach(dx => {
        const leg = new THREE.Mesh(new THREE.BoxGeometry(0.1, 0.96, 1.22), legMat);
        leg.position.set(cx + dx, 0.48, deskZ);
        leg.castShadow = true;
        g.add(leg);
    });

    [-0.56, 0.50].forEach((mx, idx) => {
        const monGroup = new THREE.Group();
        const bezel = new THREE.Mesh(new THREE.BoxGeometry(1.02, 0.64, 0.05), darkMat);
        const lcd = new THREE.Mesh(new THREE.PlaneGeometry(0.94, 0.56), screenMat);
        lcd.position.z = 0.03;
        const stand = new THREE.Mesh(new THREE.BoxGeometry(0.1, 0.32, 0.08), legMat);
        stand.position.set(0, -0.35, -0.03);
        monGroup.add(bezel, lcd, stand);
        monGroup.position.set(cx + mx, 1.45, deskZ - 0.25);
        monGroup.rotation.y = idx === 0 ? 0.18 : -0.18;
        bezel.castShadow = true;
        g.add(monGroup);
    });

    const kb = new THREE.Mesh(new THREE.BoxGeometry(0.68, 0.03, 0.24), darkMat);
    kb.position.set(cx - 0.05, 1.05, deskZ + 0.28);
    g.add(kb);

    if (withMobileProp) {
        // Dock vertical de Smartphone + Tablet .NET MAUI (SharedUI: 1 cambio = Web + Móvil)
        const dock = new THREE.Mesh(new THREE.BoxGeometry(0.24, 0.08, 0.20), legMat);
        dock.position.set(cx + Math.min(1.12, deskWidth / 2 - 0.32), 1.06, deskZ + 0.18);
        g.add(dock);

        const phoneBezel = new THREE.Mesh(new THREE.BoxGeometry(0.22, 0.44, 0.03), darkMat);
        phoneBezel.position.set(dock.position.x, 1.28, dock.position.z - 0.02);
        phoneBezel.rotation.x = -0.22;
        phoneBezel.rotation.y = -0.28;
        g.add(phoneBezel);

        const phoneScreen = new THREE.Mesh(
            new THREE.PlaneGeometry(0.18, 0.38),
            new THREE.MeshStandardMaterial({ color: 0xf472b6, emissive: 0xec4899, emissiveIntensity: 0.55 })
        );
        phoneScreen.position.set(dock.position.x - 0.006, 1.28, dock.position.z + 0.002);
        phoneScreen.rotation.copy(phoneBezel.rotation);
        g.add(phoneScreen);
    } else {
        const mug = new THREE.Mesh(
            new THREE.CylinderGeometry(0.085, 0.075, 0.19, 12),
            new THREE.MeshStandardMaterial({ color: accentHex, roughness: 0.25 })
        );
        mug.position.set(cx + Math.min(1.15, deskWidth / 2 - 0.3), 1.13, deskZ + 0.25);
        g.add(mug);
    }

    buildOfficeChair(g, cx, cz, accentHex, false);
    (parent || scene).add(g);
    return g;
}

function buildIncubadoraHub() {
    const g = new THREE.Group();
    g.userData = { type: 'INCUBADORA_HUB', zoneId: 'ZONA_INCUBADORA' };

    // Estación Izquierda: Arq. Incubadora Back (.Share + .API + .PWA Admin)
    buildModernWorkstation(to3DX(498), to3DZ(92), 0x0ea5e9, g, false, 2.85);
    // Estación Derecha: Arq. Frontend & MAUI (.SharedUI + .Client + .Mobile MAUI)
    buildModernWorkstation(to3DX(602), to3DZ(92), 0xec4899, g, true, 2.85);

    // Pedestal Holográfico Central de Planos y Fundación de Departamentos
    const hx = to3DX(550);
    const hz = to3DZ(48);
    const ped = new THREE.Mesh(
        new THREE.CylinderGeometry(0.56, 0.72, 0.92, 20),
        new THREE.MeshStandardMaterial({ color: 0x0f172a, metalness: 0.65, roughness: 0.28 })
    );
    ped.position.set(hx, 0.46, hz);
    ped.castShadow = true;
    g.add(ped);

    const ring = new THREE.Mesh(
        new THREE.TorusGeometry(0.58, 0.04, 10, 28),
        new THREE.MeshStandardMaterial({ color: 0x38bdf8, emissive: 0x0ea5e9, emissiveIntensity: 0.85 })
    );
    ring.rotation.x = Math.PI / 2;
    ring.position.set(hx, 0.94, hz);
    g.add(ring);

    const holoCube = new THREE.Mesh(
        new THREE.BoxGeometry(0.58, 0.58, 0.58),
        new THREE.MeshStandardMaterial({
            color: 0x38bdf8,
            emissive: 0x0ea5e9,
            emissiveIntensity: 0.75,
            wireframe: true
        })
    );
    holoCube.position.set(hx, 1.46, hz);
    g.add(holoCube);
    holoBlueprints.push(holoCube);

    const wrap = document.createElement('div');
    wrap.className = 'ofia-folder-anchor';
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.className = 'ofia-folder-btn';
    btn.style.borderColor = '#38bdf8';
    btn.textContent = 'Fundar Proyecto';
    const openStudio = (ev) => {
        ev.preventDefault();
        ev.stopPropagation();
        focusZone('ZONA_INCUBADORA');
        if (dotNetRef) dotNetRef.invokeMethodAsync('OnIncubadoraClickedFromCanvas');
    };
    btn.addEventListener('pointerdown', ev => ev.stopPropagation());
    btn.addEventListener('pointerup', ev => ev.stopPropagation());
    btn.addEventListener('click', openStudio);
    wrap.appendChild(btn);

    const badge = new CSS2DObject(wrap);
    badge.position.set(hx, 2.08, hz);
    g.add(badge);

    scene.add(g);
    interactiveRoots.push(g);
}

function rebuildDynamicDepartments(deptos) {
    if (!scene || !dynamicDeptGroup) return;
    const list = Array.isArray(deptos) ? deptos : [];
    const sig = list.map(d =>
        `${d.vchCodigoZona || d.VchCodigoZona}:${d.iRoomX ?? d.IRoomX}:${d.iRoomY ?? d.IRoomY}:${d.iRoomW ?? d.IRoomW}:${d.iRoomH ?? d.IRoomH}:${d.bIncluyeFrontendMaui ?? d.BIncluyeFrontendMaui}`
    ).join('|');
    if (sig === dynamicSignature) return;
    dynamicSignature = sig;

    while (dynamicDeptGroup.children.length > 0) {
        const child = dynamicDeptGroup.children[0];
        const idx = interactiveRoots.indexOf(child);
        if (idx >= 0) interactiveRoots.splice(idx, 1);
        dynamicDeptGroup.remove(child);
    }
    dynamicZoneMap = {};

    let maxBottom2D = 624;
    list.forEach(d => {
        const ry = d.iRoomY ?? d.IRoomY ?? 644;
        const rh = d.iRoomH ?? d.IRoomH ?? 178;
        if (ry + rh > maxBottom2D) maxBottom2D = ry + rh;
    });

    const extra2D = maxBottom2D > 624 ? (maxBottom2D - 624 + 32) : 0;
    const extraZ3D = extra2D * SCALE;

    if (foundationMesh) {
        foundationMesh.scale.z = (28.4 + extraZ3D) / 28.4;
        foundationMesh.position.z = extraZ3D / 2;
    }
    if (walkableFloorMesh) {
        walkableFloorMesh.scale.z = (27.4 + extraZ3D) / 27.4;
        walkableFloorMesh.position.z = extraZ3D / 2;
    }
    if (wallWestMesh) {
        wallWestMesh.scale.z = (27.6 + extraZ3D) / 27.6;
        wallWestMesh.position.z = extraZ3D / 2;
    }
    if (grassIslandMesh) {
        grassIslandMesh.scale.set(1 + extraZ3D * 0.012, 1, 1 + extraZ3D * 0.025);
        grassIslandMesh.position.z = extraZ3D * 0.45;
    }
    maxBossZ = 12.2 + extraZ3D;
    if (sunLight) {
        sunLight.shadow.camera.bottom = -20 - extraZ3D;
        sunLight.shadow.camera.updateProjectionMatrix();
    }
    if (controls) {
        controls.maxDistance = Math.max(120, 120 + extraZ3D * 1.6);
    }

    const glassPartMat = new THREE.MeshPhysicalMaterial({
        color: 0xe0f2fe,
        transparent: true,
        opacity: 0.36,
        roughness: 0.08
    });
    const frameMat = new THREE.MeshStandardMaterial({ color: 0x334155, metalness: 0.4, roughness: 0.35 });

    list.forEach(d => {
        const zoneId = d.vchCodigoZona || d.VchCodigoZona || 'DEPTO_NUEVO';
        const rx = d.iRoomX ?? d.IRoomX ?? 660;
        const ry = d.iRoomY ?? d.IRoomY ?? 644;
        const rw = d.iRoomW ?? d.IRoomW ?? 424;
        const rh = d.iRoomH ?? d.IRoomH ?? 178;
        const sede = d.iIdOficinaSede ?? d.IIdOficinaSede ?? 1;
        const dual = !!(d.bIncluyeFrontendMaui ?? d.BIncluyeFrontendMaui);
        const colorStr = d.vchColorHex || d.VchColorHex || '#0EA5E9';
        const accentHex = parseHexColor(colorStr, 0x0ea5e9);
        const title = d.nvchNombreDepartamento || d.NvchNombreDepartamento || zoneId;

        const deskBX = d.iDeskBackX ?? d.IDeskBackX ?? (rx + 98);
        const deskBY = d.iDeskBackY ?? d.IDeskBackY ?? (ry + 96);
        const deskFX = d.iDeskFrontX ?? d.IDeskFrontX ?? (rx + rw - 98);
        const deskFY = d.iDeskFrontY ?? d.IDeskFrontY ?? (ry + 96);
        const codBack = d.vchCodigoAgenteBack || d.VchCodigoAgenteBack || '';
        const codFront = d.vchCodigoAgenteFront || d.VchCodigoAgenteFront || '';

        if (codBack) {
            ESCRITORIOS_AGENTE[`${sede}:${codBack}`] = { x: deskBX, y: deskBY };
            ESCRITORIOS_AGENTE[`${sede === 1 ? 2 : 1}:${codBack}`] = { x: deskBX, y: deskBY };
        }
        if (dual && codFront) {
            ESCRITORIOS_AGENTE[`${sede}:${codFront}`] = { x: deskFX, y: deskFY };
            ESCRITORIOS_AGENTE[`${sede === 1 ? 2 : 1}:${codFront}`] = { x: deskFX, y: deskFY };
        }

        dynamicZoneMap[zoneId] = { x: rx, y: ry, w: rw, h: rh, oficina: sede };

        const cx = to3DX(rx + rw / 2);
        const cz = to3DZ(ry + rh / 2);
        const w3 = rw * SCALE;
        const d3 = rh * SCALE;
        const floorH = 0.044;

        const roomGroup = new THREE.Group();
        roomGroup.userData = { type: 'ZONE', zoneId, deptOffice: sede };

        const trim = new THREE.Mesh(
            new THREE.BoxGeometry(w3 + 0.04, 0.028, d3 + 0.04),
            new THREE.MeshStandardMaterial({ color: accentHex, emissive: accentHex, emissiveIntensity: 0.22, roughness: 0.35 })
        );
        trim.position.set(cx, 0.014, cz);
        roomGroup.add(trim);

        const rFloor = new THREE.Mesh(
            new THREE.BoxGeometry(w3, floorH, d3),
            new THREE.MeshStandardMaterial({ map: makePatternTexture('#0f172a', '#1e293b', 4, '#' + accentHex.toString(16).padStart(6, '0')), roughness: 0.45 })
        );
        rFloor.position.set(cx, floorH / 2, cz);
        rFloor.receiveShadow = true;
        roomGroup.add(rFloor);

        // Mamparas de cristal con puerta central norte abierta hacia el corredor arterial
        const wallH = 2.0;
        const doorW = 3.2;
        const sideW = Math.max(0.5, (w3 - doorW) / 2);
        addGlassPartition(roomGroup, cx - (doorW / 2 + sideW / 2), floorH + wallH / 2, cz - d3 / 2, sideW, wallH, 0.08, glassPartMat, frameMat, accentHex);
        addGlassPartition(roomGroup, cx + (doorW / 2 + sideW / 2), floorH + wallH / 2, cz - d3 / 2, sideW, wallH, 0.08, glassPartMat, frameMat, accentHex);
        addGlassPartition(roomGroup, cx, floorH + wallH / 2, cz + d3 / 2, w3, wallH, 0.08, glassPartMat, frameMat, accentHex);
        addGlassPartition(roomGroup, cx - w3 / 2, floorH + wallH / 2, cz, 0.08, wallH, d3, glassPartMat, frameMat, accentHex);
        addGlassPartition(roomGroup, cx + w3 / 2, floorH + wallH / 2, cz, 0.08, wallH, d3, glassPartMat, frameMat, accentHex);

        const roomTagEl = document.createElement('div');
        roomTagEl.className = 'ofia-room-tag';
        roomTagEl.style.borderColor = '#' + accentHex.toString(16).padStart(6, '0');
        roomTagEl.textContent = title;
        const roomLabel = new CSS2DObject(roomTagEl);
        roomLabel.position.set(cx, 2.25, cz - d3 / 2 + 0.35);
        roomGroup.add(roomLabel);

        buildModernWorkstation(to3DX(deskBX), to3DZ(deskBY), accentHex, roomGroup, false, 3.2);
        if (dual) {
            buildModernWorkstation(to3DX(deskFX), to3DZ(deskFY), 0xec4899, roomGroup, true, 3.2);
        }

        dynamicDeptGroup.add(roomGroup);
        interactiveRoots.push(roomGroup);
    });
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

function metricasCarpetasOficina(snapshot, oficinaId) {
    const props = snapshot.propuestas || snapshot.Propuestas || [];
    const deOfi = props.filter(p => {
        const dest = p.iIdOficinaDestino ?? p.IIdOficinaDestino;
        const aut = p.iIdOficinaAutor ?? p.IIdOficinaAutor;
        return dest === oficinaId || (!dest && aut === oficinaId);
    });
    let porAprobar = 0, enPruebas = 0, conAtencion = 0, enCurso = 0;
    deOfi.forEach(p => {
        const est = p.vchEstatus || p.VchEstatus || '';
        if (est === 'PENDIENTE_FIRMA_PATRON' || est === 'POSPUESTO') porAprobar++;
        else if (est === 'EN_REVISION_PATRON' || est === 'ENTREGANDO_REPORTE') enPruebas++;
        else if (est === 'ERROR_COMPILACION') conAtencion++;
        else if (['PLANEANDO', 'APROBADO_EN_COLA', 'PROGRAMANDO_WORKTREE', 'VALIDANDO_QA', 'CORRIGIENDO_ERRORES'].includes(est)) enCurso++;
    });
    return { porAprobar, enPruebas, conAtencion, enCurso, total: deOfi.length };
}

function renderDeskFolderStack(desk, m) {
    if (!desk || !desk.folders) return;
    while (desk.folders.children.length > 0) desk.folders.remove(desk.folders.children[0]);

    // Bandeja metálica ejecutiva claramente visible y seleccionable sobre la madera
    const tray = new THREE.Mesh(
        new THREE.BoxGeometry(1.26, 0.06, 0.82),
        new THREE.MeshStandardMaterial({ color: 0x334155, metalness: 0.55, roughness: 0.35 })
    );
    tray.position.y = -0.04;
    tray.castShadow = true;
    desk.folders.add(tray);

    // Cartapacio base permanente en ambos escritorios para que siempre exista carpeta física clicable
    const baseColor = desk.zoneId === 'OFICINA_MAG' ? 0x14b8a6 : 0xf59e0b;
    const baseFolder = new THREE.Mesh(
        new THREE.BoxGeometry(0.86, 0.065, 0.58),
        new THREE.MeshStandardMaterial({ color: baseColor, emissive: baseColor, emissiveIntensity: 0.25, roughness: 0.32 })
    );
    baseFolder.position.set(0, 0.025, 0);
    baseFolder.rotation.y = 0.04;
    baseFolder.castShadow = true;
    desk.folders.add(baseFolder);

    const stackColors = [];
    for (let i = 0; i < Math.min(3, m.enPruebas || 0); i++) stackColors.push({ col: 0x34d399, emi: 0x10b981 });
    for (let i = 0; i < Math.min(4, m.porAprobar); i++) stackColors.push({ col: 0xfbbf24, emi: 0xf59e0b });
    for (let i = 0; i < Math.min(3, m.conAtencion); i++) stackColors.push({ col: 0xf87171, emi: 0xef4444 });
    for (let i = 0; i < Math.min(3, m.enCurso); i++) stackColors.push({ col: 0x38bdf8, emi: 0x0284c7 });
    if (stackColors.length === 0 && m.total > 0) {
        const extra = Math.min(3, m.total);
        for (let i = 0; i < extra; i++) stackColors.push({ col: 0x34d399, emi: 0x059669 });
    }

    stackColors.slice(0, 7).forEach((item, idx) => {
        const f = new THREE.Mesh(
            new THREE.BoxGeometry(0.76, 0.065, 0.52),
            new THREE.MeshStandardMaterial({ color: item.col, emissive: item.emi, emissiveIntensity: 0.42, roughness: 0.28 })
        );
        f.position.set(0, 0.095 + idx * 0.078, 0);
        f.rotation.y = idx % 2 === 0 ? -0.07 : 0.08;
        f.castShadow = true;
        desk.folders.add(f);
    });

    if ((m.enPruebas || 0) > 0) desk.badge.textContent = `${m.enPruebas} en pruebas · Ver (${m.total})`;
    else if (m.porAprobar > 0) desk.badge.textContent = `${m.porAprobar} por aprobar · Ver (${m.total})`;
    else if (m.conAtencion > 0) desk.badge.textContent = `${m.conAtencion} con atención · Ver (${m.total})`;
    else if (m.enCurso > 0) desk.badge.textContent = `${m.enCurso} en curso · Ver (${m.total})`;
    else if (m.total > 0) desk.badge.textContent = `Bandeja (${m.total} casos)`;
    else desk.badge.textContent = 'Abrir bandeja';

    desk.count = m.porAprobar + (m.enPruebas || 0) + m.conAtencion;
}

function updateBossFolders3D(snapshot) {
    bossDesks.forEach(desk => {
        const m = metricasCarpetasOficina(snapshot, desk.oficinaId);
        renderDeskFolderStack(desk, m);
    });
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

    SILLAS_SALA_JUNTAS.forEach((s, idx) => {
        buildOfficeChair(g, to3DX(s.x), to3DZ(s.y), 0x0284c7, idx < 3);
    });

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
    for (let i = 0; i <= 1; i++) {
        const rx = cx - 0.45 + i * 0.9;
        const rz = cz - 1.55 + i * 2.1;
        const rack = new THREE.Mesh(new THREE.BoxGeometry(1.12, 2.35, 0.98), rackMat);
        rack.position.set(rx, 1.18, rz);
        rack.castShadow = true;
        scene.add(rack);

        for (let row = 0; row < 4; row++) {
            const ledMat = new THREE.MeshStandardMaterial({ color: 0x22d3ee, emissive: 0x06b6d4, emissiveIntensity: 0.9 });
            const led = new THREE.Mesh(new THREE.BoxGeometry(0.78, 0.08, 0.04), ledMat);
            led.position.set(rx, 0.65 + row * 0.42, rz + 0.51);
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
    const p = resolveCharacterProfile(code, badgeColor);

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
    rebuildDynamicDepartments(snapshot.departamentos || snapshot.Departamentos || []);
    updateBossFolders3D(snapshot);
    ofiaPausa = !!(snapshot.bEnPausa ?? snapshot.BEnPausa);
    const vistaCampo = snapshot.iIdOficinaVista ?? snapshot.IIdOficinaVista;
    const campus = !!(snapshot.bCampus ?? snapshot.BCampus) || vistaCampo === 0 || vistaCampo == null;
    const vista = vistaCampo > 0 ? vistaCampo : 2;
    const oficinas = snapshot.oficinas || snapshot.Oficinas || [];

    const aplicarVisibilidad = (root, visible) => {
        if (!root) return;
        root.visible = visible;
        root.traverse(child => {
            child.visible = visible;
            if (child.element) child.element.style.display = visible ? '' : 'none';
        });
    };
    scene.traverse(obj => {
        const id = obj.userData && obj.userData.zoneId;
        const deptOff = obj.userData && obj.userData.deptOffice;
        if (id === 'OFICINA_MAG' || id === 'ALA_MAG') aplicarVisibilidad(obj, campus || vista === 2);
        if (id === 'OFICINA_ALAN' || id === 'ALA_ALAN') aplicarVisibilidad(obj, campus || vista === 1);
        if (deptOff === 1 || deptOff === 2) aplicarVisibilidad(obj, campus || vista === deptOff);
    });

    const pintarPatron = (rig, oficina) => {
        if (!rig) return;
        const visible = !oficina ? (campus || vista === (rig === bossAlan ? 1 : 2)) : (campus || vista === oficina.iIdOficina);
        aplicarVisibilidad(rig.root, visible);
        if (!visible) return;
        rig.nameEl.textContent = oficina ? oficina.nvchDueno : rig.nameEl.textContent;
        if (!walkBossMode) {
            rig.thoughtEl.textContent = '';
            rig.thoughtEl.style.display = 'none';
        }
    };
    const ofiMag = oficinas.find(o => (o.iIdOficina ?? o.IIdOficina) === 2);
    const ofiAlan = oficinas.find(o => (o.iIdOficina ?? o.IIdOficina) === 1);
    pintarPatron(bossMag, ofiMag || (campus || vista === 2 ? { iIdOficina: 2, nvchDueno: 'Magdaleno' } : null));
    pintarPatron(bossAlan, ofiAlan || (campus || vista === 1 ? { iIdOficina: 1, nvchDueno: 'Alan' } : null));
    bossRig = vista === 1 ? bossAlan : bossMag;

    const list = snapshot.agentes || snapshot.Agentes || [];
    const seen = new Set();
    list.forEach((a, idx) => {
        const code = a.vchCodigoAgente;
        const oficina = a.iIdOficina || 2;
        const key = `${oficina}:${code}`;
        seen.add(key);
        const homeDesk = ESCRITORIOS_AGENTE[key] || { x: a.iCubiculoX || a.iPosX || (oficina === 1 ? 830 : 200), y: a.iCubiculoY || a.iPosY || 360 };
        let rig = agentRigs[key];
        if (!rig) {
            rig = createRealisticHuman3D({
                code,
                name: a.nvchNombreMostrar || code,
                thought: a.nvchPensamientoActual || '',
                badgeColor: a.vchColorAvatar || '#3B82F6',
                isBoss: false,
                startX: to3DX(homeDesk.x),
                startZ: to3DZ(homeDesk.y)
            });
            agentRigs[key] = rig;
        }
        rig.root.userData.code = key;
        rig.arcadeSlotIndex = idx;
        rig.home = homeDesk;
        rig.detalle = a.nvchPensamientoActual || '';
        rig.proyecto = a.nvchProyectoObjetivo || '';
        prepararConducta(rig, a, snapshot, list);
        rig.zone = rig.viaje.zona;
        rig.anim = rig.viaje.anim || (rig.viaje.zona === 'SALA_VIDEOJUEGOS' ? 'PLAYING_GAMES' : 'WAITING_APPROVAL');

        // En el Hub compartido de Incubadora evitamos que dos avatares de ambas sedes ocupen la misma silla cuando Campus está activo
        const esHubIncubadora = (code === 'agente-incubadora' || code === 'agente-frontend-maui') && rig.zone === 'ZONA_INCUBADORA';
        const visibleAgente = esHubIncubadora
            ? (campus ? oficina === 1 : vista === oficina)
            : (campus || vista === oficina);
        aplicarVisibilidad(rig.root, visibleAgente);

        const rol = (a.nvchRolCorto || a.nvchNombreMostrar || code).split(' ')[0];
        const proy = (a.nvchProyectoObjetivo || '').length > 18
            ? (a.nvchProyectoObjetivo || '').slice(0, 16) + '…'
            : (a.nvchProyectoObjetivo || '');
        rig.nameEl.textContent = proy ? `${rol} · ${proy}` : rol;
        pintarGlobo(rig);
    });
    Object.keys(agentRigs).forEach(k => {
        if (!seen.has(k)) aplicarVisibilidad(agentRigs[k].root, false);
    });
}

function stripEmojis(txt) {
    if (!txt) return '';
    return String(txt).replace(/[\uD800-\uDBFF][\uDC00-\uDFFF]|[\u2600-\u27BF]|\uFE0F/g, '').replace(/\s{2,}/g, ' ').trim();
}

function pintarGlobo(rig) {
    if (!rig || rig.isBoss || !rig.thoughtEl) return;
    const elegido = seleccionadoKey === rig.root.userData.code;
    const burbuja = stripEmojis(textoGlobo(rig));
    if (elegido) rig.thoughtEl.textContent = stripEmojis(rig.detalle) || burbuja || '';
    else rig.thoughtEl.textContent = burbuja;
    rig.thoughtEl.style.display = rig.thoughtEl.textContent ? 'block' : 'none';
}

function propuestasDe(snapshot) {
    return snapshot.propuestas || snapshot.Propuestas || [];
}

function propuestaActivaDeAgente(agent, snapshot, estados) {
    return propuestasDe(snapshot).find(p => {
        const autor = p.iIdAgenteAutor ?? p.IIdAgenteAutor;
        const origen = p.iIdOficinaAutor ?? p.IIdOficinaAutor ?? agent.iIdOficina;
        const est = p.vchEstatus || p.VchEstatus || '';
        return autor === agent.iIdAgente && origen === agent.iIdOficina && estados.includes(est);
    }) || null;
}

function oficinaTieneEstado(oficina, snapshot, estados) {
    return propuestasDe(snapshot).some(p => {
        const origen = p.iIdOficinaAutor ?? p.IIdOficinaAutor;
        const est = p.vchEstatus || p.VchEstatus || '';
        return origen === oficina && estados.includes(est);
    });
}

function textoGlobo(rig) {
    if (!rig || !rig.viaje) return '';
    if (rig.viaje.zona === 'ZONA_INCUBADORA') return rig.viaje.nota || 'Incubadora lista para fundar proyectos';
    if (rig.viaje.zona === 'SALA_JUNTAS') return rig.viaje.nota || 'Planeando con Estratega IA';
    if (rig.viaje.zona === 'CUBICULO') return rig.viaje.nota || 'Programando en Worktree';
    if (rig.viaje.zona === 'ZONA_QA') return rig.viaje.nota || 'Validando E2E con Inspector QA';
    if (rig.viaje.zona === 'OFICINA_PATRON') return rig.viaje.nota || 'Esperando autorización';
    if (rig.viaje.enSala) return rig.viaje.nota || 'En sala común';
    return '';
}

function slotArcade(rig, agent) {
    const idx = typeof rig.arcadeSlotIndex === 'number' ? rig.arcadeSlotIndex : Math.max(0, (agent.iIdAgente || 1) - 1);
    return SLOTS_ARCADE[idx % SLOTS_ARCADE.length];
}

function slotOficinaPatron(destOfi, agent, snapshot) {
    const slots = SLOTS_OFICINA_PATRON[destOfi] || SLOTS_OFICINA_PATRON[2];
    const esperando = propuestasDe(snapshot)
        .filter(p => {
            const dest = p.iIdOficinaDestino ?? p.IIdOficinaDestino;
            const est = p.vchEstatus || p.VchEstatus || '';
            return dest === destOfi && (est === 'PENDIENTE_FIRMA_PATRON' || est === 'ENTREGANDO_REPORTE' || est === 'EN_REVISION_PATRON');
        })
        .sort((a, b) => (a.iIdPropuesta ?? a.IIdPropuesta ?? 0) - (b.iIdPropuesta ?? b.IIdPropuesta ?? 0));
    const idx = esperando.findIndex(p => (p.iIdAgenteAutor ?? p.IIdAgenteAutor) === agent.iIdAgente);
    const slotIdx = idx >= 0 ? idx : Math.max(0, (agent.iIdAgente || 1) % slots.length);
    return slots[slotIdx % slots.length];
}

function slotSalaJuntas(agent, list) {
    const enJunta = (list || []).filter(x => x.vchZonaActual === 'SALA_JUNTAS' || x.vchCodigoAgente === 'agente-estratega-ia');
    let idx = enJunta.findIndex(x => x.iIdAgente === agent.iIdAgente && x.iIdOficina === agent.iIdOficina);
    if (idx < 0) idx = agent.vchCodigoAgente === 'agente-estratega-ia' ? 1 : 0;
    if (agent.vchCodigoAgente === 'agente-estratega-ia') {
        return agent.iIdOficina === 1 ? SILLAS_SALA_JUNTAS[2] : SILLAS_SALA_JUNTAS[0];
    }
    const opciones = [SILLAS_SALA_JUNTAS[1], SILLAS_SALA_JUNTAS[4], SILLAS_SALA_JUNTAS[3], SILLAS_SALA_JUNTAS[5]];
    return opciones[Math.abs(agent.iIdAgente || idx) % opciones.length];
}

function aquiEnPlano(rig) {
    if (!rig.root) return rig.home;
    return {
        x: Math.round(rig.root.position.x / SCALE + 550),
        y: Math.round(rig.root.position.z / SCALE + 320)
    };
}

function rutaSuave(aqui, destino, waypoints = []) {
    const pts = [aqui, ...waypoints, destino];
    const limpios = [pts[0]];
    for (let i = 1; i < pts.length; i++) {
        const prev = limpios[limpios.length - 1];
        if (Math.hypot(pts[i].x - prev.x, pts[i].y - prev.y) > 8) limpios.push(pts[i]);
    }
    return limpios;
}

function prepararConducta(rig, agent, snapshot, list) {
    const oficina = agent.iIdOficina || (rig.home.x < 550 ? 2 : 1);
    const codigo = agent.vchCodigoAgente || '';
    const aqui = aquiEnPlano(rig);

    const propPlaneando = propuestaActivaDeAgente(agent, snapshot, ['PLANEANDO']);
    const propTrabajando = propuestaActivaDeAgente(agent, snapshot, ['APROBADO_EN_COLA', 'PROGRAMANDO_WORKTREE', 'CORRIGIENDO_ERRORES']);
    const propValidandoQa = propuestaActivaDeAgente(agent, snapshot, ['VALIDANDO_QA']);
    const propPorFirmar = propuestaActivaDeAgente(agent, snapshot, ['PENDIENTE_FIRMA_PATRON', 'ENTREGANDO_REPORTE', 'EN_REVISION_PATRON']);

    const esEstrategaEnJunta = codigo === 'agente-estratega-ia' && (oficinaTieneEstado(oficina, snapshot, ['PLANEANDO']) || agent.vchZonaActual === 'SALA_JUNTAS');
    const esInspectorEnQa = codigo === 'agente-qa-e2e' && (oficinaTieneEstado(oficina, snapshot, ['VALIDANDO_QA']) || agent.vchZonaActual === 'ZONA_QA');

    let id, puntos, zona, anim, nota;
    if (propPlaneando || esEstrategaEnJunta || agent.vchZonaActual === 'SALA_JUNTAS') {
        const asiento = slotSalaJuntas(agent, list);
        const puertaX = rig.home.x < 550 ? 468 : 632;
        id = 'sala:' + (propPlaneando ? (propPlaneando.iIdPropuesta ?? propPlaneando.IIdPropuesta) : `${oficina}:${agent.iIdAgente}`);
        zona = 'SALA_JUNTAS';
        anim = 'MEETING';
        puntos = rutaSuave(aqui, asiento, [{ x: puertaX, y: Math.min(430, Math.max(215, aqui.y)) }, SALA_CENTRO]);
        nota = codigo === 'agente-estratega-ia' ? 'Diseñando arquitectura' : 'Planeando con Estratega IA';
    } else if (propValidandoQa || esInspectorEnQa || agent.vchZonaActual === 'ZONA_QA') {
        const deskQa = ESCRITORIOS_AGENTE[`${oficina}:agente-qa-e2e`] || (oficina === 1 ? { x: 900, y: 470 } : { x: 150, y: 590 });
        const destinoQa = codigo === 'agente-qa-e2e'
            ? { x: deskQa.x, y: deskQa.y }
            : { x: deskQa.x + (oficina === 2 ? 56 : -56), y: deskQa.y - 8 };
        id = 'qa:' + (propValidandoQa ? (propValidandoQa.iIdPropuesta ?? propValidandoQa.IIdPropuesta) : `${oficina}:qa`);
        zona = 'ZONA_QA';
        anim = codigo === 'agente-qa-e2e' ? 'TYPING' : 'QA_REVIEW';
        puntos = rutaSuave(aqui, destinoQa, [{ x: oficina === 2 ? 228 : 872, y: Math.max(240, aqui.y) }]);
        nota = codigo === 'agente-qa-e2e' ? 'Ejecutando pruebas E2E' : 'Validando con Inspector QA';
    } else if (propTrabajando || agent.vchZonaActual === 'CUBICULO' && (agent.vchEstadoAnimacion === 'BUILDING' || agent.vchEstadoAnimacion === 'FIXING')) {
        const est = propTrabajando ? (propTrabajando.vchEstatus || propTrabajando.VchEstatus || '') : '';
        id = 'work:' + (propTrabajando ? `${propTrabajando.iIdPropuesta ?? propTrabajando.IIdPropuesta}:${est}` : `${oficina}:${agent.iIdAgente}`);
        zona = 'CUBICULO';
        anim = 'BUILDING';
        const pasilloX = oficina === 2 ? 228 : 872;
        puntos = rutaSuave(aqui, rig.home, aqui.x > 440 && aqui.x < 660 ? [{ x: oficina === 2 ? 430 : 670, y: 380 }, { x: pasilloX, y: rig.home.y }] : []);
        nota = est === 'CORRIGIENDO_ERRORES'
            ? 'Ajustando hallazgos de QA'
            : (est === 'APROBADO_EN_COLA' ? 'En cola de ejecución' : 'Programando en su escritorio');
    } else if (propPorFirmar || agent.vchZonaActual === 'OFICINA_PATRON') {
        const destOfi = propPorFirmar ? ((propPorFirmar.iIdOficinaDestino ?? propPorFirmar.IIdOficinaDestino) || oficina) : oficina;
        const puertaExt = PUERTA_PATRON_EXT[destOfi] || PUERTA_PATRON_EXT[oficina];
        const puertaInt = PUERTA_PATRON_INT[destOfi] || PUERTA_PATRON_INT[oficina];
        const llegada = slotOficinaPatron(destOfi, agent, snapshot);
        const cruza = destOfi !== oficina;
        const pid = propPorFirmar ? (propPorFirmar.iIdPropuesta ?? propPorFirmar.IIdPropuesta) : `${oficina}:${agent.iIdAgente}`;
        id = `entrega:${pid}:${llegada.x}:${llegada.y}`;
        zona = 'OFICINA_PATRON';
        anim = 'WAITING_APPROVAL';
        const wps = cruza
            ? [{ x: oficina === 2 ? 468 : 632, y: SALA_CENTRO.y }, SALA_CENTRO, { x: destOfi === 2 ? 432 : 668, y: 245 }, puertaExt, puertaInt]
            : (aqui.y < 198 && Math.abs(aqui.x - puertaInt.x) < 160
                ? [puertaInt]
                : [{ x: puertaExt.x, y: Math.max(228, Math.min(420, aqui.y)) }, puertaExt, puertaInt]);
        puntos = rutaSuave(aqui, llegada, wps);
        const est = propPorFirmar ? (propPorFirmar.vchEstatus || propPorFirmar.VchEstatus || '') : '';
        nota = est === 'EN_REVISION_PATRON'
            ? 'En guardia esperando pruebas de Dirección'
            : (est === 'ENTREGANDO_REPORTE' ? 'Entregando resultado validado' : 'Esperando autorización');
    } else if (codigo === 'agente-incubadora' || codigo === 'agente-frontend-maui' || agent.vchZonaActual === 'ZONA_INCUBADORA') {
        id = `incubadora:${oficina}:${codigo}`;
        zona = 'ZONA_INCUBADORA';
        anim = 'TYPING';
        puntos = rutaSuave(aqui, rig.home, []);
        nota = codigo === 'agente-frontend-maui'
            ? 'Arquitecto SharedUI + Web + MAUI'
            : 'Haz clic para fundar un proyecto desde cero';
    } else if (String(agent.vchZonaActual || '').startsWith('DEPTO_')) {
        id = `depto:${oficina}:${codigo}:${rig.home.x}:${rig.home.y}`;
        zona = 'CUBICULO';
        anim = 'TYPING';
        const pasilloX = oficina === 2 ? 228 : 872;
        puntos = rutaSuave(aqui, rig.home, Math.hypot(aqui.x - rig.home.x, aqui.y - rig.home.y) > 40 ? [{ x: pasilloX, y: rig.home.y - 40 }] : []);
        nota = codigo.endsWith('-front') ? 'Estación SharedUI + MAUI lista' : 'Estación Backend + Admin PWA lista';
    } else {
        const slot = slotArcade(rig, agent);
        const puertaX = oficina === 2 ? 462 : 582;
        id = `juegos:${slot.x}:${slot.y}`;
        zona = 'SALA_VIDEOJUEGOS';
        anim = 'PLAYING_GAMES';
        const wps = (aqui.x >= 445 && aqui.x <= 600 && aqui.y >= 480)
            ? []
            : [{ x: oficina === 2 ? 395 : 685, y: 472 }, { x: puertaX, y: 488 }];
        puntos = rutaSuave(aqui, slot, wps);
        nota = '';
    }
    if (!rig.viaje || rig.viaje.id !== id) {
        rig.viaje = { id, puntos, i: 0, enSala: false, nota, zona, anim, pausaHasta: 0 };
    } else {
        rig.viaje.nota = nota;
        rig.viaje.zona = zona;
        rig.viaje.anim = anim;
    }
}

function animateCharacterRig(rig, dt, elapsed) {
    if (!rig.root.visible) return;
    if (rig.viaje) {
        const punto = rig.viaje.puntos[Math.min(rig.viaje.i, rig.viaje.puntos.length - 1)];
        rig.tx = to3DX(punto.x);
        rig.tz = to3DZ(punto.y);
    }
    if (ofiaPausa && !rig.viaje) {
        rig.root.position.x = rig.tx;
        rig.root.position.z = rig.tz;
        return;
    }
    const dx = rig.tx - rig.root.position.x;
    const dz = rig.tz - rig.root.position.z;
    const dist = Math.hypot(dx, dz);

    if (rig.gamepad) {
        rig.gamepad.visible = (!rig.isBoss && rig.zone === 'SALA_VIDEOJUEGOS' && dist <= 0.12);
    }

    if (dist > 0.08) {
        // CAMINATA HUMANA NATURAL DE 2 SEGMENTOS (MUSLOS + RODILLAS + CODOS)
        const paso = rig.viaje ? 16 : Math.min(5.6, dist * 2.4 + 1.8);
        const speed = paso * dt;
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

    if (rig.viaje && rig.viaje.i < rig.viaje.puntos.length - 1) {
        const punto = rig.viaje.puntos[rig.viaje.i];
        if (punto === SALA_CENTRO) {
            rig.viaje.enSala = true;
            if (!rig.viaje.pausaHasta) rig.viaje.pausaHasta = elapsed + 1.6;
            pintarGlobo(rig);
            if (elapsed < rig.viaje.pausaHasta) return;
            rig.viaje.enSala = false;
            pintarGlobo(rig);
        }
        rig.viaje.i += 1;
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
    } else if (rig.zone === 'SALA_JUNTAS') {
        const tableZ = to3DZ(310);
        const yaw = rig.root.position.z < tableZ ? 0 : Math.PI;
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, yaw, 0.14);
        rig.bodyPivot.position.y = -0.22;
        rig.leftLeg.hipPivot.rotation.x = -1.25;
        rig.leftLeg.kneePivot.rotation.x = 1.25;
        rig.rightLeg.hipPivot.rotation.x = -1.25;
        rig.rightLeg.kneePivot.rotation.x = 1.25;
        rig.leftArm.shoulderPivot.rotation.x = -0.55 + Math.sin(elapsed * 3.2 + rig.phaseOffset) * 0.14;
        rig.leftArm.elbowPivot.rotation.x = -0.75;
        rig.rightArm.shoulderPivot.rotation.x = -0.55 + Math.cos(elapsed * 3.0 + rig.phaseOffset) * 0.14;
        rig.rightArm.elbowPivot.rotation.x = -0.75;
        rig.headGroup.rotation.y = Math.sin(elapsed * 1.6 + rig.phaseOffset) * 0.22;
        rig.headGroup.rotation.z = 0;
    } else if (rig.zone === 'ZONA_QA' && rig.code === 'agente-qa-e2e') {
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, Math.PI, 0.15);
        rig.bodyPivot.position.y = -0.22;
        rig.leftLeg.hipPivot.rotation.x = -1.28;
        rig.leftLeg.kneePivot.rotation.x = 1.28;
        rig.rightLeg.hipPivot.rotation.x = -1.28;
        rig.rightLeg.kneePivot.rotation.x = 1.28;
        const tCycle = elapsed * 17 + rig.phaseOffset;
        rig.leftArm.shoulderPivot.rotation.x = -0.68;
        rig.leftArm.elbowPivot.rotation.x = -0.82 + Math.sin(tCycle) * 0.16;
        rig.rightArm.shoulderPivot.rotation.x = -0.68;
        rig.rightArm.elbowPivot.rotation.x = -0.82 + Math.cos(tCycle) * 0.16;
        rig.headGroup.rotation.y = Math.sin(elapsed * 1.8) * 0.18;
        rig.headGroup.rotation.z = 0;
    } else {
        // DE PIE EN JUNTA / RACKS SQL / ZONA QA / OFICINA DEL PATRÓN
        const lookCenterYaw = (rig.zone === 'OFICINA_PATRON' || rig.zone === 'ZONA_QA')
            ? Math.PI
            : Math.atan2(-rig.root.position.x, -rig.root.position.z);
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
            bossRig.tz = THREE.MathUtils.clamp(bossRig.root.position.z + moveVec.z * step * 2.2, -12.0, maxBossZ);
            bossRig.thoughtEl.textContent = 'Recorriendo el campus';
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
    holoBlueprints.forEach(cube => {
        cube.rotation.y = elapsed * 0.85;
        cube.rotation.x = Math.sin(elapsed * 1.4) * 0.25;
        cube.position.y = 1.46 + Math.sin(elapsed * 2.4) * 0.06;
    });
    bossDesks.forEach(desk => {
        if (desk.count > 0) desk.folders.position.y = desk.baseY + Math.sin(elapsed * 3.8) * 0.045;
    });

    if (bossMag) animateCharacterRig(bossMag, dt, elapsed);
    if (bossAlan) animateCharacterRig(bossAlan, dt, elapsed);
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
            bossRig.tz = THREE.MathUtils.clamp(pt.z, -12.0, maxBossZ);
            bossRig.thoughtEl.textContent = 'Supervisando en piso';
            return;
        }
    }

    // Resolver todos los objetos impactados y priorizar Escritorio/Carpetas > Incubadora > Patrón > Agente > Oficina Ejecutiva > Ala
    const hits = raycaster.intersectObjects(interactiveRoots, true);
    const resolved = [];
    for (const hit of hits) {
        let cur = hit.object;
        while (cur && !cur.userData?.type) cur = cur.parent;
        if (!cur || !cur.visible) continue;
        const ud = cur.userData;
        const prio = (ud.type === 'BOSS_DESK' || ud.type === 'INCUBADORA_HUB') ? 1
            : ud.type === 'BOSS' ? 2
            : ud.type === 'AGENT' ? 3
            : (ud.type === 'ZONE' && (String(ud.zoneId || '').startsWith('OFICINA_') || ud.zoneId === 'ZONA_INCUBADORA')) ? 4
            : 5;
        resolved.push({ ud, prio, dist: hit.distance });
    }
    resolved.sort((a, b) => (a.prio - b.prio) || (a.dist - b.dist));

    if (resolved.length > 0) {
        const best = resolved[0].ud;
        if (best.type === 'INCUBADORA_HUB') {
            focusZone('ZONA_INCUBADORA');
            if (dotNetRef) dotNetRef.invokeMethodAsync('OnIncubadoraClickedFromCanvas');
            return;
        }
        if (best.type === 'BOSS_DESK') {
            focusZone(best.zoneId);
            if (dotNetRef) dotNetRef.invokeMethodAsync('OnOficinaPatronClickedFromCanvas', best.oficinaId);
            return;
        }
        if (best.type === 'BOSS') {
            const isAlan = best.code === 'PATRON_ALAN';
            focusZone(isAlan ? 'OFICINA_ALAN' : 'OFICINA_MAG');
            if (dotNetRef) dotNetRef.invokeMethodAsync('OnOficinaPatronClickedFromCanvas', isAlan ? 1 : 2);
            return;
        }
        if (best.type === 'AGENT') {
            seleccionadoKey = best.code;
            Object.values(agentRigs).forEach(r => pintarGlobo(r));
            focusAgent(best.code);
            if (dotNetRef) dotNetRef.invokeMethodAsync('OnAgenteClickedFromCanvas', best.code);
            return;
        }
        if (best.type === 'ZONE') {
            focusZone(best.zoneId);
            if (best.zoneId === 'ZONA_INCUBADORA' && dotNetRef) {
                dotNetRef.invokeMethodAsync('OnIncubadoraClickedFromCanvas');
                return;
            }
            if (String(best.zoneId || '').startsWith('OFICINA_') && dotNetRef) {
                dotNetRef.invokeMethodAsync('OnOficinaPatronClickedFromCanvas', best.zoneId === 'OFICINA_ALAN' ? 1 : 2);
            }
            return;
        }
    }
}

function focusZone(zoneId) {
    followTargetCode = null;
    walkBossMode = false;
    if (zoneId === 'OVERVIEW') {
        flyGoalTarget.set(0, 0.3, -1);
        flyGoalCamPos.set(12, 56, 44);
        flyActive = true;
        return;
    }
    const VIRTUAL_TARGETS = {
        OFICINA_PATRON: { x: 228, y: 112 },
        OFICINA_MAG:    { x: 228, y: 112 },
        OFICINA_ALAN:   { x: 872, y: 112 },
        ZONA_QA:        { x: 180, y: 585 },
        ZONA_QA_ALAN:   { x: 900, y: 470 },
        CUB_GEO:        { x: 100, y: 310 },
        CUB_NEG:        { x: 230, y: 310 },
        CUB_LAN:        { x: 360, y: 310 },
        CUB_CON:        { x: 100, y: 460 },
        CUB_SAN:        { x: 230, y: 460 },
        CUB_QA:         { x: 150, y: 590 }
    };
    if (VIRTUAL_TARGETS[zoneId]) {
        const vt = VIRTUAL_TARGETS[zoneId];
        const tx = to3DX(vt.x);
        const tz = to3DZ(vt.y);
        flyGoalTarget.set(tx, 1.0, tz);
        flyGoalCamPos.set(tx + 7.2, 9.2, tz + 9.8);
        flyActive = true;
        return;
    }
    const z = ZONES_DEF.find(item => item.id === zoneId) || dynamicZoneMap[zoneId];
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
            bossRig.thoughtEl.textContent = 'Haz clic en cualquier piso o usa WASD para caminar';
        } else {
            bossRig.tx = bossRig.defaultHomeX;
            bossRig.tz = bossRig.defaultHomeZ;
            bossRig.thoughtEl.textContent = 'En dirección';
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
    bossMag = null;
    bossAlan = null;
    bossDesks = [];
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
