// NightCity / Glide. One DWM visual for the footage. All opacity changes
// apply to this window only; the app below is never sampled for presentation.
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Diagnostics;
using System.Numerics;
using System.IO;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

internal sealed class WelcomeLayer : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Opts { public int cb, thread, apartment; }
    [DllImport("CoreMessaging.dll", ExactSpelling=true)]
    static extern int CreateDispatcherQueueController(Opts opts,out IntPtr result);
    [ComImport,Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopInterop {
        [PreserveSig] int CreateDesktopWindowTarget(IntPtr hwnd,[MarshalAs(UnmanagedType.Bool)] bool foreground,out IntPtr dst);
        [PreserveSig] int EnsureOnThread(uint threadId);
    }
    DispatcherQueueController queue;
    Compositor compositor;
    DesktopWindowTarget target;
    SpriteVisual frame,ground;
    ContainerVisual field;
    LayerVisual dock;
    VectorPen pen;
    LetterMotion text;
    internal Style PlayStyle { get; set; }
    SceneVisual custom;
    bool customComplete;
    double customStamp=-10;
    internal bool CustomVideoPlaying {get{return custom!=null&&custom.VideoStarted;}}
    internal string CaptionError="none";
    internal string CaptionFace="none";
#if OWN_LAYER_TEST
    internal string TextFixture=null;
    internal void GlyphsOnly(){ frame.Opacity=0; if(dock!=null)dock.Opacity=0; }
#endif
#if STUDIO
    internal Style PreviewStyle;
    internal void Retreat(double elapsed){field.Opacity=(float)(1-Curve(elapsed));}
#endif
    internal int CaptionRuns{get{return text==null?0:text.Count;}}
    internal int Strokes{get{return text==null?0:text.Strokes;}}
    internal void Startup(double elapsed){field.Opacity=(float)Unit(.00,.156,elapsed);}
    internal void ClockTitle(double pos){
        if(text!=null)text.At(pos);
        if(custom!=null&&!customComplete&&aim==null)DrawCustom(pos+1.8);
    }
    void DrawCustom(double t){
        if(t-customStamp<.005&&t>=customStamp&&t<Style.Gate+1.8)return;
        customStamp=t;
        custom.Frame(t);
        dock.Opacity=1;
        if(t<=2.06)ground.Opacity=0;
        else {
            ground.Opacity=1;
            cover.EllipseCenter=new Vector2(.5f,.5f);
            cover.EllipseRadius=new Vector2(.50f*(float)(H/W),.50f);
            for(int i=0;i<shield.Length;i++)shield[i].Color=SceneTiming.Sky(t,i/(double)(shield.Length-1));
        }
        pen.Pose(W*.5,H*.5,MovieEdge,0,Tint(0xE8F1FE,0xE8F1FE,0,1));
        pen.Trace(t);
        if(t>=Style.Gate+1.8)customComplete=true;
    }
    CompositionRadialGradientBrush cover;
    CompositionColorGradientStop[] shield;
    double W,H,lastPhase;
    MarkLocator.Match aim;
    struct Location {public double x,y,size;}
    Location initial;
    double trackStart;

    internal bool HasVector{get{return pen!=null;}}
    internal string VectorError="none";
    internal double X,Y,Edge;
    CompositionSurfaceBrush brush;
    MediaPlayerSurface media;
    FramePresenter presenter;
    long cuedAt,startedAt;
    internal bool DirectFrames {get{return presenter!=null;}}
    MediaSource src;
    MediaPlayer player;
    CompositionMaskBrush mask;
    CompositionRadialGradientBrush iris;
    CompositionColorGradientStop[] stops;
    internal volatile bool opened,ended;
    internal volatile string failure;
    internal int width,height;
    internal double duration;
    internal double Position {
        get {
            if(custom!=null)return custom.Seconds;
            if(presenter!=null && (presenter.Failed ||
               (startedAt!=0 && Stopwatch.GetTimestamp()-startedAt>Stopwatch.Frequency/3 && presenter.Stalled)))
                SystemSurface();
            return player.PlaybackSession.Position.TotalSeconds;
        }
    }
    // A device can reject shared video textures, e.g. on a remote desktop.
    // Keep the original MediaPlayer, source, clock, caption and transition.
    void SystemSurface(){
        if(presenter!=null){
            presenter.Dispose();presenter=null;
            if(player.IsVideoFrameServerEnabled)player.IsVideoFrameServerEnabled=false;
        }
        media=player.GetSurface(compositor);
#if CLEAR
        player.SetSurfaceSize(new Windows.Foundation.Size(3840,2160));
#endif
        brush.Surface=media.CompositionSurface;
    }
    internal void Init(IntPtr hwnd,int w,int h,string file,bool gradient,bool directInk=false) {
        if(DispatcherQueue.GetForCurrentThread()==null) {
            IntPtr q;
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new Opts {cb=12,thread=2,apartment=2},out q));
            try{queue=(DispatcherQueueController)Marshal.GetObjectForIUnknown(q);}finally{Marshal.Release(q);}
        }
        compositor=new Compositor();
        IntPtr p;
        Marshal.ThrowExceptionForHR(((DesktopInterop)(object)compositor).CreateDesktopWindowTarget(hwnd,true,out p));
        try {target=(DesktopWindowTarget)Marshal.GetObjectForIUnknown(p);}finally{Marshal.Release(p);}
        frame=compositor.CreateSpriteVisual();
        field=compositor.CreateContainerVisual();
        target.Root=field;
        field.Children.InsertAtTop(frame);
        field.Size=frame.Size=new Vector2(w,h);
        W=w; H=h;
