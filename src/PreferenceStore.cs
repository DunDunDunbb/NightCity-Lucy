// Standalone NightCity welcome-message preferences, Windows 11 / .NET Framework 4.8.
using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using System.Collections.Generic;

namespace NightCity.WelcomeDesk {
internal sealed class ValidationError : Exception {
    internal ValidationError(string message):base(message){}
}
internal sealed class UnsafeLocation : IOException {
    internal UnsafeLocation():base("检测到链接、目录或异常配置文件。为保护原文件，未写入任何内容。"){}
}
internal static class WelcomeStore {
    public const string Default="Welcome \uFF1A\uFF09";
    public const int MaxElements=40,MaxBytes=1024;
    public static readonly string Folder=ShareHost.Root;
    static readonly string Current=Path.Combine(Folder,"Welcome.txt");
    static readonly string Backup=Current+".bak";
    static readonly string Choice=Path.Combine(Folder,"Welcome.font");
    static readonly string ChoiceBackup=Choice+".bak";
    static readonly UTF8Encoding Plain=new UTF8Encoding(false,true);

    [StructLayout(LayoutKind.Sequential)]
    struct Record {
        internal uint Attr,CL,CH,AL,AH,WL,WH,Volume,SizeHi,SizeLo,Links,FileHi,FileLo;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern uint GetFileAttributesW(string path);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string name,uint desired,uint share,IntPtr security,uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle h,out Record info);
    static void CheckFolder() {
        for(var item=new DirectoryInfo(Folder);item!=null;item=item.Parent){
            uint flag=GetFileAttributesW(item.FullName);
            if(flag==UInt32.MaxValue || (flag&0x410)!=0x10)throw new UnsafeLocation();
        }
    }
    static bool PlainFile(string file) {
        uint flag=GetFileAttributesW(file);
        if(flag==UInt32.MaxValue) {
            if(Marshal.GetLastWin32Error()==2)return false;
            throw new IOException("无法检查设置文件。请确认所在目录可用。");
        }
        if((flag&0x450)!=0)throw new UnsafeLocation();
        return true;
    }
    static byte[] Bytes(string file,int max=MaxBytes+5) {
        if(!PlainFile(file))return null;
        // OPEN_REPARSE_POINT and a handle-level check also reject hard links.
        using(var h=CreateFileW(file,0x80000000,1,IntPtr.Zero,3,0x00200000,IntPtr.Zero)){
            if(h.IsInvalid)throw new IOException("文件暂时不可读。请关闭正在编辑设置的程序后重试。");
            Record info;
            if(!GetFileInformationByHandle(h,out info)||(info.Attr&0x450)!=0||info.Links!=1||
               info.SizeHi!=0||info.SizeLo>(uint)max)throw new UnsafeLocation();
            using(var f=new FileStream(h,FileAccess.Read)) {
                byte[] raw=new byte[info.SizeLo];int i=0;
                while(i<raw.Length){
                    int n=f.Read(raw,i,raw.Length-i);
                    if(n<=0)throw new EndOfStreamException();
                    i+=n;
                }
                return raw;
            }
        }
    }
    internal static int Validate(string value) {
        if(value==null)throw new ValidationError("请填写文字，或关闭文字显示。");
        try{
            if(Plain.GetByteCount(value)>MaxBytes)throw new ValidationError("文字编码过长，请缩短。");
        }catch(EncoderFallbackException){throw new ValidationError("文字中含有无效的 Unicode 字符。");}
        for(int i=0;i<value.Length;i++){
            var kind=CharUnicodeInfo.GetUnicodeCategory(value,i);
            if(kind==UnicodeCategory.Control||kind==UnicodeCategory.LineSeparator||kind==UnicodeCategory.ParagraphSeparator||
               kind==UnicodeCategory.Format||kind==UnicodeCategory.Surrogate)
                throw new ValidationError("请用单行文字，不要包含换行、控制符或方向标记。");
            if(char.IsHighSurrogate(value[i]))i++;
        }
        int n=StringInfo.ParseCombiningCharacters(value).Length;
        if(n>MaxElements)throw new ValidationError("最多 40 个字符，请缩短后保存。");
        if(value.Length>0&&String.IsNullOrWhiteSpace(value))throw new ValidationError("文字不能只有空格。要隐藏欢迎语，请关掉显示开关。");
        return n;
    }
    static string Decode(byte[] data) {
        if(data==null)return Default;
        int start=data.Length>=3&&data[0]==239&&data[1]==187&&data[2]==191?3:0;
        string value;
        try{value=Plain.GetString(data,start,data.Length-start);}
        catch(DecoderFallbackException){throw new ValidationError("原配置并非 UTF-8，请恢复默认后再保存。");}
        if(value.EndsWith("\r\n",StringComparison.Ordinal))value=value.Substring(0,value.Length-2);
        else if(value.EndsWith("\n",StringComparison.Ordinal))value=value.Substring(0,value.Length-1);
        Validate(value);
        return value;
    }
    static bool Same(byte[] a,byte[] b){
        if(a==null||b==null)return a==b;
        if(a.Length!=b.Length)return false;
        for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;
        return true;
    }
    static void Put(string name,byte[] previous,byte[] next){
        if(Same(previous,next))return;
        string tmp=Path.Combine(Folder,".welcome-"+Guid.NewGuid().ToString("N")+".tmp");
        bool own=false;
        try{
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough)){
                own=true;
                f.Write(next,0,next.Length);f.Flush(true);
            }
            CheckFolder();
            if(!Same(Bytes(name),previous)||!Same(Bytes(tmp),next))throw new IOException("配置刚刚被修改，请重新打开设置。");
            if(previous==null)File.Move(tmp,name);
            else File.Replace(tmp,name,null);
            own=false;
        } finally {
            if(own)try{if(PlainFile(tmp))File.Delete(tmp);}catch(IOException){}
        }
    }
    internal static Style Read(){
        using(var m=Lock())try {
            CheckFolder();
            var raw=Bytes(Path.Combine(Folder,Style.FileName));
            var style=Style.Parse(raw==null?"":Plain.GetString(raw).TrimStart('\uFEFF'));
            var key=Bytes(Choice);
            string id=key==null?"signature":Plain.GetString(key).TrimStart('\uFEFF').Trim().ToLowerInvariant();
            style.Font=Style.ValidFont(id)?id:"signature";
            string text=Decode(Bytes(Current));
            style.Text=text;
            if(text==""){style.Visible=false;}
            return style;
        }finally{m.ReleaseMutex();}
    }
    static Mutex Lock(){
        var m=new Mutex(false,@"Local\NightCity-WelcomeSettings-Write-1");
        try{if(m.WaitOne(2100))return m;}catch(AbandonedMutexException){return m;}
        m.Dispose();throw new IOException("正在保存另一份设置，请稍后再试。");
    }
    internal static void Save(Style next,Style expected){
        Validate(next.Text);
        if(next.Shown.Length==0 && next.Visible)throw new ValidationError("填入一行文字，或关闭欢迎语。");
        if(!Style.ValidFont(next.Font))throw new ValidationError("请选择字体。");
        if(!Style.Parse(next.Write()).Write().Equals(next.Write()))throw new ValidationError("请重新选择样式。");
        using(var m=Lock())try{
            CheckFolder();
            var paths=new[]{Current,Choice,Path.Combine(Folder,Style.FileName)};
            var data=new[]{Plain.GetBytes(next.Text),Plain.GetBytes(next.Font),Plain.GetBytes(next.Write())};
            byte[][] original=new byte[3][],backups=new byte[3][];
            for(int i=0;i<3;i++){
                original[i]=Bytes(paths[i]);
                backups[i]=Bytes(paths[i]+".bak");
            }
            if(expected!=null&&!expected.Same(Read()))throw new IOException("设置已在另一个窗口中更新，请重新载入。");
            for(int i=0;i<3;i++)
                if(original[i]!=null&&!Same(original[i],data[i]))Put(paths[i]+".bak",backups[i],original[i]);
            int k=0;
            try{for(;k<3;k++)Put(paths[k],original[k],data[k]);}
            catch{
                for(int j=k-1;j>=0;j--){
                    if(Same(original[j],data[j]))continue;
                    if(original[j]!=null)Put(paths[j],data[j],original[j]);
                    else if(Same(Bytes(paths[j]),data[j]))File.Delete(paths[j]);
                }
                throw;
            }
        }finally{m.ReleaseMutex();}
    }
}
}
