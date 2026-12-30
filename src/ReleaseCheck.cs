// User-initiated stable-release checks and verified downloads. Only the fixed
// GitHub repository is queried. This class never installs or executes files.
using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Windows.Data.Json;

// Desktop csc does not emit this attribute automatically. Let Windows negotiate
// HTTPS using the app's .NET 4.8 defaults instead of legacy CLR compatibility.
[assembly: TargetFramework(".NETFramework,Version=v4.8")]

namespace NightCity.WelcomeDesk {
internal sealed class UpdateInfo{
    internal readonly Version Version;
    internal readonly string Notes,Sha256;
    internal readonly long Size;
    internal bool Available {get{
        return Version!=null&&Version.Build>=0&&Version.Revision<0&&Size>0&&Size<=ReleaseCheck.PackageLimit&&
            Sha256!=null&&Regex.IsMatch(Sha256,@"\A[0-9A-F]{64}\z",RegexOptions.CultureInvariant);
    }}
    internal UpdateInfo(Version version,string notes,string digest,long size){
        Version=version;Notes=notes;Sha256=digest;Size=size;
    }
}
internal static class ReleaseCheck{
    const int ResponseLimit=256*1024;
    internal const int PackageLimit=256*1024*1024;
    const string Project="DunDunDunbb/NightCity-Lucy";
    internal const string Repository="https://github.com/"+Project;
    internal const string Releases=Repository+"/releases/latest";
    internal const string Api="https://api.github.com/repos/"+Project+"/releases/latest";
    internal static Version Current {get{
        var n=Assembly.GetExecutingAssembly().GetName().Version;
        return new Version(n.Major,n.Minor,Math.Max(0,n.Build));
    }}
    static string PackageName(Version version){return "DunGlow-"+version+"-Win64.zip";}
    static string DownloadPage(Version version){return Repository+"/releases/download/v"+version+"/"+PackageName(version);}
    static bool IsFalse(JsonObject release,string name){
        IJsonValue flag;
        return release.TryGetValue(name,out flag)&&flag.ValueType==JsonValueType.Boolean&&!flag.GetBoolean();
    }
    static string Text(JsonObject obj,string key){
        IJsonValue value;
        return obj.TryGetValue(key,out value)&&value.ValueType==JsonValueType.String?value.GetString():"";
    }
    // Display a bounded text excerpt only. No HTML/Markdown renderer or links.
    static string Summary(string body){
        var result=new StringBuilder();
        bool code=false;
        foreach(var raw in body.Substring(0,Math.Min(body.Length,4096)).Split('\n')){
            string line=raw.Trim();
            if(line.StartsWith("```",StringComparison.Ordinal)||line.StartsWith("~~~",StringComparison.Ordinal)){code=!code;continue;}
            if(code||line.Length==0||line[0]=='#'||line.IndexOf("://",StringComparison.Ordinal)>=0||
               line.IndexOf("www.",StringComparison.OrdinalIgnoreCase)>=0||line.Contains("<")||line.Contains("]("))continue;
            line=Regex.Replace(line,@"\A(?:[-+*>•]+|[0-9]{1,3}[.)])\s+","");
            line=Regex.Replace(line,@"[*`~#]","");
            line=Regex.Replace(line,@"[\p{Cf}\p{Cc}\p{Cs}]"," ");
            line=Regex.Replace(line,@"\s+"," ").Trim();
            if(line.Length==0)continue;
            if(result.Length>0)result.Append("  ·  ");
            result.Append(line);
            if(result.Length>=96)return result.Length==96?result.ToString():result.ToString(0,95).TrimEnd()+"…";
            if(result.Length>=42)break;
        }
        return result.ToString();
    }
    static UpdateInfo Metadata(JsonObject release,Version version){
        string notes=Summary(Text(release,"body"));
        var absent=new UpdateInfo(version,notes,"",0);
        IJsonValue list;
        if(!release.TryGetValue("assets",out list)||list.ValueType!=JsonValueType.Array)return absent;
        JsonObject asset=null;
        foreach(IJsonValue entry in list.GetArray()){
            if(entry.ValueType!=JsonValueType.Object)continue;
            var obj=entry.GetObject();
            if(Text(obj,"name")!=PackageName(version))continue;
            if(asset!=null)return absent;
            asset=obj;
        }
        if(asset==null||Text(asset,"browser_download_url")!=DownloadPage(version)||
           (asset.ContainsKey("state")&&Text(asset,"state")!="uploaded"))return absent;
        IJsonValue size;
        string digest=Text(asset,"digest");
        if(!Regex.IsMatch(digest,@"\Asha256:[0-9a-fA-F]{64}\z",RegexOptions.CultureInvariant)||
           !asset.TryGetValue("size",out size)||size.ValueType!=JsonValueType.Number)return absent;
        double bytes=size.GetNumber();
        if(bytes<1||bytes>PackageLimit||bytes!=Math.Truncate(bytes))return absent;
        return new UpdateInfo(version,notes,digest.Substring(7).ToUpperInvariant(),(long)bytes);
    }
    internal static UpdateInfo ParseInfo(Stream input,CancellationToken token){
        using(var bytes=new MemoryStream()){
            int n;var buf=new byte[8192];
            for(;;){
                token.ThrowIfCancellationRequested();
                n=input.Read(buf,0,Math.Min(buf.Length,ResponseLimit+1-(int)bytes.Length));
                if(n==0)break;
                if(bytes.Length+n>ResponseLimit)throw new InvalidDataException();
                bytes.Write(buf,0,n);
            }
            string json;
            try{json=new UTF8Encoding(false,true).GetString(bytes.GetBuffer(),0,(int)bytes.Length);}
            catch(DecoderFallbackException){throw new InvalidDataException("版本信息编码无效。");}
            JsonObject release;
            if(!JsonObject.TryParse(json,out release)||!IsFalse(release,"draft")||!IsFalse(release,"prerelease"))
                throw new InvalidDataException("没有可识别的正式版本。");
            string tag=Text(release,"tag_name");
            if(!Regex.IsMatch(tag,@"\Av[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}\z",RegexOptions.CultureInvariant))
                throw new InvalidDataException("没有可识别的正式版本。");
            var version=new Version(tag.Substring(1));
            if(tag!="v"+version)throw new InvalidDataException("版本号格式不规范。");
            token.ThrowIfCancellationRequested();
            return Metadata(release,version);
        }
    }
    internal static Version Parse(Stream input){return ParseInfo(input,CancellationToken.None).Version;}
    static HttpWebRequest Request(Uri url,bool metadata){
        var req=(HttpWebRequest)WebRequest.Create(url);
        req.AutomaticDecompression=metadata?(DecompressionMethods.GZip|DecompressionMethods.Deflate):DecompressionMethods.None;
        req.Timeout=metadata?10500:20000;req.ReadWriteTimeout=metadata?10500:30000;
        req.AllowAutoRedirect=false;req.PreAuthenticate=false;req.UseDefaultCredentials=false;req.Credentials=null;
        // Keep ordinary Windows proxy routing without sending a user's proxy
        // credentials. Do not mutate process-wide WebRequest settings.
        if(req.Proxy!=null&&req.Proxy.Credentials!=null){
            var route=req.Proxy.GetProxy(url);
            req.Proxy=route==null||route==url?null:new WebProxy(route,false);
        }
        req.CookieContainer=null;req.Method="GET";req.UserAgent="DunGlow-Desktop/"+Current;
        req.Accept=metadata?"application/vnd.github+json":"application/octet-stream";
        req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        return req;
    }
    static T Timed<T>(int seconds,CancellationToken token,Func<CancellationToken,T> run){
        token.ThrowIfCancellationRequested();
        using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){
            limit.CancelAfter(TimeSpan.FromSeconds(seconds));
            try{
                var result=run(limit.Token);
                limit.Token.ThrowIfCancellationRequested();
                return result;
            }catch(Exception e){
                var web=e as WebException;
                if(web!=null&&web.Response!=null)web.Response.Close();
                token.ThrowIfCancellationRequested();
                if(limit.IsCancellationRequested||(web!=null&&web.Status==WebExceptionStatus.Timeout))
                    throw new TimeoutException("连接 GitHub 超时，请稍后重试。");
                if(web!=null)throw new WebException("无法从 GitHub 获取更新，请稍后重试。");
                throw;
            }
        }
    }
    internal static UpdateInfo Query(CancellationToken token){
        return Timed(16,token,delegate(CancellationToken stop){
            var req=Request(new Uri(Api),true);
            using(stop.Register(req.Abort))
            using(var response=(HttpWebResponse)req.GetResponse()){
                if(response.StatusCode!=HttpStatusCode.OK)throw new WebException();
                using(var stream=response.GetResponseStream())return ParseInfo(stream,stop);
            }
        });
    }
    internal static Version Latest(){return Query(CancellationToken.None).Version;}
    // Initial URL is always built here. Only the exact HTTPS release-object
    // hosts used by GitHub may receive a subsequent anonymous GET.
    internal static Uri AssetRedirect(string location){
        Uri url;
        if(String.IsNullOrEmpty(location)||location.Length>8192||location.IndexOf('\\')>=0||
           !Regex.IsMatch(location,@"\Ahttps://(?:release-assets|objects)\.githubusercontent\.com(?::443)?/github-production-release-asset/[^\s#]+\z",
             RegexOptions.CultureInvariant|RegexOptions.IgnoreCase)||
           !Uri.TryCreate(location,UriKind.Absolute,out url)||url.Scheme!=Uri.UriSchemeHttps||!url.IsDefaultPort||
           url.UserInfo.Length!=0||url.Fragment.Length!=0||!url.AbsolutePath.StartsWith("/github-production-release-asset/",StringComparison.Ordinal)||
           (url.Host!="release-assets.githubusercontent.com"&&url.Host!="objects.githubusercontent.com"))
            throw new InvalidDataException("下载地址不属于受支持的 GitHub 发行附件。");
        return url;
    }
    static void Validate(UpdateInfo info,Stream output){
        if(info==null||!info.Available)
            throw new InvalidDataException("没有可验证的 Windows 更新包。");
        if(output==null||!output.CanWrite||(output.CanSeek&&(output.Length!=0||output.Position!=0)))
            throw new ArgumentException("请使用空的临时文件。","output");
    }
    internal static void CopyVerified(UpdateInfo info,Stream input,Stream output,Action<long> progress,CancellationToken token){
        token.ThrowIfCancellationRequested();
        Validate(info,output);
        try{
            var buffer=new byte[65536];
            long total=0,reported=0,step=Math.Max(65536,info.Size/200);
            using(var sha=SHA256.Create()){
                while(total<info.Size){
                    token.ThrowIfCancellationRequested();
                    int n=input.Read(buffer,0,(int)Math.Min(buffer.Length,info.Size-total));
                    if(n==0)throw new InvalidDataException("更新包下载不完整。");
                    token.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer,0,n,buffer,0);
                    output.Write(buffer,0,n);total+=n;
                    if(progress!=null&&total<info.Size&&total-reported>=step){progress(total);reported=total;}
                }
                token.ThrowIfCancellationRequested();
                if(input.ReadByte()!=-1)throw new InvalidDataException("更新包长度与发行信息不符。");
                sha.TransformFinalBlock(new byte[0],0,0);
                if(BitConverter.ToString(sha.Hash).Replace("-","")!=info.Sha256)
                    throw new InvalidDataException("更新包 SHA-256 校验失败。");
            }
            token.ThrowIfCancellationRequested();
            output.Flush();
            if(progress!=null)progress(total);
            token.ThrowIfCancellationRequested();
        }catch{
            if(output.CanSeek)try{output.SetLength(0);output.Position=0;}catch{}
            throw;
        }
    }
    internal static void Download(UpdateInfo info,Stream output,Action<long> progress,CancellationToken token){
        token.ThrowIfCancellationRequested();
        Validate(info,output);
        Timed(600,token,delegate(CancellationToken stop){
            var url=new Uri(DownloadPage(info.Version));
            for(int hops=0;hops<=3;hops++){
                stop.ThrowIfCancellationRequested();
                var req=Request(url,false);
                using(stop.Register(req.Abort))
                using(var response=(HttpWebResponse)req.GetResponse()){
                    int status=(int)response.StatusCode;
                    if(status==301||status==302||status==303||status==307||status==308){
                        url=AssetRedirect(response.Headers[HttpResponseHeader.Location]);
                        continue;
                    }
                    if(status!=200||response.ContentLength>=0&&response.ContentLength!=info.Size||
                       !String.IsNullOrEmpty(response.ContentEncoding)&&!String.Equals(response.ContentEncoding,"identity",StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("GitHub 返回的更新包不完整。");
                    using(var input=response.GetResponseStream())CopyVerified(info,input,output,progress,stop);
                    return true;
                }
            }
            throw new InvalidDataException("GitHub 下载重定向次数过多。");
        });
    }
    internal static string Describe(Version found,Version current){
        if(found>current)return "发现新版本  v"+found+"，点击检查更新可查看详情。";
        if(found.Equals(current))return "已是最新正式版  v"+current;
        return "当前版本领先于公开版  v"+found;
    }
}
}
