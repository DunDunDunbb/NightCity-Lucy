using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace NightCity.WelcomeDesk {
internal sealed partial class Studio {
    enum UpdateStep { Check, Download, Install }
    readonly List<UIElement> updateDisabled=new List<UIElement>();
    Button updateOpener;
    CancellationTokenSource updateRequest;
    UpdateInfo offer;
    UpdateInstaller prepared;
    UpdateStep step;
    bool installing;
    bool UpdateVisible {get{return PanelAt("UpdatePanel").Visibility==Visibility.Visible;}}
    void ConnectUpdate(){
        Btn("CheckUpdate").Click+=OpenUpdate;
        Btn("UpdateNow").Click+=OpenUpdate;
        Btn("UpdateSource").Click+=delegate{Visit(false);};
        Btn("UpdateCancel").Click+=delegate{DismissUpdate();};
        Btn("UpdateAction").Click+=delegate{
            if(updateRequest!=null||installing||!UpdateVisible)return;
            if(step==UpdateStep.Check)FindRelease();
            else if(step==UpdateStep.Download)GetPackage();
            else InstallPackage();
        };
    }
    void OpenUpdate(object sender,RoutedEventArgs args){
        if(disposed||busy||working||wide||Trial!=null||UpdateVisible)return;
#if WALLPAPER
        if(wallSaving)return;
#endif
        Pause();
        updateOpener=(Button)sender;
        var panel=PanelAt("UpdatePanel");
        foreach(UIElement item in root.Children)if(item!=panel&&item.IsEnabled){
            updateDisabled.Add(item);item.IsEnabled=false;
        }
        panel.Visibility=Visibility.Visible;
        Btn("UpdateCancel").Focus();
        FindRelease();
    }
    void ReleaseUpdate(){
        if(updateRequest!=null)updateRequest.Cancel();
        if(prepared!=null){prepared.Dispose();prepared=null;}
        offer=null;
    }
    void DismissUpdate(){
        if(installing)return;
        if(updateRequest!=null){
            Btn("UpdateCancel").IsEnabled=false;
            Label("UpdateHint").Text="正在取消…";
            updateRequest.Cancel();return;
        }
        ReleaseUpdate();
        PanelAt("UpdatePanel").Visibility=Visibility.Collapsed;
        foreach(var item in updateDisabled)item.IsEnabled=true;
        updateDisabled.Clear();
        if(IsActive&&updateOpener!=null)updateOpener.Focus();
    }
    void UpdateView(string title,string details,string hint,string action,bool error=false){
        Label("UpdateTitle").Text=title;
        Label("UpdateDetails").Text=details;
        Label("UpdateHint").Text=hint;
        Label("UpdateHint").Foreground=Ink(error?0xFFB99Fu:0xA8BBD2u);
        Label("UpdateVersion").Text="DunGlow  v"+ReleaseCheck.Current+
            (offer!=null&&offer.Version>ReleaseCheck.Current?"    →    v"+offer.Version:"    ·    Windows x64");
        PanelAt("UpdateMeter").Visibility=Visibility.Collapsed;
        Btn("UpdateAction").Content=action;
        Btn("UpdateAction").Visibility=action==null?Visibility.Collapsed:Visibility.Visible;
        Btn("UpdateSource").IsEnabled=!installing;
        Btn("UpdateCancel").IsEnabled=!installing;
        Btn("UpdateCancel").Content=updateRequest==null?"关闭":"取消";
    }
    void UpdateFailure(Exception e){
        string hint=e is InvalidDataException&&e.Message.Length>1&&
            (e.Message[0]>255||e.Message.StartsWith("GitHub ",StringComparison.Ordinal))?e.Message:
            e is InvalidDataException?"更新数据不完整或格式不受支持，请重新检查。":
            e is UnauthorizedAccessException?"目录不可写，请先将完整文件夹解压到本机的个人目录。":
            e is UnsafeLocation?"请在本机普通目录更新，不能使用链接文件夹。":
            e is IOException?"请检查磁盘空间，并关闭占用安装文件的其他程序。":
            e is TimeoutException?"连接 GitHub 超时，请稍后重试。":
            step==UpdateStep.Install?"请关闭其他 DunGlow 窗口后重试，或在发行页下载完整包。":
            "请检查网络或稍后重试，也可以打开 GitHub 发行页。";
        string title=step==UpdateStep.Install?"未能完成安装":step==UpdateStep.Download?"下载或校验失败":"暂时无法检查更新";
        Label("UpdateState").Text=title;
        UpdateView(title,hint,"你的设置和个人素材仍保留在本机。","重新检查",true);
        step=UpdateStep.Check;
    }
    internal void PresentUpdate(UpdateInfo info){
        offer=info;
        var current=ReleaseCheck.Current;
        bool newer=info.Version>current;
        string summary=ReleaseCheck.Describe(info.Version,current);
        Label("UpdateState").Text=summary;
        step=UpdateStep.Download;
        if(!newer){
            UpdateView(info.Version==current?"已是最新正式版":"当前版本领先于公开版",
                info.Version==current?"DunGlow 已更新至 v"+current+"，目前无需安装更新。":
                    "GitHub 最新正式版为 v"+info.Version+"，将保留你当前的版本。",
                "仅在你点击检查时连接 GitHub，不会自动下载。",null);
            return;
        }
        string notes=String.IsNullOrEmpty(info.Notes)?"可在 GitHub 发行页查看本次更新内容。":info.Notes;
        if(!info.Available){
            UpdateView("发现新版本",notes,"暂时没有可验证的 Windows 包，请稍后再试。",null,true);return;
        }
        string blocked=UpdateBlock();
        if(blocked!=null){UpdateView("发现新版本",notes,blocked,null,true);return;}
        UpdateView("发现新版本",notes,"下载后将核对 SHA-256 和版本，确认后才会安装。",
            "下载  "+Megabytes(info.Size));
    }
    string UpdateBlock(){
        if(dirty||(draft!=null&&!draft.Same(style)))return "请先保存或取消未完成的修改，再安装更新。";
#if WALLPAPER
        if(wallChanged)return "请先保存应用背景设置，再安装更新。";
        if(wallSession.Running)return "本次带背景启动仍在运行。请先保存工作并完全退出 Codex，再更新 DunGlow。";
#endif
        return null;
    }
    static string Megabytes(long n){return (n/1048576.0).ToString("0.0")+" MB";}
    void FindRelease(){
        offer=null;
        step=UpdateStep.Check;
#if TEST_HOST
        PresentUpdate(new UpdateInfo(ReleaseCheck.Current,"","",0));
#else
        CheckOnline();
#endif
    }
#if !TEST_HOST
    async void CheckOnline(){
        using(var source=updateRequest=new CancellationTokenSource()){
            UpdateView("正在检查更新","正在读取 DunGlow 的最新正式版信息。","来源  ·  GitHub  /  DunDunDunbb  /  NightCity-Lucy",null);
            UpdateInfo info=null;
            Exception failure=null;
            try{info=await Task.Run(()=>ReleaseCheck.Query(source.Token));}
            catch(Exception e){failure=e;}
            updateRequest=null;
            if(disposed)return;
            if(source.IsCancellationRequested){DismissUpdate();return;}
            if(failure!=null)UpdateFailure(failure);else PresentUpdate(info);
        }
    }
#endif
    async void GetPackage(){
        if(offer==null||!offer.Available||offer.Version<=ReleaseCheck.Current)return;
        if(UpdateBlock()!=null){PresentUpdate(offer);return;}
        using(var source=updateRequest=new CancellationTokenSource()){
            UpdateView("正在下载更新","从 GitHub 下载 "+Megabytes(offer.Size)+" 的正式版安装包。","正在连接…",null);
            PanelAt("UpdateMeter").Visibility=Visibility.Visible;
            Find<Border>("UpdateBar").Width=0;
            Btn("UpdateCancel").Focus();
            UpdateInfo info=offer;
            IProgress<long> report=new Progress<long>(delegate(long bytes){
                if(updateRequest!=source||source.IsCancellationRequested||disposed)return;
                double ratio=(double)bytes/info.Size;
                Find<Border>("UpdateBar").Width=PanelAt("UpdateMeter").ActualWidth*ratio;
                Label("UpdateHint").Text=bytes==info.Size?"下载完成，正在检查文件清单和版本…":
                    Megabytes(bytes)+"  /  "+Megabytes(info.Size)+"     "+(ratio<.01?"<1%":(int)(ratio*100)+"%");
            });
            Exception failure=null;
            try{prepared=await Task.Run(()=>UpdateInstaller.Download(info,report.Report,source.Token));}
            catch(Exception e){failure=e;}
            updateRequest=null;
            if(disposed){ReleaseUpdate();return;}
            if(source.IsCancellationRequested){DismissUpdate();return;}
            if(failure!=null){UpdateFailure(failure);return;}
            step=UpdateStep.Install;
            UpdateView("更新已就绪","SHA-256、安装包清单和程序版本均已核对。安装会重启 DunGlow，保留你的设置、签名和个人素材。",
                "不会修改或启动 Codex。关闭此窗口将清除本次下载。","安装并重启");
        }
    }
    async void InstallPackage(){
        if(prepared==null||offer==null||offer.Version<=ReleaseCheck.Current)return;
        string blocked=UpdateBlock();
        if(blocked!=null){UpdateView("暂时无法安装",blocked,"请关闭此窗口，处理后重新检查。",null,true);return;}
        installing=true;
        UpdateView("正在安装","正在更新程序文件并检查新版。","请保持此窗口打开，完成后将自动重启 DunGlow。",null);
        Exception failure=null;
        using(var package=prepared){
            prepared=null;
            try{await Task.Run(()=>package.Install());}
            catch(Exception e){failure=e;}
        }
        installing=false;
        if(failure!=null){UpdateFailure(failure);return;}
        DismissUpdate();
        Close();
    }
}
}
