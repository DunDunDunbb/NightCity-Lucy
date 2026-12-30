using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace DunGlow.Wallpaper {
// Only the two sibling processes created for a manual launch may be paired.
// No executable path, port or persistent setting is passed to the player.
internal sealed class WallIntro {
    const string Name="DUNGLOW_WALL_INTRO_141";
    readonly int source,launcher;
    readonly long started;
    readonly string binary;
    WallIntro(int id,long start,int parent,string registered){
        source=id;started=start;launcher=parent;binary=registered;
    }
    internal static void Pass(ProcessStartInfo player,int id,long start){
        if(player.UseShellExecute||id<=0||start<=0)throw new InvalidOperationException();
        using(var p=Process.GetCurrentProcess()){
            player.EnvironmentVariables[Name]=String.Format(CultureInfo.InvariantCulture,"{0}:{1}:{2}:{3}",
                p.Id,p.StartTime.ToFileTimeUtc(),id,start);
        }
    }
    internal static bool Receive(string[] args,out WallIntro intro){
        intro=null;
        try{
            string receipt=Environment.GetEnvironmentVariable(Name);
            if(receipt==null)return true;
            Environment.SetEnvironmentVariable(Name,null);
            if(args.Length!=0)return false;
            string root=AppDomain.CurrentDomain.BaseDirectory;
            intro=Pair(receipt,Path.GetFullPath(Path.Combine(root,@"..\DunGlow.exe")),
                Path.Combine(root,"Glide-Welcome.exe"),WallProgram.Registered());
            return intro!=null;
        }catch(Exception){return false;}
    }
    static WallIntro Pair(string receipt,string host,string player,string registered){
        if(String.IsNullOrEmpty(receipt)||receipt.Length>84||String.IsNullOrEmpty(registered))return null;
        var parts=receipt.Split(':');
        var inv=CultureInfo.InvariantCulture;
        int parent,id;
        long created,start;
        if(parts.Length!=4||!Int32.TryParse(parts[0],NumberStyles.None,inv,out parent)||parent<=0||
           !Int64.TryParse(parts[1],NumberStyles.None,inv,out created)||created<=0||
           !Int32.TryParse(parts[2],NumberStyles.None,inv,out id)||id<=0||id==parent||
           !Int64.TryParse(parts[3],NumberStyles.None,inv,out start)||start<created)return null;
        using(var self=Process.GetCurrentProcess())
        using(var owner=Process.GetProcessById(parent)){
            long opened=self.StartTime.ToFileTimeUtc();
            if(self.Id==id||start>opened||owner.HasExited||owner.StartTime.ToFileTimeUtc()!=created||
               !String.Equals(owner.MainModule.FileName,host,StringComparison.OrdinalIgnoreCase)||
               !WallOwner.MatchesChild(self.Id,player,parent,opened)||
               !WallOwner.MatchesChild(id,registered,parent,start))return null;
            return new WallIntro(id,start,parent,registered);
        }
    }
    internal bool Current(){return WallOwner.MatchesChild(source,binary,launcher,started);}
    internal bool Accept(uint id,string image){
        return id==(uint)source&&String.Equals(binary,image,StringComparison.OrdinalIgnoreCase)&&Current();
    }
#if WALL_TEST
    internal static WallIntro TestPair(string value,string host,string player,string registered){
        try{return Pair(value,host,player,registered);}catch(Exception){return null;}
    }
    internal static string TestKey{get{return Name;}}
#endif
}
}
