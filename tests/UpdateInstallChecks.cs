#if TEST_HOST
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace NightCity.WelcomeDesk {
// Exercise the actual prepare, file swap and rollback code using an isolated
// fake installation. No app activation, shell, watcher, network or login items.
internal static class UpdateInstallChecks {
    const string Host="DunGlow.exe",Player=@"Resources\Glide-Welcome.exe";
    static readonly string[] Personal={
        @"Resources\Welcome.txt",@"Resources\Welcome.font",@"Resources\Welcome.style",@"Resources\Wallpaper.ini"
    };
    static readonly string[] Data={
        "LICENSE","THIRD_PARTY_NOTICES.md","使用说明.txt",@"docs\DreamSkin-LICENSE.txt",
        @"Resources\使用说明.txt",@"Resources\Ink-Stream.mp4",@"Resources\Studio.frames",
        @"Resources\Fonts\round\Face.ttf",@"Resources\Fonts\round\OFL.txt",@"Resources\Fonts\round\source.txt",
        @"Resources\Fonts\tech\Face.ttf",@"Resources\Fonts\tech\OFL.txt",@"Resources\Fonts\tech\source.txt",
        @"预览\应用背景.html",@"预览\应用背景设置示例.png"
    };
    static int count;
    static void Check(bool pass,string name){
        if(!pass)throw new Exception("Install transaction: "+name);
        count++;
    }
    static string Digest(byte[] data){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
    }
    static byte[] Entry(string name){return Encoding.UTF8.GetBytes("new distribution "+name);}
    static byte[] Build(string source,Dictionary<string,string> expected){
        using(var data=new MemoryStream()){
            using(var zip=new ZipArchive(data,ZipArchiveMode.Create,true)){
                foreach(var group in new[]{new[]{Host,Player},Data,Personal})foreach(string relative in group){
                    var bytes=relative==Host||relative==Player?File.ReadAllBytes(Path.Combine(source,relative)):Entry(relative);
                    string member=@"DunGlow\"+relative;
                    using(var output=zip.CreateEntry(member.Replace('\\','/'),CompressionLevel.NoCompression).Open())
                        output.Write(bytes,0,bytes.Length);
                    if(Array.IndexOf(Personal,relative)>=0)continue;
                    expected[member]=Digest(bytes);
                    for(string dir=Path.GetDirectoryName(member);!String.IsNullOrEmpty(dir);dir=Path.GetDirectoryName(dir))
                        expected[dir]="directory";
                }
            }
            return data.ToArray();
        }
    }
    static void Ordinary(string folder){
        if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unexpected test link");
    }
    static void Inspect(string folder,string prefix,Dictionary<string,string> snapshot){
        Ordinary(folder);
        foreach(string file in Directory.GetFiles(folder)){
            Ordinary(file);
            snapshot.Add(prefix+Path.GetFileName(file),Digest(File.ReadAllBytes(file)));
        }
        foreach(string child in Directory.GetDirectories(folder)){
            string key=prefix+Path.GetFileName(child);
            snapshot.Add(key,"directory");
            Inspect(child,key+"\\",snapshot);
        }
    }
    static Dictionary<string,string> Snapshot(string folder){
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        Inspect(folder,"",result);
        return result;
    }
    static void Compare(string home,Dictionary<string,string> expected,string label){
        var actual=Snapshot(home);
        Check(actual.Count==expected.Count,label+" no extra files, empty folders or transaction remnants");
        foreach(var pair in expected){
            string value;
            Check(actual.TryGetValue(pair.Key,out value)&&pair.Value==value,label+" "+pair.Key);
        }
    }
    static void Clear(string folder){
        Ordinary(folder);
        foreach(var file in Directory.GetFiles(folder)){Ordinary(file);File.Delete(file);}
        foreach(var child in Directory.GetDirectories(folder))Clear(child);
        Directory.Delete(folder,false);
    }
    static void Seed(string home,string root){
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(home,"sibling.txt"),"outside the installation");
        foreach(var group in new[]{Personal,new[]{Host,Player,"LICENSE",@"Resources\Studio.frames",
            @"Resources\Ink-Stream.mp4",@"Resources\Fonts\tech\Face.ttf",@"Resources\Star.dismissed",
            @"Resources\Welcome.style.bak",@"Resources\Scenes\自选图片.png",@"个人主题\旧主题.dunglow"}})
            foreach(string relative in group){
                string file=Path.Combine(root,relative);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file,"original file "+relative);
            }
        Directory.CreateDirectory(Path.Combine(root,"keep-empty"));
    }
    static void Refuse(Action action,string label){
        bool failed=false;
        try{action();}
        catch(InvalidDataException){failed=true;}
        catch(IOException){failed=true;}
        catch(InvalidOperationException){failed=true;}
        catch(UnauthorizedAccessException){failed=true;}
        catch(ArgumentException){failed=true;}
        Check(failed,label);
    }
    static UpdateInstaller Prepare(string root,Version current,UpdateInfo release,byte[] data){
        using(var input=new MemoryStream(data,false))
            return UpdateInstaller.PrepareTest(root,current,release,input,CancellationToken.None);
    }
    sealed class StopReading : MemoryStream {
        readonly CancellationTokenSource cancel;
        internal StopReading(byte[] bytes,CancellationTokenSource stop):base(bytes,false){cancel=stop;}
        public override int Read(byte[] buffer,int offset,int length){
            int n=base.Read(buffer,offset,length);
            if(n>0)cancel.Cancel();
            return n;
        }
    }
    internal static int Run(){
        count=0;
        string source=Path.GetFullPath("app");
        var exeVersion=AssemblyName.GetAssemblyName(Path.Combine(source,Host)).Version;
        var tag=new Version(exeVersion.Major,exeVersion.Minor,exeVersion.Build);
        var newer=new Version(tag.Major,tag.Minor,tag.Build+1);
        var current=new Version(0,0,0);
        string basePath=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        string home=Path.Combine(basePath,"update-test-"+Path.GetRandomFileName());
        string root=Path.Combine(home,"DunGlow");
        if(Directory.Exists(home)||File.Exists(home))throw new IOException("Test path already exists");
        Directory.CreateDirectory(home);
        try{
            Seed(home,root);
            var original=Snapshot(home);
            var expected=new Dictionary<string,string>(original,StringComparer.Ordinal);
            byte[] archive=Build(source,expected);
            var info=new UpdateInfo(tag,"offline test",Digest(archive),archive.Length);
            Check(info.Available&&tag>current,"fixture is an upgrade");
            foreach(var installed in new[]{tag,newer}){
                Refuse(delegate{using(Prepare(root,installed,info,archive)){};},"reject same or older release");
                Compare(home,original,"version refused");
            }
            var badHash=new UpdateInfo(tag,"offline test",new string('0',64),archive.Length);
            var wrongTag=new UpdateInfo(newer,"offline test",info.Sha256,archive.Length);
            foreach(var broken in new[]{badHash,wrongTag}){
                Refuse(delegate{using(Prepare(root,current,broken,archive)){};},"reject bad hash or manifest version");
                Compare(home,original,"unverified package");
            }
            using(var stop=new CancellationTokenSource())
            using(var input=new StopReading(archive,stop)){
                bool cancelled=false;
                try{using(UpdateInstaller.PrepareTest(root,current,info,input,stop.Token)){};}
                catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&stop.IsCancellationRequested,"mid-download cancellation");
            }
            Compare(home,original,"cancelled");
            using(Prepare(root,current,info,archive)){}
            Compare(home,original,"abandoned before install");
            bool checkedLocked=false;
            using(var pending=Prepare(root,current,info,archive))
            using(var busy=File.Open(Path.Combine(root,@"Resources\Studio.frames"),FileMode.Open,FileAccess.Read,FileShare.Read)){
                Refuse(delegate{pending.InstallTest(delegate{checkedLocked=true;return true;});},"blocked destination must roll back");
            }
            Check(!checkedLocked,"failure before validation");
            Compare(home,original,"locked file");
            foreach(bool throwing in new[]{false,true}){
                int validations=0;
                bool swapped=false;
                using(var pending=Prepare(root,current,info,archive)){
                    Refuse(delegate{
                        pending.InstallTest(delegate{
                            validations++;
                            swapped=Digest(File.ReadAllBytes(Path.Combine(root,Host)))==expected[@"DunGlow\"+Host]&&
                                    Digest(File.ReadAllBytes(Path.Combine(root,Player)))==expected[@"DunGlow\"+Player]&&
                                    File.Exists(Path.Combine(root,@"预览\应用背景.html"));
                            if(throwing)throw new InvalidOperationException("Synthetic post-install failure");
                            return false;
                        });
                    },"post-install check failure");
                }
                Check(validations==1&&swapped,"the validation failure occurred after replacement");
                Compare(home,original,throwing?"validation exception":"invalid installation");
            }
            int accepted=0;
            using(var pending=Prepare(root,current,info,archive)){
                pending.InstallTest(delegate{accepted++;return true;});
            }
            Check(accepted==1,"single successful verification");
            Compare(home,expected,"new files plus original settings and user assets");
            Console.WriteLine("PASS "+count+" isolated update install and rollback checks");
            return count;
        }finally{
            if(Path.GetDirectoryName(home).TrimEnd('\\')!=basePath.TrimEnd('\\'))throw new IOException("Unexpected scratch path");
            Clear(home);
        }
    }
}
}
#endif
