using System;
using System.Collections.Generic;
using System.Numerics;
using Windows.UI;
using Windows.UI.Composition;
// GPU path trimming, one retained geometry per stroke. No glyph layout or
// new path construction occurs during playback. Always use the media clock.
internal sealed class LetterMotion:IDisposable {
    sealed class Node:IDisposable{
        internal CompositionPathGeometry outline,body;
        internal CompositionSpriteShape trace,face;
        internal CompositionColorBrush nib,paper;
        internal StrokePlan.Piece data;
        internal bool dormant;
        internal double trim=-1,lastX=double.NaN,lastY,lastZ,lastNib;
        internal Color ink0,ink1;
        internal Node(Compositor c,ShapeVisual root,StrokePlan.Piece p,bool pen){
            data=p;
            var path=new CompositionPath(new WelcomeGeometry(p.path,p.Open));
            if(!p.Open){
                body=c.CreatePathGeometry(path);
                face=c.CreateSpriteShape(body);
                paper=c.CreateColorBrush(Color.FromArgb(0,0,0,0));
                face.FillBrush=paper;
                root.Shapes.Add(face);
            }
            if(pen||p.Open){
                outline=c.CreatePathGeometry(path);
                trace=c.CreateSpriteShape(outline);
                trace.StrokeStartCap=trace.StrokeEndCap=CompositionStrokeCap.Round;
                trace.StrokeLineJoin=CompositionStrokeLineJoin.Round;
                nib=c.CreateColorBrush(Color.FromArgb(0,0,0,0));
                trace.StrokeBrush=nib;
                root.Shapes.Add(trace);
            }
        }
        static Color Set(uint rgb,double opacity){
            return Color.FromArgb((byte)Math.Round(255*opacity),(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
        }
        internal void Set(StrokePlan.Pose place,StrokePlan.State state){
            if(dormant&&state.ink<=0&&state.fill<=0)return;
            dormant=state.ink<=0&&state.fill<=0;
            double x=place.x+state.x*place.zoom,y=place.y+state.y*place.zoom;
            if(lastX!=x||lastY!=y||lastZ!=place.zoom){
                Vector2 off=new Vector2((float)x,(float)y);
                Vector2 z=new Vector2((float)place.zoom,(float)place.zoom);
                if(trace!=null){trace.Offset=off;if(lastZ!=place.zoom)trace.Scale=z;}
                if(face!=null){face.Offset=off;if(lastZ!=place.zoom)face.Scale=z;}
                lastX=x;lastY=y;lastZ=place.zoom;
            }
            if(trace!=null){
                if(lastNib!=state.nib){trace.StrokeThickness=(float)state.nib;lastNib=state.nib;}
                if(state.cap!=trim){outline.TrimEnd=(float)state.cap;trim=state.cap;}
                Color now=Set(state.light,state.ink);
                if(now!=ink0){nib.Color=now;ink0=now;}
            }
            if(face!=null){
                Color now=Set(state.tint,state.fill);
                if(now!=ink1){paper.Color=now;ink1=now;}
            }
        }
        public void Dispose(){
            if(trace!=null){trace.Dispose();nib.Dispose();outline.Dispose();}
            if(face!=null){face.Dispose();paper.Dispose();body.Dispose();}
        }
    }
    readonly ShapeVisual visual;
    readonly List<Node> nodes=new List<Node>();
    readonly StrokePlan plan;
    StrokePlan.Pose pose;
    double prev=-4;
    bool hidden=true;
    internal int Count{get{return plan.Clusters;}}
    internal int Strokes{get{return nodes.Count;}}
    internal LetterMotion(Compositor c,ContainerVisual root,int w,int h,StrokePlan sketch){
        plan=sketch;visual=c.CreateShapeVisual();visual.Opacity=0;
        try{
            foreach(var p in plan.Pieces)nodes.Add(new Node(c,visual,p,plan.Settings.Mode=="pen"));
            root.Children.InsertAtTop(visual);Layout(w,h);
        }catch{Dispose();throw;}
    }
    internal void Layout(int w,int h){
        visual.Size=new Vector2(w,h);
        pose=plan.Place(w,h,false);
        prev=-4;
    }
    internal void At(double pos){
        if(nodes.Count==0)return;
        if(pos<StrokePlan.In||pos>=StrokePlan.Out){
            if(!hidden){visual.Opacity=0;hidden=true;}
            prev=-4;return;
        }
        if(Math.Abs(pos-prev)<.001)return;
        prev=pos;
        foreach(var v in nodes)v.Set(pose,plan.Evaluate(v.data,pos,pose.zoom));
        if(hidden){hidden=false;visual.Opacity=1;}
    }
    public void Dispose(){visual.Dispose();foreach(var p in nodes)p.Dispose();}
}