#if !OWN_LAYER_TEST
        field.Opacity=0; // Never expose an uninitialised or black decoding surface.
#endif
        // A single native layer transfers coverage to the underlying
        // window as one unit. Its children never use application imagery.
        try {
            dock=compositor.CreateLayerVisual();
            ground=compositor.CreateSpriteVisual();
            ground.Size=dock.Size=field.Size;
            cover=compositor.CreateRadialGradientBrush();
            shield=new CompositionColorGradientStop[33];
            for(int i=0;i<shield.Length;i++){
                var s=compositor.CreateColorGradientStop(i/(float)(shield.Length-1),Color.FromArgb(255,23,24,25));
                shield[i]=s; cover.ColorStops.Add(s);
            }
            ground.Brush=cover;
            dock.Opacity=0;
            pen=new VectorPen(compositor,w,h);
            dock.Children.InsertAtBottom(ground);
            dock.Children.InsertAtTop(pen.visual);
            field.Children.InsertAtBottom(dock);
        }catch(Exception e){VectorError=e.GetType().Name+"_"+e.HResult.ToString("X8");pen=null;}
        Style choice=PlayStyle;
        try{
            string path=Path.Combine(Path.GetDirectoryName(file),"Welcome.txt");
#if OWN_LAYER_TEST
            if(!string.IsNullOrEmpty(TextFixture))path=TextFixture;
#endif
#if STUDIO
            choice=PreviewStyle??choice;
#endif
            if(choice==null)choice=Style.Read(Path.GetDirectoryName(path));
            string where=Path.GetDirectoryName(file);
#if OWN_LAYER_TEST
            if(!string.IsNullOrEmpty(TextFixture)&&Directory.Exists(Path.Combine(Path.GetDirectoryName(path),"Fonts")))where=Path.GetDirectoryName(path);
#endif
            var plan=new StrokePlan(choice,where);
            CaptionFace=plan.Face.Tag;
            if(plan.Pieces.Count>0)text=new LetterMotion(compositor,field,w,h,plan);
        }catch(Exception e){
#if OWN_LAYER_TEST
            Console.WriteLine(e.ToString());
#endif
            CaptionError=e.GetType().Name+"_"+e.HResult.ToString("X8");}
        if(choice!=null&&choice.Background!=null){
            if(pen==null||!choice.Background.Available())throw new InvalidDataException("自定义背景不可用。");
            custom=new SceneVisual(choice.Background);
            custom.Attach(compositor,field);
            width=3840;height=2160;duration=13.6;opened=true;
            DrawCustom(0);
            return;
        }
        player=new MediaPlayer();
        player.AutoPlay=false;
        player.IsMuted=true;
        player.IsLoopingEnabled=false;
        player.CommandManager.IsEnabled=false;
        player.MediaOpened+=(s,e)=>{
            width=(int)s.PlaybackSession.NaturalVideoWidth;
            height=(int)s.PlaybackSession.NaturalVideoHeight;
            duration=s.PlaybackSession.NaturalDuration.TotalSeconds;
            opened=true;
        };
        player.MediaEnded+=(s,e)=>{ended=true;};
        player.MediaFailed+=(s,e)=>{failure="decode "+e.Error+" "+e.ExtendedErrorCode;};
        brush=compositor.CreateSurfaceBrush();
        if(directInk){
            presenter=new FramePresenter();
            try{
                presenter.Start(compositor,player);
                brush.Surface=presenter.Surface;
            }catch(Exception){SystemSurface();}
        }else SystemSurface();
        brush.Stretch=CompositionStretch.UniformToFill;
        brush.BitmapInterpolationMode=CompositionBitmapInterpolationMode.Linear;
        if(gradient) {
            mask=compositor.CreateMaskBrush();mask.Source=brush;
            iris=compositor.CreateRadialGradientBrush();
            iris.EllipseCenter=new Vector2(.5f,.5f);
            iris.EllipseRadius=new Vector2(.61f*h/w,.61f);
            stops=new CompositionColorGradientStop[21];
            for(int i=0;i<stops.Length;i++){
                var stop=compositor.CreateColorGradientStop(i/(float)(stops.Length-1),Color.FromArgb(255,255,255,255));
                iris.ColorStops.Add(stop);stops[i]=stop;
            }
            mask.Mask=iris;frame.Brush=mask;
        } else frame.Brush=brush;
        src=MediaSource.CreateFromUri(new Uri(Path.GetFullPath(file)));
        player.Source=src;
    }
