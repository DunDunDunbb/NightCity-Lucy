// Import on a worker thread. Keep only a short, muted local video and a poster.
// Every filename on disk is generated locally. A theme can only name content hashes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using FileAttributes=System.IO.FileAttributes;
using Windows.Storage.Streams;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NightCity.WelcomeDesk {
internal sealed class SceneLibrary:IDisposable {
    readonly string root;
    readonly string temp;
    readonly HashSet<string> mine=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal SceneLibrary(string baseFolder){
        root=Path.GetFullPath(baseFolder);
        temp=Path.Combine(root,".studio-"+Guid.NewGuid().ToString("N"));
    }
    internal string Scratch {get{DirectoryCheck(root);Directory.CreateDirectory(temp);DirectoryCheck(temp);return temp;}}
    internal static void DirectoryCheck(string folder){
        for(var d=new DirectoryInfo(folder);d!=null;d=d.Parent)
            if(!d.Exists||(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new UnsafeLocation();
    }
    internal static bool Local(string path){
        return !String.IsNullOrEmpty(path)&&Path.IsPathRooted(path)&&path.Length>=3&&path[1]==':'&&
            path.IndexOf(':',2)<0&&!new Uri(Path.GetFullPath(path)).IsUnc;
    }
    static void RequireLocal(string path){
        if(!Local(path))throw new ValidationError("请先将素材保存到本地磁盘。");
        var f=new FileInfo(path);
        if(!f.Exists||f.Length==0||(f.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("请使用本机普通文件。");
    }
    internal static string Digest(string file){
        using(var f=File.OpenRead(file))using(var a=new SHA256Cng())
            return BitConverter.ToString(a.ComputeHash(f)).Replace("-","").ToLowerInvariant();
    }
    internal static void Verify(string folder,string name){
        bool video=SceneAsset.IsAsset(name,".mp4");
        if(!video&&!SceneAsset.IsAsset(name,".jpg"))throw new InvalidDataException();
        DirectoryCheck(folder);
        string path=Path.Combine(folder,name);
        if(!SceneAsset.SoundFile(path,video?SceneProfile.ClipLimit:SceneProfile.PhotoLimit)||
           !String.Equals(Digest(path),name.Substring(0,64),StringComparison.Ordinal))throw new InvalidDataException("背景文件有变化，请重新导入。");
    }
    string Collect(string file,string ext){
        string name=Digest(file)+ext;
        string target=Path.Combine(Scratch,name);
        if(File.Exists(target))Verify(temp,name);
        else {File.Move(file,target);mine.Remove(file);mine.Add(target);}
        return name;
    }
    internal string Accept(Stream input,long expected,string name){
        bool mp4=SceneAsset.IsAsset(name,".mp4");
        if(!mp4&&!SceneAsset.IsAsset(name,".jpg")||expected<8||expected>(mp4?SceneProfile.ClipLimit:SceneProfile.PhotoLimit))
            throw new InvalidDataException("主题素材大小异常。");
        string part=Path.Combine(Scratch,Guid.NewGuid().ToString("N")+".part");
        using(var output=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            mine.Add(part);
            byte[] buf=new byte[65536];int n;long total=0;
            while((n=input.Read(buf,0,buf.Length))>0){
                total+=n;if(total>expected)throw new InvalidDataException();
                output.Write(buf,0,n);
            }
            if(total!=expected)throw new InvalidDataException();
        }
        if(Digest(part)!=name.Substring(0,64))throw new InvalidDataException("素材与主题清单不一致。");
        return Collect(part,mp4?".mp4":".jpg");
    }
    static BitmapSource Normalize(BitmapSource image,int orientation){
        var rotation=new TransformGroup();
        if(orientation==2||orientation==4||orientation==5||orientation==7)rotation.Children.Add(new ScaleTransform(-1,1));
        if(orientation==3||orientation==4)rotation.Children.Add(new RotateTransform(180));
        if(orientation==6||orientation==7)rotation.Children.Add(new RotateTransform(90));
        if(orientation==8||orientation==5)rotation.Children.Add(new RotateTransform(270));
        double scale=Math.Min(1,Math.Min(3840.0/Math.Max(image.PixelWidth,image.PixelHeight),
                     2160.0/Math.Min(image.PixelWidth,image.PixelHeight)));
        if(scale<1)rotation.Children.Add(new ScaleTransform(scale,scale));
        if(rotation.Children.Count>0)image=new TransformedBitmap(image,rotation);
        // Flatten alpha against the same dark blue used by the actual surface.
        var v=new DrawingVisual();
        int w=image.PixelWidth,h=image.PixelHeight;
        using(var dc=v.RenderOpen()){
            var rect=new System.Windows.Rect(0,0,w,h);
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(22,29,49)),null,rect);
            dc.DrawImage(image,rect);
        }
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bmp.Render(v);bmp.Freeze();return bmp;
    }
    string SaveImage(BitmapSource image){
        string path=Path.Combine(Scratch,Guid.NewGuid().ToString("N")+".jpg");
        var encoder=new JpegBitmapEncoder{QualityLevel=96};
        encoder.Frames.Add(BitmapFrame.Create(image));
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            mine.Add(path);encoder.Save(stream);
        }
        if(!SceneAsset.SoundFile(path,SceneProfile.PhotoLimit))throw new InvalidDataException("图片过大。");
        return Collect(path,".jpg");
    }
    internal SceneAsset ImportFile(string path){
        RequireLocal(path);
        var ext=Path.GetExtension(path).ToLowerInvariant();
        if(ext==".mp4"||ext==".m4v")return ImportVideo(path);
        if((ext!=".jpg"&&ext!=".jpeg"&&ext!=".png")||!SceneAsset.SoundFile(path,64*1024*1024))
            throw new ValidationError("请选择 JPG、PNG 或 MP4，本地图片请小于 64 MB。");
        using(var stream=File.OpenRead(path)){
            const BitmapCreateOptions opts=BitmapCreateOptions.IgnoreColorProfile|BitmapCreateOptions.PreservePixelFormat;
            BitmapDecoder d=ext==".png"?(BitmapDecoder)new PngBitmapDecoder(stream,opts,BitmapCacheOption.OnDemand):
                new JpegBitmapDecoder(stream,opts,BitmapCacheOption.OnDemand);
            var f=d.Frames[0];int x=f.PixelWidth,y=f.PixelHeight;
            if(x<32||y<32||x>16384||y>16384||(long)x*y>50000000||Math.Max(x,y)>Math.Min(x,y)*10)
                throw new ValidationError("请选择常规比例、5000 万像素以内的图片。");
            int orientation=1;
            try{
                var metadata=f.Metadata as BitmapMetadata;
                if(metadata!=null)orientation=Convert.ToInt32(metadata.GetQuery("/app1/ifd/{ushort=274}"));
            }catch{}
            var clean=Normalize(f,orientation);
            return new SceneAsset(temp,SaveImage(clean),"",clean.PixelWidth,clean.PixelHeight);
        }
    }
    // These waits are confined to the background import worker. A late WinRT
    // completion can always signal its task safely, including after a timeout.
    static T Get<T>(IAsyncOperation<T> task){
        var signal=new TaskCompletionSource<bool>();
        task.Completed=(j,s)=>signal.TrySetResult(true);
        if(!signal.Task.Wait(30000)){task.Cancel();throw new TimeoutException();}
        try{return task.GetResults();}finally{task.Close();}
    }
    static void Run(IAsyncActionWithProgress<double> task){
        var signal=new TaskCompletionSource<bool>();
        task.Completed=(j,s)=>signal.TrySetResult(true);
        if(!signal.Task.Wait(120000)){task.Cancel();throw new TimeoutException();}
        try{task.GetResults();}finally{task.Close();}
    }
    static MediaClip ReadClip(string path){
        using(var f=File.OpenRead(path)){
            byte[] mark=new byte[12];
            if(f.Read(mark,0,12)!=12||mark[4]!=102||mark[5]!=116||mark[6]!=121||mark[7]!=112)
                throw new InvalidDataException("请使用普通 MP4 视频文件。");
        }
        return Get(MediaClip.CreateFromFileAsync(Get(StorageFile.GetFileFromPathAsync(path))));
    }
    string Transcode(string path,VideoEncodingProperties source,int edge){
        var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        double ratio=Math.Min(1,Math.Min(edge/(double)Math.Max(source.Width,source.Height),
                        (edge*9.0/16)/Math.Min(source.Width,source.Height)));
        profile.Audio=null;
        var dest=profile.Video;
        dest.Width=(uint)(source.Width*ratio/2)*2;dest.Height=(uint)(source.Height*ratio/2)*2;
        if(dest.Width<16||dest.Height<16)throw new InvalidDataException("视频比例异常。");
        double fps=source.FrameRate.Numerator/(double)Math.Max(1u,source.FrameRate.Denominator);
        if(fps>=12&&fps<=60){dest.FrameRate.Numerator=source.FrameRate.Numerator;dest.FrameRate.Denominator=source.FrameRate.Denominator;}
        else {dest.FrameRate.Numerator=60;dest.FrameRate.Denominator=1;}
        dest.Bitrate=(uint)Math.Max(3000000,Math.Min(46000000,dest.Width*dest.Height*6.4));
        var output=Get(Get(StorageFolder.GetFolderFromPathAsync(Scratch)).CreateFileAsync(
            Guid.NewGuid().ToString("N")+".mp4",CreationCollisionOption.FailIfExists));
        mine.Add(output.Path);
        var converter=new MediaTranscoder{AlwaysReencode=true,HardwareAccelerationEnabled=true,TrimStopTime=TimeSpan.FromSeconds(4.10)};
        var trans=Get(converter.PrepareFileTranscodeAsync(Get(StorageFile.GetFileFromPathAsync(path)),output,profile));
        if(!trans.CanTranscode)throw new InvalidDataException("Windows 不支持此视频编码，建议使用 H.264 MP4。");
        Run(trans.TranscodeAsync());
        if(!SceneAsset.SoundFile(output.Path,SceneProfile.ClipLimit))throw new InvalidDataException("视频转换失败。");
        return Collect(output.Path,".mp4");
    }
    static VideoEncodingProperties CheckClip(MediaClip clip){
        var info=clip.GetVideoEncodingProperties();
        if(!String.Equals(info.Subtype,"H264",StringComparison.OrdinalIgnoreCase)||clip.EmbeddedAudioTracks.Count!=0||
           info.Width<16||info.Height<16||info.Width>3840||info.Height>3840||info.Width*info.Height>3840*2160||
           clip.OriginalDuration.TotalSeconds<.2||clip.OriginalDuration.TotalSeconds>4.5)
            throw new InvalidDataException("主题视频需要是 4.5 秒以内的无声 H.264 片段。");
        return info;
    }
    internal static void Inspect(SceneAsset a){
        Verify(a.Folder,a.Poster);
        var pic=PhotoReader.Read(a.StillPath,0);
        if(a.IsVideo){
            Verify(a.Folder,a.Movie);
            var info=CheckClip(ReadClip(a.ClipPath));
            if(info.Width!=a.W||info.Height!=a.H)throw new InvalidDataException("视频尺寸不符。");
        }else if(pic.PixelWidth!=a.W||pic.PixelHeight!=a.H)throw new InvalidDataException("图片尺寸不符。");
    }
    SceneAsset ImportVideo(string path){
        var clip=ReadClip(path);
        var props=clip.GetVideoEncodingProperties();
        if(clip.OriginalDuration.TotalSeconds<.3||props.Width<16||props.Height<16||props.Width>8192||props.Height>8192)
            throw new ValidationError("请选择长度超过 0.3 秒、有画面的 MP4 视频。");
        string movie;
        try{movie=Transcode(path,props,3840);}
        catch(Exception e){
            if(Math.Max(props.Width,props.Height)<=1920||e is TimeoutException||e is UnauthorizedAccessException)throw;
            movie=Transcode(path,props,1920);
        }
        var clean=ReadClip(Path.Combine(temp,movie));
        var info=CheckClip(clean);
        var composition=new MediaComposition();composition.Clips.Add(clean);
        double z=Math.Min(1,1440.0/Math.Max(info.Width,info.Height));
        using(var image=Get(composition.GetThumbnailAsync(TimeSpan.Zero,(int)(info.Width*z),(int)(info.Height*z),VideoFramePrecision.NearestFrame)))
        using(var reader=new DataReader(image.GetInputStreamAt(0))){
            if(image.Size<16||image.Size>SceneProfile.PhotoLimit)throw new InvalidDataException();
            var bytes=new byte[(int)image.Size];
            if(Get(reader.LoadAsync((uint)bytes.Length))!=bytes.Length)throw new EndOfStreamException();
            reader.ReadBytes(bytes);
            using(var input=new MemoryStream(bytes)){
                var frame=new JpegBitmapDecoder(input,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];
                return new SceneAsset(temp,SaveImage(frame),movie,(int)info.Width,(int)info.Height);
            }
        }
    }
    // No user file is moved or replaced. New assets are content-addressed.
    internal Style Persist(Style next){
        var copy=next.Copy();
        if(copy.Personal.Library.Count==0)return copy;
        string folder=Path.Combine(root,SceneProfile.AssetFolder);
        DirectoryCheck(root);Directory.CreateDirectory(folder);DirectoryCheck(folder);
        for(int i=0;i<copy.Personal.Library.Count;i++){
            var a=copy.Personal.Library[i];
            if(!String.Equals(a.Folder,folder,StringComparison.OrdinalIgnoreCase)){
                foreach(string name in new[]{a.Poster,a.Movie}){
                    if(name=="")continue;
                    Verify(a.Folder,name);
                    var destination=Path.Combine(folder,name);
                    if(!File.Exists(destination)){
                        string part=Path.Combine(Scratch,Guid.NewGuid().ToString("N")+".part");
                        File.Copy(Path.Combine(a.Folder,name),part,false);mine.Add(part);
                        if(Digest(part)!=name.Substring(0,64))throw new InvalidDataException();
                        File.Move(part,destination);mine.Remove(part);
                    }
                    Verify(folder,name);
                }
                copy.Personal.Library[i]=a.At(folder);
            }
        }
        return copy;
    }
    public void Dispose(){
        if(!Directory.Exists(temp))return;
        try{DirectoryCheck(temp);}catch{return;}
        foreach(string path in mine){
            try{
                if(Path.GetDirectoryName(path)==temp&&File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)==0)
                    File.Delete(path);
            }catch{}
        }
        try{Directory.Delete(temp,false);}catch{}
    }
}
}
