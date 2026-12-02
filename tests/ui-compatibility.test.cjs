const fs=require('fs'),path=require('path'),assert=require('assert'),vm=require('vm');
const ts=require('../ui/node_modules/typescript');
const root=path.join(__dirname,'..');
const langDir=path.join(root,'lang');
const readLanguage=locale=>JSON.parse(fs.readFileSync(path.join(langDir,locale+'.json'),'utf8'));
const base=readLanguage('en-US');
const placeholders=text=>(text.match(/\{\w+\}/g)||[]).sort();
const localeSource=fs.readFileSync(path.join(root,'src/Locale.cs'),'utf8');
const languages=[...localeSource.matchAll(/\{"([A-Za-z]+-[A-Za-z]+)","/g)].map(match=>match[1]);
assert(languages.includes('en-US')&&languages.includes('ko-KR'));
assert.deepStrictEqual(languages.slice().sort(),fs.readdirSync(langDir).filter(f=>f.endsWith('.json')).map(f=>f.slice(0,-5)).sort());
const keys=new Set();
const prefixes=new Set(['AP.','AP.Step.','AP.Snap.','AP.UI.Tab.','AP.Network.','AP.CornerMode.','AP.BuildingPattern.','AP.Zone.','AP.Kind.','AP.TreePlacement','AP.TreeAge','AP.Tower.Rule.','AP.Tower.','AP.Option.','AP.Desc.']);
for(const folder of ['ui/src','src'])for(const name of fs.readdirSync(path.join(root,folder))){
 if(!/\.(tsx?|cs)$/.test(name))continue;
 const source=fs.readFileSync(path.join(root,folder,name),'utf8');
 for(const match of source.matchAll(/["'](AP\.[A-Za-z0-9_.]*)["']/g)){
  const key=match[1];if(!prefixes.has(key))keys.add(key);
 }
 if(folder==='ui/src')for(const match of source.matchAll(/action\('([^']+)'/g))keys.add('AP.'+match[1]);
}
for(const [prefix,values] of [['AP.TreePlacement',[0,1,2]],['AP.TreeAge',[0,1,2,3]],['AP.Network.',['main','aisle','pedestrian']],['AP.UI.Tab.',['assets','rules','summary','saved']]])for(const value of values)keys.add(prefix+value);
for(const locale of languages){
 const lang=readLanguage(locale);
 assert.deepStrictEqual(Object.keys(lang).sort(),Object.keys(base).sort(),locale+' dictionary mismatch');
 for(const key of new Set([...keys,...Object.keys(base)])){
  const text=lang[key],context=locale+' '+key;
  assert(typeof text==='string'&&text.trim()&&text!==key,context);
  assert.deepStrictEqual(placeholders(text),placeholders(base[key]),context);
  assert(!/[�⁇]|XNUMX|<unk>/.test(text),context+' broken text');
 }
 assert.equal(lang['AP.TextDirection'],['ar-SA','arz-EG','ur-PK'].includes(locale)?'rtl':'ltr');
}
const runtime=ts.transpileModule(fs.readFileSync(path.join(root,'ui/src/runtime.ts'),'utf8'),{compilerOptions:{module:ts.ModuleKind.CommonJS}}).outputText;
for(const perf of [undefined,{}, {now:()=>123}]){
 const context={exports:{},performance:perf,Date:{now:()=>456}};vm.runInNewContext(runtime,context);
 assert.equal(context.exports.uiNow(),perf&&perf.now?123:456);
}
const asset=ts.transpileModule(fs.readFileSync(path.join(root,'ui/src/asset-name.ts'),'utf8'),{compilerOptions:{module:ts.ModuleKind.CommonJS}}).outputText;
const context={exports:{},Intl:undefined};vm.runInNewContext(asset,context);
assert(context.exports.assetMatches({Id:'Road10',Name:'아파트 A'},'아파트'));
assert(context.exports.assetMatches({Id:'Road10',Name:'아파트 A'},'ROAD'));
assert.equal(context.exports.assetName({Id:'x',Name:'Fallback'},()=>null),'Fallback');
console.log(`PASS ${keys.size} UI/backend translation keys in ${languages.length} languages; clock fallbacks and asset search without Intl`);
const panelSource=fs.readFileSync(path.join(root,'ui/src/index.tsx'),'utf8');
const jsx=ts.createSourceFile('index.tsx',panelSource,ts.ScriptTarget.Latest,true,ts.ScriptKind.TSX);
const diagram=jsx.statements.find(n=>ts.isFunctionDeclaration(n)&&n.name?.text==='DimensionDiagram');
let captionCount=0;
function checkCaption(n){
 if(ts.isJsxElement(n)&&n.openingElement.tagName.getText(jsx)==='span'){
  captionCount++;
  assert(n.children.length===1&&ts.isJsxExpression(n.children[0]),'Diagram caption must have one React text child');
 }
 ts.forEachChild(n,checkCaption);
}
checkCaption(diagram);assert(captionCount>0,'Missing diagram caption');
