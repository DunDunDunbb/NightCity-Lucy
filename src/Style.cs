using System;
using System.IO;
using System.Globalization;
using System.Text;
using System.Collections.Generic;
internal sealed class Style {
    internal const string FileName="Welcome.style";
    internal static readonly string[] Entries={"ink","photo","custom"};
    internal static readonly string[] Motions={"pen","rise","mist"};
    internal static readonly string[] Colours={"ice","aurora","lilac","pearl","peach"};
    internal static readonly string[] Fonts={"signature","tech","round","pen","script","serif","narrow","mono","kai","system"};
    internal static readonly string[] Names={"连笔签名","几何体","柔和圆体","钢笔手写","花体手写","经典斜体","窄体","等宽体","楷体","系统字体"};
    internal static readonly string[] Sources={"DunGlow Ink","Space Grotesk","Quicksand","Ink Free","Segoe Script","Georgia Italic","Bahnschrift","Consolas","楷体 / KaiTi","Segoe UI"};
    internal static readonly string[] SwatchNames={"冰蓝","薄荷","暮紫","珍珠白","暖杏"};
    internal static readonly uint[] Swatches={0xC4E9FF,0xA8F6E3,0xDCC8FF,0xF6F7FF,0xFFE0CA};
    internal static readonly uint[] Bright={0xE7F6FF,0xD6FFF4,0xF2E9FF,0xFFFFFF,0xFFF3DE};
    internal static readonly uint[] Starts={0x83BEFF,0x70C9ED,0xA0B3FF,0xADC7E1,0xE3A9E0};
    internal string Text="Welcome ：）",Font="signature",Mode="pen",Scene="ink";
    internal bool Visible=true,Quick=false;
    internal int Size=100,Tone=0;
    internal SceneProfile Personal=new SceneProfile();
    internal int PreviewPeriod=-1;
    internal int Period {get{return PreviewPeriod<0?SceneProfile.Period(DateTime.Now):PreviewPeriod;}}
    internal string Greeting {get{return Personal.Timed?Personal.Greetings[Period]:Text;}}
    internal string Shown {get{return Visible?Greeting.Trim():"";}}
    internal bool HasInk {get{return Visible&&Personal.UseInk&&Personal.Signature!=null;}}
    internal bool HasCaption {get{return HasInk||Shown.Length!=0;}}
    internal SceneAsset Background {get{return Scene=="custom"?Personal.Find(Personal.Active):null;}}
    internal bool FromBeginning {get{return Scene!="photo";}}
    internal string Movie {get{return "Ink-Stream.mp4";}}
    internal double Delay {get{return FromBeginning?1.8:0;}}
    internal const double Gate=205.0/60.0,Span=1.16,Length=275.0/60.0;
    internal const int Lead=108;
    internal double Seconds {get{return Delay+Length;}}
    internal Style Copy(){var s=(Style)MemberwiseClone();s.Personal=Personal.Copy();return s;}
    internal string Write(){
        return string.Join("\n",new[]{"v=1","mode="+Mode,"scene="+Scene,"tone="+Colours[Tone],"size="+Size.ToString(CultureInfo.InvariantCulture),"visible="+(Visible?"1":"0"),"quick="+(Quick?"1":"0")});
    }
    internal bool Same(Style a){return a!=null&&Text==a.Text&&Font==a.Font&&Write()==a.Write()&&Personal.Same(a.Personal);}
    internal static bool ValidFont(string key){return Array.IndexOf(Fonts,key)>=0;}
    internal static Style Parse(string data){
        var a=new Style();
        if(string.IsNullOrEmpty(data))return a;
        foreach(string raw in data.Split('\n')){
            string line=raw.Trim();
            int split=line.IndexOf('=');
            if(split<1)continue;
            string key=line.Substring(0,split),v=line.Substring(split+1);
            int n;
            switch(key){
                case "mode":if(Array.IndexOf(Motions,v)>=0)a.Mode=v;break;
                case "scene":if(Array.IndexOf(Entries,v)>=0)a.Scene=v;break;
                case "tone":n=Array.IndexOf(Colours,v);if(n>=0)a.Tone=n;break;
                case "size":if(int.TryParse(v,NumberStyles.None,CultureInfo.InvariantCulture,out n))a.Size=Math.Max(75,Math.Min(145,n));break;
                case "visible":a.Visible=v!="0";break;
                case "quick":a.Quick=v=="1";break;
            }
        }
        return a;
    }
    internal static Style Read(string dir){
        var result=new Style();
        var f=new FileInfo(Path.Combine(dir,FileName));
        try{if(f.Exists && f.Length<=1024 && (f.Attributes&FileAttributes.ReparsePoint)==0)result=Parse(File.ReadAllText(f.FullName,Encoding.UTF8));}catch{}
        result.Text=WelcomeText.Read(Path.Combine(dir,"Welcome.txt"));
        result.Font=WelcomeFace.Choice(dir);
        result.Personal=SceneProfile.Read(dir);
        return result;
    }
}
