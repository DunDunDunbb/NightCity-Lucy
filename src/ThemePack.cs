using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Globalization;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace NightCity.WelcomeDesk {
internal static class ThemePack {
    const int MetaLimit=72*1024;
    const int FileLimit=360*1024*1024;
    const string Doc="theme.nct";
    static SortedDictionary<string,string> Assets(SceneProfile profile){
        var files=new SortedDictionary<string,string>(StringComparer.Ordinal);
        foreach(var a in profile.Library){
            files[a.Poster]=a.Folder;
            if(a.IsVideo)files[a.Movie]=a.Folder;
        }
        return files;
    }
    static void Check(Style s){
        s.Personal.Validate();WelcomeStore.Validate(s.Text);
        if(s.Visible&&!s.HasCaption||!Style.ValidFont(s.Font)||s.Scene=="custom"&&s.Background==null||
           Style.Parse(s.Write()).Write()!=s.Write())throw new InvalidDataException("请检查主题中的文字、字体和背景。");
    }
    static byte[] Manifest(Style src,bool shareInk){
        Style s=src.Copy();
        s.Quick=false; // Startup choices are per installation.
        if(!shareInk){
            s.Personal.Signature=null;s.Personal.UseInk=false;s.Personal.PairText=false;
            if(!s.HasCaption)s.Visible=false;
        }
        Check(s);
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m,SceneProfile.Utf,true)){
            w.Write(0x3154434E); // NCT1
            SceneProfile.Put(w,s.Write());SceneProfile.Put(w,s.Text);SceneProfile.Put(w,s.Font);
            w.Write(s.Personal.Encode());w.Flush();return m.ToArray();
        }
    }
    static Style Parse(byte[] bytes,string root){
        using(var data=new MemoryStream(bytes))using(var r=new BinaryReader(data,SceneProfile.Utf)){
            if(r.ReadInt32()!=0x3154434E)throw new InvalidDataException("无法识别此主题版本。");
            string flags=SceneProfile.Get(r);
            var s=Style.Parse(flags);s.Text=SceneProfile.Get(r);s.Font=SceneProfile.Get(r);
            if(s.Quick||s.Write()!=flags)throw new InvalidDataException("主题设置格式不正确。");
            s.Personal=SceneProfile.Decode(r.ReadBytes(SceneProfile.Limit+1),root);
            Check(s);return s;
        }
    }
    internal static void Export(string destination,Style source,bool includeSignature){
        if(!SceneLibrary.Local(destination)||!destination.EndsWith(".dunglow",StringComparison.OrdinalIgnoreCase))
            throw new ValidationError("请选择本地 .dunglow 文件。");
        var manifest=Manifest(source,includeSignature);
        var files=Assets(source.Personal);
        string folder=Path.GetDirectoryName(destination);
        SceneLibrary.DirectoryCheck(folder);
        string tmp=Path.Combine(folder,".theme-"+Guid.NewGuid().ToString("N")+".tmp");
        bool owned=false;
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                owned=true;
                using(var zip=new ZipArchive(stream,ZipArchiveMode.Create,true)){
                    using(var output=zip.CreateEntry(Doc,CompressionLevel.Optimal).Open())output.Write(manifest,0,manifest.Length);
                    foreach(var item in files){
                        SceneLibrary.Verify(item.Value,item.Key);
                        using(var file=File.OpenRead(Path.Combine(item.Value,item.Key)))
                        using(var output=zip.CreateEntry("assets/"+item.Key,CompressionLevel.NoCompression).Open())file.CopyTo(output);
                    }
                }
                stream.Flush(true);
            }
            if(!SceneAsset.SoundFile(tmp,FileLimit))throw new InvalidDataException("主题包超出大小上限。");
            if(File.Exists(destination)){
                if((File.GetAttributes(destination)&FileAttributes.ReparsePoint)!=0)throw new UnsafeLocation();
                File.Replace(tmp,destination,null);
            }else File.Move(tmp,destination);
            owned=false;
        }finally{if(owned)try{File.Delete(tmp);}catch{}}
    }
    internal static Style Import(string file,SceneLibrary library,bool quick){
        if(!SceneLibrary.Local(file)||!file.EndsWith(".dunglow",StringComparison.OrdinalIgnoreCase)||
           !SceneAsset.SoundFile(file,FileLimit))throw new InvalidDataException("请选择本机的 .dunglow 主题文件。");
        using(var input=File.OpenRead(file))using(var zip=new ZipArchive(input,ZipArchiveMode.Read)){
            if(zip.Entries.Count>1+2*SceneProfile.MaxScenes)throw new InvalidDataException("主题包含过多文件。");
            var meta=zip.GetEntry(Doc);
            if(meta==null||meta.Length<8||meta.Length>MetaLimit)throw new InvalidDataException("主题清单异常。");
            Style s;
            using(var stream=new BinaryReader(meta.Open())){
                var bytes=stream.ReadBytes(MetaLimit+1);if(bytes.Length!=meta.Length)throw new InvalidDataException();
                s=Parse(bytes,library.Scratch);
            }
            var files=Assets(s.Personal);
            if(zip.Entries.Count!=files.Count+1)throw new InvalidDataException("主题清单和素材数量不符。");
            // Never extract paths from an archive. Names are rebuilt from the
            // typed manifest. Every entry is length-, hash- and format-checked.
            foreach(var item in files){
                var e=zip.GetEntry("assets/"+item.Key);
                if(e==null)throw new InvalidDataException("背景素材缺失。");
                using(var stream=e.Open())library.Accept(stream,e.Length,item.Key);
            }
            for(int i=0;i<s.Personal.Library.Count;i++){
                var a=s.Personal.Library[i].At(library.Scratch);
                SceneLibrary.Inspect(a);s.Personal.Library[i]=a;
            }
            s.Quick=quick;return s;
        }
    }
    internal static Style Transfer(string path,SceneLibrary library,bool quick){
        if(!SceneLibrary.Local(path)||!String.Equals(Path.GetFileName(path),Style.FileName,StringComparison.OrdinalIgnoreCase))
            throw new ValidationError("请选择旧版 Resources 里的 Welcome.style 文件。");
        string dir=Path.GetDirectoryName(path);SceneLibrary.DirectoryCheck(dir);
        if(!SceneAsset.SoundFile(path,1024))throw new InvalidDataException("无法读取旧版设置。");
        var s=WelcomeStore.ReadForTransfer(dir);s.Quick=quick;
        Check(s);
        foreach(var item in Assets(s.Personal)){
            SceneLibrary.Verify(item.Value,item.Key);
            using(var stream=File.OpenRead(Path.Combine(item.Value,item.Key)))library.Accept(stream,stream.Length,item.Key);
        }
        for(int k=0;k<s.Personal.Library.Count;k++){
            var a=s.Personal.Library[k].At(library.Scratch);
            SceneLibrary.Inspect(a);s.Personal.Library[k]=a;
        }
        return s;
    }
}
}
