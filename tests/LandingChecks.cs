// Synthetic new-chat surfaces, built from the vector asset already shipped
// with the player. Neither an application window nor a chat image is read.
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text.RegularExpressions;

internal static class LandingChecks {
    static PointF[] Outline() {
        var result=new List<PointF>();
        string json=File.ReadAllText(Path.Combine("assets","native-shell.json"));
        foreach(Match m in Regex.Matches(json,@"\[\s*([\d.]+)\s*,\s*([\d.]+)\s*\]")){
            float x=float.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture);
            float y=float.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
            result.Add(new PointF((x-10)*48/16.5f,(y-10)*48/16.5f));
        }
        return result.ToArray();
    }
    static byte[] Render(PointF[] shape,int w,int h,float x,float y,float size,bool light,bool symbol){
        using(var bitmap=new Bitmap(w,h,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(bitmap))
            using(var pen=new Pen(light?Color.FromArgb(158,158,158):Color.FromArgb(93,93,94),2.82f)){
                g.Clear(light?Color.FromArgb(248,248,249):Color.FromArgb(23,24,25));
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.PixelOffsetMode=PixelOffsetMode.Half;
                g.TranslateTransform(x,y);g.ScaleTransform(size/48,size/48);
                pen.StartCap=pen.EndCap=LineCap.Round;
                pen.LineJoin=LineJoin.Round;
                g.DrawPolygon(pen,shape);
                if(symbol){
                    pen.Width=3.17f;
                    g.DrawLines(pen,new[]{new PointF(-10.8f,-6.31f),new PointF(-7.16f,.29f),new PointF(-10.8f,6.89f)});
                    g.DrawLine(pen,1.59f,6.83f,10.61f,6.83f);
                }
            }
            var d=bitmap.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            var bytes=new byte[w*h*4];
            try{Marshal.Copy(d.Scan0,bytes,0,bytes.Length);}finally{bitmap.UnlockBits(d);}
            return bytes;
        }
    }
    internal static void Run(){
        var shape=Outline();int trials=0;
        foreach(bool light in new[]{false,true})foreach(int size in new[]{36,48,60,72,96}){
            var b=Render(shape,1633,871,949,354,size,light,true);
            var m=MarkLocator.Find(b,1633,871,253,949);
            Checks.Assert(m!=null&&Math.Abs(m.X-949)<.75&&Math.Abs(m.Y-354)<.75&&
                Math.Abs(m.Size-size)<1.6,"native geometry "+size+" light="+light);
            var compact=Render(shape,846,680,566,280,size,light,true);
            Checks.Assert(MarkLocator.Find(compact,846,680,0)==null,"center search misses hidden navigation structure");
            var n=MarkLocator.Find(compact,846,680,0,566);
            Checks.Assert(n!=null&&Math.Abs(n.X-566)<.8&&Math.Abs(n.Y-280)<.8,"composer-guided recovery "+size);
            var other=Render(shape,846,680,566,280,size,light,false);
            Checks.Assert(MarkLocator.Find(other,846,680,0,566)==null,"outline without terminal glyphs");
            trials++;
        }
        Console.WriteLine("PASS "+trials+" dark and light mark sizes, compact windows and negative controls.");
    }
}
