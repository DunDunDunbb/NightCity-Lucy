using System;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;
using Wpf=System.Windows.Media;

namespace DunGlow.Wallpaper {
// Local animated GIFs are decoded, flattened to complete frames, and encoded
// again. No comment, application extension or metadata from a user's file is
// copied into the stylesheet. No input file, URL or script reaches the page.
internal sealed class WallClip {
    internal const string Limits="请选用 12 MB 内的 GIF，2 至 180 帧，单帧最多 207 万像素，合计不超过 3600 万像素。";
    internal BitmapSource[] Frames;
    internal int[] Delays;
    internal string Poster,Animation;
    internal string SourcePath {get;private set;}
    internal static bool IsGif(string path){return !String.IsNullOrEmpty(path)&&path.EndsWith(".gif",StringComparison.OrdinalIgnoreCase);}
    static InvalidDataException Bad(){return new InvalidDataException(Limits);}
    static int Small(byte[] data,int offset){return data[offset]+256*data[offset+1];}
    static int Skip(byte[] data,int pos,int count){
        if(pos<0||count<0||count>data.Length-pos)throw Bad();
        return pos+count;
    }
    static int Blocks(byte[] data,int pos){
        for(int i=0;i<100000;i++){
            if(pos>=data.Length)throw Bad();
            int n=data[pos++];if(n==0)return pos;
            pos=Skip(data,pos,n);
        }
        throw Bad();
    }
    static int Colors(byte packed){return (packed&128)==0?0:3*(2<<(packed&7));}
    // First pass bounds the canvas and frame count. Normalize the repeat hint
    // for GDI+ (otherwise a GIF with no NETSCAPE extension exposes one frame).
    // Only a second pass on freshly encoded full frames can leave this class.
    static int[] Walk(byte[] data,MemoryStream writer,int[] timing){
        if(data.Length<14 || data[0]!=71 || data[1]!=73 || data[2]!=70 ||
            data[3]!=56 || (data[4]!=55&&data[4]!=57) || data[5]!=97)throw Bad();
        int w=Small(data,6),h=Small(data,8);
        if(w<32||h<32||w>2048||h>2048||w*h>2073600||Math.Max(w,h)>Math.Min(w,h)*12)throw Bad();
        int at=Skip(data,13,Colors(data[10])),delay=10;
        var times=new List<int>();
        writer.Write(data,0,at);
        writer.GetBuffer()[4]=57;
        byte[] forever={33,255,11,78,69,84,83,67,65,80,69,50,46,48,3,1,0,0,0};
        writer.Write(forever,0,forever.Length);
        for(int block=0;block<4096&&at<data.Length;block++){
            int start=at;
            switch(data[at++]){
            case 0x3B:
                if(at!=data.Length||times.Count<2)throw Bad();
                if(timing!=null&&times.Count!=timing.Length)throw Bad();
                writer.WriteByte(59);
                return times.ToArray();
            case 0x21:
                if(at>=data.Length)throw Bad();
                int label=data[at++];
                if(label==249){
                    if(at+6>data.Length||data[at]!=4||data[at+5]!=0||((data[at+1]>>2)&7)>3)throw Bad();
                    delay=Small(data,at+2);
                    if(delay<2)delay=10;
                }else if(label!=254&&label!=255)throw Bad();
                at=Blocks(data,at);
                if(timing==null&&label==249)writer.Write(data,start,at-start);
                break;
            case 0x2C:
                if(at+9>data.Length || times.Count>=180||(long)(times.Count+1)*w*h>36000000)throw Bad();
                int sx=Small(data,at),sy=Small(data,at+2),sw=Small(data,at+4),sh=Small(data,at+6);
                if(sw==0||sh==0||sx+sw>w||sy+sh>h)throw Bad();
                at=Skip(data,at+9,Colors(data[at+8]));
                if(at>=data.Length||data[at]<2||data[at]>8)throw Bad();
                at=Blocks(data,at+1);
                if(timing!=null){
                    if(times.Count>=timing.Length||sx!=0||sy!=0||sw!=w||sh!=h)throw Bad();
                    int t=timing[times.Count];
                    byte[] control={33,249,4,4,(byte)t,(byte)(t>>8),0,0};
                    writer.Write(control,0,control.Length);
                }
                writer.Write(data,start,at-start);
                times.Add(delay);delay=10;
                break;
            default:throw Bad();
            }
        }
        throw Bad();
    }
    static BitmapSource Frame(Image source,int w,int h){
        using(var b=new Bitmap(w,h,PixelFormat.Format32bppPArgb)){
            using(var g=Graphics.FromImage(b))
            using(var settings=new ImageAttributes()){
                g.Clear(Color.FromArgb(15,19,27));
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                // Mirror the edge pixels sampled by the bicubic kernel. Otherwise
                // an opaque GIF acquires a dark border when it is downsampled.
                settings.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(source,new Rectangle(0,0,w,h),0,0,source.Width,source.Height,GraphicsUnit.Pixel,settings);
            }
            var data=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try{
                var pixels=BitmapSource.Create(w,h,96,96,Wpf.PixelFormats.Pbgra32,null,data.Scan0,data.Stride*h,data.Stride);
                pixels.Freeze();
                return pixels;
            }finally{b.UnlockBits(data);}
        }
    }
    static BitmapSource Indexed(BitmapSource pixels){
        var pal=new BitmapPalette(pixels,256);
        var source=new FormatConvertedBitmap(pixels,Wpf.PixelFormats.Indexed8,pal,0);
        int w=source.PixelWidth,h=source.PixelHeight;
        var indices=new byte[w*h];
        source.CopyPixels(indices,w,0);
        var result=BitmapSource.Create(w,h,96,96,Wpf.PixelFormats.Indexed8,pal,indices,w);
        result.Freeze();
        return result;
    }
    static string Still(BitmapSource pixels){
        using(var buf=new MemoryStream()){
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(pixels,null,null,null));png.Save(buf);
            return "data:image/png;base64,"+Convert.ToBase64String(buf.GetBuffer(),0,(int)buf.Length);
        }
    }
    internal static WallClip Load(string path,bool animate){
        try{
            byte[] data;
            using(var file=WallProfile.OpenImage(path)){
                if(!IsGif(path)||file.Length>12*1024*1024)throw Bad();
                data=new byte[(int)file.Length];
                for(int pos=0;pos<data.Length;){
                    int n=file.Read(data,pos,data.Length-pos);if(n<=0)throw Bad();pos+=n;
                }
            }
            int[] delays;
            using(var normalized=new MemoryStream()){
                delays=Walk(data,normalized,null);
                data=normalized.ToArray();
            }
            // Bound memory independently of the compression ratio of the input.
            double scale=Math.Min(1,Math.Sqrt(10000000.0/(Small(data,6)*Small(data,8)*delays.Length)));
            for(int pass=0;pass<3;pass++){
                int w=Math.Max(32,(int)Math.Round(Small(data,6)*scale)),h=Math.Max(32,(int)Math.Round(Small(data,8)*scale));
                // Round toward the allowed aspect ratio at the 12:1 boundary.
                w=Math.Min(w,12*h);h=Math.Min(h,12*w);
                using(var original=new MemoryStream(data,false))
                using(var source=Image.FromStream(original,false,false)){
                    if(source.RawFormat.Guid!=ImageFormat.Gif.Guid||source.GetFrameCount(FrameDimension.Time)!=delays.Length||
                       source.Width!=Small(data,6)||source.Height!=Small(data,8))throw Bad();
                    // Choose the resolution once for both modes. If motion is
                    // turned off the same first frame must stay in place, even
                    // for clips that require an additional compression pass.
                    var frames=new BitmapSource[delays.Length];
                    var gif=new GifBitmapEncoder();
                    for(int i=0;i<frames.Length;i++){
                        source.SelectActiveFrame(FrameDimension.Time,i);
                        frames[i]=Indexed(Frame(source,w,h));
                        gif.Frames.Add(BitmapFrame.Create(frames[i],null,null,null));
                    }
                    var clip=new WallClip{SourcePath=path,Frames=frames,Delays=delays,Poster=Still(frames[0])};
                    using(var result=new MemoryStream())
                    using(var packed=new MemoryStream()){
                        gif.Save(result);
                        Walk(result.ToArray(),packed,delays);
                        long payload=clip.Poster.Length+(packed.Length+2)/3*4+24;
                        if(payload<=6*1024*1024){
                            if(animate)clip.Animation="data:image/gif;base64,"+Convert.ToBase64String(packed.GetBuffer(),0,(int)packed.Length);
                            else clip.Frames=new[]{frames[0]};
                            return clip;
                        }
                        scale*=Math.Sqrt(5.0*1024*1024/payload);
                    }
                }
            }
            throw Bad();
        }catch(InvalidDataException){throw;}
        catch(Exception ex){
            if(ex is IOException||ex is ArgumentException||ex is FormatException||ex is OverflowException||
               ex is InvalidOperationException||ex is NotSupportedException||ex is System.Runtime.InteropServices.ExternalException||
               ex is OutOfMemoryException)throw Bad();
            throw;
        }
    }
}
}
