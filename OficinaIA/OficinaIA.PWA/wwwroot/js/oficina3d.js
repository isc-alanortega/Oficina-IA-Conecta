/**
 * CONECTA SOFTWARE OFICINA — Motor Videojuego Isométrico 3D v3 (Mega Campus 1600x1060 · 60 FPS Turbo)
 * - Remodelación arquitectónica amplia (+140% superficie) para Departamentos Duales (Backend + Frontend SharedUI/MAUI + Landings)
 * - Mega Arena Gamer & Lounge Recreativo (1160x324: 6 Arcades RGB, 2 Lounges TV 85" + 6 Puffs, Air-Hockey, Futbolito, Ping-Pong y Snack Bar)
 * - Optimización GPU extrema: Geometrías y Materiales compartidos, Hitboxes planos O(1), Sombras selectivas, DOM-diffing en CSS2D y pausa en pestaña oculta
 */
import * as THREE from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { CSS2DRenderer, CSS2DObject } from 'three/addons/renderers/CSS2DRenderer.js';

const SCALE = 0.042;
const CENTER_X = 800;
const CENTER_Y = 530;
const BASE_BOTTOM_2D = 1042;
const to3DX = (x2d) => (x2d - CENTER_X) * SCALE;
const to3DZ = (y2d) => (y2d - CENTER_Y) * SCALE;

const ZONES_DEF = [
    { id: 'OFICINA_MAG',      x: 24,   y: 16,  w: 536,  h: 208, title: 'Dirección · Magdaleno',               floor: 'wood_vip',    accent: 0x0f766e },
    { id: 'ZONA_INCUBADORA',  x: 584,  y: 16,  w: 432,  h: 208, title: 'Incubadora de Proyectos (Back+Front)', floor: 'tech_cyber',  accent: 0x0ea5e9 },
    { id: 'OFICINA_ALAN',     x: 1040, y: 16,  w: 536,  h: 208, title: 'Dirección · Alan',                    floor: 'wood_vip',    accent: 0xb45309 },
    { id: 'ALA_MAG',          x: 24,   y: 248, w: 536,  h: 432, title: 'Ala Departamental · Magdaleno',       floor: 'ala_azul',    accent: 0x2563eb, kind: 'ala' },
    { id: 'SALA_JUNTAS',      x: 584,  y: 248, w: 432,  h: 296, title: 'Gran Sala Común & Estrategia IA',     floor: 'sala_clara',  accent: 0x0284c7 },
    { id: 'SERVIDORES_SQL',   x: 584,  y: 564, w: 432,  h: 116, title: 'Centro de Datos SQL Read-Only',       floor: 'tech_cyber',  accent: 0x06b6d4 },
    { id: 'ALA_ALAN',         x: 1040, y: 248, w: 536,  h: 432, title: 'Ala Departamental · Alan',            floor: 'ala_morado',  accent: 0x6d28d9, kind: 'ala' },
    { id: 'SALA_VIDEOJUEGOS', x: 220,  y: 706, w: 1160, h: 324, title: 'Mega Arena Gamer & Lounge Recreativo', floor: 'arcade_neon', accent: 0xd946ef }
];

const SALA_CENTRO = { x: 800, y: 396 };
const PUERTA_PATRON_EXT = { 1: { x: 1308, y: 240 }, 2: { x: 292, y: 240 } };
const PUERTA_PATRON_INT = { 1: { x: 1308, y: 196 }, 2: { x: 292, y: 196 } };

const SLOTS_OFICINA_PATRON = {
    1: [
        { x: 1196, y: 152 }, { x: 1252, y: 152 }, { x: 1308, y: 152 }, { x: 1364, y: 152 }, { x: 1420, y: 152 },
        { x: 1224, y: 186 }, { x: 1280, y: 186 }, { x: 1336, y: 186 }, { x: 1392, y: 186 }
    ],
    2: [
        { x: 180, y: 152 }, { x: 236, y: 152 }, { x: 292, y: 152 }, { x: 348, y: 152 }, { x: 404, y: 152 },
        { x: 208, y: 186 }, { x: 264, y: 186 }, { x: 320, y: 186 }, { x: 376, y: 186 }
    ]
};

const ESCRITORIOS_AGENTE = {
    // Ala Oeste — Magdaleno (Suites Back + Front + Landing ampliamente separadas)
    '2:agente-geoconecta':            { x: 116, y: 318 },
    '2:agente-geoconecta-front':      { x: 292, y: 318 },
    '2:agente-conectacontrol':        { x: 468, y: 318 },
    '2:agente-conectanegocios':       { x: 116, y: 432 },
    '2:agente-conectanegocios-front': { x: 292, y: 432 },
    '2:agente-conectalanding':        { x: 468, y: 432 },
    '2:agente-santiagoia':            { x: 116, y: 546 },
    '2:agente-santiagoia-front':      { x: 292, y: 546 },
    '2:agente-miradorlanding':        { x: 468, y: 546 },
    '2:agente-qa-e2e':                { x: 116, y: 646 },
    '2:agente-plantilla':             { x: 292, y: 646 },
    '2:agente-estratega-ia':          { x: 468, y: 646 },

    // Ala Este — Alan (Suites Back + Front + Aguas Mirador ampliamente separadas)
    '1:agente-geoconecta':            { x: 1132, y: 318 },
    '1:agente-geoconecta-front':      { x: 1308, y: 318 },
    '1:agente-miradorlanding':        { x: 1484, y: 318 },
    '1:agente-conectanegocios':       { x: 1132, y: 432 },
    '1:agente-conectanegocios-front': { x: 1308, y: 432 },
    '1:agente-conectalanding':        { x: 1484, y: 432 },
    '1:agente-santiagoia':            { x: 1132, y: 546 },
    '1:agente-santiagoia-front':      { x: 1308, y: 546 },
    '1:agente-oficinaia':             { x: 1484, y: 546 },
    '1:agente-qa-e2e':                { x: 1132, y: 646 },
    '1:agente-aguasmirador':          { x: 1308, y: 646 },
    '1:agente-estratega-ia':          { x: 1484, y: 646 },

    // Hub Central Incubadora Dual
    '1:agente-incubadora':            { x: 688, y: 148 },
    '2:agente-incubadora':            { x: 688, y: 148 },
    '1:agente-frontend-maui':         { x: 912, y: 148 },
    '2:agente-frontend-maui':         { x: 912, y: 148 }
};

// 32 Estaciones de Juego espaciadas dentro de la Mega Arena Gamer (x: 260..1340, y: 760..985)
const SLOTS_ARCADE = [
    // Fila Norte: Frente a las 6 Máquinas Arcade, Pantallas TV 85" y Mesas Deportivas
    { x: 276, y: 782 }, { x: 348, y: 782 }, { x: 420, y: 782 }, { x: 492, y: 782 }, { x: 564, y: 782 }, { x: 636, y: 782 },
    { x: 726, y: 792 }, { x: 808, y: 792 }, { x: 892, y: 792 }, { x: 974, y: 792 },
    { x: 1090, y: 790 }, { x: 1185, y: 790 }, { x: 1280, y: 790 },
    // Fila Media: Sillones Puff Lounge, Torneo Consolas y Espectadores Mesas
    { x: 295, y: 878 }, { x: 392, y: 878 }, { x: 490, y: 878 }, { x: 588, y: 878 },
    { x: 696, y: 878 }, { x: 788, y: 878 }, { x: 880, y: 878 }, { x: 972, y: 878 },
    { x: 1078, y: 878 }, { x: 1178, y: 878 }, { x: 1278, y: 878 },
    // Fila Sur: Zona Lounge / Futbolito / Ping-Pong / Barra Gamer
    { x: 330, y: 968 }, { x: 450, y: 968 }, { x: 570, y: 968 }, { x: 690, y: 968 },
    { x: 810, y: 968 }, { x: 930, y: 968 }, { x: 1060, y: 968 }, { x: 1200, y: 968 }
];

const SILLAS_SALA_JUNTAS = [
    { x: 688, y: 340 }, { x: 744, y: 334 }, { x: 800, y: 330 }, { x: 856, y: 334 }, { x: 912, y: 340 },
    { x: 688, y: 452 }, { x: 744, y: 458 }, { x: 800, y: 462 }, { x: 856, y: 458 }, { x: 912, y: 452 }
];

let seleccionadoKey = null;

const CHARACTER_PROFILES = {
    'PATRON_ALAN':                  { skin: 0xf5cba7, hair: 0x1c1917, suit: 0x1e1b4b, shirt: 0xffffff, tie: 0xf59e0b, pants: 0x0f172a, hairStyle: 'pompadour', beard: true,  crown: true,  glasses: false, headset: false },
    'PATRON_MAGDALENO':             { skin: 0xe8c4a8, hair: 0x3f2a1d, suit: 0x0f766e, shirt: 0xecfdf5, tie: 0x134e4a, pants: 0x1c1917, hairStyle: 'classic',   beard: false, crown: false, glasses: true,  headset: false },
    'agente-estratega-ia':          { skin: 0xfad7b8, hair: 0x334155, suit: 0xf59e0b, shirt: 0xfffbeb, tie: 0x78350f, pants: 0x1e293b, hairStyle: 'parted',    beard: false, crown: false, glasses: true,  headset: false },
    'agente-geoconecta':            { skin: 0xedbb99, hair: 0x451a03, suit: 0x10b981, shirt: 0xecfdf5, tie: 0x064e3b, pants: 0x1e293b, hairStyle: 'spiky',     beard: false, crown: false, glasses: false, headset: true  },
    'agente-geoconecta-front':      { skin: 0xfde2c8, hair: 0x27272a, suit: 0x34d399, shirt: 0xf0fdf4, tie: null,     pants: 0x0f172a, hairStyle: 'stylish',   beard: false, crown: false, glasses: false, headset: true  },
    'agente-conectanegocios':       { skin: 0xf5cba7, hair: 0x0f172a, suit: 0x2563eb, shirt: 0xeff6ff, tie: 0x1e3a8a, pants: 0x1f2937, hairStyle: 'parted',    beard: true,  crown: false, glasses: true,  headset: false },
    'agente-conectanegocios-front': { skin: 0xf3c6a5, hair: 0x3f2a1d, suit: 0x6366f1, shirt: 0xeef2ff, tie: null,     pants: 0x1e1b4b, hairStyle: 'stylish',   beard: false, crown: false, glasses: false, headset: true  },
    'agente-conectalanding':        { skin: 0xfde2c8, hair: 0x9a3412, suit: 0xec4899, shirt: 0xfdf2f8, tie: null,     pants: 0x312e81, hairStyle: 'stylish',   beard: false, crown: false, glasses: true,  headset: false },
    'agente-miradorlanding':        { skin: 0xf5cba7, hair: 0x451a03, suit: 0xf27a1a, shirt: 0xfff7ed, tie: null,     pants: 0x1e293b, hairStyle: 'stylish',   beard: false, crown: false, glasses: true,  headset: false },
    'agente-aguasmirador':          { skin: 0xe8c4a8, hair: 0x1c1917, suit: 0xea580c, shirt: 0xfff7ed, tie: 0x7c2d12, pants: 0x0f172a, hairStyle: 'parted',    beard: true,  crown: false, glasses: false, headset: false },
    'agente-santiagoia':            { skin: 0xf3c6a5, hair: 0x27272a, suit: 0x7c3aed, shirt: 0xf5f3ff, tie: 0x4c1d95, pants: 0x1e1b4b, hairStyle: 'classic',   beard: false, crown: false, glasses: false, headset: false },
    'agente-santiagoia-front':      { skin: 0xfde2c8, hair: 0x1e293b, suit: 0xf472b6, shirt: 0xfdf2f8, tie: null,     pants: 0x1e1b4b, hairStyle: 'stylish',   beard: false, crown: false, glasses: false, headset: true  },
    'agente-oficinaia':             { skin: 0xf5cba7, hair: 0x0f172a, suit: 0x06b6d4, shirt: 0xecfeff, tie: 0x155e75, pants: 0x0f172a, hairStyle: 'parted',    beard: false, crown: false, glasses: true,  headset: true  },
    'agente-qa-e2e':                { skin: 0xebbc9a, hair: 0x18181b, suit: 0xef4444, shirt: 0xfef2f2, tie: null,     pants: 0x111827, hairStyle: 'spiky',     beard: false, crown: false, glasses: false, headset: true  },
    'agente-conectacontrol':        { skin: 0xf2c9a6, hair: 0x0f172a, suit: 0x0ea5e9, shirt: 0xf0f9ff, tie: 0x0369a1, pants: 0x1e293b, hairStyle: 'parted',    beard: false, crown: false, glasses: true,  headset: false },
    'agente-plantilla':             { skin: 0xefc09f, hair: 0x292524, suit: 0x14b8a6, shirt: 0xf0fdfa, tie: 0x0f766e, pants: 0x1f2937, hairStyle: 'stylish',   beard: false, crown: false, glasses: false, headset: false },
    'agente-incubadora':            { skin: 0xf5cba7, hair: 0x0f172a, suit: 0x0284c7, shirt: 0xf0f9ff, tie: 0x0369a1, pants: 0x0f172a, hairStyle: 'parted',    beard: false, crown: false, glasses: true,  headset: false },
    'agente-frontend-maui':         { skin: 0xfde2c8, hair: 0x451a03, suit: 0xdb2777, shirt: 0xfdf2f8, tie: null,     pants: 0x1e1b4b, hairStyle: 'stylish',   beard: false, crown: false, glasses: false, headset: true  }
};

