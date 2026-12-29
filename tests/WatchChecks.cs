using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using NightCity.WelcomeDesk;

// TEST_HOST is built without program launch or real registration. Shell
// shortcut round trips here use a fresh, private directory under work.
internal static class WatchChecks {
    static int count;
    static void Check(bool ok,string msg){
        Checks.Assert(ok,"watch: "+msg);count++;
    }
    static void Fixture(string file,string target,string folder,string args,string description){
        object shell=null,link=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});
            string[] keys={"TargetPath","WorkingDirectory","Arguments","Description"};
            string[] values={target,folder,args,description};
            for(int i=0;i<keys.Length;i++)
                link.GetType().InvokeMember(keys[i],BindingFlags.SetProperty,null,link,new object[]{values[i]});
            link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
        }finally{
            if(link!=null)Marshal.FinalReleaseComObject(link);
            if(shell!=null)Marshal.FinalReleaseComObject(shell);
        }
    }
    static void Migration(string root,LoginEntry entry){
        string old=Path.Combine(root,"NightCity Lucy.lnk"),target=Path.Combine(root,"NightCity.exe");
        const string desc="NightCity Lucy | Codex 开屏监听";
        // A matching 1.2 link remains a conflict even if the old folder moved.
        Fixture(old,target,root,"--watch",desc);
        string prior=Convert.ToBase64String(File.ReadAllBytes(old));
        bool prevented=false;
        try{entry.Change(true);}catch(WatchProblem e){prevented=e.Message.Contains("停用监听并移除自启");}
        Check(prevented&&entry.State()==0,"old watcher blocks a second login link");
        entry.Change(false);
        Check(prior==Convert.ToBase64String(File.ReadAllBytes(old)),"leave old login link untouched");
        File.Delete(old);
        entry.Change(true);
        Fixture(old,target,root,"--watch",desc);
        prevented=false;
        try{entry.CheckMigration();}catch(WatchProblem){prevented=true;}
        Check(prevented&&entry.State()==1,"detect existing dual registration");
        entry.Change(false);
        Check(entry.State()==0&&File.Exists(old),"allow disabling only the new registration");
        File.Delete(old);
        foreach(var data in new[]{
            new[]{Path.Combine(root,"other.exe"),root,"--watch",desc},
            new[]{target,Path.GetDirectoryName(root),"--watch",desc},
            new[]{target,root,"--settings",desc},
            new[]{target,root,"--watch","another application"}
        }){
            Fixture(old,data[0],data[1],data[2],data[3]);
            prior=Convert.ToBase64String(File.ReadAllBytes(old));
            entry.Change(true);
            Check(entry.State()==1,"allow unrelated legacy name");
            entry.Change(false);
            Check(prior==Convert.ToBase64String(File.ReadAllBytes(old)),"preserve unrelated legacy name");
            File.Delete(old);
        }
        File.WriteAllText(old,"unrelated");
        entry.Change(true);entry.Change(false);
        Check(File.ReadAllText(old)=="unrelated","ignore malformed legacy name");
        File.Delete(old);
    }
    internal static void Run(){
        var now=DateTime.UtcNow;
        var id="<Event><EventData><Data Name='ApplicationName'>"+CodexLaunch.Application+
            "</Data><Data Name='ImageName'>ChatGPT.exe</Data><Data Name='PackageName'>OpenAI.Codex_1.0_x64__2p2nqsd0c76g0</Data>"+
            "<Data Name='ProcessID'>61</Data></EventData></Event>";
        var a=CodexLaunch.Parse(id,300,now);
        Check(a!=null&&a.Pid==61,"primary record");
        Check(CodexLaunch.Parse(id.Replace("!App","!Other"),301,now)==null,"other app");
        Check(CodexLaunch.Parse(id.Replace("ChatGPT.exe","helper.exe"),302,now)==null,"helper");
        Check(CodexLaunch.Parse(id.Replace("61","0"),303,now)==null,"invalid PID");
        Check(CodexLaunch.Parse(id.Replace("ChatGPT.exe","Codex.exe"),304,now)!=null,"alternative image");
        Check(CodexLaunch.Parse(id.Replace("2p2nqsd0c76g0","other"),305,now)==null,"other publisher");
        var gate=new StartGate(now.AddMilliseconds(-20));
        Check(!gate.Accept(null,now,false),"empty");
        Check(!gate.Accept(CodexLaunch.Parse(id,299,now.AddSeconds(-2)),now,false),"ignore old applications at sign in");
        Check(!gate.Accept(a,now,true),"manual launch suppression");
        Check(!gate.Accept(a,now.AddSeconds(15),false),"stale");
        Check(gate.Accept(a,now,false),"fresh record");
        Check(!gate.Accept(a,now,false),"same event twice");
        Check(!gate.Claim(a,now,61,false),"unverified process");
        a.Created=now.AddMilliseconds(-70);
        Check(!gate.Claim(a,now,50,false),"foreign foreground");
        Check(!gate.Claim(a,now,61,true),"manual activation during wait");
        Check(gate.Claim(a,now,61,false),"first real target");
        Check(!gate.Claim(a,now,61,false),"do not replay on restore");
        gate.Reset(now.AddSeconds(1),true);
        var b=CodexLaunch.Parse(id,302,now.AddSeconds(2));
        b.Created=now.AddSeconds(1.9);
        Check(!gate.Accept(b,b.When,false)&&!gate.Claim(b,b.When,61,false),"pause");
        gate.Reset(now.AddSeconds(3),false);
        Check(!gate.Accept(b,now.AddSeconds(3),false),"no backfill");
        var c=CodexLaunch.Parse(id,303,now.AddSeconds(4));
        c.Created=now.AddSeconds(3.99);
        Check(gate.Accept(c,c.When,false)&&gate.Claim(c,c.When,61,false),"reused PID with distinct creation time");
        Check(!gate.Claim(c,c.When,61,false),"dedup");
        Check(WatchControl.Choice(0,true,true)==3,"enable login implies watch");
        Check(WatchControl.Choice(3,false,false)==0,"turn off watch also disables login");
        Check(WatchControl.Choice(3,true,false)==1,"session-only mode");
        Check(WatchControl.Choice(0,false,true)==1,"explicit watch");
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tests 试用");
        Directory.CreateDirectory(root);
        var exe=typeof(WatchChecks).Assembly.Location;
        var entry=new LoginEntry(root,exe);
        Check(entry.State()==0,"empty sandbox");
        entry.Change(true);Check(entry.State()==1&&File.Exists(entry.Link),"link roundtrip");
        entry.Change(true);Check(Directory.GetFiles(root).Length==1,"idempotence");
        var foreign=new LoginEntry(root,Path.Combine(root,"other.exe"));
        Check(foreign.State()<0,"foreign owner");
        bool prevented=false;
        try{foreign.Change(false);}catch(WatchProblem){prevented=true;}
        Check(prevented&&entry.State()==1,"foreign link protected");
        entry.Change(false);Check(entry.State()==0,"remove own");
        File.WriteAllText(entry.Link,"another program");
        prevented=false;
        try{entry.Change(true);}catch(WatchProblem){prevented=true;}
        Check(prevented&&File.ReadAllText(entry.Link)=="another program","preserve invalid files");
        File.Delete(entry.Link);
        Migration(root,entry);
        Console.WriteLine("PASS "+count+" event gate, startup shortcut and duplicate checks.");
    }
}
