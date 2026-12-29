// NightCity Glide / live greeting. All text is data. No command or markup parser.
// The flattened outlines are prepared once and sent to Direct2D as filled figures.
using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Collections.Generic;




using W = System.Windows;
using M = System.Windows.Media;
using Pt = System.Windows.Point;

internal static class WelcomeText {
    internal const string Default="Welcome ：）";
    internal static bool Accepts(string text){
        try{
            if(text==null||text.Length>1024||new UTF8Encoding(false,true).GetByteCount(text)>1024||
               StringInfo.ParseCombiningCharacters(text).Length>40)return false;
            for(int i=0;i<text.Length;i++){
                var c=CharUnicodeInfo.GetUnicodeCategory(text,i);
                if(c==UnicodeCategory.Control||c==UnicodeCategory.LineSeparator||c==UnicodeCategory.ParagraphSeparator||
                   c==UnicodeCategory.Format||c==UnicodeCategory.Surrogate)return false;
                if(char.IsHighSurrogate(text[i]))i++;
            }
            return true;
        }catch(ArgumentException){return false;}
    }
    internal static string Read(string path){
        try{
            if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return Default;
            byte[] bytes;
            using(var f = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                if(f.Length>1027)return Default;
                bytes=new byte[(int)f.Length];
                for(int i=0;i<bytes.Length;){
                    int got=f.Read(bytes,i,bytes.Length-i);
                    if(got==0)return Default;
                    i+=got;
                }
            }
            int skip=bytes.Length>=3&&bytes[0]==239&&bytes[1]==187&&bytes[2]==191?3:0;
            var text=new UTF8Encoding(false,true).GetString(bytes,skip,bytes.Length-skip).TrimEnd('\r','\n');
            if(string.IsNullOrWhiteSpace(text))return "";
            return Accepts(text)?text:Default;
        }catch(Exception){return Default;}
    }
}
