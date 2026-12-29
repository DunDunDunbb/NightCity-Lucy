// A narrow AppModel subscription for one application. There are no keyboard,
// input, window-title or desktop capture hooks in the resident process.
using System;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer=System.Windows.Forms.Timer;

namespace NightCity.WelcomeDesk {
internal sealed class StartGate {
    readonly object sync=new object();
    DateTime after;
    bool paused;
    long lastRecord;
    string lastInstance;
    internal StartGate(DateTime utc){after=utc;}
    internal void Reset(DateTime utc,bool pause){
        lock(sync){after=utc;paused=pause;lastRecord=0;}
    }
    internal bool Accept(CodexLaunch launch,DateTime now,bool manual){
        lock(sync){
            if(launch==null||paused||manual||launch.When<after||launch.Number<=0||lastRecord==launch.Number||
                !CodexLaunch.Fresh((now-launch.When).TotalSeconds))return false;
            lastRecord=launch.Number;return true;
        }
    }
    internal bool Claim(CodexLaunch launch,DateTime now,uint foreground,bool manual){
        lock(sync){
            if(launch==null||paused||manual||launch.When<after||launch.Created==DateTime.MinValue||
               !launch.Owns(foreground)||!CodexLaunch.Fresh((now-launch.When).TotalSeconds)||
               lastInstance==launch.InstanceKey)return false;
            lastInstance=launch.InstanceKey;return true;
        }
    }
}
internal sealed class WatchTray:ApplicationContext {
    readonly StartGate gate=new StartGate(DateTime.UtcNow);
    readonly Control box=new Control();
    readonly Timer retry=new Timer{Interval=30000};
    readonly ContextMenuStrip menu=new ContextMenuStrip();
    readonly NotifyIcon icon=new NotifyIcon();
    readonly ToolStripMenuItem status=new ToolStripMenuItem();
    readonly ToolStripMenuItem lastOpening=new ToolStripMenuItem();
    readonly ToolStripMenuItem suspend=new ToolStripMenuItem();
    readonly ToolStripMenuItem startup=new ToolStripMenuItem("开机自启");
    readonly ToolStripMenuItem exit=new ToolStripMenuItem();
    readonly EventWaitHandle ready=Signal("Ready"),quit=Signal("Stop"),live=Signal("Live"),pause=Signal("Paused");
    readonly Icon badge;
    EventLogWatcher stream;
    RegisteredWaitHandle wait;
    volatile bool paused,closing,connected;
    int generation;
    static EventWaitHandle Signal(string key){
        return new EventWaitHandle(false,EventResetMode.ManualReset,WatchControl.Prefix+key);
    }
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    static uint Front(){
        uint pid;
        return GetWindowThreadProcessId(GetForegroundWindow(),out pid)==0?0:pid;
    }
    internal static int Run(){
#if TEST_HOST
        return 26;
#else
        bool created;
        using(var single=new Mutex(true,WatchControl.Singleton,out created)){
            if(!created)return 11;
            try{
                if(!ShareHost.Intact())return 4;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using(var outcome=LandingStatus.Hold(ShareHost.Root))
                using(var tray=new WatchTray()){
                    Application.Run(tray);
                }
                return 0;
            }finally{single.ReleaseMutex();}
        }
#endif
    }
    WatchTray(){
        var handle=box.Handle;
        using(var data=typeof(WatchControl).Assembly.GetManifestResourceStream("dunglow.ico")){
            int size=SystemInformation.SmallIconSize.Width;
            badge=data==null?Icon.ExtractAssociatedIcon(WatchControl.Program):new Icon(data,size,size);
        }
        icon.Icon=badge??SystemIcons.Application;
        status.Enabled=false;
        menu.Items.Add(status);
        lastOpening.Enabled=false;
        menu.Items.Add(lastOpening);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("打开设置",null,delegate{OpenSettings();});
        suspend.Click+=delegate{
            if(!connected){Connect();return;}
            paused=!paused;
            Interlocked.Increment(ref generation);
            gate.Reset(DateTime.UtcNow,paused);
            if(paused)pause.Set();else pause.Reset();
            Refresh();
        };
        menu.Items.Add(suspend);
        startup.Click+=delegate{
            try{
                var entry=WatchControl.Entry();
                entry.Change(entry.State()!=1);
                if(entry.State()==1&&entry.Disabled())Warning("请在 Windows 的启动应用中允许 DunGlow。");
             }catch(WatchProblem e){Warning(e.Message);}
            catch{Warning("无法更改启动项。请检查是否存在其他目录的同名入口。");}
            Refresh();
        };
        menu.Items.Add(startup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exit);
        exit.Click+=delegate{ExitThread();};
        menu.Items.Add("停用监听并移除自启",null,delegate{
            try{var entry=WatchControl.Entry();if(entry.State()==1)entry.Change(false);ExitThread();}
            catch{Warning("无法移除启动项，请检查当前用户的启动目录。");}
        });
        menu.Opening+=delegate{Refresh();};
        icon.ContextMenuStrip=menu;
        icon.MouseDoubleClick+=delegate(object s,MouseEventArgs e){if(e.Button==MouseButtons.Left)OpenSettings();};
        retry.Tick+=delegate{Connect();};
        wait=ThreadPool.RegisterWaitForSingleObject(quit,delegate(object state,bool timedOut){
            Post(delegate{ExitThread();});
        },null,Timeout.Infinite,true);
        Connect();
        icon.Visible=true;
        ready.Set();
    }
    void Warning(string reason){
        MessageBox.Show(reason,"DunGlow",MessageBoxButtons.OK,MessageBoxIcon.Warning);
    }
    void OpenSettings(){
        try{using(var p=WatchControl.OpenSelf("--settings")){}}
        catch{Warning("无法打开设置，请确认 DunGlow.exe 仍在原位置。");}
    }
    void Refresh(){
        if(closing)return;
        string desc=paused?"监听已暂停":connected?"正在监听 Codex":"正在等待 Windows 启动记录";
        status.Text="DunGlow  ·  "+desc;
        icon.Text=status.Text;
        lastOpening.Text=LandingStatus.Description(LandingStatus.Read(ShareHost.Root));
        lastOpening.Visible=lastOpening.Text.Length>0;
        suspend.Text=!connected?"重新连接":paused?"恢复监听":"暂停监听";
        try{
            var entry=WatchControl.Entry();
            int state=entry.State();
            startup.Checked=state==1;
            startup.Enabled=state>=0;
            startup.Text=state<0?"其他目录已有启动项":state==1&&entry.Disabled()?"开机自启（被系统禁用）":"开机自启";
        }catch{startup.Enabled=false;startup.Checked=false;}
        exit.Text=startup.Checked?"退出至下次登录":"退出监听";
    }
    void Post(Action action){
        if(closing)return;
        try{box.BeginInvoke(new Action(delegate{if(!closing)action();}));}catch(InvalidOperationException){}
    }
    void Disconnect(){
        connected=false;
        Interlocked.Increment(ref generation);
        live.Reset();
        var old=stream;stream=null;
        if(old!=null){
            old.EventRecordWritten-=OnEvent;
            try{old.Dispose();}catch{}
        }
    }
    void Connect(){
        retry.Stop();
        Disconnect();
        gate.Reset(DateTime.UtcNow,paused);
        try{
            var query=new EventLogQuery(CodexLaunch.Channel,PathType.LogName,CodexLaunch.Query);
            stream=new EventLogWatcher(query,null,false);
            stream.EventRecordWritten+=OnEvent;
            connected=true;
            stream.Enabled=true;
            live.Set();
        }catch{
            Disconnect();retry.Start();
        }
        Refresh();
    }
    void OnEvent(object sender,EventRecordWrittenEventArgs args){
        try{
            using(var record=args.EventRecord){
                if(closing||stream!=sender)return;
                if(args.EventException!=null){
                    Post(delegate{
                        if(stream!=sender)return;
                        Disconnect();retry.Start();Refresh();
                    });
                    return;
                }
                if(record==null||!connected||paused||record.Id!=201||record.ProviderName!=CodexLaunch.Provider||
                    !record.RecordId.HasValue||!record.TimeCreated.HasValue)return;
                int stamp=Volatile.Read(ref generation);
                var launch=CodexLaunch.Parse(record.ToXml(),record.RecordId.Value,record.TimeCreated.Value.ToUniversalTime());
                if(!gate.Accept(launch,DateTime.UtcNow,WatchControl.Manual))return;
                ThreadPool.QueueUserWorkItem(delegate(object ignored){Dispatch(launch,stamp);});
            }
        }catch{ /* An inaccessible event never starts the player. */ }
    }
    bool InSession(int stamp){
        return !closing&&connected&&!paused&&stamp==Volatile.Read(ref generation);
    }
    void Dispatch(CodexLaunch entry,int stamp){
        try{
            // Give the newly-created process a moment to acquire its package
            // identity. Short-lived secondary activations never own the UI.
            int checks=0;
            while(InSession(stamp)&&!entry.VerifyProcess()){
                if(++checks>=10)return;
                Thread.Sleep(75);
            }
            if(!InSession(stamp))return;
            using(var process=Process.GetProcessById((int)entry.Pid)){
                while(InSession(stamp)&&CodexLaunch.Fresh((DateTime.UtcNow-entry.When).TotalSeconds)){
                    if(entry.Owns(Front())&&entry.VerifyProcess()){
                        var profile=SceneProfile.Read(ShareHost.Root);
                        if(profile.Daily&&!OpeningPolicy.Read(ShareHost.Root).Due(profile,DateTime.Now)){
                            if(InSession(stamp)&&!WatchControl.Manual)
                                LandingStatus.Report(ShareHost.Root,LandingStatus.Today);
                            return;
                        }
                        if(!ShareHost.Intact()||!InSession(stamp))return;
                        if(WatchControl.Manual)return;
                        uint foreground=Front();
                        if(!entry.Owns(foreground))continue;
                        if(gate.Claim(entry,DateTime.UtcNow,foreground,false)){
                            string arg="--from-record="+entry.Number.ToString(CultureInfo.InvariantCulture);
                            using(var child=Process.Start(new ProcessStartInfo(ShareHost.Player,arg){
                                UseShellExecute=false,WorkingDirectory=ShareHost.Root})){}
                        }
                        return;
                    }
                    if(process.WaitForExit(52))return;
                }
            }
        }catch{ /* An application that has already exited needs no opening. */ }
    }
    protected override void ExitThreadCore(){
        closing=true;
        if(wait!=null){wait.Unregister(null);wait=null;}
        retry.Stop();Disconnect();
        icon.Visible=false;
        ready.Reset();
        base.ExitThreadCore();
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            closing=true;
            if(wait!=null){wait.Unregister(null);wait=null;}
            if(stream!=null)Disconnect();
            icon.Visible=false;
            icon.Dispose();menu.Dispose();retry.Dispose();box.Dispose();
            if(badge!=null)badge.Dispose();
            pause.Dispose();live.Dispose();quit.Dispose();ready.Dispose();
        }
        base.Dispose(disposing);
    }
}
}
