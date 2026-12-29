// Current-user Startup folder only. A distinct name, target, working directory
// and description identify our link. Never replace a foreign shortcut.
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NightCity.WelcomeDesk {
internal sealed class WatchProblem:IOException {
    internal WatchProblem(string message):base(message){}
}

internal sealed class LoginEntry {
    internal const string Name="DunGlow.lnk";
    const string Description="DunGlow | Codex 开屏监听";
    const string OldName="NightCity Lucy.lnk",OldDescription="NightCity Lucy | Codex 开屏监听";
    readonly string program,folder;
    internal readonly string Link;
    internal LoginEntry(string startup,string launcher){
        if(string.IsNullOrEmpty(startup)||!Path.IsPathRooted(startup))throw new WatchProblem("无法定位登录启动目录。");
        folder=Path.GetFullPath(startup);program=Path.GetFullPath(launcher);
        Link=Path.Combine(folder,Name);
    }
    static void Release(object v){
        if(v!=null&&Marshal.IsComObject(v))Marshal.FinalReleaseComObject(v);
    }
    static string Read(object link,string key){
        return Convert.ToString(link.GetType().InvokeMember(key,BindingFlags.GetProperty,null,link,null));
    }
    static void Set(object link,string key,string value){
        link.GetType().InvokeMember(key,BindingFlags.SetProperty,null,link,new object[]{value});
    }
    static bool WithLink(string path,Func<object,bool> action){
        object shell=null,link=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
            return action(link);
        }finally{Release(link);Release(shell);}
    }
    static bool WatchLink(object link,string target,string description){
        return string.Equals(Read(link,"WorkingDirectory"),Path.GetDirectoryName(target),StringComparison.OrdinalIgnoreCase)&&
            Read(link,"Arguments")=="--watch"&&Read(link,"Description")==description;
    }
    bool Shortcut(string path,bool write){
        return WithLink(path,delegate(object link){
            if(!write)return string.Equals(Read(link,"TargetPath"),program,StringComparison.OrdinalIgnoreCase)&&
                WatchLink(link,program,Description);
            Set(link,"TargetPath",program);
            Set(link,"WorkingDirectory",Path.GetDirectoryName(program));
            Set(link,"Arguments","--watch");
            Set(link,"Description",Description);
            link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
            return true;
        });
    }
    // The old and new launchers share a mutex but have different Startup
    // names. A surviving 1.2 shortcut could win the next sign-in race.
    // Inspect only its metadata. Never run, rewrite or remove its target.
    internal void CheckMigration(){
        bool old;
        try{
            var info=new FileInfo(Path.Combine(folder,OldName));
            if(!info.Exists||info.Length>65536||(info.Attributes&FileAttributes.ReparsePoint)!=0)return;
            old=WithLink(info.FullName,delegate(object link){
                string target=Read(link,"TargetPath");
                return Path.IsPathRooted(target)&&
                    string.Equals(Path.GetFileName(target),"NightCity.exe",StringComparison.OrdinalIgnoreCase)&&
                    WatchLink(link,target,OldDescription);
            });
        }catch{return;} // An unreadable or unrelated file does not establish ownership.
        if(old)throw new WatchProblem("请先在旧版托盘选择「停用监听并移除自启」。旧版已删除时，请检查启动文件夹中的 NightCity Lucy.lnk。");
    }
    // 0 absent, 1 ours, -1 a different entry or a location we cannot verify.
    internal int State(){
        try{
            var info=new FileInfo(Link);
            if(!info.Exists)return Directory.Exists(Link)?-1:0;
            if((info.Attributes&FileAttributes.ReparsePoint)!=0||info.Length>65536)return -1;
            return Shortcut(Link,false)?1:-1;
        }catch{return -1;}
    }
    internal bool Disabled(){
        try{
            using(var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder",false)){
                var raw=key==null?null:key.GetValue(Name) as byte[];
                return raw!=null&&raw.Length>0&&(raw[0]==3||raw[0]==7);
            }
        }catch{return false;}
    }
    internal void Change(bool enable){
        int state=State();
        if(state<0)throw new WatchProblem("同名启动项来自其他位置，已保留原文件。");
        if(enable)CheckMigration();
        if(enable==(state==1))return;
        if(!enable){File.Delete(Link);return;}
        if(!File.Exists(program)||!Directory.Exists(folder))throw new WatchProblem("启动程序或登录目录不可用。");
        string temp=Path.Combine(folder,"DunGlow-"+Guid.NewGuid().ToString("N")+".lnk");
        if(File.Exists(temp))throw new IOException();
        try{
            Shortcut(temp,true);
            if(!Shortcut(temp,false))throw new IOException("Shortcut validation failed.");
            File.Move(temp,Link);
        }finally{
            if(File.Exists(temp)&&(File.GetAttributes(temp)&FileAttributes.ReparsePoint)==0)File.Delete(temp);
        }
    }
}

