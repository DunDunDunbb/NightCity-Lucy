// One geometry and timing model shared by NightCity's preview canvas and
// its native DWM overlay. Shape once; only the advancing pen tip changes.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using W=System.Windows;
using Pt=System.Windows.Point;
using M=System.Windows.Media;
internal sealed partial class StrokePlan {
    internal sealed class Figure {
        internal Pt[] points;
        internal double[] lengths;
    }
    internal sealed class Piece {
        internal M.Geometry path;
        internal List<Figure> contours=new List<Figure>();
        internal double x,y,weight,length,begin,end,order;
        internal int cluster;
        internal double[] moments;
        // Correspondence between the time of the recorded tip and path length.
        internal double RecordedCap(double time){
            if(time<=begin)return 0;
            if(time>=end)return 1;
            int lo=0,hi=moments.Length-1;
            while(lo+1<hi){int j=(hi+lo)/2;if(moments[j]<=time)lo=j;else hi=j;}
            double u=(time-moments[lo])/Math.Max(.0000001,moments[hi]-moments[lo]);
            var d=contours[0].lengths;
            return Unit((d[lo]+(d[hi]-d[lo])*u)/length);
        }
        internal bool Open{get{return weight>0;}}
        internal void Measure(){
            var flat=Open?(M.PathGeometry)path:path.GetFlattenedPathGeometry(.075,M.ToleranceType.Absolute);
            foreach(M.PathFigure f in flat.Figures){
                var list=new List<Pt>{f.StartPoint};
                foreach(M.PathSegment s in f.Segments){
                    var line=s as M.LineSegment;if(line!=null)list.Add(line.Point);
                    var lines=s as M.PolyLineSegment;if(lines!=null)foreach(Pt p in lines.Points)list.Add(p);
                }
                if(list.Count<2)continue;
                if(!Open&&list[list.Count-1]!=list[0])list.Add(list[0]);
                var seg=new Figure{points=list.ToArray(),lengths=new double[list.Count]};
                for(int j=0;j<list.Count;j++){
                    if(flat.Transform!=null)seg.points[j]=flat.Transform.Transform(seg.points[j]);
                    if(j>0)length+=(seg.points[j]-seg.points[j-1]).Length;
                    seg.lengths[j]=length;
                }
                contours.Add(seg);
            }
        }
        internal M.Geometry To(double part){
            if(part>=.99999)return path;
            double cap=length*part;
            var cut=new M.StreamGeometry();
            using(var g=cut.Open()){
                foreach(var fig in contours){
                    if(fig.lengths[0]>=cap)break;
                    g.BeginFigure(fig.points[0],false,false);
                    for(int j=1;j<fig.points.Length;j++){
                        double last=fig.lengths[j-1],next=fig.lengths[j];
                        if(next<=last)continue;
                        if(next<=cap)g.LineTo(fig.points[j],true,false);
                        else {
                            g.LineTo(fig.points[j-1]+((cap-last)/(next-last))*(fig.points[j]-fig.points[j-1]),true,false);
                            break;
                        }
                    }
                }
            }
            cut.Freeze();return cut;
        }
    }
    internal readonly List<Piece> Pieces=new List<Piece>();
    internal readonly Style Settings;
    internal readonly WelcomeFace Face;
    internal double Width,Height;
    internal int Rows,Clusters;
    internal struct Pose{
        internal double x,y,zoom;
    }
    internal struct State {
        internal double x,y,cap,fill,ink,nib;
        internal uint light,tint;
    }
    public StrokePlan(Style style,string fontFolder){
        Settings=style.Copy();
        Face=new WelcomeFace(fontFolder,style.Font);
        if(style.HasInk){Recorded(style,fontFolder);return;}
        string s=style.Shown;
        if(s.Length==0)return;
        M.FormattedText shaped=Face.Typeset(s,false);
        double width=Face.Tag=="signature"?ScriptWidth(s):shaped.WidthIncludingTrailingWhitespace;
        int[] indices=StringInfo.ParseCombiningCharacters(s);
        var lines=new List<string>();
        if(width>1810 && indices.Length>=2){
            double merit=double.MaxValue;int best=indices[indices.Length/2];
            for(int i=Math.Max(1,indices.Length/2-7);i<=Math.Min(indices.Length-1,indices.Length/2+7);i++){
                int cut=indices[i];string left=s.Substring(0,cut).Trim(),right=s.Substring(cut).Trim();
                if(left.Length==0||right.Length==0)continue;
                double taken=Face.Tag=="signature"?ScriptWidth(left):Face.Typeset(left,false).WidthIncludingTrailingWhitespace;
                double score=Math.Abs(taken-width*.5);
                if(char.IsWhiteSpace(s[cut])||char.IsWhiteSpace(s[cut-1]))score*=.36;
                if(score<merit){best=cut;merit=score;}
            }
            lines.Add(s.Substring(0,best).Trim());lines.Add(s.Substring(best).Trim());
        }else lines.Add(s);
        Rows=lines.Count;
        for(int j=0;j<Rows;j++){
            int at=Pieces.Count;
            if(Face.Tag=="signature")PenLine(lines[j]);else FontLine(lines[j]);
            if(Pieces.Count==at)continue;
            var b=W.Rect.Empty;
            for(int i=at;i<Pieces.Count;i++)b.Union(BoxOf(Pieces[i]));
            double mid=(b.Top+b.Bottom)*.5;
            for(int i=at;i<Pieces.Count;i++){
                Pieces[i].x-=(b.Left+b.Right)*.5;
                Pieces[i].y+=138*(j-(Rows-1)*.5)-mid;
            }
        }
        var total=W.Rect.Empty;
        foreach(var p in Pieces)total.Union(BoxOf(p));
        if(total.IsEmpty)return;
        Width=total.Width;Height=total.Height;
        double length=0;
        foreach(var p in Pieces){
            p.y-=(total.Top+total.Bottom)*.5;
            p.order=p.cluster/(double)Math.Max(1,Clusters-1);
            p.begin=length;length+=Math.Max(17,Math.Pow(p.length,.88)*(p.Open?1:.57))+3.5;
            p.end=length;
        }
        foreach(var p in Pieces){p.begin/=length;p.end/=length;}
    }
    static W.Rect BoxOf(Piece p){
        var rect=p.path.Bounds;rect.Offset(p.x,p.y);rect.Inflate(p.weight*.5,p.weight*.5);return rect;
    }
    static M.PathGeometry Part(M.PathGeometry all){
        return new M.PathGeometry{FillRule=all.FillRule,Transform=all.Transform};
    }
    static W.Rect Box(M.PathFigure figure,M.PathGeometry all) {
        var g=Part(all);g.Figures.Add(figure);return g.Bounds;
    }
    // The natural advance of each text element determines the cluster, without
    // shaping a second time. All contours of one cluster animate together.
    static List<M.Geometry> Groups(string source,M.FormattedText word,M.Geometry full){
        var flat=full.GetFlattenedPathGeometry(.075,M.ToleranceType.Absolute);
        var slots=new List<W.Rect>();
        var ranges=StringInfo.ParseCombiningCharacters(source);
        var paths=new List<M.PathGeometry>();
        for(int i=0;i<ranges.Length;i++) {
            int start=ranges[i],end=i+1<ranges.Length?ranges[i+1]:source.Length;
            if(string.IsNullOrWhiteSpace(source.Substring(start,end-start)))continue;
            var hi=word.BuildHighlightGeometry(new Pt(),start,end-start);
            if(hi==null||hi.Bounds.IsEmpty)continue;
            slots.Add(hi.Bounds);paths.Add(Part(flat));
        }
        if(slots.Count==0)return new List<M.Geometry>{full};
        foreach(M.PathFigure f in flat.Figures){
            var b=Box(f,flat);
            if(b.IsEmpty)continue;
            double x=b.Left+b.Width*.5;int best=0;double error=double.MaxValue;
            for(int i=0;i<slots.Count;i++){
                var zone=slots[i];
                double diff=Math.Max(0,Math.Max(zone.Left-x,x-zone.Right))+.0005*Math.Abs(x-zone.Left-zone.Width*.5);
                if(diff<error){error=diff;best=i;}
            }
            paths[best].Figures.Add(f);
        }
        var result=new List<M.Geometry>();
        foreach(var g in paths)if(g.Figures.Count>0 && !g.Bounds.IsEmpty)result.Add(g);
        if(result.Count==0)result.Add(full);
        return result;
    }
    void Add(M.Geometry geo,double x,double y,double pen,int cluster){
        if(geo==null||geo.Bounds.IsEmpty)return;
        if(geo.CanFreeze)geo.Freeze();
        var p=new Piece{path=geo,x=x,y=y,weight=pen,cluster=cluster};p.Measure();
        if(p.length>.00001)Pieces.Add(p);
    }
    void FontLine(string text){
        string s=text.EndsWith("：）",StringComparison.Ordinal)?text.Substring(0,text.Length-2)+":)":text;
        var word=Face.Typeset(s,false);
        var total=word.BuildGeometry(new Pt());
        foreach(var p in Groups(s,word,total))Add(p,0,0,0,Clusters++);
    }
    double ScriptWidth(string text){
        var chars=StringInfo.GetTextElementEnumerator(text);
        double x=0;
        while(chars.MoveNext()){
            string c=chars.GetTextElement();if(string.IsNullOrWhiteSpace(c)){x+=34;continue;}
            var rule=c.Length==1?ScriptFace.Lookup(c[0]):null;
            x+=rule!=null?rule.advance:Face.Typeset(c,false).WidthIncludingTrailingWhitespace+6;
            if(char.IsUpper(c[0]))x+=6;
        }
        return x;
    }
    void PenLine(string text){
        var chars=StringInfo.GetTextElementEnumerator(text);
        double x=0;
        while(chars.MoveNext()){
            string c=chars.GetTextElement();if(string.IsNullOrWhiteSpace(c)){x+=34;continue;}
            var rule=c.Length==1?ScriptFace.Lookup(c[0]):null;
            if(rule!=null){
                if(char.IsUpper(c[0])&&x>0)x+=8;
                for(int k=0;k<rule.paths.Length;k++)Add(rule.paths[k],x,0,rule.nib[k],Clusters);
                x+=rule.advance;
            }else{
                var word=Face.Typeset(c,false);
                var geo=word.BuildGeometry(new Pt());
                Add(geo,x+4,80-word.Baseline,0,Clusters);x+=word.WidthIncludingTrailingWhitespace+6;
            }
            Clusters++;
        }
    }
    internal Pose Place(double w,double h,bool swatch){
        if(swatch){
            double a=Math.Min((w-24)/Math.Max(1,Width),(h-16)/Math.Max(1,Height));
            return new Pose{x=w*.5,y=h*.50,zoom=Math.Min(a,.47*Settings.Size/100.0)};
        }
        double d=Math.Max(w,h*16.0/9)*167.5/1280*.825;
        double size=d*(Face.Tag=="signature"?.00288:.00240)*Settings.Size/100;
        double end=Math.Min(h*.947,h*.50+d*.5);
        size=Math.Min(size,Math.Min(w*.805,d*3.56)/Math.Max(1,Width));
        size=Math.Min(size,Math.Max(.01,(h*.957-end)/Math.Max(1,Height+52)));
        double y0=h*.5+.765*d+Math.Max(0,Height*size-.222*d)*.48;
        y0=Math.Max(y0,end+size*(Height*.5+20));
        y0=Math.Min(y0,h*.963-size*(Height*.5+20));
        return new Pose{x=w*.5,y=y0,zoom=size};
    }
    internal const double In=2.01,Still=3.24,Out=3.80;
    static double Unit(double v){return v<0?0:v>1?1:v;}
    static double Smooth(double a,double b,double t){
        double v=Unit((t-a)/(b-a));return v*v*v*(10+v*(-15+6*v));
    }
    static double Glide(double t){
        const double edge=.123;
        if(t<0)return 0;if(t>1)return 1;
        if(t<edge)return (t*.5-edge*Math.Sin(Math.PI*t/edge)/(2*Math.PI))/(1-edge);
        if(t>1-edge)return 1-Glide(1-t);
        return (t-edge*.5)/(1-edge);
    }
    static uint Mix(uint a,uint b,double r){
        var n=(uint)Math.Round(256*Unit(r));
        uint u=256-n;
        return (((a&0xFF00FF)*u+(b&0xFF00FF)*n)>>8 &0xFF00FF) | (((a&0x00FF00)*u+(b&0x00FF00)*n)>>8&0x00FF00);
    }
    internal State Evaluate(Piece p,double time,double z){
        var a=new State{x=p.x,y=p.y};
        if(time<In||time>=Out)return a;
        double k=p.order;
        double release=Smooth(3.346+.084*k,Out-.088+.088*k,time);
        double strength=.98*(1-release);
        bool writing=Settings.Mode=="pen";
        double light=0;
        a.cap=1;
        if(p.moments!=null){
            double q=Unit((time-In)/InkDuration);
            a.cap=p.RecordedCap(q);
            a.ink=a.cap>0?strength*Smooth(p.begin,p.begin+.026,q):0;
            light=.82*(1-Smooth(.0,.147,q-p.end));
        }else if(writing&&p.Open){
            // A paired prefix already has its stroke times on the recording
            // clock. Easing that clock again would delay the last letter.
            double q=Settings.HasInk?Unit((time-In)/InkDuration)
                :Glide((time-In)/(.48+.54*Unit((Clusters-2)/12.0)));
            double rel=(q-p.begin)/Math.Max(.00001,p.end-p.begin);
            a.cap=Unit(rel);
            // A continuous physical nib. Do not brighten the round caps at joins.
            a.ink=strength*Smooth(0,.055,time-In);
            if(a.cap<=.0001)a.ink=0;
            light=.855*(1-Smooth(.00,.164,q-p.end));
        }else if(writing){
            // Closed font contours are traced first, then a separate interior
            // is developed. No partial fill ever closes across an unfinished glyph.
            double pre=In+.569*k;
            if(Face.Tag=="signature"){
                double duration=.48+.54*Unit((Clusters-2)/12.0);
                pre=In+Math.Min(.64,duration*p.begin);
            }
            if(Settings.HasInk){
                pre=In+p.begin*.58;
                // Complete the last glyph's trace and fill before pen-down.
                time=In+(time-In)*(.58*PrefixShare+.422)/(InkDuration*PrefixShare);
            }
            a.cap=Glide((time-pre)/.342);
            a.ink=.86*strength*Smooth(pre,pre+.068,time)*(1-Smooth(pre+.269,pre+.422,time));
            a.fill=strength*Smooth(pre+.156,pre+.406,time);
            light=.666*(1-Smooth(pre+.286,pre+.51,time));
        }else{
            double spread=Math.Min(.45,.055*(Clusters-1));
            double when=In+.048+spread*k;
            // Fit the entire entrance into the prefix, keeping release on the
            // shared media clock calculated above.
            if(Settings.HasInk){
                double span=Settings.Mode=="rise"?.048+spread+.326:.576+.166;
                time=In+(time-In)*span/(InkDuration*PrefixShare);
            }
            double reveal;
            if(Settings.Mode=="rise"){
                double enter=Smooth(when,when+.326,time);
                a.y+=23*(1-enter);
                a.x+=(p.x*.018-2)*(1-enter);
                reveal=Smooth(when,when+.29,time);
                light=.55*(1-Smooth(when+.235,when+.45,time));
            }else{
                reveal=Smooth(In+.07+.145*k,In+.576+.166*k,time);
                light=.42*(1-Smooth(In+.42,In+.81,time));
            }
            if(p.Open)a.ink=strength*reveal;else a.fill=strength*reveal;
        }
        a.x-=p.x*.025*release;
        a.y-=(12+p.y*.018)*release;
        int tone=Settings.Tone;
        a.tint=Mix(Style.Swatches[tone],Style.Bright[tone],.22+light*.78);
        a.light=Mix(Style.Starts[tone],Style.Bright[tone],.29+light*.71);
        if(p.Open)a.light=a.tint;
        a.nib=p.Open?Math.Max(p.weight,Math.Min(7.45,1.32/Math.Max(z,.004))):Math.Max(1.84,Math.Min(4.05,1.06/Math.Max(z,.004)));
        return a;
    }
}
