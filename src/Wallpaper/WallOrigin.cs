using System;
using System.IO;
using System.Diagnostics;
using System.Management;
using System.Globalization;
using NightCity.WelcomeDesk;

namespace DunGlow.Wallpaper {
// A process-bound receipt. No command-line switches for accepting a user
// supplied debugger address or PID. Reconnection is only for the old,
// fingerprinted preview's own live child, after an explicit user click.
internal sealed class WallOrigin {
    internal readonly int Pid,Port;
    internal readonly long Created;
    internal readonly bool Legacy;
    readonly string binary;
    readonly int launcher;
    WallOrigin(int pid,int port,long started,string verifiedProgram,int launcherPid,bool legacy=false){
        Pid=pid;Port=port;Created=started;binary=verifiedProgram;launcher=launcherPid;Legacy=legacy;
    }
    internal bool Verify(){
        return WallOwner.Verify(Pid,Port,binary,launcher,Created);
    }
    internal bool StillOpen(){
        return WallOwner.MatchesChild(Pid,binary,launcher,Created);
    }
    internal static WallOrigin Started(Process child,int port,string registered){
        using(var self=Process.GetCurrentProcess()){
            return new WallOrigin(child.Id,port,child.StartTime.ToFileTimeUtc(),registered,self.Id);
        }
    }
    // A direct process can be running without package identity. This check
    // only blocks duplicate launches, it never authorizes a connection.
#if TEST_HOST
    internal static bool TestWindowOpen=false;
#endif
    internal static bool Running(){
#if TEST_HOST
        return TestWindowOpen;
#else
        if(WallOwner.IsRunning())return true;
        try{
            var binary=ShareHost.WallpaperProgram();
            if(String.IsNullOrEmpty(binary))return false;
            var candidates=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(binary));
            using(var self=Process.GetCurrentProcess()){
                try{foreach(var c in candidates)try{
                    if(c.SessionId==self.SessionId&&String.Equals(c.MainModule.FileName,binary,StringComparison.OrdinalIgnoreCase))
                        return true;
                }catch(Exception){}}finally{foreach(var c in candidates)c.Dispose();}
            }
        }catch(Exception){}
        return false;
#endif
    }
    internal static string Arguments(int port,string profile){
        return "--remote-debugging-address=127.0.0.1 --remote-debugging-port="+
            port.ToString(CultureInfo.InvariantCulture)+" --user-data-dir=\""+profile+"\"";
    }
    internal static int PortIn(string command,string program,string profile){
        if(String.IsNullOrEmpty(command)||String.IsNullOrEmpty(program)||String.IsNullOrEmpty(profile))return 0;
        string prefix="\""+program+"\" --remote-debugging-address=127.0.0.1 --remote-debugging-port=";
        if(!command.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return 0;
        int stop=command.IndexOf(' ',prefix.Length),port;
        if(stop<=prefix.Length||stop-prefix.Length>5||
            !int.TryParse(command.Substring(prefix.Length,stop-prefix.Length),NumberStyles.None,CultureInfo.InvariantCulture,out port)||
            port<1024||port>65535)return 0;
        string expected="\""+program+"\" "+Arguments(port,profile);
        return String.Equals(expected,command,StringComparison.OrdinalIgnoreCase)?port:0;
    }
#if !TEST_HOST
    static int LegacyPort(int pid,int parent,string program){
        // Read only the validated child of a known DunGlow 1.4.0 editor.
        string filter="SELECT CommandLine FROM Win32_Process WHERE ProcessId="+pid.ToString(CultureInfo.InvariantCulture)+
                      " AND ParentProcessId="+parent.ToString(CultureInfo.InvariantCulture);
        using(var search=new ManagementObjectSearcher(filter)){
            search.Options.Timeout=TimeSpan.FromSeconds(2);
            using(var rows=search.Get())foreach(ManagementObject row in rows)using(row){
                return PortIn(row["CommandLine"] as string,program,WallSession.Profile);
            }
        }
        return 0;
    }
#endif
    internal static WallOrigin Recoverable(){
#if TEST_HOST
        return null;
#else
        try{
            string program=ShareHost.WallpaperProgram();
            if(String.IsNullOrEmpty(program))return null;
            var editors=Process.GetProcessesByName("DunGlow");
            WallOrigin found=null;
            try{
                foreach(var editor in editors){
                    int parent;
                    try{
                        parent=editor.Id;
                        if(!ShareHost.LegacyEditor(editor.MainModule.FileName))continue;
                    }catch(Exception){continue;}
                    var children=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(program));
                    try{foreach(var p in children){
                        long created;
                        try{created=p.StartTime.ToFileTimeUtc();}catch(Exception){continue;}
                        if(!WallOwner.MatchesChild(p.Id,program,parent,created))continue;
                        int port=LegacyPort(p.Id,parent,program);
                        if(port==0)continue;
                        var item=new WallOrigin(p.Id,port,created,program,parent,true);
                        if(!item.Verify()||editor.HasExited||p.HasExited)continue;
                        if(found!=null)return null;
                        found=item;
                    }}finally{foreach(var p in children)p.Dispose();}
                }
            }finally{foreach(var editor in editors)editor.Dispose();}
            return found;
        }catch(Exception){return null;}
#endif
    }
}
}
