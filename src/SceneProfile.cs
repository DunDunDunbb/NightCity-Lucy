// Bounded, versioned preferences shared by the launcher and the player.
// There are no deserialized objects, shell commands or user-supplied paths.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

internal sealed class Handwriting {
    internal const int MaxStrokes=72, MaxPoints=6000, Width=720, Height=210;
    internal struct Sample {
        internal readonly int X,Y,T;
        internal Sample(int x,int y,int ms){X=x;Y=y;T=ms;}
    }
    internal readonly Sample[][] Lines;
    internal readonly int Count,Duration;
    internal Handwriting(IList<Sample[]> paths){
        if(paths==null||paths.Count==0||paths.Count>MaxStrokes)throw new InvalidDataException("签名笔画数无效。");
        Lines=new Sample[paths.Count][];
        int last=-1,n=0;
        for(int k=0;k<paths.Count;k++){
            var row=paths[k];
            if(row==null||row.Length<1||row.Length>MaxPoints-n)throw new InvalidDataException("签名采样点过多。");
            Lines[k]=(Sample[])row.Clone();
            foreach(var p in row){
                if(p.X<0||p.Y<0||p.X>Width*10||p.Y>Height*10||p.T<0||p.T<last||p.T>180000)
                    throw new InvalidDataException("签名数据损坏。");
                last=p.T;
            }
            n+=row.Length;
        }
        Count=n;Duration=last;
    }
    internal void Write(BinaryWriter b){
        b.Write((byte)Lines.Length);
        foreach(var stroke in Lines){
            b.Write((ushort)stroke.Length);
            foreach(var p in stroke){b.Write((ushort)p.X);b.Write((ushort)p.Y);b.Write(p.T);}
        }
    }
    internal static Handwriting Read(BinaryReader r){
        int n=r.ReadByte(),count=0;
        if(n==0)return null;
        if(n>MaxStrokes)throw new InvalidDataException();
        var paths=new Sample[n][];
        for(int i=0;i<n;i++){
            int size=r.ReadUInt16();
            if(size==0||size>MaxPoints-count)throw new InvalidDataException();
            var row=new Sample[size];count+=size;
            for(int j=0;j<size;j++)row[j]=new Sample(r.ReadUInt16(),r.ReadUInt16(),r.ReadInt32());
            paths[i]=row;
        }
        return new Handwriting(paths);
    }
}

internal sealed class SceneAsset {
    internal readonly string Poster,Movie,Folder;
    internal readonly int W,H;
    internal string Key { get{return IsVideo?Movie:Poster;} }
    internal bool IsVideo {get{return Movie.Length!=0;}}
    internal string StillPath {get{return Path.Combine(Folder,Poster);}}
    internal string ClipPath {get{return IsVideo?Path.Combine(Folder,Movie):null;}}
    internal static bool IsAsset(string name,string suffix){
        return name!=null&&name.Length==68&&name.EndsWith(suffix,StringComparison.Ordinal)&&
               Regex.IsMatch(name.Substring(0,64),@"\A[0-9a-f]{64}\z",RegexOptions.CultureInvariant);
    }
    internal SceneAsset(string folder,string photo,string clip,int w,int h){
        if(!IsAsset(photo,".jpg")||clip==null||clip.Length>0&&!IsAsset(clip,".mp4")||
           w<8||h<8||w>3840||h>3840||w*h>3840*2160)throw new InvalidDataException("背景格式无效。");
        Folder=folder;Poster=photo;Movie=clip;W=w;H=h;
    }
    internal SceneAsset At(string folder){return new SceneAsset(folder,Poster,Movie,W,H);}
    internal bool Available(){
        try{
            return (File.GetAttributes(Folder)&FileAttributes.ReparsePoint)==0&&
                SoundFile(StillPath,SceneProfile.PhotoLimit)&&(!IsVideo||SoundFile(ClipPath,SceneProfile.ClipLimit));
        }catch{return false;}
    }
    internal static bool SoundFile(string file,int max){
        var f=new FileInfo(file);
        return f.Exists&&f.Length>0&&f.Length<=max&&(f.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Directory))==0;
    }
}

