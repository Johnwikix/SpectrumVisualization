import { readFile, writeFile } from 'node:fs/promises';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { brotliCompressSync, constants } from 'node:zlib';
import { bakeSurfaces, surfaceRows } from './surface-tiles.mjs';

const inputDir = resolve(process.argv[2] ?? '.tools/cruise-build/cruise-raw');
const here = dirname(fileURLToPath(import.meta.url));
const outputPath = resolve(process.argv[3] ?? resolve(here, '../../External/Folia/Machi/cruise.machi.br'));

const atlasWidth = 2048;
const panelHeight = 560;
const stride = 32;
const maxSceneTriangles = 600_000;
const audioWindowKind = 19;
const windowIdBits = 9;
const spectrumCells = 5 * 19;

const clamp01 = x => Math.min(1, Math.max(0, x));
const unorm = x => Math.round(65535 * clamp01(x));
const unorm4 = x => Math.round(15 * clamp01(x));
const srgbByte = x => {
    const c = clamp01(x);
    return Math.round(255 * (c <= 0.0031308 ? c * 12.92 : 1.055 * (c ** (1 / 2.4)) - 0.055));
};

// IEEE-754 binary32 -> binary16 bit pattern (uint16) for linear emission channels.
const f32Buf = new ArrayBuffer(4);
const f32View = new DataView(f32Buf);
function floatToHalfBits(value) {
    f32View.setFloat32(0, value, true);
    const bits = f32View.getUint32(0, true);
    const sign = (bits >>> 16) & 0x8000;
    let exp = ((bits >>> 23) & 0xff) - 127 + 15;
    let mant = bits & 0x7fffff;
    if (exp <= 0) {
        if (exp < -10) return sign;
        mant = (mant | 0x800000) >>> (1 - exp);
        return sign | ((mant + 0x1000) >>> 13);
    }
    if (exp >= 31) {
        return sign | 0x7c00 | (mant ? 0x0200 : 0);
    }
    return sign | (exp << 10) | ((mant + 0x1000) >>> 13);
}

// 5x7 crisp bitmap glyphs for static maritime signage ("LIDO / SKY BAR").
const FONT_5X7 = {
    ' ': [0, 0, 0, 0, 0, 0, 0],
    '/': [1, 2, 2, 4, 8, 8, 16],
    'A': [14, 17, 17, 31, 17, 17, 17],
    'B': [30, 17, 17, 30, 17, 17, 30],
    'D': [28, 18, 17, 17, 17, 18, 28],
    'I': [14, 4, 4, 4, 4, 4, 14],
    'K': [17, 18, 20, 24, 20, 18, 17],
    'L': [16, 16, 16, 16, 16, 16, 31],
    'O': [14, 17, 17, 17, 17, 17, 14],
    'R': [30, 17, 17, 30, 20, 18, 17],
    'S': [15, 16, 16, 14, 1, 1, 30],
    'Y': [17, 17, 10, 4, 4, 4, 4],
};

function createCanvas(width, height) {
    return { width, height, data: new Uint8ClampedArray(width * height * 4) };
}

function setPixel(img, x, y, r, g, b, a = 255) {
    if (x < 0 || x >= img.width || y < 0 || y >= img.height) return;
    const o = (y * img.width + x) * 4;
    img.data[o] = r;
    img.data[o + 1] = g;
    img.data[o + 2] = b;
    img.data[o + 3] = a;
}

function blendPixel(img, x, y, r, g, b, alpha) {
    if (x < 0 || x >= img.width || y < 0 || y >= img.height || alpha <= 0) return;
    const t = clamp01(alpha);
    const o = (y * img.width + x) * 4;
    img.data[o] = Math.round(img.data[o] * (1 - t) + r * t);
    img.data[o + 1] = Math.round(img.data[o + 1] * (1 - t) + g * t);
    img.data[o + 2] = Math.round(img.data[o + 2] * (1 - t) + b * t);
    img.data[o + 3] = 255;
}

