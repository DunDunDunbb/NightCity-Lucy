// NightCity / Glide. Read-only, one-shot launch validation.
// WatchTray listens only to this AppModel query. These validators are shared.
// It never launches or modifies a target app. It checks one existing Windows event.
using System;
using System.IO;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Collections.Generic;
using System.Threading;
using System.Xml;
using System.Text;
using Microsoft.Win32.SafeHandles;

internal sealed class CodexLaunch {
    internal const string Channel="Microsoft-Windows-AppModel-Runtime/Admin";
    internal const string Provider="Microsoft-Windows-AppModel-Runtime";
    internal const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    internal const string Application=Family+"!App";
    internal const string Query="*[System[Provider[@Name='Microsoft-Windows-AppModel-Runtime'] and EventID=201] and EventData[Data[@Name='ApplicationName']='OpenAI.Codex_2p2nqsd0c76g0!App']]";
    internal const double MaxAge=12;
    internal long Number;
    internal uint Pid;
    internal DateTime When,Created;
    internal string Package,Image;
    internal double Offset { get{return (When-Created).TotalMilliseconds;} }
    internal string InstanceKey { get{return string.Format(CultureInfo.InvariantCulture,"{0}-{1}",Pid,Created.Ticks);} }
    internal bool Owns(uint id){return id==Pid;}
    internal static bool Fresh(double age){return age>=-.10 && age<=MaxAge;}
    internal static bool TimeMatches(double offset){return offset>=-.25 && offset<=3.0;}
    internal static bool Allowed(string app,string pkg,string image) {
        return app==Application && !String.IsNullOrEmpty(pkg) && pkg.StartsWith("OpenAI.Codex_",StringComparison.OrdinalIgnoreCase) &&
            pkg.EndsWith("__2p2nqsd0c76g0",StringComparison.OrdinalIgnoreCase) &&
            (String.Equals(image,"ChatGPT.exe",StringComparison.OrdinalIgnoreCase) ||
             String.Equals(image,"Codex.exe",StringComparison.OrdinalIgnoreCase));
    }
    static string Item(Dictionary<string,string> fields,string key){
        string v;return fields.TryGetValue(key,out v)?v:"";
    }
    internal static CodexLaunch Parse(string xml,long no,DateTime utc){
        var data=new Dictionary<string,string>(StringComparer.Ordinal);
        var opt=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=24000};
        var doc=new XmlDocument();doc.XmlResolver=null;
        using(var input=XmlReader.Create(new StringReader(xml),opt))doc.Load(input);
        foreach(XmlElement item in doc.GetElementsByTagName("Data")){
            var name=item.GetAttribute("Name");
            if(name=="ApplicationName"||name=="ImageName"||name=="PackageName"||name=="ProcessID"){
                if(data.ContainsKey(name))return null;
                data.Add(name,item.InnerText);
            }
        }
        string pkg=Item(data,"PackageName"),image=Item(data,"ImageName");
        if(!Allowed(Item(data,"ApplicationName"),pkg,image))return null;
        uint pid;
        if(!uint.TryParse(Item(data,"ProcessID"),NumberStyles.None,CultureInfo.InvariantCulture,out pid)||pid==0||pid>int.MaxValue)return null;
        return new CodexLaunch{Number=no,Pid=pid,Package=pkg,Image=image,When=utc};
    }
    internal static IEnumerable<CodexLaunch> Recent(int limit) {
        var query=new EventLogQuery(Channel,PathType.LogName,Query){ReverseDirection=true,TolerateQueryErrors=false};
        using(var reader=new EventLogReader(query)){
            for(int k=0;k<limit;k++){
                using(var record=reader.ReadEvent()){
                    if(record==null)yield break;
                    if(record.Id!=201 ||record.ProviderName!=Provider ||!record.TimeCreated.HasValue ||!record.RecordId.HasValue)continue;
                    var launch=Parse(record.ToXml(),record.RecordId.Value,record.TimeCreated.Value.ToUniversalTime());
                    if(launch!=null)yield return launch;
                }
            }
        }
    }
    internal bool VerifyProcess(){
        try{
            using(var p=Process.GetProcessById((int)Pid))
            using(var local=Process.GetCurrentProcess())
            using(var handle=OpenProcess(0x1000,false,Pid)){
                if(handle.IsInvalid||p.SessionId!=local.SessionId||p.HasExited)return false;
                Created=p.StartTime.ToUniversalTime();
                if(!TimeMatches((When-Created).TotalSeconds))return false;
                var package=new StringBuilder(260);var family=new StringBuilder(260);
                var path=new StringBuilder(1024);
                uint n=(uint)package.Capacity;
                if(GetPackageFullName(handle,ref n,package)!=0||package.ToString()!=Package)return false;
                n=(uint)family.Capacity;
                if(GetPackageFamilyName(handle,ref n,family)!=0||family.ToString()!=Family)return false;
                n=(uint)path.Capacity;
                return QueryFullProcessImageNameW(handle,0,path,ref n) && !p.HasExited &&
                    path.ToString().EndsWith(@"\"+Package+@"\app\"+Image,StringComparison.OrdinalIgnoreCase);
            }
        }catch{return false;}
    }
    internal static CodexLaunch Current(long number=0){
        foreach(var item in Recent(6)){
            var age=(DateTime.UtcNow-item.When).TotalSeconds;
            if(age>MaxAge)break;
            if((number==0||item.Number==number)&&Fresh(age)&&item.VerifyProcess())return item;
        }
        return null;
    }
    // Called under the existing player instance mutex and only after a verified
    // foreground window. Distinguish a restarted process even if its PID is reused.
    internal bool Consume(string directory){
        if(Created==DateTime.MinValue)return false;
        Directory.CreateDirectory(directory);
        if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)return false;
        string marker=Path.Combine(directory,"welcome-event-last.txt");
        if(File.Exists(marker)){
            var info=new FileInfo(marker);
            if((info.Attributes&FileAttributes.ReparsePoint)!=0||info.Length>128)return false;
            if(File.ReadAllText(marker).Trim()==InstanceKey)return false;
        }
        string temp=Path.Combine(directory,"welcome-"+Guid.NewGuid().ToString("N")+".new");
        using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            byte[] value=Encoding.ASCII.GetBytes(InstanceKey);
            output.Write(value,0,value.Length);output.Flush(true);
        }
        if(File.Exists(marker))File.Replace(temp,marker,null);else File.Move(temp,marker);
        return true;
    }
    [DllImport("kernel32.dll")] static extern SafeWaitHandle OpenProcess(uint access,bool inherit,uint id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetPackageFamilyName(SafeWaitHandle p,ref uint size,StringBuilder family);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int GetPackageFullName(SafeWaitHandle p,ref uint size,StringBuilder full);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern bool QueryFullProcessImageNameW(SafeWaitHandle p,uint flags,StringBuilder path,ref uint size);
}
