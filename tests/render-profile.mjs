import { spawn } from "node:child_process";
import { readFileSync, writeFileSync } from "node:fs";
import { pathToFileURL } from "node:url";
import { resolve, join } from "node:path";

const root = resolve(process.argv[2]), chrome = process.argv[3];
const states = JSON.parse(readFileSync(join(root,"profile-states.json"),"utf8"));
const browser = spawn(chrome,["--headless=new","--disable-gpu","--disable-extensions","--disable-background-networking",
 "--disable-component-update","--no-first-run","--no-default-browser-check","--remote-debugging-pipe",
 "--user-data-dir="+join(root,"isolated","headless-chromium")],{stdio:["ignore","ignore","ignore","pipe","pipe"],windowsHide:true});
let id = 0, buffer = "";
const pending = new Map(), problems = [];
const ready = setTimeout(() => {
 console.error("Timed out in the local headless browser");
 browser.kill();
 process.exitCode = 1;
},30000);
browser.stdio[4].on("data", chunk => {
 buffer += chunk.toString("utf8");
 let end;
 while ((end=buffer.indexOf("\0"))>=0) {
  const message=JSON.parse(buffer.slice(0,end));buffer=buffer.slice(end+1);
  if (message.id) {
   const task=pending.get(message.id);if(!task)continue;pending.delete(message.id);
   message.error?task.reject(new Error(JSON.stringify(message.error))):task.resolve(message.result);
  } else if (message.method === "Runtime.exceptionThrown") problems.push(message.params.exceptionDetails);
  else if (message.method === "Network.requestWillBeSent" && !/^(file:|about:)/.test(message.params.request.url))
   problems.push(message.params.request.url);
 }
});
browser.on("exit",()=>{for(const task of pending.values())task.reject(new Error("Headless Chrome exited"));});
function send(method,params = {},sessionId) {
 return new Promise((resolve,reject)=>{
  const request={id:++id,method,params,sessionId};pending.set(id,{resolve,reject});
  browser.stdio[3].write(JSON.stringify(request)+"\0");
 });
}
function check(condition,label){if(!condition)throw new Error(label);}
let count=0;
try {
 const {targetId}=await send("Target.createTarget",{url:"about:blank"});
 const {sessionId}=await send("Target.attachToTarget",{targetId,flatten:true});
 const page=(method,params={})=>send(method,params,sessionId);
 const script=async expression=>{
  const value=await page("Runtime.evaluate",{expression,returnByValue:true,awaitPromise:true});
  if(value.exceptionDetails)throw new Error(JSON.stringify(value.exceptionDetails));
  return value.result.value;
 };
 await page("Page.enable");await page("Runtime.enable");await page("Network.enable");
 await page("Page.addScriptToEvaluateOnNewDocument",{source:`
   window.evidence = ${JSON.stringify(states)};
   const listeners = [];
   window.messages = [];
   window.sendEvidence = tab => listeners.forEach(listener => listener({data:window.evidence[tab]}));
   window.chrome.webview = {
    addEventListener:(kind,fn)=>{if(kind==="message")listeners.push(fn);},
    postMessage:message=>{
     window.messages.push(message);
     if(message.action==="ready")window.sendEvidence("overview");
     if(message.action==="scope"&&window.evidence[message.tab])window.sendEvidence(message.tab);
    }
   };
  `});
 const resize=async (width,height,deviceScaleFactor=1)=>page("Emulation.setDeviceMetricsOverride",{width,height,deviceScaleFactor,mobile:false});
 const render=async()=>script("Promise.all([document.fonts.ready, ...Array.from(document.images).map(image=>image.decode().catch(()=>null))]).then(()=>true)");
 const capture=async name=>{
  const screenshot=await page("Page.captureScreenshot",{format:"png",fromSurface:true});
  writeFileSync(join(root,name+".png"),Buffer.from(screenshot.data,"base64"));count++;
 };
 await resize(1320,1080);
 const loaded=await page("Page.navigate",{url:pathToFileURL(join(root,"index.html")).href});
 check(!loaded.errorText,"profile document navigation");
 for(let i=0;i<60;i++){
  if(await script("!!document.querySelector('#player-name')"))break;
  await new Promise(resolve=>setTimeout(resolve,85));
 }
 await render();
 check(await script("document.querySelector('#player-name').textContent==='Ranked Profile' && document.querySelector('img.key-art').naturalWidth > 0"),"real player header and artwork render");
 await capture("player-profile");
 for(const [index,tab] of ["overview","heroes","playstyle","matchups","laning","history"].entries()){
  await script(`document.querySelectorAll('#tabs button')[${index}].click()`);
  await render();
  check(await script("document.querySelector('#content').textContent.length>170"),tab+" content visible");
  if (tab==="heroes"||tab==="laning")check(await script("document.querySelectorAll('svg.chart circle').length>1"),tab+" real points rendered");
  if (tab==="laning")check(await script("Array.from(document.querySelectorAll('.chart text')).some(node=>node.textContent==='5:00') && document.querySelector('#content').textContent.includes('Last 50 matches')"),"exact checkpoints and 50/10 filter shown");
  await capture(tab==="history"?"profile-history":tab);
 }
 await script("window.sendEvidence('heroes'); window.scrollTo(0,document.querySelectorAll('svg.chart')[1].getBoundingClientRect().top-130)");
 await render();await capture("heroes-economy");
 await script("window.sendEvidence('matchups'); window.scrollTo(0,Array.from(document.querySelectorAll('h3')).find(x=>x.innerText.startsWith('Global')).getBoundingClientRect().top-100)");
 await render();await capture("matchups-global");
 await script("window.sendEvidence('overview')");
 for(const [width,height,scale] of [[650,650,1],[900,720,1.25],[1280,720,1],[1920,1080,1.5],[1920,1080,1.75],[2560,1440,2]]){
  await resize(width,height,scale);
  for(const tab of ["overview","heroes","playstyle","matchups","laning","history"]){
   await script(`window.sendEvidence(${JSON.stringify(tab)})`);
   check(await script("document.documentElement.scrollWidth <= innerWidth + 2"),tab+" overflow at "+width+"x"+height+" scale "+scale);
  }
 }
 await resize(1320,1080);
 await script("window.sendEvidence('matchups'); const field=document.querySelector('.search-field'); field.value='No such hero 🤖'; field.dispatchEvent(new Event('input'))");
 check(await script("document.querySelector('.opponent-list .matchup')===null"),"matchup search filters visible rows");
 await script("window.sendEvidence('heroes'); document.querySelector('.chart .datum').focus()");
 check(await script("!document.querySelector('.chart-reading').hidden"),"chart tooltip available for keyboard focus");
 const metrics=await script(`(() => {
  const chart = document.querySelector("svg.chart");
  const start = performance.now();
  for (let i=0;i<50;i++) window.sendEvidence("heroes");
  return { elapsed:performance.now()-start, reused:chart===document.querySelector("svg.chart") };
 })()`);
 check(metrics.reused,"unchanged payloads keep the existing chart DOM");
 console.log("50 unchanged profile messages (headless dispatch) in "+metrics.elapsed.toFixed(1)+" ms; same chart DOM");
 await script("window.sendEvidence('notes')");
 await render();
 check(await script("document.querySelector('dialog').open && document.querySelectorAll('.note-tag').length===2"),"existing note and colored tags render");
 await capture("note-editor");
 await script("document.querySelector('.note-text').value='Unsaved 🧪'; document.querySelector('dialog').dispatchEvent(new Event('cancel',{cancelable:true}))");
 check(await script("!document.querySelector('.note-confirm').hidden && document.querySelector('.note-confirm button.primary')!==null"),"cannot silently dismiss a dirty note");
 await script("document.querySelector('.note-confirm button').click(); document.querySelector('.note-dialog .note-section button.quiet').click()");
 check(await script("!document.querySelector('.note-editor').hidden && document.querySelectorAll('.note-color').length>=8"),"tag editor and palette are keyboard reachable");
 await capture("note-editor-palette");
 await script("window.sendEvidence('empty')");
 for(const state of ["empty","api-error","loading"]){
  await script(`window.sendEvidence(${JSON.stringify(state)})`);
  check(await script("!document.querySelector('dialog').open && !!document.querySelector('.empty-state')"),state+" uses an explicit empty or unavailable surface");
  if(state==="loading")check(await script("document.querySelectorAll('.skeleton').length===4"),"skeleton holds content shape");
  if(state==="api-error"){
   await script("document.querySelector('.empty-state button').click()");
   check(await script("window.messages.at(-1).action==='retryDetails'"),"error retry uses existing host action");
  }
  await capture(state);
 }
 await resize(650,650,1.25);
 await script("window.evidence.overview.name='ТестовоеИмяОченьДлинноеТестовоеИмяОченьДлинное✨👩‍💻'.repeat(5); window.sendEvidence('overview')");
 check(await script("document.documentElement.scrollWidth<=innerWidth+2 && document.querySelector('#player-name').textContent.includes('👩‍💻')"),"long Cyrillic nick with emoji fits narrow view");
 await capture("long-name");
 await resize(1320,1080);
 await script("window.evidence.overview.name='Ranked Profile'; window.evidence.overview.language='ru'; window.sendEvidence('overview')");
 check(await script("document.documentElement.lang==='ru' && document.querySelector('#tabs [aria-current]').textContent==='Обзор'"),"Russian locale");
 await capture("overview-ru");
 for(const [tab,caption] of [["playstyle","Игровой стиль"],["matchups","Личные матчапы"],["laning","Игра на линии"],["history","Завершённые матчи"],["notes","Личная заметка"]]){
  await script(`window.evidence[${JSON.stringify(tab)}].language='ru'; window.sendEvidence(${JSON.stringify(tab)})`);
  check(await script(`document.body.innerText.includes(${JSON.stringify(caption)})`),tab+" translated content");
  await render();await capture(tab+"-ru");
 }
  check(await script("!document.body.innerText.includes('n=')"),"no technical sample-size notation");
 check(problems.length===0,"No external requests or JS errors: "+JSON.stringify(problems));
 console.log("PASS: 6 profile sections, 6 viewport/DPI combinations, real charts, RU switch, no external page requests, "+count+" screenshots");
 await send("Browser.close");
} finally {clearTimeout(ready);browser.kill();}
