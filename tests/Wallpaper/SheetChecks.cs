using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DunGlow.Wallpaper {
internal static class SheetChecks {
    static void Assert(bool value,string item){if(!value)throw new Exception("Sheet "+item);}
    internal static WallProfile Initial(){return new WallProfile{Enabled=true, AutoDim=true, Motion=false};}
    static string Sample(int width=96,int height=64,int count=3){
        // Synthetic opaque frames, no loop extension and a local comment.
        // WIC intentionally emits this kind of GIF without delays.
        var clip=new GifBitmapEncoder();
        var colours=new[]{Color.FromRgb(36,115,213),Color.FromRgb(119,164,200),Color.FromRgb(49,52,85)};
        var indices=new byte[width*height];
        for(int i=0;i<count;i++){
            var palette=new BitmapPalette(new[]{colours[i%colours.Length],Colors.Black});
            var pixels=BitmapSource.Create(width,height,96,96,PixelFormats.Indexed8,palette,indices,width);
            clip.Frames.Add(BitmapFrame.Create(pixels));
        }
        var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-"+Guid.NewGuid().ToString("N")+".gif");
        using(var output=new MemoryStream()){
            clip.Save(output);
            output.Position=output.Length-1;
            byte[] marker=Encoding.ASCII.GetBytes("LOCAL_TEST_ONLY");
            output.WriteByte(33);output.WriteByte(254);output.WriteByte((byte)marker.Length);
            output.Write(marker,0,marker.Length);output.WriteByte(0);output.WriteByte(59);
            File.WriteAllBytes(file,output.ToArray());
        }
        return file;
    }
    internal static string TestClip(){return Sample();}
    static int Rgb(BitmapSource frame,int x,int y){
        var converted=new FormatConvertedBitmap(frame,PixelFormats.Bgra32,null,0);
        var bytes=new byte[4];converted.CopyPixels(new System.Windows.Int32Rect(x,y,1,1),bytes,4,0);
        return bytes[2]<<16|bytes[1]<<8|bytes[0];
    }
    static void GifContract(){
        var sample=Sample();
        try{
            var m=WallClip.Load(sample,true);
            Assert(m.Frames.Length==3&&m.Frames[1].IsFrozen&&m.Delays[2]==10,"composed frames");
            byte[] bytes=Convert.FromBase64String(m.Animation.Substring(m.Animation.IndexOf(',')+1));
            string content=Encoding.ASCII.GetString(bytes);
            Assert(content.Contains("NETSCAPE2.0")&&!content.Contains("LOCAL_TEST_ONLY"),"loop without comments");
            using(var file=new MemoryStream(bytes)){
                var decoded=new GifBitmapDecoder(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                Assert(decoded.Frames.Count==3,"GIF round trip");
                var metadata=decoded.Frames[1].Metadata as BitmapMetadata;
                Assert(metadata!=null&&Convert.ToInt32(metadata.GetQuery("/grctlext/Delay"))==10,"frame duration");
            }
            var p=Initial();p.Image=sample;
            var still=WallTheme.Sheet(p);
            Assert(!still.Contains("data:image/gif")&&still.Contains(m.Poster),"static fallback");
            Assert(WallTheme.ForPreview(p,m)==still,"same static frame as editor");
            p.Motion=true;
            var sheet=WallTheme.Sheet(p);
            Assert(WallTheme.ForPreview(p,m)==sheet,"same GIF as editor");
            Assert(sheet.Contains(m.Animation)&&sheet.Contains(m.Poster)&&!sheet.Contains(sample)&&
                !sheet.Contains("animation: dunglow-sky")&&sheet.Contains("content: none !important"),"gif motion no snow");
            byte[] original=File.ReadAllBytes(sample);
            // Independent 64x64 indexed test card. The second frame paints a
            // cropped red square and restores the previous canvas (disposal 3).
            File.WriteAllBytes(sample,Convert.FromBase64String("R0lGODlhQABAAPEAAA8TG1Cq5vVcTEvpryH5BAQGAAAALAAAAABAAEAAAAilAAEIHEiwoMGDCBMqXMiwocOHECNKnEixosWDATJq3Mix40WKHUOK/DhRpMmNJCWeXJky4sqTLSG+NBnz4cyRNRveDJlT506OPRn+BBpU4VCURRMe1ZhU6dIATRE+hRrV4NSqVp9iLXh168CuXgGA9Tp2a9mwaNOqXcu2rdu3cOPKnUu3rt27ePPq3cu3r9+/gAMLHky4sOHDiBMrXsy4sePHNQMCACH5BAwLAAAALAwADAAWABQAAAgkAAUIHEiwoMGDCBMqXMiwocOHECNKnEixosWLGDNq3MixY8GAACH5BAQTAAAALDEAMQAJAAkAAAgRAAcIHEiwoMGDCBMqXMhwYEAAOw=="));
            var cropped=WallClip.Load(sample,true);
            Assert(cropped.Delays.Length==3&&cropped.Delays[0]==6&&cropped.Delays[1]==11&&cropped.Delays[2]==19,
                "variable GIF timing");
            int[] pointA={0x50AAE6,0xF55C4C,0x50AAE6},pointB={0x0F131B,0xF55C4C,0x0F131B},pointC={0x0F131B,0x0F131B,0x4BE9AF};
            for(int f=0;f<3;f++){
                var bitmap=cropped.Frames[f];
                Assert(Rgb(bitmap,16,16)==pointA[f]&&Rgb(bitmap,28,28)==pointB[f]&&Rgb(bitmap,52,52)==pointC[f],
                    "partial frames + disposal 3");
            }
            var bad=(byte[])original.Clone();bad[6]=255;bad[7]=255;
            var trailing=new byte[original.Length+1];original.CopyTo(trailing,0);
            var shortGif=new byte[original.Length-2];Array.Copy(original,shortGif,shortGif.Length);
            foreach(byte[] test in new[]{bad,trailing,shortGif,new byte[]{71,73,70,56}}){
                File.WriteAllBytes(sample,test);
                bool failed=false;
                try{WallClip.Load(sample,true);}catch(InvalidDataException){failed=true;}
                Assert(failed,"reject malformed clip");
            }
        }finally{File.Delete(sample);}
        // Crossing the ten-million-pixel budget triggers the same resize used
        // for real wallpaper. Solid frames must stay solid up to every edge.
        var large=Sample(1280,720,12);
        try{
            var scaled=WallClip.Load(large,true);
            Assert(scaled.Frames.Length==12&&scaled.Frames[0].PixelWidth<1280,"automatic GIF downsampling");
            foreach(var frame in scaled.Frames){
                int right=frame.PixelWidth-1,bottom=frame.PixelHeight-1,center=Rgb(frame,right/2,bottom/2);
                Assert(Rgb(frame,0,0)==center&&Rgb(frame,right,0)==center&&Rgb(frame,0,bottom)==center&&
                    Rgb(frame,right,bottom)==center&&Rgb(frame,0,bottom/2)==center,"no dark GIF resize border");
            }
        }finally{File.Delete(large);}
        Console.WriteLine("PASS local GIF, still fallback, timing, metadata, bounds, malformed data and resize edges");
    }
    internal static void Contract(){
        foreach(string s in new[]{"app://-/index.html","app://-/index.html?initialRoute=%2F","app://codex/","app://-/index.html#/"})
            Assert(WallSheet.MainUrl(s),"allow "+s);
        foreach(string s in new[]{"",null,"file:///index.html","https://chatgpt.com","app://-@fake/index.html","app://-/avatar-overlay-composition-surface.html","app://-/index.html?initialRoute=%2Favatar-overlay","app://-/index.html/fake","app://-/NOTindex.html","app://-/index.html%0a"})
            Assert(!WallSheet.MainUrl(s),"reject "+s);
        var main=new WallSheet.Target{url="app://-/index.html",id="123",type="page"};
        var secondary=new WallSheet.Target{url="app://-/index.html",id="124",type="worker"};
        Assert(WallSheet.Single(new[]{secondary,main},WallSheet.MainUrl)=="123","one page");
        Assert(WallSheet.Single(new[]{main,main},WallSheet.MainUrl)==null,"ambiguous");
        main.id="/json/version";
        Assert(WallSheet.Single(new[]{main},WallSheet.MainUrl)==null,"malformed");
        CultureInfo old=CultureInfo.CurrentCulture;
        try{
            foreach(string culture in new[]{"fr-FR","zh-CN","ar-EG"}){
                Thread.CurrentThread.CurrentCulture=CultureInfo.GetCultureInfo(culture);
                var p=Initial();string css=WallTheme.Sheet(p);
                foreach(string s in new[]{"@X@","@MAIN@","@Y@","@HOME@","@COMPOSER@","@LIVE@","@READING@","@IMAGE@","javascript:","https:","http:","file:","@import","@MOTION@","@BLUR@","display: none","visibility: hidden"})
                    Assert(!css.Contains(s),"unexpected "+s);
                foreach(string s in new[]{"--dg14-strength: 0.36","--dg14-strength: 0.17","54% 34% / cover","data:image/png;base64,","z-index: -1", "pointer-events: none", "animation: none"})
                    Assert(css.Contains(s),"missing "+s);
            }
        }finally{Thread.CurrentThread.CurrentCulture=old;}
        GifContract();
        Console.WriteLine("PASS restricted sheet generation and target checks");
    }
    static async Task Bridge(string[] args) {
        int pid=int.Parse(args[0]),port=int.Parse(args[1]);
        var file=new Uri(Path.GetFullPath("tests/Wallpaper/Desk.html"));
        bool shell=args.Length==4&&args[2]=="test-shell";
        Assert(shell||args.Length==2,"test arguments");
        int launcher=shell?Int32.Parse(args[3]):0;
        string expected=Path.GetFullPath("work/wall14/electron-fixture/v45.8.2/electron.exe");
        using(var child=Process.GetProcessById(pid)){
        long created=child.StartTime.ToFileTimeUtc();
        if(shell){
            Assert(!WallOwner.Verify(pid,port),"legacy package-only test rejects direct child");
            Assert(WallOwner.Verify(pid,port,expected,launcher,created),"known direct child");
            Assert(!WallOwner.Verify(pid,port,expected+".wrong",launcher,created),"wrong image");
            Assert(!WallOwner.Verify(pid,port,expected,pid,created),"wrong parent");
            Assert(!WallOwner.Verify(pid,port,expected,launcher,created+1),"wrong creation time");
            Assert(!WallOwner.Verify(pid,port,expected,0,created),"missing parent");
            Console.Error.WriteLine("PASS direct Electron child, old failure, path, parent, creation and listener checks");
        }
        using(var pipe=shell?WallSheet.ForTestShell(port,delegate{
            return !child.HasExited&&WallOwner.Verify(pid,port,expected,launcher,created);
        }):WallSheet.ForFixture(port,delegate{
            return !child.HasExited && (child.ProcessName=="chrome"||child.ProcessName=="msedge"||child.ProcessName=="chrome-headless-shell") && WallOwner.TestFixture(pid,port);
        },file)){
            using(var stop=new CancellationTokenSource(17000)){
                Assert(await pipe.Attach(stop.Token),"attach to own offline fixture");
                var handoff=new TaskCompletionSource<int>();
                var pending=pipe.ApplyAfter(Initial(),handoff.Task,stop.Token);
                Assert(!pending.IsCompleted&&pipe.SheetsCreated==0&&!pipe.MayBeApplied,"no private sheet before first handoff");
                Console.WriteLine("TEST-attached");
                Assert(Console.ReadLine()=="handoff","expected first handoff after fixture reload");
                handoff.SetResult(0);
                Assert(await pending==0&&pipe.SheetsCreated==1&&pipe.MayBeApplied,"first sheet on the current document");
            }
            Console.WriteLine("TEST-APPLIED");
            while(true){
                var action=Console.ReadLine();
                if(action==null||action=="quit")break;
                using(var stop=new CancellationTokenSource(12000)){
                    if(action=="hold"){
                        var gate=new TaskCompletionSource<int>();
                        var pending=pipe.ApplyAfter(Initial(),gate.Task,stop.Token);
                        Assert(!pending.IsCompleted,"no early wallpaper");
                        Console.WriteLine("TEST-hold");
                        Assert(Console.ReadLine()=="release","expected handoff");
                        gate.SetResult(0);
                        Assert(await pending==0,"completed splash");
                        action="release";
                    }
                    else if(action=="expired"){
                        bool thrown=false;
                        try{await pipe.ApplyAfter(Initial(),Task.FromResult(-2),stop.Token);}
                        catch(TimeoutException){thrown=true;}
                        Assert(thrown,"no wallpaper over an unconfirmed player");
                    }
                    else if(action=="apply")await pipe.Apply(Initial(),stop.Token);
                    else if(action=="one-sheet")Assert(pipe.SheetsCreated==1,"reuse private sheet in same document");
                    else if(action=="two-sheets")Assert(pipe.SheetsCreated==2,"one new sheet after reload");
                    else if(action=="gif"){
                        string path=Sample();
                        try{await pipe.Apply(new WallProfile{Enabled=true,AutoDim=true,Motion=true,Image=path},stop.Token);}
                        finally{File.Delete(path);}
                    }
                    else if(action=="motion")await pipe.Apply(new WallProfile{Enabled=true,AutoDim=false,Motion=true,Opacity=45,FocusX=78,FocusY=40,Frost=0},stop.Token);
                    else if(action=="unconfirmed"){
                        Assert(!pipe.MayBeApplied,"sheet should start clean");
                        pipe.SimulateReadbackFailure=true;
                        bool failed=false;
                        try{await pipe.Apply(Initial(),stop.Token);}catch(InvalidDataException){failed=true;}
                        Assert(failed&&pipe.MayBeApplied&&pipe.Open,"unconfirmed write can be removed");
                    }
                    else if(action=="clear"){
                        await pipe.Clear(stop.Token);
                        Assert(!pipe.MayBeApplied,"clear confirmed");
                    }
                    else throw new InvalidOperationException();
                }
                Console.WriteLine("TEST-"+action);
            }
        }
        }
    }
    [STAThread]static int Main(string[] args){
        try{
            if(args.Length==2||args.Length==4){Bridge(args).GetAwaiter().GetResult();return 0;}
            Assert(args.Length<=1,"argument count");
            Contract();
            if(args.Length==1)File.WriteAllText(args[0],WallTheme.Sheet(Initial()),new UTF8Encoding(false));
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}
}
