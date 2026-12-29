// Offline only. The production network entry point is deliberately never called.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using NightCity.WelcomeDesk;

internal static class ReleaseChecks {
    const string Stable="{\"tag_name\":\"v1.2.3\",\"draft\":false,\"prerelease\":false}";

    static Version Parse(string json){
        using(var input=new MemoryStream(Encoding.UTF8.GetBytes(json)))return ReleaseCheck.Parse(input);
    }
    static bool Rejected(string json){
        try{Parse(json);}
        catch(InvalidDataException){return true;}
        return false;
    }
    internal static int Run(){
        int count=0;
        Action<bool,string> check=(ok,name)=>{
            if(!ok)throw new Exception("FAILED release check: "+name);
            count++;
        };
        check(ReleaseCheck.Api=="https://api.github.com/repos/DunDunDunbb/NightCity-Lucy/releases/latest","fixed public API");
        check(ReleaseCheck.Releases=="https://github.com/DunDunDunbb/NightCity-Lucy/releases/latest","fixed download page");
        var assembly=typeof(ReleaseCheck).Assembly;
        var target=assembly.GetCustomAttribute<TargetFrameworkAttribute>();
        check(target!=null&&new FrameworkName(target.FrameworkName).Version>=new Version(4,8),"modern TLS defaults for desktop csc");
        var version=assembly.GetName().Version;
        check(ReleaseCheck.Current==new Version(version.Major,version.Minor,version.Build),"three-part assembly version");

        var current=Parse(Stable);
        check(current==new Version(1,2,3),"stable release");
        check(Parse(Stable.Replace("v1.2.3","v999999.0.123456"))==new Version(999999,0,123456),"version component limits");
        string metadata="{\"author\":{\"tag_name\":\"v9.9.9\"},\"html_url\":\"https://example.invalid/\",\"assets\":[],";
        check(Parse(metadata+Stable.Substring(1)+"\r\n")==current,"unrelated metadata and nested tags");
        foreach(var flag in new[]{"draft","prerelease"}){
            string field="\""+flag+"\":false";
            check(Rejected(Stable.Replace(field,"\"other\":false")),"missing "+flag);
            foreach(var value in new[]{"true","null","0","\"false\""})
                check(Rejected(Stable.Replace(field,"\""+flag+"\":"+value)),flag+"="+value);
        }
        foreach(var tag in new[]{"","1.2.3","V1.2.3","v1.2","v1.2.3.4","v1.2.3-beta","v1.2.3+build",
            "v-1.2.3","v1.2.3\\n"," v1.2.3","v１.2.3","v1000000.2.3","v1.1000000.3","v1.2.1000000"})
            check(Rejected(Stable.Replace("v1.2.3",tag)),"invalid tag "+tag);
        check(Rejected(Stable.Replace("tag_name","name")),"missing tag");
        check(Rejected(Stable.Replace("\"v1.2.3\"","null")),"null tag");
        check(Rejected(Stable.Replace("\"v1.2.3\"","123")),"non-string tag");
        foreach(var json in new[]{"","null","[]","{}","<html>",Stable.TrimEnd('}'),Stable+"{}"})
            check(Rejected(json),"invalid release body "+json);

        // One extra ASCII space makes the valid UTF-8 payload too large in bytes only.
        string body=Stable.Insert(1,"\"name\":\"正式版\",");
        body+=new string(' ',256*1024-Encoding.UTF8.GetByteCount(body));
        check(Parse(body)==current,"256 KiB allowed");
        check(Rejected(body+" "),"256 KiB plus one byte");

        string newer=ReleaseCheck.Describe(new Version(1,10,0),current);
        check(newer.Contains("发现新版本")&&newer.Contains("v1.10.0"),"numeric update comparison");
        string equal=ReleaseCheck.Describe(new Version(1,2,3),current);
        check(equal.Contains("最新正式版")&&equal.Contains("v1.2.3"),"same version");
        string older=ReleaseCheck.Describe(new Version(1,2,2),current);
        check(older.Contains("领先")&&older.Contains("v1.2.2"),"local build ahead");
        return count;
    }
}
