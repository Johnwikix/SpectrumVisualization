const fs=require('node:fs');
if (process.argv.length !== 4) throw new Error('Usage: node generate-lumiere-art.cjs <native-layout.js> <FoliaLumiereArt.Generated.cs>');
const {art, roots, code, frozen}=require('./lumiere-art-source.cjs');
const lookup=new Map(roots.map(profile=>[profile.kind,profile]));
const cap=x=>x[0].toUpperCase()+x.slice(1).replaceAll('$','');
const id=x=>({base:'basis',long:'longStroke',from:'startAngle',to:'endAngle',params:'parameters',out:'result',event:'artEvent',ref:'reference',fixed:'fixedValue',internal:'internalValue'})[x]??x.replaceAll('$','');
const ret={arcPoints:'double[][]',cubicPoints:'double[][]',line:'double[][]',ellipse:'double[][]',ellipsePath:'double[][]',path:'RawPath',segment:'RawPath',circle:'RawPath',node:'RawNode',sparks$3:'Func<ArtContext, ArtSpec>',sparks$4:'Func<ArtContext, ArtSpec>'};
const named={a:'double[]',b:'double[]',at:'double[]',p0:'double[]',p1:'double[]',p2:'double[]',p3:'double[]',points:'double[][]',radii:'double[]',style:'ArtStyle',options:'ArtOptions',context:'ArtContext',random:'Func<double>',convex:'bool',diagonal:'bool',beam:'BeamPosition',beams:'BeamPosition[]',specs:'ArtSpec[]',region:'double[]?'};
const localRet={leaf:'void',at:'double[]',grow:'void',offset:'double[][]',side:'double[][]',disc:'RawPath[]',set:'RawPath[]'};
const specials={TAU$2:'Math.Tau',LUMIERE_NEUTRAL_OFFSET$7:'0d',AXIS:'.4'};
const arrayProps={points:'double[][]',at:'double[]',dash:'double[]',paths:'RawPath[]',nodes:'RawNode[]',radii:'double[]',region:'double[]'};
const skip=new Set(['path','merge','mergeSpecs','AXIS','TAU$2','LUMIERE_NEUTRAL_OFFSET$6','lumiereScaleMask$6']);
const collections=new Set(['paths','nodes','art','stars']);
const binary={'??':1,'||':2,'&&':3,'==':4,'!=':4,'===':4,'!==':4,'>':5,'>=':5,'<':5,'<=':5,'+':6,'-':6,'*':7,'/':7,'%':7,'**':8};
let locals, lists, fn, raw, indices;
function type(n,hint) {
    if(hint)return hint;
    if(!n)return 'double';
    if(n.type==='Literal')return n.value===null?'object?':typeof n.value==='number'?'double':typeof n.value==='boolean'?'bool':'string';
    if(n.type==='ArrayExpression') {
        const value=n.elements[0];
        return value?.type==='SpreadElement'?type(value.argument):type(value)+'[]';
    }
    if(n.type==='ObjectExpression') {
        const keys=n.properties.map(p=>p.key?.name);
        return keys.includes('paths')?'ArtSpec':keys.includes('points')?'RawPath':keys.includes('at')?'RawNode':
            keys.some(x=>['cx','x','aspect'].includes(x))?'ArtOptions':'ArtStyle';
    }
    if(n.type==='Identifier')return locals.get(n.name)??named[n.name]??'double';
    if(n.type==='CallExpression') {
        const c=n.callee;
        if(c.type==='Identifier')return ret[c.name]??localRet[c.name]??(art.has(c.name)?'ArtSpec':'double');
        if(c.type==='CallExpression')return 'ArtSpec';
        const p=c.property?.name;
        if(p==='filter'||p==='slice'||p==='reverse'||p==='sort')return type(c.object);
        if(p==='map'||p==='flatMap'||p==='from') {
            const l=n.arguments.at(-1); let b=l.body;
            if(b.type==='BlockStatement')b=b.body.findLast(s=>s.type==='ReturnStatement')?.argument;
            return type(b)+(p==='flatMap'?'':'[]');
        }
    }
    if(n.type==='ConditionalExpression')return type(n.consequent);
    if(n.type==='MemberExpression')return n.computed?type(n.object).replace(/\[\]$/,''):arrayProps[n.property.name]??'double';
    return 'double';
}
function val(n, hint, prec=0) {
    if(!n)throw new Error(`empty ${fn}`);
    switch(n.type) {
        case 'Identifier': return specials[n.name]??id(n.name);
        case 'Literal': return typeof n.value==='number'?(Number.isInteger(n.value)?`${n.value}d`:String(n.value)):JSON.stringify(n.value);
        case 'MemberExpression': {
            const p=n.property.name;
            if(n.object.name==='Math')return 'Math.'+cap(p);
            if(n.computed)return val(n.object,null,10)+'[(int)('+val(n.property)+')]';
            if(p==='length')return val(n.object,null,10)+(lists.has(n.object.name)?'.Count':'.Length');
            return val(n.object,null,10)+'.'+cap(p);
        }
        case 'BinaryExpression':case 'LogicalExpression': {
            const p=binary[n.operator];
            if(n.operator==='**')return `Math.Pow(${val(n.left)}, ${val(n.right)})`;
            if(n.operator==='||'&&n.right.type==='Literal'&&typeof n.right.value==='number')return `Nonzero(${val(n.left)}, ${val(n.right)})`;
            let result=val(n.left,null,p)+' '+({'===':'==','!==':'!='}[n.operator]??n.operator)+' '+val(n.right,type(n.left),p+1);
            return p<prec?'('+result+')':result;
        }
        case 'UnaryExpression':return n.operator+val(n.argument,null,9);
        case 'ConditionalExpression': {
            let result=val(n.test,null,2)+' ? '+val(n.consequent,hint)+' : '+val(n.alternate,hint);
            return prec>0?'('+result+')':result;
        }
        case 'ArrayExpression': {
            let target=type(n,hint).replace(/\?$/,''), element=target.replace(/\[\]$/,'');
            const values=n.elements.map(x=>x.type==='SpreadElement'?'.. '+val(x.argument,target):val(x,element));
            return values.some(x=>x.startsWith('.. '))?`(${target})[${values.join(', ')}]`:`new ${target} { ${values.join(', ')} }`;
        }
        case 'ObjectExpression': return object(n,type(n,hint));
        case 'CallExpression': return call(n,hint);
        case 'ArrowFunctionExpression': return lambda(n);
        case 'AssignmentExpression': return val(n.left)+' '+n.operator+' '+val(n.right);
        default: throw new Error(`${fn} ${n.type}: ${raw.slice(n.start,n.end)}`);
    }
}
function object(n,kind) {
    if(kind==='ArtStyle') {
        let pieces=[], chunk=[];
        const flush=()=>{if(chunk.length){pieces.push('new ArtStyle('+chunk.join(', ')+')');chunk=[];}};
        for(const p of n.properties) {
            if(p.type==='SpreadElement') {flush(); pieces.push(val(p.argument));}
            else chunk.push(cap(p.key.name)+': '+val(p.value,arrayProps[p.key.name]));
        }
        flush();
        return pieces.length?pieces[0]+pieces.slice(1).map(p=>'.Overlay('+p+')').join(''):'default';
    }
    const args=[];
    for(const p of n.properties) {
        if(p.type!=='Property')throw new Error('unexpected object spread '+fn);
        const name=p.key.name;
        let value=val(p.value,arrayProps[name]);
        if(p.value.type==='Identifier'&&lists.has(p.value.name))value+='.ToArray()';
        args.push(cap(name)+': '+value);
    }
    return 'new '+kind+'('+args.join(', ')+')';
}
function call(n,hint) {
    const c=n.callee;
    if(c.type==='Identifier') {
        const name=c.name;
        if(ret[name]==='Func<ArtContext, ArtSpec>'&&hint==='ArtSpec')throw new Error('unexpected delegate '+name);
        const callee=art.get(name);
        let args=n.arguments.map((a,i)=> {
            const pat=callee?.params[i];
            const param=pat?.type==='AssignmentPattern'?pat.left:pat;
            return a.type==='SpreadElement'?'.. '+val(a.argument):val(a,param?.name ? named[param.name] : undefined);
        });
        if(name==='cubicPoints'&&args[0]?.startsWith('.. '))args=[0,1,2,3].map(i=>args[0].slice(3)+'['+i+']').concat(args.slice(1));
        else if(args.some(a=>a.startsWith('.. ')))args=['(ArtSpec[])['+args.join(', ')+']'];
        const method=locals.has(name)||name==='random'?id(name):cap(name);
        return method+'('+args.join(', ')+')';
    }
    if(c.type==='CallExpression')return call(c)+'('+n.arguments.map(x=>val(x)).join(', ')+')';
    const name=c.property.name, obj=c.object.name;
    if(obj==='Math')return (name==='hypot'?'Length':'Math.'+cap(name))+'('+n.arguments.map(x=>val(x)).join(', ')+')';
    if(obj==='Array'&&name==='from') {
        const count=val(n.arguments[0].properties[0].value), callback=n.arguments[1];
        return `Enumerable.Range(0, (int)(${count})).Select(${lambda({...callback,params:[callback.params[1]??callback.params[0]??{type:'Identifier',name:'unusedIndex'}]},hint?.replace(/\[\]$/,''))}).ToArray()`;
    }
    if(name==='beams'&&obj==='build')return 'beamPositions';
    if(name==='push') {
        const x=n.arguments[0];
        const types={paths:'RawPath', nodes:'RawNode', art:'ArtSpec', stars:'double[]'};
        return val(c.object)+'.'+(x.type==='SpreadElement'?'AddRange('+val(x.argument,types[obj]+'[]'):'Add('+val(x,types[obj]))+')';
    }
    if(['map','flatMap','filter','forEach','sort'].includes(name)) {
        const kind={map:'Select',flatMap:'SelectMany',filter:'Where',forEach:'ForEach',sort:'SortBy'}[name];
        const target=name==='forEach'?'Array.ForEach':name==='sort'?'SortBy':null;
        const element=type(c.object).replace(/\[\]$/,'');
        const callback=lambda(n.arguments[0],name==='map'?hint?.replace(/\[\]$/,''):undefined,element);
        if(name==='forEach')return 'Each('+val(c.object)+', '+callback+')';
        if(name==='sort')return 'SortBy('+val(c.object)+', '+callback+')';
        return val(c.object)+'.'+kind+'('+callback+').ToArray()';
    }
    if(name==='slice')return val(c.object)+'['+n.arguments.map(x=>x.type==='Literal'?x.value:x.type==='UnaryExpression'&&x.operator==='-'?'^'+x.argument.value:'(int)('+val(x)+')').join('..')+ (n.arguments.length===1?'..':'')+']';
    if(name==='reverse')return val(c.object)+'.Reverse().ToArray()';
    return val(c.object)+'.'+cap(name)+(obj==='options'&&name==='random'?'!':'')+'('+n.arguments.map(x=>val(x)).join(', ')+')';
}
function lambda(n,hint,element) {
    const save=new Map(locals);
    let parms=[], bind=[];
    for(const [i,p] of n.params.entries()) {
        if(p.type==='Identifier') {parms.push(id(p.name));locals.set(p.name,i===0?(element??'double'):'double');}
        if(p.type==='ArrayPattern') {
            const argument='pair'+(++indices);parms.push(argument);
            p.elements.forEach((x,j)=>bind.push(`var ${id(x.name)} = ${argument}[${j}];`));
        }
        if(p.type==='ObjectPattern') {
            const argument='context'+(++indices);parms.push(argument);
            p.properties.forEach(x=>bind.push(`var ${id(x.value.name)} = ${argument}.${cap(x.key.name)};`));
        }
    }
    const body=n.body.type==='BlockStatement'?statement(n.body,1).join('\n'):
        bind.length?'return '+val(n.body,hint)+';':val(n.body,hint);
    locals=save;
    return '('+parms.join(', ')+') => '+(bind.length||n.body.type==='BlockStatement'?'{ '+bind.join(' ')+' '+body+' }':body);
}
function statement(n,depth,expected='') {
    const tab='    '.repeat(depth), line=x=>tab+x;
    const braced=x=>[line('{'),...statement(x,depth+1,expected),line('}')];
    if(n.type==='BlockStatement')return n.body.flatMap(s=>statement(s,depth,expected));
    if(n.type==='VariableDeclaration')return n.declarations.flatMap(v=>{
        const value=v.init;
        if(v.id.type==='ObjectPattern')return v.id.properties.map(p=>line('var '+id(p.value.name)+' = '+val(value)+'.'+cap(p.key.name)+';'));
        if(v.id.type==='ArrayPattern') {
            const temp='coords'+(++indices);
            return [line('var '+temp+' = '+val(value)+';'),...v.id.elements.map((p,j)=>line('var '+id(p.name)+' = '+temp+'['+j+'];'))];
        }
        const name=v.id.name;
        if(value.type==='ArrowFunctionExpression')return [localFunction(name,value,depth)];
        if(value.type==='ArrayExpression'&&collections.has(name)) {
            const elem={paths:'RawPath', nodes:'RawNode', art:'ArtSpec', stars:'double[]'}[name];
            locals.set(name,elem+'[]');lists.add(name);
            return [line('var '+id(name)+' = new List<'+elem+'>('+val(value,elem+'[]')+');')];
        }
        locals.set(name,type(value));
        return [line('var '+id(name)+' = '+val(value)+';')];
    });
    if(n.type==='ReturnStatement')return [line(n.argument?'return '+val(n.argument,expected||undefined)+';':'return;')];
    if(n.type==='ExpressionStatement')return [line(val(n.expression)+';')];
    if(n.type==='IfStatement')return [line('if ('+val(n.test)+')'),...braced(n.consequent),...(n.alternate?[line('else'),...braced(n.alternate)]:[])];
    if(n.type==='ForOfStatement')return [line('foreach (var '+id(n.left.declarations[0].id.name)+' in '+val(n.right)+')'),...braced(n.body)];
    if(n.type==='ForStatement')return [line('for ('+statement(n.init,0)[0]+' '+val(n.test)+'; '+val(n.update)+')'),...braced(n.body)];
    throw new Error(`${fn} ${n.type}: ${raw.slice(n.start,n.end)}`);
}
function signature(n) {
    if(n.type==='RestElement')return 'params ArtSpec[] '+id(n.argument.name);
    if(n.type==='ObjectPattern')return 'ArtContext context';
    if(n.type==='Identifier') {
        if(n.name==='region')return fn==='sparks$3'?'double[]? region = null':'double[] region';
        return (named[n.name]??'double')+' '+id(n.name);
    }
    const name=n.left.name,type=named[name]??'double';
    return type+' '+id(name)+' = '+(n.right.type==='ObjectExpression'?'default':val(n.right));
}
function localFunction(name,n,depth) {
    locals.set(name,localRet[name]??'double');
    const rt=localRet[name]??'double',tab='    '.repeat(depth);
    const body=n.body.type==='BlockStatement'?'\n'+tab+'{\n'+statement(n.body,depth+1,rt).join('\n')+'\n'+tab+'}':' => '+val(n.body,rt)+';';
    return tab+rt+' '+id(name)+'('+n.params.map(signature).join(', ')+')'+body;
}
function compile(name,n) {
    fn=name;indices=0;lists=new Set();locals=new Map();
    const profile=lookup.get(name);
    raw=profile?'('+String(profile.lineArt)+')':code(n);
    const rt=ret[name]??'ArtSpec';
    const init=[];
    const params=n.params.map(p=> {
        if(p.type==='ObjectPattern')for(const q of p.properties)init.push(`        var ${id(q.value.name)} = context.${cap(q.key.name)};`);
        return signature(p);
    });
    if(profile&&raw.includes('build(context).beams')) {
        return `    private static ArtSpec ${method(name)}(ArtContext context, BeamPosition[] beamPositions) => LampsArt(context, beamPositions);`;
    }
    if(name==='caustic-drift')init.push('        const double count = 8d;');
    if(profile&&n.params.length===0)params.push('ArtContext context');
    const body=n.body.type==='BlockStatement'?statement(n.body,2,rt):['        return '+val(n.body,rt)+';'];
    return `    private static ${rt} ${method(name)}(${params.join(', ')})\n    {\n${[...init,...body].join('\n')}\n    }`;
}
const method=name=>cap(name.replace(/-([a-z])/g,(_,x)=>x.toUpperCase()));
// Keep generated constructor arguments and curve points readable in code review.
function wrapGeneratedLine(line) {
    if(line.length<=145)return line;
    let result='', column=0, quoted=false, escaped=false;
    const continuation=line.match(/^\s*/)[0]+'    ';
    for(const char of line) {
        result+=char;
        column++;
        if(char==='"'&&!escaped)quoted=!quoted;
        escaped=char==='\\'&&!escaped;
        if(!quoted && char===',' && column>=110) {
            result+='\n'+continuation;
            column=continuation.length;
        }
    }
    return result;
}
const content=[];
const arms=[];
for(const [name,node] of art) {
    if(skip.has(name))continue;
    if(node.type!=='ArrowFunctionExpression')throw new Error('unexpected declaration '+name);
    const profile=lookup.get(name);
    if(profile) arms.push(`        "${name}" => ${method(name)}(context${String(profile.lineArt).includes('build(context).beams')?', beams':''}),`);
    content.push(compile(name,node));
}
const generated=content.join('\n\n').split('\n').map(wrapGeneratedLine).join('\n');
fs.writeFileSync(process.argv[3], `// Generated by Build/FoliaNative/generate-lumiere-art.cjs from ${frozen}.\n#nullable enable\nusing System;\nusing System.Collections.Generic;\nusing System.Linq;\n\nnamespace WinExSpectrumTest.Effects.Folia;\n\ninternal static partial class FoliaLumiereArt\n{\n    internal static ArtSpec Build(string kind, ArtContext context, BeamPosition[] beams) => kind switch\n    {\n${arms.join('\n')}\n        _ => throw new ArgumentOutOfRangeException(nameof(kind)),\n    };\n\n${generated}\n}\n`);
