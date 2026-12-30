using System;
using System.IO;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using DunGlow.Wallpaper;
using Drawing=System.Drawing;
using Imaging=System.Drawing.Imaging;

namespace NightCity.WelcomeDesk {
internal sealed partial class Studio {
    readonly WallSession wallSession=new WallSession();
    readonly DispatcherTimer wallTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
    Grid wall;
    Button tabFilm,tabWall;
    WallProfile wp,wallSaved;
    bool wallPage,wallBinding,wallLight,wallChat,wallSaving,wallChanged,wallKnown;
    bool profileInvalid;
    byte[] wallRevision;
    WallOrigin recoverable;
    bool detectingSession,otherWindow,launchAfterRestore;
    BitmapSource art;
    WallClip clip;
    string artPath;
    ArtVersion artVersion;
    // Keep only a small in-memory signature of the exact file decoded for
    // the preview. No source access when moving a slider or repainting.
    sealed class ArtVersion {
        readonly long length;
        readonly string digest;
        static string Digest(FileStream file){
            using(var sha=SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(file));
        }
        internal ArtVersion(FileStream file){length=file.Length;digest=Digest(file);}
        internal bool Matches(FileStream file){return file.Length==length&&Digest(file)==digest;}
    }
    int loading;
    internal T Wall<T>(string id) where T:class{return (T)wall.FindName(id);}
    Button WButton(string id){return Wall<Button>(id);}
    CheckBox WToggle(string id){return Wall<CheckBox>(id);}
    TextBlock WText(string id){return Wall<TextBlock>(id);}
    Slider WSlider(string id){return Wall<Slider>(id);}
    Button TopTab(string label){
        var t=new Button{Content=label,Width=88,Height=31,FontSize=14,Style=(System.Windows.Style)root.Resources["B"]};
        System.Windows.Automation.AutomationProperties.SetName(t,label);
        return t;
    }
    static void Chosen(Button b,bool on){
        b.Background=on?Ink(0x273D57):Brushes.Transparent;
        b.Foreground=on?Ink(0xBBE1FF):Ink(0xABB8CB);
        b.FontWeight=on?FontWeights.SemiBold:FontWeights.Normal;
    }
    void WallControls(){
        Title="DunGlow "+ReleaseCheck.Current+"  ·  Codex 美化  ·  by DunDunDun";
        hints[4]="为 Windows 上的 Codex 定制启动动画和应用背景。";
        tabFilm=TopTab("启动动画");tabWall=TopTab("应用背景");
        var tabs=new StackPanel{Orientation=Orientation.Horizontal};
        tabs.Children.Add(tabFilm);tabs.Children.Add(tabWall);
        var strip=new Border{Padding=new Thickness(3),Background=Ink(0x0D1118),Child=tabs,CornerRadius=new CornerRadius(11),
            Margin=new Thickness(273,0,0,0),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
        var bar=(Grid)Find<Border>("Bar").Child;
        var brand=(StackPanel)Find<Image>("Brand").Parent;
        foreach(UIElement child in brand.Children)if(child is Border)((Border)child).Margin=new Thickness(11,0,11,0);
        strip.SetBinding(UIElement.VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=Find<StackPanel>("TopActions")});
        bar.Children.Add(strip);
        Label("StarCaption").Text="Star";
        Btn("StarProject").Width=65;
        Find<Border>("StarNotice").Margin=new Thickness(0,0,6,0);
        Btn("SignNow").Width=91;Btn("Preferences").Width=89;Btn("Sharing").Width=63;
        Chosen(tabFilm,true);Chosen(tabWall,false);
        tabWall.Click+=delegate{ShowWallpaper(true);};
        tabFilm.Click+=delegate{ShowWallpaper(false);};
        wp=WallProfile.Load(ShareHost.Root,out profileInvalid,out wallRevision);wallSaved=wp.Copy();
        SystemParameters.StaticPropertyChanged+=SystemAnimationChanged;
        StateChanged+=delegate{
            AnimateArt(wallPage&&WindowState!=WindowState.Minimized&&wp.Enabled&&wp.Motion&&SystemParameters.ClientAreaAnimation);
        };
#if !TEST_HOST
        Activated+=delegate{
            if(wallPage&&otherWindow)FindExistingSession();
        };
#endif
        WallLauncherLabel();
        wallTimer.Tick+=delegate {
            if(!wallSaving&&recoverable!=null&&!recoverable.StillOpen()){
                recoverable=null;wallTimer.Stop();WallActions();
                WallNotice("原会话已失效。请完全退出 Codex 后再带背景启动。");
                FindExistingSession();
            }
            if(!wallSaving&&wallKnown&&(wallSession.CheckLegacy()||
                (wallSession.Lost&&(WButton("RestoreWall").IsEnabled||WButton("StartWall").IsEnabled)))){
                WallNotice(DisconnectHint,true);WallActions();
            }
            if(!wallSaving&&wallKnown&&!wallSession.Running){
                wallSession.ReleaseEnded();
                wallKnown=false;wallTimer.Stop();
                WallNotice("本次会话已结束。下一次可从这里重新启动。");
                WallActions();
            }
        };
    }
    // Discovery only reads Windows ownership metadata. The button and the
    // separate confirmation must be used before contacting the application.
    internal void ShowSessionState(WallOrigin active,bool running){
        recoverable=active;
        otherWindow=active==null&&running;
        if(active!=null)wallTimer.Start();
        else if(!wallKnown)wallTimer.Stop();
        WallActions();
        if(!otherWindow&&!wallSaving&&WText("WallStatus").Text==WallSession.AlreadyOpen){
            if(wallChanged)WallNotice("有未保存的背景修改。");
            else WallNotice(active==null?"Codex 已退出。可以点击「带背景启动」。":"已找到 1.4 启动的窗口，可恢复背景。");
        }
    }
    internal void FindExistingSession(){
        if(disposed||detectingSession||wallSaving||wallSession.Running||!installed||!wp.Enabled)return;
        detectingSession=true;WallActions();
        // Quick-open and tests may run before Application.Run has set up a
        // synchronization context. Always post WPF work to the owning thread.
        var owner=Dispatcher;
        Task.Run(delegate{
            WallOrigin active=null;
            bool running=false;
            try{
                active=WallOrigin.Recoverable();
                running=active!=null||WallOrigin.Running();
            }catch(Exception){active=null;}
            if(owner.HasShutdownStarted)return;
            owner.BeginInvoke(new Action(delegate{
                detectingSession=false;
                if(disposed||wallSession.Running)return;
                ShowSessionState(active,running);
            }));
        });
    }
    void SystemAnimationChanged(object sender,System.ComponentModel.PropertyChangedEventArgs args){
        if(args.PropertyName!="ClientAreaAnimation"&&args.PropertyName!="")return;
        Dispatcher.BeginInvoke(new Action(delegate{if(!disposed&&wallPage)PaintWall(false);}));
    }
    void WallLauncherLabel(){
        if(wallSession.Running||profileInvalid){
            Label("LaunchText").Text=profileInvalid?"检查背景":"管理背景";
            Btn("Launch").ToolTip=profileInvalid?"上次的壁纸或配置不可用，请打开设置重新选择":"返回当前背景设置";
            return;
        }
        bool on=wallSaved!=null&&wallSaved.Enabled;
        Label("LaunchText").Text=on?(recoverable==null?"带背景启动":"恢复当前背景"):"启动 Codex";
        Btn("Launch").ToolTip=on?"确认后，使用开屏动画与应用背景":"保存启动动画并打开 Codex";
        quick.ToolTip=on?"已使用应用背景，直接启动将先进入背景页确认权限。":"双击 DunGlow 直接播放并启动 Codex。按住 Shift 返回设置。";
    }
    void WallDrop(object sender,DragEventArgs e){
        bool dropping=e.RoutedEvent==DragDrop.DropEvent;
        // Never acknowledge a move. A drag source may delete its original
        // when it receives Move, even if the subsequent image decode fails.
        e.Handled=true;e.Effects=DragDropEffects.None;
        if(wallSaving||(e.AllowedEffects&DragDropEffects.Copy)==0)return;
        string[] files;
        try{
            if(!e.Data.GetDataPresent(DataFormats.FileDrop,false))return;
            if(!dropping){e.Effects=DragDropEffects.Copy;return;}
            files=e.Data.GetData(DataFormats.FileDrop,false) as string[];
        }catch(Exception){
            // An external OLE provider may have disappeared during the drag.
            if(dropping)WallNotice("无法读取拖入的文件，请重新拖入或点击「选择图片」。",true);
            return;
        }
        if(files==null||files.Length!=1||String.IsNullOrWhiteSpace(files[0])){
            WallNotice("请一次拖入一张 PNG、JPG 或 GIF。",true);return;
        }
        string path=files[0];
        if(!WallClip.IsGif(path)&&!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)&&
            !path.EndsWith(".jpg",StringComparison.OrdinalIgnoreCase)&&!path.EndsWith(".jpeg",StringComparison.OrdinalIgnoreCase)){
            WallNotice("请选择 PNG、JPG 或动态 GIF。",true);return;
        }
        e.Effects=DragDropEffects.Copy;
        PickArt(path);
    }
    void BuildWallPage(bool preflight){
        using(var stream=WallTheme.Open("dunglow.wall.xaml"))wall=(Grid)XamlReader.Load(stream);
        Grid.SetRow(wall,1);Grid.SetRowSpan(wall,2);
        root.Children.Insert(root.Children.IndexOf(PanelAt("Personal")),wall);
        WButton("DemoHome").Click+=delegate{wallChat=false;PaintWall(true);};
        WButton("DemoChat").Click+=delegate{wallChat=true;PaintWall(true);};
        WButton("DemoLight").Click+=delegate{wallLight=!wallLight;PaintWall(false);};
        WButton("ExploreDemo").Click+=delegate{
#if !TEST_HOST
            try{
                var file=ShareHost.PreviewPage();
                using(var view=Process.Start(new ProcessStartInfo(file){UseShellExecute=true})){}
                WallNotice("已打开 Lucy 本地示例，内含深浅模式和静态对比。");
            }catch{WallNotice("交互预览不可用，请检查预览文件及默认浏览器。",true);}
#endif
        };
        WButton("UseLucy").Click+=delegate{PickArt("");};
        WButton("UseIntro").Click+=delegate{
            var a=style.Background;
            if(a!=null&&(!a.Available()||a.Folder.IndexOf(".studio-",StringComparison.OrdinalIgnoreCase)>=0)){
                WallNotice("请先在启动动画页保存当前自定义开屏，再沿用图片。",true);return;
            }
            PickArt(a==null?"":a.StillPath);
        };
        WButton("SelectImage").Click+=delegate{
            var f=new OpenFileDialog{Title="选择应用背景",Filter="本机壁纸|*.png;*.jpg;*.jpeg;*.gif|动态 GIF|*.gif|静态图片|*.png;*.jpg;*.jpeg",CheckFileExists=true,
                Multiselect=false,DereferenceLinks=false};
            if(f.ShowDialog(this)==true)PickArt(f.FileName);
        };
        var drop=Wall<Grid>("ImageDrop");
        drop.DragOver+=WallDrop;
        drop.Drop+=WallDrop;
        foreach(string id in new[]{"WallEnabled","AutoReading","WallMotion"})
            WToggle(id).Click+=delegate{
                ReadWall(true);
#if !TEST_HOST
                if(id=="WallEnabled"&&wp.Enabled)FindExistingSession();
#endif
            };
        foreach(string id in new[]{"OpacitySlider","ReadingSlider","FrostSlider","XSlider","YSlider"}){
            string field=id;
            WSlider(id).ValueChanged+=delegate{
                if(!wallBinding){
                    if(field=="ReadingSlider")wallChat=true;
                    if(field=="OpacitySlider")wallChat=false;
                    ReadWall(false);
                }
            };
        }
        WButton("ResetWall").Click+=delegate{
            wp=new WallProfile{Enabled=true,AutoDim=true};
            wallLight=wallChat=false;LoadWall();UpdateWallDirty();
        };
        WButton("StartWall").Click+=delegate{StartDecorated();};
        WButton("SaveWall").Click+=delegate{SaveWallpaper();};
        WButton("RestoreWall").Click+=delegate{RestoreWallpaper();};
        LoadWall(preflight);
        if(profileInvalid)WallNotice("原壁纸或设置已不可用。请重新选择图片或恢复默认，再保存。",true);
    }
    internal void ShowWallpaper(bool showPage,bool preflight=false){
        if(disposed||working||busy||wide||draft!=null||wallSaving||showPage==wallPage)return;
        if(showPage){
            Pause();
            if(drawing){drawing=false;letterClock.Stop();type.Time(StrokePlan.Still);Unhook();}
            if(wall==null)BuildWallPage(preflight);
            Find<Grid>("Workspace").Visibility=Visibility.Collapsed;
            Find<Border>("Foot").Visibility=Visibility.Collapsed;
            wall.Visibility=Visibility.Visible;
        }else{
            launchAfterRestore=false;
            wall.Visibility=Visibility.Collapsed;
            Find<Border>("Foot").Visibility=Find<Grid>("Workspace").Visibility=Visibility.Visible;
        }
        wallPage=showPage;
        foreach(string id in new[]{"Preferences","SignNow","Sharing"})Btn(id).Visibility=showPage?Visibility.Collapsed:Visibility.Visible;
        Chosen(tabFilm,!showPage);Chosen(tabWall,showPage);
        if(showPage){
            WallActions();PaintWall(false);
#if !TEST_HOST
            if(!preflight)Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(delegate{
                if(!disposed&&wallPage)FindExistingSession();
            }));
#endif
        }
        else{AnimateArt(false);StartType();}
        if(IsActive)(showPage?tabWall:tabFilm).Focus();
    }
    void LoadWall(bool preflight=false){
        wallBinding=true;
        try{
            WToggle("WallEnabled").IsChecked=wp.Enabled;WToggle("AutoReading").IsChecked=wp.AutoDim;WToggle("WallMotion").IsChecked=wp.Motion;
            WSlider("OpacitySlider").Value=wp.Opacity;
            WSlider("ReadingSlider").Maximum=Math.Min(32,wp.Opacity);
            WSlider("ReadingSlider").Value=wp.Reading;
            WSlider("FrostSlider").Value=wp.Frost;
            WSlider("XSlider").Value=wp.FocusX;WSlider("YSlider").Value=wp.FocusY;
        }finally{wallBinding=false;}
        if(!preflight&&WallClip.IsGif(wp.Image)){
            // --background can open this tab before Application.Run installs
            // the dispatcher context. Defer until UI continuations are safe.
            string path=wp.Image;
            Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(delegate{
                if(!disposed&&wp.Image==path)PickArt(path,true);
            }));
            return;
        }
        // Installation checks exercise the bundled image. A broken external
        // wallpaper must not cause a good application update to roll back.
        var image=preflight?new WallProfile():wp;
        try{
            using(var source=String.IsNullOrEmpty(image.Image)?null:WallProfile.OpenImage(image.Image)){
                var movie=WallClip.IsGif(image.Image)?WallClip.Load(image.Image,image.Motion):null;
                SetImage(image.Image,movie!=null?movie.Frames[0]:Photo(image),movie,source==null?null:new ArtVersion(source));
            }
        }
        catch{ClearWallArt();WallNotice("无法显示这张图片，请重新选择。",true);}
        PaintWall(false);WallActions();
    }
    static BitmapSource Photo(WallProfile profile){
        using(var b=WallImage.Read(profile)){
            var data=b.LockBits(new Drawing.Rectangle(0,0,b.Width,b.Height),Imaging.ImageLockMode.ReadOnly,Imaging.PixelFormat.Format32bppPArgb);
            try{
                var bmp=BitmapSource.Create(b.Width,b.Height,96,96,PixelFormats.Pbgra32,null,data.Scan0,data.Stride*b.Height,data.Stride);
                bmp.Freeze();return bmp;
            }finally{b.UnlockBits(data);}
        }
    }
    void ClearWallArt(){
        AnimateArt(false);clip=null;art=null;artPath=null;artVersion=null;
        Wall<Image>("Art").Source=null;
    }
    void SetImage(string path,BitmapSource picture,WallClip movie,ArtVersion version){
        ClearWallArt();clip=movie;art=picture;artPath=path;artVersion=version;
        Wall<Image>("Art").Source=art;
        WText("PhotoTitle").Text=String.IsNullOrEmpty(path)?"Lucy  ·  冰蓝":Path.GetFileName(path);
        WText("PhotoSize").Text=art.PixelWidth+" × "+art.PixelHeight+"   ·   "+(movie!=null?"GIF "+movie.Frames.Length+" 帧":String.IsNullOrEmpty(path)?"内置原图":"本机文件");
    }
    internal async void PickArt(string path,bool restore=false){
        if(wallSaving)return;
        bool resume=restore&&launchAfterRestore,loaded=false;
        launchAfterRestore=false;
        var p=wp.Copy();p.Image=path;int id=++loading;
        SetWallBusy(true);
        try{
            bool isMovie=WallClip.IsGif(path);
            WallNotice(isMovie?"正在本机准备 GIF 循环…":"正在本机检查图片…");
            WallClip animation=null;
            ArtVersion version=null;
            BitmapSource picture=await Task.Run(delegate{
                // OpenImage rejects remote paths and links, and permits only
                // shared readers while we fingerprint and decode the file.
                using(var source=String.IsNullOrEmpty(path)?null:WallProfile.OpenImage(path)){
                    if(isMovie){
                        animation=WallClip.Load(path,true);
                        version=new ArtVersion(source);
                        return animation.Frames[0];
                    }
                    if(source!=null){WallImage.DataUri(p);version=new ArtVersion(source);}
                    return Photo(p);
                }
            });
            if(id!=loading||disposed)return;
            wp.Image=path;SetImage(path,picture,animation,version);
            if(restore){PaintWall(false);WallNotice("已载入本机 GIF。");loaded=true;return;}
            WToggle("WallEnabled").IsChecked=true;
            wallBinding=true;
            WSlider("XSlider").Value=String.IsNullOrEmpty(path)?54:50;
            WSlider("YSlider").Value=String.IsNullOrEmpty(path)?34:50;
            wallBinding=false;
            ReadWall(false);
        }catch(Exception){if(!disposed){
            if(restore){ClearWallArt();PaintWall(false);}
            WallNotice(WallClip.IsGif(path)?WallClip.Limits:"请选择有效的本机 PNG、JPG 或动态 GIF，不支持网络位置或链接。",true);
        }}
        finally{if(!disposed){
            SetWallBusy(false);
            if(resume&&loaded&&id==loading&&wallPage&&WindowState!=WindowState.Minimized)StartDecorated();
#if !TEST_HOST
            else if(restore&&wallPage)FindExistingSession();
#endif
        }}
    }
    void ReadWall(bool ease){
        if(wallBinding||wall==null)return;
        wallBinding=true;
        try{
            wp.Enabled=WToggle("WallEnabled").IsChecked==true;
            wp.Motion=WToggle("WallMotion").IsChecked==true;
            wp.AutoDim=WToggle("AutoReading").IsChecked==true;
            wp.Opacity=(int)WSlider("OpacitySlider").Value;
            WSlider("ReadingSlider").Maximum=Math.Min(32,wp.Opacity);
            wp.Reading=(int)WSlider("ReadingSlider").Value;
            wp.Frost=(int)WSlider("FrostSlider").Value;
            wp.FocusX=(int)WSlider("XSlider").Value;
            wp.FocusY=(int)WSlider("YSlider").Value;
        }finally{wallBinding=false;}
        UpdateWallDirty();PaintWall(ease);WallActions();
    }
    static bool SameProfile(WallProfile x,WallProfile y){
        return x.Enabled==y.Enabled&&x.AutoDim==y.AutoDim&&x.Motion==y.Motion&&x.Opacity==y.Opacity&&x.Reading==y.Reading&&
            x.Frost==y.Frost&&x.FocusX==y.FocusX&&x.FocusY==y.FocusY&&String.Equals(x.Image,y.Image,StringComparison.OrdinalIgnoreCase);
    }
    void UpdateWallDirty(){
        wallChanged=!SameProfile(wp,wallSaved);
        WallNotice(wallChanged?"有未保存的背景修改。":"已与保存的设置一致。");
    }
    void WallNotice(string message,bool error=false){
        var note=WText("WallStatus");
        note.Text=message;note.ToolTip=message;note.Foreground=Ink(error?0xFFB99Fu:0xB4C9DDu);
    }
    static SolidColorBrush Alpha(byte alpha,uint rgb){
        return new SolidColorBrush(Color.FromArgb(alpha,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
    }
    void PaintWall(bool ease){
        if(wall==null)return;
        Chosen(WButton("DemoHome"),!wallChat);Chosen(WButton("DemoChat"),wallChat);
        WButton("DemoLight").Content=wallLight?"深色":"浅色";
        Wall<StackPanel>("HomeSample").Visibility=wallChat?Visibility.Collapsed:Visibility.Visible;
        Wall<StackPanel>("ReadSample").Visibility=!wallChat?Visibility.Collapsed:Visibility.Visible;
        uint bg=wallLight?0xF5F8FCu:0x0F131Bu,glass=wallLight?0xF9FCFFu:0x161D28u;
        Wall<Grid>("Sample").Background=Ink(bg);
        TextElementSet(Wall<Grid>("SampleInk"),wallLight?0x181F2Au:0xF1F5FBu);
        Wall<Border>("Rail").Background=Alpha(149,bg);Wall<Border>("SampleBar").Background=Alpha(133,bg);
        Wall<Border>("DemoComposer").Background=Alpha(wallChat?(byte)232:(byte)207,glass);
        Wall<Border>("DemoNew").Background=wallChat?Brushes.Transparent:Alpha(38,0x859AB3);
        Wall<Border>("DemoProject").Background=wallChat?Alpha(38,0x859AB3):Brushes.Transparent;
        Wall<Border>("CodeSurface").Background=Ink(0x101419);
        TextElementSet(Wall<Border>("CodeSurface"),0xF1F5FB);
        Wall<System.Windows.Shapes.Rectangle>("Veil").Opacity=wallLight?.12:1;
        Wall<System.Windows.Shapes.Rectangle>("FrostSample").Effect=new BlurEffect{Radius=wp.Frost*.105};
        WText("HomeValue").Text=wp.Opacity+"%";
        WText("ReadingValue").Text=wp.AutoDim?wp.Reading+"%":"跟随壁纸";
        WText("FrostValue").Text=wp.Frost+"%";
        WText("FocusXValue").Text=wp.FocusX+"%";WText("FocusYValue").Text=wp.FocusY+"%";
        var read=Wall<StackPanel>("ReadControl");read.IsEnabled=wp.AutoDim;read.Opacity=wp.AutoDim?1:.46;
        var img=Wall<Image>("Art");
        if(art!=null){
            double scale=Math.Max(576d/art.PixelWidth,324d/art.PixelHeight);
            img.Width=scale*art.PixelWidth;img.Height=scale*art.PixelHeight;
            img.Margin=new Thickness((576-img.Width)*wp.FocusX*.01,(324-img.Height)*wp.FocusY*.01,0,0);
        }
        var paper=Wall<Grid>("Paper");
        double op=wp.Enabled?(wp.AutoDim&&wallChat?wp.Reading:wp.Opacity)*.01*(wallLight?.83:1):0;
        double old=paper.Opacity;
        paper.BeginAnimation(UIElement.OpacityProperty,null);paper.Opacity=op;
        if(ease&&SystemParameters.ClientAreaAnimation){
            var change=new DoubleAnimation(old,op,TimeSpan.FromMilliseconds(415)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};
            paper.BeginAnimation(UIElement.OpacityProperty,change);
        }
        WText("MotionHint").Text=!wp.Motion?(clip==null?"静态原图，关闭飘雪与运镜":"只显示 GIF 首帧"):
            !SystemParameters.ClientAreaAnimation?"系统已关闭动画，当前显示静态画面":
            clip!=null?"循环播放 GIF，保留原画节奏":"双层飘雪、冰蓝微光与缓慢运镜";
        AnimateArt(wallPage&&WindowState!=WindowState.Minimized&&wp.Enabled&&wp.Motion&&SystemParameters.ClientAreaAnimation);
    }
    static void TextElementSet(DependencyObject e,uint colour){System.Windows.Documents.TextElement.SetForeground(e,Ink(colour));}
    bool animating;
    void SnowLayer(bool front,bool on){
        var layer=Wall<System.Windows.Shapes.Rectangle>(front?"SnowNear":"SnowFar");
        if(!on){layer.RenderTransform=Transform.Identity;return;}
        const double ratio=576d/1633d;
        double w=ratio*(front?WallTheme.NearWidth:WallTheme.FarWidth);
        double h=ratio*(front?WallTheme.NearHeight:WallTheme.FarHeight);
        if(layer.Fill==null){
            var bmp=new BitmapImage();
            using(var data=new MemoryStream(WallTheme.Tile(front),false)){
                bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;
                bmp.StreamSource=data;bmp.EndInit();
            }
            bmp.Freeze();
            var brush=new ImageBrush(bmp){TileMode=TileMode.Tile,Stretch=Stretch.Fill,
                ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,w,h)};
            brush.Freeze();layer.Fill=brush;
            layer.Margin=new Thickness(-12,-h,-12,0);
        }
        var fall=new TranslateTransform();
        layer.RenderTransform=fall;
        fall.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,h,TimeSpan.FromSeconds(27)){
            RepeatBehavior=RepeatBehavior.Forever});
        fall.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(0,ratio*(front?-30:16),TimeSpan.FromSeconds(front?4.5:6.75)){
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
    }
    void AnimateArt(bool on){
        on=on&&art!=null;
        if(animating==on||wall==null)return;
        animating=on;
        var image=Wall<Image>("Art");
        if(clip!=null){
            image.BeginAnimation(Image.SourceProperty,null);
            if(!on)return;
            var cycle=new ObjectAnimationUsingKeyFrames{RepeatBehavior=RepeatBehavior.Forever};
            long ms=0;
            for(int i=0;i<clip.Frames.Length;i++){
                cycle.KeyFrames.Add(new DiscreteObjectKeyFrame(clip.Frames[i],KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
                ms+=10L*clip.Delays[i];
            }
            cycle.Duration=new Duration(TimeSpan.FromMilliseconds(ms));
            image.BeginAnimation(Image.SourceProperty,cycle);
            return;
        }
        Wall<Grid>("Weather").Visibility=on?Visibility.Visible:Visibility.Collapsed;
        SnowLayer(false,on);SnowLayer(true,on);
        Wall<System.Windows.Shapes.Rectangle>("Glacier").BeginAnimation(UIElement.OpacityProperty,
            on?new DoubleAnimation(.03,.31,TimeSpan.FromSeconds(13.5)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever}:null);
        image.RenderTransformOrigin=new Point(.5,.5);
        if(!on){image.RenderTransform=Transform.Identity;return;}
        var transform=new TransformGroup();
        transform.Children.Add(new ScaleTransform(1.012,1.012));
        var movement=new TranslateTransform();
        transform.Children.Add(movement);
        image.RenderTransform=transform;
        var drift=new DoubleAnimation(-1.35,1.35,TimeSpan.FromSeconds(13.5)){
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
        movement.BeginAnimation(TranslateTransform.XProperty,drift);
    }
}
}