function paintPlaque(width, height, bgLeft, bgRight, borderRgb, borderPx) {
    const img = createCanvas(width, height);
    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            const u = (x + 0.5) / width;
            const dEdge = Math.min(x, width - 1 - x, y, height - 1 - y);
            const isBorder = dEdge >= borderPx && dEdge < borderPx + 3;
            const r = isBorder ? borderRgb[0] : Math.round(bgLeft[0] * (1 - u) + bgRight[0] * u);
            const g = isBorder ? borderRgb[1] : Math.round(bgLeft[1] * (1 - u) + bgRight[1] * u);
            const b = isBorder ? borderRgb[2] : Math.round(bgLeft[2] * (1 - u) + bgRight[2] * u);
            setPixel(img, x, y, r, g, b, 255);
        }
    }
    return img;
}

function paintTextScaled(img, text, cx, cy, scale, rgb) {
    const chars = [...text];
    const advance = 6 * scale;
    const totalW = chars.length * advance - scale;
    const totalH = 7 * scale;
    const startX = Math.round(cx - totalW * 0.5);
    const startY = Math.round(cy - totalH * 0.5);
    for (let i = 0; i < chars.length; i++) {
        const rows = FONT_5X7[chars[i]];
        if (!rows) continue;
        const gx = startX + i * advance;
        for (let row = 0; row < 7; row++) {
            const bits = rows[row];
            for (let col = 0; col < 5; col++) {
                if ((bits & (16 >> col)) === 0) continue;
                for (let sy = 0; sy < scale; sy++) {
                    for (let sx = 0; sx < scale; sx++) {
                        setPixel(img, gx + col * scale + sx, startY + row * scale + sy, rgb[0], rgb[1], rgb[2], 255);
                    }
                }
            }
        }
    }
}

function buildSignSlots() {
    const slots = new Map();

    // Dynamic title & artist marine plaques (material 7 overlays live lyrics/title/artist inside u=[0.04, 0.96])
    slots.set('title_board', paintPlaque(880, 112, [16, 40, 52], [24, 56, 66], [218, 174, 102], 6));
    slots.set('artist_board', paintPlaque(680, 88, [16, 40, 52], [24, 56, 66], [218, 174, 102], 5));

    // Funnel cruise-line crest (compass rose + twin stylized wave wings)
    {
        const w = 320, h = 160;
        const crest = paintPlaque(w, h, [18, 46, 66], [28, 66, 86], [228, 184, 112], 5);
        for (let y = 0; y < h; y++) {
            for (let x = 0; x < w; x++) {
                const u = (x + 0.5) / w;
                const v = (y + 0.5) / h;
                const dx = (u - 0.5) * 2.0;
                const dy = (v - 0.5) * 1.0;
                const r = Math.hypot(dx * (w / h) * 0.5, dy);
                const ring = Math.max(0, 1 - Math.abs(r - 0.34) / 0.025);
                const starV = Math.max(0, 1 - (Math.abs(dx) / 0.10 + Math.abs(dy) / 0.42));
                const starH = Math.max(0, 1 - (Math.abs(dx) / 0.48 + Math.abs(dy) / 0.08));
                if (ring > 0.1) blendPixel(crest, x, y, 238, 196, 122, ring);
                if (starV > 0.05) blendPixel(crest, x, y, 250, 240, 218, Math.min(1, starV * 3));
                if (starH > 0.05) blendPixel(crest, x, y, 238, 196, 122, Math.min(1, starH * 3));
            }
        }
        slots.set('funnel_crest', crest);
    }

    // Lido / Sky Bar static illuminated fascia plaque
    {
        const w = 420, h = 100;
        const lido = paintPlaque(w, h, [15, 44, 56], [24, 62, 72], [222, 178, 106], 4);
        paintTextScaled(lido, 'LIDO / SKY BAR', w * 0.5, h * 0.5, 4, [246, 236, 212]);
        slots.set('deck_sign', lido);
    }

    // Hull Plimsoll load-line & draft mark (painted cream-white on midnight hull navy)
    {
        const w = 100, h = 160;
        const draft = createCanvas(w, h);
        for (let y = 0; y < h; y++) {
            for (let x = 0; x < w; x++) {
                setPixel(draft, x, y, 19, 53, 76, 255);
                const u = (x + 0.5) / w;
                const v = (y + 0.5) / h;
                const r = Math.hypot((u - 0.48) * (w / h), v - 0.48);
                const onRing = Math.abs(r - 0.14) < 0.015;
                const onBar = Math.abs(v - 0.48) < 0.013 && u > 0.12 && u < 0.86;
                let onTick = false;
                for (let j = 0; j < 6; j++) {
                    if (Math.abs(v - (0.10 + j * 0.15)) < 0.010 && u > 0.76 && u < 0.94) onTick = true;
                }
                if (onRing || onBar || onTick) setPixel(draft, x, y, 242, 234, 214, 255);
            }
        }
        slots.set('plimsoll', draft);
    }

    return slots;
}