// =========================================================================
// POOL DE GEOMETRÍAS Y MATERIALES COMPARTIDOS EN GPU (CERO DUPLICACIÓN)
// =========================================================================
const GEO = {
    pelvis:      new THREE.BoxGeometry(0.52, 0.22, 0.32),
    belt:        new THREE.BoxGeometry(0.54, 0.07, 0.34),
    buckle:      new THREE.BoxGeometry(0.12, 0.08, 0.04),
    chest:       new THREE.BoxGeometry(0.58, 0.62, 0.34),
    shirtFront:  new THREE.BoxGeometry(0.24, 0.56, 0.04),
    tie:         new THREE.BoxGeometry(0.08, 0.42, 0.03),
    neck:        new THREE.CylinderGeometry(0.11, 0.12, 0.18, 8),
    cranium:     new THREE.SphereGeometry(0.3, 14, 12),
    ear:         new THREE.SphereGeometry(0.065, 6, 6),
    nose:        new THREE.ConeGeometry(0.045, 0.11, 6),
    sclera:      new THREE.SphereGeometry(0.055, 8, 8),
    pupil:       new THREE.SphereGeometry(0.032, 6, 6),
    brow:        new THREE.BoxGeometry(0.1, 0.025, 0.03),
    smile:       new THREE.TorusGeometry(0.065, 0.014, 6, 10, Math.PI),
    beard:       new THREE.SphereGeometry(0.285, 12, 10, 0, Math.PI * 2, Math.PI * 0.52, Math.PI * 0.45),
    hairBack:    new THREE.SphereGeometry(0.312, 12, 10, 0, Math.PI * 2, 0, Math.PI * 0.58),
    quiff:       new THREE.BoxGeometry(0.42, 0.14, 0.26),
    spike:       new THREE.ConeGeometry(0.09, 0.22, 6),
    crown:       new THREE.CylinderGeometry(0.2, 0.17, 0.13, 10),
    glassFrame:  new THREE.BoxGeometry(0.13, 0.085, 0.025),
    glassBridge: new THREE.BoxGeometry(0.08, 0.02, 0.025),
    hsBand:      new THREE.TorusGeometry(0.32, 0.032, 6, 12, Math.PI),
    hsCup:       new THREE.CylinderGeometry(0.09, 0.09, 0.06, 8),
    upperArm:    new THREE.CapsuleGeometry(0.082, 0.24, 4, 8),
    foreArm:     new THREE.CapsuleGeometry(0.072, 0.22, 4, 8),
    hand:        new THREE.SphereGeometry(0.08, 8, 8),
    gamepad:     new THREE.BoxGeometry(0.24, 0.06, 0.14),
    thigh:       new THREE.CapsuleGeometry(0.098, 0.26, 4, 8),
    shin:        new THREE.CapsuleGeometry(0.085, 0.26, 4, 8),
    shoe:        new THREE.BoxGeometry(0.19, 0.1, 0.32),
    sole:        new THREE.BoxGeometry(0.2, 0.035, 0.33),
    agentHitbox: new THREE.BoxGeometry(0.95, 2.35, 0.85),
    monBezel:    new THREE.BoxGeometry(0.98, 0.62, 0.05),
    monLcd:      new THREE.PlaneGeometry(0.90, 0.54),
    monStand:    new THREE.BoxGeometry(0.1, 0.32, 0.08),
    keyboard:    new THREE.BoxGeometry(0.66, 0.03, 0.24),
    mug:         new THREE.CylinderGeometry(0.08, 0.07, 0.18, 8),
    dock:        new THREE.BoxGeometry(0.24, 0.08, 0.20),
    phoneBezel:  new THREE.BoxGeometry(0.22, 0.44, 0.03),
    phoneScreen: new THREE.PlaneGeometry(0.18, 0.38),
    chairSeat:   new THREE.BoxGeometry(0.80, 0.11, 0.78),
    chairBack:   new THREE.BoxGeometry(0.76, 0.86, 0.11),
    chairBackHi: new THREE.BoxGeometry(0.78, 1.15, 0.11),
    chairPole:   new THREE.CylinderGeometry(0.055, 0.055, 0.5, 6),
    chairCross:  new THREE.BoxGeometry(0.86, 0.05, 0.1),
    folderTray:  new THREE.BoxGeometry(1.26, 0.06, 0.82),
    folderBase:  new THREE.BoxGeometry(0.86, 0.065, 0.58),
    folderItem:  new THREE.BoxGeometry(0.76, 0.065, 0.52)
};

const MAT_CACHE = new Map();
function getStdMat(colorHex, roughness = 0.45, metalness = 0.0, emissiveHex = 0x000000, emissiveInt = 0.0) {
    const key = `${colorHex}|${roughness}|${metalness}|${emissiveHex}|${emissiveInt}`;
    let m = MAT_CACHE.get(key);
    if (!m) {
        m = new THREE.MeshStandardMaterial({
            color: colorHex,
            roughness,
            metalness,
            emissive: emissiveHex,
            emissiveIntensity: emissiveInt
        });
        MAT_CACHE.set(key, m);
    }
    return m;
}
const INVISIBLE_HIT_MAT = new THREE.MeshBasicMaterial({ transparent: true, opacity: 0, depthWrite: false });
const SCREEN_TEX_CACHE = new Map();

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
    const isFront = str.endsWith('-front') || str.includes('landing');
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

let hitTargets = []; // Colisionadores planos ultraligeros para Raycaster O(1)
let walkableFloorMesh = null;
let foundationMesh = null;
let grassIslandMesh = null;
let wallWestMesh = null;
let wallEastMesh = null;
let dynamicDeptGroup = null;
let dynamicSignature = '';
let dynamicZoneMap = {};
let maxBossZ = 21.5;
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
let flyGoalTarget = new THREE.Vector3(0, 0.3, 0);
let flyGoalCamPos = new THREE.Vector3(14, 72, 58);

let pointerDownPos = { x: 0, y: 0 };
const pressedKeys = new Set();

function makeWoodTexture(baseHex, grainHex, repX = 6, repY = 4) {
    const c = document.createElement('canvas');
    c.width = 128; c.height = 128;
    const g = c.getContext('2d');
    g.fillStyle = baseHex;
    g.fillRect(0, 0, 128, 128);
    g.fillStyle = grainHex;
    for (let y = 0; y < 128; y += 16) {
        g.fillRect(0, y, 128, 1.5);
        for (let x = (y % 32); x < 128; x += 40) {
            g.fillRect(x, y, 1.5, 16);
        }
    }
    const tex = new THREE.CanvasTexture(c);
    tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
    tex.repeat.set(repX, repY);
    tex.colorSpace = THREE.SRGBColorSpace;
    return tex;
}

function makePatternTexture(c1, c2, divisions = 4, glowLine = null, repX = 6, repY = 4) {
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
    tex.repeat.set(repX, repY);
    tex.colorSpace = THREE.SRGBColorSpace;
    return tex;
}

function getScreenMaterial(accentHex, isGame = false) {
    const key = `${accentHex}_${isGame ? 1 : 0}`;
    if (SCREEN_TEX_CACHE.has(key)) return SCREEN_TEX_CACHE.get(key);

    const c = document.createElement('canvas');
    c.width = 128; c.height = 80;
    const g = c.getContext('2d');
    if (isGame) {
        const grad = g.createLinearGradient(0, 0, 0, 80);
        grad.addColorStop(0, '#3b0764');
        grad.addColorStop(0.55, '#db2777');
        grad.addColorStop(1, '#1e1b4b');
        g.fillStyle = grad;
        g.fillRect(0, 0, 128, 80);
        g.fillStyle = '#fde047'; g.fillRect(12, 10, 44, 7);
        g.fillStyle = '#22c55e'; g.fillRect(72, 10, 44, 7);
        g.fillStyle = '#38bdf8'; g.fillRect(30, 34, 20, 30);
        g.fillStyle = '#f97316'; g.fillRect(78, 32, 20, 32);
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
    const mat = new THREE.MeshStandardMaterial({
        map: tex,
        emissive: accentHex,
        emissiveIntensity: isGame ? 0.5 : 0.26,
        roughness: 0.25
    });
    SCREEN_TEX_CACHE.set(key, mat);
    return mat;
}

function registerHitBox(parent, w, h, d, x, y, z, userData) {
    const hb = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), INVISIBLE_HIT_MAT);
    hb.position.set(x, y, z);
    hb.userData = userData;
    parent.add(hb);
    hitTargets.push(hb);
    return hb;
}

function init(containerId, netRef, initialSnapshot) {
    dispose();
    container = document.getElementById(containerId);
    if (!container) return;
    dotNetRef = netRef;

    const width = container.clientWidth || 1180;
    const height = container.clientHeight || 680;

    scene = new THREE.Scene();
    scene.background = new THREE.Color(dayBrightMode ? 0x8ecae6 : 0x0f172a);
    scene.fog = new THREE.FogExp2(dayBrightMode ? 0x8ecae6 : 0x0f172a, 0.0032);

    camera = new THREE.PerspectiveCamera(28, width / height, 1.5, 260);
    camera.position.set(14, 72, 58);

    // PixelRatio capado a 1.5 para duplicar FPS en pantallas Retina/2K/4K manteniendo nitidez total
    renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance', stencil: false });
    renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 1.5));
    renderer.setSize(width, height);
    renderer.shadowMap.enabled = true;
    renderer.shadowMap.type = THREE.PCFShadowMap;
    renderer.toneMapping = THREE.ACESFilmicToneMapping;
    renderer.toneMappingExposure = 1.15;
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
    controls.dampingFactor = 0.085;
    controls.screenSpacePanning = false;
    controls.panSpeed = 1.35;
    controls.rotateSpeed = 0.75;
    controls.zoomSpeed = 1.25;
    controls.minDistance = 6.5;
    controls.maxDistance = 175;
    controls.maxPolarAngle = Math.PI / 2.16;
    controls.minPolarAngle = 0.24;
    controls.target.set(0, 0.3, 0);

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
    buildMegaCampusWorld();
    bossMag = spawnPatron('PATRON_MAGDALENO', 'Magdaleno', to3DX(292), to3DZ(74), '#0F766E');
    bossAlan = spawnPatron('PATRON_ALAN', 'Alan', to3DX(1308), to3DZ(74), '#B45309');
    bossRig = bossAlan;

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
    ambientHemi = new THREE.HemisphereLight(0xfffbeb, 0x38bdf8, dayBrightMode ? 1.30 : 0.72);
    ambientHemi.position.set(0, 45, 0);
    scene.add(ambientHemi);

    sunLight = new THREE.DirectionalLight(0xfff7ed, dayBrightMode ? 1.82 : 1.05);
    sunLight.position.set(26, 48, 24);
    sunLight.castShadow = true;
    sunLight.shadow.mapSize.set(1536, 1536);
    sunLight.shadow.camera.near = 6;
    sunLight.shadow.camera.far = 135;
    sunLight.shadow.camera.left = -38;
    sunLight.shadow.camera.right = 38;
    sunLight.shadow.camera.top = 28;
    sunLight.shadow.camera.bottom = -28;
    sunLight.shadow.bias = -0.0004;
    sunLight.shadow.normalBias = 0.025;
    scene.add(sunLight);

    const bounceLight = new THREE.DirectionalLight(0xfde68a, 0.45);
    bounceLight.position.set(-28, 20, -20);
    scene.add(bounceLight);
}

