// Only our local HTML and the CSS test's embedded image may load.
const { app, BrowserWindow, protocol, session } = require('electron');
const path=require('node:path');
const fs=require('node:fs');
const dir=path.resolve('work/wall14/engine');
const profile=app.commandLine.getSwitchValue('user-data-dir');
if(path.dirname(profile)!==dir || !/^test-profile-[0-9a-z]+$/i.test(path.basename(profile)))
  throw Error('Use the test launcher');
app.setPath('userData',profile);
app.setAppUserModelId('DunGlow.WallpaperFixture');
app.commandLine.appendSwitch('disable-background-networking');
protocol.registerSchemesAsPrivileged([{scheme:'app',privileges:{standard:true,secure:true}}]);
const page='app://-/index.html';
let win;
const timeout=setTimeout(()=>app.quit(),90000);
app.whenReady().then(async()=>{
  session.defaultSession.setPermissionRequestHandler((_win,_permission,cb)=>cb(false));
  session.defaultSession.webRequest.onBeforeRequest((details,cb)=>cb({cancel:!(details.url===page||details.url.startsWith('data:')||details.url==='about:blank')}));
  protocol.handle('app',async req=>{
    if(req.url!==page)return new Response('Missing',{status:404});
    return new Response(fs.readFileSync(path.join(__dirname,'Desk.html')),{
      headers:{'Content-Type':'text/html; charset=utf-8',
        'Content-Security-Policy':"default-src 'none'; img-src data:; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'none'; base-uri 'none'; object-src 'none'"}
    });
  });
  win=new BrowserWindow({width:1633,height:871,show:false,skipTaskbar:true,
      webPreferences:{sandbox:true,contextIsolation:true,nodeIntegration:false,backgroundThrottling:false,offscreen:true}});
  win.webContents.setWindowOpenHandler(()=>({action:'deny'}));
  win.webContents.on('will-navigate',e=>e.preventDefault());
  await win.loadURL(page);
});
app.on('window-all-closed',()=>app.quit());
app.on('before-quit',()=>clearTimeout(timeout));