function packSignAtlas(slots) {
    let x = 1;
    let y = 1;
    let rowHeight = 0;
    const rects = new Map();
    const sorted = [...slots.entries()].sort((a, b) => b[1].height - a[1].height);
    for (const [name, img] of sorted) {
        if (x + img.width + 1 > atlasWidth) {
            x = 1;
            y += rowHeight + 2;
            rowHeight = 0;
        }
        rects.set(name, { x, y, width: img.width, height: img.height, img });
        x += img.width + 2;
        rowHeight = Math.max(rowHeight, img.height);
    }
    const height = y + rowHeight + 1 + surfaceRows;
    const atlas = createCanvas(atlasWidth, height);
    for (const { x: rx, y: ry, width: rw, height: rh, img } of rects.values()) {
        for (let row = 0; row < rh; row++) {
            const srcRow = row * rw * 4;
            const dstRow = ((ry + row) * atlasWidth + rx) * 4;
            atlas.data.set(img.data.subarray(srcRow, srcRow + rw * 4), dstRow);
            // 1-pixel horizontal clamp border
            for (let c = 0; c < 4; c++) {
                atlas.data[dstRow - 4 + c] = img.data[srcRow + c];
                atlas.data[dstRow + rw * 4 + c] = img.data[srcRow + (rw - 1) * 4 + c];
            }
        }
    }
    bakeSurfaces(atlas);
    return { atlas, rects };
}

function compactVertices(bytes, vertexStart, indexStart, signStart, vertexCount, indexCount) {
    const wordsPerVertex = stride / 4;
    const vertices = new Uint32Array(bytes.buffer, vertexStart, vertexCount * wordsPerVertex);
    const compact = new Uint32Array(vertices.length);
    const remap = new Uint32Array(vertexCount);
    const lookup = new Map();
    let unique = 0;
    for (let i = 0; i < vertexCount; i++) {
        const start = i * wordsPerVertex;
        const w0 = vertices[start], w1 = vertices[start + 1], w2 = vertices[start + 2], w3 = vertices[start + 3];
        const w4 = vertices[start + 4], w5 = vertices[start + 5], w6 = vertices[start + 6], w7 = vertices[start + 7];
        const key = `${w0}/${w1}/${w2}/${w3}/${w4}/${w5}/${w6}/${w7}`;
        let index = lookup.get(key);
        if (index === undefined) {
            index = unique++;
            lookup.set(key, index);
            const out = index * wordsPerVertex;
            compact[out] = w0; compact[out + 1] = w1; compact[out + 2] = w2; compact[out + 3] = w3;
            compact[out + 4] = w4; compact[out + 5] = w5; compact[out + 6] = w6; compact[out + 7] = w7;
        }
        remap[i] = index;
    }
    const newIndexStart = vertexStart + unique * stride;
    const result = new Uint8Array(bytes.length - (vertexCount - unique) * stride);
    result.set(bytes.subarray(0, vertexStart));
    result.set(new Uint8Array(compact.buffer, 0, unique * stride), vertexStart);
    result.set(bytes.subarray(signStart), newIndexStart + indexCount * 4);
    const indices = new Uint32Array(bytes.buffer, indexStart, indexCount);
    const resultIndices = new Uint32Array(result.buffer, newIndexStart, indexCount);
    for (let i = 0; i < indexCount; i++) resultIndices[i] = remap[indices[i]];
    new DataView(result.buffer).setUint32(4, unique, true);
    return { result, uniqueVertices: unique };
}

const manifest = JSON.parse(await readFile(resolve(inputDir, 'manifest.json'), 'utf8'));
const vertBuf = await readFile(resolve(inputDir, 'vertices.bin'));
const idxBuf = await readFile(resolve(inputDir, 'indices.bin'));