function buildMegaCampusWorld() {
    hitTargets = [];
    bossDesks = [];
    sqlLedMeshes = [];
    arcadeScreenMats = [];
    holoBlueprints = [];
    dynamicSignature = '';
    dynamicZoneMap = {};

    // 1. Gran Parque Exterior Verde (Mega Isla 84m de radio)
    grassIslandMesh = new THREE.Mesh(
        new THREE.CylinderGeometry(82, 85, 0.9, 36),
        getStdMat(dayBrightMode ? 0x4ade80 : 0x14532d, 0.86)
    );
    grassIslandMesh.position.set(0, -1.15, 0);
    grassIslandMesh.receiveShadow = true;
    scene.add(grassIslandMesh);

    // Arboleda perimetral amplia
    [
        [-38, -20], [-39, -4], [-38, 12], [-36, 22],
        [38, -20],  [39, -4],  [38, 12],  [36, 22],
        [-20, -26], [0, -27],  [20, -26],
        [-22, 26],  [22, 26]
    ].forEach(([tx, tz], i) => buildStylizedTree(tx, tz, 1.0 + (i % 3) * 0.22));

    // Losa arquitectónica principal del Mega Campus (69.6 x 46.6 unidades 3D)
    foundationMesh = new THREE.Mesh(
        new THREE.BoxGeometry(69.6, 0.9, 46.6),
        getStdMat(0xf8fafc, 0.45)
    );
    foundationMesh.position.set(0, -0.54, 0);
    foundationMesh.receiveShadow = true;
    scene.add(foundationMesh);

    // Piso general caminable sin Z-fighting
    walkableFloorMesh = new THREE.Mesh(
        new THREE.BoxGeometry(68.4, 0.14, 45.4),
        new THREE.MeshStandardMaterial({ map: makeWoodTexture('#f1e4d1', '#e2ccb0', 10, 7), roughness: 0.52 })
    );
    walkableFloorMesh.position.set(0, -0.088, 0);
    walkableFloorMesh.receiveShadow = true;
    scene.add(walkableFloorMesh);

    const floorMats = {
        wood_sunny:  new THREE.MeshStandardMaterial({ map: makeWoodTexture('#eab676', '#d29450', 6, 4), roughness: 0.45 }),
        wood_vip:    new THREE.MeshStandardMaterial({ map: makeWoodTexture('#9a5828', '#743e18', 5, 3), roughness: 0.36 }),
        ala_azul:    getStdMat(0x1e3a8a, 0.78),
        ala_morado:  getStdMat(0x4c1d95, 0.78),
        sala_clara:  getStdMat(0xe0f2fe, 0.52),
        arcade_neon: new THREE.MeshStandardMaterial({ map: makePatternTexture('#3b0764', '#1e1b4b', 4, '#f472b6', 10, 4), roughness: 0.34 }),
        tech_cyber:  new THREE.MeshStandardMaterial({ map: makePatternTexture('#0f172a', '#164e63', 4, '#22d3ee', 5, 3), roughness: 0.38 })
    };

    const extWallMat = getStdMat(0xf8fafc, 0.45);
    const winGlassMat = getStdMat(0xbae6fd, 0.12, 0.0, 0x38bdf8, 0.40);
    const frameMat = getStdMat(0x334155, 0.35, 0.4);
    // Mampara translúcida rápida (MeshStandardMaterial en vez de Physical para 2x velocidad de sombreado)
    const glassPartMat = new THREE.MeshStandardMaterial({
        color: 0xe0f2fe,
        transparent: true,
        opacity: 0.32,
        roughness: 0.12,
        depthWrite: false
    });

    // Muros perimetrales Norte, Oeste y Este con ventanales panorámicos
    const wallNorth = new THREE.Mesh(new THREE.BoxGeometry(68.8, 3.6, 0.36), extWallMat);
    wallNorth.position.set(0, 1.8, -22.75);
    wallNorth.castShadow = true; wallNorth.receiveShadow = true;
    scene.add(wallNorth);

    wallWestMesh = new THREE.Mesh(new THREE.BoxGeometry(0.36, 3.6, 45.8), extWallMat);
    wallWestMesh.position.set(-34.25, 1.8, 0);
    wallWestMesh.castShadow = true; wallWestMesh.receiveShadow = true;
    scene.add(wallWestMesh);

    wallEastMesh = new THREE.Mesh(new THREE.BoxGeometry(0.36, 3.6, 45.8), extWallMat);
    wallEastMesh.position.set(34.25, 1.8, 0);
    wallEastMesh.castShadow = true; wallEastMesh.receiveShadow = true;
    scene.add(wallEastMesh);

    [-25, -15, 0, 15, 25].forEach(wx => addWindowPanel(wx, 1.95, -22.52, 6.4, 2.0, 0, winGlassMat, frameMat));
    [-14, -3, 8, 17].forEach(wz => {
        addWindowPanel(-34.02, 1.95, wz, 5.4, 2.0, Math.PI / 2, winGlassMat, frameMat);
        addWindowPanel(34.02, 1.95, wz, 5.4, 2.0, Math.PI / 2, winGlassMat, frameMat);
    });

    // Construcción de Zonas Principales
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

        const trim = new THREE.Mesh(
            new THREE.BoxGeometry(w3 + 0.05, 0.028, d3 + 0.05),
            getStdMat(z.accent, 0.38, 0.0, z.accent, 0.16)
        );
        trim.position.set(cx, 0.014, cz);
        roomGroup.add(trim);

        const rFloor = new THREE.Mesh(new THREE.BoxGeometry(w3, floorH, d3), floorMats[z.floor] || floorMats.wood_sunny);
        rFloor.position.set(cx, floorH / 2, cz);
        rFloor.receiveShadow = true;
        roomGroup.add(rFloor);

        // Hitbox de piso para selección instantánea de zona
        registerHitBox(roomGroup, w3, 0.25, d3, cx, 0.12, cz, { type: 'ZONE', zoneId: z.id });

        const wallH = 2.05;
        if (isExec) {
            encloseBossRoom(roomGroup, cx, cz, w3, d3, floorH, z.accent, z.id === 'OFICINA_MAG' ? 0x134e4a : 0x78350f, glassPartMat);
        } else if (!isWing) {
            // Puerta central norte abierta en Sala de Videojuegos, Sala Común y SQL
            const doorSpan = z.id === 'SALA_VIDEOJUEGOS' ? 7.5 : 3.8;
            const sideW = Math.max(0.8, (w3 - doorSpan) / 2);
            addGlassPartition(roomGroup, cx - (doorSpan / 2 + sideW / 2), floorH + wallH / 2, cz - d3 / 2, sideW, wallH, 0.08, glassPartMat, z.accent);
            addGlassPartition(roomGroup, cx + (doorSpan / 2 + sideW / 2), floorH + wallH / 2, cz - d3 / 2, sideW, wallH, 0.08, glassPartMat, z.accent);
            addGlassPartition(roomGroup, cx - w3 / 2, floorH + wallH / 2, cz, 0.08, wallH, d3 * 0.88, glassPartMat, z.accent);
            addGlassPartition(roomGroup, cx + w3 / 2, floorH + wallH / 2, cz, 0.08, wallH, d3 * 0.88, glassPartMat, z.accent);
            if (z.id === 'SALA_VIDEOJUEGOS') {
                addGlassPartition(roomGroup, cx, floorH + wallH / 2, cz + d3 / 2, w3, wallH, 0.08, glassPartMat, z.accent);
            }
        }

        if (z.rotulo !== false && z.title) {
            const roomTagEl = document.createElement('div');
            roomTagEl.className = 'ofia-room-tag';
            roomTagEl.style.borderColor = '#' + z.accent.toString(16).padStart(6, '0');
            roomTagEl.textContent = z.title;
            const roomLabel = new CSS2DObject(roomTagEl);
            const alto = isExec ? 3.0 : (isWing ? 2.0 : 2.15);
            const signZ = isWing ? (cz - d3 / 2 + 0.55) : (cz - d3 / 2 + 0.42);
            roomLabel.position.set(cx, alto, signZ);
            roomGroup.add(roomLabel);
        }

        scene.add(roomGroup);
    });

    buildBossOfficeSuite(ZONES_DEF.find(z => z.id === 'OFICINA_MAG'), 0x0f766e, 0x14b8a6);
    buildBossOfficeSuite(ZONES_DEF.find(z => z.id === 'OFICINA_ALAN'), 0xb45309, 0xf59e0b);
    buildIncubadoraHub();

    // 24 Estaciones Departamentales Espaciadas (12 Ala Magdaleno + 12 Ala Alan: Back + Front MAUI + Landings)
    const wingMagGroup = scene.children.find(o => o.userData?.zoneId === 'ALA_MAG');
    const wingAlanGroup = scene.children.find(o => o.userData?.zoneId === 'ALA_ALAN');

    [
        // Ala Magdaleno (Oeste)
        { x2d: 116, y2d: 318, accent: 0x10b981, mobile: false, parent: wingMagGroup },
        { x2d: 292, y2d: 318, accent: 0x34d399, mobile: true,  parent: wingMagGroup },
        { x2d: 468, y2d: 318, accent: 0x0ea5e9, mobile: false, parent: wingMagGroup },
        { x2d: 116, y2d: 432, accent: 0x3b82f6, mobile: false, parent: wingMagGroup },
        { x2d: 292, y2d: 432, accent: 0x8b5cf6, mobile: true,  parent: wingMagGroup },
        { x2d: 468, y2d: 432, accent: 0xec4899, mobile: false, parent: wingMagGroup },
        { x2d: 116, y2d: 546, accent: 0x7c3aed, mobile: false, parent: wingMagGroup },
        { x2d: 292, y2d: 546, accent: 0xf472b6, mobile: true,  parent: wingMagGroup },
        { x2d: 468, y2d: 546, accent: 0xf27a1a, mobile: false, parent: wingMagGroup },
        { x2d: 116, y2d: 646, accent: 0xef4444, mobile: false, parent: wingMagGroup },
        { x2d: 292, y2d: 646, accent: 0x14b8a6, mobile: false, parent: wingMagGroup },
        { x2d: 468, y2d: 646, accent: 0xf59e0b, mobile: false, parent: wingMagGroup },

        // Ala Alan (Este)
        { x2d: 1132, y2d: 318, accent: 0x10b981, mobile: false, parent: wingAlanGroup },
        { x2d: 1308, y2d: 318, accent: 0x34d399, mobile: true,  parent: wingAlanGroup },
        { x2d: 1484, y2d: 318, accent: 0xf27a1a, mobile: false, parent: wingAlanGroup },
        { x2d: 1132, y2d: 432, accent: 0x3b82f6, mobile: false, parent: wingAlanGroup },
        { x2d: 1308, y2d: 432, accent: 0x8b5cf6, mobile: true,  parent: wingAlanGroup },
        { x2d: 1484, y2d: 432, accent: 0xec4899, mobile: false, parent: wingAlanGroup },
        { x2d: 1132, y2d: 546, accent: 0x7c3aed, mobile: false, parent: wingAlanGroup },
        { x2d: 1308, y2d: 546, accent: 0xf472b6, mobile: true,  parent: wingAlanGroup },
        { x2d: 1484, y2d: 546, accent: 0x06b6d4, mobile: false, parent: wingAlanGroup },
        { x2d: 1132, y2d: 646, accent: 0xef4444, mobile: false, parent: wingAlanGroup },
        { x2d: 1308, y2d: 646, accent: 0xea580c, mobile: false, parent: wingAlanGroup },
        { x2d: 1484, y2d: 646, accent: 0xf59e0b, mobile: false, parent: wingAlanGroup }
    ].forEach(ws => buildModernWorkstation(to3DX(ws.x2d), to3DZ(ws.y2d), ws.accent, ws.parent, ws.mobile, 3.15));

    buildWarRoom(to3DX(800), to3DZ(396));
    buildSqlServerRoom(to3DX(800), to3DZ(622));
    buildMegaArcadeGameRoom(to3DX(800), to3DZ(868));

    dynamicDeptGroup = new THREE.Group();
    scene.add(dynamicDeptGroup);

    [
        [-32.5, -20.5], [-32.5, 5.5], [-26.5, 19.5],
        [-9.8, -20.5],  [9.8, -20.5],
        [32.5, -20.5],  [32.5, 5.5],  [26.5, 19.5]
    ].forEach(([px, pz]) => buildPottedPlant(px, pz));
}

function buildStylizedTree(x, z, scale) {
    const g = new THREE.Group();
    const trunk = new THREE.Mesh(
        new THREE.CylinderGeometry(0.28 * scale, 0.42 * scale, 1.8 * scale, 8),
        getStdMat(0x78350f, 0.82)
    );
    trunk.position.y = 0.2;
    trunk.castShadow = true;
    g.add(trunk);

    const colors = [0x22c55e, 0x16a34a, 0x4ade80];
    [[0, 1.6, 0, 1.25], [-0.55, 1.3, 0.35, 0.9], [0.55, 1.35, -0.3, 0.95]].forEach(([lx, ly, lz, r], idx) => {
        const crown = new THREE.Mesh(
            new THREE.SphereGeometry(r * scale, 10, 8),
            getStdMat(colors[idx], 0.68)
        );
        crown.position.set(lx * scale, ly * scale, lz * scale);
        crown.castShadow = idx === 0;
        g.add(crown);
    });
    g.position.set(x, -0.6, z);
    scene.add(g);
}

