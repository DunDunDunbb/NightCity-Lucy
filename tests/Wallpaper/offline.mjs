// Launch an empty, private headless test process. No user profile or application
// session is used. The C# side is compiled with WALL_TEST only for this test.
import fs from 'node:fs';
import { join,resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { spawn } from 'node:child_process';
import { setTimeout as delay } from 'node:timers/promises';
import assert from 'node:assert/strict';
import { once } from 'node:events';
import { createInterface } from 'node:readline';

const chrome = ['C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe','C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe'].find(x=>fs.existsSync(x));
if(!chrome) throw Error('Offline renderer test needs Chrome or Edge');
const shell=process.argv[2]==='--electron';
const demo=process.argv[2]==='--demo';
const demoArgs=process.argv.slice(3);
if(!demo&&process.argv.slice(2).some(arg=>arg==='--stage'||arg.startsWith('--stage=')))
  throw Error('Use --demo --stage <local build root or app directory>');
function previewPage(){
  let candidates=['app','work/w142/app','work/w141/app','work/w14/app'];
  const at=demoArgs.indexOf('--stage');
  if(at!==-1){
    const [,stage]=demoArgs.splice(at,2);
    if(!stage?.trim()||stage.startsWith('--'))throw Error('Missing directory after --stage');
    candidates=[stage,join(stage,'app')];
  }
  if(demoArgs.length&&(demoArgs[0]!=='--loop'||demoArgs.length>2||demoArgs[1]?.startsWith('--')))
    throw Error('Usage: --demo [--stage <directory>] [--loop [ffmpeg]]');
  for(const folder of candidates){
    const file=resolve(folder,'预览','应用背景.html');
    if(!/^[A-Za-z]:\\/.test(file)||file.slice(2).includes(':'))throw Error('Expected a local preview directory');
    if(!fs.statSync(file,{throwIfNoEntry:false})?.isFile())continue;
    if(fs.realpathSync.native(file).toLowerCase()!==file.toLowerCase())throw Error('Redirected preview path');
    console.log('Checking staged wallpaper HTML',file);
    return file;
  }
  throw Error(`No staged wallpaper HTML in ${candidates.join(', ')}`);
}
const fixture=shell?'app://-/index.html':pathToFileURL(demo?previewPage():resolve('tests/Wallpaper/Desk.html')).href;
const work = resolve('work/wall14/engine');
fs.mkdirSync(work,{recursive:true});
const profile=fs.mkdtempSync(join(work,'test-profile-'));
const dest=shell?join(work,'electron'):work;
fs.mkdirSync(dest,{recursive:true});
const chromeChild=spawn(shell?resolve('work/wall14/electron-fixture/v45.8.2/electron.exe'):chrome,shell?[
  '--no-first-run','--disable-background-networking','--user-data-dir='+profile,
  '--remote-debugging-address=127.0.0.1','--remote-debugging-port=0',resolve('tests/Wallpaper/electron-fixture.cjs')
]:['--headless=new','--no-first-run','--no-default-browser-check','--disable-gpu',
  '--no-proxy-server','--disable-background-networking','--disable-component-update','--disable-sync',
  '--disable-extensions','--disable-client-side-phishing-detection','--no-pings','--no-service-autorun',
  '--disable-default-apps','--disable-domain-reliability','--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE 127.0.0.1',
  '--disable-features=OptimizationHints,MediaRouter','--renderer-process-limit=2',
  '--user-data-dir='+profile,'--window-size=1633,871','--remote-debugging-port=0',
  '--remote-debugging-address=127.0.0.1',fixture],{windowsHide:true,stdio:'ignore'});
let sheet,ws,call;
async function waitFor(p,ms=16000){
  const limit=Date.now()+ms;
  while(Date.now()<limit){const out=await p();if(out)return out;await delay(75)}
  throw Error('Local fixture timed out');
}
async function timeout(p,ms=19000){
  let t;try{return await Promise.race([p,new Promise((_,reject)=>{t=setTimeout(()=>reject(Error('Timeout')),ms)})]);}finally{clearTimeout(t)}
}
try{
  let active=join(profile,'DevToolsActivePort');
  const port=await waitFor(()=>fs.existsSync(active)&&Number(fs.readFileSync(active,'utf8').split(/\r?\n/)[0]));
  assert(port>=1024&&port<=65535);
  console.log('Isolated renderer ready',shell?'Electron':'Chromium');
  const target=await waitFor(async()=>{
    const data=await (await fetch('http://127.0.0.1:'+port+'/json/list',{redirect:'error'})).json();
    return data.find(x=>x.type==='page'&&decodeURI(x.url).toLowerCase()===decodeURI(fixture).toLowerCase());
  });
  assert(/^[a-f0-9]+$/i.test(target.id));
  ws=new WebSocket('ws://127.0.0.1:'+port+'/devtools/page/'+target.id);
  await timeout(once(ws,'open'));
  console.log('Connected to Desk.html');
  let seq=0,styleEvents=0;const waiting=new Map();
  ws.onmessage=event=>{
    const {id,result,error,method}=JSON.parse(event.data);
    if(method==='CSS.styleSheetAdded'||method==='CSS.styleSheetRemoved')styleEvents++;
    if(!waiting.has(id))return;
    const {resolve,reject}=waiting.get(id);waiting.delete(id);
    if(error)reject(Error(error.message));else resolve(result);
  };
  call=(method,params={})=>timeout(new Promise((resolve,reject)=>{
    waiting.set(++seq,{resolve,reject});ws.send(JSON.stringify({id:seq,method,params}))
  })).catch(err=>{throw Error(method+': '+err.message)});
  // Only assertions on our own static HTML. No evaluation facility is shipped.
  const local=async expression=>{
    const r=await call('Runtime.evaluate',{expression,awaitPromise:true,returnByValue:true});
    if(r.exceptionDetails)throw Error(r.exceptionDetails.exception?.description||r.exceptionDetails.text);
    return r.result.value;
  };
  await waitFor(()=>local('typeof window.fixture==="function"'));
  console.log('Desk DOM ready');
  await call('Emulation.setEmulatedMedia',{features:[{name:'prefers-reduced-motion',value:'reduce'}]});
  const size=async(width,height,deviceScaleFactor=1)=>call('Emulation.setDeviceMetricsOverride',{width,height,deviceScaleFactor,mobile:false});
  const tick=()=>local('new Promise(done=>{setTimeout(()=>done(true),110);requestAnimationFrame(()=>requestAnimationFrame(()=>done(true)))})');
  const shot=async(name,save=true)=>{
    await tick();await delay(180);
    const bytes=Buffer.from((await call('Page.captureScreenshot',{format:'png',fromSurface:true})).data,'base64');
    if(save)fs.writeFileSync(join(dest,name+'.png'),bytes);
    return bytes;
  };
  await size(1633,871);
  const weather=()=>local('[getComputedStyle(document.body,"::after"),getComputedStyle(document.getElementById("root"),"::before")].map(x=>[x.content,x.backgroundImage.includes("data:image/png"),x.zIndex,x.pointerEvents,x.animationName,Number(x.opacity),x.transform])');
  const quiet=async()=>assert((await weather()).every(s=>s[0]==='none'),'snow hidden');
  const moving=async()=>{
    const layers=await weather();
    for(const [i,x] of layers.entries()){
      assert.deepEqual(x.slice(0,4),['""',true,'-1','none'],'behind text');
      assert(x[4].includes(i?'dunglow-far-14':'dunglow-near-14'));
    }
    return layers;
  };
  if(demo){
    const active=()=>local('getComputedStyle(document.body,"::before").backgroundImage.includes("data:image/png")');
    const hit=id=>local('document.getElementById('+JSON.stringify(id)+').click()');
    assert(await active());await shot('interactive');
    await quiet();
    assert(await local('document.querySelector("#drift").disabled'));
    await call('Emulation.setEmulatedMedia',{features:[{name:'prefers-reduced-motion',value:'no-preference'}]});
    await delay(600);
    await moving();
    if(demoArgs[0]==='--loop'){
      const {renderLoop}=await import('./render-loop.mjs');
      await renderLoop({local,call,tick,size,dest,ffmpeg:demoArgs[1]||'ffmpeg'});
    }
    await hit('drift');await tick();await quiet();
    assert.equal(await local('getComputedStyle(document.body,"::before").animationName'),'none');
    await hit('drift');await delay(560);await moving();
    await hit('compare');assert(!await active());
    await hit('chat');assert(!await active());
    await hit('compare');assert(await active());
    await hit('theme');await tick();await delay(550);
    assert((await moving()).every(x=>Math.abs(x[5]-.17*.83*.94)<.002),'reduced bright flakes while reading');
    assert(Math.abs(await local('Number(getComputedStyle(document.body,"::before").opacity)')-.17*.83)<.001);
    await hit('settings');assert(!await active());
    await hit('back');assert(await active());
    for(const w of [580,420,360,320]){
      await size(w,760);
      await tick();
      assert(await local('document.documentElement.scrollWidth<=innerWidth'));
      assert(await local('getComputedStyle(document.querySelector(".test-label"),"::after").content.includes("示例")'),'preview marked at '+w);
      assert(await local('document.querySelector("#theme").getBoundingClientRect().right<=innerWidth+1'),'controls fit '+w);
    }
    assert(await local('!performance.getEntriesByType("resource").some(x=>/^https?:/.test(x.name))'));
    console.log('PASS shipped HTML, theme toggle, navigation, local-only');
  }else{
  await local('window.fixture("home",false,true);document.fonts.ready.then(()=>true)');
  await shot('first-paint',false);
  const prior=await shot('base');
  await local('fixture("chat",false,true)');const priorChat=await shot('base-chat');
  const metric='[...document.querySelectorAll("#editor,#sampleCode,#markdown,#sideHome,#composerChrome,#answer code b")].map(e=>{const s=getComputedStyle(e),b=e.getBoundingClientRect();return [s.color,s.fontFamily,s.fontSize,s.fontWeight,s.lineHeight,s.pointerEvents,b.x,b.y,b.width,b.height]})';
  const before=await local(metric);
  await local('fixture("home",false,true)');
  const boot=()=>spawn(join(work,'SheetChecks.exe'),[String(chromeChild.pid),String(port),...(shell?['test-shell',String(process.pid)]:[])],{windowsHide:true,stdio:['pipe','pipe','inherit']});
  sheet=boot();
  const line=createInterface({input:sheet.stdout})[Symbol.asyncIterator]();
  const expect=async s=>{
    const next=await timeout(line.next(),23000);
    assert.equal(next.value,'TEST-'+s,'C# transport for '+s);
  };
  const ask=async s=>{sheet.stdin.write(s+'\n');await expect(s)};
  const css='(()=>{const v=getComputedStyle(document.body,"::before");return [v.zIndex,v.opacity,v.pointerEvents,v.backgroundImage.includes("data:image/png;base64,"),v.backgroundPosition,v.animationName]})()';
  // Only reload the private Desk.html fixture. A frame ID may remain stable
  // through reload, so wait for a new loader and a fully initialized page.
  const reloadFixture=async()=>{
    const rootFrame=async()=>(await call('Page.getFrameTree')).frameTree.frame;
    const old=await rootFrame();
    assert(old.loaderId&&decodeURI(old.url)===decodeURI(fixture));
    await call('Page.reload',{ignoreCache:true});
    await waitFor(async()=>{
      const frame=await rootFrame();
      return frame.loaderId&&frame.loaderId!==old.loaderId&&decodeURI(frame.url)===decodeURI(fixture);
    },7000);
    await waitFor(()=>local('document.readyState==="complete" && typeof window.fixture==="function"'),4000);
    await local('fixture("home",false,true);document.fonts.ready.then(()=>true)');
    await tick();
    assert.equal((await local(css))[3],false,'fresh fixture has no wallpaper');
  };
  await expect('attached');
  await reloadFixture();
  sheet.stdin.write('handoff\n');
  await expect('APPLIED');
  console.log('PASS first handoff after reload, private stylesheet and exact readback');
  await tick();console.log('home',await local(css));
  const home=await shot('home');assert(!home.equals(prior));
  assert.deepEqual((await local(css)).slice(0,4),['-1','0.36','none',true]);
  // Exercise the old idle notification backlog using this local test page only.
  await call('DOM.enable');await call('CSS.enable');
  const startEvents=styleEvents;
  await local(`(async()=>{for(let k=0;k<16;k++){
    const styles=[];
    for(let i=0;i<110;i++){
      const s=document.createElement('style');s.textContent='.local-test-'+k+'-'+i+'{color:red}';
      document.head.append(s);styles.push(s);
    }
    getComputedStyle(document.body).color;await new Promise(r=>setTimeout(r,12));
    for(const s of styles)s.remove();
    getComputedStyle(document.body).color;await new Promise(r=>setTimeout(r,12));
  }return true;})()`);
  await waitFor(()=>styleEvents-startEvents>=3520,4000);
  await ask('clear');await tick();assert.equal((await local(css))[3],false);
  await ask('apply');await tick();assert.equal((await local(css))[3],true);
  console.log('PASS clear and reapply after',styleEvents-startEvents,'stylesheet notifications');
  await local('fixture("chat",false,true)');
  await tick();
  assert.deepEqual(before,await local(metric));
  assert.equal((await local(css))[1],'0.17');
  const chat=await shot('chat');assert(!chat.equals(priorChat));
  await local('fixture("settings",false,true)');
  const settings=await shot('settings');
  assert.equal((await local(css))[3],false);
  {
    const tests=fs.readFileSync('tests/Wallpaper/Verify.js','utf8');
    const issues=await local('(async()=>{'+tests+'\nreturn await window.verifyDunGlow()})()');
    assert.deepEqual(issues,[]);
    console.log('PASS local states, focus, typing, scrolling, route changes');
  }
  for(const [name,w,h,dpr,page,light,side] of [
    ['wide-4k',1920,1080,2,'home',false,true],
    ['chat-light',1366,768,1,'chat',true,true],
    ['narrow',704,910,1.25,'chat',false,false],
    ['compact',912,660,1,'home',true,false]]){
    await size(w,h,dpr);await local('fixture('+[JSON.stringify(page),light,side].join(',')+')');
    const s=await shot(name);
    assert(s.length>13000);assert.equal((await local(css))[3],true);
    console.log('PASS',name,s.length);
  }
  await size(1633,871);await local('fixture("home",false,true)');
  await ask('motion');await tick();
  await quiet();
  let m=await local(css);assert.equal(m[1],'0.45');assert(m[4].includes('78% 40%'));assert.equal(m[5],'none');
  await call('Emulation.setEmulatedMedia',{features:[{name:'prefers-reduced-motion',value:'no-preference'}]});
  await tick();
  assert.equal((await local(css))[5],'dunglow-sky-14');
  await delay(540);
  const positions=await moving();
  await delay(190);
  assert((await moving()).every((x,i)=>x[6]!==positions[i][6]),'both layers travel');
  const freeze=async time=>local('document.getAnimations().filter(a=>a.animationName?.startsWith("dunglow-")).map(a=>{a.pause();a.currentTime='+time+';return a.animationName})');
  assert.equal((await freeze(0)).length,5,'one sky and two falling, drifting layers');
  const first=await shot('snow-start');
  await freeze(9000);const later=await shot('snow-motion');
  assert(!later.equals(first),'motion must change the image');
  await freeze(27000);const loop=await shot('snow-loop');
  assert(loop.equals(first),'motion must wrap without a jump');
  await local('fixture("chat",false,true)');await delay(560);
  assert((await moving()).every(x=>Math.abs(x[5]-.45*.94)<.002),'manual brightness follows profile');
  assert.deepEqual(await local(metric),before,'motion changed text or geometry');
  await local('fixture("settings",false,true)');await quiet();
  await local('fixture("home",false,true)');
  console.log('PASS two falling layers, pointer safety, unchanged text, exact 27s loop, settings');
  await ask('gif');await delay(600);await quiet();
  const isGif=()=>local('getComputedStyle(document.body,"::before").backgroundImage.includes("data:image/gif;base64,")');
  assert(await isGif(),'custom animation takes the place of the sky');
  assert.equal((await local(css))[5],'none');
  const sample=async()=> (await call('Page.captureScreenshot',{format:'png',clip:{x:1200,y:170,width:100,height:100,scale:1}})).data;
  const pixels=new Set();
  for(let i=0;i<15&&pixels.size<3;i++){pixels.add(await sample());await delay(45)}
  assert.equal(pixels.size,3,'three visible GIF frames');
  await call('Emulation.setEmulatedMedia',{features:[{name:'prefers-reduced-motion',value:'reduce'}]});
  await tick();assert(!await isGif());assert.equal((await local(css))[3],true);
  const poster=await sample();await delay(150);
  assert(pixels.has(poster)&&poster===await sample(),'stable still matches a clip frame');
  console.log('PASS native GIF animation, three distinct rendered frames, reduced-motion poster');
  await call('Emulation.setEmulatedMedia',{features:[{name:'forced-colors',value:'active'}]});
  await tick();assert.equal((await local(css))[3],false);await quiet();
  await call('Emulation.setEmulatedMedia',{features:[{name:'prefers-reduced-motion',value:'reduce'}]});
  await ask('apply');await tick();
  assert.equal((await local(css))[1],'0.36');
  await ask('clear');await tick();
  assert.equal((await local(css))[3],false);
  await ask('unconfirmed');await tick();
  assert.equal((await local(css))[3],true);
  await ask('clear');await tick();
  assert.equal((await local(css))[3],false);
  console.log('PASS removing a sheet after successful write with failed readback');
  await ask('one-sheet');
  await ask('apply');await tick();
  await reloadFixture();
  await ask('clear');await ask('one-sheet');
  assert.equal((await local(css))[3],false,'clear after a reload creates no new sheet');
  await ask('apply');await tick();
  assert.equal((await local(css))[3],true,'apply binds to the new fixture document');
  await ask('motion');await tick();
  assert.equal((await local(css))[1],'0.45','updates go to the current document');
  await ask('clear');await tick();await ask('two-sheets');
  assert.equal((await local(css))[3],false,'new sheet can be removed');
  console.log('PASS document reload, same-document reuse, update and exact removal');
  await local('fixture("home",false,true)');
  assert((await shot('restored')).equals(prior),'Home restoration changed a pixel');
  await local('fixture("chat",false,true)');
  assert((await shot('restored-chat',false)).equals(priorChat),'Chat restoration changed a pixel');
  await local('fixture("settings",false,true)');
  assert((await shot('restored-settings',false)).equals(settings),'Settings changed a pixel');
  console.log('PASS update, reduced motion, contrast, exact home, chat and settings PNG restoration');
  await local('fixture("home",false,true)');
  await call('Emulation.setEmulatedMedia',{features:[{name:'prefers-reduced-motion',value:'no-preference'}]});
  await ask('expired');assert.equal((await local(css))[3],false);
  await ask('hold');
  assert((await shot('held',false)).equals(prior),'Theme interfered with the initial mark');
  await local('window.fadeSamples=[];window.samplePaper=function(){if(window.fadeSamples.length>300)return;const x=getComputedStyle(document.body,"::before");if(x.content!=="none")window.fadeSamples.push(Number(x.opacity));requestAnimationFrame(window.samplePaper)};window.samplePaper()');
  await ask('release');
  await delay(660);
  const ramp=await local('window.fadeSamples.slice()');
  console.log('Opening samples',ramp.length,ramp.slice(0,5),ramp.at(-1));
  assert(ramp.some(x=>x>0&&x<.35)&&Math.abs(ramp.at(-1)-.36)<.001,'Continuous reveal after release');
  assert(ramp.every((x,i)=>!i||x+.002>=ramp[i-1]),'Opacity must not reverse');
  await local('fixture("chat",false,true)');
  await delay(590);assert.equal((await local(css))[1],'0.17');
  await local('fixture("home",false,true)');
  await delay(590);assert.equal((await local(css))[1],'0.36');
  console.log('PASS pending, timeout, real CSS fade and route brightness');
  sheet.stdin.end('quit\n');
  assert.equal((await timeout(once(sheet,'exit')))[0],0);
  await delay(320);
  console.log('Sheet after connection close',await local(css));
  }
}finally{
  if(sheet && sheet.exitCode===null)sheet.stdin.end();
  if(ws?.readyState===1 && call){try{await timeout(call('Browser.close'),1000)}catch{}}
  ws?.close();
  if(chromeChild.exitCode===null){
    try{await timeout(once(chromeChild,'exit'),4500)}catch{chromeChild.kill();}
  }
  // Only the exact random scratch profile created by this invocation is eligible.
  if(fs.existsSync(profile)&&fs.realpathSync(profile)===profile&&profile.startsWith(work+'\\test-profile-')&&/\\test-profile-[a-z0-9]{6}$/i.test(profile)){
    try{fs.rmSync(profile,{recursive:true,maxRetries:4,retryDelay:200})}catch{console.warn('Fixture profile still in use')}
  }
}
