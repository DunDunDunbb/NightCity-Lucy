// NightCity / Glide. A local, once-only presentation above one existing,
// unmodified, foreground Codex window. No keyboard shortcuts or skip paths.
// For --bench the player alone is moved completely outside the desktops.
using System;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using Rect=System.Windows.Rect;
using Thread=System.Threading.Thread;
using Interlocked=System.Threading.Interlocked;

internal sealed partial class WelcomePlayer : NativeWindow {
    const double FreshReady=.80;
    const double Resolved=Style.Gate,LastGate=10.26,Runtime=13.6;
    const string Master="Ink-Stream.mp4",Prefix="signature-";
    const int ExStyle=-20,NonActivating=0x08000000,Tool=0x80,NoBuffer=0x00200000,Layer=0x80000,Through=0x20;
    const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
    readonly string root=AppDomain.CurrentDomain.BaseDirectory;
    readonly bool test,bench,late,never,mustMark,recordStart;
    const string RecordPrefix="--from-record=";
    long watchedRecord;
    CodexLaunch startEvent;
    readonly long selected;
    readonly Stopwatch clock=Stopwatch.StartNew();
    double Now {get{return clock.Elapsed.TotalSeconds;}}
    static double Qpc {get{return Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;}}
    WelcomeLayer film;
    IntPtr target;
    uint pid;
    Box box;
    int stableCount,paintCount,fadeTicks;
    double stableAt=-1,drawableAt=-1,firstQ=-1,fadeQ=-1,closedQ=-1,mediaAtFade=-1;
    double fadeProgress=-1,maxGap,exitMs,fadeSeconds,span;
    volatile bool passed;
    volatile int feedError;
    uint theme;
    string result="no-window";
    Style options;
    bool atSide,atEdit,afterSide,afterEdit,before,after;
    int code=2;
    Rect SideTarget {
        get{return !captureButton.IsEmpty?captureButton:state.button;}
    }
    Rect captureButton=Rect.Empty;
#if WALL_PLAYER
    static DunGlow.Wallpaper.WallIntro wallIntro;
#endif