internal static class WatchControl {
    internal const int Watch=1, Login=2;
    internal static readonly string Program=Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
    internal const string Singleton=@"Local\NightCity.Lucy.Listener.12";
    const string Explicit=@"Local\NightCity.Lucy.ManualLaunch";
    internal static readonly string Prefix=Singleton+"."+Identity(Program)+".";
    static string Identity(string path){
        using(var s=SHA256.Create())return BitConverter.ToString(s.ComputeHash(Encoding.UTF8.GetBytes(path.ToUpperInvariant())),0,10).Replace("-","");
    }
    internal static LoginEntry Entry(){
        return new LoginEntry(Environment.GetFolderPath(Environment.SpecialFolder.Startup),Program);
    }
    internal static EventWaitHandle MarkManual(){
        return new EventWaitHandle(true,EventResetMode.ManualReset,Explicit);
    }
    static bool Has(string name){
        try{using(var e=EventWaitHandle.OpenExisting(name))return e.WaitOne(0);}
        catch(WaitHandleCannotBeOpenedException){return false;}
    }
    internal static bool Manual {get{return Has(Explicit);}}
    internal static bool Active {get{return Has(Prefix+"Ready");}}
    internal static bool Paused {get{return Has(Prefix+"Paused");}}
    internal static bool Connected {get{return Has(Prefix+"Live");}}
    internal static int State(){
#if TEST_HOST
        return testState;
#else
        return (Active?Watch:0)|(Entry().State()==1?Login:0);
#endif
    }
    internal static bool BlockedByWindows(){
#if TEST_HOST
        return false;
#else
        return Entry().Disabled();
#endif
    }
    internal static int Choice(int oldValue,bool login,bool on){
        if(login)return on?Watch|Login:oldValue&~Login;
        return on?oldValue|Watch:0;
    }
#if TEST_HOST
    internal static int testState;
#endif
    internal static Process OpenSelf(string args){
#if TEST_HOST
        throw new InvalidOperationException("No process launch from a test host.");
#else
        return Process.Start(new ProcessStartInfo(Program,args){UseShellExecute=false,WorkingDirectory=ShareHost.Base});
#endif
    }
    static void Stop(){
        if(!Active)return;
        try{using(var quit=EventWaitHandle.OpenExisting(Prefix+"Stop"))quit.Set();}
        catch(WaitHandleCannotBeOpenedException){}
        var time=Stopwatch.StartNew();
        while(Active&&time.ElapsedMilliseconds<3500)Thread.Sleep(30);
        if(Active)throw new WatchProblem("监听仍在退出，请稍后重试。");
    }
    static void Start(){
        if(Active)return;
        if(!ShareHost.Intact())throw new WatchProblem("资源校验未通过，请重新解压。");
        using(var p=OpenSelf("--watch")){
            if(p==null)throw new WatchProblem("无法启动托盘监听。");
            var c=Stopwatch.StartNew();
            while(c.ElapsedMilliseconds<6500){
                if(Active&&Connected)return;
                if(p.WaitForExit(35))break;
            }
            if(Active&&Connected)return;
            if(Active)Stop();
            if(p.HasExited&&p.ExitCode==11)throw new WatchProblem("其他目录的 DunGlow 或 NightCity Lucy 正在监听。请先在原程序托盘选择「停用监听并移除自启」。");
            throw new WatchProblem("未连接到 Windows 启动记录。请检查事件日志服务。");
        }
    }
    internal static void Set(int target){
        if(target<0||target>3||target==Login)throw new ArgumentOutOfRangeException("target");
#if TEST_HOST
        testState=target;
#else
        using(var guard=new Mutex(false,Singleton+".Settings")){
            bool locked=false;
            try{
                try{locked=guard.WaitOne(3500);}catch(AbandonedMutexException){locked=true;}
                if(!locked)throw new WatchProblem("另一窗口正在调整监听，请稍后重试。");
                var item=Entry();
                int entry=item.State();
                bool wasActive=Active,autostart=(target&Login)!=0;
                if(entry<0&&autostart)throw new WatchProblem("已有同名的 DunGlow.lnk。若来自其他目录，请先在原程序托盘选择「停用监听并移除自启」。");
                if(autostart||(!wasActive&&(target&Watch)!=0))item.CheckMigration();
                try{
                    if((target&Watch)!=0)Start();
                    if(entry>=0&&autostart!=(entry==1))item.Change(autostart);
                    if((target&Watch)==0)Stop();
                    if(State()!=target)throw new IOException("Failed to verify requested state.");
                }catch{
                    if(!wasActive&&Active)try{Stop();}catch{}
                    if(entry>=0&&item.State()!=entry)try{item.Change(entry==1);}catch{}
                    throw;
                }
            }catch(WatchProblem){throw;}
            catch{throw new WatchProblem("监听设置失败，请检查启动目录和文件权限。");}
            finally{if(locked)guard.ReleaseMutex();}
        }
#endif
    }
    internal static int Command(string action){
        try{
            switch(action){
                case "--watch":
#if !TEST_HOST
                    Entry().CheckMigration();
#endif
                    return WatchTray.Run();
                case "--enable-watch":Set(Watch|Login);return Command("--check-watch");
                case "--exit-tray":Stop();return 0;
                case "--disable-watch":Set(0);return 0;
                case "--check-landing":{
                    byte status=LandingStatus.Read(ShareHost.Root);
                    return status==LandingStatus.Aligned?0:30+status;
                }
                case "--check-watch":
                    if(!Active)return 20;
                    if(!Connected)return 21;
                    if(Paused)return 22;
                    var item=Entry();
                    if(item.State()!=1)return 23;
                    item.CheckMigration();
                    return BlockedByWindows()?24:0;
            }
        }catch{return 25;}
        return 2;
    }
}
}
