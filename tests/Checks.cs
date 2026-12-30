using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Collections.Generic;
using NightCity.WelcomeDesk;
using S=global::Style;
class Checks {
    static int checks;
    public static void Assert(bool ok,string item){
        if(!ok)throw new Exception("FAILED "+item);
        checks++;
    }
    static void Guard(Action run,string item){
        try{run();}catch(Exception){checks++;return;}
        throw new Exception("NOT BLOCKED "+item);
    }
    static string PathIn(string name){return Path.Combine(ShareHost.Root,name);}
    static readonly UTF8Encoding utf=new UTF8Encoding(false,true);
    static void Write(string name,string value){File.WriteAllText(PathIn(name),value,utf);}
    static void Config(){
        // Call only in a fresh, isolated test directory.
        Assert(!Directory.Exists(ShareHost.Root),"new sandbox");
        Directory.CreateDirectory(ShareHost.Root);
        string dir=ShareHost.Root;
        S before=WelcomeStore.Read();
        Assert(!before.Quick&&before.Visible&&before.Text=="Welcome ：）"&&before.Font=="signature","public defaults");
        Write("Welcome.txt","Welcome NightCity");Write("Welcome.font","tech");
        var prior=WelcomeStore.Read();
        Assert(prior.Text=="Welcome NightCity"&&prior.Font=="tech","legacy");
        var p=new S{Text="NightCity",Font="round",Scene="photo",Mode="rise",Size=125,Tone=3,Quick=true};
        WelcomeStore.Save(p,prior);
        Assert(S.Read(dir).Same(p)&&WelcomeStore.Read().Same(p),"write round trip");
        Assert(File.ReadAllText(PathIn("Welcome.txt.bak"))==prior.Text,"backup caption");
        Assert(File.ReadAllText(PathIn("Welcome.font.bak"))=="tech","backup typeface");
        Guard(()=>WelcomeStore.Save(new S(),prior),"foreign write");
        Assert(WelcomeStore.Read().Same(p),"stale configuration not overwritten");
        S n=p.Copy();n.Text="你好，夜之城！";n.Visible=false;n.Mode="mist";
        WelcomeStore.Save(n,p);
        Assert(S.Read(dir).Same(n)&&S.Read(dir).Shown==""&&S.Read(dir).Text==n.Text,"off keeps edit");
        n.Visible=true;WelcomeStore.Save(n,null);
        Assert(S.Read(dir).Shown==n.Text,"on restores text");
        foreach(var s in new[]{"a\nb","a\tb","   ","x\u202Ey","x\uD800","\u200D",new string('A',41)})Guard(()=>WelcomeStore.Validate(s),"validation");
        foreach(var s in new[]{"NightCity","Welcome ：）","月 球","Café","a\u0301","<#01 & 100%>",new string('英',40)}){
            S u=n.Copy();u.Text=s;WelcomeStore.Save(u,null);
            Assert(S.Read(dir).Text==s&&S.Read(dir).Shown==s.Trim(),"text agreement");
        }
        foreach(var f in S.Fonts)foreach(var m in S.Motions){
            n.Font=f;n.Mode=m;n.Tone=(n.Tone+1)%S.Colours.Length;
            n.Size=n.Size==145?75:145;
            WelcomeStore.Save(n,null);
            Assert(WelcomeStore.Read().Same(n)&&S.Read(dir).Same(n),"read "+m+" "+f);
        }
        var stale=n.Copy();stale.Font="..";Guard(()=>WelcomeStore.Save(stale,null),"filter tag");
        Assert(S.Parse("scene=../../\nmode=7\ntone=888\nsize=900\nvisible=0\nquick=True").Write()==new S{Size=145,Visible=false}.Write(),"options clamp");
        Assert(!Directory.GetFiles(dir,"*.tmp").Any(),"no temp left");
        foreach(bool on in new[]{true,false})foreach(bool shift in new[]{true,false})foreach(bool settings in new[]{true,false}){
            var condition=StartStudio.ShouldLaunch(settings,shift,new S{Quick=on});
            Assert(condition==(on&&!shift&&!settings),"quick launch");
        }
        Assert(new WelcomeFace(dir,"tech").Tag=="system"&&new WelcomeFace(dir,"round").Tag=="system","missing private fonts");
        Assert(!ShareHost.Intact(),"reject absent player");
        Console.WriteLine("Configuration and launcher "+checks+" checks");
    }
    static void Layouts(string dir){
        int combos=0;string alphabet="ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        foreach(char ch in alphabet){
            var r=ScriptFace.Lookup(ch);Assert(r!=null&&r.paths.Length>0,"stroke "+ch);
            foreach(var geo in r.paths)Assert(!geo.Bounds.IsEmpty&&geo.Figures.Count==1&&!geo.Figures[0].IsClosed,"open path");
        }
        int[][] screens={new[]{3840,2160},new[]{2560,1440},new[]{1920,1080},new[]{1280,720},new[]{1633,871},new[]{1366,768},new[]{1440,900},new[]{920,580},new[]{3440,1440},new[]{5120,1440},new[]{640,900},new[]{320,220}};
        foreach(string text in new[]{"Welcome NightCity","NightCity","Welcome ：）","月球上的 Lucy",new string('梦',40),new string('M',40),"D","Grüße Café","a\u0301b","i._~ :)","hello #01"}){
          foreach(string id in S.Fonts){
            var p=new StrokePlan(new S{Text=text,Font=id},dir);
            bool optional=Array.IndexOf(S.Fonts,id)>=3;
            Assert((p.Face.Tag==id||optional&&p.Face.Tag=="system")&&p.Width>0&&p.Height>0&&p.Clusters>=1,"shaping "+id+" "+text);
            int len=p.Pieces.Count;
            foreach(var part in p.Pieces){
                Assert(part.length>0&&part.begin>=0&&part.end<=1&&part.end>part.begin,"stroke length");
            }
            foreach(int f in new[]{75,100,145})foreach(var box in screens){
                int w=box[0],h=box[1];
                p.Settings.Size=f;var bounds=p.Place(w,h,false);
                double z=bounds.zoom,edge=Math.Max(w,h*16.0/9)*167.5/1280*.825;
                Assert(z>0&&bounds.x-p.Width*z/2>=0&&bounds.x+p.Width*z/2<w,"center");
                Assert(bounds.y-p.Height*z/2>=h*.50+edge*.50-2 &&bounds.y+p.Height*z*.50<h,
                    "mark overlap "+w+" "+h+" "+text+" "+id);
                combos++;
            }
            foreach(string mode in S.Motions){
                p.Settings.Mode=mode;
                foreach(var q in p.Pieces){
                    var first=p.Evaluate(q,1.99,1);
                    var mid=p.Evaluate(q,3.32,1);
                    var last=p.Evaluate(q,3.801,1);
                    Assert(first.fill+first.ink==0&&mid.fill+mid.ink>.95&&last.fill+last.ink==0,"timeline "+text+" "+id+" "+mode);
                    if(mode=="pen"){
                        double prev=0;
                        for(int i=120;i<=195;i++){
                            var pose=p.Evaluate(q,i/60.0,1);
                            Assert(pose.cap>=prev-.000001&&pose.cap<=1,"nonreversing");
                            prev=pose.cap;
                        }
                    }
                }
            }
          }
        }
        Console.WriteLine(combos+" layout variations. "+checks+" checks including path progression and handoff.");
    }
    [STAThread]static int Main(string[] args){
        try{
            Config();Layouts(Path.GetFullPath("app/Resources"));
            WelcomePlayer.ControlTest();LandingChecks.Run();WatchChecks.Run();
            checks+=ReleaseChecks.Run();
            checks+=UpdateArchiveChecks.Run();
            checks+=UpdateInstallChecks.Run();
            checks+=SignatureChecks.Run();
            checks+=PolicyChecks.Run();
            checks+=ThemeChecks.Run();
            Console.WriteLine("PASS "+checks+" checks; offline only.");return 0;
        }catch(Exception x){Console.WriteLine(x);return 1;}
    }
}
internal sealed partial class WelcomePlayer {
    internal static void ControlTest(){
        var instance=new WelcomePlayer(new string[0]);
        instance.box=new Box{x=2,y=3,r=1234,b=693};
        var u=new UiState{usable=true,attempts=2,count=2,sidebar=234,at=5.2};
        instance.state=u;
        var p=new Sample{at=5.1,size=instance.box,sidebar=234,streak=1};
        Checks.Assert(instance.Ready(5.3)&&instance.CaptureStable(p,5.3),"stable");
        Checks.Assert(!instance.StaticPaint(p,5.3),"3 frames for fallback");
        u.count=3;u.at=6.3;
        Checks.Assert(!instance.CaptureStable(p,6.4)&&instance.StaticPaint(p,6.4),"unmoving painted window");
        instance.blank=true;Checks.Assert(!instance.StaticPaint(p,6.4)&&!instance.CaptureStable(p,5.3),"reject blank");instance.blank=false;
        Checks.Assert(!instance.StaticPaint(p,7.3)&&!instance.Ready(7.4),"stale frame");
        p.sidebar=0;Checks.Assert(!instance.StaticPaint(p,6.4),"sidebar changed");p.sidebar=234;
        p.size.r+=8;Checks.Assert(!instance.CaptureStable(p,5.4)&&!instance.StaticPaint(p,6.4),"resized");
        u.usable=false;Checks.Assert(!instance.Ready(6.4),"unready");
        p.hit=new MarkLocator.Match{X=10,Y=15,Size=40};
        Checks.Assert(!Confirmed(p)&&!Confirmed(null),"no guess");
        p.streak=2;Checks.Assert(Confirmed(p),"two stable positions");
        p.size=instance.box;
        u.usable=true;u.count=3;u.at=6.25;u.edit=new System.Windows.Rect(384,510,700,96);
        p.hit=new MarkLocator.Match{X=735,Y=285,Size=48,Confidence=.99};
        p.origin="extended";p.at=5.21;p.streak=1;
        Checks.Assert(instance.Lockable(p,6.33),"stationary mark confirmed by composer");
        u.edit=new System.Windows.Rect(25,510,530,86);
        Checks.Assert(!instance.Lockable(p,6.33),"wrong horizontal pane");
        u.edit=new System.Windows.Rect(384,252,700,86);
        Checks.Assert(!instance.Lockable(p,6.33),"image below top of composer");
        u.edit=new System.Windows.Rect(384,510,700,96);
        p.hit.Confidence=.89;
        Checks.Assert(!instance.Lockable(p,6.33),"weak single sample");
        p.hit.Confidence=.99;p.origin="unmatched";
        Checks.Assert(!instance.Lockable(p,6.33),"unmapped surface");
        p.origin="client";p.at=6.31;
        Checks.Assert(!instance.Lockable(p,6.33),"not followed by independent probe");
        p.at=5.21;p.size.r+=2;
        Checks.Assert(!instance.Lockable(p,6.33),"resized after single frame");p.size.r-=2;
        instance.blank=true;Checks.Assert(!instance.Lockable(p,6.33),"discard after blank frame");instance.blank=false;
        p.at=4.01;Checks.Assert(!instance.Lockable(p,6.33),"never use stale mark");
        p.at=6.25;p.streak=2;
        Checks.Assert(instance.Lockable(p,6.33),"normal paired lock");
        Checks.Assert(!SearchFinished(.10,null,6.33),"wait while title may enter");
        Checks.Assert(!SearchFinished(.39,p,6.33),"allow a new late mark to settle");
        Checks.Assert(SearchFinished(.67,p,6.33),"bounded search");
        p.hit=null;
        Checks.Assert(SearchFinished(.39,p,6.33)&&!instance.Lockable(p,6.33),"no mark no target");
        instance.code=0;instance.result="live-completed";
        Checks.Assert(instance.Outcome()==LandingStatus.NoMark,"fallback has a distinct result");
        instance.sawMark=true;
        Checks.Assert(instance.Outcome()==LandingStatus.Unstable,"unstable result");
        string path=Path.GetFullPath("work/status-test-"+Guid.NewGuid().ToString("N"));
        Checks.Assert(LandingStatus.Read(path)==LandingStatus.Idle,"no global history");
        using(var owner=LandingStatus.Hold(path)){
            Checks.Assert(owner!=null,"status available");
            LandingStatus.Report(path+Path.DirectorySeparatorChar,LandingStatus.Aligned);
            Checks.Assert(LandingStatus.Read(path)==LandingStatus.Aligned,"volatile status result");
            Checks.Assert(LandingStatus.Read(path+"other")==LandingStatus.Idle,"does not cross installations");
            LandingStatus.Report(path,LandingStatus.NoMark);
            Checks.Assert(LandingStatus.Read(path)==LandingStatus.NoMark,"last value only");
        }
        Checks.Assert(LandingStatus.Read(path)==LandingStatus.Idle,"release status on exit");
        instance.stop.Dispose();
        Console.WriteLine("PASS readiness snapshots, no external application or desktop inspected.");
    }
}
