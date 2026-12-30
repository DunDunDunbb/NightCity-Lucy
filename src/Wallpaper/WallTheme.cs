using System;
using System.Reflection;
using System.IO;
using System.Globalization;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

namespace DunGlow.Wallpaper {
// Only numbers, a fixed animation name and the local decoder's base64 image
// can enter the sheet. Never treat a file name, theme ZIP or URL as CSS.
internal static class WallTheme {
    internal const string Resource = "dunglow.wallpaper.css";
    const string Main = "main:is(.main-surface,[data-app-shell-main-surface],[class*=\"_MainContentSurface_\"])";
    const string Composer = ".composer-surface-chrome,[class*=\"_ComposerLayoutRoot_\"],[data-composer-surface-variant][data-composer-radius-variant]";
    const string Live = ":not([data-app-shell-active-page=\"false\"],[data-app-shell-active-page=\"false\"] *,[hidden],[hidden] *)";
    internal static Stream Open(string name) {
        var f=Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if(f==null)throw new InvalidDataException("缺少应用背景组件。");
        return f;
    }
    static string Number(double n){return n.ToString("0.###",CultureInfo.InvariantCulture);}
    // Two small seamless tiles are generated once and shared with the native
    // preview. No timers, changing URLs or per-particle DOM nodes in the app.
    internal const int FarWidth=2032, FarHeight=432, NearWidth=2464, NearHeight=728;
    static readonly Lazy<byte[]> far=new Lazy<byte[]>(delegate{return Flakes(false);});
    static readonly Lazy<byte[]> near=new Lazy<byte[]>(delegate{return Flakes(true);});
    internal static byte[] Tile(bool front){return (front?near:far).Value;}
    static byte[] Flakes(bool front) {
        int w=front?NearWidth:FarWidth,h=front?NearHeight:FarHeight;
        var random=new Random(front?14741:6478);
        using(var surface=new Bitmap(w,h,PixelFormat.Format32bppPArgb))
        using(var canvas=Graphics.FromImage(surface))
        using(var stream=new MemoryStream()){
            canvas.SmoothingMode=SmoothingMode.AntiAlias;
            canvas.PixelOffsetMode=PixelOffsetMode.HighQuality;
            // Jitter a coarse grid to avoid clusters and keep the centre of the
            // reading area quiet. Margins exceed the maximum halo radius.
            int cols=front?10:17,rows=front?4:5;
            for(int i=0;i<rows*cols;i++){
                float x=(i%cols+.10f+.80f*(float)random.NextDouble())*w/cols;
                float y=(i/cols+.13f+.74f*(float)random.NextDouble())*h/rows;
                float r=front?1.35f+1.85f*(float)random.NextDouble():.62f+.97f*(float)random.NextDouble();
                int brightness=front?random.Next(135,234):random.Next(115,208);
                for(int pass=5;pass>=1;pass--){
                    float size=r*(1+(pass-1)*(front?.70f:.48f));
                    int alpha=pass==1?brightness:brightness/(pass*pass+1);
                    using(var brush=new SolidBrush(Color.FromArgb(alpha,203,235,255)))
                        canvas.FillEllipse(brush,x-size,y-size,2*size,2*size);
                }
            }
            surface.Save(stream,ImageFormat.Png);
            return stream.ToArray();
        }
    }
    static string Snow(bool front,bool on) {
        return on?"url(\"data:image/png;base64,"+Convert.ToBase64String(Tile(front))+"\")":"none";
    }
    internal static string Sheet(WallProfile source){return ForPreview(source,null);}
    internal static string ForPreview(WallProfile source,WallClip prepared) {
        WallProfile p=source.Copy();
        p.Normalize();
        if(!String.Equals(p.Image,source.Image??"",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请重新选择本机背景。");
        string css;
        using(var f=Open(Resource))using(var r=new StreamReader(f,Encoding.UTF8))css=r.ReadToEnd();
        // The running editor has already decoded and sanitized this exact GIF.
        // Reuse its preview, including after a static / animated switch.
        if(prepared!=null&&(!WallClip.IsGif(p.Image)||
            !String.Equals(prepared.SourcePath,p.Image,StringComparison.OrdinalIgnoreCase)||
            (p.Motion&&prepared.Animation==null)))throw new InvalidDataException("请重新选择动态壁纸。");
        var clip=prepared??(WallClip.IsGif(p.Image)?WallClip.Load(p.Image,p.Motion):null);
        bool snowfall=p.Motion&&clip==null;
        string movie=clip!=null&&p.Motion?"--dg14-art: url(\""+clip.Animation+"\");":"";
        string motion=snowfall?"dunglow-sky-14 27s ease-in-out infinite":"none";
        return css.Replace("@MAIN@",Main).Replace("@LIVE@",Live).Replace("@COMPOSER@",Composer)
            .Replace("@FLAKES@",snowfall?"\"\"":"none")
            .Replace("@FAR@",Snow(false,snowfall)).Replace("@NEAR@",Snow(true,snowfall))
            .Replace("@FARW@",Number(FarWidth)).Replace("@FARH@",Number(FarHeight))
            .Replace("@NEARW@",Number(NearWidth)).Replace("@NEARH@",Number(NearHeight))
            .Replace("@MOTION@",motion).Replace("@X@",Number(p.FocusX)).Replace("@Y@",Number(p.FocusY))
            .Replace("@HOME@", Number(p.Opacity/100.0))
            .Replace("@READING@", Number((p.AutoDim?p.Reading:p.Opacity)/100.0))
            .Replace("@BLUR@",Number(p.Frost*.19)).Replace("@MOVIE@",movie)
            .Replace("@IMAGE@",clip!=null?clip.Poster:WallImage.DataUri(p));
    }
}
}
