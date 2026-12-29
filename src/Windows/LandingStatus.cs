// A single byte shared between this folder's player and tray in the current
// login session. No screenshots, text, timestamps or history. The mapping
// disappears with the tray. Its contents never authorize an action.
using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Security.Cryptography;
using System.Text;

internal static class LandingStatus {
    internal const byte Idle=0,Playing=1,Aligned=2,NoMark=3,Unstable=4,NoFrame=5,
        NotReady=6,Interrupted=7,Unverified=8,Unavailable=9,TimedOut=10,Today=11;
    static string Key(string resourceFolder){
        string full=Path.GetFullPath(resourceFolder).TrimEnd('\\','/').ToUpperInvariant();
        using(var sha=SHA256.Create()){
            return @"Local\NightCity.Lucy.Handoff."+BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(full)),0,12).Replace("-","");
        }
    }
    internal static IDisposable Hold(string folder){
        try{
            var map=MemoryMappedFile.CreateNew(Key(folder),1,MemoryMappedFileAccess.ReadWrite);
            return map;
        }catch{return null;}
    }
    internal static void Report(string folder,byte status){
        try{
            using(var map=MemoryMappedFile.OpenExisting(Key(folder),MemoryMappedFileRights.Write))
            using(var view=map.CreateViewAccessor(0,1,MemoryMappedFileAccess.Write))
                view.Write(0,status);
        }catch{ /* Portable use without an active tray is normal. */ }
    }
    internal static byte Read(string folder){
        try{
            using(var map=MemoryMappedFile.OpenExisting(Key(folder),MemoryMappedFileRights.Read))
            using(var view=map.CreateViewAccessor(0,1,MemoryMappedFileAccess.Read))
                return view.ReadByte(0);
        }catch{return Idle;}
    }
    internal static string Description(byte value){
        switch(value){
            case Today:return "今天已播放 · 将于次日恢复";
            case Playing:return "正在播放开屏";
            case Aligned:return "上次开屏 · 已对齐新对话图标";
            case NoMark:return "上次开屏 · 未找到图标，已淡出";
            case Unstable:return "上次开屏 · 图标位置不稳定，已淡出";
            case NoFrame:return "上次开屏 · 未取得有效窗口画面";
            case NotReady:return "上次开屏 · 界面未就绪";
            case Interrupted:return "上次开屏 · 前台窗口改变";
            case Unverified:return "上次开屏 · 未确认交接";
            case Unavailable:return "上次开屏 · 动画资源不可用";
            case TimedOut:return "上次开屏 · 等待窗口超时";
            default:return "";
        }
    }
}
