// Exercise the actual native animation on a blank theme-colour surface.
// Captures only this program's own offscreen HWND. No Codex window involved.
using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Threading;
using System.Globalization;
using System.Collections.Generic;
sealed class LiveLayerCheck:NativeWindow {
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
 [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint key,byte alpha,uint flags);
 [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint period);
 [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint period);
 static readonly CultureInfo ci=CultureInfo.InvariantCulture;
 static double Now {get{return Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;}}
 [STAThread] static int Main(string[] args) {
    timeBeginPeriod(1);
    try{return new LiveLayerCheck().Run(args);}
    catch(Exception e){Console.WriteLine(e);return 8;}
    finally{timeEndPeriod(1);}
 }

 static void Pump(){Application.DoEvents();Thread.Sleep(2);}
 [DllImport("dwmapi.dll")] static extern int DwmFlush();
 static void Drain(WindowFeed reader){
    byte[] data;int w,h;long tick;
    for(int k=0;k<3;k++)reader.TryGet(out data,out w,out h,out tick);
 }
 static byte[] WaitDraw(WindowFeed reader,int w,int h,double after) {
    byte[] data;int dw,dh;long tick;
    double timeout=Now+1.35;
    while(Now<timeout){
        Pump();
        if(reader.TryGet(out data,out dw,out dh,out tick)&&tick*1e-7>=after && dw==w && dh==h)
             return data;
    }
    throw new Exception("Offscreen composition did not update");
 }
 bool Test(string[] a){
    int w=1280,h=720;
    bool ink=a[0]=="ink";
    int x=SystemInformation.VirtualScreen.Left-w-540;
    var host=this;
    host.CreateHandle(new CreateParams{Style=unchecked((int)0x80000000),ExStyle=0x08280080,X=x,Y=0,Width=w,Height=h});
    if(!SetLayeredWindowAttributes(host.Handle,0,255,2))return false;
    double open=Now;
    using(var film=new WelcomeLayer()){
        film.Init(host.Handle,w,h,Path.GetFullPath("app/Resources/Ink-Stream.mp4"),true,ink);
        film.Startup(0);
        if(!film.HasVector||film.CaptionError!="none")throw new Exception("Overlay initialization failed.");
        if(!SetWindowPos(host.Handle,new IntPtr(-2),x,0,w,h,0x250))return false;
        while(!film.opened&&film.failure==null&&Now-open<6)Pump();
        if(!film.opened||Math.Abs(film.duration-13.6)>.003)return false;
        double seek=Now;
        film.Cue(ink);
        while(!film.CueReady&&Now-seek<2.0)Pump();
        double initTime=film.Position;
        if(!film.CueReady||Math.Abs(initTime-(ink?0:1.8))>.10)throw new Exception("Cue "+initTime);
        Console.WriteLine("Scene "+a[0]+" open="+(seek-open).ToString("F3")+" seek="+(Now-seek).ToString("F3")+" decoder="+initTime+" glyphs="+film.CaptionRuns+" strokes="+film.Strokes);
        using(var feed=new WindowFeed(host.Handle,true)){
        int count=0,glyph=0,fades=0;
        bool first=false,clear=false;
        double minimum=255,maximum=0;
        int samples=0,outside=0;
        double rest=Now+.125;
        while(Now<rest){Pump();Drain(feed);}
        double start=Now,fade=-1,tick=0,max=0,last=-9,wall=0;
        long previous=0,lastFingerprint=-1;
        double peakGap=0;
        int changes=0,over25=0;
        var m=new MarkLocator.Match{X=747,Y=306,Size=37.63,Paper=0x171819,Ink=0x5D5D5E,Confidence=1};
        film.Play();
        while(Now-start<10){
            Application.DoEvents();
            double pos=film.Position-1.80;
            if(pos<last-.06||film.ended||film.failure!=null)throw new Exception("Decoder timeline broke");
            if(pos>last+.001){
                if(last>-8)max=Math.Max(max,pos-last);
                count++;last=pos;
            }
            double elapsed=pos+(ink?1.8:0);
            if(elapsed<.30)film.Startup(elapsed);
            if(pos>2.01&&pos<3.8)glyph++;
            byte[] px;int fw,fh;long stamp;
            if(feed.TryGet(out px,out fw,out fh,out stamp)){
                double alpha=0,avg=0;int t=0;
                for(int k=0;k<px.Length;k+=1276){alpha+=px[k+3];avg+=px[k+1];t++;}
                alpha/=t;avg=alpha>.1?avg/t*255/alpha:0;
                // Compare actual output samples during the ink-to-color transition.
                // Opacity changes and repeated DWM paints do not count as new frames.
                if(ink && elapsed>=.22 && elapsed<1.90 && alpha>=254){
                    long fingerprint=0;
                    unchecked {for(int k=0;k<px.Length;k+=3988)fingerprint=fingerprint*31+px[k+1];}
                    if(fingerprint!=lastFingerprint){
                        if(previous>0){
                            double gap=(stamp-previous)*.0001;
                            if(gap>25)over25++;
                            peakGap=Math.Max(gap,peakGap);
                        }
                        lastFingerprint=fingerprint;previous=stamp;changes++;
                    }
                }
                if(elapsed<.6 && alpha>20){
                    if(!first){Console.WriteLine("First visible own-layer sample: elapsed="+elapsed.ToString("F3")+" mean green="+avg.ToString("F1"));first=true;}
                    minimum=Math.Min(minimum,avg);maximum=Math.Max(maximum,avg);samples++;
                }
                if(elapsed>.3&&fade<0&&alpha<242)outside++;
                if(tick>.92 && alpha<12)clear=true;
            }
            film.ClockTitle(pos);
            if(fade<0&&pos>=Style.Gate){
                film.BeginMark(m);fade=Now;
            }
            if(fade>=0){
                tick=(Now-fade)/Style.Span;
                film.Blend(tick);
                fades++;
                if(tick>=1){wall=Now-start;break;}
            }
            Thread.Sleep(ink&&elapsed<2?1:6);
        }
        Console.WriteLine("real-time updates="+count+" text="+glyph+" fade="+fades+" peak media delta="+max.ToString("F4")+" duration="+wall.ToString("F3")+" landing="+film.X+","+film.Y+","+film.Edge);
        Console.WriteLine("Early valid samples="+samples+" luminance proxy min="+minimum.ToString("F2")+" max="+maximum.ToString("F2")+" midstream alpha gaps="+outside+" end clear="+clear);
        if(ink){
            Console.WriteLine("Ink surface="+(film.DirectFrames?"D3D11":"system")+" distinct="+changes+
                " max sample gap ms="+peakGap.ToString("F2",ci)+" gaps above 25ms="+over25);
            // Sampling cadence depends on the display, driver and desktop load.
            if(changes<12||peakGap>500)return false;
        }
        if(!first||outside!=0||!clear||minimum<(ink?10:65))return false;
        if(count<90||glyph<65||fades<50||Math.Abs(wall-(4.58+(ink?1.8:0)))>.45||Math.Abs(film.X-m.X)>.02||Math.Abs(film.Edge-m.Size)>.02)return false;
    }
    }
    host.DestroyHandle();return true;
 }
 int Run(string[] a){return Test(a)?0:9;}
}