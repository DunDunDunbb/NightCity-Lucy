using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
class IconFile {
    [STAThread]static void Main(string[] args){
        int[] dims={16,20,24,32,40,48,64,128,256};
        var parts=new List<byte[]>();
        foreach(int d in dims){
            var v=new DrawingVisual();
            using(var c=v.RenderOpen()){
                c.PushTransform(new ScaleTransform(d/44d,d/44d));
                c.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(49,78,126),Color.FromRgb(22,27,49),58),null,new Rect(1,1,42,42),11,11);
                c.PushTransform(new TranslateTransform(3,3));
                c.DrawGeometry(new SolidColorBrush(Color.FromRgb(164,224,255)),null,Geometry.Parse("M24 3 C13 1 3 9 3 20 A16 16 0 0 0 35 21 C30 26 21 27 16 21 C11 15 14 6 24 3Z"));
                c.DrawGeometry(new SolidColorBrush(Color.FromRgb(227,221,255)),null,Geometry.Parse("M27 3 Q28 11 36 12 Q28 13 27 21 Q26 13 18 12 Q26 11 27 3Z"));
                c.Pop();c.Pop();
            }
            var bitmap=new RenderTargetBitmap(d,d,96,96,PixelFormats.Pbgra32);bitmap.Render(v);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var memory=new MemoryStream()){encoder.Save(memory);parts.Add(memory.ToArray());}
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