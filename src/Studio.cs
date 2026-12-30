using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Reflection;
using System.Windows.Shell;
using System.Collections.Generic;
using Shape=System.Windows.Shapes;
using S=global::Style;
namespace NightCity.WelcomeDesk {
internal sealed partial class Studio:Window {
    readonly Grid root;
    readonly StudioSurface film=new StudioSurface();
    readonly StudioSurface type=new StudioSurface();
    readonly DispatcherTimer rebuild=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(105)};
    readonly Stopwatch actual=new Stopwatch(),letterClock=new Stopwatch();
    readonly Button[] colours=new Button[S.Colours.Length];
    readonly Shape.Ellipse[] rings=new Shape.Ellipse[S.Colours.Length];
    readonly string[] modeKeys={"Pen","Rise","Mist"};
    readonly string[] sceneKeys={"Ink","Photo","Custom"};
    FrameBank bank;
    internal StudioPlayer Trial;
    bool sampleFrame;
    bool poster,softStart;
    bool wired,initial=true,dirty,playing,drawing,subscribed,stepUI,waiting,wide,pending,working;
    bool canWrite=true,installed;
    bool launched;
    int index,baseIndex,material=-1;
    S saved,style;
    readonly ComboBox fonts;
    readonly TextBox input;
    readonly Slider scale,pos;
    readonly CheckBox show,quick,watch,login;
    int watchDraft,watchSaved;
    bool loginBlocked;
    readonly TextBlock progress;
    string bad="";
    volatile bool disposed;
    internal T Find<T>(string n) where T:class{return (T)root.FindName(n);}
    Button Btn(string n){return Find<Button>(n);}
    static SolidColorBrush Ink(uint col){
        var brush=new SolidColorBrush(Color.FromRgb((byte)(col>>16),(byte)(col>>8),(byte)col));brush.Freeze();return brush;
    }
    static string Message(Exception e){
        if(e is ValidationError||e is UnsafeLocation||e is WatchProblem)return e.Message;
        if(e is UnauthorizedAccessException)return "目录不可写，解压到个人文件夹后再试。";
        if(e is IOException&&e.Message.StartsWith("设置已在"))return "设置已变更，请重新打开面板。";
        if(e is FileNotFoundException||e is DirectoryNotFoundException||e is InvalidDataException)return "资源不完整，请重新解压。";
        return "未能保存，请检查解压目录的写入权限。";
    }
    static Grid Root(){
        return (Grid)Application.LoadComponent(new Uri("/src/studio.xaml",UriKind.Relative));
    }
    internal Studio(int launchFailure){
        var prof=Stopwatch.StartNew();
        Title="DunGlow  ·  by DunDunDun";
        UseLayoutRounding=true;SnapsToDevicePixels=true;
        FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanMinimize;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Background=Ink(0x101319);
        WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,ResizeBorderThickness=new Thickness(0),
            CornerRadius=new CornerRadius(0),GlassFrameThickness=new Thickness(0),UseAeroCaptionButtons=false});
        var work=SystemParameters.WorkArea;
        double zoom=Math.Min(1,Math.Min((work.Width-28)/1016,(work.Height-22)/664));
        Width=Math.Round(1016*zoom);Height=Math.Round(664*zoom);
        root=Root();
        Report(prof,"markup");
        Content=new Viewbox{Stretch=Stretch.Uniform,Child=root};
        fonts=Find<ComboBox>("Typeface");input=Find<TextBox>("Caption");
        scale=Find<Slider>("Scale");pos=Find<Slider>("Position");
        show=Find<CheckBox>("Visible");quick=Find<CheckBox>("Quick");
        watch=Find<CheckBox>("Watch");login=Find<CheckBox>("Login");
        RefreshWatch();
        progress=Find<TextBlock>("Time");
        type.Demo=true;
        Find<Grid>("Film").Children.Add(film);Find<Grid>("PenSlot").Children.Add(type);
        try{saved=WelcomeStore.Read();}catch(Exception e){bad=Message(e);saved=new S();canWrite=false;}
        installed=ShareHost.Installed(ShareHost.Family);
        if(!ShareHost.Complete){canWrite=Directory.Exists(ShareHost.Root);bad="动画资源不完整，请重新解压。";}
        Report(prof,"settings");BuildFonts();Report(prof,"type");BuildTones();Connect();PersonalControls();Report(prof,"controls");
        try{
            bank=new FrameBank();
            Report(prof,"bank");
            Find<ImageBrush>("InkThumb").ImageSource=bank.Decode(51);
            Find<ImageBrush>("PhotoThumb").ImageSource=bank.Decode(121);
            Find<Border>("Fallback").Visibility=Visibility.Hidden;
        }catch(Exception){
            if(bank!=null){bank.Dispose();bank=null;}
            Find<TextBlock>("Info").Text="无法读取预览，请重新解压 Resources。";
            Btn("Play").IsEnabled=Btn("Expand").IsEnabled=pos.IsEnabled=false;
        }
        Report(prof,"image");wired=true;
        ShowModel(saved.Copy()); Report(prof,"arrange");
