using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NightCity.WelcomeDesk;
class LayoutCheck{
    static Studio win;
    static int num;
    static void Check(bool ok,string name){if(!ok)throw new Exception(name);num++;}
    static void Pump(int delay){
        var t=Stopwatch.StartNew();
        do{win.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));Thread.Sleep(3);}while(t.ElapsedMilliseconds<delay);
    }
    static void Paint(string id,double factor=1){
        var box=win.Find<Grid>("Shell");
        box.UpdateLayout();Pump(38);
        var f=new RenderTargetBitmap((int)(1016*factor),(int)(664*factor),96*factor,96*factor,PixelFormats.Pbgra32);
        f.Render(box);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(f));
        using(var file=File.Create("proof/"+id+".png"))enc.Save(file);
    }
    static void Click(string key){win.Find<Button>(key).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));}
    static void Trial(int cancelAt=-1){
        var shell=win.Find<Grid>("Shell");
        var label=win.Find<TextBlock>("Status");
        var t=Stopwatch.StartNew();
        Click("Rehearse");
        var started=win.Trial;
        Check(started!=null&&!shell.IsHitTestVisible,"trial missing");
        Click("Rehearse");
        Check(win.Trial==started,"duplicate trial");
        while(t.ElapsedMilliseconds<15700 && win.Trial!=null){
            Pump(30);
            if(cancelAt>=0 && t.ElapsedMilliseconds>cancelAt)started.Cancel();
        }
        Console.WriteLine("Trial ms="+t.ElapsedMilliseconds+" status="+label.Text);
        Check(win.Trial==null&&shell.IsHitTestVisible,"trial did not exit");
        Check(label.Text=="有未保存的更改"|| label.Text=="启动时自动保存当前设置","unexpected "+label.Text);
        if(cancelAt<0)Check(t.ElapsedMilliseconds>4300,"exited too early");
        else Check(t.ElapsedMilliseconds<cancelAt+1800,"cancel blocked");
    }
    [STAThread]static int Main(string[] args){
        try{
            var app=new Application();
            var timer=Stopwatch.StartNew();
            win=new Studio(0){ShowActivated=false,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=SystemParameters.VirtualScreenLeft-3000,Top=0,Width=1016,Height=664};
            win.Show();Pump(100);
            Console.WriteLine("Studio init and first WPF paint incl 100ms pump "+timer.ElapsedMilliseconds+" ms");
            Pump(430);Paint("writing");Pump(900);
            Paint("studio");
            Paint("studio-125",1.25);Paint("studio-150",1.5);Paint("studio-200",2.0);
            num+=StudioChecks.Run(win,Path.GetFullPath("proof"));
            var watch=win.Find<CheckBox>("Watch");var login=win.Find<CheckBox>("Login");
            Check(watch.IsChecked==false&&login.IsChecked==false,"sharing defaults");
            foreach(var key in new[]{"Watch","Login","Quick"}){
                var caption=(TextBlock)win.Find<CheckBox>(key).Content;
                var brush=caption.Foreground as SolidColorBrush;
                Check(brush!=null&&brush.Color.G>180&&caption.ActualWidth>40,"legible "+key);
            }
            login.IsChecked=true;login.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(watch.IsChecked==true&&login.IsChecked==true,"auto enable");
            Paint("watch-pending");
            Click("Save");Check(WatchControl.testState==3,"listener saved");
            Paint("watch-on");
            login.IsChecked=false;login.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(watch.IsChecked==true,"disable boot only");
            Click("Save");Check(WatchControl.testState==1,"session only");
            login.IsChecked=true;login.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            watch.IsChecked=false;watch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(login.IsChecked==false,"login off with listener");
            Click("Save");Check(WatchControl.testState==0,"disable");
            var fonts=win.Find<ComboBox>("Typeface");
            Check(fonts.Items.Count==10,"fonts");Check(win.Find<Grid>("Film").Children.Count==1,"film missing");
            Check(win.Find<Button>("Play").IsEnabled,"no atlas");
            var pos=win.Find<Slider>("Position");
            pos.Value=306;Paint("full");
            var start=win.Find<TextBox>("Caption").Text;
            win.Find<TextBox>("Caption").Text="DunGlow";Pump(170);
            Check(win.Find<TextBlock>("Count").Text=="7 / 40","count");
            for(int i=0;i<10;i++){fonts.SelectedIndex=i;Pump(45);Check(win.Find<Button>("Save").IsEnabled,"font "+i);}
            fonts.SelectedIndex=1;Click("Rise");win.Find<Slider>("Scale").Value=125;
            Pump(1250);Paint("tech");
            Click("Play");Pump(350);Check(pos.Value<60,"start full preview after styling");Click("Play");
            win.Find<TextBox>("Caption").Text="冬日  ·  DunGlow";
            Click("Pen");fonts.SelectedIndex=0;Pump(1500);Paint("mixed");
            Click("Expand");Check(win.Find<Grid>("Cinema").Visibility==Visibility.Visible,"wide");Paint("wide");
            Click("Return");Check(win.Find<Grid>("Cinema").Visibility==Visibility.Collapsed,"small");
            win.Find<TextBox>("Caption").Text=new string('D',41);Pump(110);
            Check(!win.Find<Button>("Save").IsEnabled&&!win.Find<Button>("Launch").IsEnabled&&!win.Find<Button>("Rehearse").IsEnabled,"bad length");
            win.Find<TextBox>("Caption").Text=start;win.Find<Slider>("Scale").Value=100;
            Click("Photo");Check(pos.Maximum==274,"photo");Pump(600);
            Console.WriteLine("Photo elapsed slots "+pos.Value);
            if(pos.Value>0)Click("Play");
            Click("Ink");Check(pos.Maximum==382,"ink");Pump(500);
            if(pos.Value>0)Click("Play");
            var off=win.Find<CheckBox>("Visible");off.IsChecked=false;off.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(!win.Find<Canvas>("Options").IsEnabled,"toggle off");
            off.IsChecked=true;off.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(win.Find<Canvas>("Options").IsEnabled,"toggle on");
            if(Array.IndexOf(args,"trial")>=0){
                string caption=Path.Combine(ShareHost.Root,"Welcome.txt");
                string initial=File.ReadAllText(caption);
                win.Find<TextBox>("Caption").Text="DunGlow";Pump(250);
                Trial();
                Check(File.ReadAllText(caption)==initial,"draft persisted");
                Click("Photo");Pump(350);Click("Play");
                fonts.SelectedIndex=2;Click("Mist");Trial();
                off.IsChecked=false;off.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Trial();
                off.IsChecked=true;off.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Trial(1050);
                Check(File.ReadAllText(caption)==initial,"draft changed disk");
            }
            Console.WriteLine("PASS control and preview checks "+num);
            win.Hide();return 0;
        }catch(Exception e){Console.WriteLine(e);return 6;}
    }
}
