// Point-in-time, local-only ownership test. The caller supplies a single
// PID and port. No connections, argument reads or window inspection.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DunGlow.Wallpaper {
internal static class WallOwner {
    const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    const uint QueryLimited=0x1000, Synchronize=0x100000, WaitTimeout=258;
    const int AfInet=2, AfInet6=23, OwnerPidListener=3, InsufficientBuffer=122;

    internal static bool Verify(int pid,int port) {return Verify(pid,port,null,0,0);}
    // A full-trust EXE launched by its exact Store manifest path can have
    // APPMODEL_ERROR_NO_PACKAGE. Pin the child in that case, never trust its
    // display name or an unrelated loopback endpoint.
    internal static bool Verify(int pid,int port,string manifestExe,int launchPid,long fileTime) {
        if(pid<=0||port<1024||port>65535)return false;
        try {
            using(var proc=OpenProcess(QueryLimited|Synchronize,false,(uint)pid)) {
                return IsMain(proc,(uint)pid,manifestExe,launchPid,fileTime) &&
                    Listener(pid,port,false) && Listener(pid,port,true) &&
                    WaitForSingleObject(proc,0)==WaitTimeout;
            }
        } catch(Exception) { return false; }
    }

    internal static bool IsRunning() {
        foreach(var name in new[]{"ChatGPT","Codex"}) {
            Process[] list;
            try {list=Process.GetProcessesByName(name);}
            catch(Exception) {continue;}
            try {
                foreach(var p in list) {
                    try {
                        uint id=(uint)p.Id;
                        using(var proc=OpenProcess(QueryLimited|Synchronize,false,id))
                            if(IsMain(proc,id))return true;
                    } catch(Exception) { /* It may already have exited. */ }
                }
            } finally { foreach(var p in list)p.Dispose(); }
        }
        return false;
    }

    static bool Expected(string family,string app,string root,string image) {
        if(family!=Family||app!=Family+"!App"||String.IsNullOrEmpty(root))return false;
        string prefix=root.TrimEnd('\\')+@"\app\";
        return String.Equals(image,prefix+"ChatGPT.exe",StringComparison.OrdinalIgnoreCase) ||
               String.Equals(image,prefix+"Codex.exe",StringComparison.OrdinalIgnoreCase);
    }

    static bool IsMain(SafeWaitHandle proc,uint id,string manifestExe=null,int launchPid=0,long fileTime=0) {
        if(proc.IsInvalid||WaitForSingleObject(proc,0)!=WaitTimeout)return false;
        uint here,other;
        if(!ProcessIdToSessionId(GetCurrentProcessId(),out here)||
           !ProcessIdToSessionId(id,out other)||here!=other)return false;
        var s=new StringBuilder(1024);
        uint n=(uint)s.Capacity;
        int result=GetPackageFamilyName(proc,ref n,s);
        const int NoPackage=15700;
        if(result==NoPackage && !String.IsNullOrEmpty(manifestExe) && launchPid>0 && fileTime>0)
            return MatchesChild(proc,id,manifestExe,launchPid,fileTime);
        if(result!=0||s.ToString()!=Family)return false;
        string family=s.ToString();
        s.Clear();n=(uint)s.Capacity;
        if(GetApplicationUserModelId(proc,ref n,s)!=0)return false;
        string app=s.ToString();
        s.Clear();n=(uint)s.Capacity;
        if(GetPackageFullName(proc,ref n,s)!=0)return false;
        string full=s.ToString();
        s.Clear();n=(uint)s.Capacity;
        if(GetPackagePathByFullName(full,ref n,s)!=0)return false;
        string root=s.ToString();
        s.Clear();n=(uint)s.Capacity;
        if(!QueryFullProcessImageNameW(proc,0,s,ref n))return false;
        string image=s.ToString();
        if(!Expected(family,app,root,image))return false;

        // Renderers and GPU helpers can share the package identity and image.
        // Only the two process IDs in basic process information are inspected.
        Basic basic;int bytes,size=Marshal.SizeOf(typeof(Basic));
        if(NtQueryInformationProcess(proc,0,out basic,size,out bytes)!=0||bytes!=size||
           basic.Id.ToUInt64()!=id||basic.Parent.ToUInt64()>Int32.MaxValue)return false;
        uint parent=basic.Parent.ToUInt32();
        if(parent==id)return false;
        if(parent!=0)using(var owner=OpenProcess(QueryLimited,false,parent)) {
            if(owner.IsInvalid) {
                // A launcher may already have exited. Do not silently treat a
                // protected or otherwise uninspectable parent as a trusted root.
                if(Marshal.GetLastWin32Error()!=87)return false; // ERROR_INVALID_PARAMETER
            } else {
                s.Clear();n=(uint)s.Capacity;
                if(!QueryFullProcessImageNameW(owner,0,s,ref n))return false;
                if(String.Equals(image,s.ToString(),StringComparison.OrdinalIgnoreCase)) {
                    // A later process may have reused the launcher's old ID.
                    long created,otherCreated,a,b,c;
                    if(!GetProcessTimes(proc,out created,out a,out b,out c)||
                       !GetProcessTimes(owner,out otherCreated,out a,out b,out c)||
                       otherCreated<=created)return false;
                }
            }
        }
        return WaitForSingleObject(proc,0)==WaitTimeout;
    }