const rawVerts = new Float32Array(vertBuf.buffer, vertBuf.byteOffset, vertBuf.byteLength / 4);
const rawIndices = new Uint32Array(idxBuf.buffer, idxBuf.byteOffset, idxBuf.byteLength / 4);

const { vertexCount, indexCount, staticIndexCount, materials, batches, actors, framing, lights } = manifest;
if (indexCount % 3 !== 0 || indexCount / 3 > maxSceneTriangles) {
    throw new Error(`Invalid triangle count: ${indexCount / 3} (budget ${maxSceneTriangles})`);
}

// Validate actor coverage against batches before packing.
let checkOffset = 0;
for (const batch of batches) {
    if (batch.firstIndex !== checkOffset || batch.indexCount % 3 !== 0) {
        throw new Error(`Non-contiguous batch at ${batch.firstIndex}`);
    }
    checkOffset += batch.indexCount;
}
if (checkOffset !== indexCount) throw new Error('Batches do not cover indexCount');

const signSlots = buildSignSlots();
const { atlas, rects } = packSignAtlas(signSlots);

const points = framing.points;
const pointStart = 52;
const actorStart = pointStart + 12 * points.length;
const lightStart = actorStart + 36 * actors.length;
const vertexStart = lightStart + 52 * lights.length;
const indexStart = vertexStart + stride * vertexCount;
const signStart = indexStart + 4 * indexCount;

const bytes = new Uint8Array(signStart + atlas.data.length);
const view = new DataView(bytes.buffer);
const setF32 = (off, val) => view.setFloat32(off, val, true);
const setU32 = (off, val) => view.setUint32(off, val, true);

setU32(0, 0x3448434d); // MCH4
setU32(4, vertexCount);
setU32(8, indexCount);
setU32(12, atlas.width);
setU32(16, atlas.height);
setU32(20, points.length);
setF32(24, framing.azimuth);
setF32(28, framing.elevation);
setF32(32, framing.zoom);
setF32(36, framing.sceneHalf);
setU32(40, actors.length);
setU32(44, staticIndexCount);
setU32(48, lights.length);

points.forEach(([x, y, z], i) => {
    setF32(pointStart + i * 12, x);
    setF32(pointStart + i * 12 + 4, y);
    setF32(pointStart + i * 12 + 8, z);
});

actors.forEach((actor, i) => {
    const off = actorStart + i * 36;
    setU32(off, actor.kind);
    setU32(off + 4, actor.firstIndex);
    setU32(off + 8, actor.indexCount);
    setF32(off + 12, actor.pivot[0]);
    setF32(off + 16, actor.pivot[1]);
    setF32(off + 20, actor.pivot[2]);
    setF32(off + 24, actor.axis[0]);
    setF32(off + 28, actor.axis[1]);
    setF32(off + 32, actor.axis[2]);
});

// Assign material per vertex from batch ranges (each raw vertex belongs to a unique pack_object chunk).
const vertexMaterial = new Int32Array(vertexCount).fill(-1);
for (const batch of batches) {
    const end = batch.firstIndex + batch.indexCount;
    for (let i = batch.firstIndex; i < end; i++) {
        const vi = rawIndices[i];
        if (vertexMaterial[vi] !== -1 && vertexMaterial[vi] !== batch.materialIndex) {
            throw new Error(`Vertex ${vi} shared across materials ${vertexMaterial[vi]} and ${batch.materialIndex}`);
        }
        vertexMaterial[vi] = batch.materialIndex;
    }
}

