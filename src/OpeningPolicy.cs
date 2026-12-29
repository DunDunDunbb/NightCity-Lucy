// Only the completed, interactive playback writes this one local day/scene pair.
// The foreground player already holds the per-session playback mutex.
using System;
using System.Globalization;
using System.IO;
using System.Text;

internal sealed class OpeningPolicy {
    const string Name="Playback.state";
    const int Limit=96;
    string day="",previous="";
    static bool ValidKey(string key){
        return key=="ink"||key=="photo"||SceneAsset.IsAsset(key,".jpg")||SceneAsset.IsAsset(key,".mp4");
    }
    static bool ValidDay(string day){
        DateTime date;
        return DateTime.TryParseExact(day,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date);
    }
    internal static OpeningPolicy Read(string root){
        var p=new OpeningPolicy();
        string file=Path.Combine(root,Name);
        try{
            if(SceneAsset.SoundFile(file,Limit)){
                using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                    if(f.Length>Limit)return p;
                    using(var r=new StreamReader(f,Encoding.ASCII,false)){
                        string[] data=r.ReadToEnd().Split('|');
                        // Discard the entire record on corruption. Either feature can be off.
                        if(data.Length==2&&(data[0]==""||ValidDay(data[0]))&&(data[1]==""||ValidKey(data[1]))){
                            p.day=data[0];p.previous=data[1];
                        }
                    }
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return p;
    }
    static string Date(DateTime local){return local.ToString("yyyyMMdd",CultureInfo.InvariantCulture);}
    internal bool Due(SceneProfile profile,DateTime local){return !profile.Daily||Date(local)!=day;}
    internal Style Resolve(Style draft,DateTime local,Random random){
        var s=draft.Copy();s.PreviewPeriod=SceneProfile.Period(local);
        var prefs=s.Personal;
        if(prefs.Shuffle){
            var pool=prefs.Pool(true);
            if(pool.Count>1)pool.Remove(previous);
            if(pool.Count>0){
                string name=pool[random.Next(pool.Count)];
                if(name=="ink"||name=="photo")s.Scene=name;
                else {prefs.Active=name;s.Scene="custom";}
            }
        }
        if(s.Scene=="custom"&&(s.Background==null||!s.Background.Available()))s.Scene="ink";
        return s;
    }
    internal static bool SaveIfComplete(string root,Style choice,DateTime local,bool success){
        if(!success||(!choice.Personal.Daily&&!choice.Personal.Shuffle))return false;
        string key=choice.Background==null?choice.Scene:choice.Background.Key;
        if(!ValidKey(key))return false;
        string target=Path.Combine(root,Name);
        string tmp=Path.Combine(root,".day-"+Guid.NewGuid().ToString("N")+".tmp");
        bool own=false;
        try{
            for(var d=new DirectoryInfo(root);d!=null;d=d.Parent)
                if((d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
            byte[] value=Encoding.ASCII.GetBytes((choice.Personal.Daily?Date(local):"")+"|"+(choice.Personal.Shuffle?key:""));
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                own=true;f.Write(value,0,value.Length);f.Flush(true);
            }
            var existing=new FileInfo(target);
            if(existing.Exists){
                // A zero-byte state carries no history, but can be replaced on success.
                if(existing.Length>Limit||(existing.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)return false;
                File.Replace(tmp,target,null);
            }else File.Move(tmp,target);
            own=false;return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        finally{if(own)try{File.Delete(tmp);}catch{}}
    }
}
