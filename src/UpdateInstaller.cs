using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

namespace NightCity.WelcomeDesk {
// The download and the swap have separate confirmation points. The running
// process can rename its image on Windows. No helper, script or elevation is
// needed. Only paths returned by UpdateArchive can participate in the swap.
internal sealed class UpdateInstaller : IDisposable {
    const string Host="DunGlow.exe",Prefix=".DunGlow-update-",Receipt="DUNGLOW_FINISH_UPDATE";
    readonly string root,work,staged,nonce;
    readonly Dictionary<string,string> digests=new Dictionary<string,string>();
    readonly List<string> made=new List<string>();
    readonly List<Change> changes=new List<Change>();
    bool consumed,disposed,incomplete;
    sealed class Change {
        internal string Target,Backup,Before,After;
    }
    UpdateInstaller(string directory){
        root=Path.GetFullPath(directory).TrimEnd('\\');
        if(!SceneLibrary.Local(root)||root.Length<4)throw new InvalidDataException("请将 DunGlow 放在本机独立文件夹内。");
        var drive=new DriveInfo(root.Substring(0,3)).DriveType;
        if(drive!=DriveType.Fixed&&drive!=DriveType.Removable&&drive!=DriveType.Ram)throw new InvalidDataException("请在本机磁盘安装更新。");
        SceneLibrary.DirectoryCheck(root);
        nonce=Guid.NewGuid().ToString("N");
        work=Path.Combine(root,Prefix+nonce);
        staged=Path.Combine(work,"new");
        if(Directory.Exists(work)||File.Exists(work))throw new IOException();
        Directory.CreateDirectory(work);
    }
    static UpdateInstaller Prepare(string directory,Version current,UpdateInfo info,Action<Stream> receive,CancellationToken token){
        token.ThrowIfCancellationRequested();
        if(info==null||!info.Available||current==null||info.Version<=current)
            throw new InvalidDataException("没有可安装的更高正式版本。");
        var pending=new UpdateInstaller(directory);
        try{
            SceneLibrary.DirectoryCheck(pending.work);
            Directory.CreateDirectory(pending.staged);
            using(var bytes=new FileStream(Path.Combine(pending.work,"release.zip"),FileMode.CreateNew,
                        FileAccess.ReadWrite,FileShare.None,65536,FileOptions.DeleteOnClose)){
                receive(bytes);
                token.ThrowIfCancellationRequested();
                bytes.Position=0;
                UpdateArchive.Stage(bytes,pending.staged,info.Version,token,pending.digests);
            }
            token.ThrowIfCancellationRequested();
            return pending;
        }catch{pending.Dispose();throw;}
    }
    internal static UpdateInstaller Download(UpdateInfo info,Action<long> progress,CancellationToken token){
#if TEST_HOST
        throw new InvalidOperationException("No external downloads in UI tests.");
#else
        return Prepare(ShareHost.Base,ReleaseCheck.Current,info,delegate(Stream zip){
            ReleaseCheck.Download(info,zip,progress,token);
        },token);
#endif
    }
    static string Fingerprint(string path){
        SceneLibrary.DirectoryCheck(Path.GetDirectoryName(path));
        if((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
            throw new InvalidDataException("安装目录中存在异常文件，请在本机普通文件夹内更新。");
        return SceneLibrary.Digest(path);
    }
    void EnsureFolder(string path){
        if(!Directory.Exists(path)){
            if(path.Length<=root.Length||!path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException();
            EnsureFolder(Path.GetDirectoryName(path));
            Directory.CreateDirectory(path);
            made.Add(path);
        }
        SceneLibrary.DirectoryCheck(path);
    }
    void Swap(string name){
        string source=Path.Combine(staged,name),target=Path.Combine(root,name),after=digests[name];
        if(Fingerprint(source)!=after)throw new InvalidDataException("下载后的文件发生变化，请重新检查更新。");
        EnsureFolder(Path.GetDirectoryName(target));
        string before=File.Exists(target)?Fingerprint(target):null;
        if(before==after)return;
        SceneLibrary.DirectoryCheck(work);
        var record=new Change{Target=target,After=after,Before=before,
            Backup=Path.Combine(work,name==Host?"previous.bak":"old-"+changes.Count+".bak")};
        if(File.Exists(record.Backup)||Directory.Exists(record.Backup))throw new IOException();
        try{
            if(before==null)File.Move(source,target);
            else File.Replace(source,target,record.Backup);
        }catch{
            // ReplaceFile may have moved the original aside before failing.
            if(before!=null&&File.Exists(record.Backup))changes.Add(record);
            throw;
        }
        changes.Add(record);
        if(Fingerprint(target)!=after)throw new InvalidDataException("写入后校验失败，已中止安装。");
    }
    void Rollback(){
        for(int i=changes.Count-1;i>=0;i--){
            var change=changes[i];
            try{
                SceneLibrary.DirectoryCheck(Path.GetDirectoryName(change.Target));
                bool present=File.Exists(change.Target);
                if(present&&Fingerprint(change.Target)!=change.After)throw new IOException();
                if(change.Before==null){
                    if(present)File.Delete(change.Target);
                }else{
                    if(Fingerprint(change.Backup)!=change.Before)throw new IOException();
                    if(present)File.Replace(change.Backup,change.Target,null);
                    else File.Move(change.Backup,change.Target);
                    if(Fingerprint(change.Target)!=change.Before)throw new IOException();
                }
            }catch{incomplete=true;}
        }
        for(int i=made.Count-1;i>=0;i--)RemoveEmpty(made[i]);
    }
    void Apply(Func<bool> verify){
        if(consumed||disposed)throw new InvalidOperationException();
        consumed=true;
        try{
            foreach(string name in digests.Keys)if(name!=Host)Swap(name);
            Swap(Host);
            if(!verify())throw new InvalidDataException("新版自检未通过，已恢复原版本。");
        }catch{
            Rollback();
            if(incomplete)throw new InvalidDataException("有文件被占用，未能完整恢复。请保留 "+Path.GetFileName(work)+"，重新解压正式版。");
            throw;
        }
    }
#if TEST_HOST
    internal static UpdateInstaller PrepareTest(string directory,Version current,UpdateInfo info,Stream input,CancellationToken token){
        return Prepare(directory,current,info,delegate(Stream zip){
            ReleaseCheck.CopyVerified(info,input,zip,null,token);
        },token);
    }
    internal void InstallTest(Func<bool> verify){Apply(verify);}
#else
    static bool Another(string exe){
        using(var self=Process.GetCurrentProcess()){
            foreach(Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe))){
                using(process){
                    if(process.Id==self.Id)continue;
                    try{if(String.Equals(process.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))return true;}
                    catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                }
            }
        }
        return false;
    }
    static bool VerifyPackage(){
        using(var test=WatchControl.OpenSelf("--check")){
            if(test==null)return false;
            if(test.WaitForExit(45000))return test.ExitCode==0;
            // Only our own noninteractive, short-lived verifier.
            try{test.Kill();test.WaitForExit(3000);}catch{}
            return false;
        }
    }
    static void ResumeTray(){
        using(var p=WatchControl.OpenSelf("--watch")){
            if(p==null)throw new IOException();
            var timer=Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<8000){
                if(WatchControl.Active&&WatchControl.Connected)return;
                if(p.WaitForExit(50))break;
            }
            throw new InvalidDataException("未能恢复托盘监听，请在设置中重新启用。");
        }
    }
    void SwitchVersion(){
        string exe=Path.Combine(root,Host);
        if(!String.Equals(WatchControl.Program,exe,StringComparison.OrdinalIgnoreCase)||
           !ShareHost.Normal(exe)||AssemblyName.GetAssemblyName(exe).Version!=Assembly.GetExecutingAssembly().GetName().Version)
            throw new InvalidDataException("当前目录的主程序已改变，请重新打开 DunGlow。");
        if(WatchControl.Paused)throw new InvalidDataException("请先在托盘恢复监听，再安装更新。");
        bool wasActive=WatchControl.Active;
        if(wasActive&&WatchControl.Command("--exit-tray")!=0)throw new InvalidDataException("监听还在退出，请稍后重试。");
        bool resumed=false;
        try{
            var wait=Stopwatch.StartNew();
            while(wasActive&&Another(exe)&&wait.ElapsedMilliseconds<2000)Thread.Sleep(60);
            if(Another(exe)||Another(ShareHost.Player))
                throw new InvalidDataException("请关闭这个目录的其他 DunGlow 窗口，等开屏播放结束再试。");
            Apply(delegate{
                if(!VerifyPackage())return false;
                if(wasActive){ResumeTray();resumed=true;}
                var settings=new ProcessStartInfo(exe,"--settings"){UseShellExecute=false,WorkingDirectory=root};
                var host=changes.Find(x=>x.Target==exe);
                if(host!=null)settings.EnvironmentVariables[Receipt]=nonce+host.Before;
                using(var next=Process.Start(settings)){
                    if(next==null)return false;
                }
                return true;
            });
        }catch{
            if(wasActive&&!incomplete){
                if(resumed||WatchControl.Active)WatchControl.Command("--exit-tray");
                ResumeTray();
            }
            throw;
        }
    }
#endif
    internal void Install(){
#if TEST_HOST
        throw new InvalidOperationException("No live installation in UI tests.");
#else
        using(var guard=new Mutex(false,WatchControl.Singleton+".Settings")){
            bool held=false;
            try{
                try{held=guard.WaitOne(0);}catch(AbandonedMutexException){held=true;}
                if(!held)throw new InvalidDataException("另一窗口正在更新或保存设置，请稍后重试。");
                SwitchVersion();
            }finally{if(held)guard.ReleaseMutex();}
        }
#endif
    }
    static void RemoveEmpty(string path){
        try{SceneLibrary.DirectoryCheck(path);Directory.Delete(path,false);}catch{}
    }
    public void Dispose(){
        if(disposed)return;
        disposed=true;
        try{UpdateArchive.Discard(staged);}catch{}
        if(incomplete)return;
        foreach(var c in changes)try{
            if(c.Before!=null&&File.Exists(c.Backup)&&Fingerprint(c.Backup)==c.Before)File.Delete(c.Backup);
        }catch{}
        RemoveEmpty(work);
    }
    // Windows may lock the old image until this instance exits. Give only
    // the newly launched settings process a one-use receipt, never a path.
    internal static void FinishPrevious(){
#if !TEST_HOST
        string value=Environment.GetEnvironmentVariable(Receipt);
        if(String.IsNullOrEmpty(value))return;
        Environment.SetEnvironmentVariable(Receipt,null);
        if(value.Length!=96||!System.Text.RegularExpressions.Regex.IsMatch(value,@"\A[0-9a-f]{96}\z"))return;
        ThreadPool.QueueUserWorkItem(delegate{
            string folder=Path.Combine(ShareHost.Base,Prefix+value.Substring(0,32));
            string file=Path.Combine(folder,"previous.bak");
            for(int i=0;i<40;i++)try{
                Thread.Sleep(250);
                if(!File.Exists(file)||Fingerprint(file)!=value.Substring(32))return;
                var prior=AssemblyName.GetAssemblyName(file);
                if(prior.Name!="DunGlow"||prior.Version>=Assembly.GetExecutingAssembly().GetName().Version)return;
                File.Delete(file);RemoveEmpty(folder);return;
            }catch(UnauthorizedAccessException){}catch(IOException){}catch{return;}
        });
#endif
    }
}
}
