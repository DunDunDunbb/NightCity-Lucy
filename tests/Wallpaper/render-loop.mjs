// Optional developer export, never loaded in DunGlow. Sample only the
// packaged standalone demonstration after its wallpaper transition settles.
import fs from 'node:fs';
import { once } from 'node:events';
import { spawn } from 'node:child_process';
import { join } from 'node:path';
import assert from 'node:assert/strict';

export async function renderLoop({local,call,tick,size,dest,ffmpeg}){
  const fps=60;
  const total=fps*27;
  const out=join(dest,'DunGlow-Snow.mp4');
  await size(1920,1080);
  await tick();
  await local('document.fonts.ready.then(()=>true)');
  const seek=t=>local('document.getAnimations().filter(a=>a.animationName?.startsWith("dunglow-")).map(a=>{a.pause();a.currentTime='+t+';return a.animationName})');
  assert.equal((await seek(0)).length,5);
  await tick();
  const frame=async()=>Buffer.from((await call('Page.captureScreenshot',{format:'png',fromSurface:true,optimizeForSpeed:true})).data,'base64');
  const start=await frame();
  await seek(27000);await tick();
  assert(start.equals(await frame()),'loop endpoints');
  const child=spawn(ffmpeg,['-hide_banner','-loglevel','error','-y',
    '-framerate',String(fps),'-f','image2pipe','-vcodec','png','-i','pipe:0','-an',
    '-vf','scale=out_color_matrix=bt709:out_range=tv,format=yuv420p',
    '-c:v','libx264','-threads','4','-crf','15','-preset','fast',
    '-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709',
    '-movflags','+faststart','-metadata','title=DunGlow · 动态壁纸 · 本地示例',out],
    {windowsHide:true,stdio:['pipe','ignore','inherit']});
  const done=once(child,'close');
  let failure;child.stdin.on('error',e=>failure=e);
  try{
    for(let i=0;i<total;i++){
      if(failure)throw failure;
      assert.equal((await seek(i*1000/fps)).length,5);
      const shot=await frame();
      if(i===0)assert(shot.equals(start),'first frame');
      if(!child.stdin.write(shot))await once(child.stdin,'drain');
      if(i%120===0){
        console.log('Loop frames',i,'/',total);
        fs.writeFileSync(join(dest,'render-status.txt'),String(i)+'/'+total);
      }
    }
  }finally{child.stdin.end()}
  assert.equal((await done)[0],0);
  fs.writeFileSync(join(dest,'render-status.txt'),'1620/1620');
  console.log('Verified browser seam and rendered',out,fs.statSync(out).size,'bytes');
}
