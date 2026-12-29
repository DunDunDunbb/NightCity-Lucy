using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NightCity.WelcomeDesk;

// Checks.Config creates a new TEST_HOST Resources directory for each run.
internal static class ThemeChecks {
    static int count;
    static void Check(bool ok,string name){
        if(!ok)throw new Exception("FAILED theme: "+name);
        count++;
    }
    static void Reject(Action action,string name){
        try{action();}
        catch(InvalidDataException){count++;return;}
        catch(ValidationError){count++;return;}
        catch(IOException){count++;return;}
        throw new Exception("NOT BLOCKED theme: "+name);
    }
    static Style Sample(string dir){
        const int w=64,h=40;
        var pixels=new byte[w*h*3];
        for(int i=0;i<pixels.Length;i++)pixels[i]=(byte)(i%251);
        var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgr24,null,pixels,w*3);
        var encoder=new JpegBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        string file=Path.Combine(dir,"背景.jpg");
        using(var f=File.Create(file))encoder.Save(f);
        var s=new Style{Text="  夜之城  ",Font="round",Scene="custom",Size=123,Tone=3,Mode="rise",Quick=true};
        var p=s.Personal;
        p.UseInk=p.PairText=p.Timed=p.Shuffle=p.Daily=true;
        p.Greetings[1]="下午好 ☀";p.Excluded.Add("ink");
        p.Signature=new Handwriting(new[]{
            new[]{new Handwriting.Sample(21,37,0),new Handwriting.Sample(317,440,81)},
            new[]{new Handwriting.Sample(523,113,126),new Handwriting.Sample(900,28,240)}
        });
        using(var library=new SceneLibrary(dir)){
            p.Add(library.ImportFile(file));
            return library.Persist(s);
        }
    }
    static byte[] Member(ZipArchive zip,string name){
        using(var stream=zip.GetEntry(name).Open())using(var buffer=new MemoryStream()){
            stream.CopyTo(buffer);return buffer.ToArray();
        }
    }
    static void Rewrite(ZipArchive zip,string oldName,string newName,Action<byte[]> edit){
        var data=Member(zip,oldName);
        zip.GetEntry(oldName).Delete();
        if(edit!=null)edit(data);
        using(var stream=zip.CreateEntry(newName).Open())stream.Write(data,0,data.Length);
    }
    static void InvalidPack(string source,string dir,Action<ZipArchive> edit,string label){
        string bad=Path.Combine(dir,"bad.dunglow");
        File.Copy(source,bad,true);
        using(var stream=File.Open(bad,FileMode.Open,FileAccess.ReadWrite))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Update))edit(zip);
        using(var library=new SceneLibrary(dir))Reject(()=>ThemePack.Import(bad,library,false),label);
    }
    static Style Package(string dir,Style source){
        string file=Path.Combine(dir,"分享.dunglow"),asset="assets/"+source.Background.Poster;
        var photo=File.ReadAllBytes(source.Background.StillPath);
        var original=source.Copy();
        ThemePack.Export(file,source,false);
        Check(source.Same(original),"export leaves sender unchanged");
        var clean=source.Copy();
        clean.Quick=clean.Personal.UseInk=clean.Personal.PairText=false;
        clean.Personal.Signature=null;
        using(var stream=File.OpenRead(file))using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            Check(zip.Entries.Count==2&&Member(zip,asset).SequenceEqual(photo),"only manifest and exact custom JPEG");
            // Check the bytes sent to another person, independently of any filtering on import.
            using(var meta=new BinaryReader(zip.GetEntry("theme.nct").Open())){
                meta.ReadInt32();
                Check(SceneProfile.Get(meta)==clean.Write(),"sender quick launch omitted");
                Check(SceneProfile.Get(meta)==clean.Text&&SceneProfile.Get(meta)==clean.Font,"caption and font");
                Check(meta.ReadBytes(SceneProfile.Limit+1).SequenceEqual(clean.Personal.Encode()),"no pen samples in archive");
            }
        }
        using(var library=new SceneLibrary(dir)){
            var received=ThemePack.Import(file,library,false);
            Check(received.Same(clean)&&received.Background.Folder==library.Scratch,"opt out and stage locally");
            Check(File.ReadAllBytes(received.Background.StillPath).SequenceEqual(photo),"JPEG round trip");
        }
        InvalidPack(file,dir,z=>Rewrite(z,asset,"../outside.jpg",null),"unexpected relative member");
        Check(!File.Exists(Path.Combine(dir,"outside.jpg")),"no file outside import staging");
        InvalidPack(file,dir,z=>z.CreateEntry("theme.nct"),"duplicate manifest");
        InvalidPack(file,dir,z=>z.GetEntry(asset).Delete(),"missing poster");
        InvalidPack(file,dir,z=>Rewrite(z,asset,asset,b=>b[b.Length/2]^=1),"changed JPEG content");
        InvalidPack(file,dir,z=>Rewrite(z,"theme.nct","theme.nct",b=>{
            // Flags are the first length-prefixed field after the format identifier.
            int offset=6+clean.Write().IndexOf("quick=0",StringComparison.Ordinal)+"quick=".Length;
            Check(b[offset]=='0',"fixture has neutral quick setting");
            b[offset]=(byte)'1';
        }),"theme cannot request quick launch");
        var before=File.ReadAllBytes(file);
        var missing=source.Copy();
        missing.Personal.Library[0]=source.Background.At(dir);
        Reject(()=>ThemePack.Export(file,missing,true),"export with unavailable poster");
        Check(File.ReadAllBytes(file).SequenceEqual(before),"failed export preserves previous package");
        var only=source.Copy();
        only.Text="";only.Personal.Timed=only.Personal.PairText=false;
        ThemePack.Export(file,only,false);
        using(var library=new SceneLibrary(dir)){
            var hidden=ThemePack.Import(file,library,true);
            Check(hidden.Quick&&!hidden.Visible&&hidden.Personal.Signature==null,"ink-only opt out hides empty caption");
        }
        var off=source.Copy();
        off.Personal.UseInk=off.Personal.PairText=false;
        ThemePack.Export(file,off,true);
        using(var library=new SceneLibrary(dir))
            Check(ThemePack.Import(file,library,true).Same(off),"explicit opt in retains inactive handwriting");
        ThemePack.Export(file,source,true);
        using(var library=new SceneLibrary(ShareHost.Root)){
            var imported=ThemePack.Import(file,library,false);
            var expected=source.Copy();expected.Quick=false;
            Check(imported.Same(expected),"opt in preserves stroke coordinates and timing, receiver controls launch");
            return library.Persist(imported);
        }
    }
    static void Backup(Style prior){
        var names=new[]{"Welcome.txt","Welcome.font",Style.FileName,SceneProfile.FileName};
        var bytes=new[]{SceneProfile.Utf.GetBytes(prior.Text),SceneProfile.Utf.GetBytes(prior.Font),
            SceneProfile.Utf.GetBytes(prior.Write()),prior.Personal.Encode()};
        for(int i=0;i<names.Length;i++)
            Check(File.ReadAllBytes(Path.Combine(ShareHost.Root,names[i]+".bak")).SequenceEqual(bytes[i]),"snapshot "+names[i]);
    }
    static void Settings(string dir,Style imported){
        Check(imported.Background.Available(),"persisted JPEG survives staging cleanup");
        WelcomeStore.Save(imported,WelcomeStore.Read());
        Check(WelcomeStore.Read().Same(imported),"imported theme saved intact");
        using(var library=new SceneLibrary(dir)){
            var moved=ThemePack.Transfer(Path.Combine(ShareHost.Root,Style.FileName),library,true);
            var expected=imported.Copy();expected.Quick=true;
            Check(moved.Same(expected)&&moved.Background.Folder==library.Scratch,"transfer retains whitespace and local launch choice");
            Check(File.ReadAllBytes(moved.Background.StillPath).SequenceEqual(File.ReadAllBytes(imported.Background.StillPath)),"migrated JPEG");
        }
        var next=new Style{Text="第二版",Font="tech",Quick=true};
        next.Personal.Greetings[0]="早安";
        WelcomeStore.Save(next,imported);Backup(imported);
        var last=next.Copy();last.Text="仅改文字";
        WelcomeStore.Save(last,next);Backup(next);
        WelcomeStore.Save(last,last);Backup(next);
        Reject(()=>WelcomeStore.Save(imported,next),"stale save");
        Check(WelcomeStore.Read().Same(last),"stale save leaves current settings unchanged");
        Backup(next);
        // Allow reads, but deny replacement of the second file after the first has changed.
        using(var held=File.OpenRead(Path.Combine(ShareHost.Root,"Welcome.font")))
            Reject(()=>WelcomeStore.Save(imported,last),"font in use during save");
        Check(WelcomeStore.Read().Same(last),"partial save rolled back");
        Backup(next);
        Check(!Directory.EnumerateFiles(ShareHost.Root,".welcome-*.tmp").Any(),"no staging file after rollback");
    }
    static void Legacy(string dir){
        var old=new Style{Text="  Welcome  ",Font="tech",Scene="photo",Quick=true};
        string flags=Path.Combine(dir,Style.FileName),font=Path.Combine(dir,"Welcome.font"),text=Path.Combine(dir,"Welcome.txt");
        File.WriteAllText(flags,old.Write(),SceneProfile.Utf);
        File.WriteAllText(font,old.Font,SceneProfile.Utf);
        using(var library=new SceneLibrary(dir)){
            Reject(()=>ThemePack.Transfer(flags,library,false),"missing welcome text");
            File.WriteAllText(text,old.Text,SceneProfile.Utf);
            File.Delete(font);
            Reject(()=>ThemePack.Transfer(flags,library,false),"missing font");
            File.WriteAllText(font,"invalid",SceneProfile.Utf);
            Reject(()=>ThemePack.Transfer(flags,library,false),"invalid font");
            File.WriteAllText(font,old.Font,SceneProfile.Utf);
            old.Quick=false;
            Check(ThemePack.Transfer(flags,library,false).Same(old),"legacy profile optional, whitespace retained");
            File.WriteAllText(flags,"invalid",SceneProfile.Utf);
            Reject(()=>ThemePack.Transfer(flags,library,false),"invalid style");
            File.WriteAllText(flags,old.Write(),SceneProfile.Utf);
            File.WriteAllBytes(Path.Combine(dir,SceneProfile.FileName),new byte[]{1,2,3,4});
            Reject(()=>ThemePack.Transfer(flags,library,false),"corrupt profile");
        }
    }
    internal static int Run(){
        count=0;
        var dir=Directory.CreateDirectory(Path.Combine(ShareHost.Root,Path.GetRandomFileName())).FullName;
        var source=Sample(dir);
        var imported=Package(dir,source);
        Settings(dir,imported);Legacy(dir);
        Check(!Directory.EnumerateDirectories(dir,".studio-*").Any()&&!Directory.EnumerateFiles(dir,"*.tmp").Any(),"scratch cleanup");
        Console.WriteLine("PASS "+count+" offline theme, transfer and backup checks.");
        return count;
    }
}
