using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Reflection;
using System.Linq;
using NightCity.WelcomeDesk;
using Sample=Handwriting.Sample;
// Integrated WPF + native playback on a disposable copy of neutral
// resources. This test never opens the user's Codex window or a file picker.
internal static class EditorFlow {
    static Studio w;
    static int n;
    static string folder;
    static string Status{get{return w.Find<TextBlock>("Status").Text;}}
    static void Check(bool b,string text){
        if(!b)throw new Exception(text+" note="+w.Find<TextBlock>("Note").Text+" status="+Status);n++;
    }
    static T Field<T>(string key){
        return (T)typeof(Studio).GetField(key,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(w);
    }
    static void Step(int ms){
        var watch=Stopwatch.StartNew();do{
            w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(()=>{}));Thread.Sleep(6);
        }while(watch.ElapsedMilliseconds<ms);
    }
    static void Done(){
        var clock=Stopwatch.StartNew();
        while(Field<bool>("busy")&&clock.ElapsedMilliseconds<90000)Step(18);
        Check(!Field<bool>("busy"),"async op");
        Step(100);Console.WriteLine(w.Find<TextBlock>("Note").Text);
    }
    static void Click(string name){
        var b=w.Find<ButtonBase>(name);Check(b.IsVisible&&b.IsEnabled,"unavailable "+name);
        if(b is CheckBox)((CheckBox)b).IsChecked=!((CheckBox)b).IsChecked;
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));Step(30);
    }
    static void Paint(string id){
        var box=w.Find<Grid>("Shell");box.UpdateLayout();Step(60);
        var f=new RenderTargetBitmap(1016,664,96,96,PixelFormats.Pbgra32);f.Render(box);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(f));
        using(var file=File.Create(Path.Combine(folder,id+".png")))encoder.Save(file);
    }
    static void Open(){
        w=new Studio(0){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=SystemParameters.VirtualScreenLeft-3000,Top=0,Width=1016,Height=664};
        w.Show();Step(210);
    }
    static void Trial(){
        Click("Rehearse");var t=Stopwatch.StartNew();
        Check(w.Trial!=null,"start rehearsal");
        while(w.Trial!=null&&t.ElapsedMilliseconds<18000)Step(50);
        Check(w.Trial==null&&t.ElapsedMilliseconds>=6100&&t.ElapsedMilliseconds<13000,"custom rehearsal");
        Console.WriteLine("F11 "+t.ElapsedMilliseconds+" ms "+Status);
        Check(!File.Exists(Path.Combine(ShareHost.Root,"Playback.state")),"trial must not count");
    }
    static void Run(){
        // Use known colours as a stand-in for an imported 16:9 image.
        string still=Path.Combine(folder,"sample.png");var pixels=new byte[320*180*4];
        for(int y=0;y<180;y++)for(int x=0;x<320;x++){
            int at=(y*320+x)*4;
            pixels[at]=(byte)(90+x/3);pixels[at+1]=(byte)(60+y/2);pixels[at+2]=42;pixels[at+3]=255;
        }
        var image=BitmapSource.Create(320,180,96,96,PixelFormats.Bgra32,null,pixels,320*4);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
        using(var output=File.Create(still))png.Save(output);
        Open();
        Check(w.Icon!=null,"Brand");
        Check(w.Find<Border>("StarNotice").IsVisible&&w.BrowserTarget==null,"local star reminder");
#if WALLPAPER
        Check(w.Find<Button>("StarProject").ActualWidth>=64&&w.Find<TextBlock>("StarCaption").Text=="Star","compact Star label");
#else
        Check(w.Find<Button>("StarProject").ActualWidth>150,"legible star call to action");
#endif
        var title=w.Find<TextBlock>("StarCaption");
        var top=w.Find<Button>("StarProject");
        var end=title.TranslatePoint(new Point(title.ActualWidth,0),top);
        Check(end.X<=top.ActualWidth-2,"star caption fits without truncation");
        // TEST_HOST records the target instead of opening a browser.
        string marker=Path.Combine(ShareHost.Root,"Star.dismissed");
        Click("StarProject");
        Check(w.BrowserTarget=="https://github.com/DunDunDunbb/NightCity-Lucy","header opens project homepage");
        Check(!w.Find<Border>("StarNotice").IsVisible&&File.Exists(marker),"visiting hides reminder");
        w.Close();Step(130);
        // Reset only this test's disposable profile to exercise the separate close button.
        File.Move(marker,Path.Combine(folder,"visited.marker"));
        Open();
        Check(w.Find<Border>("StarNotice").IsVisible&&w.BrowserTarget==null,"fresh profile has no side effects");
        Click("DismissStar");
        Check(!w.Find<Border>("StarNotice").IsVisible&&w.BrowserTarget==null&&
              File.Exists(marker),"dismiss without visiting");
        Click("Custom");
        w.AddScene(still);Done();
        var model=Field<Style>("draft");Check(model.Background!=null&&!model.Background.IsVideo,"add picture");
        Click("ApplyPage");Step(325);Paint("picture");Step(350);
        Check(Field<StudioSurface>("film").Scene!=null,"preview attach");
        Check(w.Find<TextBlock>("Resolution").Text=="320 × 180"&&w.Find<TextBlock>("FrameRate").Text=="图片","own picture label");
        Click("Play");
        w.Find<Slider>("Position").Value=260;Step(80);Paint("outline");
        w.Find<Slider>("Position").Value=309;Step(150);Paint("logo");
        Click("Custom");w.AddScene(ShareHost.Stream);Done();
        Check(Field<Style>("draft").Background.IsVideo,"add MP4");
        Click("Shuffle");Paint("both");
        Click("Nav1");
        var pad=Field<SignaturePad>("pad");
        pad.LoadInk(new Handwriting(new[]{new[]{new Sample(700,1400,0),new Sample(800,300,100),new Sample(1300,1700,150),new Sample(2000,400,430)},new[]{new Sample(300,1900,580),new Sample(3200,1820,740)}}));
        typeof(SignaturePad).GetMethod("Notify",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(pad,null);
        Click("PairText");Click("Nav2");Click("Timed");Click("Daily");
        for(int i=0;i<4;i++)w.Find<TextBox>("Greeting"+i).Text="Glow "+i;
        Click("ApplyPage");Click("Play");Step(1700);Paint("movie");
        Check(w.Find<TextBlock>("FrameRate").Text=="视频","own movie label");
        Click("Play");w.Find<Slider>("Position").Value=308;Step(1100);Paint("pair");
        Click("Save");Step(300);
        var saved=WelcomeStore.Read();
        Check(saved.HasInk&&saved.Personal.Library.Count==2&&saved.Personal.Shuffle&&saved.Personal.Timed&&
            saved.Personal.Daily&&saved.Personal.PairText&&saved.Background!=null&&saved.Background.IsVideo,"save");
        Check(saved.Background.Available()&&saved.Same(Style.Read(ShareHost.Root)),"persisted all files");
        string pack=Path.Combine(folder,"transfer.dunglow");ThemePack.Export(pack,saved,true);
        Trial();
        Click("Sharing");w.LoadThemeFile(pack,false);Done();
        Check(Field<Style>("draft").Same(saved),"reimport");
        Click("CancelPage");w.Close();Step(130);
        Open();var readback=Field<Style>("style");
        Check(!w.Find<Border>("StarNotice").IsVisible&&w.BrowserTarget==null,"dismiss kept after reopen");
        Click("Sharing");Click("Nav4");Click("AboutStar");
        Check(w.BrowserTarget=="https://github.com/DunDunDunbb/NightCity-Lucy","voluntary repository link");
        Click("CancelPage");
        Check(readback.Same(saved)&&readback.Background.Available(),"reopen");Paint("restore");
        Check(w.Find<TextBox>("Caption").Text.StartsWith("Glow "),"timed text loaded");
        Click("Preferences");Click("Every");Click("Timed");Click("Nav1");Click("UseInk");
        Click("SavePage");var last=WelcomeStore.Read();
        Check(!last.HasInk&&!last.Personal.Timed&&!last.Personal.Daily&&last.Personal.Signature!=null,"save and return");
        Check(w.Find<TextBox>("Caption").Text==WelcomeText.Default,"fixed retained");
        w.Close();Step(180);
        Console.WriteLine("PASS editor import/seek, pen, MP4/PNG, F11, sharing and save+reload checks "+n);
    }
    [STAThread]static int Main(){
        // Only proceed inside a fresh sandbox provisioned by build.ps1.
        if(!File.Exists(Path.Combine(ShareHost.Base,"test-sandbox"))||
           File.Exists(Path.Combine(ShareHost.Root,SceneProfile.FileName)))return 9;
        folder=ShareHost.Base;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        int code=7;
        app.Dispatcher.BeginInvoke(new Action(delegate{
            try{Run();code=0;}catch(Exception e){Console.WriteLine(e);}
            Environment.ExitCode=code;app.Shutdown(code);
        }));
        return app.Run();
    }
}
