const fs = require('node:fs');
const vm = require('node:vm');
const {createHash} = require('node:crypto');
const library = {exports:{}};
vm.runInNewContext(process.binding('natives')['internal/deps/acorn/acorn/dist/acorn'], {module:library,exports:library.exports});
const {parse} = library.exports;
const source = fs.readFileSync(process.argv[2], 'utf8').replaceAll('\r\n', '\n');
const frozen = '3d229774280e8a0309d4981c255b7ebc74510f5f';
const digest = createHash('sha1').update(`blob ${Buffer.byteLength(source)}\0`).update(source).digest('hex');
if (digest !== frozen) throw new Error(`Expected the Folia layout blob ${frozen}; got ${digest}.`);
const portion = source.slice(source.indexOf('\tconst arcPoints ='), source.indexOf('\tconst BY_KIND ='));
const declarations = new Map(parse(portion,{ecmaVersion:'latest'}).body.flatMap(node => (node.declarations ?? []).map(d => [d.id.name, d.init])));
const roots = vm.runInNewContext(source.replace('exports.compile = compile;', 'exports.profiles = LUMIERE_PROFILES; exports.compile = compile;') + '\nFoliaNativeSource').profiles;
const art = new Map();
const light = new Map();
const visited = new Set();
function walk(n, f, parent = null, key = null) {
    if (!n || n.type === undefined) return;
    f(n, parent, key);
    for (const [property,child] of Object.entries(n)) {
        if (Array.isArray(child)) child.forEach(c => walk(c,f,n,property));
        else walk(child,f,n,property);
    }
}
function dependencies(node, result) {
    walk(node, (n,p,k) => {
        if (n.type !== 'Identifier' || !declarations.has(n.name) || (k === 'property' && !p.computed) || k === 'key') return;
        if (result.has(n.name)) return;
        result.set(n.name, declarations.get(n.name));
        dependencies(declarations.get(n.name),result);
    });
}
const code = (n, replacement=portion) => replacement.slice(n.start,n.end);
for (const profile of roots) {
    for (const [name,result] of [['light',light],['lineArt',art]]) {
        const raw = String(profile[name]);
        const parsed = parse('('+raw+')',{ecmaVersion:'latest'}).body[0].expression;
        if (name === 'light' && parsed.params.length === 0) continue;
        result.set(profile.kind,parsed);
        dependencies(parsed,result);
    }
}
if (require.main===module) for (const [name,result] of [['art',art],['light',light]]) {
    console.log(name,result.size);
    for (const [key,value] of result) {
        if (key.includes('-')) continue;
        if (value.type === 'ArrowFunctionExpression') console.log(key, value.params.map(n => code(n)).join(', '));
        else console.log(key, value.type);
    }
}
module.exports={ roots, art, code, frozen };
