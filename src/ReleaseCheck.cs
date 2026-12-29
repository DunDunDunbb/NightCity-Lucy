// Manual, read-only stable-release query. No update task, code download or execution.
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using Windows.Data.Json;

// Desktop csc does not emit this attribute automatically. Let Windows negotiate
// HTTPS using the app's .NET 4.8 defaults instead of legacy CLR compatibility.
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace NightCity.WelcomeDesk {
internal static class ReleaseCheck{
    const int ResponseLimit=256*1024;
    const string Project="DunDunDunbb/NightCity-Lucy";
    internal const string Repository="https://github.com/"+Project;
    internal const string Releases=Repository+"/releases/latest";
    internal const string Api="https://api.github.com/repos/"+Project+"/releases/latest";
    internal static Version Current {get{
        var n=Assembly.GetExecutingAssembly().GetName().Version;
        return new Version(n.Major,n.Minor,Math.Max(0,n.Build));
    }}
    static bool IsFalse(JsonObject release,string name){
        IJsonValue flag;
        return release.TryGetValue(name,out flag)&&flag.ValueType==JsonValueType.Boolean&&!flag.GetBoolean();
    }
    internal static Version Parse(Stream input){
        using(var bytes=new MemoryStream()){
            int n;var buf=new byte[8192];
            while((n=input.Read(buf,0,Math.Min(buf.Length,ResponseLimit+1-(int)bytes.Length)))>0){
                if(bytes.Length+n>ResponseLimit)throw new InvalidDataException();
                bytes.Write(buf,0,n);
            }
            var json=new UTF8Encoding(false,true).GetString(bytes.GetBuffer(),0,(int)bytes.Length);
            JsonObject release;IJsonValue tag;
            if(!JsonObject.TryParse(json,out release)||!IsFalse(release,"draft")||!IsFalse(release,"prerelease")||
               !release.TryGetValue("tag_name",out tag)||tag.ValueType!=JsonValueType.String||
               !Regex.IsMatch(tag.GetString(),@"\Av[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}\z",RegexOptions.CultureInvariant))
                throw new InvalidDataException("没有可识别的正式版本。");
            return new Version(tag.GetString().Substring(1));
        }
    }
    internal static Version Latest(){
        var req=(HttpWebRequest)WebRequest.Create(Api);
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        req.Timeout=10500;req.ReadWriteTimeout=10500;req.AllowAutoRedirect=false;
        req.UseDefaultCredentials=false;req.Method="GET";req.UserAgent="DunGlow-Desktop/"+Current;
        req.Accept="application/vnd.github+json";
        using(var response=(HttpWebResponse)req.GetResponse()){
            if(response.StatusCode!=HttpStatusCode.OK)throw new WebException("版本查询未完成。");
            using(var stream=response.GetResponseStream())return Parse(stream);
        }
    }
    internal static string Describe(Version found,Version current){
        if(found>current)return "发现新版本  v"+found+"，可前往 GitHub 下载。";
        if(found.Equals(current))return "已是最新正式版  v"+current;
        return "当前版本领先于公开版  v"+found;
    }
}
}