#if OWN_LAYER_TEST
    internal readonly System.Collections.Generic.List<LetterMotion> Compare=new System.Collections.Generic.List<LetterMotion>();
    internal void AddRow(StrokePlan plan,double midX,double midY,int w,int h){
        if(text!=null)text.At(-1);
        var sub=compositor.CreateContainerVisual();
        sub.Size=new Vector2(w,h);
        var box=plan.Place(w,h,false);
        sub.Offset=new Vector3((float)(midX-box.x),(float)(midY-box.y),0);
        field.Children.InsertAtTop(sub);
        Compare.Add(new LetterMotion(compositor,sub,w,h,plan));
    }
    int stamped;
    internal int Stamp {get{return System.Threading.Volatile.Read(ref stamped);}}
    internal void SeekStart(){
        player.PlaybackSession.SeekCompleted+=(a,b)=>System.Threading.Interlocked.Increment(ref stamped);
    }
    internal void Seek(double sec){player.PlaybackSession.Position=TimeSpan.FromTicks((long)Math.Round(sec*10000000));}
    internal void Step(){player.StepForwardOneFrame();}
#endif
#if OWN_LAYER_TEST || STUDIO
    SpriteVisual plain;
    // For our offline sample, a neutral target mark stays behind the
    // authored cover during handoff. No other app's window is acquired.
    VectorPen destination;
    internal void DemoMark(MarkLocator.Match m) {
        destination=new VectorPen(compositor,(int)W,(int)H);
        destination.Pose(m.X,m.Y,m.Size,1,Tint(m.Ink,m.Ink,0,1));
        field.Children.InsertAtBottom(destination.visual);
        PlainBacking(m.Paper);
    }
    internal void PlainBacking(uint rgb){
        plain=compositor.CreateSpriteVisual();
        plain.Size=field.Size;
        plain.Brush=compositor.CreateColorBrush(Tint(rgb,rgb,0,1));
        field.Children.InsertAtBottom(plain);
    }
