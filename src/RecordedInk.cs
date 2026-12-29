using System;
using System.Collections.Generic;
using W=System.Windows;
using Pt=System.Windows.Point;
using M=System.Windows.Media;

// Preserve each pen lift, the order and the non-uniform speed of each line.
// Source points use tenths of a DIP on the fixed 720 by 210 writing area.
internal sealed partial class StrokePlan{
    const double InkDuration=1.095,PrefixShare=.34;
    internal static Pt PointAt(Handwriting.Sample[] line,int i){
        var b=line[i];
        if(i==0||i==line.Length-1)return new Pt(b.X*.1,b.Y*.1);
        var a=line[i-1];var c=line[i+1];
        return new Pt((a.X+4*b.X+c.X)/60.0,(a.Y+4*b.Y+c.Y)/60.0);
    }
    void Recorded(Style style,string folder){
        var ink=style.Personal.Signature;
        double leading=0,start=0;
        if(style.Personal.PairText&&style.Shown.Length!=0){
            Style plain=style.Copy();plain.Personal.UseInk=false;
            var prefix=new StrokePlan(plain,folder);
            start=PrefixShare;leading=prefix.Width+39;
            foreach(var p in prefix.Pieces){
                p.x+=prefix.Width*.5;p.begin*=start;p.end*=start;
                Pieces.Add(p);
            }
            Clusters=prefix.Clusters;
        }
        var box=W.Rect.Empty;
        foreach(var row in ink.Lines)foreach(var v in row)box.Union(new Pt(v.X*.1,v.Y*.1));
        double scale=Math.Min(112/Math.Max(50,box.Height),875/Math.Max(120,box.Width));
        double top=box.Top+box.Height*.5,total=0;
        // Relative times inside a stroke are kept intact. Ignore idle time
        // before the first mark and compress long rests between strokes.
        var clock=new List<double[]>();
        int last=ink.Lines[0][0].T;
        foreach(var row in ink.Lines){
            total+=Math.Min(240,Math.Max(0,row[0].T-last));
            var times=new double[Math.Max(2,row.Length)];times[0]=total;
            for(int i=1;i<row.Length;i++){
                total+=Math.Max(1,row[i].T-row[i-1].T);times[i]=total;
            }
            if(row.Length==1){total+=21;times[1]=total;}
            last=row[row.Length-1].T;clock.Add(times);
        }
        for(int k=0;k<ink.Lines.Length;k++){
            var row=ink.Lines[k];var tick=clock[k];
            bool dot=true;
            for(int i=1;i<row.Length;i++){
                if(row[i].X!=row[0].X||row[i].Y!=row[0].Y){dot=false;break;}
            }
            var points=new M.PointCollection();
            for(int i=0;i<(dot?1:row.Length);i++){
                var p=PointAt(row,i);
                points.Add(new Pt((p.X-box.Left)*scale,(p.Y-top)*scale));
            }
            // A stationary press can contain many samples. Give its round cap
            // a short centre line, preserving the full hold time at its ends.
            if(dot){
                points.Add(points[0]+new W.Vector(.12,0));
                if(tick.Length>2)tick=new[]{tick[0],tick[tick.Length-1]};
            }
            Pt first=points[0];points.RemoveAt(0);
            var f=new M.PathFigure{StartPoint=first,IsClosed=false,IsFilled=false};
            f.Segments.Add(new M.PolyLineSegment(points,true));
            var g=new M.PathGeometry();g.Figures.Add(f);
            int before=Pieces.Count;
            Add(g,leading,0,5.25,Clusters++);
            if(Pieces.Count==before)continue;
            var piece=Pieces[before];
            for(int j=0;j<tick.Length;j++)tick[j]=start+(1-start)*tick[j]/Math.Max(1,total);
            piece.begin=tick[0];piece.end=tick[tick.Length-1];piece.moments=tick;
        }
        var outer=W.Rect.Empty;
        foreach(var a in Pieces)outer.Union(BoxOf(a));
        if(outer.IsEmpty)return;
        Width=outer.Width;Height=outer.Height;Rows=1;
        foreach(var p in Pieces){
            p.x-=outer.Left+outer.Width*.5;p.y-=outer.Top+outer.Height*.5;
            p.order=p.cluster/(double)Math.Max(1,Clusters-1);
        }
    }
}
