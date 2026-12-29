import {build} from 'esbuild';
import fs from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {createHash} from 'node:crypto';
import {execFileSync} from 'node:child_process';
const [sourceArg,outArg,...selected]=process.argv.slice(2);
if(!sourceArg||!outArg)throw Error('usage: node build.mjs UPSTREAM OUTPUT [zone ...]');
const source=path.resolve(sourceArg), out=path.resolve(outArg), here=path.dirname(fileURLToPath(import.meta.url));
const pin='3b179f895b994fdd7c40fb3643b0b7dd1778b68d';
if(execFileSync('git',['-C',source,'rev-parse','HEAD'],{encoding:'utf8'}).trim()!==pin)throw Error('upstream revision mismatch');
const data=path.join(source,'ui/raidboss/data');
const walk=async dir=> (await Promise.all((await fs.readdir(dir,{withFileTypes:true})).map(e=>e.isDirectory()?walk(path.join(dir,e.name)):path.join(dir,e.name)))).flat();
const all=(await walk(data)).sort();
const ids=Object.fromEntries([... (await fs.readFile(path.join(source,'resources/zone_id.ts'),'utf8')).matchAll(/'([^']+)':\s*(\d+),/g)].map(m=>[m[1],Number(m[2])]));
const groups=new Map(), global=[];
for(const file of all.filter(f=>f.endsWith('.ts'))){
 const body=await fs.readFile(file,'utf8');
 const match=body.match(/\bzoneId:\s*(ZoneId\.\w+|\[[\s\S]*?\])/);
 if(!match)throw Error('unrecognized zone declaration '+file);
 const names=[...match[1].matchAll(/ZoneId\.(\w+)/g)].map(m=>m[1]);
 if(names.includes('MatchAll')){global.push(file);continue;}
 for(const name of names){const id=ids[name];if(!id)throw Error('unknown zone '+name);if(!groups.has(id))groups.set(id,[]);groups.get(id).push(file);}
}
await fs.mkdir(out,{recursive:true});
const hashes={};
const zones=[...groups.keys()].filter(z=>!selected.length||selected.includes(String(z))).sort((a,b)=>a-b);
for(const zone of zones){
 const ts=[...new Set([...global,...groups.get(zone)])];
 const dirs=new Set(ts.map(p=>path.dirname(p)));
 const files=[...ts,...all.filter(f=>f.endsWith('.txt')&&!f.endsWith('_manifest.txt')&&dirs.has(path.dirname(f)))];
 const imports=files.map((f,i)=>`import m${i} from ${JSON.stringify(f)};`).join('\n');
 const entries=files.map((f,i)=>`${JSON.stringify(path.relative(data,f).replaceAll('\\','/'))}:m${i}`).join(',');
 await build({entryPoints:[path.join(here,'host.ts')],bundle:true,platform:'neutral',mainFields:['module','main'],format:'iife',target:'es2022',minify:true,legalComments:'inline',logOverride:{'direct-eval':'silent'},outfile:path.join(out,`${zone}.js`),loader:{'.txt':'text'},nodePaths:[path.join(here,'node_modules')],plugins:[{name:'pinned-upstream',setup(b){b.onResolve({filter:/^upstream\//},args=>({path:path.join(source,args.path.slice(9))+(args.path.endsWith('.ts')?'':'.ts')}));b.onResolve({filter:/^fantasia-zone-files$/},()=>({path:'files',namespace:'fantasia'}));b.onLoad({filter:/.*/,namespace:'fantasia'},()=>({contents:`${imports}\nexport default {${entries}};`,loader:'ts',resolveDir:source}));}}]});
 hashes[zone]=createHash('sha256').update(await fs.readFile(path.join(out,`${zone}.js`))).digest('hex');
}
await fs.copyFile(path.join(source,'LICENSE'),path.join(out,'CACTBOT-LICENSE.txt'));
await fs.writeFile(path.join(out,'manifest.json'),JSON.stringify({revision:pin,zones,hashes},null,2));
console.log(`Built ${zones.length} zone bundles from ${pin}`);