function addWindowPanel(x, y, z, w, h, rotY, glassMat, frameMat) {
    const g = new THREE.Group();
    g.add(new THREE.Mesh(new THREE.BoxGeometry(w, h, 0.08), glassMat));
    const topB = new THREE.Mesh(new THREE.BoxGeometry(w + 0.12, 0.09, 0.14), frameMat);
    topB.position.y = h / 2;
    const botB = topB.clone();
    botB.position.y = -h / 2;
    g.add(topB, botB);
    g.position.set(x, y, z);
    g.rotation.y = rotY;
    scene.add(g);
}

function addGlassPartition(parent, x, y, z, w, h, d, glassMat, accentHex) {
    const glass = new THREE.Mesh(new THREE.BoxGeometry(w, h, d), glassMat);
    glass.position.set(x, y, z);
    parent.add(glass);

    const topRail = new THREE.Mesh(
        new THREE.BoxGeometry(w + 0.04, 0.07, d + 0.04),
        getStdMat(accentHex || 0x334155, 0.35)
    );
    topRail.position.set(x, y + h / 2, z);
    parent.add(topRail);
}

/**
 * MEGA ARENA GAMER & LOUNGE RECREATIVO (1160 x 324 -> ~48.7m x 13.6m en 3D):
 * - Ala Oeste: 6 Máquinas Arcade Retro-Neón bien separadas
 * - Centro: 2 Islas eSports con Pantallas Curvas de 85" + 6 Sillones Puff Gamer
 * - Ala Este: Mesa Air-Hockey Neón + Futbolito Profesional + Mesa Ping-Pong + Barra Gamer/Café
 */
function buildMegaArcadeGameRoom(cx, cz) {
    const g = new THREE.Group();
    const cabinetColors = [0xec4899, 0x06b6d4, 0x84cc16, 0xf59e0b, 0x8b5cf6, 0xf43f5e];
    const cabBodyGeo = new THREE.BoxGeometry(1.12, 2.05, 0.90);
    const cabTrimGeo = new THREE.BoxGeometry(1.16, 2.10, 0.12);
    const cabScrGeo  = new THREE.PlaneGeometry(0.88, 0.62);
    const cabDeckGeo = new THREE.BoxGeometry(1.02, 0.12, 0.44);
    const cabBodyMat = getStdMat(0x1e1b4b, 0.36);
    const darkMat    = getStdMat(0x0f172a, 0.4);

    // 1. Batería de 6 Máquinas Arcade en el sector Oeste de la Arena Gamer
    cabinetColors.forEach((col, idx) => {
        const ax = to3DX(276 + idx * 72);
        const az = cz - 4.8;
        const cab = new THREE.Group();

        const body = new THREE.Mesh(cabBodyGeo, cabBodyMat);
        body.position.y = 1.02;
        body.castShadow = true;
        cab.add(body);

        const trim = new THREE.Mesh(cabTrimGeo, getStdMat(col, 0.3, 0.0, col, 0.65));
        trim.position.set(0, 1.05, 0.38);
        cab.add(trim);

        const scrMat = getScreenMaterial(col, true).clone();
        arcadeScreenMats.push(scrMat);
        const scr = new THREE.Mesh(cabScrGeo, scrMat);
        scr.position.set(0, 1.40, 0.47);
        scr.rotation.x = -0.18;
        cab.add(scr);

        const deck = new THREE.Mesh(cabDeckGeo, darkMat);
        deck.position.set(0, 0.96, 0.54);
        cab.add(deck);

        cab.position.set(ax, 0, az);
        g.add(cab);
    });

    // 2. Sector Central: 2 Islas de Consolas con TVs Gigantes 85" + 6 Sillones Puff
    [
        { x2d: 766, tvCol: 0xd946ef, puffs: [[726, 825, 0xfacc15], [766, 845, 0x38bdf8], [806, 825, 0xf472b6]] },
        { x2d: 932, tvCol: 0x06b6d4, puffs: [[892, 825, 0x4ade80], [932, 845, 0xf97316], [972, 825, 0xa855f7]] }
    ].forEach(lounge => {
        const lx = to3DX(lounge.x2d);
        const lz = cz - 4.9;

        const tvStand = new THREE.Mesh(new THREE.BoxGeometry(3.2, 0.48, 0.68), darkMat);
        tvStand.position.set(lx, 0.24, lz);
        tvStand.castShadow = true;
        g.add(tvStand);

        const bigTv = new THREE.Mesh(new THREE.BoxGeometry(3.05, 1.55, 0.09), getScreenMaterial(lounge.tvCol, true));
        bigTv.position.set(lx, 1.42, lz - 0.06);
        g.add(bigTv);

        const rug = new THREE.Mesh(new THREE.BoxGeometry(5.8, 0.02, 4.6), getStdMat(lounge.tvCol, 0.85, 0, lounge.tvCol, 0.14));
        rug.position.set(lx, 0.05, cz - 1.4);
        g.add(rug);

        const puffGeo = new THREE.SphereGeometry(0.58, 12, 10);
        lounge.puffs.forEach(([px2d, py2d, pcol]) => {
            const puff = new THREE.Mesh(puffGeo, getStdMat(pcol, 0.58));
            puff.scale.set(1.15, 0.66, 1.15);
            puff.position.set(to3DX(px2d), 0.36, to3DZ(py2d));
            puff.castShadow = true;
            g.add(puff);
        });
    });

    // 3. Sector Este: Mesa Air-Hockey Neón + Futbolito + Mesa Ping-Pong + Barra Café Gamer
    const tables = [
        { x2d: 1110, y2d: 775, topCol: 0x38bdf8, emi: 0x0284c7 }, // Air-Hockey
        { x2d: 1255, y2d: 775, topCol: 0x22c55e, emi: 0x15803d }, // Futbolito
        { x2d: 1185, y2d: 925, topCol: 0x2563eb, emi: 0x1d4ed8 }  // Ping-Pong
    ];
    tables.forEach(t => {
        const tx = to3DX(t.x2d);
        const tz = to3DZ(t.y2d);
        const top = new THREE.Mesh(new THREE.BoxGeometry(3.1, 0.16, 1.65), getStdMat(t.topCol, 0.32, 0, t.emi, 0.30));
        top.position.set(tx, 0.88, tz);
        top.castShadow = true;
        g.add(top);

        const base = new THREE.Mesh(new THREE.BoxGeometry(2.5, 0.82, 1.2), getStdMat(0x1e293b, 0.5));
        base.position.set(tx, 0.41, tz);
        g.add(base);
    });

    // Barra Snack / Café Gamer al fondo suroeste de la Arena
    const barX = to3DX(440);
    const barZ = to3DZ(990);
    const barCounter = new THREE.Mesh(new THREE.BoxGeometry(6.8, 1.12, 0.95), getStdMat(0x312e81, 0.38, 0.1, 0xd946ef, 0.18));
    barCounter.position.set(barX, 0.56, barZ);
    barCounter.castShadow = true;
    g.add(barCounter);

    scene.add(g);
}

function encloseBossRoom(parent, cx, cz, w3, d3, baseY, accent, wallColor, glassMat) {
    const h = 2.62;
    const t = 0.16;
    const mat = getStdMat(wallColor, 0.62);
    const accentMat = getStdMat(accent, 0.35, 0.0, accent, 0.24);
    const add = (w, hh, d, x, y, z, material) => {
        const mesh = new THREE.Mesh(new THREE.BoxGeometry(w, hh, d), material || mat);
        mesh.position.set(x, baseY + y, z);
        if (material !== glassMat) mesh.castShadow = true;
        mesh.receiveShadow = true;
        parent.add(mesh);
    };

    const northZ = cz - d3 / 2 + t / 2;
    const southZ = cz + d3 / 2 - t / 2;
    const westX  = cx - w3 / 2 + t / 2;
    const eastX  = cx + w3 / 2 - t / 2;

    add(w3, h, t, cx, h / 2, northZ);
    add(t, h, d3 - t * 2, westX, h / 2, cz);
    add(t, h, d3 - t * 2, eastX, h / 2, cz);

    const door = 4.6;
    const innerSpan = w3 - t * 2;
    const side = Math.max(0.5, (innerSpan - door) / 2);
    const lowH = 0.72;
    const glassH = 1.20;
    const leftCenterX = cx - (door / 2 + side / 2);
    const rightCenterX = cx + (door / 2 + side / 2);

    add(side, lowH, t, leftCenterX, lowH / 2, southZ);
    add(side, lowH, t, rightCenterX, lowH / 2, southZ);
    add(side - 0.06, glassH, 0.06, leftCenterX, lowH + glassH / 2, southZ, glassMat);
    add(side - 0.06, glassH, 0.06, rightCenterX, lowH + glassH / 2, southZ, glassMat);
    add(0.15, 2.0, 0.20, cx - door / 2, 1.0, southZ, accentMat);
    add(0.15, 2.0, 0.20, cx + door / 2, 1.0, southZ, accentMat);
    add(w3, 0.12, t + 0.02, cx, h - 0.06, northZ, accentMat);
}

