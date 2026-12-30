// Offline preview created at build time. Uses only the bundled artwork and the
// synthetic fixture. No personal profile, current conversation or window title.
using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using DunGlow.Wallpaper;
internal static class WallPreview {
    [STAThread] static int Main(){
        var cfg=new WallProfile{Enabled=true,Motion=true,AutoDim=true};
        string css=WallTheme.Sheet(cfg);
        string doc=File.ReadAllText(@"tests\Wallpaper\Desk.html",Encoding.UTF8).Replace("\r\n","\n");
        doc=doc.Replace("本地测试界面","本地交互预览").Replace("<title>DunGlow · 本地交互预览</title>",
            "<title>DunGlow · 应用背景预览</title>")
            .Replace("</head>","<style id=\"dunglow-wallpaper\">\n"+css+"\n</style></head>")
            .Replace("<span class=\"brand\">Codex</span>","<span class=\"brand\">DunGlow</span>")
            .Replace("<button id=\"theme\"","<button id=\"drift\" aria-label=\"动态壁纸\" title=\"切换双层飘雪与静态原图\">动态已开</button><button id=\"compare\" aria-label=\"对比默认外观与壁纸\" title=\"切换原始外观和背景\">原始外观</button><button id=\"theme\"")
            .Replace("theme(light);sidebar(side);",@"theme(light);sidebar(side);
  if(el('compare')){
    el('compare').hidden=page==='settings';
    el('compare').textContent=el('dunglow-wallpaper').sheet.disabled?'显示壁纸':'原始外观';
    driftLabel();
  }")
            .Replace("function theme(value)",@"const limited=window.matchMedia('(prefers-reduced-motion: reduce)');
function driftLabel(){
  const button=el('drift');
  if(!button)return;
  const live=!document.documentElement.hasAttribute('data-still')&&!limited.matches;
  button.hidden=el('compare').hidden||el('dunglow-wallpaper').sheet.disabled;
  button.disabled=limited.matches;
  button.textContent=limited.matches?'系统已减弱动态':(live?'动态已开':'动态已关');
  button.setAttribute('aria-pressed',String(live));
}
limited.addEventListener('change',driftLabel);
function theme(value)")
            .Replace("else if(btn.id==='theme')", @"else if(btn.id==='compare'){
      const wall=document.getElementById('dunglow-wallpaper').sheet;
      wall.disabled=!wall.disabled;
      btn.textContent=wall.disabled?'显示壁纸':'原始外观';
      driftLabel();
  }
  else if(btn.id==='drift'){
      document.documentElement.toggleAttribute('data-still');
      driftLabel();
  }
  else if(btn.id==='theme')")
            .Replace("</style>\n<style id=",@"[hidden]{display:none!important}
#drift[aria-pressed='true']{color:var(--accent)}
@layer demo {
  html[data-still] body::before{animation:none!important}
  html[data-still] body::after, html[data-still] body > #root::before{content:none!important}
}
@media(max-width:860px){ .test-label {font-size:0} .test-label::after {content:'本地预览';font-size:11px} }
@media(max-width:580px){ #compare{display:none} .test-label::after{content:'示例'} .brand{display:none} }
@media(max-width:380px){ #settings{display:none} .test-label{padding:0 2px} }
@media(max-width:340px){ .app-header-tint button,.local-bar button{font-size:11px;padding:0 3px} }
</style>
<style id=");
        doc=doc.Replace("\r\n","\n");
        int start=doc.IndexOf("<script>",StringComparison.Ordinal)+8,end=doc.IndexOf("</script>",StringComparison.Ordinal);
        if(start<8||end<=start||!doc.Contains("id=\"compare\""))throw new InvalidDataException();
        string hash;
        using(var h=SHA256.Create())hash=Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(doc.Substring(start,end-start))));
        var policy="<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; "+
                   "style-src 'unsafe-inline'; img-src data:; script-src 'sha256-"+hash+"'; connect-src 'none'; "+
                   "object-src 'none'; form-action 'none'; base-uri 'none'; frame-src 'none'\">";
        doc=doc.Replace("<meta charset=\"utf-8\">","<meta charset=\"utf-8\">\n"+policy);
        Directory.CreateDirectory(@"app\预览");
        File.WriteAllText(@"app\预览\应用背景.html",doc,new UTF8Encoding(false));
        string guide=File.ReadAllText(@"docs\Wallpaper-Preview.txt",Encoding.UTF8);
        string opening=File.ReadAllText(@"defaults\使用说明.txt",Encoding.UTF8);
        int from=opening.IndexOf("选择开场",StringComparison.Ordinal);
        int until=opening.IndexOf("从哪里启动 Codex",StringComparison.Ordinal);
        if(from<0||until<=from)throw new InvalidDataException("Opening guide format changed.");
        guide=(guide.TrimEnd()+"\n\n"+opening.Substring(from,until-from).TrimEnd()+"\n")
            .Replace("\r\n","\n").Replace("\n","\r\n");
        File.WriteAllText(@"app\使用说明.txt",guide,new UTF8Encoding(true));
        File.WriteAllText(@"app\Resources\使用说明.txt",guide,new UTF8Encoding(true));
        using(var sha=SHA256.Create()){
            string digest=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(doc))).Replace("-","");
            File.WriteAllText(@"work\WallStamp.cs","namespace NightCity.WelcomeDesk {internal static class WallStamp {"+
                "internal const string Demo=\""+digest+"\";}}",new UTF8Encoding(false));
        }
        return 0;
    }
}
