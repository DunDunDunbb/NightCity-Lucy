// Local, user-initiated full resolution trial. Never activates Codex or
// reads its window. The current editor draft is passed in memory on a fresh
// STA so free-threaded Media Foundation cannot block the settings window.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;
namespace NightCity.WelcomeDesk {
internal sealed class StudioPlayer:NativeWindow {
    readonly IntPtr owner;
    readonly Style draft;
    volatile bool cancel;
    internal void Cancel(){cancel=true;}
    internal StudioPlayer(IntPtr editor,Style value){owner=editor;draft=value.Copy();}
    [DllImport("user32.dll")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")]static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint colour,byte alpha,uint flags);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern IntPtr SetCursor(IntPtr cursor);
    [DllImport("winmm.dll")]static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")]static extern uint timeEndPeriod(uint ms);
    static double Now{get{return Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;}}
    bool Active{
        get{
#if TEST_HOST
            return !cancel;
#else
            return !cancel && owner!=IntPtr.Zero && GetForegroundWindow()==owner;
#endif
        }
    }
    protected override void WndProc(ref Message msg){
        if(msg.Msg==0x21){msg.Result=new IntPtr(3);return;} // MA_NOACTIVATE
        if(msg.Msg==0x20){SetCursor(IntPtr.Zero);msg.Result=new IntPtr(1);return;}
        if(msg.Msg==0x202||msg.Msg==0x205){Cancel();return;}
        base.WndProc(ref msg);
    }
    internal void Start(Action<int> complete){
        var thread=new Thread(delegate(){
            int result=6;
            bool fine=timeBeginPeriod(1)==0;
            try{result=Play();}
            catch(Exception error){
#if TEST_HOST
                Console.WriteLine(error);
#endif
                GC.KeepAlive(error);
            }
            finally{
                if(Handle!=IntPtr.Zero)DestroyHandle();
                if(fine)timeEndPeriod(1);
            }
            complete(result);
        });
        thread.IsBackground=true;thread.Name="NightCity full-size preview";
        thread.SetApartmentState(ApartmentState.STA);thread.Start();
    }
    static void Pump(){Application.DoEvents();Thread.Sleep(4);}
    int Play(){
        if(!Active)return 3;
        if(!ShareHost.Intact())return 4;
        Rectangle screen=Screen.FromHandle(owner).Bounds;
        IntPtr place=new IntPtr(-1);
#if TEST_HOST
        screen=new Rectangle(SystemInformation.VirtualScreen.Left-2050,0,1600,900);
        place=new IntPtr(-2);
#endif
        int w=screen.Width,h=screen.Height;
        CreateHandle(new CreateParams{Caption="NightCity · 试播",Style=unchecked((int)0x80000000),
            ExStyle=0x08280080,X=screen.Left,Y=screen.Top,Width=w,Height=h});
        if(!SetLayeredWindowAttributes(Handle,0,255,2))return 6;
        using(var film=new WelcomeLayer()){
            film.PreviewStyle=draft;
            film.Init(Handle,w,h,ShareHost.Stream,true,draft.Scene=="ink");
            if(film.CaptionError!="none"||draft.Shown.Length>0&&film.CaptionRuns==0)return 17;
            if(!film.HasVector)return 6;
            double r=Math.Min(w/1633.0,h/871.0);
            var pose=new MarkLocator.Match{X=w*.5+r*132.5,Y=h*.5-r*81.5,
                Size=48*r,Paper=0x171819,Ink=0x5D5D5E,Confidence=1};
            film.DemoMark(pose);
            double limit=Now+7;
            while(Active&&!film.opened&&film.failure==null&&Now<limit)Pump();
            if(!Active)return 3;
            if(!film.opened||film.failure!=null||film.width!=3840||film.height!=2160)return 6;
            film.Cue(draft.Scene=="ink");
            while(Active&&!film.CueReady&&film.failure==null&&Now<limit)Pump();
            if(!Active)return 3;
            if(!film.CueReady||film.failure!=null)return 6;
            // A transparent surface is attached only after cueing the correct IDR.
            film.Startup(0);
            if(!SetWindowPos(Handle,place,screen.Left,screen.Top,w,h,0x250))return 6;
            double from=Now, fade=-1, prev=-10, alive=from;
            film.Play();
            bool entered=false;
            while(Active&&Now-from<10){
                Application.DoEvents();
                double pos=film.Position-1.8,elapsed=pos+draft.Delay;
                if(film.ended||film.failure!=null||pos<prev-.12)return 6;
                if(pos>prev+.001){alive=Now;prev=pos;}
                if(Now-alive>1.3)return 6;
                if(!entered){film.Startup(elapsed);entered=elapsed>=.16;}
                film.ClockTitle(pos);
                if(fade<0&&pos>=Style.Gate){film.BeginMark(pose);fade=Now;}
                if(fade>=0){
                    var t=(Now-fade)/Style.Span;
                    film.Blend(Math.Min(t,1));
                    // Hand the screen back to the editor without a cut.
                    if(t>=.86)film.Retreat((t-.86)/.20);
                    if(t>=1.06){
#if TEST_HOST
                        Console.WriteLine("Playback "+draft.Scene+" "+film.CaptionFace+" strokes="+film.Strokes+" runs="+film.CaptionRuns+" seconds="+(Now-from).ToString("F3"));
                        if(Math.Abs(Now-from-draft.Seconds)>.55)return 19;
                        if(draft.Visible!=(film.CaptionRuns>0))return 20;
#endif
                        return 0;
                    }
                }
                Thread.Sleep(5);
            }
            return Active?6:3;
        }
    }
}
}
