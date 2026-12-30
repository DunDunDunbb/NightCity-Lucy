using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DunGlow.Wallpaper;
using NightCity.WelcomeDesk;

internal static class PanelChecks {
    static Studio editor;
    static Grid grid;
    static int checks;
    static string folder;
    static void Check(bool ok,string item){if(!ok)throw new Exception("Wall editor "+item);checks++;}
    static void Settle(int ms){
        var time=Stopwatch.StartNew();
        do{
            grid.Measure(new Size(1016,664));
            grid.Arrange(new Rect(0,0,1016,664));
            grid.UpdateLayout();
            editor.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
            Thread.Sleep(5);
        }while(time.ElapsedMilliseconds<ms);
    }
    static void Shot(string key,double d=1){
        Settle(80);
        var target=new RenderTargetBitmap((int)Math.Round(1016*d),(int)Math.Round(664*d),d*96,d*96,PixelFormats.Pbgra32);
        target.Render(grid);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(target));
        using(var output=File.Create(Path.Combine(folder,key+".png")))png.Save(output);
        var buf=new byte[target.PixelWidth*target.PixelHeight*4];target.CopyPixels(buf,target.PixelWidth*4,0);
        int lit=0;for(int i=0;i<buf.Length;i+=4)if(buf[i]>130)lit++;
        Check(lit>2000*d*d,key+" foreground");
    }
    static void Click(ButtonBase b) {
        Check(b!=null&&b.IsEnabled,"enabled "+b.Name);
        b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }
    static void WallClick(string id){Click(editor.Wall<Button>(id));}
    static void Flip(string id){var t=editor.Wall<CheckBox>(id);t.IsChecked=t.IsChecked!=true;Click(t);}
    static Rect Bounds(FrameworkElement element){
        return element.TransformToAncestor(grid).TransformBounds(new Rect(element.RenderSize));
    }
    static bool Hit(FrameworkElement element){
        var area=Bounds(element);
        var hit=grid.InputHitTest(new Point(area.Left+area.Width/2,area.Top+area.Height/2)) as Visual;
        return hit!=null&&(hit==element||element.IsAncestorOf(hit));
    }
    static void CheckTopBar(bool wallpaper){
        var bar=(Grid)editor.Find<Border>("Bar").Child;
        var brand=(StackPanel)editor.Find<Image>("Brand").Parent;
        var tabs=bar.Children.OfType<Border>().Single(b=>b.Child is StackPanel);
        var star=editor.Find<Border>("StarNotice");
        Check(star.IsVisible&&tabs.IsVisible&&editor.Find<Button>("UpdateNow").IsVisible,"tabs, Star and update on both pages");
        Check(editor.Find<Button>("Sharing").IsVisible!=wallpaper,"page-specific actions");
        // Compare rendered bounds, including the dynamically inserted tabs.
        // Allow a device pixel for layout rounding at fractional DPI.
        double right=Bounds(brand.Children.OfType<TextBlock>().Last()).Right;
        var items=new[]{"StarNotice","SignNow","Preferences","Sharing","UpdateNow","Minimize","Exit"};
        foreach(var item in new FrameworkElement[]{tabs}.Concat(items.Select(id=>editor.Find<FrameworkElement>(id)))){
            if(!item.IsVisible)continue;
            var area=Bounds(item);
            Check(area.Left>=right-1&&area.Right<=grid.ActualWidth+1&&area.Width>0&&area.Height>0,
                "top bar overflow or overlap at "+(item==tabs?"tabs":item.Name));
            right=area.Right;
        }
    }
    static void CheckUpdate(string entry,bool proof=false){
        var button=editor.Find<Button>(entry);
        var panel=editor.Find<Grid>("UpdatePanel");
        var action=editor.Find<Button>("UpdateAction");
        var cancel=editor.Find<Button>("UpdateCancel");
        var details=editor.Find<TextBlock>("UpdateDetails");
        Check(!panel.IsVisible&&button.IsVisible&&Hit(button),"update entry "+entry);
        Click(button);Settle(100);
        Check(panel.IsVisible&&cancel.IsVisible&&cancel.IsEnabled&&Hit(cancel)&&!Hit(button),"modal opened from "+entry);
        Check(editor.Find<TextBlock>("UpdateTitle").Text.Contains("已是最新正式版")&&
            editor.Find<TextBlock>("UpdateVersion").Text.Contains(ReleaseCheck.Current.ToString()),"offline current release");
        Check(!String.IsNullOrWhiteSpace(details.Text)&&!String.IsNullOrWhiteSpace(editor.Find<TextBlock>("UpdateHint").Text),
            "update summary and hint");
        Check(!action.IsVisible||!action.IsEnabled,"no download for current release");
        if(proof){
            Shot("update");
            // TEST_HOST supplies local metadata. Never invoke a download or open a browser.
            var current=ReleaseCheck.Current;
            var newer=new Version(current.Major,current.Minor,current.Build+1);
            const string note="测试说明：改进应用背景预览。";
            editor.PresentUpdate(new UpdateInfo(newer,note,new string('A',64),12345678));Settle(65);
            Check(details.Text.Contains(note)&&action.IsVisible&&action.IsEnabled&&Hit(action),"new release offers a verified package");
            Check(Bounds(editor.Find<Button>("UpdateSource")).Right<=Bounds(cancel).Left+1&&
                Bounds(cancel).Right<=Bounds(action).Left+1&&Bounds(action).Right<=grid.ActualWidth+1,"update actions fit");
        }
        Click(cancel);Settle(70);
        Check(!panel.IsVisible&&button.IsVisible&&button.IsEnabled&&Hit(button),"cancel restores "+entry);
    }
    static void CheckGreeting(){
        var caption=editor.Find<TextBox>("Caption");
        var show=editor.Find<CheckBox>("Visible");
        var save=editor.Find<Button>("Save");
        string previous=WelcomeStore.Read().Greeting;
        Check(show.IsChecked==true&&caption.Text==previous&&save.IsEnabled,"saved greeting loaded");
        caption.Text=new string('a',41);
        Check(!save.IsEnabled,"invalid greeting cannot save");
        show.IsChecked=false;Click(show);Settle(140);
        Check(caption.Text==previous&&!caption.IsEnabled&&save.IsEnabled,"disable restores last valid greeting");
        Click(save);
        var hidden=WelcomeStore.Read();
        Check(!hidden.Visible&&hidden.Greeting==previous,"save while greeting hidden");
        show.IsChecked=true;Click(show);Settle(140);
        Check(caption.IsEnabled&&caption.Text==previous&&save.IsEnabled,"restored greeting is editable again");
        Click(save);
        var restored=WelcomeStore.Read();
        Check(restored.Visible&&restored.Greeting==previous,"greeting saves on re-enable");
        caption.Text="DunGlow · 保留有效修改";
        show.IsChecked=false;Click(show);show.IsChecked=true;Click(show);
        Check(caption.Text=="DunGlow · 保留有效修改"&&save.IsEnabled,"keep valid unsaved greeting on toggle");
        caption.Text=previous;Settle(140);
    }
    static void CheckUpgradePreview(){
        string image=Path.Combine(ShareHost.Base,"bad-user-art.png");
        File.WriteAllBytes(image,new byte[]{137,80,78,71,13,10,26,10,0,0,0,0});
        new WallProfile{Enabled=false,Image=image}.Save(ShareHost.Root);
        var config=Path.Combine(ShareHost.Root,"Wallpaper.ini");
        var bytes=File.ReadAllBytes(config);
        Check(WallProfile.Load(ShareHost.Root).Image==image,"damaged external wallpaper keeps a valid file header");
        var preflight=new Studio(0);
        try{
            preflight.ShowWallpaper(true,true);
            Check(preflight.Wall<Image>("Art").Source!=null,"package self-check verifies bundled art even with damaged external art");
        }finally{preflight.Close();}
        Check(File.ReadAllBytes(config).SequenceEqual(bytes),"package check preserved external image settings");
        File.Delete(image);
    }
    sealed class InterruptedDrag:IDataObject {
        public object GetData(string format){throw new System.Runtime.InteropServices.COMException();}
        public object GetData(Type type){return GetData("");}
        public object GetData(string format,bool convert){return GetData(format);}
        public bool GetDataPresent(Type type){return true;}
        public bool GetDataPresent(string format){return true;}
        public bool GetDataPresent(string format,bool convert){return true;}
        public string[] GetFormats(){return new[]{DataFormats.FileDrop};}
        public string[] GetFormats(bool convert){return GetFormats();}
        public void SetData(object data){}
        public void SetData(Type type,object data){}
        public void SetData(string format,object data){}
        public void SetData(string format,object data,bool convert){}
    }
    static DragDropEffects Drop(IDataObject data,DragDropEffects allowed){
        var target=editor.Wall<Grid>("ImageDrop");
        var ctor=typeof(DragEventArgs).GetConstructors(System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Single();
        var args=(DragEventArgs)ctor.Invoke(new object[]{data,DragDropKeyStates.None,allowed,target,new Point(10,10)});
        args.RoutedEvent=DragDrop.DropEvent;
        editor.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate{target.RaiseEvent(args);}));
        Settle(60);
        Check(args.Handled,"drop explicitly handled");
        return args.Effects;
    }
    // Three copies of this exact offline test binary act as host, application
    // and player. Never open a real window, read a desktop or request a port.
    static int CheckSibling(string exe){
        var receipt=Environment.GetEnvironmentVariable(WallIntro.TestKey);
        var pair=WallIntro.TestPair(receipt,exe,exe,exe);
        Check(pair!=null&&pair.Current(),"trusted direct siblings");
        var fields=receipt.Split(':');
        uint actual=uint.Parse(fields[2],System.Globalization.CultureInfo.InvariantCulture);
        Check(pair.Accept(actual,exe)&&!pair.Accept(actual+1,exe)&&!pair.Accept(actual,exe+".x"),"only original child");
        Check(WallIntro.TestPair(receipt,exe+".x",exe,exe)==null,"unexpected launcher");
        Check(WallIntro.TestPair(receipt,exe,exe+".x",exe)==null,"unexpected player");
        Check(WallIntro.TestPair(receipt,exe,exe,exe+".x")==null,"unexpected application");
        Check(WallIntro.TestPair(receipt+":1",exe,exe,exe)==null,"additional fields");
        foreach(int i in new[]{0,1,2,3}){
            var bad=(string[])fields.Clone();
            bad[i]=(long.Parse(fields[i],System.Globalization.CultureInfo.InvariantCulture)+1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            Check(WallIntro.TestPair(String.Join(":",bad),exe,exe,exe)==null,"altered pairing field "+i);
        }
        return 0;
    }
    static void CheckPair(string exe){
        var child=new ProcessStartInfo(exe,"--offline-child"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true};
        using(var app=Process.Start(child)){
            try{
                var player=new ProcessStartInfo(exe,"--offline-pair"){UseShellExecute=false,CreateNoWindow=true};
                WallIntro.Pass(player,app.Id,app.StartTime.ToFileTimeUtc());
                using(var test=Process.Start(player))Check(test.WaitForExit(12000)&&test.ExitCode==0,"paired player checks");
            }finally{
                app.StandardInput.Close();
                Check(app.WaitForExit(6000)&&app.ExitCode==0,"temporary sibling closed");
            }
        }
        Console.WriteLine("PASS direct child and player pairing, negative path, timestamp and process checks");
    }
    static void OriginChecks(){
        const string app=@"C:\Program Files\WindowsApps\Example\app\ChatGPT.exe";
        const string profile=@"C:\Example User\DunGlow\WallpaperProfile";
        string prefix="\""+app+"\" ";
        string good=prefix+WallOrigin.Arguments(53981,profile);
        Check(WallOrigin.PortIn(good,app,profile)==53981,"exact prior launch");
        foreach(int n in new[]{1024,65535})
            Check(WallOrigin.PortIn(prefix+WallOrigin.Arguments(n,profile),app,profile)==n,"port edge");
        foreach(string text in new[]{null,"",good+" ",good+" --extra",good.Replace("127.0.0.1","0.0.0.0"),
            good.Replace("53981","053981"),good.Replace("53981","-1"),good.Replace("53981","65536"),
            good.Replace("53981","1023"),good.Replace("53981","0"),good.Replace("53981","53 981"),
            good.Replace("53981","53981 --remote-debugging-port=53981"),good.Replace(app,app+".other"),
            good.Replace(profile,profile+"2"),good.Replace("user-data-dir","user-data-dir-other"),good.Substring(1)})
            Check(WallOrigin.PortIn(text,app,profile)==0,"reject unrelated or changed launch");
        Check(WallOrigin.Recoverable()==null,"offline test host cannot select a live desktop");
        Check(Studio.SessionProblem(true,true,false)=="未确认开屏结束，请完全退出 Codex 后重新带背景启动。","unconfirmed intro blocks retry");
        Check(Studio.SessionProblem(true,false,true).Contains("连接已断开"),"lost session blocks retry");
        Check(Studio.SessionProblem(true,true,true).Contains("未确认开屏结束"),"intro warning has priority");
        Check(Studio.SessionProblem(false,true,true)==null&&Studio.SessionProblem(true,false,false)==null,"clean restart and normal session");
    }
    [STAThread]static int Main(string[] args){
        try{
            if(!File.Exists(Path.Combine(ShareHost.Base,"label.test")))throw new Exception("Isolated resources only");
            string exe=System.Reflection.Assembly.GetExecutingAssembly().Location;
            if(args.Length==1&&args[0]=="--offline-child"){Console.ReadLine();return 0;}
            if(args.Length==1&&args[0]=="--offline-pair")return CheckSibling(exe);
            CheckPair(exe);
            folder=Path.GetFullPath(args[0]);
            Directory.CreateDirectory(folder);
            SheetChecks.Contract();
            OriginChecks();
            int profile=WallProfileChecks.Run(),photo=WallImageChecks.Run(),owner=WallOwnerChecks.Run();
            Console.WriteLine("PASS profile={0} images={1} owner={2}",profile,photo,owner);
            var initial=WallProfile.Load(ShareHost.Root);
            Check(!initial.Enabled,"no automatic permission");
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            CheckUpgradePreview();
            var p=new WallProfile{Enabled=true,AutoDim=true,Motion=true};
            p.Save(ShareHost.Root);
            var personal=File.ReadAllBytes(Path.Combine(ShareHost.Root,"Welcome.style"));
            editor=new Studio(0){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,
                Left=SystemParameters.VirtualScreenLeft-3500,Top=0,Width=1016,Height=664};
            grid=editor.Find<Grid>("Shell");
            editor.Show();Settle(1650);
            Shot("opening");
            CheckTopBar(false);
            CheckUpdate("UpdateNow",true);
            Click(editor.Find<Button>("Sharing"));Click(editor.Find<Button>("Nav4"));Settle(65);
            CheckUpdate("CheckUpdate");
            Check(editor.Find<StackPanel>("Page4").IsVisible&&!editor.Find<Grid>("Workspace").IsEnabled,"return to About");
            Click(editor.Find<Button>("CancelPage"));Settle(65);
            Check(editor.Find<Grid>("Workspace").IsEnabled,"close About restores workspace");
            editor.ShowWallpaper(true);
            Settle(120);
            Check(editor.Wall<Grid>("WallPanel").Visibility==Visibility.Visible,"open");
            Check(editor.Find<Border>("Foot").Visibility==Visibility.Collapsed,"parking ordinary footer");
            Check(editor.Wall<Image>("Art").Source!=null,"art");
            var weather=editor.Wall<Grid>("Weather");
            Check(!weather.IsHitTestVisible,"weather cannot steal clicks");
            Check((weather.Visibility==Visibility.Visible)==SystemParameters.ClientAreaAnimation,"Windows motion");
            if(SystemParameters.ClientAreaAnimation){
                var near=editor.Wall<System.Windows.Shapes.Rectangle>("SnowNear");
                var far=editor.Wall<System.Windows.Shapes.Rectangle>("SnowFar");
                var n=(TranslateTransform)near.RenderTransform;var f=(TranslateTransform)far.RenderTransform;
                double y=n.Y,back=f.Y;
                Settle(145);
                Check(n.Y-y>f.Y-back&&f.Y>back,"two depths move at different speeds");
                Check(near.Fill is ImageBrush&&far.Fill is ImageBrush,"weather tiles");
            }
            Check(editor.Wall<TextBlock>("HomeValue").Text=="36%","initial intensity");
            Check(editor.Wall<TextBlock>("ReadingValue").Text=="17%","initial reading");
            Check(!editor.Wall<Button>("RestoreWall").IsEnabled,"no unrelated restore");
            Shot("background");Shot("background-150",1.5);
            CheckTopBar(true);
            CheckUpdate("UpdateNow");
            Check(editor.Wall<Grid>("WallPanel").IsVisible&&editor.Wall<Grid>("WallPanel").IsEnabled,"return to wallpaper");
            editor.ShowSessionState(null,true);Settle(65);
            var hint=editor.Wall<TextBlock>("WallHint");
            Check(hint.Text.Contains("完全退出")&&editor.Wall<TextBlock>("WallFootnote").Text.Contains("普通启动"),"ordinary window guidance");
            Check(!editor.Wall<Button>("RestoreWall").IsEnabled,"cannot modify ordinary window");
            Check((string)editor.Wall<Button>("StartWall").Content=="带背景启动","no recovery for ordinary window");
            Shot("ordinary-open");
            using(var self=Process.GetCurrentProcess()){
                editor.ShowSessionState(WallOrigin.Started(self,53981,self.MainModule.FileName),true);
                Check((string)editor.Wall<Button>("StartWall").Content=="恢复当前背景","legacy session label");
                Check(editor.Wall<CheckBox>("WithIntro").Visibility==Visibility.Collapsed,"no second splash");
                Check(!editor.Wall<Button>("RestoreWall").IsEnabled,"no removal before consent");
                Shot("legacy-session");
                Flip("WallEnabled");
                Check(!editor.Wall<Button>("StartWall").IsEnabled&&hint.Text.Contains("开启右上方"),"disabled legacy recovery guidance");
                Flip("WallEnabled");
                editor.Wall<Slider>("OpacitySlider").Value=0;
                Check(!editor.Wall<Button>("StartWall").IsEnabled&&hint.Text.Contains("强度为零"),"zero opacity legacy recovery guidance");
                editor.Wall<Slider>("OpacitySlider").Value=36;
                editor.Wall<Slider>("ReadingSlider").Value=17;
                Check(hint.Text.Contains("恢复当前背景"),"legacy guidance restored");
            }
            editor.ShowSessionState(null,false);
            WallClick("DemoHome");Settle(475);
            Check(!hint.Text.Contains("完全退出")&&!hint.Text.Contains("1.4")&&editor.Wall<CheckBox>("WithIntro").Visibility==Visibility.Visible,"no staleness");
            WallClick("DemoChat");Settle(520);
            Check(Math.Abs(editor.Wall<Grid>("Paper").Opacity-.17)<.003,"dim");
            Shot("reading");
            WallClick("DemoLight");Settle(20);
            Check(Math.Abs(editor.Wall<Grid>("Paper").Opacity-.17*.83)<.003,"light");
            Shot("reading-light");
            editor.Wall<Slider>("OpacitySlider").Value=8;
            Check(editor.Wall<Slider>("ReadingSlider").Maximum==8,"strength clamp");
            editor.Wall<Slider>("XSlider").Value=30;
            editor.Wall<Slider>("YSlider").Value=72;
            editor.Wall<Slider>("FrostSlider").Value=3;
            Flip("AutoReading");Flip("WallMotion");
            Check(weather.Visibility==Visibility.Collapsed&&editor.Wall<Image>("Art").RenderTransform.Value.IsIdentity,"static mode");
            Check(!editor.Wall<StackPanel>("ReadControl").IsEnabled,"no auto");
            WallClick("SaveWall");
            p=WallProfile.Load(ShareHost.Root);
            Check(p.Image==""&&p.FocusX==30&&p.FocusY==72&&p.Frost==3&&p.Reading==8&&p.Opacity==8&&!p.AutoDim&&!p.Motion,"saved");
            Flip("WallEnabled");Settle(480);
            Check(!editor.Wall<Button>("StartWall").IsEnabled&&editor.Wall<Grid>("Paper").Opacity==0,"disabled state");
            WallClick("SaveWall");
            Check(!WallProfile.Load(ShareHost.Root).Enabled,"off");
            editor.ShowWallpaper(false);
            Check(editor.Find<TextBlock>("LaunchText").Text=="启动 Codex","plain startup");
            editor.ShowWallpaper(true);
            WallClick("ResetWall");WallClick("SaveWall");
            Check(WallProfile.Load(ShareHost.Root).Opacity==36,"restore default");
            string sample=SheetChecks.TestClip();
            try{
                Console.WriteLine("Checking GIF import on the UI dispatcher");
                var dropped=new DataObject(DataFormats.FileDrop,new[]{sample});
                Check(Drop(new InterruptedDrag(),DragDropEffects.Copy)==DragDropEffects.None,"lost drag provider");
                Check(Drop(dropped,DragDropEffects.Move)==DragDropEffects.None,"cannot move the source image");
                Check(Drop(new DataObject(DataFormats.FileDrop,new[]{sample,sample}),DragDropEffects.Copy|DragDropEffects.Move)==DragDropEffects.None,"multiple images rejected");
                Check(Drop(dropped,DragDropEffects.Copy|DragDropEffects.Move)==DragDropEffects.Copy,"import only by copy");
                for(int wait=0;wait<100&&!editor.Wall<Grid>("WallPanel").IsEnabled;wait++)Settle(30);
                Check(editor.Wall<TextBlock>("PhotoSize").Text.Contains("GIF 3 帧"),"GIF editor import");
                Check(weather.Visibility==Visibility.Collapsed,"GIF without snow");
                var gifArt=editor.Wall<Image>("Art");
                if(SystemParameters.ClientAreaAnimation){
                    var frame=gifArt.Source;bool changed=false;
                    for(int i=0;i<12&&!changed;i++){Settle(35);changed=frame!=gifArt.Source;}
                    Check(changed,"GIF playback in settings");
                }
                WallClick("SaveWall");
                Check(WallProfile.Load(ShareHost.Root).Image==sample,"GIF path saved");
                // Simulate --background before the caller has entered App.Run.
                WallOrigin.TestWindowOpen=true;
                var reopened=new Studio(0){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,
                    Left=SystemParameters.VirtualScreenLeft-3700,Top=0,Width=1016,Height=664};
                reopened.ShowWallpaper(true);reopened.Show();Settle(180);
                for(int wait=0;wait<100&&!reopened.Wall<Grid>("WallPanel").IsEnabled;wait++)Settle(30);
                Check(reopened.Wall<Image>("Art").Source!=null&&reopened.Wall<TextBlock>("PhotoSize").Text.Contains("GIF 3 帧"),"GIF on reopen");
                Check(reopened.Wall<Grid>("Weather").Visibility==Visibility.Collapsed,"no snow after reopen");
                Check(reopened.Wall<TextBlock>("WallStatus").Text!=WallSession.AlreadyOpen,"opening a GIF panel never initiates launch");
                reopened.Close();
                if(editor.Wall<Button>("StartWall").IsEnabled){
                    var explicitClick=new Studio(0){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,
                        Left=SystemParameters.VirtualScreenLeft-3700,Top=0,Width=1016,Height=664};
                    explicitClick.Show();Settle(60);
                    Click(explicitClick.Find<Button>("Launch"));Settle(80);
                    for(int wait=0;wait<100&&!explicitClick.Wall<Grid>("WallPanel").IsEnabled;wait++)Settle(30);
                    Check(explicitClick.Wall<TextBlock>("WallStatus").Text==WallSession.AlreadyOpen,"first GIF launch resumes ordinary window check");
                    Check(!explicitClick.Wall<Button>("RestoreWall").IsEnabled,"no unauthorized activation");
                    explicitClick.Close();
                }
                WallOrigin.TestWindowOpen=false;
                // Alter only the test comment, retaining file size and timestamp.
                var bytes=File.ReadAllBytes(sample);var time=File.GetLastWriteTimeUtc(sample);
                bytes[bytes.Length-3]^=1;File.WriteAllBytes(sample,bytes);File.SetLastWriteTimeUtc(sample,time);
                editor.Wall<Slider>("XSlider").Value=60;
                WallClick("SaveWall");
                Check(editor.Wall<TextBlock>("WallStatus").Text.Contains("已改变")&&WallProfile.Load(ShareHost.Root).FocusX!=60,
                    "same path replacement rejected even when size and time match");
                bytes[bytes.Length-3]^=1;File.WriteAllBytes(sample,bytes);
                WallClick("SaveWall");
                Check(WallProfile.Load(ShareHost.Root).FocusX==60,"restored original bytes can be saved");
                Flip("WallMotion");Settle(50);
                var poster=gifArt.Source;Settle(160);
                Check(gifArt.Source==poster&&poster!=null&&!gifArt.HasAnimatedProperties,"GIF static mode");
                File.Delete(sample);
                WallClick("ResetWall");WallClick("SaveWall");
                bool invalid;
                var recovered=WallProfile.Load(ShareHost.Root,out invalid);
                Check(!invalid&&recovered.Enabled&&recovered.Image=="","back to Lucy after imported GIF was moved");
                Check(editor.Wall<TextBlock>("WallStatus").Text.Contains("已保存"),"no stale conflict on image loss");
            }finally{WallOrigin.TestWindowOpen=false;File.Delete(sample);}
            if(editor.Wall<Button>("StartWall").IsEnabled){
                editor.Wall<Slider>("XSlider").Value=47;
                WallOrigin.TestWindowOpen=true;
                WallClick("StartWall");
                Settle(120);
                Check(!editor.Wall<Button>("RestoreWall").IsEnabled,"desktop activation forbidden");
                Check(editor.Wall<TextBlock>("WallHint").Text.Contains("完全退出")&&editor.Wall<Button>("StartWall").IsEnabled,"ordinary window checked on dispatcher");
                var status=editor.Wall<TextBlock>("WallStatus");
                Check(status.Text==WallSession.AlreadyOpen,"ordinary window notice");
                WallOrigin.TestWindowOpen=false;
                editor.FindExistingSession();Settle(120);
                Check(!editor.Wall<TextBlock>("WallHint").Text.Contains("完全退出")&&editor.Wall<Button>("StartWall").IsEnabled,"ordinary exit unblocks on dispatcher");
                Check(status.Text.Contains("未保存")&&editor.Wall<Slider>("XSlider").Value==47,"exit clears stale notice without losing changes");
                WallOrigin.TestWindowOpen=true;
                WallClick("StartWall");Settle(120);
                WallOrigin.TestWindowOpen=false;
                WallClick("StartWall");
                Check(status.Text.Contains("未保存")&&!editor.Wall<Button>("RestoreWall").IsEnabled,"retry after exit clears stale notice even on cancel");
                WallClick("ResetWall");WallClick("SaveWall");
            }
            for(int n=0;n<25;n++){
                editor.ShowWallpaper(false);Settle(8);
                Check(editor.Find<Border>("Foot").Visibility==Visibility.Visible,"normal visible");
                editor.ShowWallpaper(true);Settle(8);
                Check(editor.Wall<Grid>("WallPanel").Visibility==Visibility.Visible,"wall visible");
            }
            Check(File.ReadAllBytes(Path.Combine(ShareHost.Root,"Welcome.style")).SequenceEqual(personal),"opening prefs untouched");
            editor.ShowWallpaper(false);Settle(65);
            CheckGreeting();
            Check(!File.Exists(Path.Combine(ShareHost.Root,"Watcher.lnk")),"no login entry");
            editor.Close();app.Shutdown();
            Console.WriteLine("PASS "+checks+" WPF checks, offline only");
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.GetType().FullName+" "+e.Message+" "+e.StackTrace);return 1;}
    }
}