internal sealed class SceneProfile{
    internal const int Limit=65536, PhotoLimit=16*1024*1024, ClipLimit=40*1024*1024, MaxScenes=6;
    internal const string FileName="Welcome.profile", AssetFolder="Scenes";
    internal static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    internal string[] Greetings={"早上好 ：）","午安 ：）","晚上好 ：）","夜深了，早点休息"};
    internal bool Timed,Shuffle,Daily,UseInk,PairText;
    internal Handwriting Signature;
    internal List<SceneAsset> Library=new List<SceneAsset>();
    internal HashSet<string> Excluded=new HashSet<string>(StringComparer.Ordinal);
    internal string Active="";
    internal SceneProfile Copy(){
        var c=(SceneProfile)MemberwiseClone();
        c.Greetings=(string[])Greetings.Clone();c.Library=new List<SceneAsset>(Library);
        c.Excluded=new HashSet<string>(Excluded,StringComparer.Ordinal);return c;
    }
    internal static int Period(DateTime t){
        int h=t.Hour;
        return h<5||h>=23?3:h<11?0:h<17?1:2;
    }
    internal SceneAsset Find(string key){
        foreach(var a in Library)if(a.Key==key)return a;
        return null;
    }
    internal void Add(SceneAsset asset){
        if(Find(asset.Key)==null){
            if(Library.Count>=MaxScenes)throw new InvalidDataException("最多可添加 6 个背景，请先移除一个。");
            Library.Add(asset);
        }
        Active=asset.Key;
    }
    internal void Remove(SceneAsset asset){
        Library.Remove(asset);Excluded.Remove(asset.Key);
        if(Active==asset.Key)Active=Library.Count==0?"":Library[0].Key;
        if(Pool(false).Count<2)Shuffle=false;
    }
    internal List<string> Pool(bool checkFiles){
        var keys=new List<string>();
        if(!Excluded.Contains("ink"))keys.Add("ink");
        if(!Excluded.Contains("photo"))keys.Add("photo");
        foreach(var a in Library)if(!Excluded.Contains(a.Key)&&(!checkFiles||a.Available()))keys.Add(a.Key);
        return keys;
    }
    internal static void Put(BinaryWriter b,string s){
        var data=Utf.GetBytes(s);
        if(data.Length>1024)throw new InvalidDataException();
        b.Write((ushort)data.Length);b.Write(data);
    }
    internal static string Get(BinaryReader b){
        int n=b.ReadUInt16();if(n>1024)throw new InvalidDataException();
        var data=b.ReadBytes(n);if(data.Length!=n)throw new EndOfStreamException();
        return Utf.GetString(data);
    }
    internal void Validate(){
        if(Signature==null&&UseInk)throw new InvalidDataException("请先写下签名。");
        if(Active!=""&&Find(Active)==null||Library.Count>MaxScenes)throw new InvalidDataException("选择的背景不存在。");
        if(Shuffle&&Pool(false).Count<2)throw new InvalidDataException("随机播放至少需要两个背景。");
        foreach(string s in Greetings)if(!WelcomeText.Accepts(s)||String.IsNullOrWhiteSpace(s))
            throw new InvalidDataException("每个时段都需填写 1 至 40 个字符。");
    }
    internal byte[] Encode(){
        using(var m=new MemoryStream())using(var w=new BinaryWriter(m,Utf,true)){
            w.Write(0x314C434E); // NCL1
            w.Write((byte)((Timed?1:0)|(Shuffle?2:0)|(Daily?4:0)|(UseInk?8:0)|(PairText?16:0)));
            foreach(var s in Greetings)Put(w,s);
            if(Signature!=null)Signature.Write(w);else w.Write((byte)0);
            Put(w,Active);w.Write(Excluded.Contains("ink"));w.Write(Excluded.Contains("photo"));
            w.Write((byte)Library.Count);
            foreach(var a in Library){
                Put(w,a.Poster);Put(w,a.Movie);w.Write((ushort)a.W);w.Write((ushort)a.H);
                w.Write(Excluded.Contains(a.Key));
            }
            w.Flush();if(m.Length>Limit)throw new InvalidDataException("个性化设置过大。");
            return m.ToArray();
        }
    }
    internal static SceneProfile Decode(byte[] data,string root){
        var value=new SceneProfile();
        if(data==null)return value;
        if(data.Length>Limit)throw new InvalidDataException();
        string folder=Path.Combine(root,AssetFolder);
        using(var m=new MemoryStream(data))using(var b=new BinaryReader(m,Utf)){
            if(b.ReadInt32()!=0x314C434E)throw new InvalidDataException("无法识别的设置版本。");
            int flags=b.ReadByte();if(flags>31)throw new InvalidDataException();
            value.Timed=(flags&1)!=0;value.Shuffle=(flags&2)!=0;value.Daily=(flags&4)!=0;
            value.UseInk=(flags&8)!=0;value.PairText=(flags&16)!=0;
            for(int i=0;i<4;i++)value.Greetings[i]=Get(b);
            value.Signature=Handwriting.Read(b);
            value.Active=Get(b);
            if(b.ReadBoolean())value.Excluded.Add("ink");
            if(b.ReadBoolean())value.Excluded.Add("photo");
            int count=b.ReadByte();if(count>MaxScenes)throw new InvalidDataException();
            for(int i=0;i<count;i++){
                var a=new SceneAsset(folder,Get(b),Get(b),b.ReadUInt16(),b.ReadUInt16());
                if(value.Find(a.Key)!=null)throw new InvalidDataException();
                value.Library.Add(a);
                if(b.ReadBoolean())value.Excluded.Add(a.Key);
            }
            if(m.Position!=m.Length)throw new InvalidDataException();
            value.Validate();
            return value;
        }
    }
    internal bool Same(SceneProfile other){
        if(other==null||Timed!=other.Timed||Shuffle!=other.Shuffle||Daily!=other.Daily||
           UseInk!=other.UseInk||PairText!=other.PairText||Active!=other.Active||Library.Count!=other.Library.Count||
           !Excluded.SetEquals(other.Excluded))return false;
        for(int i=0;i<4;i++)if(Greetings[i]!=other.Greetings[i])return false;
        for(int i=0;i<Library.Count;i++){
            var a=Library[i];var b=other.Library[i];
            if(a.Key!=b.Key||a.Poster!=b.Poster||a.W!=b.W||a.H!=b.H)return false;
        }
        if(Signature==other.Signature)return true;
        if(Signature==null||other.Signature==null||Signature.Count!=other.Signature.Count)return false;
        return System.Linq.Enumerable.SequenceEqual(Encode(),other.Encode());
    }
    internal static SceneProfile Read(string dir){
        string path=Path.Combine(dir,FileName);
        try{
            if(SceneAsset.SoundFile(path,Limit)){
                using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete))
                using(var b=new BinaryReader(f))return Decode(b.ReadBytes(Limit+1),dir);
            }
        }catch{}
        return new SceneProfile();
    }
}