for (let i = 0; i < vertexCount; i++) {
    const mi = vertexMaterial[i];
    if (mi < 0) throw new Error(`Unreferenced vertex ${i}`);
    const mat = materials[mi];
    const kind = mat.kind;
    const src = i * 8;
    const off = vertexStart + i * stride;

    const px = rawVerts[src], py = rawVerts[src + 1], pz = rawVerts[src + 2];
    const nx = rawVerts[src + 3], ny = rawVerts[src + 4], nz = rawVerts[src + 5];
    const u0 = rawVerts[src + 6], v0 = rawVerts[src + 7];

    setF32(off, px);
    setF32(off + 4, py);
    setF32(off + 8, pz);
    view.setInt16(off + 12, Math.round(32767 * Math.max(-1, Math.min(1, nx))), true);
    view.setInt16(off + 14, Math.round(32767 * Math.max(-1, Math.min(1, ny))), true);
    view.setInt16(off + 16, Math.round(32767 * Math.max(-1, Math.min(1, nz))), true);

    let u = u0;
    let v = 1 - v0;
    let overlayU = -1;
    let overlayV = -1;
    let gain = mat.gain ?? 1;
    let rgb = [srgbByte(mat.color[0]), srgbByte(mat.color[1]), srgbByte(mat.color[2])];

    if (kind === 2) {
        u = u0;
        v = (0.5 + (1 - v0) * 319) / panelHeight;
        overlayU = mat.cells[0] / 1024;
        overlayV = mat.cells[1] / 1024;
        rgb = [0x1e, 0x18, 0x22];
    } else if (kind === 6) {
        u = u0;
        v = (320.5 + (1 - v0) * 79) / panelHeight;
        overlayU = mat.cells[0] / 1024;
        overlayV = mat.cells[1] / 1024;
        rgb = [0x20, 0x1c, 0x1a];
    } else if (kind === 7 || kind === 5) {
        const rect = rects.get(mat.sign_slot);
        if (!rect) throw new Error(`Missing sign slot ${mat.sign_slot}`);
        u = (rect.x + u0 * rect.width) / atlas.width;
        v = (rect.y + (1 - v0) * rect.height) / atlas.height;
        if (kind === 7) {
            const left = 0.04, right = 0.96;
            overlayU = (u0 - left) / (right - left);
            overlayV = (401 + 40 * mat.overlay_band + 38 * (1 - v0)) / panelHeight;
            rgb = [8, 10, 14];
        } else {
            gain = mat.sign_slot === 'plimsoll' ? 0 : mat.sign_slot === 'funnel_crest' ? 1.15 : 1.0;
            rgb = [8, 10, 14];
        }
    }

    view.setUint16(off + 18, unorm(u), true);
    view.setUint16(off + 20, unorm(v), true);
    bytes[off + 22] = kind;
    bytes[off + 23] = Math.min(255, Math.round(gain * 16));
    bytes[off + 24] = rgb[0];
    bytes[off + 25] = rgb[1];
    bytes[off + 26] = rgb[2];
    bytes[off + 27] = (unorm4(mat.roughness) << 4) | unorm4(mat.metalness);
    view.setUint16(off + 28, unorm(overlayU * 0.25 + 0.5), true);
    view.setUint16(off + 30, unorm(overlayV * 0.25 + 0.5), true);

    if (kind === 11 || kind === audioWindowKind) {
        const em = mat.emission ?? [0, 0, 0];
        view.setUint16(off + 18, floatToHalfBits(em[0]), true);
        view.setUint16(off + 20, floatToHalfBits(em[1]), true);
        view.setUint16(off + 28, floatToHalfBits(em[2]), true);
    }
    if (kind === audioWindowKind) {
        if (!Number.isInteger(u0) || u0 < 1 || u0 >= (1 << windowIdBits)) {
            throw new Error(`Invalid ${mat.name} window ID: ${u0}`);
        }
        if (!Number.isInteger(v0) || v0 < 0 || v0 > spectrumCells) {
            throw new Error(`Invalid ${mat.name} spectrum cell: ${v0}`);
        }
        view.setUint16(off + 30, (v0 << windowIdBits) | u0, true);
    }
}

new Uint32Array(bytes.buffer, indexStart, indexCount).set(rawIndices);
bytes.set(atlas.data, signStart);

const { result, uniqueVertices } = compactVertices(bytes, vertexStart, indexStart, signStart, vertexCount, indexCount);
const compressed = brotliCompressSync(result, {
    params: { [constants.BROTLI_PARAM_QUALITY]: 9, [constants.BROTLI_PARAM_SIZE_HINT]: result.length },
});

await writeFile(outputPath, compressed);
console.log(JSON.stringify({
    sceneId: 'cruise',
    output: outputPath,
    vertices: uniqueVertices,
    triangles: indexCount / 3,
    staticTriangles: staticIndexCount / 3,
    actors: actors.map(a => ({ name: a.name, kind: a.kind, triangles: a.indexCount / 3 })),
    atlas: [atlas.width, atlas.height],
    unpackedBytes: result.length,
    brotliBytes: compressed.length,
}, null, 2));
