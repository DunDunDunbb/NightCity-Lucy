// Explicit launch path. The optional tray listener never activates Codex itself.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Reflection;
[assembly:AssemblyTitle("DunGlow")]
[assembly:AssemblyProduct("DunGlow by DunDunDun")]
[assembly:AssemblyCompany("DunDunDun")]
[assembly:AssemblyCopyright("© 2026 DunDunDun")]
#if WALLPAPER
[assembly:AssemblyDescription("DunGlow · Codex 启动动画与应用背景")]
[assembly:AssemblyVersion("1.4.2.0")]
[assembly:AssemblyFileVersion("1.4.2.0")]
#else
[assembly:AssemblyDescription("DunGlow · Codex 开屏个性化")]
[assembly:AssemblyVersion("1.3.0.0")]
[assembly:AssemblyFileVersion("1.3.0.0")]
#endif

namespace NightCity.WelcomeDesk {
internal static class ShareHost {
    internal const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    internal const string App=Family+"!App";
    internal const string PlayerHash=FileStamps.Player;
    internal const string StreamHash=FileStamps.Movie;
    internal const string RoundHash="37C49BBB3BD53AE55F04452D29F83FB92A7BE8998D563BC990C4D7DDB991CCB0";
    internal const string TechHash="3183B7EB0B4241476360E2CD8E527868616CC16D3CE332C4376505989B772B44";
    internal static readonly string Base=AppDomain.CurrentDomain.BaseDirectory;
    internal static readonly string Root=Path.Combine(Base,"Resources");
    internal static readonly string Player=Path.Combine(Root,"Glide-Welcome.exe");
    internal static readonly string Stream=Path.Combine(Root,"Ink-Stream.mp4");
    internal static readonly string Sheet=Path.Combine(Root,"Studio.frames");
    internal static readonly string Round=Path.Combine(Root,@"Fonts\round\Face.ttf");
    internal static readonly string Tech=Path.Combine(Root,@"Fonts\tech\Face.ttf");

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagesByPackageFamily(string family,ref uint count,IntPtr names, ref uint size,IntPtr buffer);
    [ComImport,Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface LaunchManager {
        [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId,[MarshalAs(UnmanagedType.LPWStr)] string args,uint options,out uint process);
    }
    internal static bool Installed(string family){
        try{
            uint count=0,size=0;
            int ret=GetPackagesByPackageFamily(family,ref count,IntPtr.Zero,ref size,IntPtr.Zero);
            return (ret==122||ret==0)&&count>0&&size>0;
        }catch{return false;}
    }
    static object Manager(){
        var t=Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"),true);
        return Activator.CreateInstance(t);
    }
    internal static bool HasManager(){
        object client=null;
        try{client=Manager();return client is LaunchManager;}catch{return false;}
        finally{if(client!=null)Marshal.FinalReleaseComObject(client);}
    }
    internal static bool Normal(string name){
        try{
            var f=new FileInfo(name);
            return f.Exists && f.Length>0 &&
                  (f.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0;
        }catch{return false;}
    }
    static bool Authentic(string name,string expected){
        if(!Normal(name))return false;
        try{
            using(var input=File.OpenRead(name))
            using(var sha=SHA256.Create()){
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")==expected;
            }
        }catch{return false;}
    }
    internal static bool Complete {
        get{return CanSet();}
    }
    internal static bool Intact(){
        return Complete&&Authentic(Player,PlayerHash)&&Authentic(Stream,StreamHash)&&
                         (!File.Exists(Tech)||Authentic(Tech,TechHash))&&(!File.Exists(Round)||Authentic(Round,RoundHash));
    }
    internal static bool CanShow(){return Authentic(Sheet,FileStamps.Atlas);}
    internal static bool CanSet(){return Normal(Player)&&Normal(Stream)&&Directory.Exists(Root);}
    internal static string Hint(bool complete,bool installed){
        if(!complete)return "请完整解压，保留 DunGlow.exe 旁的 Resources 文件夹。";
        if(!installed)return "未检测到支持的 Codex 桌面版。仍可观看 4K 样片。";
        return "打开 Codex 时会保存设置。空白新对话支持图标对齐。";
    }
    internal static string Result(int n){
        switch(n){
            case 0:return "播放完成。";
            case 2:return "没有找到前台 Codex 窗口。请先打开桌面版再试。";
            case 3:return "前台窗口已切换，开屏已结束。";
            case 4:return "动画资源不完整。请重新完整解压。";
            case 5:return "Codex 窗口未就绪，开屏已退出。可以直接使用 Codex。";
            case 8:return "开屏已结束，未能确认输入框状态。";
            case 17:return "未能加载字形，请换一种字体再试。";
            case 11:return "另一段开屏正在播放，请等它结束。";
            default:return "此电脑未能播放开屏。可直接观看旁边的 4K 样片。";
        }
    }
#if WALLPAPER
    internal static bool LegacyEditor(string path){
        var previous=Path.GetFullPath(Path.Combine(Base,@"..\DunGlow-1.4-Preview\DunGlow.exe"));
        if(!String.Equals(path,previous,StringComparison.OrdinalIgnoreCase))return false;
        SceneLibrary.DirectoryCheck(Path.GetDirectoryName(path));
        return Authentic(path,"96349A2900202DEFE8A66F840009308611900375ECC10C6CFFAFFC66B1ECE47D");
    }
    internal static string PreviewPage(){
        string page=Path.Combine(Base,@"预览\应用背景.html");
        SceneLibrary.DirectoryCheck(Path.GetDirectoryName(page));
        if(!Authentic(page,WallStamp.Demo))throw new InvalidDataException("未找到此版本的本地交互预览。");
        return page;
    }
    internal static string WallpaperProgram(){
        return DunGlow.Wallpaper.WallProgram.Registered();
    }
    // Separate, consent-gated path. The normal startup/watcher never calls it.
    internal static int ActivateWallpaper(int port,string profile,out string target){
#if TEST_HOST
        throw new InvalidOperationException("Live activation is forbidden in tests.");
#else
        if(port<1024||port>65535||!Installed(Family)||String.IsNullOrEmpty(profile)||
           profile!=DunGlow.Wallpaper.WallSession.Profile||profile.IndexOf('"')>=0)throw new InvalidOperationException();
        string args=DunGlow.Wallpaper.WallOrigin.Arguments(port,profile);
        target=WallpaperProgram();
        if(target==null)throw new InvalidDataException("未确认 Microsoft Store 主程序。");
        try{
            using(var process=Process.Start(new ProcessStartInfo(target,args){
                    UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(target)})){
                if(process==null)throw new IOException();
                return process.Id;
            }
        }catch(System.ComponentModel.Win32Exception e){
            // The Store may allow launching only via the package manager.
            if(e.NativeErrorCode!=5||DunGlow.Wallpaper.WallOrigin.Running())throw;
        }
        object client=Manager();
        try{
            uint pid;
            int hr=((LaunchManager)client).ActivateApplication(App,args,2,out pid);
            if(hr<0)Marshal.ThrowExceptionForHR(hr);
            if(pid==0||pid>int.MaxValue)throw new IOException();
            return (int)pid;
        }finally {Marshal.FinalReleaseComObject(client);}
#endif
    }
#endif
    internal static Process LaunchByClick(){
#if TEST_HOST
        throw new InvalidOperationException("No external activation in tests.");
#else
        if(!Intact())throw new InvalidDataException();
        if(!Installed(Family))throw new InvalidOperationException();
        object client=Manager();
        try{
            uint process;
            int hr=((LaunchManager)client).ActivateApplication(App,null,2,out process);
            if(hr<0)Marshal.ThrowExceptionForHR(hr);
        }finally{Marshal.FinalReleaseComObject(client);}
        return Process.Start(new ProcessStartInfo(Player){UseShellExecute=false,WorkingDirectory=Root});
#endif
    }
}
}
