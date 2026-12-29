// Private font loading, scoped to the player. Uses an installed system fallback
// if the optional font or its directory has been moved. No font installation.
using System;
using System.IO;
using System.Globalization;
using System.Text;
using W=System.Windows;
using M=System.Windows.Media;

internal sealed class WelcomeFace {
    internal readonly string Tag;
    readonly M.Typeface latin;
    readonly M.Typeface chinese;
    internal static string Choice(string directory){
        try{
            var p=new FileInfo(Path.Combine(directory,"Welcome.font"));
            if(p.Exists && p.Length<48 && (p.Attributes&FileAttributes.ReparsePoint)==0){
                string k=File.ReadAllText(p.FullName,Encoding.UTF8).Trim().ToLowerInvariant();
                if(Style.ValidFont(k))return k;
            }
        }catch{}
        return "signature";
    }
    internal WelcomeFace(string directory,string option){
        Tag="system";
        latin=new M.Typeface(new M.FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI"),
            W.FontStyles.Normal,W.FontWeights.Normal,W.FontStretches.Normal);
        chinese=new M.Typeface(new M.FontFamily("MiSans, Microsoft YaHei UI, Noto Sans SC"),
            W.FontStyles.Normal,W.FontWeights.Normal,W.FontStretches.Normal);
        if(option=="system")return;
        if(option=="signature"){Tag=option;return;}
        if(!Style.ValidFont(option))return;
        if(option!="round"&&option!="tech"){
            string family=option=="pen"?"Ink Free":option=="script"?"Segoe Script":option=="serif"?"Georgia":
                  option=="narrow"?"Bahnschrift SemiCondensed":option=="mono"?"Consolas":"KaiTi";
            var choice=new M.Typeface(new M.FontFamily(family),option=="serif"?W.FontStyles.Italic:W.FontStyles.Normal,
                     W.FontWeights.Normal,W.FontStretches.Normal);
            M.GlyphTypeface probe;
            if(!choice.TryGetGlyphTypeface(out probe))return;
            latin=choice;
            if(option=="kai")chinese=choice;
            else if(option=="serif")chinese=new M.Typeface("SimSun, Microsoft YaHei UI");
            Tag=option;
            return;
        }
        try{
            string dir=Path.Combine(directory,"Fonts",option);
            var f=new FileInfo(Path.Combine(dir,"Face.ttf"));
            if(!f.Exists||f.Length<1000||f.Length>2000000||(f.Attributes&FileAttributes.ReparsePoint)!=0||
                 (f.Directory.Attributes&FileAttributes.ReparsePoint)!=0)return;
            var glyph=new M.GlyphTypeface(new Uri(f.FullName,UriKind.Absolute));
            var culture=CultureInfo.GetCultureInfo("en-US");
            string family;
            if(!glyph.FamilyNames.TryGetValue(culture,out family)){
                foreach(var v in glyph.FamilyNames.Values){family=v;break;}
            }
            if(string.IsNullOrEmpty(family))return;
            var baseUri=new Uri(Path.GetFullPath(dir)+Path.DirectorySeparatorChar,UriKind.Absolute);
            var candidate=new M.Typeface(new M.FontFamily(baseUri,"./Face.ttf#"+family),
                    glyph.Style,glyph.Weight,glyph.Stretch,new M.FontFamily("Segoe UI"));
            M.GlyphTypeface resolved;
            if(!candidate.TryGetGlyphTypeface(out resolved)||
               !String.Equals(resolved.FontUri.LocalPath,f.FullName,StringComparison.OrdinalIgnoreCase))return;
            latin=candidate;Tag=option;
        }catch{ /* The original UI typeface remains active. */ }
    }
    static bool IsChinese(char c){
        return (c>=0x2e80&&c<=0x9fff)||(c>=0xf900&&c<=0xfaFF)||(c>=0xff01&&c<=0xff60);
    }
    internal M.FormattedText Typeset(string s,bool punctuation){
        if(punctuation&&Tag!="system")s=s.Normalize(NormalizationForm.FormKC);
        var face=punctuation&&Tag=="system"?new M.Typeface("Microsoft YaHei UI"):latin;
        var text=new M.FormattedText(s,CultureInfo.GetCultureInfo("zh-CN"),W.FlowDirection.LeftToRight,
              face,100,M.Brushes.White,null,M.TextFormattingMode.Ideal,1.0);
        if(!punctuation){
            for(int i=0;i<s.Length;i++){
                if(!IsChinese(s[i]))continue;
                var start=i;
                while(i+1<s.Length && IsChinese(s[i+1]))i++;
                text.SetFontTypeface(chinese,start,i-start+1);
                text.SetFontSize(93,start,i-start+1);
            }
        }
        return text;
    }
}
