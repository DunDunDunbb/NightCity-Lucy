using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading.Tasks;
using DunGlow.Wallpaper;

namespace NightCity.WelcomeDesk {
internal sealed partial class Studio {
    const string HomeHint="可拖入本地 PNG、JPG 或 GIF。保存设置不会启动 Codex。";
    const string DisconnectHint="本次连接已断开，请完全退出 Codex 后重新带背景启动。";
    const string IntroHint="未确认开屏结束，请完全退出 Codex 后重新带背景启动。";
    internal static string SessionProblem(bool live,bool introUnconfirmed,bool lost){
        if(!live)return null;
        return introUnconfirmed?IntroHint:lost?DisconnectHint:null;
    }
    string CurrentProblem(){
        return SessionProblem(wallSession.Running,wallSession.IntroUnconfirmed,wallSession.Lost);
    }
    void WallActions(){
        if(wall==null)return;
        WallLauncherLabel();
        bool live=wallSession.Running;
        bool recover=!live&&recoverable!=null;
        bool blocked=otherWindow&&!live&&!recover&&wp.Enabled&&wp.Opacity>0;
        var problem=CurrentProblem();
        WToggle("WithIntro").IsEnabled=!live&&!recover&&!detectingSession;
        WToggle("WithIntro").Visibility=(recover||live)?Visibility.Collapsed:Visibility.Visible;
        WButton("StartWall").IsEnabled=installed&&wp.Enabled&&wp.Opacity>0&&art!=null&&!wallSaving&&problem==null&&!detectingSession;
        WButton("StartWall").Content=detectingSession?"正在检查窗口…":live?"应用到本次":recover?"恢复当前背景":"带背景启动";
        WButton("RestoreWall").IsEnabled=wallSession.Connected&&wallSession.Applied&&!wallSaving;
        WButton("RestoreWall").ToolTip=live?"卸下本次背景，调试端口随 Codex 完全退出而关闭":"仅可操作本窗口启动的壁纸会话";
        WButton("SaveWall").IsEnabled=!wallSaving;
        WText("WallHint").Text=problem??(!wp.Enabled?"开启右上方开关预览壁纸。普通开屏仍可独立使用。":
            wp.Opacity==0?"壁纸强度为零，请调高后再启动。":live?WallSession.Caution:
            blocked?"Codex 已在运行。请保存工作并完全退出，再点「带背景启动」。":
            recover?"已找到 1.4 启动的 Codex。点「恢复当前背景」即可沿用这个窗口。":HomeHint);
        if(blocked||problem!=null)WText("WallHint").Foreground=Ink(0xFFBF93);
        else WText("WallHint").ClearValue(TextBlock.ForegroundProperty);
        WText("WallFootnote").Text=live?"当前会话使用本机调试端口。完全退出 Codex 后关闭。":
            recover?"请保持 1.4 设置窗口打开，不会重播开屏。":
            blocked?"普通启动不会加载壁纸。仅保存设置不会改变当前窗口。":
            (installed?"带背景启动需要单独确认本机调试权限。":"当前用户未安装受支持的 Codex，仍可预览和保存。");
    }
    void SetWallBusy(bool value){
        wallSaving=value;
        tabFilm.IsEnabled=tabWall.IsEnabled=!value;
        wall.IsEnabled=!value;
        WallActions();
    }
    bool SaveWallpaper(){
        FileStream source;
        bool saved=SaveAndPinWallpaper(out source);
        if(source!=null)source.Dispose();
        return saved;
    }
    // Hold the verified file through the commit and any following CSS load.
    // A new file at the same path must be selected and previewed again.
    bool SaveAndPinWallpaper(out FileStream source){
        source=null;
        if(wallSaving)return false;
        FileStream held=null;
        try{
            if(wp.Enabled&&(art==null||wp.Image!=artPath))throw new InvalidDataException();
            if(wp.Enabled&&!String.IsNullOrEmpty(wp.Image)){
                held=WallProfile.OpenImage(wp.Image);
                if(artVersion==null||!artVersion.Matches(held)){
                    WallNotice("原壁纸已改变，请重新选择图片，确认预览后再保存。",true);return false;
                }
            }
            var p=wp.Copy();p.Normalize();
            bool missing=!p.Enabled&&p.Image!=wp.Image;
            if(!SameProfile(p,wp)&&!missing)throw new InvalidDataException();
            if(!p.SaveIfCurrent(ShareHost.Root,wallRevision)){
                WallNotice("背景设置已被其他窗口更改，请重新打开 DunGlow 后再保存。",true);return false;
            }
            bool invalid;byte[] savedRevision;
            if(!SameProfile(WallProfile.Load(ShareHost.Root,out invalid,out savedRevision),p)||invalid)throw new IOException();
            wallRevision=savedRevision;
            if(missing){wp=p.Copy();LoadWall();}
            wallSaved=p.Copy();wallChanged=false;profileInvalid=false;WallActions();
            WallNotice(CurrentProblem()!=null?"已保存。当前会话需要重新启动。":
                      p.Enabled&&p.Opacity==0?"已保存。请调高壁纸强度后再应用。":
                      wallSession.Running?(p.Enabled?"已保存。点「应用到本次」更新当前窗口。":
                      wallSession.Applied?"已保存。点「移除当前背景」即可撤下壁纸。":"已保存。应用背景已关闭。"):
                      !p.Enabled?"已保存。普通启动只播放开屏动画。":
                      recoverable!=null?"已保存。点「恢复当前背景」应用到 1.4 打开的窗口。":
                      "已保存。用「带背景启动」打开 Codex 时生效。");
            source=held;held=null;
            return true;
        }catch(InvalidDataException){WallNotice("图片已不可用，请重新选择后保存。",true);}
        catch(Exception){WallNotice("未能保存，请检查文件夹是否可写，或图片是否仍在原处。",true);}
        finally{if(held!=null)held.Dispose();}
        return false;
    }
    bool WallKey(KeyEventArgs e){
        if(!wallPage)return false;
        if(wallSaving){e.Handled=true;return true;}
        if(e.Key==Key.Escape){ShowWallpaper(false);e.Handled=true;}
        if(e.Key==Key.S&&Keyboard.Modifiers==ModifierKeys.Control){SaveWallpaper();e.Handled=true;}
        return true;
    }
    bool LaunchFromWall(){
        if(wallSession.Running||profileInvalid){
            ShowWallpaper(true);
            string problem=CurrentProblem();
            if(wallPage)WallNotice(problem??(profileInvalid?"请重新选择壁纸或恢复默认，再保存设置。":
                "本次 Codex 仍在运行。可在这里更换或移除壁纸。完全退出后才能重新启动。"),profileInvalid||problem!=null);
            return true;
        }
        if(wallSaved==null||(!wallSaved.Enabled&&!wp.Enabled&&!wallChanged))return false;
        if(working||busy||wide||draft!=null)return true;
        // Only a click on the launch button may continue after the first
        // asynchronous restore. Opening the tab alone never arms a launch.
        bool waitForGif=wall==null&&wp.Enabled&&WallClip.IsGif(wp.Image);
        ShowWallpaper(true);
        if(!wp.Enabled){WallNotice("请保存关闭背景的修改，再返回启动动画页。");return true;}
        if(waitForGif&&wallPage){launchAfterRestore=true;return true;}
        StartDecorated();
        return true;
    }
    bool Consent(bool recover,bool playIntro){
#if TEST_HOST
        return false;
#else
        if(recover){
            return MessageBox.Show(this,"要把壁纸应用到 1.4 刚才启动的 Codex 窗口吗？\n\n"+
              "请保持 1.4 设置窗口打开，便于之后移除背景。此次只写入背景样式，不重启、不读取对话文字。\n\n"+
              "该窗口已开启本机调试端口。同机程序可能读取或操作会话。移除背景不会关闭端口，使用后请完全退出 Codex。"+
              "\n\n是否继续？","DunGlow 1.4.2  ·  恢复当前背景",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        string note="这次使用应用背景吗？\n\n"+
            "DunGlow 会请求商店版 Codex 使用独立的本机配置目录，可能需要重新登录。壁纸本身不采集屏幕或读取对话文字。\n\n"+
            (playIntro?"为对齐图标，开屏播放器会在本机内存中短暂分析前台 Codex 窗口画面，不保存或上传画面。\n\n":"")+
            "本次需要开启 127.0.0.1 调试端口。它没有身份验证，同机其他进程可能通过它读取或操作会话。仅在可信电脑使用。\n\n"+
            "关闭 DunGlow 或移除背景都不会关闭这个端口。用完请完全退出 Codex，再从原入口正常打开。仅本次授权，是否继续？";
        return MessageBox.Show(this,note,"DunGlow  ·  带背景启动",MessageBoxButton.YesNo,
                     MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
#endif
    }
    async void StartDecorated(){
        if(!wallPage||wallSaving||!wp.Enabled||!WButton("StartWall").IsEnabled)return;
        bool fresh=!wallSession.Running;
        var previous=fresh?recoverable:null;
        bool play=fresh&&previous==null&&WToggle("WithIntro").IsChecked==true;
        if(fresh){
            if(previous==null&&WallOrigin.Running()){
                otherWindow=true;
                WallNotice(WallSession.AlreadyOpen,true);
                FindExistingSession();return;
            }
            if(otherWindow)ShowSessionState(null,false);
            if(!Consent(previous!=null,play))return;
        }
        FileStream source;
        if(!SaveAndPinWallpaper(out source))return;
        try{
            if(play&&dirty&&!Commit()){
                WallNotice("开屏设置未保存，请先返回启动动画页检查提示。",true);return;
            }
            var p=wp.Copy();
            WallClip prepared=clip;
            SetWallBusy(true);
            if(fresh){
                if(previous!=null){
                    WallNotice("正在核对 1.4 已打开的窗口…");
                    await Task.Run(delegate{wallSession.RecoverAfterConsent(previous);});
                    recoverable=null;
                }else{
                    WallNotice("正在准备本次开屏与背景…");
                    wallSession.LaunchAfterConsent(play);
                }
                wallKnown=true;wallTimer.Start();
            }
            WallNotice("正在确认本次窗口并加载背景…");
            await Task.Run(delegate{return wallSession.Apply(p,prepared);});
            if(disposed)return;
            if(fresh&&wallSession.IntroFailed){
                WallNotice("背景样式已写入，开屏未完整播放。可在启动动画页单独试播。",true);
                return;
            }
            WallNotice("背景样式已写入并回读。请切回 Codex 查看，或在这里移除。");
            if(fresh&&previous==null)WindowState=WindowState.Minimized;
        }catch(Exception){
            if(!disposed){
                wallKnown=wallSession.Running;
                if(wallKnown)wallTimer.Start();else wallSession.ReleaseEnded();
                string step=wallSession.LastStep??"连接";
                WallNotice(CurrentProblem()??(wallSession.Applied&&wallSession.Connected?"未确认更改，可尝试「移除当前背景」或完全退出 Codex。":
                    wallKnown?"「"+step+"」未完成。可点「应用到本次」重试。":
                    previous!=null?"原窗口身份已变化或已被管理。请检查 1.4 窗口是否仍在。":
                    "未能启动。请检查 Codex 是否已退出及资源是否齐全。"),true);
            }
        }finally{
            if(source!=null)source.Dispose();
            if(!disposed)SetWallBusy(false);
        }
    }
    async void RestoreWallpaper(){
        if(wallSaving)return;
        if(!wallSession.Connected||!wallSession.Applied){
            if(wallSession.Lost)WallNotice(DisconnectHint,true);
            else if(!wallSession.Running)WallNotice("本次会话已结束。");
            WallActions();return;
        }
        SetWallBusy(true);
        try{
            await Task.Run(delegate{return wallSession.Restore();});
            WallNotice("已移除本次背景。完全退出 Codex 后调试端口才会关闭。");
        }catch{WallNotice("未能确认移除。请完全退出 Codex，再从原入口打开。",true);}
        finally{if(!disposed)SetWallBusy(false);}
    }
    bool ConfirmWallpaperClose(){
        if(wallSaving){WallNotice("正在处理，请稍后关闭。");return false;}
        if(wall!=null&&wallChanged){
            var choice=MessageBox.Show(this,"要保存应用背景的修改吗？","DunGlow",MessageBoxButton.YesNoCancel,MessageBoxImage.Question);
            if(choice==MessageBoxResult.Cancel||choice==MessageBoxResult.Yes&&!SaveWallpaper())return false;
        }
        if(wallSession.Running&&MessageBox.Show(this,"关闭设置后，当前样式可能继续显示，且无法从这里直接撤销。\n"+
              "本机调试端口仍会开放。请完全退出 Codex，随后从原入口正常打开。\n\n仍然关闭设置吗？",
              "DunGlow",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return false;
        return true;
    }
    void CloseWallpaper(){
        SystemParameters.StaticPropertyChanged-=SystemAnimationChanged;
        loading++;wallTimer.Stop();wallSession.Dispose();
        if(wall!=null)ClearWallArt();
    }
}
}
