using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Sample=Handwriting.Sample;

namespace NightCity.WelcomeDesk {
// No global hooks. Coordinates exist only inside this control while captured.
internal sealed class SignaturePad:FrameworkElement {
    readonly List<Sample[]> strokes=new List<Sample[]>();
    readonly List<Sample> active=new List<Sample>();
    readonly Stopwatch elapsed=new Stopwatch(),replay=new Stopwatch();
    readonly DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Render){Interval=TimeSpan.FromMilliseconds(16)};
    readonly Pen pen=new Pen(new SolidColorBrush(Color.FromRgb(198,234,255)),4.2){
        StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round
    };
    int offset,count;
    internal event Action Changed,Full,Started;
    internal bool IsReplaying {get{return timer.IsEnabled;}}
    internal SignaturePad(){
        Width=Handwriting.Width;Height=Handwriting.Height;Cursor=Cursors.Pen;
        Stylus.SetIsPressAndHoldEnabled(this,false);
        Stylus.SetIsFlicksEnabled(this,false);
        pen.Freeze();
        timer.Tick+=delegate{
            if(replay.ElapsedMilliseconds>=Last())StopReplay();
            else InvalidateVisual();
        };
        Unloaded+=delegate{StopReplay();};
    }
    int Last(){return strokes.Count==0?0:strokes[strokes.Count-1][strokes[strokes.Count-1].Length-1].T;}
    internal Handwriting Read(){return strokes.Count==0?null:new Handwriting(strokes);}
    internal void LoadInk(Handwriting data){
        StopReplay();active.Clear();strokes.Clear();count=0;elapsed.Reset();
        if(data!=null){strokes.AddRange(data.Lines);count=data.Count;}
        InvalidateVisual();
    }
    internal void StopReplay(){timer.Stop();replay.Reset();InvalidateVisual();}
    internal void Replay(){
        if(strokes.Count==0||active.Count>0)return;
        replay.Restart();timer.Start();InvalidateVisual();
    }
    void Notify(){InvalidateVisual();if(Changed!=null)Changed();}
    internal void Clear(){
        if(active.Count>0)return;LoadInk(null);Notify();
    }
    internal void Undo(){
        StopReplay();
        if(strokes.Count==0||active.Count>0)return;
        count-=strokes[strokes.Count-1].Length;strokes.RemoveAt(strokes.Count-1);elapsed.Reset();Notify();
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        base.OnMouseLeftButtonDown(e);
        StopReplay();e.Handled=true;
        if(active.Count!=0)return;
        if(strokes.Count>=Handwriting.MaxStrokes||count>=Handwriting.MaxPoints||Last()>=180000){
            if(Full!=null)Full();return;
        }
        if(!CaptureMouse())return;
        if(Started!=null)Started();
        offset=strokes.Count==0?0:Last()+(elapsed.IsRunning?(int)Math.Min(700,elapsed.ElapsedMilliseconds):160);
        elapsed.Restart();Add(e.GetPosition(this));
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        if(IsMouseCaptured&&active.Count>0&&e.LeftButton==MouseButtonState.Pressed)Add(e.GetPosition(this));
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
        base.OnMouseLeftButtonUp(e);
        if(!IsMouseCaptured)return;
        e.Handled=true;Add(e.GetPosition(this));Finish();ReleaseMouseCapture();
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){
        Finish();base.OnLostMouseCapture(e);
    }
    void Add(Point at){
        if(count+active.Count>=Handwriting.MaxPoints)return;
        int x=(int)Math.Round(Math.Max(0,Math.Min(Width,at.X))*10);
        int y=(int)Math.Round(Math.Max(0,Math.Min(Height,at.Y))*10);
        if(active.Count>0){
            var old=active[active.Count-1];int dx=x-old.X,dy=y-old.Y;
            if(dx*dx+dy*dy<9)return;
        }
        int ms=strokes.Count==0&&active.Count==0?0:(int)Math.Min(180000L,offset+elapsed.ElapsedMilliseconds);
        active.Add(new Sample(x,y,ms));InvalidateVisual();
    }
    void Finish(){
        if(active.Count==0)return;
        strokes.Add(active.ToArray());count+=active.Count;
        active.Clear();elapsed.Restart();Notify();
        if((count>=Handwriting.MaxPoints||Last()>=180000)&&Full!=null)Full();
    }
    void Stroke(DrawingContext dc,Sample[] row,double t){
        if(row.Length==0||row[0].T>t)return;
        Point prev=StrokePlan.PointAt(row,0);
        if(row.Length==1){dc.DrawEllipse(pen.Brush,null,prev,2.1,2.1);return;}
        var shape=new StreamGeometry();
        using(var path=shape.Open()){
            path.BeginFigure(prev,false,false);
            for(int i=1;i<row.Length;i++){
                Point next=StrokePlan.PointAt(row,i);
                if(row[i].T>t){
                    double q=(t-row[i-1].T)/Math.Max(1,row[i].T-row[i-1].T);
                    path.LineTo(prev+(next-prev)*q,true,true);break;
                }
                path.LineTo(next,true,true);prev=next;
            }
        }
        shape.Freeze();dc.DrawGeometry(null,pen,shape);
    }
    protected override void OnRender(DrawingContext dc){
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,Width,Height));
        double t=IsReplaying?replay.Elapsed.TotalMilliseconds:double.PositiveInfinity;
        foreach(var row in strokes)Stroke(dc,row,t);
        if(active.Count>0)Stroke(dc,active.ToArray(),t);
    }
}
}