#if WALLPAPER
        WallControls();
#endif
        initial=false;
        if(style.Visible&&Valid()&&type.Plan!=null){
            type.Time(StrokePlan.In);
            ContentRendered+=delegate{if(!disposed&&!working)StartType();};
        }
#if !TEST_HOST
        // An offscreen test never owns the foreground. Only interactive
        // rehearsals should end when the user switches windows.
        Deactivated+=delegate{if(Trial!=null)Trial.Cancel();};
#endif
        Activated+=delegate{
            if(!working&&wired&&watchDraft==watchSaved&&!disposed){
                RefreshWatch();CheckState();
            }
        };
        if(launchFailure!=0)Say(ShareHost.Result(launchFailure),true);
        Closed+=delegate{
            ReleaseUpdate();
#if WALLPAPER
            CloseWallpaper();
#endif
            if(Trial!=null)Trial.Cancel();
            disposed=true;rebuild.Stop();Unhook();
            pad.StopReplay();film.AttachScene(null);scenes.Dispose();
            if(bank!=null)bank.Dispose();
        };
        StateChanged+=delegate{if(WindowState==WindowState.Minimized)Pause();};
        Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs args){
            if(UpdateVisible){DismissUpdate();args.Cancel=true;return;}
#if WALLPAPER
            if(!ConfirmWallpaperClose()){args.Cancel=true;return;}
#endif
            if(busy){Note("请等当前处理完成后再关闭。");args.Cancel=true;return;}
            if(draft!=null){
                if(!draft.Same(style)){
                    var answer=MessageBox.Show(this,"保存刚才的个性化修改吗？","DunGlow",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
                    if(answer==MessageBoxResult.Cancel||answer==MessageBoxResult.Yes&&!ApplyDraft(true)){args.Cancel=true;return;}
                }
                ClosePage();
            }
            if(launched||!dirty||working)return;
            MessageBoxResult choice=MessageBox.Show(this,"要保存刚才的修改吗？","DunGlow",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            if(choice==MessageBoxResult.Cancel||choice==MessageBoxResult.Yes&&!Commit())args.Cancel=true;
        };
        PreviewKeyDown+=OnKey;
    }
    [Conditional("TEST_HOST")]static void Report(Stopwatch time,string item){Console.WriteLine(item+" "+time.ElapsedMilliseconds);}
    readonly StudioSurface[] fontPreviews=new StudioSurface[S.Fonts.Length];
    readonly TextBlock[] descriptions=new TextBlock[S.Fonts.Length];
    void EnsureFont(int i){
        if(i<0||i>=S.Fonts.Length||fontPreviews[i].Plan!=null)return;
        var st=new S{Text=S.Fonts[i]=="kai"?"字":"Aa",Font=S.Fonts[i]};
        var plan=new StrokePlan(st,ShareHost.Root);
        if(plan.Face.Tag!=st.Font)descriptions[i].Text="系统替代";
        fontPreviews[i].Load(plan,S.Gate-.12);
    }
    void BuildFonts(){
        for(int i=0;i<S.Fonts.Length;i++){
            var panel=new StackPanel{Orientation=Orientation.Horizontal};
            var glyph=new StudioSurface{Demo=true,Width=48,Height=31,Round=false,VerticalAlignment=VerticalAlignment.Center};
            fontPreviews[i]=glyph;
            var name=new TextBlock{Text=S.Names[i],Width=92,Margin=new Thickness(4,0,0,0),VerticalAlignment=VerticalAlignment.Center,FontSize=14};
            var eng=new TextBlock{Text=S.Sources[i],Foreground=Ink(0x9FADC2),VerticalAlignment=VerticalAlignment.Center,FontSize=12.5};
            descriptions[i]=eng;panel.Children.Add(glyph);panel.Children.Add(name);panel.Children.Add(eng);
            var option=new ComboBoxItem{Content=panel};
            System.Windows.Automation.AutomationProperties.SetName(option,S.Names[i]);
            fonts.Items.Add(option);
        }
        EnsureFont(Array.IndexOf(S.Fonts,saved.Font));
        fonts.DropDownOpened+=delegate{for(int i=0;i<S.Fonts.Length;i++)EnsureFont(i);};
        ContentRendered+=delegate{
            int at=0;
            var lazy=new DispatcherTimer(DispatcherPriority.ApplicationIdle,Dispatcher){Interval=TimeSpan.FromMilliseconds(42)};
            lazy.Tick+=delegate{
                if(disposed||at==S.Fonts.Length){lazy.Stop();return;}
                if(!playing)EnsureFont(at++);
            };
            lazy.Start();
        };
    }
    void BuildTones(){
        var box=Find<StackPanel>("Colours");
        for(int i=0;i<colours.Length;i++){
            int id=i;
            var button=new Button{Width=40,Height=39,Style=(System.Windows.Style)root.Resources["B"],ToolTip=S.SwatchNames[i]};
            var swatch=new Grid{Width=31,Height=31};
            var ring=new Shape.Ellipse{StrokeThickness=1.6};
            rings[i]=ring;
            swatch.Children.Add(ring);
            swatch.Children.Add(new Shape.Ellipse{Fill=Ink(S.Swatches[i]),Width=21,Height=21});
            button.Content=swatch;colours[i]=button;
            System.Windows.Automation.AutomationProperties.SetName(button,S.SwatchNames[i]);
            button.Click+=delegate{style.Tone=id;Decorate();Edit(false);ShowScale();};
            box.Children.Add(button);
        }
    }
    void Connect(){
        Btn("Minimize").Click+=delegate{WindowState=WindowState.Minimized;};
        Btn("Exit").Click+=delegate{Close();};
        Find<Border>("Bar").MouseLeftButtonDown+=Drag;
        Find<Grid>("CinemaHeader").MouseLeftButtonDown+=Drag;
        Btn("Return").Click+=delegate{Enlarge(false);};
        Btn("Expand").Click+=delegate{Enlarge(!wide);};
        Btn("Play").Click+=delegate{Toggle();};
        Btn("Rehearse").Click+=delegate{BeginTrial();};
        Find<Grid>("Film").MouseLeftButtonUp+=delegate{Toggle();};
        pos.ValueChanged+=delegate{
            if(!stepUI&&wired){Pause();sampleFrame=poster=false;Seek((int)Math.Round(pos.Value),true);}
        };
        pos.PreviewMouseLeftButtonDown+=delegate{if(wired)Pause();};
        scale.ValueChanged+=delegate{if(wired){style.Size=(int)Math.Round(scale.Value);Decorate();Edit(false);ShowScale();}};
        scale.MouseDoubleClick+=delegate{scale.Value=100;};
        input.TextChanged+=delegate{
            if(!wired)return;
            if(style.Personal.Timed)style.Personal.Greetings[style.Period]=input.Text;
            else style.Text=input.Text;
            CheckState();
            if(Valid()){rebuild.Stop();rebuild.Start();}
        };
        input.GotKeyboardFocus+=delegate{Find<Border>("EditBox").BorderBrush=Ink(0x98CCFD);};
        input.LostKeyboardFocus+=delegate{Find<Border>("EditBox").BorderBrush=Ink(0x364152);};
        rebuild.Tick+=delegate{rebuild.Stop();Edit(true);};
        fonts.SelectionChanged+=delegate{if(wired&&fonts.SelectedIndex>=0){EnsureFont(fonts.SelectedIndex);style.Font=S.Fonts[fonts.SelectedIndex];Edit(true);ShowScale();}};
        show.Click+=delegate{
            style.Visible=show.IsChecked==true;
            bool restored=false;
            if(!style.Visible){
                if(style.Personal.Timed&&!GreetingDraft.Valid(style.Greeting)){
                    style.Personal.Greetings[style.Period]=saved.Personal.Greetings[style.Period];
                    restored=true;
                }else if(!style.Personal.Timed&&!String.IsNullOrEmpty(style.Text)&&!GreetingDraft.Valid(style.Text)){
                    style.Text=saved.Text;
                    restored=true;
                }
            }
            if(restored)input.Text=style.Greeting;
            Decorate();Edit(true);
            if(restored)Say("欢迎语已关闭，未完成的文字已恢复为上次保存的内容。");
        };
        login.Click+=delegate{ShowWatch(WatchControl.Choice(watchDraft,true,login.IsChecked==true));CheckState();};
        watch.Click+=delegate{ShowWatch(WatchControl.Choice(watchDraft,false,watch.IsChecked==true));CheckState();};
        quick.Click+=delegate{style.Quick=quick.IsChecked==true;CheckState();};
        Btn("Replay").Click+=delegate{StartType();};
        Find<Grid>("PenSlot").MouseLeftButtonUp+=delegate{StartType();};
        for(int i=0;i<modeKeys.Length;i++){
            int q=i;
            Btn(modeKeys[i]).Click+=delegate{style.Mode=S.Motions[q];Decorate();Edit(true);};
        }
        for(int i=0;i<2;i++){
            int q=i;
            Btn(sceneKeys[i]).Click+=delegate{
                Pause();style.Scene=S.Entries[q];
                Decorate();Edit(false);PreviewStart();
                if(bank!=null)Toggle();
            };
        }
        Btn("Defaults").Click+=delegate{
            var p=style.Personal;
            if((p.Library.Count>0||p.Signature!=null)&&MessageBox.Show(this,
                "恢复默认会重置背景库和签名。需要保留时，请先导出主题。继续吗？","DunGlow",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
            ShowWatch(0);ShowModel(new S());
        };
        Btn("Save").Click+=delegate{Commit();};
        Btn("Launch").Click+=delegate{BeginLaunch(true);};
    }
    void Drag(object s,MouseButtonEventArgs e){
        if(e.ChangedButton==MouseButton.Left&&e.ButtonState==MouseButtonState.Pressed)try{DragMove();}catch(InvalidOperationException){}
    }
    void OnKey(object sender,KeyEventArgs e){
        if(UpdateVisible){
            if(e.Key==Key.Escape){DismissUpdate();e.Handled=true;}
            return;
        }
#if WALLPAPER
        if(WallKey(e))return;
#endif
        if(Trial!=null){
            if(e.Key==Key.Escape||e.Key==Key.F11)Trial.Cancel();
            e.Handled=true;return;
        }
        if(draft!=null){
            if(busy){e.Handled=true;return;}
            if(e.Key==Key.Escape){ClosePage();e.Handled=true;}
            if(e.Key==Key.S&&Keyboard.Modifiers==ModifierKeys.Control){ApplyDraft(true);e.Handled=true;}
            if(page==1&&e.Key==Key.Z&&Keyboard.Modifiers==ModifierKeys.Control){pad.Undo();e.Handled=true;}
            return;
        }
        if(e.Key==Key.F11&&!working){BeginTrial();e.Handled=true;return;}
        if(e.Key==Key.Escape&&wide){Enlarge(false);e.Handled=true;}
        if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.S){if(!working)Commit();e.Handled=true;}
        if(e.Key==Key.Space&&!input.IsKeyboardFocusWithin&&!fonts.IsKeyboardFocusWithin&&!(Keyboard.FocusedElement is ButtonBase)){
            if(bank!=null)Toggle();e.Handled=true;
        }
        if(e.Key==Key.Enter&&input.IsKeyboardFocusWithin){if(Valid())StartType();e.Handled=true;}
    }
    void ShowModel(S next){
        wired=false;Pause();rebuild.Stop();
        style=next;
        if(style.Personal.Timed)style.PreviewPeriod=SceneProfile.Period(DateTime.Now);
        fonts.SelectedIndex=Array.IndexOf(S.Fonts,style.Font);EnsureFont(fonts.SelectedIndex);
        input.Text=style.Greeting;show.IsChecked=style.Visible;quick.IsChecked=style.Quick;
        scale.Value=style.Size;
        wired=true;Decorate();Edit(!initial);PreviewStart();
    }
    void Decorate(){
        for(int i=0;i<modeKeys.Length;i++){
            bool on=S.Motions[i]==style.Mode;var b=Btn(modeKeys[i]);
            b.Background=on?Ink(0x293C52):Brushes.Transparent;
            b.BorderBrush=on?Ink(0x395571):Brushes.Transparent;
            b.Foreground=Ink(on?0xCAE8FFu:0xA3B0C1u);
        }
        for(int i=0;i<sceneKeys.Length;i++){
            bool on=S.Entries[i]==style.Scene;string name=sceneKeys[i];var b=Btn(name);
            b.Background=Ink(on?0x1A2C40u:0x191E27u);
            b.Foreground=Ink(on?0xCBEBFFu:0xE2E9F2u);
            b.BorderBrush=Ink(on?0x7AB5EEu:0x303947u);
            Find<Shape.Ellipse>(name+"Radio").Stroke=Ink(on?0xABDCFFu:0x607186u);
            Find<Shape.Ellipse>(name+"Dot").Visibility=on?Visibility.Visible:Visibility.Hidden;
        }
        Find<TextBlock>("SizeLabel").Text=style.Size+"%";
        Find<TextBlock>("ColourName").Text=S.SwatchNames[style.Tone];
        for(int i=0;i<rings.Length;i++)rings[i].Stroke=i==style.Tone?Ink(S.Swatches[i]):Brushes.Transparent;
        var canvas=Find<Canvas>("Options");
        canvas.Opacity=style.Visible?1:.47;canvas.IsEnabled=style.Visible;
        bool onlyInk=style.HasInk&&!style.Personal.PairText;
        input.IsReadOnly=onlyInk;input.Opacity=onlyInk ? .45 : 1;
        input.ToolTip=onlyInk?"手写签名 → 同时显示欢迎语":null;
        fonts.IsEnabled=!onlyInk;fonts.Opacity=onlyInk ? .50 : 1;
        foreach(string key in modeKeys)Btn(key).IsEnabled=!style.HasInk||key=="Pen";
        DescribeScene();
    }
    bool Valid(){
        try{WelcomeStore.Validate(style.Text);WelcomeStore.Validate(style.Greeting);
            return (style.HasCaption||!style.Visible)&&(!style.Personal.Timed||!String.IsNullOrWhiteSpace(style.Greeting));
        }catch(ValidationError){return false;}
    }
    void Say(string msg,bool error=false){
        var status=Find<TextBlock>("Status");status.Text=msg;status.ToolTip=msg;
        status.Foreground=Ink(error?0xFFB99Fu:0xA3B3C9u);
    }
    void ShowWatch(int flags){
        watchDraft=flags;
        watch.IsChecked=(flags&WatchControl.Watch)!=0;
        login.IsChecked=(flags&WatchControl.Login)!=0;
    }
    void RefreshWatch(){
        try{
            watchSaved=WatchControl.State();
            loginBlocked=(watchSaved&WatchControl.Login)!=0&&WatchControl.BlockedByWindows();
            ShowWatch(watchSaved);
#if WALLPAPER && !TEST_HOST
            if(WatchControl.Entry().State()<0){
                // A side-by-side preview must not stop the installed watcher's
                // session or take over its login shortcut.
                watch.IsEnabled=login.IsEnabled=false;
                watch.ToolTip=login.ToolTip="此电脑的自启由另一份 DunGlow 管理。请先在原托盘中停用监听并移除自启。";
                ToolTipService.SetShowOnDisabled(watch,true);
                ToolTipService.SetShowOnDisabled(login,true);
            }
#endif
        }catch{
            watch.IsEnabled=login.IsEnabled=false;
            bad="未能读取托盘或登录设置。";
        }
    }
    void CheckState(){
        dirty=!saved.Same(style)||watchDraft!=watchSaved;
        bool ok=Valid();
        var count=Find<TextBlock>("Count");
        count.Text=StringInfo.ParseCombiningCharacters(style.Greeting).Length+" / 40";
        count.Foreground=Ink(ok?0x9CA9BCu:0xFFB99Fu);
        Btn("Rehearse").IsEnabled=ok&&ShareHost.Complete&&!working;
        Btn("Save").IsEnabled=ok&&canWrite&&!working;
        Btn("Launch").IsEnabled=installed&&canWrite&&ok&&ShareHost.Complete&&!working;
        if(!installed)Btn("Launch").ToolTip="当前用户还未安装 Codex 桌面版，可先在这里预览";
        if(!ok){
            try{
                WelcomeStore.Validate(style.Greeting);
                Say(style.Personal.Timed?"请填写当前时段的问候语。":"请输入文字，或关闭欢迎语。",true);
            }
            catch(ValidationError e){Say(e.Message,true);}
        }
        else if(bad.Length>0)Say(bad,true);
        else if(watchDraft!=watchSaved){
            if(watchDraft==3)Say("保存后立即监听，登录 Windows 时自动启用。");
            else if(watchDraft==1)Say("保存后仅在本次登录期间监听。");
            else Say("保存后停止监听，并移除本程序的开机自启。");
        }
        else if(loginBlocked)Say("开机自启已被 Windows 禁用，请在「启动应用」中允许 DunGlow。",true);
        else if(!installed)Say("未检测到 Codex 桌面版，可预览和保存。");
        else if(!dirty&&watchSaved==2)Say("已退出监听，下次登录会自动启动。");
        else if(!dirty&&(watchSaved&1)!=0){
            if(WatchControl.Paused)Say("监听已暂停，可从托盘恢复。");
            else if(!WatchControl.Connected)Say("正在等待 Windows 启动记录。");
            else Say(watchSaved==3?"正在监听 Codex · 已开启登录自启 · 双击托盘图标打开设置":"正在监听 Codex · 仅本次登录生效");
        }
        else if(style.Quick)Say(dirty?"保存后生效，按住 Shift 打开设置。":"按住 Shift 打开 DunGlow 可返回设置。");
        else if(dirty)Say("有未保存的更改");
        else Say("启动时自动保存当前设置");
    }
    void Edit(bool animate){
        rebuild.Stop();
        CheckState();
        if(!Valid())return;
        try{
            var plan=new StrokePlan(style,ShareHost.Root);
            if(style.Visible&&plan.Pieces.Count==0)throw new ArgumentException();
            if(plan.Face.Tag!=style.Font)Say("本机缺少所选字体，已使用系统字体。");
            film.Load(plan,(index-S.Lead)/60.0);
            type.Load(plan,StrokePlan.Still);
            if(animate&&style.Visible)StartType();
        }catch{
            Btn("Save").IsEnabled=Btn("Launch").IsEnabled=Btn("Rehearse").IsEnabled=false;
            Say("无法显示当前文字，请换用其他字体或内容。",true);
        }
    }
    void ShowScale(){
        // Editing size or colour should have an immediately visible result
        // even when the scrubber is parked on Lucy's portrait.
        if(!playing&&bank!=null&&style.Visible&&Valid()){
            Seek(S.Lead+194-Begin,true);
            sampleFrame=true;poster=false;
        }
    }
    void StartType(){
#if WALLPAPER
        if(wallPage)return;
#endif
        if(!style.Visible||type.Plan==null||!Valid())return;
        drawing=true;letterClock.Restart();type.Time(StrokePlan.In);
        Subscribe();
    }
    int Begin{get{return style.Scene=="photo"?S.Lead:0;}}
    const int End=382;
    void PreviewStart(){
        stepUI=true;
        pos.Minimum=0;pos.Maximum=End-Begin;pos.Value=0;index=Begin;baseIndex=Begin;stepUI=false;
        material=-1;sampleFrame=false;poster=true;
        if(bank!=null){
            film.Image=Find<ImageBrush>("PhotoThumb").ImageSource as BitmapSource;
            film.Poster=null;
            try{film.AttachScene(style.Background);}
            catch{film.AttachScene(null);Say("背景无法显示，请在「我的背景」中移除后重新添加。",true);}
            film.Time(style.Background==null?-1:-1.8);
        }
        ShowClock();
    }
    void ShowClock(){
        stepUI=true;
        int abs=index-Begin;pos.Value=abs;
        progress.Text=string.Format(CultureInfo.InvariantCulture,"{0:0.00} / {1:0.00}",index==End?style.Seconds:abs/60.0,style.Seconds);
        stepUI=false;
    }
    void Seek(int local,bool immediate){
        if(bank==null)return;
        int want=Math.Min(End,Math.Max(Begin,local+Begin));
        if(material==want && index==want)return;
        // No stock frames under a custom scene. Prime only the common
        // landing frames just before the local vector reaches its full form.
        if(film.Scene!=null&&want<299){
            if(want>=286)bank.Get(299);
            pending=false;index=material=want;
            film.Transport(index/60.0,playing,immediate&&!playing);
            film.Time((index-S.Lead)/60.0);ShowClock();return;
        }
        BitmapSource pic=bank.Get(want);
        if(pic==null&&immediate)pic=bank.Decode(want);
        if(pic==null){pending=true;index=want;return;}
        pending=false;index=want;material=index;
        film.Image=pic;
        film.Poster=softStart&&playing&&want<Begin+10?(Find<ImageBrush>("PhotoThumb").ImageSource as BitmapSource):null;
        film.Transition=1-WelcomeLayer.Curve((want-Begin)/10.0);
        film.Transport(index/60.0,playing&&!waiting,immediate&&!playing);
        film.Time((index-S.Lead)/60.0);ShowClock();
    }
    void Subscribe(){
        if(subscribed)return;
        CompositionTarget.Rendering+=Tick;subscribed=true;
    }
    void Unhook(){
        if(!subscribed)return;
        CompositionTarget.Rendering-=Tick;subscribed=false;
    }
    void Tick(object s,EventArgs e){
        if(disposed)return;
        if(drawing){
            double t=StrokePlan.In+letterClock.Elapsed.TotalSeconds;
            type.Time(Math.Min(StrokePlan.Still,t));
            if(t>=StrokePlan.Still){drawing=false;letterClock.Stop();}
        }
        if(playing){
            if(bank.Failed){Pause();Say("预览暂时不可用，仍可启动。",true);return;}
            int slot=baseIndex+(int)(actual.Elapsed.TotalSeconds*60);
            if(waiting){
                var begin=bank.Get(baseIndex);
                if(begin!=null || actual.ElapsedMilliseconds>175){
                    Seek(baseIndex-Begin,true);waiting=false;film.Transport(baseIndex/60.0,true,true);actual.Restart();
                }
            }else{
                Seek(slot-Begin,slot>=End);
                if(slot>End)Pause();
            }
        }
        if(!drawing&&!playing)Unhook();
    }
    void Pause(){
        playing=false;waiting=false;actual.Stop();film.Transport(index/60.0,false,false);
        if(softStart){softStart=false;film.Poster=null;film.InvalidateVisual();}
        if(pending&&bank!=null){Seek(index-Begin,true);pending=false;}
        Find<Shape.Path>("PlayMark").Data=Geometry.Parse("M1 1 Q1 -1 3 .4 L14 7 Q16 8 14 9 L3 15.6 Q1 17 1 15 Z");
        if(!drawing)Unhook();
    }
    void Toggle(){
        if(bank==null||working)return;
        if(playing){Pause();return;}
        Find<Shape.Path>("PlayMark").Data=Geometry.Parse("M1,0 h4 v15 h-4 Z M10,0 h4 v15 h-4 Z");
        baseIndex=sampleFrame||index>=End?Begin:index;
        softStart=style.Background==null&&poster&&baseIndex==Begin&&Begin==0;
        sampleFrame=poster=false;
        waiting=film.Scene==null||baseIndex>=299;playing=true;
        if(waiting)bank.Get(baseIndex);
        else{Seek(baseIndex-Begin,true);film.Transport(baseIndex/60.0,true,true);}
        actual.Restart();Subscribe();
    }
    void Enlarge(bool toWide){
        if(wide==toWide||bank==null)return;
        var a=Find<Grid>("Film");var b=Find<Grid>("Transport");
        ((Panel)a.Parent).Children.Remove(a);((Panel)b.Parent).Children.Remove(b);
        Find<Grid>(toWide?"Screen":"PreviewSlot").Children.Add(a);
        Grid.SetRow(b,toWide?0:2);
        var parent=toWide?Find<Grid>("BigTransport"):(Grid)Find<Grid>("PreviewSlot").Parent;
        parent.Children.Add(b);
        Find<Grid>("Cinema").Visibility=toWide?Visibility.Visible:Visibility.Collapsed;
        Btn("Expand").ToolTip=toWide?"返回设置":"放大预览";
        if(IsActive){if(toWide)Btn("Return").Focus();else Btn("Expand").Focus();}
        wide=toWide;
    }
    bool Commit(){
        if(!canWrite||!Valid()||!Btn("Save").IsEnabled)return false;
        try{
            if(rebuild.IsEnabled){Edit(false);if(!Btn("Save").IsEnabled)return false;}
            var prior=saved;
            bool adjust=watchDraft!=watchSaved;
            if(adjust && WatchControl.State()!=watchSaved){
                RefreshWatch();CheckState();
                throw new WatchProblem("托盘状态已变更，请重新确认开关。");
            }
            S next=scenes.Persist(style);WelcomeStore.Save(next,prior);style=next;
            try{
                if(adjust)WatchControl.Set(watchDraft);
            }catch{
                try{WelcomeStore.Save(prior,style);}catch{
                    saved=WelcomeStore.Read();RefreshWatch();CheckState();
                    throw new WatchProblem("欢迎语已更新，监听设置未完成，请检查开关。");
                }
                throw;
            }
            saved=style.Copy();RefreshWatch();CheckState();
            if(style.Background!=null&&film.Scene!=style.Background){Pause();PreviewStart();}
            if(!loginBlocked&&watchSaved==0)Say(style.Quick?"已保存。按住 Shift 打开 DunGlow 可返回设置。":"已保存");
            return true;
        }catch(Exception e){Say(e is InvalidDataException?Failure(e):Message(e),true);return false;}
    }
    void BeginTrial(){
        if(working||!Btn("Rehearse").IsEnabled||!Valid())return;
        if(rebuild.IsEnabled){Edit(false);if(!Btn("Rehearse").IsEnabled)return;}
        Pause();
        working=true;
        if(IsActive)Btn("Rehearse").Focus();
        root.IsHitTestVisible=false;
        Say("正在准备全屏试播，按 Esc 返回。");
        try{
            var hwnd=new System.Windows.Interop.WindowInteropHelper(this).Handle;
            Trial=new StudioPlayer(hwnd,style);
            Trial.Start(delegate(int result){
                if(disposed||Dispatcher.HasShutdownStarted)return;
                Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate{
                    if(disposed)return;
                    EndTrial(result);
                }));
            });
        }catch{EndTrial(6);}
    }
    void EndTrial(int result){
#if TEST_HOST
        Console.WriteLine("Trial result="+result);
#endif
        Trial=null;working=false;root.IsHitTestVisible=true;CheckState();
        if(result!=0&&result!=3)Say(ShareHost.Result(result),true);
    }
    void BeginLaunch(bool save){
#if WALLPAPER
        if(LaunchFromWall())return;
#endif
        if(working||!Btn("Launch").IsEnabled||save&&!Commit())return;
        Pause();working=true;Say("正在打开 Codex…");
        root.IsEnabled=false;Btn("Launch").IsEnabled=false;
        Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
            if(disposed)return;
            IDisposable manual=null;
            try{
                manual=WatchControl.MarkManual();
                var p=ShareHost.LaunchByClick();
                if(p==null)throw new IOException();
                Hide();
                ThreadPool.QueueUserWorkItem(delegate(object unused){
                    int result=6;
                    using(manual)using(p){
                        try{if(p.WaitForExit(70000))result=p.ExitCode;}catch{}
                    }
                    if(disposed)return;
                    Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate{
                        if(disposed)return;
                        if(result==0){launched=true;Close();return;}
                        working=false;root.IsEnabled=true;CheckState();
                        ShowActivated=false;Show();Say(ShareHost.Result(result),true);
                    }));
                });
            }catch(Exception e){
                if(manual!=null)manual.Dispose();
                working=false;root.IsEnabled=true;CheckState();
                Say(e is InvalidDataException?"启动资源已变更，请从原压缩包重新解压。":"无法打开 Codex，请确认桌面版已安装。",true);
            }
        }));
    }
}
internal static class StartStudio {
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern short GetKeyState(int code);
    internal static bool ShouldLaunch(bool settings,bool shift,S current){
        return !settings && !shift && current!=null && current.Quick;
    }
    // The Startup link requests the tray explicitly. It bypasses Quick
    // before any WPF initialization and never activates Codex at login.
    [STAThread]static int Main(string[] args){
        if(args.Length==1 && args[0]=="--check")return CheckPackage();
        if(args.Length>1)return 2;
#if WALLPAPER
        if(args.Length==1&&args[0]=="--background")return ShowSettings(0,true);
        if(args.Length==1&&args[0]=="--check-recovery"){
            // Windows metadata only. No attachment, application launch or UI.
            try{
                var origin=DunGlow.Wallpaper.WallOrigin.Recoverable();
                if(origin==null)return 45;
                return origin.Verify()&&origin.StillOpen()?0:46;
            }catch{return 47;}
        }
        if(args.Length==1&&args[0]=="--check-background"){
            try{
                if(ShareHost.WallpaperProgram()==null||!ShareHost.HasManager())return 40;
                if(!File.Exists(ShareHost.PreviewPage()))return 43;
                bool invalid;
                var p=DunGlow.Wallpaper.WallProfile.Load(ShareHost.Root,out invalid);
                if(invalid)return 44;
                var data=DunGlow.Wallpaper.WallTheme.Sheet(p);
                if(!data.Contains("data:image/")||!data.Contains("z-index: -1"))return 41;
                return CheckPackage();
            }catch{return 42;}
        }
#endif
        if(args.Length==1&&args[0]!="--settings")return WatchControl.Command(args[0]);
        if(args.Length==1)UpdateInstaller.FinishPrevious();
        int failure=0;
        try{
            bool manual=args.Length==1,shift=(GetKeyState(0x10)&0x8000)!=0;
            if(!manual&&!shift&&ShouldLaunch(false,false,WelcomeStore.Read())&&ShareHost.Installed(ShareHost.Family)){
#if WALLPAPER
                bool invalid;
                if(DunGlow.Wallpaper.WallProfile.Load(ShareHost.Root,out invalid).Enabled||invalid)return ShowSettings(0,true);
#endif
                using(WatchControl.MarkManual())using(var playback=ShareHost.LaunchByClick()){
                    if(playback!=null&&playback.WaitForExit(70000))failure=playback.ExitCode;
                    else failure=5;
                }
                if(failure==0)return 0;
            }
        }catch(InvalidDataException){failure=4;}catch{failure=6;}
        return ShowSettings(failure);
    }
    // Noninteractive verification: no app activation, no visible windows,
    // no desktop capture and no edits. This is also run after ZIP extraction.
    static int CheckPackage(){
        try{
            var setting=WelcomeStore.Read();
            if(!ShareHost.Intact())return 4;
            if(!setting.Same(S.Read(ShareHost.Root)))return 9;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var ui=new Studio(0);
            try{
                var grid=ui.Find<Grid>("Shell");grid.Measure(new Size(1016,664));
                grid.Arrange(new Rect(0,0,1016,664));grid.UpdateLayout();
                if(ui.Find<ComboBox>("Typeface").Items.Count!=S.Fonts.Length || !ui.Find<Button>("Play").IsEnabled)return 10;
                var canvas=ui.Find<Grid>("Film").Children[0] as StudioSurface;
                if(canvas==null||canvas.Image==null||canvas.Plan==null)return 11;
                if(setting.Visible&&canvas.Plan.Pieces.Count==0)return 12;
                ui.Find<Slider>("Position").Value=(setting.Scene=="ink"?108:0)+194;
                var shot=new RenderTargetBitmap(1016,664,96,96,PixelFormats.Pbgra32);shot.Render(grid);
                var bytes=new byte[1016*664*4];shot.CopyPixels(bytes,4064,0);
                int lit=0;
                for(int i=2;i<bytes.Length;i+=4)if(bytes[i]>135)lit++;
                if(lit<1500)return 13;
#if WALLPAPER
                ui.ShowWallpaper(true,true);
                grid.Measure(new Size(1016,664));grid.Arrange(new Rect(0,0,1016,664));grid.UpdateLayout();
                if(ui.Wall<Image>("Art").Source==null||ui.Wall<Grid>("WallPanel").ActualWidth!=1016)return 14;
                shot.Render(grid);
                ui.ShowWallpaper(false);
#endif
                return 0;
            }finally{ui.Close();app.Shutdown();}
        }catch{return 7;}
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int ShowSettings(int failure,bool background=false){
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            var ui=new Studio(failure);
#if WALLPAPER
            if(background)ui.ShowWallpaper(true);
#endif
            app.MainWindow=ui;
            return app.Run(ui);
        }catch(Exception){
            MessageBox.Show("无法打开设置，请将整个文件夹解压到本地后重试。","DunGlow",MessageBoxButton.OK,MessageBoxImage.Warning);
            return 6;
        }
    }
}
}
