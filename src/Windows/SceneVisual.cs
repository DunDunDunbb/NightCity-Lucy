// A custom scene has its own clock and never displays a frame from the
// built-in movie. The native vector pen stays alive all the way to landing.
using System;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.UI;
using Windows.UI.Composition;

internal static class SceneTiming {
    internal static double Ease(double start,double end,double t){return WelcomeLayer.Curve((t-start)/(end-start));}
    internal static double Shade(double t){return Ease(2.08,4.08,t);}
    internal static double Zoom(double t){return 1+.021*Ease(-.65,4.13,t);}
    internal static double Light(double t){return Ease(3.53,3.86,t);}
    internal static double Halo(double t){return Ease(2.55,3.92,t)*(1-Ease(4.12,5.20,t));}
    internal static double Contour(double t){
        double v=Math.Max(0,Math.Min(1,(t-3.55)/1.15));
        return v*.66+.34*WelcomeLayer.Curve(v);
    }
    internal static double Detail(double t,int j){return Ease(4.42+j*.137,4.61+j*.137,t);}
    internal static byte Channel(int a,int b,double mix){return (byte)Math.Round(a+(b-a)*mix);}
    internal static Color Sky(double time,double r){
        double bloom=Halo(time)*Math.Exp(-7*r*r);
        return Color.FromArgb((byte)Math.Round(255*Shade(time)),Channel(29,67,bloom),
                              Channel(35,81,bloom),Channel(60,124,bloom));
    }
}
internal sealed class SceneVisual:IDisposable{
    readonly SceneAsset asset;
    readonly FramePresenter image=new FramePresenter();
    ContainerVisual shell;
    SpriteVisual still,moving;
    CompositionSurfaceBrush photo,movie;
    MediaPlayerSurface surface;
    MediaPlayer player;
    MediaSource source;
    volatile bool ready,broken,ended;
    bool played,finished;
    double seen=-1;
    readonly Stopwatch wall=new Stopwatch();
    internal double Seconds {get{return wall.Elapsed.TotalSeconds;}}
    internal bool Prepared {get{return player==null||ready||broken;}}
    internal bool VideoStarted {get{return seen>=0;}}
    internal SceneVisual(SceneAsset input){asset=input;}
    static CompositionSurfaceBrush Brush(Compositor c,ICompositionSurface s){
        var b=c.CreateSurfaceBrush(s);b.Stretch=CompositionStretch.UniformToFill;
        b.BitmapInterpolationMode=CompositionBitmapInterpolationMode.Linear;
        b.HorizontalAlignmentRatio=.5f;b.VerticalAlignmentRatio=.5f;return b;
    }
    internal void Attach(Compositor c,ContainerVisual field){
        image.StartStill(c,PhotoReader.Read(asset.StillPath,0));
        shell=c.CreateContainerVisual();field.Children.InsertAtBottom(shell);
        photo=Brush(c,image.Surface);
        still=c.CreateSpriteVisual();still.Brush=photo;shell.Children.InsertAtBottom(still);
        if(asset.IsVideo&&SceneAsset.SoundFile(asset.ClipPath,SceneProfile.ClipLimit)){
            try{
                player=new MediaPlayer{AutoPlay=false,IsMuted=true,Volume=0,IsLoopingEnabled=false};
                player.CommandManager.IsEnabled=false;
                player.MediaOpened+=(p,e)=>{ready=true;};
                player.MediaEnded+=(p,e)=>{ended=true;};
                player.MediaFailed+=(p,e)=>{broken=true;};
                surface=player.GetSurface(c);player.SetSurfaceSize(new Windows.Foundation.Size(asset.W,asset.H));
                movie=Brush(c,surface.CompositionSurface);
                moving=c.CreateSpriteVisual();moving.Brush=movie;moving.Opacity=0;
                shell.Children.InsertAtTop(moving);
                source=MediaSource.CreateFromUri(new Uri(asset.ClipPath));player.Source=source;
            }catch{broken=true;}
        }
        Resize(field.Size);
    }
    internal void Resize(Vector2 size){
        still.Size=shell.Size=size;
        shell.CenterPoint=new Vector3(size.X*.5f,size.Y*.5f,0);
        if(moving!=null)moving.Size=size;
    }
    internal void Start(){
        if(player!=null&&!broken)try{player.Play();played=true;}catch{broken=true;}
        wall.Restart();
    }
    internal void Frame(double t){
        if(finished)return;
        if(t>=4.08){
            shell.Opacity=0;finished=true;
            if(played)try{player.Pause();}catch{}
            return;
        }
        if(moving!=null&&!broken&&played&&ready){
            double pos=player.PlaybackSession.Position.TotalSeconds;
            if(pos>.02&&seen<0)seen=t;
            if(seen>=0)moving.Opacity=(float)SceneTiming.Ease(seen,seen+.12,t);
        }
        float z=(float)SceneTiming.Zoom(t);
        shell.Scale=new Vector3(z,z,1);
        if(ended&&moving!=null&&seen<0)moving.Opacity=0;
    }
    public void Dispose(){
        wall.Stop();
        foreach(var v in new IDisposable[]{still,moving,photo,movie,shell,surface,player,source,image})
            if(v!=null)try{v.Dispose();}catch{}
    }
}
