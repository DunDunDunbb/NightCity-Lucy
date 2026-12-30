using System;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DunGlow.Wallpaper {
// One ephemeral, private stylesheet for the instance started by the user.
// No Runtime.evaluate, no DOM tree requests, targets/URLs from the command line,
// event recording, HTTP proxy, remote CSS, browser actions or input monitoring.
internal sealed class WallSheet : IDisposable {
    [DataContract] internal sealed class Target {
        [DataMember] internal string type {get;set;}
        [DataMember] internal string url {get;set;}
        [DataMember] internal string id {get;set;}
    }
    [DataContract] sealed class Frame {
        [DataMember] internal string id {get;set;}
        [DataMember] internal string loaderId {get;set;}
        [DataMember] internal string url {get;set;}
    }
    [DataContract] sealed class Tree {
        [DataMember] internal Frame frame {get;set;}
    }
    [DataContract] sealed class Reply {
        [DataMember] internal int id {get;set;}
        [DataMember] internal Fields result {get;set;}
    }
    [DataContract] sealed class Fields {
        [DataMember] internal string styleSheetId {get;set;}
        [DataMember] internal string text {get;set;}
        [DataMember] internal Tree frameTree {get;set;}
    }

    readonly ClientWebSocket socket = new ClientWebSocket();
    readonly Func<bool> check;
    readonly Func<string,bool> trusted;
    readonly int port;
    readonly byte[] buffer = new byte[32768];
    int seq;
    string sheet,sheetFrame,sheetLoader;
    volatile bool disposed,ended;
    readonly object replies=new object();
    TaskCompletionSource<Fields> pending;
    Task receiveTask;
    static readonly Encoding Utf8 = new UTF8Encoding(false,true);
    static bool Token(string value) {
        return value!=null && Regex.IsMatch(value,@"\A[A-Za-z0-9_.:-]{1,128}\z",RegexOptions.CultureInvariant);
    }
    internal static bool MainUrl(string url) {
        if(String.IsNullOrEmpty(url)||url.Length>8192||
            !Regex.IsMatch(url,@"\Aapp://(?:-|codex)/(?:index\.html)?(?:[?#][^\x00-\x1F]*)?\z",RegexOptions.CultureInvariant))return false;
        return Uri.UnescapeDataString(url).IndexOf("avatar-overlay",StringComparison.OrdinalIgnoreCase)<0;
    }
    internal static string Single(Target[] list,Func<string,bool> accepts) {
        if(list==null||list.Length>128)return null;
        string id=null;
        foreach(var target in list){
            if(target==null||target.type!="page"||!accepts(target.url))continue;
            if(id!=null||!Token(target.id))return null;
            id=target.id;
        }
        return id;
    }
    WallSheet(int port,Func<bool> owns,Func<string,bool> allow) {
        this.port=port;check=owns;trusted=allow;
        socket.Options.Proxy=null;
        socket.Options.UseDefaultCredentials=false;
        socket.Options.KeepAliveInterval=TimeSpan.FromSeconds(35);
    }
#if WALLPAPER
    internal static WallSheet ForLaunch(WallOrigin origin) {
        return new WallSheet(origin.Port,origin.Verify,MainUrl);
    }
#endif
#if WALL_TEST
    internal bool SimulateReadbackFailure;
    internal int SheetsCreated {get;private set;}
    internal static WallSheet ForTestShell(int port,Func<bool> verify){
        return new WallSheet(port,verify,MainUrl);
    }
    // Only synthetic, local test documents, never a user browser profile.
    internal static WallSheet ForFixture(int port,Func<bool> verify,Uri fixture){
        if(!fixture.IsFile||!fixture.LocalPath.EndsWith("Desk.html",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("fixture");
        return new WallSheet(port,verify,delegate(string url){
            Uri u;return Uri.TryCreate(url,UriKind.Absolute,out u)&&u.IsFile&&!u.IsUnc&&
              String.Equals(u.LocalPath,fixture.LocalPath,StringComparison.OrdinalIgnoreCase);
        });
    }
#endif
    internal bool Open {get{return !disposed&&!ended&&socket.State==WebSocketState.Open;}}
    // A write can have landed even when the readback fails. Keep a clear
    // operation available for this exact stylesheet until clear is confirmed.
    internal bool MayBeApplied {get;private set;}
    void Check(){
        if(disposed||port<1024||port>65535||!check())throw new InvalidOperationException("无法确认本机目标。");
    }
    static T Read<T>(Stream source) {
        return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(source);
    }
    internal async Task<bool> Attach(CancellationToken token) {
        Check();
        string address="127.0.0.1:"+port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var req=(HttpWebRequest)WebRequest.Create("http://"+address+"/json/list");
        req.Proxy=null;req.AllowAutoRedirect=false;req.KeepAlive=false;req.UseDefaultCredentials=false;
        req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        string id;
        using(token.Register(req.Abort))
        using(var response=(HttpWebResponse)await req.GetResponseAsync().ConfigureAwait(false))
        using(var input=response.GetResponseStream())
        using(var data=new MemoryStream()){
            Check();
            if(response.StatusCode!=HttpStatusCode.OK||response.ContentLength>524288)return false;
            int count;
            while((count=await input.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))>0) {
                if(data.Length+count>524288)return false;
                data.Write(buffer,0,count);
            }
            try{data.Position=0;id=Single(Read<Target[]>(data),trusted);}
            finally{Array.Clear(data.GetBuffer(),0,(int)data.Length);Array.Clear(buffer,0,buffer.Length);}
        }
        if(id==null)return false;
        Check();
        // Build the URI here, never follow any endpoint supplied by a page.
        await socket.ConnectAsync(new Uri("ws://"+address+"/devtools/page/"+id),token).ConfigureAwait(false);
        Check();
        receiveTask=ReceiveReplies();
        // The app may replace its initial document while the splash plays.
        // Verify it now, but wait for handoff before creating a private sheet.
        await Root(token).ConfigureAwait(false);
        await Exchange("DOM.enable","{}",token).ConfigureAwait(false);
        await Exchange("CSS.enable","{}",token).ConfigureAwait(false);
        return true;
    }
    async Task<Frame> Root(CancellationToken token){
        var r=await Exchange("Page.getFrameTree","{}",token).ConfigureAwait(false);
        var f=r.frameTree==null?null:r.frameTree.frame;
        if(f==null||!trusted(f.url)||!Token(f.id)||!Token(f.loaderId))throw new InvalidDataException();
        return f;
    }
    // The only editable text is our own compiled, embedded sheet.
    internal async Task<int> ApplyAfter(WallProfile profile,Task<int> handoff,CancellationToken token,WallClip prepared=null) {
        if(profile==null||!profile.Enabled)throw new ArgumentException();
        var css=WallTheme.ForPreview(profile,prepared);
        var result=await handoff.ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if(result < -1)throw new TimeoutException("启动动画未确认退出。");
        using(var bound=CancellationTokenSource.CreateLinkedTokenSource(token)){
            bound.CancelAfter(10000);
            await Replace(css,bound.Token).ConfigureAwait(false);
        }
        return result;
    }
#if WALL_TEST
    internal Task Apply(WallProfile p,CancellationToken token){return ApplyAfter(p,Task.FromResult(-1),token);}
#endif
    internal Task Clear(CancellationToken token) {return Replace("",token);}
    async Task Replace(string css,CancellationToken token) {
        Check();
        if(!Open)throw new InvalidOperationException();
        var root=await Root(token).ConfigureAwait(false);
        // A reload often preserves the frame ID while invalidating its sheet.
        // Retry once only for a proven document change within this same target.
        for(int attempt=0;;attempt++){
            try{
                await WriteDocument(root,css,token).ConfigureAwait(false);
                return;
            }catch(InvalidDataException){
                if(attempt!=0)throw;
            }
            Check();
            var current=await Root(token).ConfigureAwait(false);
            if(current.id==root.id&&current.loaderId==root.loaderId)
                throw new InvalidDataException("未能确认应用背景样式。");
            root=current;
        }
    }
    bool OwnsDocument(Frame root){
        return root.id==sheetFrame&&root.loaderId==sheetLoader;
    }
    async Task WriteDocument(Frame root,string css,CancellationToken token){
        if(!OwnsDocument(root)){
            sheet=sheetFrame=sheetLoader=null;
            MayBeApplied=false;
        }
        if(sheet==null){
            // The previous document is gone. Never create or modify a sheet
            // just to remove a background that was never set on this document.
            if(css.Length==0)return;
            Check();
            var reply=await Exchange("CSS.createStyleSheet","{\"frameId\":\""+root.id+"\",\"force\":true}",token).ConfigureAwait(false);
            if(!Token(reply.styleSheetId))throw new InvalidDataException();
            sheet=reply.styleSheetId;sheetFrame=root.id;sheetLoader=root.loaderId;
#if WALL_TEST
            SheetsCreated++;
#endif
            if(!OwnsDocument(await Root(token).ConfigureAwait(false)))throw new InvalidDataException();
        }
        Check();
        string prop="{\"styleSheetId\":\""+sheet+"\"";
        if(css.Length!=0)MayBeApplied=true;
        await Exchange("CSS.setStyleSheetText",prop+",\"text\":\""+
            css.Replace("\\","\\\\").Replace("\"","\\\"").Replace("\r","\\r").Replace("\n","\\n").Replace("\t","\\t")+"\"}",token).ConfigureAwait(false);
#if WALL_TEST
        if(SimulateReadbackFailure){
            SimulateReadbackFailure=false;throw new InvalidDataException("Synthetic readback failure after successful write.");
        }
#endif
        var response=await Exchange("CSS.getStyleSheetText",prop+"}",token).ConfigureAwait(false);
        if(response.text!=css)throw new InvalidDataException("样式回读不匹配。");
        if(!OwnsDocument(await Root(token).ConfigureAwait(false)))throw new InvalidDataException();
        Check();
        MayBeApplied=css.Length!=0;
    }
    // Chromium can emit thousands of notifications between two clicks. Keep a
    // single asynchronous reader. Skip unsolicited frames by their prefix, with
    // no queue, DOM parsing, logging, polling or additional protocol requests.
    async Task ReceiveReplies(){
        const string prefix="{\"id\":";
        try{
            while(Open){
                using(var data=new MemoryStream()){
                    bool candidate=true;
                    WebSocketReceiveResult part;
                    try{
                        do{
                            part=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),CancellationToken.None).ConfigureAwait(false);
                            if(part.MessageType!=WebSocketMessageType.Text)return;
                            if(candidate){
                                var at=(int)data.Length;
                                for(int i=0;i<part.Count&&at+i<prefix.Length;i++){
                                    if(buffer[i]!=prefix[at+i]){candidate=false;break;}
                                }
                                if(candidate){
                                    if(at+part.Count>9*1024*1024)throw new InvalidDataException();
                                    data.Write(buffer,0,part.Count);
                                }
                            }
                            Array.Clear(buffer,0,part.Count);
                        }while(!part.EndOfMessage);
                        if(!candidate||data.Length<=prefix.Length)continue;
                        TaskCompletionSource<Fields> waiting;
                        int id;
                        lock(replies){waiting=pending;id=seq;}
                        if(waiting==null)continue;
                        data.Position=0;
                        var reply=Read<Reply>(data);
                        if(reply==null||reply.id!=id)continue;
                        if(reply.result==null)waiting.TrySetException(new InvalidDataException("应用未接受背景样式。"));
                        else waiting.TrySetResult(reply.result);
                    }finally{Array.Clear(data.GetBuffer(),0,(int)data.Length);}
                }
            }
        }catch(Exception){ /* Transport failures disable further edits to this target. */ }
        finally{
            ended=true;
            Array.Clear(buffer,0,buffer.Length);
            lock(replies){if(pending!=null)pending.TrySetException(new IOException("背景连接已断开。"));}
        }
    }
    async Task<Fields> Exchange(string method,string parameters,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        var request=new TaskCompletionSource<Fields>(TaskCreationOptions.RunContinuationsAsynchronously);
        int id;
        lock(replies){
            if(!Open||pending!=null)throw new InvalidOperationException();
            id=++seq;pending=request;
        }
        try{
            string msg="{\"id\":"+id.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"method\":\""+method+"\",\"params\":"+parameters+"}";
            using(token.Register(delegate{request.TrySetCanceled();})){
                await socket.SendAsync(new ArraySegment<byte>(Utf8.GetBytes(msg)),WebSocketMessageType.Text,true,token).ConfigureAwait(false);
                return await request.Task.ConfigureAwait(false);
            }
        }finally{lock(replies){pending=null;}}
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;socket.Dispose();
        if(receiveTask==null||receiveTask.IsCompleted)Array.Clear(buffer,0,buffer.Length);
    }
}
}
