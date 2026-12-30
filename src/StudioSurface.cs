using System;
using System.Text;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Threading;
namespace NightCity.WelcomeDesk {
internal sealed class FrameBank:IDisposable {
    const int Total=383,Resident=10;
    readonly int[] marks=new int[Total+1];
    readonly BitmapSource[] pages=new BitmapSource[Resident];
    readonly int[] tag=new int[Resident];
    readonly FileStream source;
    readonly object gate=new object();
    readonly Thread worker;
    readonly AutoResetEvent changed=new AutoResetEvent(false);
    bool stop;
    volatile bool failed;
    int next=-1;
    internal bool Failed{get{return failed;}}
    internal FrameBank(){
        if(!ShareHost.CanShow())throw new InvalidDataException("缺少预览文件，请重新解压。");
        source=new FileStream(ShareHost.Sheet,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete,32768,FileOptions.RandomAccess);
        try{
        using(var r=new BinaryReader(source,Encoding.ASCII,true)){
            if(Encoding.ASCII.GetString(r.ReadBytes(8))!="NCLUCY11"||r.ReadInt32()!=1152||r.ReadInt32()!=648||r.ReadInt32()!=60||r.ReadInt32()!=Total)
                throw new InvalidDataException();
            for(int i=0;i<marks.Length;i++){
                marks[i]=r.ReadInt32();
                if(marks[i]>source.Length||marks[i]<(24+marks.Length*4)||(i>0&&marks[i]<=marks[i-1]))throw new InvalidDataException();
            }
        }
        for(int i=0;i<tag.Length;i++)tag[i]=-1;
        worker=new Thread(Feed);worker.Name="DunGlow Preview";worker.IsBackground=true;
        worker.SetApartmentState(ApartmentState.MTA);worker.Start();
        }catch{source.Dispose();changed.Dispose();throw;}
    }
    internal BitmapSource Decode(int i){
        if(i<0||i>=Total)throw new ArgumentException();
        byte[] current=new byte[marks[i+1]-marks[i]];
        lock(source){
            source.Position=marks[i];int at=0;
            while(at<current.Length){
                int n=source.Read(current,at,current.Length-at);
                if(n<=0)throw new EndOfStreamException();
                at+=n;
            }
        }
        using(var stream=new MemoryStream(current,false)){
            var pic=new JpegBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile|BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
            if(pic.PixelWidth!=1152||pic.PixelHeight!=648)throw new InvalidDataException();
            pic.Freeze();return pic;
        }
    }
    internal BitmapSource Get(int i){
        lock(gate){
            if(i!=next){next=i;changed.Set();}
            return tag[i%Resident]==i?pages[i%Resident]:null;
        }
    }
    void Feed(){
        try{
            while(true){
                changed.WaitOne();
                while(true){
                    int want=-1;
                    lock(gate){
                        if(stop)return;
                        for(int n=next;n<Math.Min(Total,next+Resident-1);n++){
                            if(n>=0 && tag[n%Resident]!=n){want=n;break;}
                        }
                    }
                    if(want<0)break;
                    var pic=Decode(want);
                    lock(gate){
                        if(stop)return;
                        if(next<=want && want<next+Resident){pages[want%Resident]=pic;tag[want%Resident]=want;}
                    }
                }
            }
        }catch(Exception){failed=true;}finally{source.Dispose();}
    }
    public void Dispose(){
        lock(gate){stop=true;}
        changed.Set();
        if(worker.Join(280))changed.Dispose();
    }
}
internal sealed partial class StudioSurface:FrameworkElement {
    internal double Clock=StrokePlan.Still;
    internal bool Demo;
    internal StrokePlan Plan;
    internal BitmapSource Image,Poster;
    internal double Transition;
    internal bool Round=true;
    readonly Dictionary<uint,SolidColorBrush> inks=new Dictionary<uint,SolidColorBrush>();
    internal StudioSurface(){SnapsToDevicePixels=true;RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);}
    internal void Load(StrokePlan plan,double time){
        Plan=plan;Clock=time;InvalidateVisual();
    }
    internal void Time(double time){Clock=time;InvalidateVisual();}
    static byte B(uint v,int shift){return (byte)(v>>shift);}
    SolidColorBrush Pigment(uint colour,double alpha){
        byte opacity=(byte)Math.Round(alpha*255);
        uint id=colour+((uint)opacity<<24);
        SolidColorBrush brush;
        if(inks.TryGetValue(id,out brush))return brush;
        if(inks.Count>384)inks.Clear();
        brush=new SolidColorBrush(Color.FromArgb(opacity,B(colour,16),B(colour,8),B(colour,0)));
        brush.Freeze();inks[id]=brush;return brush;
    }
    protected override void OnRender(DrawingContext dc){
        var w=ActualWidth;var h=ActualHeight;
        if(w<1||h<1)return;
        double radius=Round?11:0;
        var box=new Rect(0,0,w,h);
        dc.PushClip(new RectangleGeometry(box,radius,radius));
        if(Scene!=null)DrawScene(dc,box);
        else if(Image!=null)dc.DrawImage(Image,box);
        if(Poster!=null&&Transition>.001){dc.PushOpacity(Transition);dc.DrawImage(Poster,box);dc.Pop();}
        if(Plan!=null&&Clock>=StrokePlan.In&&Clock<StrokePlan.Out){
            var z=Plan.Place(w,h,Demo);
            // Density and movement follow the 4K trace. The swatch and the
            // small player keep a minimum line width so the tail stays legible.
            var m=new MatrixTransform(z.zoom,0,0,z.zoom,z.x,z.y);
            dc.PushTransform(m);
            foreach(var g in Plan.Pieces){
                var s=Plan.Evaluate(g,Clock,z.zoom);
                if(s.fill<.001&&s.ink<.001)continue;
                dc.PushTransform(new TranslateTransform(s.x,s.y));
                if(s.fill>.001)dc.DrawGeometry(Pigment(s.tint,s.fill),null,g.path);
                if(s.ink>.001&&s.cap>.00001){
                    double nib=Math.Max(s.nib,(Demo?1.46:.93)/z.zoom);
                    var pen=new Pen(Pigment(s.light,s.ink),nib){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                    pen.Freeze();dc.DrawGeometry(null,pen,g.To(s.cap));
                }
                dc.Pop();
            }
            dc.Pop();
        }
        dc.Pop();
    }
}
}