    internal static bool MatchesChild(int id,string manifestExe,int launchPid,long fileTime) {
        if(id<=0||String.IsNullOrEmpty(manifestExe)||launchPid<=0||fileTime<=0)return false;
        try{using(var proc=OpenProcess(QueryLimited|Synchronize,false,(uint)id))
            return !proc.IsInvalid&&MatchesChild(proc,(uint)id,manifestExe,launchPid,fileTime);
        }catch{return false;}
    }
    static bool MatchesChild(SafeWaitHandle proc,uint id,string manifestExe,int launchPid,long fileTime){
        uint here,child,launcher;
        if(!ProcessIdToSessionId(GetCurrentProcessId(),out here)||!ProcessIdToSessionId(id,out child)||here!=child||
           !ProcessIdToSessionId((uint)launchPid,out launcher)||here!=launcher||(uint)launchPid==id)return false;
        Basic basic;int bytes,size=Marshal.SizeOf(typeof(Basic));
        if(NtQueryInformationProcess(proc,0,out basic,size,out bytes)!=0||bytes!=size||
           basic.Id.ToUInt64()!=id||basic.Parent.ToUInt64()!=(uint)launchPid)return false;
        long started,parentTime,a,b,c;
        if(!GetProcessTimes(proc,out started,out a,out b,out c)||started!=fileTime)return false;
        var path=new StringBuilder(4096);uint n=(uint)path.Capacity;
        if(!QueryFullProcessImageNameW(proc,0,path,ref n)||
            !String.Equals(manifestExe,path.ToString(),StringComparison.OrdinalIgnoreCase))return false;
        using(var parent=OpenProcess(QueryLimited|Synchronize,false,(uint)launchPid))
            return !parent.IsInvalid&&GetProcessTimes(parent,out parentTime,out a,out b,out c)&&parentTime<=started&&
                WaitForSingleObject(parent,0)==WaitTimeout&&WaitForSingleObject(proc,0)==WaitTimeout;
    }
    static bool Listener(int pid,int port,bool ipv6) {
        int length=0;
        byte[] data=null;
        for(int attempt=0;attempt<4;attempt++) {
            try {
                int rc=GetExtendedTcpTable(data,ref length,false,ipv6?AfInet6:AfInet,OwnerPidListener,0);
                if(rc==0)return Accept(data,length,ipv6,pid,port);
                if(rc!=InsufficientBuffer||length<4||length>16*1024*1024)return false;
            } finally {
                if(data!=null)Array.Clear(data,0,data.Length);
            }
            data=new byte[length];
        }
        return false;
    }

    // MIB_TCPROW_OWNER_PID / MIB_TCP6ROW_OWNER_PID. Both have a DWORD count
    // prefix, 4-byte field alignment and a network-order port. Ignore unrelated
    // rows without reading their addresses or PIDs. Reject any IPv6 listener,
    // even ::1, as this endpoint explicitly requires IPv4 127.0.0.1 only.
    static bool Accept(byte[] data,int length,bool ipv6,int pid,int port) {
        if(data==null||length<4||length>data.Length||pid<=0||port<1||port>65535)return false;
        int size=ipv6?56:24,offset=ipv6?20:8;
        uint count=BitConverter.ToUInt32(data,0);
        if(count>(length-4)/size)return false;
        bool found=false;
        for(int i=0,at=4;i<count;i++,at+=size) {
            if(((data[at+offset]<<8)|data[at+offset+1])!=port)continue;
            if(ipv6||found||BitConverter.ToUInt32(data,at)!=2||
               data[at+4]!=127||data[at+5]!=0||data[at+6]!=0||data[at+7]!=1||
               BitConverter.ToUInt32(data,at+20)!=(uint)pid)return false;
            found=true;
        }
        return ipv6||found;
    }

#if WALL_TEST
    internal static bool TestFixture(int pid,int port){
        return pid>0 && port>1023 && Listener(pid,port,false) && Listener(pid,port,true);
    }
    internal static bool TestTables(byte[] v4,byte[] v6,int pid,int port) {
        return v4!=null&&v6!=null&&Accept(v4,v4.Length,false,pid,port)&&Accept(v6,v6.Length,true,pid,port);
    }
    internal static bool TestImage(string family,string app,string root,string image) {
        return Expected(family,app,root,image);
    }
#endif

    [StructLayout(LayoutKind.Sequential)] struct Basic {
        internal IntPtr Reserved1,Reserved2,Reserved3,Reserved4;
        internal UIntPtr Id,Parent;
    }
    [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    [DllImport("kernel32.dll")] static extern bool ProcessIdToSessionId(uint id,out uint session);
    [DllImport("kernel32.dll",SetLastError=true)] static extern SafeWaitHandle OpenProcess(uint rights,bool inherit,uint id);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(SafeWaitHandle proc,uint ms);
    [DllImport("kernel32.dll")] static extern bool GetProcessTimes(SafeWaitHandle proc,out long created,out long exited,out long kernel,out long user);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int GetPackageFamilyName(SafeWaitHandle proc,ref uint n,StringBuilder family);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int GetApplicationUserModelId(SafeWaitHandle proc,ref uint n,StringBuilder app);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int GetPackageFullName(SafeWaitHandle proc,ref uint n,StringBuilder full);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)] static extern int GetPackagePathByFullName(string full,ref uint n,StringBuilder path);
    [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(SafeWaitHandle proc,uint flags,StringBuilder path,ref uint n);
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(SafeWaitHandle proc,int kind,out Basic result,int size,out int length);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable([Out] byte[] data,ref int length,bool sort,int family,int tableClass,int reserved);
}
}
