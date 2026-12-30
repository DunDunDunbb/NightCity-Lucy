using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace NightCity.WelcomeDesk {
// The caller has already checked the download digest. Only stage a clean,
// complete distribution. No paths from the ZIP are used as output names.
internal static class UpdateArchive {
    const string Prefix="DunGlow/",Host="DunGlow.exe",Player="Resources/Glide-Welcome.exe";
    const long MiB=1024*1024,ZipLimit=256*MiB,TotalLimit=320*MiB;
    static readonly string[] Required={
        Host,Player,"LICENSE","THIRD_PARTY_NOTICES.md","使用说明.txt",
        "docs/DreamSkin-LICENSE.txt","Resources/使用说明.txt",
        "Resources/Ink-Stream.mp4","Resources/Studio.frames",
        "Resources/Fonts/round/Face.ttf","Resources/Fonts/round/OFL.txt","Resources/Fonts/round/source.txt",
        "Resources/Fonts/tech/Face.ttf","Resources/Fonts/tech/OFL.txt","Resources/Fonts/tech/source.txt",
        "预览/应用背景.html","Resources/Welcome.txt","Resources/Welcome.style","Resources/Welcome.font"
    };
    static readonly string[] Optional={
        "Resources/Wallpaper.ini","预览.mp4","预览/冰蓝飘雪-本地示例-1080p60.mp4","预览/应用背景设置示例.png"
    };
    static readonly string[] Folders={
        "","Resources/","Resources/Fonts/","Resources/Fonts/round/","Resources/Fonts/tech/","docs/","预览/"
    };
    static bool Personal(string name){
        return name=="Resources/Welcome.txt"||name=="Resources/Welcome.style"||
               name=="Resources/Welcome.font"||name=="Resources/Wallpaper.ini";
    }
    static long Limit(string name){
        if(Personal(name))return 64*1024;
        if(name==Host||name==Player)return 32*MiB;
        if(name.EndsWith(".mp4",StringComparison.Ordinal))return 128*MiB;
        if(name=="Resources/Studio.frames")return 96*MiB;
        if(name.EndsWith(".html",StringComparison.Ordinal)||name.EndsWith(".png",StringComparison.Ordinal)||
           name.EndsWith(".ttf",StringComparison.Ordinal))return 16*MiB;
        return MiB;
    }
    static InvalidDataException Invalid(){return new InvalidDataException("更新包的文件清单、内容或大小异常。");}
    // Bound the central directory before ZipArchive materializes all entries.
    // The Windows package is a single, ordinary ZIP32 file.
    static int CheckContainer(Stream file){
        if(file==null||!file.CanRead||!file.CanSeek||file.Length<22||file.Length>ZipLimit)throw Invalid();
        int size=(int)Math.Min(file.Length,65535+22);
        file.Position=file.Length-size;
        var tail=new byte[size];
        for(int offset=0;offset<size;){
            int n=file.Read(tail,offset,size-offset);
            if(n<=0)throw Invalid();
            offset+=n;
        }
        for(int i=size-22;i>=0;i--){
            if(tail[i]!=80||BitConverter.ToUInt32(tail,i)!=0x06054B50)continue;
            int count=BitConverter.ToUInt16(tail,i+10);
            long length=BitConverter.ToUInt32(tail,i+12),start=BitConverter.ToUInt32(tail,i+16);
            if(BitConverter.ToUInt16(tail,i+20)!=size-i-22||BitConverter.ToUInt32(tail,i+4)!=0||
               BitConverter.ToUInt16(tail,i+8)!=count||count<Required.Length||
               count>Required.Length+Optional.Length+Folders.Length||
               length<count*46||length>128*1024||start+length!=file.Length-size+i)throw Invalid();
            file.Position=0;
            return count;
        }
        throw Invalid();
    }
    static void CheckEntry(ZipArchiveEntry entry,bool directory){
        int flags=entry.ExternalAttributes,kind=(flags>>16)&0xF000;
        if((flags&0x440)!=0||(!directory&&(flags&0x10)!=0)||
           (kind!=0&&kind!=(directory?0x4000:0x8000)))throw Invalid();
        if(entry.Length<0||entry.CompressedLength<0||entry.CompressedLength>ZipLimit||
           (directory&&entry.Length!=0))throw Invalid();
    }
    static Dictionary<string,ZipArchiveEntry> Inspect(ZipArchive archive,int count,CancellationToken token){
        var entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(archive.Entries.Count!=count)throw Invalid();
        long total=0;
        foreach(var e in archive.Entries){
            token.ThrowIfCancellationRequested();
            if(!e.FullName.StartsWith(Prefix,StringComparison.Ordinal)||!seen.Add(e.FullName))throw Invalid();
            string name=e.FullName.Substring(Prefix.Length);
            bool folder=Array.IndexOf(Folders,name)>=0;
            CheckEntry(e,folder);
            if(folder)continue;
            if(Array.IndexOf(Required,name)<0&&Array.IndexOf(Optional,name)<0)throw Invalid();
            if(e.Length>Limit(name)||(!Personal(name)&&e.Length==0)||(total+=e.Length)>TotalLimit)throw Invalid();
            entries.Add(name,e);
        }
        foreach(string name in Required)if(!entries.ContainsKey(name))throw Invalid();
        return entries;
    }
    static void CheckFolder(string path){
        var folder=new DirectoryInfo(path);
        if(folder.Parent!=null)CheckFolder(folder.Parent.FullName);
        if(!folder.Exists||(folder.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("请使用本机普通目录暂存更新。");
    }
    static string EmptyFolder(string folder){
        if(String.IsNullOrEmpty(folder)||folder.Length<4||folder[1]!=':'||folder[2]!='\\'||
           folder.IndexOf(':',2)>=0)throw Invalid();
        string root=Path.GetFullPath(folder).TrimEnd('\\');
        if(root.Length<4||!String.Equals(root,folder.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))throw Invalid();
        var drive=new DriveInfo(root.Substring(0,3)).DriveType;
        if(drive!=DriveType.Fixed&&drive!=DriveType.Removable&&drive!=DriveType.Ram)throw Invalid();
        CheckFolder(root);
        using(var files=Directory.EnumerateFileSystemEntries(root).GetEnumerator())
            if(files.MoveNext())throw new InvalidDataException("更新暂存目录必须为空。");
        return root;
    }
    static string Copy(ZipArchiveEntry entry,Stream destination,byte[] buffer,CancellationToken token){
        using(var input=entry.Open())
        using(var sha=SHA256.Create()){
            long left=entry.Length;
            while(left>0){
                token.ThrowIfCancellationRequested();
                int n=input.Read(buffer,0,(int)Math.Min(left,buffer.Length));
                if(n<=0)throw Invalid();
                sha.TransformBlock(buffer,0,n,buffer,0);
                destination.Write(buffer,0,n);
                left-=n;
            }
            if(input.ReadByte()!=-1)throw Invalid();
            sha.TransformFinalBlock(new byte[0],0,0);
            return BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
        }
    }
    static void VerifyExe(string path,string name,Version target){
        // An identically named DLL can have valid assembly metadata. Require an
        // AMD64 PE32+ executable and retain the same file through the manifest check.
        using(var file=File.OpenRead(path))
        using(var header=new BinaryReader(file)){
            if(file.Length<64||header.ReadUInt16()!=0x5A4D)throw Invalid();
            file.Position=60;
            int pe=header.ReadInt32();
            if(pe<64||pe>file.Length-26)throw Invalid();
            file.Position=pe;
            if(header.ReadUInt32()!=0x4550||header.ReadUInt16()!=0x8664)throw Invalid();
            file.Position=pe+22;
            if((header.ReadUInt16()&0x2002)!=2||header.ReadUInt16()!=0x20B)throw Invalid();
            // GetAssemblyName reads the manifest without loading or running the assembly.
            AssemblyName identity;
            try{identity=AssemblyName.GetAssemblyName(path);}
            catch(BadImageFormatException){throw Invalid();}
            catch(FileLoadException){throw Invalid();}
            if(identity.ProcessorArchitecture!=ProcessorArchitecture.Amd64||
               !String.Equals(identity.Name,name,StringComparison.Ordinal))throw Invalid();
            if(target!=null&&identity.Version!=target)
                throw new InvalidDataException("更新包中的 DunGlow 版本与发布版本不一致。");
        }
    }
    static void Clean(List<string> created){
        for(int i=created.Count-1;i>=0;i--)try{
            string path=created[i];
            CheckFolder(Path.GetDirectoryName(path));
            var attrs=File.GetAttributes(path);
            if((attrs&FileAttributes.ReparsePoint)!=0)continue;
            if((attrs&FileAttributes.Directory)!=0)Directory.Delete(path,false);
            else File.Delete(path);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
    }
    internal static string[] Stage(Stream zip,string emptyDirectory,Version version,CancellationToken token){
        return Stage(zip,emptyDirectory,version,token,new Dictionary<string,string>());
    }
    internal static string[] Stage(Stream zip,string emptyDirectory,Version version,CancellationToken token,Dictionary<string,string> hashes){
        token.ThrowIfCancellationRequested();
        if(version==null||version.Build<0)throw Invalid();
        var target=new Version(version.Major,version.Minor,version.Build,Math.Max(0,version.Revision));
        string root=EmptyFolder(emptyDirectory);
        int count=CheckContainer(zip);
        var created=new List<string>();
        var files=new List<string>();
        try{
            using(var archive=new ZipArchive(zip,ZipArchiveMode.Read,true)){
                var entries=Inspect(archive,count,token);
                var buffer=new byte[65536];
                foreach(string folder in Folders){
                    if(folder=="")continue;
                    string dir=Path.Combine(root,folder.Replace('/','\\').TrimEnd('\\'));
                    CheckFolder(Path.GetDirectoryName(dir));
                    if(Directory.Exists(dir))throw Invalid();
                    Directory.CreateDirectory(dir);
                    created.Add(dir);
                    CheckFolder(dir);
                }
                foreach(var manifest in new[]{Required,Optional})foreach(string name in manifest){
                    token.ThrowIfCancellationRequested();
                    ZipArchiveEntry entry;
                    if(!entries.TryGetValue(name,out entry))continue;
                    if(Personal(name)){Copy(entry,Stream.Null,buffer,token);continue;}
                    string relative=name.Replace('/','\\'),path=Path.Combine(root,relative);
                    CheckFolder(Path.GetDirectoryName(path));
                    using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        created.Add(path);
                        hashes.Add(relative,Copy(entry,output,buffer,token));
                    }
                    if(name==Host)VerifyExe(path,"DunGlow",target);
                    if(name==Player)VerifyExe(path,"Glide-Welcome",null);
                    files.Add(relative);
                }
            }
            token.ThrowIfCancellationRequested();
            return files.ToArray();
        }catch{Clean(created);throw;}
    }
    internal static void Discard(string root){
        var files=new List<string>();
        foreach(string folder in Folders)files.Add(Path.Combine(root,folder.Replace('/','\\').TrimEnd('\\')).TrimEnd('\\'));
        foreach(var manifest in new[]{Required,Optional})foreach(string name in manifest)
            if(!Personal(name))files.Add(Path.Combine(root,name.Replace('/','\\')));
        Clean(files);
    }
}
}
