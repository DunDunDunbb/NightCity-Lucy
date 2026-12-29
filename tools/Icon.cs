using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
class IconFile {
    // Integrate every source pixel covered by the destination texel.
    // This keeps individual hair and eye contours legible in the tray.
    static BitmapSource Reduce(byte[] source,int n,int d){
        var pixels=new byte[d*d*4];
        for(int y=0;y<d;y++)for(int x=0;x<d;x++){
            int left=x*n,top=y*n,right=left+n,bottom=top+n;
            long b=0,g=0,r=0,a=0;
            for(int iy=top/d;iy*d<bottom;iy++){
                int height=Math.Min((iy+1)*d,bottom)-Math.Max(iy*d,top);
                for(int ix=left/d;ix*d<right;ix++){
                    int weight=height*(Math.Min((ix+1)*d,right)-Math.Max(ix*d,left));
                    int i=(iy*n+ix)*4;
                    b+=weight*source[i];g+=weight*source[i+1];r+=weight*source[i+2];a+=weight*source[i+3];
                }
            }
            int p=(y*d+x)*4;long area=n*n;
            pixels[p]=(byte)((b+area/2)/area);pixels[p+1]=(byte)((g+area/2)/area);
            pixels[p+2]=(byte)((r+area/2)/area);pixels[p+3]=(byte)((a+area/2)/area);
        }
        return BitmapSource.Create(d,d,96,96,PixelFormats.Pbgra32,null,pixels,d*4);
    }
    [STAThread]static void Main(string[] args){
        int[] dims={16,20,24,32,40,48,64,128,256};
        var parts=new List<byte[]>();
        var source=new BitmapImage();
        source.BeginInit();
        source.UriSource=new Uri(Path.GetFullPath("assets/dunglow.png"));
        source.CacheOption=BitmapCacheOption.OnLoad;
        source.EndInit();
        if(source.PixelWidth!=source.PixelHeight||source.PixelWidth<256)
            throw new InvalidDataException("A square app icon of at least 256px is required.");
        var color=new FormatConvertedBitmap(source,PixelFormats.Pbgra32,null,0);
        int n=source.PixelWidth;var rgba=new byte[checked(n*n*4)];
        color.CopyPixels(rgba,n*4,0);
        foreach(int d in dims){
            var bitmap=Reduce(rgba,n,d);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var memory=new MemoryStream()){
                encoder.Save(memory);var png=memory.ToArray();parts.Add(png);
                if(d==256)File.WriteAllBytes(Path.ChangeExtension(args[0],".png"),png);
            }
        }
        using(var writer=new BinaryWriter(File.Create(args[0]))){
            writer.Write((short)0);writer.Write((short)1);writer.Write((short)parts.Count);
            int offset=6+16*parts.Count;
            for(int i=0;i<parts.Count;i++){
                writer.Write((byte)dims[i]);writer.Write((byte)dims[i]);writer.Write((short)0);writer.Write((short)1);
                writer.Write((short)32);writer.Write(parts[i].Length);writer.Write(offset);offset+=parts[i].Length;
            }
            foreach(var b in parts)writer.Write(b);
        }
    }
}