function buildBossOfficeSuite(zone, rugColor, screenColor) {
    const cx = to3DX(zone.x + zone.w / 2);
    const cz = to3DZ(zone.y + zone.h / 2);
    const w3 = zone.w * SCALE;
    const d3 = zone.h * SCALE;
    const oficinaId = zone.id === 'OFICINA_ALAN' ? 1 : 2;
    const g = new THREE.Group();

    const rug = new THREE.Mesh(new THREE.BoxGeometry(w3 - 2.2, 0.016, d3 - 1.8), getStdMat(rugColor, 0.85));
    rug.position.set(cx, 0.058, cz + 0.12);
    rug.receiveShadow = true;
    g.add(rug);

    const walnut = getStdMat(0x451a03, 0.34);
    const metal = getStdMat(screenColor, 0.22, 0.70);
    const deskZ = cz - 0.45;
    const desk = new THREE.Mesh(new THREE.BoxGeometry(6.2, 0.16, 1.95), walnut);
    desk.position.set(cx, 1.05, deskZ);
    desk.castShadow = true; desk.receiveShadow = true;
    g.add(desk);

    const front = new THREE.Mesh(new THREE.BoxGeometry(6.0, 0.92, 0.12), walnut);
    front.position.set(cx, 0.53, deskZ + 0.88);
    g.add(front);
    const crest = new THREE.Mesh(new THREE.BoxGeometry(6.05, 0.08, 0.14), metal);
    crest.position.set(cx, 0.95, deskZ + 0.92);
    g.add(crest);

    registerHitBox(g, 7.4, 2.4, 3.6, cx + 0.2, 1.2, deskZ + 0.15, { type: 'BOSS_DESK', oficinaId, zoneId: zone.id });

    const screen = new THREE.Mesh(new THREE.BoxGeometry(2.25, 0.75, 0.06), getScreenMaterial(screenColor, false));
    screen.position.set(cx - 1.35, 1.54, deskZ + 0.35);
    screen.rotation.y = Math.PI;
    g.add(screen);

    buildOfficeChair(g, cx - 0.35, deskZ - 1.2, screenColor, true);
    buildOfficeChair(g, cx - 1.6, deskZ + 1.65, 0xe2e8f0, false);
    buildOfficeChair(g, cx + 0.2, deskZ + 1.65, 0xe2e8f0, false);

    const folders = new THREE.Group();
    folders.position.set(cx + 1.75, 1.18, deskZ + 0.15);
    g.add(folders);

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
    badge.position.set(cx + 1.75, 1.74, deskZ + 0.15);
    g.add(badge);

    scene.add(g);
    bossDesks.push({ zoneId: zone.id, oficinaId, folders, baseY: 1.18, badge: badgeBtn, count: 0, sig: '' });
    renderDeskFolderStack(bossDesks[bossDesks.length - 1], { porAprobar: 0, enPruebas: 0, conAtencion: 0, enCurso: 0, total: 0 });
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

function buildModernWorkstation(cx, cz, accentHex, parent = null, withMobileProp = false, deskWidth = 3.2) {
    const g = new THREE.Group();
    const whiteMat = getStdMat(0xffffff, 0.32);
    const legMat = getStdMat(0x64748b, 0.32, 0.55);
    const darkMat = getStdMat(0x0f172a, 0.4);
    const screenMat = getScreenMaterial(accentHex, false);

    const deskZ = cz - 0.88;
    const top = new THREE.Mesh(new THREE.BoxGeometry(deskWidth, 0.11, 1.36), whiteMat);
    top.position.set(cx, 0.98, deskZ);
    top.castShadow = true; top.receiveShadow = true;
    g.add(top);

    const legOffset = Math.max(0.95, deskWidth / 2 - 0.18);
    const legGeo = new THREE.BoxGeometry(0.1, 0.96, 1.2);
    [-legOffset, legOffset].forEach(dx => {
        const leg = new THREE.Mesh(legGeo, legMat);
        leg.position.set(cx + dx, 0.48, deskZ);
        g.add(leg);
    });

    [-0.54, 0.48].forEach((mx, idx) => {
        const monGroup = new THREE.Group();
        const bezel = new THREE.Mesh(GEO.monBezel, darkMat);
        const lcd = new THREE.Mesh(GEO.monLcd, screenMat);
        lcd.position.z = 0.03;
        const stand = new THREE.Mesh(GEO.monStand, legMat);
        stand.position.set(0, -0.35, -0.03);
        monGroup.add(bezel, lcd, stand);
        monGroup.position.set(cx + mx, 1.45, deskZ - 0.24);
        monGroup.rotation.y = idx === 0 ? 0.18 : -0.18;
        g.add(monGroup);
    });

    const kb = new THREE.Mesh(GEO.keyboard, darkMat);
    kb.position.set(cx - 0.04, 1.05, deskZ + 0.28);
    g.add(kb);

    if (withMobileProp) {
        const dock = new THREE.Mesh(GEO.dock, legMat);
        dock.position.set(cx + Math.min(1.08, deskWidth / 2 - 0.30), 1.06, deskZ + 0.18);
        g.add(dock);

        const phoneBezel = new THREE.Mesh(GEO.phoneBezel, darkMat);
        phoneBezel.position.set(dock.position.x, 1.28, dock.position.z - 0.02);
        phoneBezel.rotation.set(-0.22, -0.28, 0);
        g.add(phoneBezel);

        const phoneScreen = new THREE.Mesh(GEO.phoneScreen, getStdMat(0xf472b6, 0.2, 0, 0xec4899, 0.55));
        phoneScreen.position.set(dock.position.x - 0.006, 1.28, dock.position.z + 0.002);
        phoneScreen.rotation.copy(phoneBezel.rotation);
        g.add(phoneScreen);
    } else {
        const mug = new THREE.Mesh(GEO.mug, getStdMat(accentHex, 0.28));
        mug.position.set(cx + Math.min(1.10, deskWidth / 2 - 0.30), 1.13, deskZ + 0.24);
        g.add(mug);
    }

    buildOfficeChair(g, cx, cz, accentHex, false);
    (parent || scene).add(g);
    return g;
}

function buildIncubadoraHub() {
    const g = new THREE.Group();

    buildModernWorkstation(to3DX(688), to3DZ(148), 0x0ea5e9, g, false, 3.25);
    buildModernWorkstation(to3DX(912), to3DZ(148), 0xec4899, g, true, 3.25);

    const hx = to3DX(800);
    const hz = to3DZ(72);
    const ped = new THREE.Mesh(new THREE.CylinderGeometry(0.62, 0.78, 0.94, 16), getStdMat(0x0f172a, 0.28, 0.65));
    ped.position.set(hx, 0.47, hz);
    ped.castShadow = true;
    g.add(ped);

    const ring = new THREE.Mesh(new THREE.TorusGeometry(0.64, 0.045, 8, 24), getStdMat(0x38bdf8, 0.2, 0, 0x0ea5e9, 0.85));
    ring.rotation.x = Math.PI / 2;
    ring.position.set(hx, 0.96, hz);
    g.add(ring);

    const holoCube = new THREE.Mesh(
        new THREE.BoxGeometry(0.64, 0.64, 0.64),
        new THREE.MeshStandardMaterial({ color: 0x38bdf8, emissive: 0x0ea5e9, emissiveIntensity: 0.75, wireframe: true })
    );
    holoCube.position.set(hx, 1.52, hz);
    g.add(holoCube);
    holoBlueprints.push(holoCube);

    registerHitBox(g, 3.2, 2.4, 3.2, hx, 1.2, hz, { type: 'INCUBADORA_HUB', zoneId: 'ZONA_INCUBADORA' });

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
    badge.position.set(hx, 2.18, hz);
    g.add(badge);

    scene.add(g);
}

function rebuildDynamicDepartments(deptos) {
    if (!scene || !dynamicDeptGroup) return;
    const list = Array.isArray(deptos) ? deptos : [];
    const sig = list.map(d =>
        `${d.vchCodigoZona || d.VchCodigoZona}:${d.iRoomX ?? d.IRoomX}:${d.iRoomY ?? d.IRoomY}:${d.iRoomW ?? d.IRoomW}:${d.iRoomH ?? d.IRoomH}:${d.bIncluyeFrontendMaui ?? d.BIncluyeFrontendMaui}`
    ).join('|');
    if (sig === dynamicSignature) return;
    dynamicSignature = sig;

    // Limpiar hitboxes dinámicos previos
    hitTargets = hitTargets.filter(h => !h.userData?.isDynamicDept);
    while (dynamicDeptGroup.children.length > 0) {
        dynamicDeptGroup.remove(dynamicDeptGroup.children[0]);
    }
    dynamicZoneMap = {};

    let maxBottom2D = BASE_BOTTOM_2D;
    list.forEach(d => {
        const ry = d.iRoomY ?? d.IRoomY ?? 1056;
        const rh = d.iRoomH ?? d.IRoomH ?? 188;
        if (ry + rh > maxBottom2D) maxBottom2D = ry + rh;
    });

    const extra2D = maxBottom2D > BASE_BOTTOM_2D ? (maxBottom2D - BASE_BOTTOM_2D + 36) : 0;
    const extraZ3D = extra2D * SCALE;

    if (foundationMesh) {
        foundationMesh.scale.z = (46.6 + extraZ3D) / 46.6;
        foundationMesh.position.z = extraZ3D / 2;
    }
    if (walkableFloorMesh) {
        walkableFloorMesh.scale.z = (45.4 + extraZ3D) / 45.4;
        walkableFloorMesh.position.z = extraZ3D / 2;
    }
    if (wallWestMesh) {
        wallWestMesh.scale.z = (45.8 + extraZ3D) / 45.8;
        wallWestMesh.position.z = extraZ3D / 2;
    }
    if (wallEastMesh) {
        wallEastMesh.scale.z = (45.8 + extraZ3D) / 45.8;
        wallEastMesh.position.z = extraZ3D / 2;
    }
    if (grassIslandMesh) {
        grassIslandMesh.scale.set(1 + extraZ3D * 0.01, 1, 1 + extraZ3D * 0.02);
        grassIslandMesh.position.z = extraZ3D * 0.45;
    }
    maxBossZ = 21.5 + extraZ3D;
    if (sunLight) {
        sunLight.shadow.camera.bottom = -28 - extraZ3D;
        sunLight.shadow.camera.updateProjectionMatrix();
    }

    const glassPartMat = new THREE.MeshStandardMaterial({
        color: 0xe0f2fe,
        transparent: true,
        opacity: 0.32,
        roughness: 0.12,
        depthWrite: false
    });

    list.forEach(d => {
        const zoneId = d.vchCodigoZona || d.VchCodigoZona || 'DEPTO_NUEVO';
        const rx = d.iRoomX ?? d.IRoomX ?? 1040;
        const ry = d.iRoomY ?? d.IRoomY ?? 1056;
        const rw = d.iRoomW ?? d.IRoomW ?? 536;
        const rh = d.iRoomH ?? d.IRoomH ?? 188;
        const sede = d.iIdOficinaSede ?? d.IIdOficinaSede ?? 1;
        const dual = !!(d.bIncluyeFrontendMaui ?? d.BIncluyeFrontendMaui);
        const colorStr = d.vchColorHex || d.VchColorHex || '#0EA5E9';
        const accentHex = parseHexColor(colorStr, 0x0ea5e9);
        const title = d.nvchNombreDepartamento || d.NvchNombreDepartamento || zoneId;

        const deskBX = d.iDeskBackX ?? d.IDeskBackX ?? (rx + 128);
        const deskBY = d.iDeskBackY ?? d.IDeskBackY ?? (ry + 104);
        const deskFX = d.iDeskFrontX ?? d.IDeskFrontX ?? (rx + rw - 128);
        const deskFY = d.iDeskFrontY ?? d.IDeskFrontY ?? (ry + 104);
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

        const trim = new THREE.Mesh(new THREE.BoxGeometry(w3 + 0.04, 0.028, d3 + 0.04), getStdMat(accentHex, 0.35, 0, accentHex, 0.22));
        trim.position.set(cx, 0.014, cz);
        roomGroup.add(trim);

        const rFloor = new THREE.Mesh(
            new THREE.BoxGeometry(w3, floorH, d3),
            new THREE.MeshStandardMaterial({ map: makePatternTexture('#0f172a', '#1e293b', 4, '#' + accentHex.toString(16).padStart(6, '0'), 4, 3), roughness: 0.45 })
        );
        rFloor.position.set(cx, floorH / 2, cz);
        rFloor.receiveShadow = true;
        roomGroup.add(rFloor);

        registerHitBox(roomGroup, w3, 0.25, d3, cx, 0.12, cz, { type: 'ZONE', zoneId, deptOffice: sede, isDynamicDept: true });

        const wallH = 2.0;
        const doorW = 3.6;
        const sideW = Math.max(0.5, (w3 - doorW) / 2);
        addGlassPartition(roomGroup, cx - (doorW / 2 + sideW / 2), floorH + wallH / 2, cz - d3 / 2, sideW, wallH, 0.08, glassPartMat, accentHex);
        addGlassPartition(roomGroup, cx + (doorW / 2 + sideW / 2), floorH + wallH / 2, cz - d3 / 2, sideW, wallH, 0.08, glassPartMat, accentHex);
        addGlassPartition(roomGroup, cx, floorH + wallH / 2, cz + d3 / 2, w3, wallH, 0.08, glassPartMat, accentHex);
        addGlassPartition(roomGroup, cx - w3 / 2, floorH + wallH / 2, cz, 0.08, wallH, d3, glassPartMat, accentHex);
        addGlassPartition(roomGroup, cx + w3 / 2, floorH + wallH / 2, cz, 0.08, wallH, d3, glassPartMat, accentHex);

        const roomTagEl = document.createElement('div');
        roomTagEl.className = 'ofia-room-tag';
        roomTagEl.style.borderColor = '#' + accentHex.toString(16).padStart(6, '0');
        roomTagEl.textContent = title;
        const roomLabel = new CSS2DObject(roomTagEl);
        roomLabel.position.set(cx, 2.25, cz - d3 / 2 + 0.38);
        roomGroup.add(roomLabel);

        buildModernWorkstation(to3DX(deskBX), to3DZ(deskBY), accentHex, roomGroup, false, 3.3);
        if (dual) {
            buildModernWorkstation(to3DX(deskFX), to3DZ(deskFY), 0xec4899, roomGroup, true, 3.3);
        }

        dynamicDeptGroup.add(roomGroup);
    });
}

function buildOfficeChair(parent, x, z, colorHex, facingSouth = false) {
    const chair = new THREE.Group();
    const cushionMat = getStdMat(colorHex, 0.46);
    const frameMat = getStdMat(0x1e293b, 0.4, 0.5);

    const seat = new THREE.Mesh(GEO.chairSeat, cushionMat);
    seat.position.y = 0.58;

    const backrest = new THREE.Mesh(facingSouth ? GEO.chairBackHi : GEO.chairBack, cushionMat);
    backrest.position.set(0, facingSouth ? 1.18 : 1.05, facingSouth ? -0.36 : 0.36);

    const pole = new THREE.Mesh(GEO.chairPole, frameMat);
    pole.position.y = 0.3;

    const baseCross1 = new THREE.Mesh(GEO.chairCross, frameMat);
    baseCross1.position.y = 0.08;
    const baseCross2 = new THREE.Mesh(GEO.chairCross, frameMat);
    baseCross2.position.y = 0.08;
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
    const sig = `${m.porAprobar}|${m.enPruebas}|${m.conAtencion}|${m.enCurso}|${m.total}`;
    if (desk.sig === sig) return; // Cero recreación de mallas si los contadores no cambiaron
    desk.sig = sig;

    while (desk.folders.children.length > 0) desk.folders.remove(desk.folders.children[0]);

    const tray = new THREE.Mesh(GEO.folderTray, getStdMat(0x334155, 0.35, 0.55));
    tray.position.y = -0.04;
    desk.folders.add(tray);

    const baseColor = desk.zoneId === 'OFICINA_MAG' ? 0x14b8a6 : 0xf59e0b;
    const baseFolder = new THREE.Mesh(GEO.folderBase, getStdMat(baseColor, 0.32, 0, baseColor, 0.25));
    baseFolder.position.set(0, 0.025, 0);
    baseFolder.rotation.y = 0.04;
    desk.folders.add(baseFolder);

    const stackColors = [];
    for (let i = 0; i < Math.min(3, m.enPruebas || 0); i++) stackColors.push({ col: 0x34d399, emi: 0x10b981 });
    for (let i = 0; i < Math.min(4, m.porAprobar); i++) stackColors.push({ col: 0xfbbf24, emi: 0xf59e0b });
    for (let i = 0; i < Math.min(3, m.conAtencion); i++) stackColors.push({ col: 0xf87171, emi: 0xef4444 });
    for (let i = 0; i < Math.min(3, m.enCurso); i++) stackColors.push({ col: 0x38bdf8, emi: 0x0284c7 });
    if (stackColors.length === 0 && m.total > 0) {
        for (let i = 0; i < Math.min(3, m.total); i++) stackColors.push({ col: 0x34d399, emi: 0x059669 });
    }

    stackColors.slice(0, 7).forEach((item, idx) => {
        const f = new THREE.Mesh(GEO.folderItem, getStdMat(item.col, 0.28, 0, item.emi, 0.40));
        f.position.set(0, 0.095 + idx * 0.078, 0);
        f.rotation.y = idx % 2 === 0 ? -0.07 : 0.08;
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
        renderDeskFolderStack(desk, metricasCarpetasOficina(snapshot, desk.oficinaId));
    });
}

function buildWarRoom(cx, cz) {
    const g = new THREE.Group();
    const tableTop = new THREE.Mesh(new THREE.CylinderGeometry(2.6, 2.6, 0.14, 24), getStdMat(0xffffff, 0.25));
    tableTop.scale.set(1.95, 1, 0.85);
    tableTop.position.set(cx, 0.96, cz);
    tableTop.castShadow = true; tableTop.receiveShadow = true;
    g.add(tableTop);

    const pedestal = new THREE.Mesh(new THREE.CylinderGeometry(0.55, 0.78, 0.92, 12), getStdMat(0x0284c7, 0.35, 0.5));
    pedestal.position.set(cx, 0.46, cz);
    g.add(pedestal);

    SILLAS_SALA_JUNTAS.forEach((s, idx) => {
        buildOfficeChair(g, to3DX(s.x), to3DZ(s.y), 0x0284c7, idx < 5);
    });

    const board = new THREE.Mesh(new THREE.BoxGeometry(5.8, 1.55, 0.08), getScreenMaterial(0x38bdf8, false));
    board.position.set(cx, 1.62, cz - 5.2);
    g.add(board);

    scene.add(g);
}

function buildSqlServerRoom(cx, cz) {
    const rackMat = getStdMat(0x0f172a, 0.35, 0.65);
    const rackGeo = new THREE.BoxGeometry(1.18, 2.35, 0.98);
    const ledGeo = new THREE.BoxGeometry(0.82, 0.08, 0.04);

    for (let i = 0; i < 4; i++) {
        const rx = cx - 4.8 + i * 3.2;
        const rack = new THREE.Mesh(rackGeo, rackMat);
        rack.position.set(rx, 1.18, cz - 0.35);
        rack.castShadow = true;
        scene.add(rack);

        for (let row = 0; row < 3; row++) {
            const ledMat = new THREE.MeshStandardMaterial({ color: 0x22d3ee, emissive: 0x06b6d4, emissiveIntensity: 0.9 });
            const led = new THREE.Mesh(ledGeo, ledMat);
            led.position.set(rx, 0.72 + row * 0.52, cz + 0.16);
            scene.add(led);
            sqlLedMeshes.push({ mat: ledMat, phase: i * 2 + row });
        }
    }
}

function buildPottedPlant(x, z) {
    const g = new THREE.Group();
    const pot = new THREE.Mesh(new THREE.CylinderGeometry(0.44, 0.34, 0.6, 10), getStdMat(0xfef3c7, 0.4));
    pot.position.y = 0.3;
    pot.castShadow = true;
    g.add(pot);

    const leafMat = getStdMat(0x22c55e, 0.45);
    const leafGeo = new THREE.SphereGeometry(0.38, 8, 8);
    for (let i = 0; i < 5; i++) {
        const leaf = new THREE.Mesh(leafGeo, leafMat);
        const ang = (i / 5) * Math.PI * 2;
        leaf.scale.set(1.15, 0.68, 0.85);
        leaf.position.set(Math.cos(ang) * 0.28, 0.8 + (i % 2) * 0.20, Math.sin(ang) * 0.28);
        g.add(leaf);
    }
    g.position.set(x, 0, z);
    scene.add(g);
}

/**
 * MODELO HUMANO 3D ARTICULADO CON GEOMETRÍAS Y MATERIALES COMPARTIDOS EN GPU
 */
function createRealisticHuman3D({ code, name, thought, badgeColor, isBoss = false, startX = 0, startZ = 0 }) {
    const p = resolveCharacterProfile(code, badgeColor);

    const root = new THREE.Group();
    root.userData = { type: isBoss ? 'BOSS' : 'AGENT', code };

    const bodyPivot = new THREE.Group();
    root.add(bodyPivot);

    const skinMat  = getStdMat(p.skin, 0.48);
    const suitMat  = getStdMat(p.suit, 0.42);
    const shirtMat = getStdMat(p.shirt, 0.35);
    const pantsMat = getStdMat(p.pants, 0.60);
    const hairMat  = getStdMat(p.hair, 0.65);
    const darkMat  = getStdMat(0x0f172a, 0.30);
    const whiteMat = getStdMat(0xffffff, 0.20);

    const pelvis = new THREE.Mesh(GEO.pelvis, pantsMat);
    pelvis.position.y = 0.78;
    bodyPivot.add(pelvis);

    const belt = new THREE.Mesh(GEO.belt, darkMat);
    belt.position.y = 0.89;
    bodyPivot.add(belt);

    const buckle = new THREE.Mesh(GEO.buckle, getStdMat(0xfbbf24, 0.2, 0.8));
    buckle.position.set(0, 0.89, 0.17);
    bodyPivot.add(buckle);

    const chest = new THREE.Mesh(GEO.chest, suitMat);
    chest.position.y = 1.22;
    chest.castShadow = true; // Sombra unificada del torso (máximo realismo a una fracción del costo GPU)
    bodyPivot.add(chest);

    const shirtFront = new THREE.Mesh(GEO.shirtFront, shirtMat);
    shirtFront.position.set(0, 1.23, 0.165);
    bodyPivot.add(shirtFront);

    if (p.tie) {
        const tieMesh = new THREE.Mesh(GEO.tie, getStdMat(p.tie, 0.35));
        tieMesh.position.set(0, 1.21, 0.19);
        bodyPivot.add(tieMesh);
    }

    const neck = new THREE.Mesh(GEO.neck, skinMat);
    neck.position.y = 1.58;
    bodyPivot.add(neck);

    const headGroup = new THREE.Group();
    headGroup.position.set(0, 1.86, 0);

    const cranium = new THREE.Mesh(GEO.cranium, skinMat);
    cranium.scale.set(0.96, 1.06, 0.95);
    cranium.castShadow = true;
    headGroup.add(cranium);

    [-0.28, 0.28].forEach(ex => {
        const ear = new THREE.Mesh(GEO.ear, skinMat);
        ear.scale.set(0.5, 1.0, 0.7);
        ear.position.set(ex, -0.01, 0);
        headGroup.add(ear);
    });

    const nose = new THREE.Mesh(GEO.nose, skinMat);
    nose.rotation.x = Math.PI / 2;
    nose.position.set(0, -0.01, 0.3);
    headGroup.add(nose);

    [-0.1, 0.1].forEach(ox => {
        const sclera = new THREE.Mesh(GEO.sclera, whiteMat);
        sclera.scale.set(1, 1.1, 0.5);
        sclera.position.set(ox, 0.05, 0.255);
        headGroup.add(sclera);

        const pupil = new THREE.Mesh(GEO.pupil, darkMat);
        pupil.position.set(ox, 0.05, 0.282);
        headGroup.add(pupil);

        const brow = new THREE.Mesh(GEO.brow, hairMat);
        brow.position.set(ox, 0.13, 0.275);
        headGroup.add(brow);
    });

    const smile = new THREE.Mesh(GEO.smile, getStdMat(0x7f1d1d, 0.5));
    smile.rotation.z = Math.PI;
    smile.position.set(0, -0.08, 0.268);
    headGroup.add(smile);

    if (p.beard) {
        const beard = new THREE.Mesh(GEO.beard, hairMat);
        beard.scale.set(0.95, 0.92, 0.98);
        beard.position.set(0, -0.03, 0.03);
        headGroup.add(beard);
    }

    const hairBack = new THREE.Mesh(GEO.hairBack, hairMat);
    hairBack.position.y = 0.03;
    hairBack.rotation.x = -0.22;
    headGroup.add(hairBack);

    if (p.hairStyle === 'pompadour' || p.hairStyle === 'stylish') {
        const quiff = new THREE.Mesh(GEO.quiff, hairMat);
        quiff.position.set(0, 0.29, 0.12);
        quiff.rotation.x = -0.2;
        headGroup.add(quiff);
    } else if (p.hairStyle === 'spiky') {
        [-0.12, 0, 0.12].forEach(sx => {
            const spike = new THREE.Mesh(GEO.spike, hairMat);
            spike.position.set(sx, 0.34, 0.05);
            spike.rotation.z = -sx * 1.2;
            headGroup.add(spike);
        });
    }

    if (p.crown) {
        const crownRing = new THREE.Mesh(GEO.crown, getStdMat(0xfbbf24, 0.15, 0.85, 0xf59e0b, 0.4));
        crownRing.position.set(0, 0.41, 0.02);
        headGroup.add(crownRing);
    }

    if (p.glasses) {
        const rimMat = getStdMat(0x0f172a, 0.2, 0.7);
        [-0.1, 0.1].forEach(gx => {
            const frame = new THREE.Mesh(GEO.glassFrame, rimMat);
            frame.position.set(gx, 0.05, 0.295);
            headGroup.add(frame);
        });
        const bridge = new THREE.Mesh(GEO.glassBridge, rimMat);
        bridge.position.set(0, 0.06, 0.295);
        headGroup.add(bridge);
    }

    if (p.headset) {
        const hsMat = getStdMat(0x22d3ee, 0.3, 0, 0x06b6d4, 0.35);
        const band = new THREE.Mesh(GEO.hsBand, hsMat);
        band.position.y = 0.03;
        headGroup.add(band);
        [-0.31, 0.31].forEach(cx => {
            const cup = new THREE.Mesh(GEO.hsCup, hsMat);
            cup.rotation.z = Math.PI / 2;
            cup.position.set(cx, 0.01, 0);
            headGroup.add(cup);
        });
    }

    bodyPivot.add(headGroup);

    let rightHandController = null;
    const buildArticulatedArm = (side) => {
        const shoulderPivot = new THREE.Group();
        shoulderPivot.position.set(side * 0.36, 1.46, 0);

        const upperArm = new THREE.Mesh(GEO.upperArm, suitMat);
        upperArm.position.y = -0.15;
        shoulderPivot.add(upperArm);

        const elbowPivot = new THREE.Group();
        elbowPivot.position.set(0, -0.31, 0);
        shoulderPivot.add(elbowPivot);

        const foreArm = new THREE.Mesh(GEO.foreArm, suitMat);
        foreArm.position.y = -0.14;
        elbowPivot.add(foreArm);

        const hand = new THREE.Mesh(GEO.hand, skinMat);
        hand.position.y = -0.3;
        elbowPivot.add(hand);

        if (side === 1) {
            rightHandController = new THREE.Mesh(GEO.gamepad, getStdMat(0xf43f5e, 0.3, 0, 0xe11d48, 0.3));
            rightHandController.position.set(-0.08, -0.32, 0.08);
            rightHandController.visible = false;
            elbowPivot.add(rightHandController);
        }

        bodyPivot.add(shoulderPivot);
        return { shoulderPivot, elbowPivot };
    };

    const leftArm = buildArticulatedArm(-1);
    const rightArm = buildArticulatedArm(1);

    const buildArticulatedLeg = (side) => {
        const hipPivot = new THREE.Group();
        hipPivot.position.set(side * 0.15, 0.72, 0);

        const thigh = new THREE.Mesh(GEO.thigh, pantsMat);
        thigh.position.y = -0.17;
        hipPivot.add(thigh);

        const kneePivot = new THREE.Group();
        kneePivot.position.set(0, -0.35, 0);
        hipPivot.add(kneePivot);

        const shin = new THREE.Mesh(GEO.shin, pantsMat);
        shin.position.y = -0.16;
        kneePivot.add(shin);

        const shoe = new THREE.Mesh(GEO.shoe, darkMat);
        shoe.position.set(0, -0.33, 0.06);
        kneePivot.add(shoe);

        const sole = new THREE.Mesh(GEO.sole, whiteMat);
        sole.position.set(0, -0.37, 0.06);
        kneePivot.add(sole);

        bodyPivot.add(hipPivot);
        return { hipPivot, kneePivot };
    };

    const leftLeg = buildArticulatedLeg(-1);
    const rightLeg = buildArticulatedLeg(1);

    // Hitbox único por personaje (evita raycasting sobre 35 sub-mallas)
    const hitProxy = new THREE.Mesh(GEO.agentHitbox, INVISIBLE_HIT_MAT);
    hitProxy.position.set(0, 1.15, 0);
    hitProxy.userData = { type: isBoss ? 'BOSS' : 'AGENT', code, ownerRoot: root };
    root.add(hitProxy);
    hitTargets.push(hitProxy);

    const labelWrap = document.createElement('div');
    labelWrap.className = 'ofia-agent-label';
    labelWrap.innerHTML = `
        <div class="ofia-thought-bubble" style="display:none"></div>
        <div class="ofia-name-badge ${isBoss ? 'ofia-boss-badge' : ''}" style="border-color:${badgeColor}">
            <span class="ofia-dot" style="background:${badgeColor}"></span>
            <span class="ofia-name-txt"></span>
        </div>
    `;
    const thoughtEl = labelWrap.querySelector('.ofia-thought-bubble');
    const nameEl = labelWrap.querySelector('.ofia-name-txt');
    nameEl.textContent = name;

    const cssLabel = new CSS2DObject(labelWrap);
    cssLabel.position.set(0, 2.52, 0);
    root.add(cssLabel);

    root.position.set(startX, 0, startZ);
    if (isBoss) root.scale.setScalar(1.08);

    scene.add(root);

    return {
        code,
        isBoss,
        root,
        hitProxy,
        bodyPivot,
        headGroup,
        leftArm,
        rightArm,
        leftLeg,
        rightLeg,
        gamepad: rightHandController,
        thoughtEl,
        nameEl,
        lastNameTxt: name,
        lastThoughtTxt: '',
        tx: startX,
        tz: startZ,
        zone: isBoss ? 'OFICINA_PATRON' : 'CUBICULO',
        anim: isBoss ? 'BOSS_SUPERVISE' : 'TYPING',
        phaseOffset: Math.random() * Math.PI * 2
    };
}

function setLabelTextIfChanged(rig, nameTxt, thoughtTxt) {
    if (nameTxt !== undefined && rig.lastNameTxt !== nameTxt) {
        rig.lastNameTxt = nameTxt;
        rig.nameEl.textContent = nameTxt;
    }
    if (thoughtTxt !== undefined && rig.lastThoughtTxt !== thoughtTxt) {
        rig.lastThoughtTxt = thoughtTxt;
        rig.thoughtEl.textContent = thoughtTxt;
        rig.thoughtEl.style.display = thoughtTxt ? 'block' : 'none';
    }
}

function updateState(snapshot) {
    if (!snapshot || !scene) return;
    rebuildDynamicDepartments(snapshot.departamentos || snapshot.Departamentos || []);
    updateBossFolders3D(snapshot);
    ofiaPausa = !!(snapshot.bEnPausa ?? snapshot.BEnPausa);
    const vistaCampo = snapshot.iIdOficinaVista ?? snapshot.IIdOficinaVista;
    const campus = !!(snapshot.bCampus ?? snapshot.BCampus) || vistaCampo === 0 || vistaCampo == null;
    const vista = vistaCampo > 0 ? vistaCampo : 1;
    const oficinas = snapshot.oficinas || snapshot.Oficinas || [];

    const aplicarVisibilidad = (root, visible) => {
        if (!root || root.userData?._visState === visible) return;
        root.userData._visState = visible;
        root.visible = visible;
        root.traverse(child => {
            child.visible = visible;
            if (child.element) child.element.style.display = visible ? '' : 'none';
        });
    };

    scene.children.forEach(obj => {
        const id = obj.userData && obj.userData.zoneId;
        if (id === 'OFICINA_MAG' || id === 'ALA_MAG') aplicarVisibilidad(obj, campus || vista === 2);
        if (id === 'OFICINA_ALAN' || id === 'ALA_ALAN') aplicarVisibilidad(obj, campus || vista === 1);
    });
    if (dynamicDeptGroup) {
        dynamicDeptGroup.children.forEach(obj => {
            const deptOff = obj.userData && obj.userData.deptOffice;
            if (deptOff === 1 || deptOff === 2) aplicarVisibilidad(obj, campus || vista === deptOff);
        });
    }

    const pintarPatron = (rig, oficina) => {
        if (!rig) return;
        const visible = !oficina ? (campus || vista === (rig === bossAlan ? 1 : 2)) : (campus || vista === oficina.iIdOficina);
        aplicarVisibilidad(rig.root, visible);
        if (!visible) return;
        setLabelTextIfChanged(rig, oficina ? oficina.nvchDueno : rig.lastNameTxt, walkBossMode ? rig.lastThoughtTxt : '');
    };
    const ofiMag = oficinas.find(o => (o.iIdOficina ?? o.IIdOficina) === 2);
    const ofiAlan = oficinas.find(o => (o.iIdOficina ?? o.IIdOficina) === 1);
    pintarPatron(bossMag, ofiMag || (campus || vista === 2 ? { iIdOficina: 2, nvchDueno: 'Magdaleno' } : null));
    pintarPatron(bossAlan, ofiAlan || (campus || vista === 1 ? { iIdOficina: 1, nvchDueno: 'Alan' } : null));
    bossRig = vista === 2 ? bossMag : bossAlan;

    const list = snapshot.agentes || snapshot.Agentes || [];
    const seen = new Set();
    let arcadeAssignCounter = 0;

    list.forEach((a) => {
        const code = a.vchCodigoAgente;
        const oficina = a.iIdOficina || 2;
        const key = `${oficina}:${code}`;
        seen.add(key);

        const homeDesk = ESCRITORIOS_AGENTE[key] || {
            x: (a.iCubiculoX && a.iCubiculoX > 50) ? a.iCubiculoX : (oficina === 1 ? 1308 : 292),
            y: (a.iCubiculoY && a.iCubiculoY > 50) ? a.iCubiculoY : 432
        };

        let rig = agentRigs[key];
        if (!rig) {
            rig = createRealisticHuman3D({
                code,
                name: a.nvchNombreMostrar || code,
                thought: '',
                badgeColor: a.vchColorAvatar || '#3B82F6',
                isBoss: false,
                startX: to3DX(homeDesk.x),
                startZ: to3DZ(homeDesk.y)
            });
            agentRigs[key] = rig;
        }
        rig.root.userData.code = key;
        rig.hitProxy.userData.code = key;
        rig.arcadeSlotIndex = arcadeAssignCounter++;
        rig.home = homeDesk;
        rig.detalle = a.nvchPensamientoActual || '';
        rig.proyecto = a.nvchProyectoObjetivo || '';

        prepararConducta(rig, a, snapshot, list);
        rig.zone = rig.viaje.zona;
        rig.anim = rig.viaje.anim || (rig.viaje.zona === 'SALA_VIDEOJUEGOS' ? 'PLAYING_GAMES' : 'WAITING_APPROVAL');

        const esHubIncubadora = (code === 'agente-incubadora' || code === 'agente-frontend-maui') && rig.zone === 'ZONA_INCUBADORA';
        const visibleAgente = esHubIncubadora
            ? (campus ? oficina === 1 : vista === oficina)
            : (campus || vista === oficina);
        aplicarVisibilidad(rig.root, visibleAgente);

        const nombreCorto = (a.nvchNombreMostrar || a.nvchRolCorto || code)
            .replace(/^(Ing\.|Esp\.|Arq\.)\s*/i, '')
            .trim();
        const badgeTxt = nombreCorto.length > 22 ? nombreCorto.slice(0, 20) + '…' : nombreCorto;
        setLabelTextIfChanged(rig, badgeTxt, undefined);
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
    if (!rig || rig.isBoss) return;
    const elegido = seleccionadoKey === rig.root.userData.code;
    const burbuja = stripEmojis(textoGlobo(rig));
    const finalTxt = elegido ? (stripEmojis(rig.detalle) || burbuja || '') : burbuja;
    setLabelTextIfChanged(rig, undefined, finalTxt);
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
    if (rig.viaje.zona === 'ZONA_INCUBADORA') return rig.viaje.nota || '';
    if (rig.viaje.zona === 'SALA_JUNTAS') return rig.viaje.nota || 'Planeando con Estratega IA';
    if (rig.viaje.zona === 'CUBICULO') return rig.viaje.nota || '';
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
    const slots = SLOTS_OFICINA_PATRON[destOfi] || SLOTS_OFICINA_PATRON[1];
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
    if (agent.vchCodigoAgente === 'agente-estratega-ia') {
        return agent.iIdOficina === 1 ? SILLAS_SALA_JUNTAS[4] : SILLAS_SALA_JUNTAS[0];
    }
    const enJunta = (list || []).filter(x => x.vchZonaActual === 'SALA_JUNTAS');
    const idx = Math.max(0, enJunta.findIndex(x => x.iIdAgente === agent.iIdAgente && x.iIdOficina === agent.iIdOficina));
    const opciones = [SILLAS_SALA_JUNTAS[1], SILLAS_SALA_JUNTAS[2], SILLAS_SALA_JUNTAS[3], SILLAS_SALA_JUNTAS[6], SILLAS_SALA_JUNTAS[7], SILLAS_SALA_JUNTAS[8]];
    return opciones[(idx + (agent.iIdAgente || 0)) % opciones.length];
}

function aquiEnPlano(rig) {
    if (!rig.root) return rig.home;
    return {
        x: Math.round(rig.root.position.x / SCALE + CENTER_X),
        y: Math.round(rig.root.position.z / SCALE + CENTER_Y)
    };
}

function rutaSuave(aqui, destino, waypoints = []) {
    const pts = [aqui, ...waypoints, destino];
    const limpios = [pts[0]];
    for (let i = 1; i < pts.length; i++) {
        const prev = limpios[limpios.length - 1];
        if (Math.hypot(pts[i].x - prev.x, pts[i].y - prev.y) > 10) limpios.push(pts[i]);
    }
    return limpios;
}

function prepararConducta(rig, agent, snapshot, list) {
    const oficina = agent.iIdOficina || (rig.home.x < CENTER_X ? 2 : 1);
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
        const puertaX = rig.home.x < CENTER_X ? 600 : 1000;
        id = 'sala:' + (propPlaneando ? (propPlaneando.iIdPropuesta ?? propPlaneando.IIdPropuesta) : `${oficina}:${agent.iIdAgente}`);
        zona = 'SALA_JUNTAS';
        anim = 'MEETING';
        puntos = rutaSuave(aqui, asiento, [{ x: puertaX, y: Math.min(510, Math.max(270, aqui.y)) }, SALA_CENTRO]);
        nota = codigo === 'agente-estratega-ia' ? 'Diseñando arquitectura' : 'Planeando con Estratega IA';
    } else if (propValidandoQa || esInspectorEnQa || agent.vchZonaActual === 'ZONA_QA') {
        const deskQa = ESCRITORIOS_AGENTE[`${oficina}:agente-qa-e2e`] || (oficina === 1 ? { x: 1132, y: 646 } : { x: 116, y: 646 });
        const destinoQa = codigo === 'agente-qa-e2e'
            ? { x: deskQa.x, y: deskQa.y }
            : { x: deskQa.x + 74, y: deskQa.y - 8 };
        id = 'qa:' + (propValidandoQa ? (propValidandoQa.iIdPropuesta ?? propValidandoQa.IIdPropuesta) : `${oficina}:qa`);
        zona = 'ZONA_QA';
        anim = codigo === 'agente-qa-e2e' ? 'TYPING' : 'QA_REVIEW';
        puntos = rutaSuave(aqui, destinoQa, [{ x: oficina === 2 ? 292 : 1308, y: Math.max(280, aqui.y) }]);
        nota = codigo === 'agente-qa-e2e' ? 'Ejecutando pruebas E2E' : 'Validando con Inspector QA';
    } else if (propTrabajando || (agent.vchZonaActual === 'CUBICULO' && (agent.vchEstadoAnimacion === 'BUILDING' || agent.vchEstadoAnimacion === 'FIXING'))) {
        const est = propTrabajando ? (propTrabajando.vchEstatus || propTrabajando.VchEstatus || '') : '';
        id = 'work:' + (propTrabajando ? `${propTrabajando.iIdPropuesta ?? propTrabajando.IIdPropuesta}:${est}` : `${oficina}:${agent.iIdAgente}`);
        zona = 'CUBICULO';
        anim = 'BUILDING';
        const pasilloX = oficina === 2 ? 292 : 1308;
        puntos = rutaSuave(aqui, rig.home, [{ x: pasilloX, y: rig.home.y }]);
        nota = est === 'CORRIGIENDO_ERRORES'
            ? 'Ajustando hallazgos de QA'
            : (est === 'APROBADO_EN_COLA' ? 'En cola de ejecución' : 'Programando en su worktree');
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
            ? [{ x: oficina === 2 ? 570 : 1030, y: SALA_CENTRO.y }, SALA_CENTRO, puertaExt, puertaInt]
            : (aqui.y < 220 && Math.abs(aqui.x - puertaInt.x) < 220 ? [puertaInt] : [puertaExt, puertaInt]);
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
        nota = '';
    } else if (String(agent.vchZonaActual || '').startsWith('DEPTO_') || agent.vchZonaActual === 'CUBICULO') {
        id = `depto:${oficina}:${codigo}:${rig.home.x}:${rig.home.y}`;
        zona = 'CUBICULO';
        anim = 'TYPING';
        puntos = rutaSuave(aqui, rig.home, []);
        nota = '';
    } else {
        const slot = slotArcade(rig, agent);
        const puertaX = oficina === 2 ? 620 : 980;
        id = `juegos:${slot.x}:${slot.y}`;
        zona = 'SALA_VIDEOJUEGOS';
        anim = 'PLAYING_GAMES';
        const wps = (aqui.x >= 220 && aqui.x <= 1380 && aqui.y >= 700)
            ? []
            : [{ x: puertaX, y: 695 }, { x: puertaX, y: 735 }];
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
        const paso = rig.viaje ? 18 : Math.min(6.4, dist * 2.5 + 2.0);
        const speed = paso * dt;
        rig.root.position.x += (dx / dist) * Math.min(dist, speed);
        rig.root.position.z += (dz / dist) * Math.min(dist, speed);

        const targetYaw = Math.atan2(dx, dz);
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, targetYaw, 0.22);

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
            if (!rig.viaje.pausaHasta) rig.viaje.pausaHasta = elapsed + 1.2;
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
            rig.root.rotation.y = lerpAngle(rig.root.rotation.y, 0, 0.12);
            rig.bodyPivot.position.y = -0.22;
            rig.leftLeg.hipPivot.rotation.x = -1.25; rig.leftLeg.kneePivot.rotation.x = 1.25;
            rig.rightLeg.hipPivot.rotation.x = -1.25; rig.rightLeg.kneePivot.rotation.x = 1.25;
            rig.leftArm.shoulderPivot.rotation.x = -0.65;
            rig.leftArm.elbowPivot.rotation.x = -0.75 + Math.sin(elapsed * 2.5) * 0.08;
            rig.rightArm.shoulderPivot.rotation.x = -0.65;
            rig.rightArm.elbowPivot.rotation.x = -0.75 - Math.sin(elapsed * 2.5) * 0.08;
            rig.headGroup.rotation.y = Math.sin(elapsed * 1.1) * 0.22;
        } else {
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
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, Math.PI, 0.15);
        const gBeat = elapsed * 13 + rig.phaseOffset;
        rig.bodyPivot.position.y = Math.abs(Math.sin(gBeat * 0.5)) * 0.055;
        rig.leftLeg.hipPivot.rotation.x = -0.12; rig.leftLeg.kneePivot.rotation.x = 0.22;
        rig.rightLeg.hipPivot.rotation.x = -0.12; rig.rightLeg.kneePivot.rotation.x = 0.22;
        rig.leftArm.shoulderPivot.rotation.x = -0.75 + Math.sin(gBeat) * 0.18;
        rig.leftArm.elbowPivot.rotation.x = -0.85;
        rig.rightArm.shoulderPivot.rotation.x = -0.75 - Math.sin(gBeat) * 0.18;
        rig.rightArm.elbowPivot.rotation.x = -0.85;
        rig.headGroup.rotation.z = Math.sin(gBeat * 0.5) * 0.07;
    } else if (rig.zone === 'CUBICULO' || rig.zone === 'ZONA_INCUBADORA' || rig.anim === 'TYPING' || rig.anim === 'BUILDING') {
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, Math.PI, 0.15);
        rig.bodyPivot.position.y = -0.22;
        rig.leftLeg.hipPivot.rotation.x = -1.28; rig.leftLeg.kneePivot.rotation.x = 1.28;
        rig.rightLeg.hipPivot.rotation.x = -1.28; rig.rightLeg.kneePivot.rotation.x = 1.28;

        const tCycle = elapsed * 15 + rig.phaseOffset;
        rig.leftArm.shoulderPivot.rotation.x = -0.68;
        rig.leftArm.elbowPivot.rotation.x = -0.82 + Math.sin(tCycle) * 0.15;
        rig.rightArm.shoulderPivot.rotation.x = -0.68;
        rig.rightArm.elbowPivot.rotation.x = -0.82 + Math.cos(tCycle) * 0.15;
        rig.headGroup.rotation.y = Math.sin(elapsed * 1.4 + rig.phaseOffset) * 0.14;
        rig.headGroup.rotation.z = 0;
    } else if (rig.zone === 'SALA_JUNTAS') {
        const tableZ = to3DZ(396);
        const yaw = rig.root.position.z < tableZ ? 0 : Math.PI;
        rig.root.rotation.y = lerpAngle(rig.root.rotation.y, yaw, 0.14);
        rig.bodyPivot.position.y = -0.22;
        rig.leftLeg.hipPivot.rotation.x = -1.25; rig.leftLeg.kneePivot.rotation.x = 1.25;
        rig.rightLeg.hipPivot.rotation.x = -1.25; rig.rightLeg.kneePivot.rotation.x = 1.25;
        rig.leftArm.shoulderPivot.rotation.x = -0.55 + Math.sin(elapsed * 3.2 + rig.phaseOffset) * 0.14;
        rig.leftArm.elbowPivot.rotation.x = -0.75;
        rig.rightArm.shoulderPivot.rotation.x = -0.55 + Math.cos(elapsed * 3.0 + rig.phaseOffset) * 0.14;
        rig.rightArm.elbowPivot.rotation.x = -0.75;
        rig.headGroup.rotation.y = Math.sin(elapsed * 1.6 + rig.phaseOffset) * 0.22;
        rig.headGroup.rotation.z = 0;
    } else {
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
            const step = 8.5 * dt;
            bossRig.tx = THREE.MathUtils.clamp(bossRig.root.position.x + moveVec.x * step * 2.2, -32.5, 32.5);
            bossRig.tz = THREE.MathUtils.clamp(bossRig.root.position.z + moveVec.z * step * 2.2, -21.0, maxBossZ);
            setLabelTextIfChanged(bossRig, undefined, 'Recorriendo el campus');
        } else {
            const camSpeed = 22.0 * dt;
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
    // Ahorro total de CPU/GPU cuando la pestaña del navegador no está visible
    if (document.hidden) return;

    const dt = Math.min(clock.getDelta(), 0.05);
    const elapsed = clock.elapsedTime;

    handleKeyboardNavigation(dt);

    for (let i = 0; i < sqlLedMeshes.length; i++) {
        const item = sqlLedMeshes[i];
        item.mat.emissiveIntensity = Math.sin(elapsed * 5.5 + item.phase) > -0.2 ? 1.1 : 0.18;
    }
    for (let i = 0; i < arcadeScreenMats.length; i++) {
        arcadeScreenMats[i].emissiveIntensity = 0.44 + Math.sin(elapsed * 7 + i * 1.8) * 0.20;
    }
    for (let i = 0; i < holoBlueprints.length; i++) {
        const cube = holoBlueprints[i];
        cube.rotation.y = elapsed * 0.85;
        cube.rotation.x = Math.sin(elapsed * 1.4) * 0.25;
        cube.position.y = 1.52 + Math.sin(elapsed * 2.4) * 0.06;
    }
    for (let i = 0; i < bossDesks.length; i++) {
        const desk = bossDesks[i];
        if (desk.count > 0) desk.folders.position.y = desk.baseY + Math.sin(elapsed * 3.8) * 0.045;
    }

    if (bossMag) animateCharacterRig(bossMag, dt, elapsed);
    if (bossAlan) animateCharacterRig(bossAlan, dt, elapsed);
    const rigs = Object.values(agentRigs);
    for (let i = 0; i < rigs.length; i++) {
        animateCharacterRig(rigs[i], dt, elapsed);
    }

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
        if (camera.position.distanceTo(flyGoalCamPos) < 0.14 && controls.target.distanceTo(flyGoalTarget) < 0.10) {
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

    if (walkBossMode && bossRig && walkableFloorMesh) {
        const floorHits = raycaster.intersectObject(walkableFloorMesh, false);
        if (floorHits.length > 0) {
            const pt = floorHits[0].point;
            bossRig.tx = THREE.MathUtils.clamp(pt.x, -32.5, 32.5);
            bossRig.tz = THREE.MathUtils.clamp(pt.z, -21.0, maxBossZ);
            setLabelTextIfChanged(bossRig, undefined, 'Supervisando en piso');
            return;
        }
    }

    // Intersección plana O(1) contra hitTargets (sin recorrer recursivamente miles de sub-mallas)
    const activeHitboxes = hitTargets.filter(h => {
        if (!h.visible) return false;
        let p = h.parent;
        while (p) {
            if (!p.visible) return false;
            p = p.parent;
        }
        return true;
    });

    const hits = raycaster.intersectObjects(activeHitboxes, false);
    const resolved = [];
    for (const hit of hits) {
        const ud = hit.object.userData;
        if (!ud?.type) continue;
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
        }
    }
}

