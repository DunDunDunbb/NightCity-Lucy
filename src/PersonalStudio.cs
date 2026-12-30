using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using S=global::Style;

namespace NightCity.WelcomeDesk {
internal static class GreetingDraft {
    internal static bool Valid(string text){
        return !String.IsNullOrWhiteSpace(text)&&WelcomeText.Accepts(text);
    }
    internal static void SetTimed(S draft,bool enabled){
        draft.Personal.Timed=enabled;
        if(enabled){
            draft.Visible=true;
            if(draft.HasInk)draft.Personal.PairText=true;
        }else if(draft.Visible&&!draft.HasCaption){
            // An empty fixed greeting is valid while hidden. Keep a recorded
            // signature visible if it can still stand alone without text.
            draft.Visible=false;
        }
    }
    // Disabled fields must still pass SceneProfile.Validate on save or export.
    // Restore only incomplete edits, leaving every valid new greeting intact.
    internal static bool RestoreDisabled(SceneProfile profile,string[] previous){
        if(profile.Timed)return false;
        bool changed=false;
        for(int i=0;i<profile.Greetings.Length;i++){
            if(Valid(profile.Greetings[i]))continue;
            profile.Greetings[i]=Valid(previous[i])?previous[i]:new SceneProfile().Greetings[i];
            changed=true;
        }
        return changed;
    }
}
internal sealed partial class Studio {
    readonly SceneLibrary scenes=new SceneLibrary(ShareHost.Root);
    readonly SignaturePad pad=new SignaturePad();
    readonly string[] headings={"背景库","手写签名","问候与播放","主题分享","关于 DunGlow"};
    readonly string[] hints={
        "点击卡片选择预览背景。开启随机播放后，勾选至少两项，每次启动会避开上一项。",
        "用鼠标或触控笔书写。抬笔即可分段，回放时会保留你的书写节奏。",
        "按电脑本地时间切换问候语。你也可以只在每天第一次打开 Codex 时播放动画。",
        "把喜欢的搭配送给朋友，或把旧版本的设置带到这台电脑。",
        "为 Windows 上的 Codex 定制开屏。"
    };
    S draft;
    readonly string[] lastGreetings=new string[4];
    int page;
    bool busy,binding;
    readonly Dictionary<string,BitmapSource> thumbs=new Dictionary<string,BitmapSource>();
    CheckBox Box(string name){return Find<CheckBox>(name);}
    TextBlock Label(string name){return Find<TextBlock>(name);}
    Grid PanelAt(string name){return Find<Grid>(name);}
    void Note(string msg,bool error=false){
        var n=Label("Note");n.Text=msg;n.ToolTip=msg;n.Foreground=Ink(error?0xFFB99Fu:0xA9BBD2u);
    }
    static string Failure(Exception e){
        if(e is ValidationError||e is UnsafeLocation)return e.Message;
        if(e is InvalidDataException&&e.Message.Length<94&&e.Message.Length>1&&e.Message[0]>255)return e.Message;
        if(e is UnauthorizedAccessException)return "此位置不可写，请选择个人文件夹。";
        if(e is IOException)return "文件无法读写，请确认磁盘空间和文件状态。";
        return "内容不受支持或不完整。请选择有效的本地文件。";
    }
    void Branding(){
        using(var f=typeof(Studio).Assembly.GetManifestResourceStream("dunglow.png")){
            if(f==null)return;
            var image=BitmapFrame.Create(f,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            image.Freeze();Icon=image;
            Find<Image>("Brand").Source=Find<Image>("AboutLogo").Source=image;
        }
    }
    // No request is made when the panel opens. Only the explicit link
    // launches a browser. Dismissal stays in this portable installation.
    static string ReminderFile {get{return Path.Combine(ShareHost.Root,"Star.dismissed");}}
    void DismissStar(){
        Find<Border>("StarNotice").Visibility=Visibility.Collapsed;
        try{
            SceneLibrary.DirectoryCheck(ShareHost.Root);
            if(!File.Exists(ReminderFile))
                using(var file=new FileStream(ReminderFile,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.WriteByte(1);
        }catch(IOException){if(!File.Exists(ReminderFile))Say("本次已关闭提醒，目录不可写。");}
        catch(UnauthorizedAccessException){Say("本次已关闭提醒，目录不可写。");}
    }
#if TEST_HOST
    internal string BrowserTarget;
#endif
    void Visit(bool star){
        string target=star?ReleaseCheck.Repository:ReleaseCheck.Releases;
        try{
#if TEST_HOST
            BrowserTarget=target;
#else
            Process.Start(new ProcessStartInfo(target){UseShellExecute=true});
#endif
            if(star)DismissStar();
        }catch{
            string hint="请在浏览器打开 "+target;
            if(draft!=null)Note(hint,true);else Say(hint,true);
        }
    }
    void PersonalControls(){
        Branding();
        if(File.Exists(ReminderFile))Find<Border>("StarNotice").Visibility=Visibility.Collapsed;
        Btn("StarProject").Click+=delegate{Visit(true);};
        Btn("AboutStar").Click+=delegate{Visit(true);};
        Btn("DismissStar").Click+=delegate{DismissStar();};
        Label("Version").Text="v"+ReleaseCheck.Current+"     /     Windows  x64";
        Label("VersionMark").Text="DunGlow   "+ReleaseCheck.Current;
        Btn("Custom").Click+=delegate{OpenPersonal(0);};
        Btn("SignNow").Click+=delegate{OpenPersonal(1);};
        Btn("Preferences").Click+=delegate{OpenPersonal(2);};
        Btn("Sharing").Click+=delegate{OpenPersonal(3);};
        for(int i=0;i<headings.Length;i++){
            int k=i;Btn("Nav"+k).Click+=delegate{ShowPage(k);};
        }
        Btn("ApplyPage").Click+=delegate{ApplyDraft(false);};
        Btn("SavePage").Click+=delegate{ApplyDraft(true);};
        Btn("CancelPage").Click+=delegate{ClosePage();};
        Btn("Every").Click+=delegate{draft.Personal.Daily=false;PlaybackState();};
        Btn("Daily").Click+=delegate{draft.Personal.Daily=true;PlaybackState();};
        Box("Timed").Click+=delegate{
            GreetingDraft.SetTimed(draft,Box("Timed").IsChecked==true);
            if(GreetingDraft.RestoreDisabled(draft.Personal,lastGreetings)){
                binding=true;
                try{for(int i=0;i<4;i++)Find<TextBox>("Greeting"+i).Text=draft.Personal.Greetings[i];}
                finally{binding=false;}
                Note("已恢复未填写或无效的时段问候，其他修改已保留。");
            }
            PlaybackState();InkState();
        };
        for(int i=0;i<4;i++){
            int k=i;var edit=Find<TextBox>("Greeting"+k);
            edit.TextChanged+=delegate{
                if(binding||draft==null)return;
                draft.Personal.Greetings[k]=edit.Text;PlaybackState();
            };
            edit.LostKeyboardFocus+=delegate{
                if(!binding&&draft!=null&&GreetingDraft.Valid(edit.Text))lastGreetings[k]=edit.Text;
            };
        }
        PanelAt("Sheet").Children.Add(pad);
        pad.Started+=delegate{Label("WriteHint").Visibility=Visibility.Hidden;};
        pad.Changed+=delegate{
            if(draft==null||binding)return;
            draft.Personal.Signature=pad.Read();draft.Personal.UseInk=draft.Personal.Signature!=null;
            if(draft.Personal.UseInk){draft.Visible=true;draft.Mode="pen";}
            Box("ShareInk").IsChecked=false;InkState();Note("返回预览可查看开屏效果，保存后生效。");
        };
        pad.Full+=delegate{Note("已达到笔迹上限，可撤销一笔再继续。",true);};
        Btn("UndoInk").Click+=delegate{pad.Undo();};
        Btn("ClearInk").Click+=delegate{pad.Clear();};
        Btn("ReplayInk").Click+=delegate{pad.Replay();};
        Box("UseInk").Click+=delegate{
            draft.Personal.UseInk=Box("UseInk").IsChecked==true;
            if(draft.Personal.UseInk){draft.Visible=true;draft.Mode="pen";}
            InkState();PlaybackState();
        };
        Box("PairText").Click+=delegate{draft.Personal.PairText=Box("PairText").IsChecked==true;PlaybackState();};
        Btn("ImportScene").Click+=delegate{ChooseScene();};
        var zone=PanelAt("Page0");
        zone.PreviewDragOver+=delegate(object sender,DragEventArgs e){
            e.Effects=!busy&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        zone.Drop+=delegate(object sender,DragEventArgs e){
            e.Handled=true;if(busy||draft==null||!e.Data.GetDataPresent(DataFormats.FileDrop))return;
            var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(paths==null||paths.Length!=1){Note("请一次拖入一个背景。",true);return;}
            AddScene(paths[0]);
        };
        Box("Shuffle").Click+=delegate{draft.Personal.Shuffle=Box("Shuffle").IsChecked==true;Cards();};
        Btn("ExportTheme").Click+=delegate{Export();};
        Btn("ImportTheme").Click+=delegate{LoadTheme(false);};
        Btn("Migrate").Click+=delegate{LoadTheme(true);};
        ConnectUpdate();
        Btn("OpenReleases").Click+=delegate{Visit(false);};
    }
    void OpenPersonal(int target){
        if(working||busy||wide||draft!=null)return;
        Pause();rebuild.Stop();drawing=false;Unhook();
        draft=style.Copy();draft.PreviewPeriod=-1;
        PanelAt("Workspace").IsEnabled=Find<Border>("Foot").IsEnabled=false;
        Find<StackPanel>("TopActions").Visibility=Visibility.Collapsed;
        PanelAt("Personal").Visibility=Visibility.Visible;
        ReloadDraft();ShowPage(target);
    }
    void ReloadDraft(){
        binding=true;
        try{
            for(int i=0;i<4;i++){
                string text=draft.Personal.Greetings[i];
                lastGreetings[i]=GreetingDraft.Valid(text)?text:saved.Personal.Greetings[i];
                Find<TextBox>("Greeting"+i).Text=text;
            }
            pad.LoadInk(draft.Personal.Signature);Box("ShareInk").IsChecked=false;
            InkState();PlaybackState();
        }finally{binding=false;}
    }
    void ShowPage(int index){
        if(busy||draft==null)return;
        page=index;pad.StopReplay();
        for(int i=0;i<headings.Length;i++){
            bool on=i==page;
            Find<FrameworkElement>("Page"+i).Visibility=on?Visibility.Visible:Visibility.Collapsed;
            Selected(Btn("Nav"+i),on);
        }
        Label("PersonalTitle").Text=headings[page];Label("PersonalHint").Text=hints[page];
        Note(page==4?"检查更新不会下载或安装程序。":"返回预览可查看效果。取消会放弃本次个性化修改。");
        if(page==0)Cards();
        if(page==2)PlaybackState();
        if(page==3){
            Box("ShareInk").IsEnabled=draft.Personal.Signature!=null;
            Label("ShareSummary").Text="自定义背景  "+draft.Personal.Library.Count+"  个   ·   "+(draft.Personal.Signature==null?"未录制笔迹":"笔迹默认不分享");
        }
        if(IsActive)Btn("Nav"+page).Focus();
    }
    static void Selected(Button b,bool on){
        b.Background=on?Ink(0x253A53):Brushes.Transparent;b.BorderBrush=on?Ink(0x375474):Brushes.Transparent;
        b.Foreground=Ink(on?0xC5E6FFu:0xB0BED0u);
    }
    void ClosePage(){
        if(busy||draft==null)return;
        pad.StopReplay();draft=null;
        PanelAt("Personal").Visibility=Visibility.Collapsed;
        PanelAt("Workspace").IsEnabled=Find<Border>("Foot").IsEnabled=true;
        Find<StackPanel>("TopActions").Visibility=Visibility.Visible;
        if(IsActive)Btn(page==0?"Custom":page==1?"SignNow":page==2?"Preferences":"Sharing").Focus();
        if(Valid())Edit(false);
    }
    bool ReadyDraft(){
        try{
            draft.Personal.Validate();WelcomeStore.Validate(draft.Text);
            if(draft.Visible&&!draft.HasCaption)throw new ValidationError("请填写欢迎语、录制签名或关闭欢迎语。");
            if(draft.Scene=="custom"&&draft.Background==null)throw new ValidationError("请选择一个背景。");
            foreach(var a in draft.Personal.Library)if(!a.Available())throw new ValidationError("背景文件缺失，请从背景库移除后重新添加。");
            return true;
        }catch(Exception e){Note(Failure(e),true);return false;}
    }
    bool ApplyDraft(bool save){
        if(busy||draft==null||!ReadyDraft())return false;
        S next=draft;int priorPage=page;
        ClosePage();ShowModel(next);
        if(save)return Commit();
        if(priorPage==0&&bank!=null)Toggle();
        return true;
    }
    void PlaybackState(){
        var p=draft.Personal;bool timed=p.Timed;
        Box("Timed").IsChecked=timed;
        var grid=Find<UniformGrid>("Greetings");grid.Opacity=timed?1:.62;grid.IsEnabled=timed;
        bool valid=true;
        for(int i=0;i<4;i++){
            string value=p.Greetings[i];bool ok=GreetingDraft.Valid(value);
            if(!ok)valid=false;
            var b=Find<TextBox>("Greeting"+i);b.Foreground=Ink(ok?0xE5F1FFu:0xFFB295u);
            Label("Period"+i).Foreground=Ink(i==draft.Period?0xB8DEFFu:0xA9B9CFu);
        }
        Selected(Btn("Every"),!p.Daily);Selected(Btn("Daily"),p.Daily);
        var note=Label("GreetingInfo");note.Foreground=Ink(valid?0xACBFD6u:0xFFBAA0u);
        note.Text=!valid?"请为每个时段保留 1 至 40 个字符。":
            !timed&&!draft.Visible&&String.IsNullOrEmpty(draft.Text)?"固定文字为空，已隐藏欢迎语。可在主面板重新开启。":
            !timed?"关闭分时问候时使用主面板的固定文字。":
            draft.HasInk&&!p.PairText?"当前仅显示签名。如需显示问候语，请在手写签名中开启「同时显示欢迎语」。":
            "当前时段   ·   "+draft.Greeting;
        note.TextTrimming=TextTrimming.CharacterEllipsis;
    }
    void InkState(){
        var p=draft.Personal;bool has=p.Signature!=null;
        Box("UseInk").IsEnabled=Btn("UndoInk").IsEnabled=Btn("ReplayInk").IsEnabled=Btn("ClearInk").IsEnabled=has;
        Box("PairText").IsEnabled=has&&p.UseInk;
        if(!has)p.UseInk=p.PairText=false;
        Box("UseInk").IsChecked=p.UseInk;Box("PairText").IsChecked=p.PairText;
        Label("WriteHint").Visibility=has?Visibility.Hidden:Visibility.Visible;
        Label("InkCount").Text=has?String.Format("{0} 笔   ·   {1:0.00} 秒",p.Signature.Lines.Length,p.Signature.Duration*.001):"等待落笔";
    }
    BitmapSource Thumb(SceneAsset a){
        if(a==null)return null;
        BitmapSource result;
        if(thumbs.TryGetValue(a.Poster,out result))return result;
        try{
            result=PhotoReader.Read(a.StillPath,396);
            if(thumbs.Count>15)thumbs.Clear();
            thumbs[a.Poster]=result;return result;
        }catch{return null;}
    }
    void DescribeScene(){
        var a=style.Personal.Find(style.Personal.Active);
        Find<ImageBrush>("CustomThumb").ImageSource=Thumb(a);
        Label("CustomHint").Text=a==null?"添加素材":a.IsVideo?"视频 · 6.38 秒":"图片 · 6.38 秒";
        var current=style.Background;
        Label("Resolution").Text=current==null?"4K UHD":current.W+" × "+current.H;
        Label("FrameRate").Text=current==null?"60 FPS":current.IsVideo?"视频":"图片";
        Label("CaptionTitle").Text=style.HasInk&&!style.Personal.PairText?"手写签名":
            style.Personal.Timed?"欢迎语  ·  "+new[]{"早晨","午后","傍晚","深夜"}[style.Period]:"欢迎语";
    }
    void Cards(){
        var p=draft.Personal;var grid=Find<UniformGrid>("Library");
        grid.Children.Clear();
        Box("Shuffle").IsChecked=p.Shuffle;
        grid.Children.Add(Card("ink","线稿显色",Find<ImageBrush>("InkThumb").ImageSource,null));
        grid.Children.Add(Card("photo","冰蓝原画",Find<ImageBrush>("PhotoThumb").ImageSource,null));
        for(int i=0;i<p.Library.Count;i++){
            var a=p.Library[i];
            grid.Children.Add(Card(a.Key,(a.IsVideo?"视频 ":"图片 ")+(i+1).ToString("00"),Thumb(a),a));
        }
        bool room=p.Library.Count<SceneProfile.MaxScenes;
        Btn("ImportScene").IsEnabled=room;
        Label("LibraryCount").Text="已添加 "+p.Library.Count+" / "+SceneProfile.MaxScenes;
        if(room){
            var add=new Button{Style=(System.Windows.Style)root.Resources["B"],Margin=new Thickness(6,1,6,10),
                Background=Ink(0x161D28),BorderBrush=Ink(0x303D50),Foreground=Ink(0xB8D5F3)};
            var stack=new StackPanel();
            stack.Children.Add(new System.Windows.Shapes.Path{Stroke=Ink(0xAEDAFF),StrokeThickness=1.65,HorizontalAlignment=HorizontalAlignment.Center,
                Data=Geometry.Parse("M1 12 H23 M12 1 V23"),Margin=new Thickness(0,0,0,11)});
            stack.Children.Add(new TextBlock{Text="图片或视频",FontSize=13});
            add.Content=stack;add.Click+=delegate{ChooseScene();};grid.Children.Add(add);
        }
        PoolState();
    }
    void PoolState(){
        var p=draft.Personal;int n=p.Pool(false).Count;
        Label("PoolCount").Text=p.Shuffle?"选中 "+n+" 项":"按所选背景播放";
        Label("PoolCount").Foreground=Ink(p.Shuffle&&n<2?0xFFB99Fu:0x9DAEC3u);
        Note(p.Shuffle?(n<2?"请至少勾选两个背景。":"试播使用当前选中的背景，下次启动时从勾选项中随机挑选。"):
            "点击卡片选中背景，然后返回预览查看效果。",p.Shuffle&&n<2);
    }
    Grid Card(string key,string name,ImageSource picture,SceneAsset asset){
        var p=draft.Personal;bool current=asset==null?draft.Scene==key:draft.Background==asset;
        var card=new Grid{Margin=new Thickness(6,1,6,10)};
        var b=new Button{Style=(System.Windows.Style)root.Resources["B"],
            BorderBrush=Ink(current?0x8BCAFFu:0x304055u),Background=Ink(current?0x233850u:0x1B232Fu)};
        var body=new StackPanel{Width=158,Height=119};
        var photo=new Border{CornerRadius=new CornerRadius(6),Height=87,Margin=new Thickness(0,1,0,0)};
        if(picture!=null){
            photo.Background=new ImageBrush(picture){Stretch=Stretch.UniformToFill};
            RenderOptions.SetBitmapScalingMode(photo,BitmapScalingMode.HighQuality);
        }else{photo.Child=new TextBlock{Text="素材缺失",HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};}
        body.Children.Add(photo);
        body.Children.Add(new TextBlock{Text=name,Margin=new Thickness(2,6,0,0),Foreground=Ink(current?0xD0EAFFu:0xCDD8E8u),FontWeight=FontWeights.DemiBold,FontSize=13});
        b.Content=body;
        System.Windows.Automation.AutomationProperties.SetName(b,name);
        b.Click+=delegate{
            if(asset!=null)p.Active=asset.Key;
            draft.Scene=asset!=null?"custom":key;Cards();
        };
        card.Children.Add(b);
        if(asset!=null){
            b.ToolTip=asset.W+" × "+asset.H;
            var remove=new Button{Style=(System.Windows.Style)root.Resources["B"],Content="×",FontSize=17,Width=24,Height=24,
                ToolTip="从背景库移除",Background=Ink(0x131923),Opacity=.93,Foreground=Ink(0xEFEFFF),VerticalAlignment=VerticalAlignment.Top,
                HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,11,11,0)};
            remove.Click+=delegate{
                p.Remove(asset);if(draft.Scene=="custom"&&draft.Background==null)draft.Scene="ink";Cards();
            };
            card.Children.Add(remove);
        }
        if(p.Shuffle){
            var box=new CheckBox{Style=(System.Windows.Style)root.Resources["Pick"],Margin=new Thickness(0,0,10,8),IsChecked=!p.Excluded.Contains(key),Cursor=Cursors.Hand,
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,ToolTip="加入随机播放"};
            System.Windows.Automation.AutomationProperties.SetName(box,"随机播放 "+name);
            box.Click+=delegate{if(box.IsChecked==true)p.Excluded.Remove(key);else p.Excluded.Add(key);PoolState();};
            card.Children.Add(box);
        }else if(current){
            card.Children.Add(new TextBlock{Text="当前",Margin=new Thickness(0,0,12,10),FontSize=12,
                IsHitTestVisible=false,Foreground=Ink(0xAAD8FF),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom});
        }
        return card;
    }
    void Loading(bool on){
        busy=on;
        PanelAt("PersonalBody").IsEnabled=Find<StackPanel>("PersonalActions").IsEnabled=!on;
        Cursor=on?Cursors.AppStarting:null;
    }
    void ChooseScene(){
        if(draft==null||busy)return;
        var open=new OpenFileDialog{Title="选择本地背景",CheckFileExists=true,Filter="图片或视频|*.jpg;*.jpeg;*.png;*.mp4;*.m4v"};
        if(open.ShowDialog(this)==true)AddScene(open.FileName);
    }
    internal async void AddScene(string path){
        if(busy||draft==null)return;
        if(draft.Personal.Library.Count>=SceneProfile.MaxScenes){Note("背景库已满，请先移除一个自定义背景。",true);return;}
        Loading(true);Note("正在准备本地背景，视频将静音并截取前 4.1 秒…");
        try{
            var a=await Task.Run(()=>scenes.ImportFile(path));
            bool known=draft.Personal.Find(a.Key)!=null;
            draft.Personal.Add(a);draft.Scene="custom";Cards();
            Note(known?"该背景已在库中，已为你选中。":"已添加 "+a.W+" × "+a.H+" 背景。返回预览即可播放。");
        }catch(Exception e){Note(Failure(e),true);}
        finally{Loading(false);}
    }
    async void Export(){
        if(busy||!ReadyDraft())return;
        var dialog=new SaveFileDialog{Title="导出 DunGlow 主题",Filter="DunGlow 主题|*.dunglow",DefaultExt=".dunglow",FileName="DunGlow",AddExtension=true,OverwritePrompt=true};
        if(dialog.ShowDialog(this)!=true)return;
        string dest=dialog.FileName;S source=draft.Copy();bool share=Box("ShareInk").IsChecked==true;
        Loading(true);Note("正在打包主题…");
        try{
            await Task.Run(()=>ThemePack.Export(dest,source,share));
            Note(share&&source.Personal.Signature!=null?"已导出，文件包含手写笔迹。":"已导出主题，未包含手写笔迹。");
        }catch(Exception e){Note(Failure(e),true);}
        finally{Loading(false);Box("ShareInk").IsChecked=false;}
    }
    void LoadTheme(bool migrate){
        if(busy||draft==null)return;
        var open=new OpenFileDialog{Title=migrate?"选择旧版 Resources 里的 Welcome.style":"导入 DunGlow 主题",
            Filter=migrate?"旧版设置|Welcome.style":"DunGlow 主题|*.dunglow",CheckFileExists=true};
        if(open.ShowDialog(this)==true)LoadThemeFile(open.FileName,migrate);
    }
    internal async void LoadThemeFile(string path,bool migrate){
        if(busy||draft==null)return;
        bool quickMode=draft.Quick;Loading(true);Note("正在检查主题文件和素材…");
        try{
            var loaded=await Task.Run(()=>migrate?ThemePack.Transfer(path,scenes,quickMode):ThemePack.Import(path,scenes,quickMode));
            draft=loaded;ReloadDraft();Loading(false);ShowPage(0);
            Note("已载入设置。可返回预览或取消，保存后才会生效。");
        }catch(Exception e){Note(Failure(e),true);}
        finally{Loading(false);}
    }
}
}
