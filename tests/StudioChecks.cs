// LayoutCheck's existing offscreen window only. No file dialogs, updates,
// launches or persistence actions. Each visit ends with Cancel.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NightCity.WelcomeDesk;
using S=global::Style;

internal static class StudioChecks {
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    static int count;
    static void Check(bool ok,string name){
        if(!ok)throw new Exception("Personalization: "+name);
        count++;
    }
    static S Model(Studio w,string field){
        var info=typeof(Studio).GetField(field,Instance);
        if(info==null)throw new MissingFieldException(typeof(Studio).FullName,field);
        return (S)info.GetValue(w);
    }
    static void Settle(Studio w){
        w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
        w.UpdateLayout();
    }
    static void Click(Studio w,string name){
        Click(w,w.Find<ButtonBase>(name),name);
    }
    static void Click(Studio w,ButtonBase button,string name){
        Check(button!=null&&button.IsVisible&&button.IsEnabled&&button.IsHitTestVisible,"inactive "+name);
        var toggle=button as CheckBox;
        if(toggle!=null)toggle.IsChecked=toggle.IsChecked!=true;
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Settle(w);
    }
    static Rect Bounds(FrameworkElement control,Grid shell){
        return new Rect(control.TranslatePoint(new Point(),shell),control.RenderSize);
    }
    static void Visit(Studio w,string entry,int index){
        Click(w,entry);
        Check(w.Find<Grid>("Personal").IsVisible,"panel hidden after "+entry);
        for(int i=0;i<5;i++)
            Check(w.Find<FrameworkElement>("Page"+i).IsVisible==(i==index),entry+" page "+i);
        Check(!String.IsNullOrWhiteSpace(w.Find<TextBlock>("PersonalTitle").Text),"missing title "+entry);
    }
    static void Paint(Studio w,string proof,string name,int index,params string[] controls){
        Settle(w);
        var shell=w.Find<Grid>("Shell");
        var body=Bounds(w.Find<Grid>("PersonalBody"),shell);
        var page=w.Find<FrameworkElement>("Page"+index);
        var area=Bounds(page,shell);
        var actions=Bounds(w.Find<StackPanel>("PersonalActions"),shell);
        var canvas=new Rect(shell.RenderSize);
        canvas.Inflate(1,1); // Device-pixel rounding at fractional display scales.
        Check(canvas.Contains(body)&&canvas.Contains(actions)&&actions.Top>=body.Bottom-1,name+" footer");
        body.Inflate(1,1);
        Check(page.IsVisible&&area.Width>650&&area.Height>300&&body.Contains(area),name+" content area");
        var visible=page.TransformToAncestor(shell).TransformBounds(VisualTreeHelper.GetDescendantBounds(page));
        Check(body.Contains(visible),name+" content overflows "+visible);
        foreach(string key in controls.Concat(new[]{"Nav0","Nav1","Nav2","Nav3","Nav4","CancelPage","ApplyPage","SavePage"})){
            var item=w.Find<FrameworkElement>(key);
            Check(item!=null&&item.IsVisible&&item.ActualWidth>=18&&item.ActualHeight>=16&&
                canvas.Contains(Bounds(item,shell)),name+" layout "+key);
        }
        var frame=new RenderTargetBitmap((int)shell.Width,(int)shell.Height,96,96,PixelFormats.Pbgra32);
        frame.Render(shell);
        // Check page pixels independently of the ever-present header and navigation.
        var region=index==1?Bounds(w.Find<Grid>("Sheet"),shell):area;
        var crop=new Int32Rect((int)region.X,(int)region.Y,(int)region.Width,(int)region.Height);
        var pixels=new byte[crop.Width*crop.Height*4];
        frame.CopyPixels(crop,pixels,crop.Width*4,0);
        int bright=0;
        for(int i=0;i<pixels.Length;i+=4)if(pixels[i+1]>160&&pixels[i+2]>145)bright++;
        Check(bright>(index==1?1500:200),name+" empty render");
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(frame));
        using(var file=File.Create(Path.Combine(proof,name+".png")))png.Save(file);
    }
    static Handwriting.Sample[] Stroke(string path,int n,int start){
        var curve=PathGeometry.CreateFromGeometry(Geometry.Parse(path));
        var row=new Handwriting.Sample[n];
        for(int i=0;i<n;i++){
            Point p,tangent;
            curve.GetPointAtFractionLength(i/(n-1.0),out p,out tangent);
            row[i]=new Handwriting.Sample((int)Math.Round(p.X*10),(int)Math.Round(p.Y*10),start+8*i);
        }
        return row;
    }
    static SignaturePad WriteSample(Studio w){
        var pad=w.Find<Grid>("Sheet").Children.OfType<SignaturePad>().Single();
        var sample=new Handwriting(new[]{
            Stroke("M117 128 C181 165 304 27 258 32 C218 33 168 165 227 141 "+
                   "C273 123 271 81 249 109 C213 160 305 141 346 65 "+
                   "C400 -22 267 124 311 140 C338 150 389 81 370 91 "+
                   "C338 117 371 163 410 106 C380 160 456 114 476 91 "+
                   "C436 144 512 130 585 75",220,0),
            Stroke("M185 174 C250 150 441 145 547 150 C495 153 437 162 403 176",90,1910)
        });
        pad.LoadInk(sample);
        typeof(SignaturePad).GetMethod("Notify",Instance).Invoke(pad,null);
        Settle(w);
        var ink=Model(w,"draft").Personal.Signature;
        Check(ink!=null&&ink.Count==sample.Count&&ink.Lines.Length==2,"sample not in draft");
        Check(!w.Find<TextBlock>("WriteHint").IsVisible,"ink obscured by placeholder");
        return pad;
    }
    static string Disk(){
        var snapshot=new System.Text.StringBuilder();
        foreach(string name in new[]{"Welcome.txt","Welcome.font",S.FileName,SceneProfile.FileName})
        foreach(string suffix in new[]{"",".bak"}){
            string file=Path.Combine(WelcomeStore.Folder,name+suffix);
            snapshot.Append(name).Append(suffix).Append('=');
            if(File.Exists(file))snapshot.Append(File.GetLastWriteTimeUtc(file).Ticks).Append('/')
                .Append(Convert.ToBase64String(File.ReadAllBytes(file)));
            snapshot.AppendLine();
        }
        return snapshot.ToString();
    }
    static void Cancel(Studio w,S original,string before){
        Click(w,"CancelPage");
        Check(!w.Find<Grid>("Personal").IsVisible&&w.Find<Grid>("Workspace").IsEnabled&&
            w.Find<Grid>("Workspace").IsVisible&&Model(w,"draft")==null,"return to preview");
        Check(original.Same(Model(w,"style"))&&w.Find<TextBox>("Caption").Text==original.Text,"draft leaked to preview");
        Check(Disk()==before,"cancel changed preferences or backups");
    }
    internal static int Run(Studio w,string proof){
        count=0;
        Check(!w.ShowActivated&&!w.ShowInTaskbar&&w.Left+w.ActualWidth<SystemParameters.VirtualScreenLeft,"expected offscreen test host");
        var original=Model(w,"style").Copy();
        Check(original.Personal.Same(new SceneProfile()),"use a clean test package for proof images");
        string before=Disk();
        Visit(w,"Custom",0);
        Check(w.Find<UniformGrid>("Library").Children.Count>=2,"missing built-in backgrounds");
        Click(w,"Shuffle");
        Check(Model(w,"draft").Personal.Shuffle,"random playback");
        var choices=w.Find<UniformGrid>("Library").Children.OfType<Grid>()
            .SelectMany(card=>card.Children.OfType<CheckBox>()).ToArray();
        Check(choices.Length==2&&choices.All(box=>box.IsChecked==true),"random background choices");
        Click(w,choices[0],"exclude first background");
        Check(Model(w,"draft").Personal.Pool(false).Count==1,"exclude from random playback");
        Click(w,choices[0],"include first background");
        Check(Model(w,"draft").Personal.Pool(false).Count==2,"restore random playback pool");
        Paint(w,proof,"library",0,"Library","ImportScene","Shuffle");

        Visit(w,"Nav1",1);
        var pad=WriteSample(w);
        Paint(w,proof,"signature",1,"Sheet","UndoInk","ClearInk","ReplayInk","UseInk","PairText");
        Click(w,"ReplayInk");
        Check(pad.IsReplaying,"replay did not start");
        Visit(w,"Nav2",2);
        Check(!pad.IsReplaying,"replay continued after navigation");
        Check(!w.Find<TextBox>("Greeting0").IsEnabled,"fixed greeting still editable by period");
        Click(w,"Timed");
        var messages=new[]{"早安，今天也加油","午安，休息一下吧","晚上好，欢迎回来","夜深了，早点休息吧"};
        for(int i=0;i<messages.Length;i++){
            var box=w.Find<TextBox>("Greeting"+i);
            Check(box.IsEnabled&&!box.IsReadOnly,"greeting disabled "+i);
            box.Text=messages[i];
        }
        var each=w.Find<Button>("Every");var daily=w.Find<Button>("Daily");
        string selected=each.Background.ToString();
        Click(w,"Daily");
        Check(Model(w,"draft").Personal.Daily&&daily.Background.ToString()==selected&&
            each.Background.ToString()!=selected,"daily frequency");
        Click(w,"Every");
        Check(!Model(w,"draft").Personal.Daily&&each.Background.ToString()==selected&&
            daily.Background.ToString()!=selected,"every launch frequency");
        Click(w,"Daily");
        var sample=Model(w,"draft").Copy();
        var settings=sample.Personal;
        Check(settings.Timed&&settings.Daily&&settings.PairText&&settings.Greetings.SequenceEqual(messages),"timed greeting draft");
        for(int i=0;i<4;i++){
            sample.PreviewPeriod=i;
            Check(sample.Greeting==messages[i],"period preview "+i);
        }
        Paint(w,proof,"schedule",2,"Timed","Greeting0","Greeting1","Greeting2","Greeting3","Daily","Every");

        Visit(w,"Nav3",3);
        Check(w.Find<CheckBox>("ShareInk").IsChecked==false,"sharing ink must be opt-in");
        Paint(w,proof,"themes",3,"ExportTheme","ShareInk","ImportTheme","Migrate");
        Visit(w,"Nav4",4);
        Check(w.Find<Image>("AboutLogo").Source!=null&&!String.IsNullOrWhiteSpace(w.Find<TextBlock>("Version").Text),"missing brand or version");
        Paint(w,proof,"about",4,"AboutLogo","Version","UpdateState");
        Visit(w,"Nav0",0);
        Check(w.Find<CheckBox>("Shuffle").IsChecked==true&&Model(w,"draft").Personal.Same(settings),"navigation lost draft");
        Cancel(w,original,before);

        Visit(w,"SignNow",1);
        Check(pad.Read()==null&&Model(w,"draft").Personal.Signature==null,"cancel retained ink");
        pad=WriteSample(w);
        Click(w,"UndoInk");
        Check(pad.Read()!=null&&pad.Read().Lines.Length==1,"undo pen stroke");
        Click(w,"ClearInk");
        Check(pad.Read()==null&&Model(w,"draft").Personal.Signature==null&&
            !w.Find<Button>("ReplayInk").IsEnabled&&w.Find<TextBlock>("WriteHint").IsVisible,"clear pen strokes");
        Cancel(w,original,before);
        Visit(w,"Preferences",2);
        Check(Model(w,"draft").Personal.Same(original.Personal)&&w.Find<CheckBox>("Timed").IsChecked==false,"cancel retained schedule");
        for(int i=0;i<4;i++)Check(w.Find<TextBox>("Greeting"+i).Text==original.Personal.Greetings[i],"cancel retained greeting "+i);
        Cancel(w,original,before);
        Visit(w,"Sharing",3);
        Cancel(w,original,before);
        Console.WriteLine("PASS personalization pages and cancel checks "+count);
        return count;
    }
}
