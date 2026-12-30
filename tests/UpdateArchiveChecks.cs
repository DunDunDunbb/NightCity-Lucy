using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;

namespace NightCity.WelcomeDesk {
// Use the two just-built binaries as data. Everything else is synthetic, and
// the scratch directory is separate from both the package and user settings.
internal static class UpdateArchiveChecks {
    const string Host="DunGlow.exe",Player="Resources/Glide-Welcome.exe";
    static readonly string[] Data={
        "LICENSE","THIRD_PARTY_NOTICES.md","使用说明.txt","docs/DreamSkin-LICENSE.txt",
        "Resources/使用说明.txt","Resources/Ink-Stream.mp4","Resources/Studio.frames",
        "Resources/Fonts/round/Face.ttf","Resources/Fonts/round/OFL.txt","Resources/Fonts/round/source.txt",
        "Resources/Fonts/tech/Face.ttf","Resources/Fonts/tech/OFL.txt","Resources/Fonts/tech/source.txt",
        "预览/应用背景.html","Resources/Welcome.txt","Resources/Welcome.style","Resources/Welcome.font"
    };
    static readonly string[] Extras={
        "Resources/Wallpaper.ini","预览.mp4","预览/冰蓝飘雪-本地示例-1080p60.mp4","预览/应用背景设置示例.png"
    };
    static readonly byte[] Dummy={1,2,3};
    static int count;
    static void Check(bool pass,string what){
        if(!pass)throw new Exception("Update archive: "+what);
        count++;
    }
    static ZipArchiveEntry Add(ZipArchive zip,string name,byte[] bytes){
        var entry=zip.CreateEntry(name,CompressionLevel.NoCompression);
        using(var f=entry.Open())f.Write(bytes,0,bytes.Length);
        return entry;
    }
    static MemoryStream Pack(byte[] app,byte[] player,string omit=null,Action<ZipArchive> append=null){
        var data=new MemoryStream();
        using(var zip=new ZipArchive(data,ZipArchiveMode.Create,true)){
            Add(zip,"DunGlow/"+Host,app);
            Add(zip,"DunGlow/"+Player,player);
            foreach(string name in Data)if(name!=omit)Add(zip,"DunGlow/"+name,Dummy);
            if(append!=null)append(zip);
        }
        return data;
    }
    static void Reject(MemoryStream bytes,string folder,Version target,string what){
        bool rejected=false;
        using(bytes){
            try{UpdateArchive.Stage(bytes,folder,target,CancellationToken.None);}
            catch(InvalidDataException){rejected=true;}
        }
        Check(rejected&&Directory.GetFileSystemEntries(folder).Length==0,what);
    }
    static void ClearTestFiles(string folder){
        if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)throw new IOException("Unexpected test link");
        foreach(string file in Directory.GetFiles(folder))File.Delete(file);
        foreach(string sub in Directory.GetDirectories(folder)){
            ClearTestFiles(sub);
            Directory.Delete(sub,false);
        }
    }
    sealed class CancelOnWrite : MemoryStream {
        readonly CancellationTokenSource signal;
        readonly string file;
        internal CancelOnWrite(byte[] data,string output,CancellationTokenSource token):base(data,false){
            signal=token;file=output;
        }
        public override int Read(byte[] buffer,int offset,int count){
            if(File.Exists(file))signal.Cancel();
            return base.Read(buffer,offset,count);
        }
    }
    internal static int Run(){
        count=0;
        string source=Path.GetFullPath("app");
        string exe=Path.Combine(source,Host);
        var version=AssemblyName.GetAssemblyName(exe).Version;
        var tag=new Version(version.Major,version.Minor,version.Build);
        byte[] host=File.ReadAllBytes(exe),player=File.ReadAllBytes(Path.Combine(source,Player));
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"update-"+Path.GetRandomFileName());
        if(Directory.Exists(root)||File.Exists(root))throw new IOException("Test folder exists");
        Directory.CreateDirectory(root);
        try{
            using(var minimal=Pack(host,player)){
                var files=UpdateArchive.Stage(minimal,root,tag,CancellationToken.None);
                Check(minimal.CanRead&&files.Length==16,"three-part target, minimal distribution and stream ownership");
                foreach(string path in files)Check(path.IndexOf('/')<0&&!Path.IsPathRooted(path)&&
                    File.Exists(Path.Combine(root,path)),"local Windows path");
                Check(new FileInfo(Path.Combine(root,Host)).Length==host.Length&&
                    new FileInfo(Path.Combine(root,Player)).Length==player.Length,"both binaries intact");
                bool blocked=false;
                try{UpdateArchive.Stage(minimal,root,tag,CancellationToken.None);}
                catch(InvalidDataException){blocked=true;}
                Check(blocked&&new FileInfo(Path.Combine(root,Host)).Length==host.Length,"do not overwrite nonempty output");
                ClearTestFiles(root);
            }
            using(var full=Pack(host,player,null,delegate(ZipArchive zip){
                Add(zip,"DunGlow/",new byte[0]).ExternalAttributes=0x10;
                Add(zip,"DunGlow/Resources/",new byte[0]).ExternalAttributes=0x41ED0010;
                foreach(var extra in Extras)Add(zip,"DunGlow/"+extra,Dummy);
            })){
                var files=UpdateArchive.Stage(full,root,version,CancellationToken.None);
                Check(files.Length==19&&Array.IndexOf(files,@"预览\应用背景设置示例.png")>=0,"optional media and explicit directory entries");
                foreach(var name in new[]{"Welcome.txt","Welcome.font","Welcome.style","Wallpaper.ini"}){
                    string relative=@"Resources\"+name;
                    Check(!File.Exists(Path.Combine(root,relative))&&Array.IndexOf(files,relative)<0,"preserve "+name);
                }
                ClearTestFiles(root);
            }
            foreach(var name in new[]{"DunGlow/../test.txt","../DunGlow/test.txt",@"DunGlow\LICENSE",
                "DunGlow/LICENSE","DunGlow/license","DunGlow/Resources/run.cmd","DunGlow/Resources/Welcome.txt:other",
                "DunGlow/Resources/Welcome.txt.","DunGlow/Resources/Star.dismissed","DunGlow/other/","Other/file"})
                Reject(Pack(host,player,null,z=>Add(z,name,Dummy)),root,tag,"reject "+name);
            Reject(Pack(host,player,"Resources/Studio.frames",z=>Add(z,"DunGlow/预览.mp4",Dummy)),root,tag,"missing required asset");
            Reject(Pack(host,player,"LICENSE",z=>Add(z,"DunGlow/LICENSE",new byte[0])),root,tag,"empty required asset");
            Reject(Pack(host,player,null,z=>Add(z,"DunGlow/预览.mp4",Dummy).ExternalAttributes=unchecked((int)0xA1FF0000)),root,tag,"symlink");
            Reject(Pack(host,player,null,z=>Add(z,"DunGlow/docs/",new byte[0]).ExternalAttributes=0x410),root,tag,"directory reparse point");
            Reject(Pack(host,player,null,z=>Add(z,"DunGlow/Resources/Wallpaper.ini",new byte[65537])),root,tag,"size check on ignored preference");
            Reject(Pack(host,player),root,new Version(tag.Major,tag.Minor,tag.Build+1),"mismatched release");
            Reject(Pack(player,player),root,tag,"wrong main identity");
            Reject(Pack(host,host),root,tag,"wrong player identity");
            Reject(Pack(Dummy,player),root,tag,"non-managed host");
            var wrongMachine=(byte[])host.Clone();
            int machine=BitConverter.ToInt32(wrongMachine,60)+4;
            wrongMachine[machine]=0x4c;wrongMachine[machine+1]=1;
            Reject(Pack(wrongMachine,player),root,tag,"wrong processor architecture");
            var dll=(byte[])host.Clone();
            dll[BitConverter.ToInt32(dll,60)+23]|=0x20;
            Reject(Pack(dll,player),root,tag,"DLL with the correct assembly name and version");
            using(var broken=Pack(host,player)){
                broken.SetLength(broken.Length-1);
                Reject(broken,root,tag,"truncated archive");
            }
            using(var signal=new CancellationTokenSource())
            using(var original=Pack(host,player))
            using(var cancel=new CancelOnWrite(original.ToArray(),Path.Combine(root,Host),signal)){
                bool cancelled=false;
                try{UpdateArchive.Stage(cancel,root,tag,signal.Token);}
                catch(OperationCanceledException){cancelled=true;}
                Check(cancelled&&Directory.GetFileSystemEntries(root).Length==0,"mid-write cancellation cleans partial files");
            }
            Console.WriteLine("PASS "+count+" offline update archive checks");
            return count;
        }finally{
            ClearTestFiles(root);
            Directory.Delete(root,false);
        }
    }
}
}