#endif
    volatile bool seekDone;
    internal bool CueReady {
        get {
            if(!seekDone)return false;
            if(custom!=null)return custom.Prepared||Stopwatch.GetTimestamp()-cuedAt>Stopwatch.Frequency*1.45;
            if(presenter==null)return true;
            if(!presenter.Failed && presenter.Ready)return true;
            if(!presenter.Failed && Stopwatch.GetTimestamp()-cuedAt<Stopwatch.Frequency/6)return false;
            SystemSurface();
            return true;
        }
    }
    internal void Cue(bool ink){
        if(ink||custom!=null){cuedAt=Stopwatch.GetTimestamp();seekDone=true;return;}
        // The second opening is the original IDR at slot 108. The surface
        // stays transparent while Media Foundation seeks to that packet.
        seekDone=false;
        player.PlaybackSession.SeekCompleted+=(a,b)=>{seekDone=true;};
        player.PlaybackSession.Position=TimeSpan.FromTicks(18000000);
    }
    internal void Play(){
        startedAt=Stopwatch.GetTimestamp();
        if(custom!=null)custom.Start();else player.Play();
    }
    internal static double Curve(double q) {
        q=Math.Max(0,Math.Min(1,q));
        return q*q*q*(q*(q*6-15)+10);
    }
    static double Unit(double lo,double hi,double p){return Curve((p-lo)/(hi-lo));}
    static double Mix(double a,double b,double x){return a+(b-a)*x;}
    static byte Byte(double v){return (byte)Math.Max(0,Math.Min(255,Math.Round(v)));}
    static uint Channel(uint c,int shift){return (c>>shift)&255;}
    static Color Tint(uint a,uint b,double s,double opacity){
        return Color.FromArgb(Byte(opacity*255),
            Byte(Mix(Channel(a,16),Channel(b,16),s)),
            Byte(Mix(Channel(a,8),Channel(b,8),s)),Byte(Mix(a&255,b&255,s)));
    }
    internal void Layout(int w,int h){
        if(aim!=null && W>0&&H>0 && (W!=w||H!=h)){
            // Remap the already visible path with the window. Work on a copy:
            // never mutate a match that belongs to the worker thread.
            double rx=w/W,ry=h/H,rs=Math.Max(w,h*16.0/9)/Math.Max(W,H*16.0/9);
            initial.x*=rx;initial.y*=ry;initial.size*=rs;
            aim=new MarkLocator.Match{X=aim.X*rx,Y=aim.Y*ry,Size=aim.Size*Math.Min(rx,ry),Paper=aim.Paper,Ink=aim.Ink,Confidence=aim.Confidence};
        }
        W=w;H=h;
        if(text!=null)text.Layout(w,h);
        field.Size=frame.Size=new Vector2(w,h);
        if(pen!=null)pen.visual.Size=ground.Size=dock.Size=field.Size;
        if(custom!=null){
            custom.Resize(field.Size);
            if(aim==null){customStamp=-10;DrawCustom(custom.Seconds);}
            else Blend(lastPhase);
            return;
        }
        if(aim==null){
            if(iris==null)return;
            iris.EllipseRadius=new Vector2(.61f*h/w,.61f);
        }else{
            frame.CenterPoint=new Vector3(w*.5f,h*.5f,0);
            Blend(lastPhase);
        }
    }
    internal void BeginMark(MarkLocator.Match m){
        if(m==null||!HasVector)return;
        if(custom!=null&&!customComplete)DrawCustom(Style.Gate+1.8);
        aim=m;
        frame.CenterPoint=new Vector3((float)(W*.5),(float)(H*.5),0);
        initial=new Location{x=W*.5,y=H*.5,size=MovieEdge};
        trackStart=.178;
        X=initial.x;Y=initial.y;Edge=initial.size;
        Guided(0);
    }
    internal double MovieEdge {get{return Math.Max(W,H*16.0/9)*167.5/1280*.825;}}
    internal void Refine(MarkLocator.Match m,double phase){
        if(aim==null||m==null||phase>=.70)return;
        initial=new Location{x=X,y=Y,size=Edge};
        trackStart=Math.Max(.178,phase);
        aim=m;
    }
    // When a page is still painting its mark, soften the edges of the
    // moving footage behind the original icon. Keep the real page fully
    // covered until the target is measured or the search has ended.
    double preparation;
    internal void PrepareExit(double elapsed){
        if(stops==null||aim!=null||!HasVector||shield==null)return;
        double q=.44*Unit(0,.535,elapsed);
        if(q<=preparation+.0003)return;
        preparation=q;
        double r=.495*Math.Min(W,H);
        iris.EllipseRadius=new Vector2((float)(r/W),(float)(r/H));
        cover.EllipseCenter=new Vector2(.5f,.5f);
        cover.EllipseRadius=new Vector2(.5f,.5f);
        var dusk=Tint(0x1D233C,0x1D233C,0,1);
        foreach(var s in shield)s.Color=dusk;
        dock.Opacity=1;
        for(int i=0;i<stops.Length;i++){
            double outside=Unit(.30,1,i/(double)(stops.Length-1));
            stops[i].Color=Color.FromArgb(Byte(255*(1-preparation*outside)),255,255,255);
        }
    }
    void Guided(double progress) {
        // Hide the movie's own borders before scaling it. The first marks
        // are fully exposed while the last stroke is being written.
        double radius=.495*Math.Min(W,H);
        if(custom==null){
        iris.EllipseRadius=new Vector2((float)(radius/W),(float)(radius/H));
        for(int i=0;i<stops.Length;i++){
            double r=i/(double)(stops.Length-1);
            double outside=Unit(.30,1,r);
            double alpha=(1-preparation*outside)*(1-Unit(Mix(.191,0,outside),Mix(.648,.176,outside),progress));
            stops[i].Color=Color.FromArgb(Byte(255*alpha),255,255,255);
        }
        }
        double p=Unit(trackStart,.828,progress);
        double vertical=p+.068*4*p*(1-p);
        X=Mix(initial.x,aim.X,p);
        Y=Mix(initial.y,aim.Y,vertical);
        Edge=Mix(Mix(initial.size,aim.Size,p),initial.size*Math.Pow(aim.Size/initial.size,p),.49);
        float z=(float)(Edge/MovieEdge);
        frame.Scale=new Vector3(z,z,1);
        frame.Offset=new Vector3((float)(X-W*.5),(float)(Y-H*.5),0);
        double narrow=Unit(.376,.82,progress);
        double settle=Unit(.168,.823,progress);
        var tone=Tint(0xE8F1FE,aim.Ink,settle,1);
        if(((aim.Paper>>8)&255)>155) {
            tone=settle<.55?Tint(0xE8F1FE,0x559DCE,Unit(0,.55,settle),1):
                                 Tint(0x559DCE,aim.Ink,Unit(.55,1,settle),1);
        }
        pen.Pose(X,Y,Edge,narrow,tone);
        // Reveal the surrounding UI early, but keep its heading out of the
        // travelling glyph. In the last few frames only the native glyph's
        // own footprint stays covered. No title strings are needed.
        cover.EllipseCenter=new Vector2((float)(aim.X/W),(float)(aim.Y/H));
        cover.EllipseRadius=new Vector2((float)(8*aim.Size/W),(float)(5*aim.Size/H));
        double reveal=Unit(.137,.854,progress);
        double clear=1-Unit(.67,1.04,(Y+Edge*.53-aim.Y)/aim.Size);
        double heading=Unit(.585,.846,progress)*clear;
        double paper=Unit(.035,.686,progress);
        for(int i=0;i<shield.Length;i++){
            double r=i/(double)(shield.Length-1);
            double local=Unit(.115,.202,r);
            double exposed=Mix(heading,reveal,Unit(.51,1,r));
            shield[i].Color=Tint(0x1D233C,aim.Paper,paper,1-exposed*local);
        }
        dock.Opacity=(float)(1-Unit(.826,1,progress));
    }
    internal void Blend(double progress) {
        lastPhase=progress;
        if(aim!=null){Guided(progress);return;}
        if(custom!=null){dock.Opacity=(float)(1-Curve(progress));return;}
        if(stops==null) {frame.Opacity=(float)(1-Curve(progress));return;}
        if(preparation>0)dock.Opacity=(float)(1-Curve(progress));
        for(int i=0;i<stops.Length;i++){
            double r=i/(double)(stops.Length-1);
            double delay=.148*(1-Curve(r*1.27-.06));
            int a=(int)Math.Round(255*(1-preparation*Unit(.30,1,r))*(1-Curve((progress-delay)/.852)));
            stops[i].Color=Color.FromArgb((byte)a,255,255,255);
        }
    }
    public void Dispose(){
        if(target!=null)try{target.Root=null;}catch{}
        if(custom!=null)custom.Dispose();
        if(presenter!=null)presenter.Dispose();
#if OWN_LAYER_TEST
        foreach(var letter in Compare)letter.Dispose();
#endif
#if OWN_LAYER_TEST || STUDIO
        if(destination!=null)destination.Dispose();
        if(plain!=null)plain.Dispose();
#endif
        if(text!=null)try{text.Dispose();}catch{}
        if(pen!=null)try{pen.Dispose();}catch{}
        if(stops!=null)foreach(var st in stops)if(st!=null)try{st.Dispose();}catch{}
        if(shield!=null)foreach(var st in shield)if(st!=null)try{st.Dispose();}catch{}
        foreach(var node in new IDisposable[]{frame,ground,cover,dock,field,mask,iris,brush,media,player,src,target,compositor}) {
            if(node!=null)try {node.Dispose();}catch{}
        }
        if(queue!=null)try{GC.KeepAlive(queue.ShutdownQueueAsync());}catch{}
    }
}
