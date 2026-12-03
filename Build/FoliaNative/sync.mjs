// Regenerate Folia's native 2D scene planners and Hanabi profiles (AGPL-3.0).
// Usage: node Build/FoliaNative/sync.mjs <folia-major checkout>
import fs from 'node:fs';
import { execFileSync } from 'node:child_process';
import path from 'node:path';
import { stripTypeScriptTypes } from 'node:module';
import { fileURLToPath } from 'node:url';
import { hanabiProfiles } from './hanabiProfiles.mjs';

if (!process.argv[2]) throw new Error('Pass the upstream folia-major checkout explicitly.');
const upstream = path.resolve(process.argv[2]);
const revision = '6ee9404f7957b8ea841a46bad8b085a5a604a3cf';
const actual = execFileSync('git', ['--git-dir=' + path.join(upstream, '.git'), 'rev-parse', 'HEAD'], { encoding: 'utf8' }).trim();
if (actual !== revision) throw new Error('Expected the pinned folia-major commit ' + revision + ', found ' + actual);
const root = path.join(upstream, 'src/components/visualizer');
const output = fileURLToPath(new URL('../../Effects/Folia/', import.meta.url));
function readTypeScript(file) {
    let source = fs.readFileSync(path.join(root, file), 'utf8');
    // Node's strip-only parser needs an explicit assignment for the Pen parameter properties.
    if (file.endsWith('metaphorFigures.ts')) {
        const first = source.indexOf('    constructor(');
        const last = source.indexOf('        this.cos', first);
        const properties = [...source.slice(first, last).matchAll(/private readonly (\w+)\s*[:=]/g)].map(match => match[1]);
        source = source.slice(0, first) + properties.map(key => '    readonly ' + key + ';\n').join('') +
            source.slice(first, last).replaceAll('private readonly ', '') +
            properties.map(key => '        this.' + key + ' = ' + key + ';\n').join('') + source.slice(last);
    }
    return stripTypeScriptTypes(source);
}

const { HANABI_PROFILES, BURST_KINDS, burstPreset } =
    await import('data:text/javascript;base64,' + Buffer.from(readTypeScript('hanabi/catalog.ts')).toString('base64'));
fs.writeFileSync(path.join(output, 'FoliaHanabi.Catalog.cs'),
    hanabiProfiles(HANABI_PROFILES, BURST_KINDS.map(kind => burstPreset(kind))));