    [STAThread] public static int Main(string[] args) {
#if WALL_PLAYER
        if(!DunGlow.Wallpaper.WallIntro.Receive(args,out wallIntro))return 13;
#endif
        if(args.Length==1 && args[0]=="--check-record")return InspectEvents();
        foreach(var arg in args){
            if(!arg.StartsWith("--from-record",StringComparison.Ordinal))continue;
            long id;
            if(args.Length!=1 || (arg!="--from-record"&&
                (!arg.StartsWith(RecordPrefix,StringComparison.Ordinal)||
                 !long.TryParse(arg.Substring(RecordPrefix.Length),NumberStyles.None,Invariant,out id)||id<=0)))return 16;
        }
        bool created;
        using(var single=new System.Threading.Mutex(true,@"Local\NightCity_Glide",out created)){
            if(!created)return 11;
            return new WelcomePlayer(args).Run();
        }
    }
    static int InspectEvents(){
        try{
            int count=0,validLive=0,visible=0,fresh=0;
            double delta=-1;
            foreach(var entry in CodexLaunch.Recent(256)){
                count++;
                if(!entry.VerifyProcess())continue;
                validLive++;delta=entry.Offset;
                if(CodexLaunch.Fresh((DateTime.UtcNow-entry.When).TotalSeconds))fresh++;
                bool found=false;
                EnumWindows(delegate(IntPtr window,IntPtr unused){
                    uint id;Box basis;
                    if(GetWindowThreadProcessId(window,out id)==0||id!=entry.Pid)return true;
                    if(IsCodex(window,out id,out basis)&&entry.Owns(id)){found=true;return false;}
                    return true;
                },IntPtr.Zero);
                if(found)visible++;
            }
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"checks");
            Directory.CreateDirectory(path);
            string report=string.Format(Invariant,"event=201 channel=AppModel-Runtime mainRecords={0} matchingProcess={1} matchingWindow={2} ageAccepted={3} processOffsetMs={4:F3}\r\nreadOnly=True playback=False registeredByCheck=False",count,validLive,visible,fresh,delta);
            File.WriteAllText(Path.Combine(path,"welcome-event-audit.txt"),report,Encoding.UTF8);
            return visible>0?0:14;
        }catch{return 15;}
    }
    WelcomePlayer(string[] args) {
        if(args.Length==1 && args[0].StartsWith(RecordPrefix,StringComparison.Ordinal))
            watchedRecord=long.Parse(args[0].Substring(RecordPrefix.Length),Invariant);
        recordStart=watchedRecord>0 || args.Length==1 && args[0]=="--from-record";
        bench=Array.IndexOf(args,"--bench")>=0;
        late=bench && Array.IndexOf(args,"--late")>=0;
        never=bench && Array.IndexOf(args,"--never")>=0;
        mustMark=Array.IndexOf(args,"--require-mark")>=0;
        test=bench||(recordStart&&watchedRecord==0)||Array.IndexOf(args,"--test")>=0;
        foreach(string arg in args)if(arg.StartsWith("--hwnd="))selected=long.Parse(arg.Substring(7));
        // In capture mode the automatic navigation candidate can sit
        // under the privacy matte. Use the actual verified titlebar toggle
        // to check hit testing. No controls are invoked.
        if(!bench && selected!=0 && test)foreach(var arg in args)if(arg.StartsWith("--toggle=")){
            var coord=arg.Substring(9).Split(',');
            int a,b;
            if(coord.Length==2 && int.TryParse(coord[0],out a) && int.TryParse(coord[1],out b) &&
               a>0 && a<130 && b>0 && b<95)captureButton=new Rect(a-1,b-1,2,2);
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Box {
        internal int x, y, r, b;
        internal int Width { get { return r-x; } }
        internal int Height { get { return b-y; } }
        internal bool Same(Box a) { return x==a.x && y==a.y && r==a.r && b==a.b; }
    }
    static bool Bounds(IntPtr hwnd, out Box rect) {
        rect = new Box();
        int cloaked;
        if (hwnd==IntPtr.Zero || !IsWindowVisible(hwnd) || IsIconic(hwnd) ||
            (Cloak(hwnd,14,out cloaked,4)==0 && cloaked!=0)) return false;
        if ((Frame(hwnd,9,out rect,16)!=0 || rect.Width<1 || rect.Height<1) && !GetWindowRect(hwnd,out rect)) return false;
        return rect.Width>=300 && rect.Height>=200;
    }
    static bool IsCodex(IntPtr hwnd, out uint id, out Box rect) {
        id = 0;
        if (!Bounds(hwnd,out rect) || GetWindow(hwnd,4)!=IntPtr.Zero ||
            (GetWindowLongW(hwnd,ExStyle)&(NonActivating|Tool))!=0) return false;
        if (GetWindowThreadProcessId(hwnd,out id)==0) return false;
        var text = new StringBuilder(128);
        if (GetClassNameW(hwnd,text,text.Capacity)==0 ||
            !text.ToString().StartsWith("Chrome_WidgetWin_",StringComparison.Ordinal)) return false;
        using (var p=OpenProcess(0x1000u,false,id)) {
            if (p.IsInvalid) return false;
            var path=new StringBuilder(1024);
            uint n=(uint)path.Capacity;
            if (!QueryFullProcessImageNameW(p,0,path,ref n)) return false;
            string exe=path.ToString();
            if (!exe.EndsWith(@"\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase) &&
                !exe.EndsWith(@"\app\Codex.exe",StringComparison.OrdinalIgnoreCase)) return false;
            var family=new StringBuilder(180);
            n=(uint)family.Capacity;
            int identity=GetPackageFamilyName(p,ref n,family);
#if WALL_PLAYER
            // A Store full-trust executable launched by its manifest path may
            // lack package identity. Accept only the exact prevalidated sibling.
            if(wallIntro!=null){
                if(!wallIntro.Accept(id,exe))return false;
                if(identity==15700)return true;
            }
#endif
            return identity==0 &&
                String.Equals(family.ToString(),Family,StringComparison.OrdinalIgnoreCase);
        }
    }
    bool StillForeground() {
        uint id;
        return target!=IntPtr.Zero && GetForegroundWindow()==target &&
            GetWindowThreadProcessId(target,out id)!=0 && id==pid;
    }
    bool SameTarget() {
        uint id;
        return target!=IntPtr.Zero && (bench || GetForegroundWindow()==target) &&
            GetWindowThreadProcessId(target,out id)!=0 && id==pid;
    }
    bool Verified() {
        uint id; Box r;
        return SameTarget() && IsCodex(target,out id,out r) && id==pid && SameTarget();
    }
    delegate bool Enumerate(IntPtr hwnd,IntPtr param);
    [DllImport("user32.dll")] static extern bool EnumWindows(Enumerate callback,IntPtr param);
    bool FindTarget() {
        IntPtr fg=GetForegroundWindow();
        if(recordStart){
            uint current;
            if(GetWindowThreadProcessId(fg,out current)==0 || startEvent==null||!startEvent.Owns(current))return false;
        }
        if((selected==0 || selected==fg.ToInt64()) && IsCodex(fg,out pid,out box) && fg==GetForegroundWindow() &&
           (!recordStart || (startEvent.Owns(pid)&&box.Width>=620&&box.Height>=400))) target=fg;
        else if(bench) {
            // Only offscreen tests may use an existing, visible background Codex.
            int best=0;
            EnumWindows(delegate(IntPtr h,IntPtr unused) {
                uint id;Box b;
                if(IsCodex(h,out id,out b) && b.Width*b.Height>best) {
                    target=h;pid=id;box=b;best=b.Width*b.Height;
                }
                return true;
            },IntPtr.Zero);
        }
        return target!=IntPtr.Zero && Verified();
    }
    readonly System.Threading.ManualResetEvent stop=new System.Threading.ManualResetEvent(false);
    Thread capture, checker;
    sealed class UiState {
        internal bool usable, responsive;
        internal Rect edit,button;
        internal int count, sidebar, attempts;
        internal string reason="pending";
        internal double at=-1;
    }
    volatile UiState state=new UiState();
    static Thread Worker(System.Threading.ThreadStart work) {
        var t=new Thread(work) { IsBackground=true };
        t.SetApartmentState(System.Threading.ApartmentState.MTA);
        t.Start();return t;
    }
    bool Ping() {
        UIntPtr unused;
        return SameTarget() && SendMessageTimeoutW(target,0,UIntPtr.Zero,IntPtr.Zero,0x23,55,out unused)!=IntPtr.Zero;
    }
    void CheckUI() {
        while(!stop.WaitOne(0)) {
            var old=state;
            var next=new UiState { attempts=old.attempts+1 };
            try {
                next.reason="not-responsive";
                if(Verified() && Ping()) {
                    next.usable=FadeReady.Probe(target,out next.sidebar,out next.reason,out next.edit,out next.button);
                    next.responsive=Verified() && Ping();
                    next.usable=next.usable && next.responsive;
                }
            } catch(Exception) { next.reason="probe-failed";next.usable=false; }
            next.at=Now;
            if(next.usable)
                next.count=old.usable && Math.Abs(old.sidebar-next.sidebar)<=2 &&
                    next.at-old.at<=FreshReady ? old.count+1 : 1;
            state=next;
            if(stop.WaitOne(next.usable && next.count>1 ? 218 : 135))return;
        }
    }
    bool Ready(double now) {
        var current=state;
        return current.usable && current.count>=2 && now-current.at<=FreshReady;
    }

    [StructLayout(LayoutKind.Sequential)] struct XY {public int x,y;}
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(XY pt);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flag);
    bool ReachesApp(Rect rect) {
        Box b;
        if(rect.IsEmpty || rect.Width<=0 || !GetWindowRect(target,out b))return false;
        var point=new XY{x=b.x+(int)(rect.X+rect.Width/2),y=b.y+(int)(rect.Y+rect.Height/2)};
        return GetAncestor(WindowFromPoint(point),2)==target;
    }
    protected override void WndProc(ref Message m) {
        // Before the transition, keep the real window focused. During the
        // reveal all pointer tests go directly to the underlying original.
        if(m.Msg==0x21) {m.Result=new IntPtr(3);return;}
        if(m.Msg==0x84 && passed) {m.Result=new IntPtr(-1);return;}
        base.WndProc(ref m);
    }
    bool Guard(){
        Box b;
        if(!SameTarget()||!Bounds(target,out b))return false;
        if(b.Same(box))return true;
        // A recorded rectangle must never follow the app onto unrelated
        // desktop pixels. The ordinary preview is free to follow its window.
        if(selected!=0 || film==null || Handle==IntPtr.Zero)return false;
        int x=bench?SystemInformation.VirtualScreen.Left-b.Width-320:b.x;
        int y=bench?0:b.y;
        bool resize=box.Width!=b.Width||box.Height!=b.Height;
        if(!SetWindowPos(Handle,new IntPtr(bench?-2:-1),x,y,b.Width,b.Height,0x210))return false;
        box=b;relocations++;
        if(resize){
            changedSize++;
            film.Layout(b.Width,b.Height);
            if(fadeQ>=0&&chosen!=null)settled=false;
            if(fadeQ<0)searchAt=-1;
        }
        return true;
    }
    bool Place() {
        int x=bench?SystemInformation.VirtualScreen.Left-box.Width-320:box.x;
        int y=bench?0:box.y;
        CreateHandle(new CreateParams{Caption="DunGlow · Welcome",
            Style=unchecked((int)0x80000000),ExStyle=NoBuffer|NonActivating|Tool|Layer,
            X=x,Y=y,Width=box.Width,Height=box.Height});
        if(!SetLayeredWindowAttributes(Handle,0,255,2))return false;
        film=new WelcomeLayer();
        film.PlayStyle=options;
        film.Init(Handle,box.Width,box.Height,Path.Combine(root,Master),true,options.Scene=="ink");
        if(!Guard() || !SetWindowPos(Handle,new IntPtr(bench?-2:-1),x,y,box.Width,box.Height,0x210))return false;
        Box actual;
        return GetWindowRect(Handle,out actual) && actual.x==x && actual.y==y && actual.Width==box.Width &&
               actual.Height==box.Height && Guard();
    }
    // Capture geometry can include the invisible resize frame, exclude it,
    // or describe just the client area. Map physical pixels once; no
    // multiplication by the monitor's logical scaling factor is needed.
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref XY point);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out Box bounds);
    static bool AsFrame(IntPtr hwnd,Box visible,int w,int h,out Box origin,out string name){
        Box raw,client;
        XY point=new XY();
        if(!GetWindowRect(hwnd,out raw))raw=visible;
        if(!GetClientRect(hwnd,out client)||!ClientToScreen(hwnd,ref point))client=visible;
        else{client.r+=point.x;client.x+=point.x;client.b+=point.y;client.y+=point.y;}
        var options=new[]{visible,raw,client};
        var labels=new[]{"extended","outer","client"};
        int best=100000;origin=visible;name="unmatched";
        for(int k=0;k<options.Length;k++){
            var rect=options[k];
            int error=Math.Abs(w-rect.Width)+Math.Abs(h-rect.Height);
            if(error<best){best=error;origin=rect;name=labels[k];}
        }
        // Fractional monitor scaling may leave a one or two pixel border
        // on each axis. Keep the physical origin, never fit to a guessed DPI.
        return Math.Abs(origin.Width-w)<=2&&Math.Abs(origin.Height-h)<=2;
    }
    sealed class Sample {
        internal Box size;
        internal int fw,fh,sidebar,streak;
        internal double at;
        internal uint rgb;
        internal string origin;
        internal MarkLocator.Match hit;
    }
    volatile Sample latest;
    volatile bool blank;
    bool StaticPaint(Sample s,double now) {
        return !blank && s!=null && s.size.Same(box) && now>=s.at && now-s.at<=1.9 &&
            state.count>=3 && Math.Abs(state.sidebar-s.sidebar)<=2 && state.at>=s.at;
    }
    volatile bool endFeed;
    MarkLocator.Match chosen;
    Sample opening;
    int relocations,changedSize,rechecks;
    volatile bool sawMark;
    bool settled;
    double searchAt=-1;
    bool singleLock;
    bool CaptureStable(Sample frame,double now) {
        return !blank && frame!=null && Ready(now) && frame.size.Same(box) && Math.Abs(frame.sidebar-state.sidebar)<=2 &&
               now-frame.at<=.81 && frame.at<=now+.065;
    }
    static bool SamePlace(MarkLocator.Match a,MarkLocator.Match b){
        return a!=null && b!=null && Math.Abs(a.X-b.X)<=1.45 && Math.Abs(a.Y-b.Y)<=1.45 && Math.Abs(a.Size-b.Size)<=1.7;
    }
    static bool Confirmed(Sample a){return a!=null && a.hit!=null && a.streak>=2;}
    // Back up the normal, two-frame lock with a separate structural signal.
    // A stationary Electron surface may only present one frame. Only a clear
    // contour in that frame, corroborated by the *later* composer location,
    // may substitute for a second sample. Never manufacture a landing point.
    static bool ComposerAgrees(MarkLocator.Match m,Rect edit,int width,int height){
        if(m==null||m.Confidence<.935||edit.IsEmpty||edit.Width<120||edit.Height<12||
           edit.X<0||edit.Width>width+4||edit.Top<=0||edit.Top>=height||
           m.Size<18||m.Size>Math.Min(240,height*.23)||m.Y<height*.18||
           m.Y+m.Size*.65>=edit.Top||m.X-m.Size*.6<=0||m.X+m.Size*.6>=width)return false;
        return Math.Abs((edit.X+edit.Width*.5)-m.X)<=Math.Max(38,Math.Max(m.Size*1.12,edit.Width*.093));
    }
    bool Lockable(Sample frame,double now) {
        if(frame==null||frame.hit==null||!Ready(now)||blank||!frame.size.Same(box))return false;
        if(Confirmed(frame)&&CaptureStable(frame,now))return true;
        var nav=state;
        return frame.origin!="unmatched"&&now-frame.at>=.075&&StaticPaint(frame,now)&&
            ComposerAgrees(frame.hit,nav.edit,box.Width,box.Height);
    }
    // A negative measurement is provisional while the title finishes its
    // entrance. These bounds only apply to the no-match path.
    static bool SearchFinished(double elapsed,Sample frame,double now) {
        if(elapsed<.38)return false;
        return frame==null || frame.hit==null || now-frame.at>=.245 || elapsed>=.64;
    }
    // Inspect only the verified window. No frame is saved or used as a visual.
    void ProbeWindow(){
        try{
            if(!Verified())return;
            long previous=0;
            using(var feed=new WindowFeed(target)) {
                while(!stop.WaitOne(7) && !endFeed && SameTarget()) {
                    Box v;
                    byte[] data;int w,h;long stamp;
                    if(!feed.TryGet(out data,out w,out h,out stamp))continue;
                    if(!Bounds(target,out v) || stamp<=previous)continue;
                    previous=stamp;
                    double age=Qpc-stamp/10000000.0;
                    if(age<-.055||age>.45||!Ready(Now))continue;
                    if(!ThemeColor.Drawable(data,w,h)){blank=true;latest=null;continue;}
                    var nav=state;
                    Box origin;
                    string basis;
                    bool exact=AsFrame(target,v,w,h,out origin,out basis);
                    if(!exact && (w<v.Width-100 || h<v.Height-115 || w>v.Width+86||h>v.Height+86))continue;
                    int side=nav.sidebar;
                    double center=double.NaN;
                    if(exact&&!nav.edit.IsEmpty&&nav.edit.Width>=120&&nav.edit.Top>h*.3){
                        Box outer;
                        if(GetWindowRect(target,out outer))
                            center=nav.edit.X+nav.edit.Width*.5+outer.x-origin.x;
                    }
                    var mark=exact?MarkLocator.Find(data,w,h,side,center):null;
                    if(mark!=null){
                        mark.X+=origin.x-v.x;mark.Y+=origin.y-v.y;
                        if(mark.X-mark.Size*.6<side-2 || mark.Y-mark.Size*.6<0 ||
                           mark.X+mark.Size*.6>v.Width || mark.Y+mark.Size*.6>v.Height)mark=null;
                    }
                    Box again;
                    if(!Bounds(target,out again)||!again.Same(v)||!SameTarget())continue;
                    uint rgb=mark!=null?mark.Paper:ThemeColor.Read(data,w,h,side);
                    var last=latest;
                    bool pair=last!=null && last.size.Same(v) && last.sidebar==side &&
                        last.origin==basis && (Now-last.at)<.80 &&
                        ((mark==null && last.hit==null)||SamePlace(mark,last.hit));
                    var next=new Sample{size=v,origin=basis,fw=w,fh=h,at=Now-age,sidebar=side,rgb=rgb,hit=mark,streak=pair?last.streak+1:1};
                    if(mark!=null)sawMark=true;
                    paintCount++;
                    latest=next;blank=false;
                    if(stop.WaitOne(fadeQ<0&&pair&&mark!=null?73:35))return;
                }
            }
        }catch(Exception e){if(!stop.WaitOne(0)&&!endFeed)feedError=e.HResult==0?-1:e.HResult;}
    }
    void Abort(string reason,int number) {result=reason;code=number;}
    void BeginFade(double pos,Sample fact){
        if(!Verified() || !Ready(Now) || !Guard())return;
        if(fact==null||fact!=latest||never||blank)return;
        double checkedAt=Now;
        bool live=CaptureStable(fact,checkedAt);
        if(!live&&(!StaticPaint(fact,checkedAt)||!Ping()))return;
        if(fact!=latest||!Ready(Now)||!Guard()||!fact.size.Same(box))return;
        var paint=fact;
        bool useMark=Lockable(fact,Now)&&film.HasVector;
        if(!useMark&&(mustMark||searchAt<0||!SearchFinished(Now-searchAt,fact,Now)))return;
        stableCount=state.count;
        theme=paint.rgb;
        drawableAt=paint.at;
        opening=fact;
        singleLock=useMark&&!Confirmed(fact);
        double light=(.2126*(theme>>16)+.7152*((theme>>8)&255)+.0722*(theme&255))/255.0;
        span=useMark?Style.Span+.135*WelcomeLayer.Curve((light-.12)/.79):1.072+.235*WelcomeLayer.Curve((light-.12)/.79);
        SetWindowLongW(Handle,ExStyle,GetWindowLongW(Handle,ExStyle)|Through|NonActivating);
        passed=(GetWindowLongW(Handle,ExStyle)&(Layer|Through|NonActivating))==(Layer|Through|NonActivating);
        if(!passed)return;
        if(useMark){
            chosen=fact.hit;
            film.BeginMark(chosen);
            settled=true;
        }
        fadeQ=Qpc;mediaAtFade=pos;
        if(!bench){atEdit=ReachesApp(state.edit);atSide=ReachesApp(SideTarget);}
    }
    void Play(){
        // Do not traverse the app's UI tree while the line art is being drawn.
        // Guard still tracks window identity, size and focus on every iteration.
        if(!options.FromBeginning)checker=Worker(CheckUI);
        if(!Place()){Abort("placement-failed",3);return;}
        if(bench){Directory.CreateDirectory("checks");observer=Worker(MeasureSurface);}
        double load=Now;
        while(!film.opened) {
            Application.DoEvents();
            if(!Guard()){Abort("target-left",3);return;}
            if(film.failure!=null||Now-load>6){Abort("open-failed",4);return;}
            Thread.Sleep(3);
        }
        if(film.CaptionError!="none"){Abort("caption-failed",17);return;}
        if(film.width!=3840 || film.height!=2160 || Math.Abs(film.duration-Runtime)>.04){Abort("invalid-media",4);return;}
        film.Cue(options.FromBeginning);
        double seeking=Now;
        while(!film.CueReady){
            Application.DoEvents();
            if(!Guard()){Abort("target-left",3);return;}
            if(film.failure!=null||Now-seeking>2){Abort("unable-to-cue",4);return;}
            Thread.Sleep(5);
        }
        // Showing an empty HWND during Media Foundation startup could block
        // input. Show it only after decoding and cueing both succeeded.
        if(!Guard()||!SetWindowPos(Handle,new IntPtr(bench?-2:-1),0,0,0,0,0x253)){
            Abort("target-left",3);return;
        }
        firstQ=Qpc;film.Play();
        double last=-2,advanced=Now,at=Now,gate=late?Resolved+3.78:Resolved;
        bool lit=false;double titleAt=-100,blendAt=-100;
        while(true) {
            Application.DoEvents();
            if(!Guard()){Abort("target-left",3);return;}
            double now=Now;
            double position=film.Position-1.80;
            if(checker==null && position>=.12)checker=Worker(CheckUI);
            if(!lit){
                double elapsed=position+options.Delay;
                film.Startup(elapsed);
                if(elapsed>.156)lit=true;
            }
            // Skip redundant COM property updates between presentation slots.
            if(Math.Abs(position-titleAt)>=.007 || position>=StrokePlan.Out && titleAt<StrokePlan.Out){
                film.ClockTitle(position);titleAt=position;
            }
            if(film.failure!=null || film.ended || position<last-.060) {Abort("decoder-discontinuity",4);return;}
            if(position>last+.0001){last=position;advanced=now;}
            if(now-advanced>.85 || Qpc-firstQ>=18.85){Abort("playback-timeout",5);return;}
            if(fadeQ<0){
                if(Ready(now) && stableAt<0)stableAt=now;
                if(!never && capture==null && position>=gate-1.10 && Ready(now))capture=Worker(ProbeWindow);
                var fact=latest;
                if(position>=gate && !never && Ready(now) &&
                   (CaptureStable(fact,now)||StaticPaint(fact,now))){
                    if(searchAt<0)searchAt=now;
                    double elapsed=now-searchAt;
                    if((film.HasVector&&Lockable(fact,now))||(!mustMark&&SearchFinished(elapsed,fact,now))){
                        BeginFade(position,fact);
                    }
                    if(fadeQ<0&&!mustMark)film.PrepareExit(elapsed);
                }
                if(fadeQ<0 && (position>LastGate||feedError!=0&&position>gate+.80)){
                    // This is a failed launch, never an accepted handoff.
                    // Even on failure remove the guard gently, within the time budget.
                    double endStart=Now;
                    while(Guard() && Now-endStart<.67) {
                        Application.DoEvents();film.Blend((Now-endStart)/.67);
                        Thread.Sleep(4);
                    }
                    Abort("not-ready",5);return;
                }
            }
            if(fadeQ>=0) {
                double t=Qpc-fadeQ;
                if(t-blendAt<.0065 && t<span){Thread.Sleep(2);continue;}
                blendAt=t;
                if(fadeTicks>0)maxGap=Math.Max(maxGap,now-at);
                fadeProgress=t/span;
                if(chosen!=null&&fadeProgress<.68){
                    var fact=latest;
                    if(Lockable(fact,now)){
                        if(!SamePlace(chosen,fact.hit)){
                            chosen=fact.hit;
                            film.Refine(chosen,fadeProgress);
                            rechecks++;
                        }
                        settled=true;
                    }
                }
                if(fadeProgress>.70)endFeed=true;
                film.Blend(fadeProgress);fadeTicks++;at=now;
                if(fadeProgress>=1) {
                    fadeSeconds=t;
                    if(mustMark && (chosen==null||!settled))Abort("no-native-mark",9);
                    else Abort(bench?"bench-completed":"live-completed",0);
                    return;
                }
            }
            Thread.Sleep(fadeQ<0?6:4);
        }
    }
    // The diagnostic stream observes our own transparent surface offscreen.
    // Only aggregate pixel statistics and times are retained. It never
    // consumes the desktop or application pixels behind that surface.
    Thread observer;
    void MeasureSurface() {
        try {
            using(var output=new StreamWriter(Path.Combine("checks",Prefix+(never?"absent-alpha.csv":late?"late-alpha.csv":"alpha.csv"))))
            using(var feed=new WindowFeed(Handle,true)) {
                output.WriteLine("time,stamp,g,a,lo,hi,mad,centre_alpha,edge_alpha,w,h");
                byte[] old=null;
                while(!stop.WaitOne(0)){
                    byte[] b;int w,h;long stamp;
                    if(!feed.TryGet(out b,out w,out h,out stamp)){Thread.Sleep(1);continue;}
                    if(old==null||old.Length!=b.Length)old=new byte[b.Length];
                    long gray=0,alpha=0,c=0,e=0;
                    int n=0,lo=255,hi=0,mad=0;
                    for(int i=0;i<b.Length;i+=268) {
                        gray+=b[i+1];alpha+=b[i+3];
                        lo=Math.Min(lo,b[i+1]);hi=Math.Max(hi,b[i+1]);
                        mad+=Math.Abs(old[i+1]-b[i+1]);old[i+1]=b[i+1];n++;
                    }
                    for(int v=-5;v<=5;v++)for(int u=-5;u<=5;u++) {
                        c+=b[4*((h/2+v*2)*w+(w/2+u*2))+3];
                        e+=b[4*((h/2+v*2)*w+(w/12+u*2))+3];
                    }
                    output.WriteLine(String.Format(Invariant,"{0:F6},{1:F6},{2:F3},{3:F3},{4},{5},{6:F4},{7:F3},{8:F3},{9},{10}",Qpc,stamp*1e-7,(double)gray/n,(double)alpha/n,lo,hi,(double)mad/n,c/121.0,e/121.0,w,h));
                }
            }
        } catch(Exception e){ File.WriteAllText("checks/observer-error.txt",e.GetType().Name+" "+e.HResult); }
    }
    byte Outcome(){
        if(code==0 && result=="live-completed"){
            if(chosen!=null&&settled&&fadeProgress>=1&&film!=null&&
               Math.Abs(film.X-chosen.X)<.6&&Math.Abs(film.Y-chosen.Y)<.6&&
               Math.Abs(film.Edge-chosen.Size)<.6)return LandingStatus.Aligned;
            if(chosen!=null)return LandingStatus.Unverified;
            if(sawMark&&film!=null&&!film.HasVector)return LandingStatus.Unavailable;
            return sawMark?LandingStatus.Unstable:LandingStatus.NoMark;
        }
        if(code==2||code==3||code==13)return LandingStatus.Interrupted;
        if(code==4||code==17)return LandingStatus.Unavailable;
        if(code==5){
            if(stableAt<0)return LandingStatus.NotReady;
            return paintCount==0||blank?LandingStatus.NoFrame:LandingStatus.TimedOut;
        }
        return LandingStatus.Unverified;
    }
    int Run(){
        Directory.SetCurrentDirectory(root);
        if(!File.Exists(Master))return 4;
        options=Style.Read(root);
        // Use one local day for the greeting, the daily gate and the completed launch.
        DateTime launched=DateTime.Now;
        if(!bench&&!test){
            var policy=OpeningPolicy.Read(root);
            if(!policy.Due(options.Personal,launched)){
                LandingStatus.Report(root,LandingStatus.Today);
                return 0; // The caller already launched Codex. Do not create a window.
            }
            options=policy.Resolve(options,launched,new Random());
        }
        bool started=false;
        try{
            if(recordStart){
                startEvent=CodexLaunch.Current(watchedRecord);
                if(startEvent==null){Abort("no-fresh-main-launch",12);return code;}
            }
            while(!FindTarget() && Now<(recordStart?16:selected!=0?1:25)){
#if WALL_PLAYER
                if(wallIntro!=null&&!wallIntro.Current())break;
#endif
                Thread.Sleep(recordStart?28:70);
            }
            if(target==IntPtr.Zero || !Verified()){Abort("no-codex-target",2);}
            else if(recordStart&&(!startEvent.Owns(pid)||!startEvent.VerifyProcess()))Abort("target-instance-changed",13);
            else if(recordStart&&watchedRecord==0&&!startEvent.Consume(Path.Combine(root,"checks")))Abort("already-seen",14);
            else {
                started=!test&&!bench;
                if(started)LandingStatus.Report(root,LandingStatus.Playing);
                timeBeginPeriod(1);try{Play();}finally{timeEndPeriod(1);}
            }
        } catch(Exception e){Abort(e.GetType().Name+"-"+e.HResult.ToString("X8"),6);}
        finally {
            stop.Set();
            before=StillForeground();
            if(Handle!=IntPtr.Zero) {
                SetWindowPos(Handle,IntPtr.Zero,0,0,0,0,0x97);
                DestroyHandle();
            }
            closedQ=Qpc;
            after=StillForeground();
            afterSide=after&&ReachesApp(SideTarget);afterEdit=after&&ReachesApp(state.edit);
            exitMs=(Qpc-closedQ)*1000;
            if(!bench && code==0 && (!before||!after||!afterEdit))Abort("handoff-unverified",8);
            if(started){
                LandingStatus.Report(root,Outcome());
                OpeningPolicy.SaveIfComplete(root,options,launched,code==0&&result=="live-completed");
            }
            if(test)try{Log();}catch {code=7;}
            if(film!=null)film.Dispose();
            if(observer!=null)observer.Join(500);
            if(capture!=null)capture.Join(450);
            if(checker!=null)checker.Join(100);
            if((observer==null||!observer.IsAlive) && (checker==null||!checker.IsAlive) && (capture==null||!capture.IsAlive))stop.Dispose();
        }
        return code;
    }
    void Log() {
        Directory.CreateDirectory("checks");
        var log=new StringBuilder();
        log.AppendFormat(Invariant,"mode={0} result={1} exit={2} realHandoff={3} foreground={4}\r\n",bench?"bench":"live",code,result,!bench&&result=="live-completed"&&code==0,after);
        log.AppendFormat(Invariant,"size={0}x{1} source={2}x{3} ready={4} probes={5} stableAtEntry={6} sidebarPx={7} framesChecked={8} theme={9:X6}\r\n",
            box.Width,box.Height,film==null?0:film.width,film==null?0:film.height,state.reason,state.attempts,stableCount,state.sidebar,paintCount,theme);
        log.AppendFormat(Invariant,"visibleSeconds={0:F5} mediaAtEntry={1:F5} fadeDuration={2:F5} fadeCallbacks={3} maxFadeGapMs={4:F1} requestedFade={5:F4}\r\n",
            firstQ>0?closedQ-firstQ:0,mediaAtFade,fadeSeconds,fadeTicks,maxGap*1000,span);
        log.AppendFormat(Invariant,"startQpc={0:F6} fadeQpc={1:F6} finishQpc={2:F6} readyAt={3:F4} drawnAt={4:F4} exitCheckMs={5:F3}\r\n",
            firstQ,fadeQ,closedQ,stableAt,drawableAt,exitMs);
        log.AppendFormat(Invariant,"passThrough={0} sidebarDuringFade={1} editorDuringFade={2} sidebarAfter={3} editorAfter={4} feedError=0x{5:X8}\r\n",
            passed,atSide,atEdit,afterSide,afterEdit,feedError);
        bool paired=chosen!=null&&settled&&fadeProgress>=1&&code==0;
        log.AppendFormat(Invariant,"markFound={0} docked={1} required={2} markFrames={3} surface={4}x{5} origin={6} vector={7} vectorError={8} moved={9} resized={10} refined={11}\r\n",
            chosen!=null,paired,mustMark,opening==null?0:opening.streak,opening==null?0:opening.fw,opening==null?0:opening.fh,
            opening==null?"none":opening.origin,film!=null&&film.HasVector,film==null?"none":film.VectorError,relocations,changedSize,rechecks);
        if(chosen!=null)log.AppendFormat(Invariant,"markX={0:F3} markY={1:F3} markSize={2:F3} confidence={3:F4} paper={4:X6} ink={5:X6} actualX={6:F3} actualY={7:F3} actualSize={8:F3}\r\n",
            chosen.X,chosen.Y,chosen.Size,chosen.Confidence,chosen.Paper,chosen.Ink,film.X,film.Y,film.Edge);
        log.AppendFormat(Invariant,"singleLock={0}\r\n",singleLock);
        log.AppendFormat(Invariant,"caption={0} captionError={1}\r\n",film==null?0:film.CaptionRuns,film==null?"none":film.CaptionError);
        log.AppendFormat(Invariant,"face={0}\r\n",film==null?"none":film.CaptionFace);
        if(recordStart)log.AppendFormat(Invariant,"sourceEvent=201 eventValidated={0} windowBound={1}\r\n",startEvent!=null,target!=IntPtr.Zero);
        string file=recordStart?(startEvent==null?"ignored":"start"):bench?(never?"unavailable":late?"late":"bench"):(selected!=0?"record":"live");
        File.WriteAllText(Path.Combine("checks",Prefix+file+".txt"),log.ToString(),Encoding.UTF8);
    }
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint color,byte alpha,uint flags);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint m);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint m);
    [DllImport("kernel32.dll")] static extern SafeWaitHandle OpenProcess(uint access,bool inherit,uint id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern bool QueryFullProcessImageNameW(SafeWaitHandle p,uint flags,StringBuilder path,ref uint length);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetPackageFamilyName(SafeWaitHandle p,ref uint size,StringBuilder family);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint relation);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll",ExactSpelling=true)] static extern IntPtr SendMessageTimeoutW(IntPtr hwnd,uint msg,UIntPtr wp,IntPtr lp,uint flags,uint ms,out UIntPtr result);
    [DllImport("user32.dll",ExactSpelling=true)] static extern int SetWindowLongW(IntPtr hwnd,int index,int value);
    [DllImport("user32.dll",ExactSpelling=true)] static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetClassNameW(IntPtr hwnd,StringBuilder name,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int Frame(IntPtr hwnd,int key,out Box r,int size);
    [DllImport("dwmapi.dll",EntryPoint="DwmGetWindowAttribute")] static extern int Cloak(IntPtr hwnd,int key,out int cloaked,int size);
}