function focusZone(zoneId) {
    followTargetCode = null;
    walkBossMode = false;
    if (zoneId === 'OVERVIEW') {
        flyGoalTarget.set(0, 0.3, 0);
        flyGoalCamPos.set(14, 72, 58);
        flyActive = true;
        return;
    }
    const VIRTUAL_TARGETS = {
        OFICINA_PATRON: { x: 1308, y: 120 },
        OFICINA_MAG:    { x: 292,  y: 120 },
        OFICINA_ALAN:   { x: 1308, y: 120 },
        ZONA_QA:        { x: 116,  y: 646 },
        ZONA_QA_ALAN:   { x: 1132, y: 646 }
    };
    if (VIRTUAL_TARGETS[zoneId]) {
        const vt = VIRTUAL_TARGETS[zoneId];
        const tx = to3DX(vt.x);
        const tz = to3DZ(vt.y);
        flyGoalTarget.set(tx, 1.0, tz);
        flyGoalCamPos.set(tx + 7.8, 10.2, tz + 10.8);
        flyActive = true;
        return;
    }
    const z = ZONES_DEF.find(item => item.id === zoneId) || dynamicZoneMap[zoneId];
    if (!z) return;
    const tx = to3DX(z.x + z.w / 2);
    const tz = to3DZ(z.y + z.h / 2);
    const isMegaArcade = zoneId === 'SALA_VIDEOJUEGOS';
    flyGoalTarget.set(tx, 1.0, tz);
    flyGoalCamPos.set(tx + (isMegaArcade ? 12.0 : 9.0), isMegaArcade ? 18.5 : 11.2, tz + (isMegaArcade ? 18.5 : 12.0));
    flyActive = true;
}

