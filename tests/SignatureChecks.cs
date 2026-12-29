using System;
using System.IO;
using System.Linq;
using P=Handwriting.Sample;

// Synthetic samples only. No input device, live preferences or media clock.
internal static class SignatureChecks {
    static int count;
    static void Check(bool ok,string item){
        if(!ok)throw new Exception("FAILED signature: "+item);
        count++;
    }
    static void Reject(Action action,string item){
        try{action();}catch(InvalidDataException){count++;return;}
        throw new Exception("NOT BLOCKED signature: "+item);
    }
    static bool Near(double a,double b){return Math.Abs(a-b)<.000001;}
    static Handwriting Read(params byte[] bytes){
        using(var s=new MemoryStream(bytes))using(var r=new BinaryReader(s))return Handwriting.Read(r);
    }
    static void Bounds(){
        Reject(()=>new Handwriting(null),"missing strokes");
        Reject(()=>new Handwriting(new P[0][]),"empty signature");
        Reject(()=>new Handwriting(new P[1][]),"missing stroke");
        Reject(()=>new Handwriting(new[]{new P[0]}),"empty stroke");
        foreach(var p in new[]{new P(-1,0,0),new P(0,-1,0),new P(7201,0,0),new P(0,2101,0),
                               new P(0,0,-1),new P(0,0,180001)}){
            Reject(()=>new Handwriting(new[]{new[]{p}}),"coordinate or time outside pad");
        }
        var a=new P(0,0,0);var b=new P(7200,2100,180000);
        Reject(()=>new Handwriting(new[]{new[]{b,a}}),"time reversal");
        Reject(()=>new Handwriting(new[]{new[]{b},new[]{a}}),"time reversal between strokes");
        Reject(()=>new Handwriting(Enumerable.Repeat(new[]{a},73).ToArray()),"stroke limit");
        Reject(()=>new Handwriting(new[]{new P[6000],new[]{a}}),"cumulative sample limit");
        Check(Read(0)==null,"absent signature marker");
        Reject(()=>Read(73),"encoded stroke limit");
        Reject(()=>Read(1,0,0),"encoded empty stroke");
        Reject(()=>Read(1,0x71,0x17),"encoded 6001 samples before allocation");
        Reject(()=>Read(1,1,0,0xff,0xff,0,0,0,0,0,0),"encoded coordinate");
        var paths=Enumerable.Repeat(new[]{a},72).ToArray();
        paths[71]=new P[6000-71];paths[71][5928]=b;
        var ink=new Handwriting(paths);
        paths[71][5928]=a;
        Check(ink.Count==6000&&ink.Duration==180000&&ink.Lines[71][5928].X==7200,"limits and input copy");
        var profile=new SceneProfile{UseInk=true,PairText=true,Signature=ink};
        var bytes=profile.Encode();
        var copy=SceneProfile.Decode(bytes,".");
        Check(bytes.Length<=SceneProfile.Limit&&copy.Same(profile)&&copy.Signature.Lines.Length==72,
              "full signature and switches survive profile round trip");
        Reject(()=>new SceneProfile{UseInk=true}.Validate(),"enable without recording");
    }
    static Style Example(){
        // Equal distances take 90 and 10 ms. A 350 ms pen lift is capped at
        // 240, tied samples get 1 ms, then a 38 ms pause and a 21 ms dot.
        var ink=new Handwriting(new[]{
            new[]{new P(6000,400,700),new P(5000,400,790),new P(4000,400,800)},
            new[]{new P(300,900,1150),new P(1300,900,1150)},
            new[]{new P(0,0,1188)}
        });
        return new Style{Text="DunGlow",Personal=new SceneProfile{UseInk=true,Signature=ink}};
    }
    static void Timing(){
        var corner=new[]{new P(0,0,0),new P(300,600,5),new P(600,0,8)};
        var mid=StrokePlan.PointAt(corner,1);
        Check(Near(mid.X,30)&&Near(mid.Y,40)&&Near(StrokePlan.PointAt(corner,0).X,0)
              &&Near(StrokePlan.PointAt(corner,2).X,60),"smooth interior only");
        var s=Example();var plan=new StrokePlan(s,".");
        Check(s.Personal.Signature.Count==6&&plan.Rows==1&&plan.Clusters==3&&plan.Pieces.Count==3,
              "one independent path per stroke");
        var a=plan.Pieces[0];var b=plan.Pieces[1];var dot=plan.Pieces[2];
        Check(a.contours[0].points[0].X>a.contours[0].points[2].X&&a.path.Bounds.Left>b.path.Bounds.Right,
              "preserve right-to-left movement and stroke order");
        Check(Near(a.begin,0)&&Near(a.moments[1],90.0/400)&&Near(a.end,.25),"ignore lead-in, keep cadence");
        Check(Near(b.begin,.85)&&Near(b.end,341.0/400)&&Near(dot.begin,379.0/400)&&Near(dot.end,1),
              "long and short lifts, tied times, single tap");
        Check(Near(a.RecordedCap(.1125),.25)&&Near(a.RecordedCap(.225),.5)
              &&Near(a.RecordedCap(.2375),.75),"interpolate by sample time and arc length");
        Check(Math.Abs(a.To(a.RecordedCap(.225)).Bounds.Width-a.path.Bounds.Width*.5)<.001,
              "preview trims the measured path at the timed tip");
        foreach(string mode in Style.Motions){
            plan.Settings.Mode=mode;
            var half=plan.Evaluate(a,StrokePlan.In+1.095*.225,1);
            var lifted=plan.Evaluate(b,StrokePlan.In+1.095*.5,1);
            Check(Near(half.cap,.5)&&half.ink>.95&&lifted.cap==0&&lifted.ink==0,"pen lift "+mode);
            foreach(var piece in plan.Pieces){
                var visible=plan.Evaluate(piece,StrokePlan.Still,1);
                Check(piece.Open&&piece.contours.Count==1&&piece.moments.Length==piece.contours[0].points.Length
                      &&visible.cap==1&&visible.ink>.95&&visible.fill==0,"complete open stroke "+mode);
                Check(plan.Evaluate(piece,StrokePlan.In-.01,1).ink==0&&plan.Evaluate(piece,StrokePlan.Out,1).ink==0,
                      "outside playback "+mode);
            }
        }
    }
    static void Dots(){
        foreach(int n in new[]{1,2,4}){
            var row=Enumerable.Range(0,n).Select(i=>new P(123,456,i*10)).ToArray();
            var s=Example();
            s.Personal.Signature=new Handwriting(new[]{row,new[]{new P(140,456,40),new P(200,456,100)}});
            var plan=new StrokePlan(s,".");
            Check(plan.Pieces.Count==2&&plan.Clusters==2,"retain stationary press "+n);
            var dot=plan.Pieces[0];
            Check(dot.length>0&&dot.length<dot.weight&&dot.moments.Length==2&&Near(dot.RecordedCap(dot.end/2),.5),
                  "visible dot with valid timing "+n);
            if(n>1)Check(Near(dot.end,(n-1)*.1)&&Near(plan.Pieces[1].begin,.4),"held dot duration "+n);
        }
    }
    static void Paired(){
        var s=Example();
        s.Personal.PairText=true;
        foreach(string text in new[]{"DunGlow","你好",new string('M',40)}){
            s.Text=text;
            var plain=s.Copy();plain.Personal.UseInk=false;
            var prefix=new StrokePlan(plain,".");var plan=new StrokePlan(s,".");
            int n=prefix.Pieces.Count;
            Check(n>0&&plan.Pieces.Count==n+3&&plan.Clusters==prefix.Clusters+3,"paired counts "+text);
            var first=plan.Pieces[n];
            Check(Near(first.begin,.34)&&Near(first.end,.34+.66*.25)&&Near(plan.Pieces[n+2].end,1),
                  "reserve prefix without changing the relative cadence");
            double left=plan.Pieces.Skip(n).Min(p=>p.x+p.path.Bounds.Left-p.weight/2);
            Check(plan.Pieces.Take(n).All(p=>p.moments==null&&p.end<=first.begin
                  &&p.x+p.path.Bounds.Right+p.weight/2<left),"prefix left of pen strokes");
            foreach(string mode in Style.Motions){
                plan.Settings.Mode=mode;
                double start=StrokePlan.In+1.095*first.begin;
                Check(plan.Evaluate(first,start-.001,1).ink==0,"wait for prefix "+mode);
                foreach(var p in plan.Pieces.Take(n)){
                    var done=plan.Evaluate(p,start,1);
                    Check(Near(done.cap,1)&&Near(done.x,p.x)&&Near(done.y,p.y)&&(p.Open?done.ink:done.fill)>.95,
                          "prefix complete by pen-down "+mode+" "+text);
                }
            }
        }
        s.Text=" ";
        var solo=new StrokePlan(s,".");
        Check(solo.Pieces.Count==3&&solo.Pieces[0].begin==0,"no blank prefix delay");
        s.Visible=false;
        Check(!s.HasCaption&&new StrokePlan(s,".").Pieces.Count==0,"hidden recording stays hidden");
    }
    internal static int Run(){
        count=0;
        Bounds();Timing();Dots();Paired();
        Console.WriteLine("PASS "+count+" signature checks.");
        return count;
    }
}
