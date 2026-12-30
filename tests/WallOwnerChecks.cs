#if WALL_TEST
// All endpoint rows below are synthetic. No socket is created or contacted.
using System;
using System.Diagnostics;

namespace DunGlow.Wallpaper {
internal static class WallOwnerChecks {
    const int Pid=6428,Port=0xA153;
    static int count;
    static void Check(bool ok,string label) {
        if(!ok)throw new InvalidOperationException("WallOwner: "+label);
        count++;
    }
    static void Word(byte[] data,int offset,int n) {
        Buffer.BlockCopy(BitConverter.GetBytes(n),0,data,offset,4);
    }
    static byte[] Row(int pid,int port,params byte[] address) {
        byte[] row=new byte[24];Word(row,0,2);
        Buffer.BlockCopy(address,0,row,4,4);
        row[8]=(byte)(port>>8);row[9]=(byte)port;Word(row,20,pid);
        return row;
    }
    static byte[] V6(int port,bool loopback) {
        byte[] row=new byte[56];
        if(loopback)row[15]=1;
        row[20]=(byte)(port>>8);row[21]=(byte)port;
        Word(row,48,2);Word(row,52,Pid);
        return row;
    }
    static byte[] Table(params byte[][] rows) {
        int size=4;
        foreach(var row in rows)size+=row.Length;
        byte[] data=new byte[size];Word(data,0,rows.Length);
        int i=4;
        foreach(var row in rows){Buffer.BlockCopy(row,0,data,i,row.Length);i+=row.Length;}
        return data;
    }
    static bool Allowed(byte[] a,byte[] b) {
        return WallOwner.TestTables(a,b,Pid,Port);
    }
    internal static int Run() {
        count=0;
        const string family="OpenAI.Codex_2p2nqsd0c76g0",app=family+"!App",root=@"C:\WindowsApps\MockVersion";
        string image=root+@"\app\ChatGPT.exe";
        Check(WallOwner.TestImage(family,app,root,image),"expected app");
        Check(WallOwner.TestImage(family,app,root,root+@"\app\Codex.exe"),"legacy app");
        Check(!WallOwner.TestImage(family,app,root,root+@"\app\resources\codex.exe"),"CLI");
        Check(!WallOwner.TestImage(family+"X",app,root,image),"wrong package");
        Check(!WallOwner.TestImage(family,family+"!Skydive",root,image),"other entry");
        Check(!WallOwner.TestImage(family,app,root,"D:"+image.Substring(2)),"copied binary");
        Check(!WallOwner.TestImage(family,app,null,image),"missing installation");
        var valid=Row(Pid,Port,127,0,0,1);
        var exact=Table(valid);var empty=Table();
        Check(Allowed(exact,empty),"single loopback");
        Check(!Allowed(empty,empty),"no listener");
        Check(!Allowed(exact,null)&&!Allowed(null,empty),"unavailable family");
        Check(!Allowed(exact,new byte[3]),"incomplete header");
        Check(!Allowed(Table(Row(Pid+1,Port,127,0,0,1)),empty),"other process");
        Check(!Allowed(Table(Row(Pid,Port,0,0,0,0)),empty),"all interfaces");
        Check(!Allowed(Table(Row(Pid,Port,127,0,0,2)),empty),"other loopback");
        Check(!Allowed(Table(Row(Pid,Port,1,0,0,127)),empty),"address byte order");
        Check(!Allowed(Table(Row(Pid,Port,192,0,2,1)),empty),"non-local address");
        Check(!Allowed(Table(Row(Pid,0x53A1,127,0,0,1)),empty),"port byte order");
        Check(!Allowed(Table(valid,valid),empty),"duplicate listener");
        Check(!Allowed(Table(valid,Row(Pid+1,Port,127,0,0,1)),empty),"another owner");
        Check(!Allowed(Table(valid,Row(Pid,Port,0,0,0,0)),empty),"additional wildcard");
        Check(!Allowed(exact,Table(V6(Port,false))),"IPv6 wildcard");
        Check(!Allowed(exact,Table(V6(Port,true))),"IPv6 loopback");
        Check(!Allowed(exact,Table(V6(Port+1,false),V6(Port,false))),"second IPv6 row");
        Check(Allowed(Table(Row(Pid+1,Port+1,0,0,0,0),valid),Table(V6(Port+1,false))),"unrelated ports ignored");
        Check(!Allowed(Table(valid,new byte[23]),empty),"short IPv4 row");
        Check(!Allowed(exact,Table(new byte[55])),"short IPv6 row");
        var corrupted=Table(valid);Word(corrupted,0,-1);
        Check(!Allowed(corrupted,empty),"count overflow");
        var connected=Table(valid);Word(connected,4,5);
        Check(!Allowed(connected,empty),"non-listening");
        foreach(int port in new[]{1,255,256,65535}) {
            Check(WallOwner.TestTables(Table(Row(Pid,port,127,0,0,1)),empty,Pid,port),"port boundary");
        }
        foreach(int port in new[]{-1,0,65536,Int32.MaxValue})
            Check(!WallOwner.Verify(Pid,port),"invalid port");
        Check(!WallOwner.Verify(0,Port)&&!WallOwner.Verify(-1,Port),"invalid process");
        using(var self=Process.GetCurrentProcess())Check(!WallOwner.Verify(self.Id,Port),"test executable refused");
        Console.WriteLine("PASS "+count+" isolated wallpaper ownership checks");
        return count;
    }
}
}
#endif