function focusAgent(code) {
    walkBossMode = false;
    const rig = agentRigs[code];
    if (!rig) return;
    followTargetCode = code;
    const p = rig.root.position;
    flyGoalTarget.set(p.x, 1.2, p.z);
    flyGoalCamPos.set(p.x + 6.5, 7.5, p.z + 8.5);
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
            setLabelTextIfChanged(bossRig, undefined, 'Haz clic en el piso o usa WASD para caminar');
        } else {
            bossRig.tx = bossRig.defaultHomeX;
            bossRig.tz = bossRig.defaultHomeZ;
            setLabelTextIfChanged(bossRig, undefined, '');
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

    const shift = new THREE.Vector3().addScaledVector(right, dx * 4.2).addScaledVector(forward, dz * 4.2);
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
        scene.fog = new THREE.FogExp2(dayBrightMode ? 0x8ecae6 : 0x0f172a, 0.0032);
    }
    if (grassIslandMesh) grassIslandMesh.material = getStdMat(dayBrightMode ? 0x4ade80 : 0x14532d, 0.86);
    if (ambientHemi) ambientHemi.intensity = dayBrightMode ? 1.30 : 0.72;
    if (sunLight) sunLight.intensity = dayBrightMode ? 1.82 : 1.05;
    return dayBrightMode;
}

function onResize() {
    if (!container || !renderer || !camera || !labelRenderer) return;
    const w = container.clientWidth || 1180;
    const h = container.clientHeight || 680;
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
    hitTargets = [];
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
