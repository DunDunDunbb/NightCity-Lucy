// Offline only. Query / Download are called only with pre-cancelled tokens
// or missing assets, which must fail before a request can be created.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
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
    static UpdateInfo Info(string json){
        using(var input=new MemoryStream(Encoding.UTF8.GetBytes(json)))
            return ReleaseCheck.ParseInfo(input,CancellationToken.None);
    }
    static bool Fails<T>(Action action) where T:Exception{
        try{action();}
        catch(T){return true;}
        return false;
    }
    static void DownloadChecks(Action<bool,string> check){
        // Test the production stream verifier with an in-memory pattern. No
        // request is issued and no bytes are ever interpreted as executable.
        byte[] bytes=new byte[197315];
        for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)(i*13);
        string digest;
        using(var sha=SHA256.Create())digest=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        const string name="DunGlow-1.2.3-Win64.zip";
        const string url="https://github.com/DunDunDunbb/NightCity-Lucy/releases/download/v1.2.3/"+name;
        string asset="{\"name\":\""+name+"\",\"browser_download_url\":\""+url+"\",\"state\":\"uploaded\","+
            "\"size\":197315,\"digest\":\"sha256:"+digest.ToLowerInvariant()+"\"}";
        string format=Stable.TrimEnd('}')+",\"body\":\"# Title\\r\\n\\r\\n- **修复** `GIF` 边缘\\n[link](https://example.invalid/)\",\"assets\":[";
        string valid=format+"{\"name\":\"SHA256SUMS.txt\"},"+asset+"]}";
        var info=Info(valid);
        check(info.Available&&info.Version==new Version(1,2,3)&&info.Sha256==digest&&info.Size==bytes.Length,"stable asset and GitHub digest");
        check(info.Notes=="修复 GIF 边缘","text-only release notes");
        var longBody=Info(Stable.Insert(1,"\"body\":\"\\u202e"+new string('x',300)+"\","));
        check(longBody.Notes.Length<=96&&!longBody.Notes.Contains("\u202e"),"bounded excerpt, no direction override");
        check(!Info(Stable).Available&&Info(Stable).Notes=="","version still visible without a package");
        check(!Info(format+asset+","+asset+"]}").Available,"ambiguous assets");
        check(!Info(format+"]}").Available,"empty asset list");
        check(!Info(Stable.Insert(1,"\"assets\":{},")).Available,"bad asset list");
        check(!new UpdateInfo(info.Version,"","",1).Available&&
              !new UpdateInfo(info.Version,"",digest,ReleaseCheck.PackageLimit+1L).Available,"invalid metadata cannot start a download");
        check(Fails<InvalidDataException>(delegate{
            using(var source=new MemoryStream(new byte[]{0xff,0xfe,0xff}))ReleaseCheck.Parse(source);
        }),"invalid metadata encoding");
        foreach(string changed in new[]{
            asset.Replace(name+"\",\"browser","other.zip\",\"browser"),
            asset.Replace("DunGlow-1.2.3-Win64.zip","DunGlow-1.2.3-ARM64.zip"),
            asset.Replace(url,url+"?key=value"),asset.Replace(url,url+"#fragment"),
            asset.Replace("https://","http://"),asset.Replace("github.com","github.com.example.invalid"),
            asset.Replace("NightCity-Lucy","Other"),asset.Replace("/v1.2.3/","/v1.1.0/"),
            asset.Replace("browser_download_url","url"),asset.Replace("uploaded","pending"),
            asset.Replace("sha256:","md5:"),asset.Replace("digest","hash"),
            asset.Replace(digest.ToLowerInvariant(),new string('a',63)),
            asset.Replace(digest.ToLowerInvariant(),new string('g',64)),
            asset.Replace("197315","-1"),asset.Replace("197315","0"),asset.Replace("197315","268435457"),
            asset.Replace("197315","2.25"),asset.Replace("197315","\"197315\""),asset.Replace("size","unknown")
        })check(!Info(format+changed+"]}").Available,"reject unverifiable asset");
        check(Info(valid.Replace("197315","268435456")).Available,"exact 256 MiB maximum");
        const string point="https://release-assets.githubusercontent.com/github-production-release-asset/22/123?id=abc&key=%2B";
        check(ReleaseCheck.AssetRedirect(point).Host=="release-assets.githubusercontent.com","release object redirect");
        check(ReleaseCheck.AssetRedirect(point.Replace("release-assets.","objects.").Replace(".com/",".com:443/")).IsDefaultPort,"alternate release object host");
        foreach(string location in new[]{null,"","/local",point+"#bad",point.Replace("https:","http:"),
            point.Replace("https://","https://a:b@"),point.Replace("https://","https://@"),
            point.Replace(".com/",".com:444/"),point.Replace(".com/",".com.evil.invalid/"),
            point.Replace("release-assets.","another."),point.Replace("/github-production-release-asset/","/foo/"),
            point.Replace("/22/","/../"),point.Replace(".com/",".com\\evil/"),point.Replace(".com/",".com@evil.invalid/")})
            check(Fails<InvalidDataException>(delegate{ReleaseCheck.AssetRedirect(location);}),"reject redirect "+location);
        var none=CancellationToken.None;
        using(var output=new MemoryStream()){
            long progress=0;
            ReleaseCheck.CopyVerified(info,new MemoryStream(bytes),output,delegate(long n){
                check(n>progress&&n<=bytes.Length,"monotonic byte progress");progress=n;
            },none);
            check(progress==bytes.Length&&output.Length==bytes.Length,"verified complete transfer");
            using(var sha=SHA256.Create())check(BitConverter.ToString(sha.ComputeHash(output.ToArray())).Replace("-","")==digest,"output matches");
            check(Fails<ArgumentException>(delegate{ReleaseCheck.CopyVerified(info,new MemoryStream(bytes),output,null,none);})&&
                output.Length==bytes.Length,"existing data untouched");
        }
        byte[] altered=(byte[])bytes.Clone();altered[0]^=1;
        byte[] excess=new byte[bytes.Length+1];bytes.CopyTo(excess,0);
        foreach(var source in new[]{new MemoryStream(altered),new MemoryStream(excess),new MemoryStream(bytes,0,bytes.Length-1)}){
            using(source)using(var output=new MemoryStream()){
                bool complete=false;
                check(Fails<InvalidDataException>(delegate{
                    ReleaseCheck.CopyVerified(info,source,output,delegate(long n){complete=n==bytes.Length;},none);
                })&&!complete&&output.Length==0,"wrong digest, excess byte or truncation");
            }
        }
        using(var cancel=new CancellationTokenSource())
        using(var output=new MemoryStream()){
            check(Fails<OperationCanceledException>(delegate{
                ReleaseCheck.CopyVerified(info,new MemoryStream(bytes),output,delegate(long n){cancel.Cancel();},cancel.Token);
            })&&output.Length==0,"cancel in the middle of download");
            check(Fails<OperationCanceledException>(delegate{ReleaseCheck.Query(cancel.Token);}),"cancel before metadata request");
            check(Fails<OperationCanceledException>(delegate{ReleaseCheck.Download(info,output,null,cancel.Token);}),"cancel before package request");
            check(Fails<InvalidDataException>(delegate{ReleaseCheck.Download(Info(Stable),output,null,none);}),"missing asset blocks transfer");
        }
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
            "v-1.2.3","v1.2.3\\n"," v1.2.3","v１.2.3","v1000000.2.3","v1.1000000.3","v1.2.1000000",
            "v01.2.3","v1.02.3","v1.2.03"})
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
        DownloadChecks(check);
        return count;
    }
}
