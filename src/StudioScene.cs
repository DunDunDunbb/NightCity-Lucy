using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NightCity.WelcomeDesk {
// The editor and full-screen composition use the same clock, contour and
// size model. A video without a ready frame always has a still underneath.
internal sealed partial class StudioSurface {
    internal SceneAsset Scene;
    BitmapSource cover;
    MediaPlayer player;
    bool running,wanted,ready;
    double position;
    internal void AttachScene(SceneAsset next){
        bool same=Scene!=null&&next!=null&&Scene.Key==next.Key&&Scene.Folder==next.Folder;
        if(!same){
            if(player!=null){player.Close();player=null;}
            Scene=null;cover=null;wanted=running=ready=false;position=0;
            if(next!=null){
                cover=PhotoReader.Read(next.StillPath,1536);Scene=next;
                if(next.IsVideo){
                    var p=new MediaPlayer{IsMuted=true,Volume=0,ScrubbingEnabled=true};
                    player=p;
                    p.MediaOpened+=delegate{
                        if(player!=p)return;
                        ready=true;Transport(position,wanted,true);InvalidateVisual();
                    };
                    p.MediaFailed+=delegate{
                        if(player!=p)return;
                        ready=running=false;player=null;p.Close();InvalidateVisual();
                    };
                    p.MediaEnded+=delegate{if(player==p)running=false;};
                    try{p.Open(new Uri(next.ClipPath,UriKind.Absolute));}
                    catch{player=null;p.Close();}
                }
            }
        }
        Transport(0,false,true);InvalidateVisual();
    }
    internal void Transport(double t,bool play,bool seek){
        position=t;wanted=play&&t<4.08;
        if(player==null||!ready)return;
        try{
            double end=player.NaturalDuration.HasTimeSpan?Math.Max(0,player.NaturalDuration.TimeSpan.TotalSeconds-.034):4.067;
            bool run=wanted&&t<end;
            if(running&&!run)player.Pause();
            if(seek||(!running&&run))player.Position=TimeSpan.FromSeconds(Math.Max(0,Math.Min(t,end)));
            if(!running&&run)player.Play();
            running=run;
        }catch{ready=false;running=false;}
    }
    static Color Sky(double t,double r){
        var c=SceneTiming.Sky(t,r);return Color.FromArgb(c.A,c.R,c.G,c.B);
    }
    void DrawScene(DrawingContext dc,Rect box){
        double t=Math.Max(0,Clock+1.8),w=box.Width,h=box.Height;
        if(t>=5.216&&Image!=null){dc.DrawImage(Image,box);return;}
        if(t<4.08){
            double z=Math.Max(w/Scene.W,h/Scene.H)*SceneTiming.Zoom(t);
            var rect=new Rect((w-Scene.W*z)*.5,(h-Scene.H*z)*.5,Scene.W*z,Scene.H*z);
            dc.DrawImage(cover,rect);
            if(ready&&player!=null&&t>.005){
                dc.PushOpacity(SceneTiming.Ease(0,.12,t));dc.DrawVideo(player,rect);dc.Pop();
            }
        }
        if(t<2.08)return;
        var sky=new RadialGradientBrush{RadiusX=.50*h/w,RadiusY=.50};
        for(int i=0;i<=12;i++)sky.GradientStops.Add(new GradientStop(Sky(t,i/12.0),i/12.0));
        dc.DrawRectangle(sky,null,box);
        if(t<3.53)return;
        double d=Math.Max(w,h*16/9)*167.5/1280*.825,u=d/16.5;
        var nib=new Pen(Pigment(0xE8F1FE,1),1.329*u){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
        dc.PushTransform(new TranslateTransform(w*.5,h*.5));
        dc.PushOpacity(SceneTiming.Light(t));
        double cap=SceneTiming.Contour(t)*800;
        if(cap>0){
            var geo=new StreamGeometry();
            using(var path=geo.Open()){
                for(int i=0;i<=Math.Ceiling(cap);i++){
                    Point p=DockGeometry.TraceSample(i);
                    if(i>cap){var last=DockGeometry.TraceSample(i-1);p=last+(p-last)*(cap-i+1);}
                    p=new Point(p.X*d,p.Y*d);
                    if(i==0)path.BeginFigure(p,false,cap>=800);else path.LineTo(p,true,true);
                }
            }
            geo.Freeze();dc.DrawGeometry(null,nib,geo);
        }
        var a=new Point(-2.917*u,-2.083*u);var b=new Point(-1.667*u,0);var c=new Point(a.X,-a.Y);
        var left=new Point(.833*u,c.Y);var right=new Point(3.333*u,c.Y);
        Part(dc,nib,a,b,SceneTiming.Detail(t,0));
        Part(dc,nib,b,c,SceneTiming.Detail(t,1));
        Part(dc,nib,left,right,SceneTiming.Detail(t,2));
        dc.Pop();dc.Pop();
        if(t>4.98&&Image!=null){dc.PushOpacity(SceneTiming.Ease(4.98,5.216,t));dc.DrawImage(Image,box);dc.Pop();}
    }
    static void Part(DrawingContext dc,Pen nib,Point start,Point end,double q){
        if(q>.00001)dc.DrawLine(nib,start,start+(end-start)*q);
    }
}
}
