using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using NightCity.WelcomeDesk;

namespace DunGlow.Wallpaper {
// The session is owned solely by this editor invocation. No background daemon,
// startup hook, automatic restart, external updater or saved debugger credentials.
internal sealed class WallSession : IDisposable {
    internal static string Profile {
        get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                "DunGlow","WallpaperProfile");}
    }
    internal static readonly string AlreadyOpen="Codex 已在运行。请先保存工作并完全退出，再从这里启动。";
    internal const string Caution="仅移除样式不会关闭调试端口。请完全退出 Codex 后从原入口启动。";
    WallSheet pipe;
    WallOrigin origin;
    internal string LastStep {get;private set;}
    EventWaitHandle editorLock;
    Process process=null;
    Task<int> intro=Task.FromResult(-1);
    internal bool IntroFailed {get;private set;}
    internal bool IntroUnconfirmed {get{return Running&&intro.Status==TaskStatus.RanToCompletion&&intro.Result< -1;}}
    readonly CancellationTokenSource lifetime=new CancellationTokenSource();
    bool stopped,legacyExpired;
    internal bool Applied {get{return Running&&pipe!=null&&pipe.MayBeApplied;}}
    internal bool Lost {get{return (legacyExpired&&Running)||(Applied&&!Connected);}}
    internal bool Running {
        get{try{return !stopped && process!=null && !process.HasExited;}catch{return false;}}
    }
    internal bool Connected {get{return !legacyExpired&&Running&&pipe!=null&&pipe.Open;}}
    internal bool CheckLegacy(){
        if(legacyExpired||origin==null||!origin.Legacy||!Running||origin.StillOpen())return false;
        // Do not keep a usable connection after loss of the verified launcher.
        legacyExpired=true;
        Disconnect();
        return true;
    }
    static int FreePort(){
        var server=new TcpListener(IPAddress.Loopback,0);
        server.ExclusiveAddressUse=true;
        try{server.Start(1);return ((IPEndPoint)server.LocalEndpoint).Port;}
        finally{server.Stop();}
    }
    static void MakeProfile(){
        // Do not follow links out of the user's private local application data.
        string parent=Path.GetDirectoryName(Profile);
        SceneLibrary.DirectoryCheck(Path.GetDirectoryName(parent));
        Directory.CreateDirectory(parent);SceneLibrary.DirectoryCheck(parent);
        Directory.CreateDirectory(Profile);SceneLibrary.DirectoryCheck(Profile);
    }
    static Task<int> WaitForIntro(Process player){
        if(player==null)return Task.FromResult(-1);
        return Task.Run(delegate{
            using(player){
                try{return player.WaitForExit(70000)?player.ExitCode:-2;}
                catch{return -2;}
            }
        });
    }
    static async void ReleaseGuard(IDisposable guard,Task<int> film){
        try{await Task.WhenAll(Task.Delay(13500),film).ConfigureAwait(false);}
        finally{guard.Dispose();}
    }
    void Bind(WallOrigin next){
        if(next==null||stopped||Running)throw new InvalidOperationException();
        ReleaseEnded();
        bool own;
        var gate=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\DunGlow.Wallpaper."+next.Pid+"."+next.Created,out own);
        if(!own){gate.Dispose();throw new InvalidOperationException("其他窗口已管理本次壁纸。");}
        try{
            var p=Process.GetProcessById(next.Pid);
            if(p.HasExited||p.StartTime.ToFileTimeUtc()!=next.Created){p.Dispose();throw new InvalidOperationException();}
            process=p;origin=next;editorLock=gate;legacyExpired=false;
        }catch{gate.Dispose();throw;}
    }
    internal void RecoverAfterConsent(WallOrigin active){
        LastStep="核对已打开窗口";
        var now=WallOrigin.Recoverable();
        if(active==null||now==null||now.Pid!=active.Pid||now.Created!=active.Created||now.Port!=active.Port||
           !active.Verify())throw new InvalidOperationException();
        Bind(now);IntroFailed=false;intro=Task.FromResult(-1);
    }
    internal void LaunchAfterConsent(bool playIntro){
#if TEST_HOST
        throw new InvalidOperationException("No live sessions in offline tests.");
#else
        LastStep="启动应用";
        if(stopped||Running||WallOrigin.Running())throw new InvalidOperationException(AlreadyOpen);
        // Never play incomplete or changed assets. The independently approved
        // wallpaper remains usable even when Windows cannot start the player.
        bool skipIntro=playIntro&&!ShareHost.Intact();
        MakeProfile();
        ReleaseEnded();
        bool owner;
        using(var pending=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\DunGlow.Wallpaper.Starting",out owner)){
            if(!owner||WallOrigin.Running())throw new InvalidOperationException(AlreadyOpen);
            int port=FreePort();
            var guard=WatchControl.MarkManual();
            IntroFailed=skipIntro;
            Process player=null;
            try{
                string registered;
                int pid=ShareHost.ActivateWallpaper(port,Profile,out registered);
                using(var child=Process.GetProcessById(pid))
                    Bind(WallOrigin.Started(child,port,registered));
                if(playIntro&&!skipIntro){
                    try{
                        var start=new ProcessStartInfo(ShareHost.Player){UseShellExecute=false,WorkingDirectory=ShareHost.Root};
                        // Broker-launched packages keep their original package checks.
                        if(origin.StillOpen())WallIntro.Pass(start,origin.Pid,origin.Created);
                        player=Process.Start(start);
                        if(player==null)IntroFailed=true;
                    }catch(System.ComponentModel.Win32Exception){IntroFailed=true;}
                    catch(FileNotFoundException){IntroFailed=true;}
                    catch(UnauthorizedAccessException){IntroFailed=true;}
                }
            } finally {
                intro=WaitForIntro(player);
                ReleaseGuard(guard,intro);
            }
        }
#endif
    }
    async Task Connect(CancellationToken token){
        Disconnect();
        LastStep="核对启动进程与本机端口";
        var timer=Stopwatch.StartNew();
        while(Running&&timer.ElapsedMilliseconds<22000){
            token.ThrowIfCancellationRequested();
            if(origin!=null&&origin.Verify()){
                LastStep="匹配应用主页面";
                var candidate=WallSheet.ForLaunch(origin);
                try{
                    if(await candidate.Attach(token).ConfigureAwait(false)&&Running&&!stopped){
                        pipe=candidate;return;
                    }
                }catch(OperationCanceledException){throw;}
                catch(Exception){ /* The shell may still be initialising. Retry the original PID only. */ }
                finally{if(candidate!=pipe)candidate.Dispose();}
            }
            await Task.Delay(timer.ElapsedMilliseconds<2600?180:480,token).ConfigureAwait(false);
        }
        throw new InvalidOperationException("未能确认这一版 Codex 的本机主题接口。");
    }
    internal async Task Apply(WallProfile profile,WallClip prepared){
        if(!Running)throw new InvalidOperationException(AlreadyOpen);
        if(Lost)throw new InvalidOperationException(Caution);
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)){
            timeout.CancelAfter(84000);
            var token=timeout.Token;
            if(!Connected)using(var handshake=CancellationTokenSource.CreateLinkedTokenSource(token)){
                handshake.CancelAfter(25500);
                await Connect(handshake.Token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested();
            if(profile.Enabled){
                // Precompute the local sheet, but do not alter even the main
                // background until the real splash has released its window.
                // The mark detector needs the app's original, uniform paper.
                LastStep="等待开屏交接并读取样式回执";
                int result=await pipe.ApplyAfter(profile,intro,token,prepared).ConfigureAwait(false);
                LastStep=null;
                IntroFailed=IntroFailed||result>0;
            }else{
                await pipe.Clear(token).ConfigureAwait(false);
            }
        }
    }
    internal async Task Restore(){
        if(!Connected)throw new InvalidOperationException();
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)){
            timeout.CancelAfter(8000);
            await pipe.Clear(timeout.Token).ConfigureAwait(false);
        }
    }
    void Disconnect(){
        if(pipe!=null){pipe.Dispose();pipe=null;}
    }
    internal void ReleaseEnded(){
        if(Running)return;
        Disconnect();
        if(editorLock!=null){editorLock.Dispose();editorLock=null;}
        if(process!=null){process.Dispose();process=null;}
        origin=null;legacyExpired=false;
    }
    public void Dispose(){
        if(stopped)return;
        stopped=true;
        lifetime.Cancel();ReleaseEnded();
        lifetime.Dispose();
    }
}
}