// Zero-browser module graph for the cold song planners. Segmentation comes from
// the same prepared Spectrum lyric input used by the other embedded planners.
const modules = new Map();
function add(id) {
    if (modules.has(id)) return;
    modules.set(id, '');
    let code;
    if (id.endsWith('utils/lyrics/wordSegmentation')) {
        code = 'export const segmentLyricWords = line => (line._segments ?? []).map(s => ({ ...s, segment: s.text, index: s.startOffset })); export const segmentTextWords = text => [{ segment: text, isWordLike: true }];';
    } else if (id === 'hanabi/text/blockLayout') {
        const source = fs.readFileSync(path.join(root, 'hanabi/text/blocks.ts'), 'utf8');
        const first = source.indexOf('export const blockLayoutParams');
        const last = source.indexOf('\n};', first);
        code = stripTypeScriptTypes(source.slice(first, last + 3));
    } else if (id === 'nebbia/nebbiaStrokes') {
        code = 'export const getNebbiaStrokeMedians = char => ({ length: activeStrokes?.[char] ?? 0 });';
    } else {
        code = readTypeScript(id + '.ts');
        if (id === 'nebbia/nebbiaBlocks') {
            const wideAdvance = 'if (isWideChar(ch)) return 1;';
            if (!code.includes(wideAdvance)) throw new Error('Missing Nebbia advance hook.');
            code = code.replace(wideAdvance, wideAdvance + `
    // Font skeletons use a .78 em font and the planner enlarges narrow glyphs by 1.15.
    // Budget extra room for the pen width and the handwriting warp.
    const advance = activeNebbiaWidths?.[ch];
    if (!CJK.test(ch) && Number.isFinite(advance) && advance > 0) return Math.max(.3, .9 * advance + .075);`);
        } else if (id === 'nebbia/nebbiaLayout') {
            const options = 'const { W, H, jitter, layouts, fontScale, visibleUntil, fogAt, lingerUntil } = opts;';
            const random = "const rnd = createVisualizerRng((hashVisualizerSeed(chars.map(c => c.ch).join('')) + li * 7919) >>> 0);";
            const fit = 'if (Sfit < Smin * 0.75) continue;';
            const chosen = 'const { bb, S, cx, cy } = chosen;';
            if (![options, random, fit, chosen].every(anchor => code.includes(anchor)))
                throw new Error('Missing Nebbia placement hook.');
            code = code.replace(options, options + `
    const nativePlacement = typeof nativeNebbiaPlacement === 'function' ? nativeNebbiaPlacement : null;`)
                .replace(random, `const seed = (hashVisualizerSeed(chars.map(c => c.ch).join('')) + li * 7919) >>> 0;
        let rnd = createVisualizerRng(seed), samples = 0;`)
                .replace(fit, fit + `
                if (nativePlacement) {
                    const rep = recent.lastIndexOf(name);
                    const [score, S, cx, cy, sampled] = nativePlacement(busy, Sfit, Smin, W, H, mx, my, bb.w, bb.h,
                        COMPOSITION_BIAS[name], res.vRot * (fast ? 10 : 4), fast && !SIMPLE_COMPOSITIONS.has(name) ? 6 : 0,
                        maxBlocks === 7 && blocks.length <= 5 ? 100 : 0, rep >= 0 ? [18, 9, 4][recent.length - 1 - rep] : 0,
                        prev?.cx ?? NaN, prev?.cy ?? NaN, seed, samples);
                    samples = sampled;
                    if (!best || score < best.score) {
                        const bw = bb.w * S, bh = bb.h * S;
                        best = { score, name, items: res.items, bb, S, cx, cy,
                            box: { x0: cx - bw / 2, x1: cx + bw / 2, y0: cy - bh / 2, y1: cy + bh / 2 } };
                    }
                    continue;
                }`)
                .replace(chosen, `if (samples) rnd = createVisualizerRng((seed + Math.imul(samples, 0x6d2b79f5)) >>> 0);
        ` + chosen);
            const fallback = `const res = COMPOSITIONS.lines3(ctx) ?? COMPOSITIONS.lines2(ctx) ?? COMPOSITIONS.ribbon(ctx) ;
            const bb = bboxOf(res.items);
            const S = Math.min(Smax, (W - mx * 2) / bb.w, (H - my * 2) / bb.h);`;
            if (!code.includes(fallback)) throw new Error('Missing Nebbia overflow hook.');
            code = code.replace(fallback, `let res = COMPOSITIONS.lines3(ctx) ?? COMPOSITIONS.lines2(ctx) ?? COMPOSITIONS.ribbon(ctx);
            let bb = bboxOf(res.items);
            const fit = box => Math.min(Smax, (W - mx * 2) / box.w, (H - my * 2) / box.h);
            let S = fit(bb);
            if (S < Smin * 0.75) {
                const wrapped = wrapNebbiaRows(ctx, (W - mx * 2) / (Smin * 0.75));
                const bounds = bboxOf(wrapped.items);
                const wrappedSize = fit(bounds);
                if (wrappedSize > S) {
                    res = wrapped;
                    bb = bounds;
                    S = wrappedSize;
                }
            }`);
        }
    }
    const exports = [];
    code = code.replace(/import\s*\{([^}]+)\}\s*from\s*['"]([^'"]+)['"];?/g, (_, names, specifier) => {
        const dependency = path.posix.normalize(path.posix.join(path.posix.dirname(id), specifier));
        add(dependency);
        return 'const { ' + names.split(',').map(s => s.trim().replace(/\s+as\s+/, ': ')).filter(Boolean).join(', ') +
            ' } = require(' + JSON.stringify(dependency) + ');';
    });
    code = code.replace(/export\s+(const|function|class)\s+(\w+)/g, (_, kind, name) => {
        exports.push(name);
        return kind + ' ' + name;
    });
    if (/^\s*(?:import|export)\s/m.test(code)) throw new Error('Unsupported module syntax in ' + id);
    modules.set(id, code.replace(/[ \t]+$/gm, '') + '\n' + exports.map(name => 'exports.' + name + ' = ' + name + ';').join('\n'));
}
for (const id of ['hanabi/hanabiProgram', 'hanabi/hanabiSceneFrames', 'hanabi/collage/collagePlan', 'hanabi/color', 'hanabi/mg/burstPlan', 'hanabi/text/layout', 'hanabi/text/animations', 'hanabi/text/blockLayout', 'metaphor/metaphorProgram', 'metaphor/metaphorLayout', 'metaphor/metaphorCamera', 'metaphor/metaphorFigures', 'metaphor/metaphorPalette', 'nebbia/nebbiaLayout', 'nebbia/nebbiaChars']) add(id);
const adapter = fs.readFileSync(new URL('./adapter.js', import.meta.url), 'utf8');
const table = [...modules].map(([id, code]) => JSON.stringify(id) + ': function (exports, require) {\n' + code + '\n}').join(',\n');
fs.writeFileSync(path.join(output, '../../External/Folia/native-stages.js'),
    '// Generated by Build/FoliaNative/sync.mjs from folia-major 6ee9404f (AGPL-3.0).\n' +
    'var FoliaNativeStages = (() => {\nconst modules = {\n' + table + '\n};\n' + adapter + '\n})();\n');
