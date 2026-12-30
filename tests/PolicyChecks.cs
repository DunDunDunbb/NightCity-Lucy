using System;
using System.IO;
using System.Linq;
using System.Text;
using NightCity.WelcomeDesk;

// No wall clock, installed resources, media decoder or desktop session involved.
internal static class PolicyChecks {
    static readonly DateTime Launch=new DateTime(2026,12,31,23,59,59,DateTimeKind.Local);
    static int count;
    static void Check(bool ok,string item){
        if(!ok)throw new Exception("FAILED opening policy: "+item);
        count++;
    }
    static void Reject(Action action,string item){
        try{action();}catch(InvalidDataException){count++;return;}
        throw new Exception("NOT BLOCKED opening policy: "+item);
    }
    // Exercise both ends of the available pool without relying on a random seed.
    sealed class Pick:Random {
        readonly bool last;
        internal Pick(bool last=false){this.last=last;}
        public override int Next(int maxValue){
            if(maxValue<=0)throw new Exception("Empty shuffle pool");
            return last?maxValue-1:0;
        }
    }
    static void Greetings(){
        var draft=new Style{Text="Fixed",PreviewPeriod=1};
        draft.Personal.Greetings=new[]{"Morning","Noon","Evening","Night"};
        draft.Personal.Timed=true;
        var policy=new OpeningPolicy();
        int[] starts={0,5,11,17,23,24},periods={3,0,1,2,3};
        for(int i=0;i<periods.Length;i++){
            foreach(var t in new[]{Launch.Date.AddHours(starts[i]),Launch.Date.AddHours(starts[i+1]).AddTicks(-1)}){
                var resolved=policy.Resolve(draft,t,new Pick());
                Check(resolved.Period==periods[i]&&resolved.Shown==draft.Personal.Greetings[periods[i]],
                      "local greeting at "+t.ToString("HH:mm:ss"));
            }
        }
        Check(draft.PreviewPeriod==1&&draft.Shown=="Noon","launch leaves editor preview intact");
        draft.Personal.Timed=false;
        Check(policy.Resolve(draft,Launch,new Pick()).Shown=="Fixed","fixed message");
        draft.Personal.Timed=true;draft.Visible=false;
        Check(policy.Resolve(draft,Launch,new Pick()).Shown=="","hidden timed message");
    }
    static void DisabledGreetings(){
        var hidden=new Style{Visible=false,Text="",PreviewPeriod=0};
        hidden.Personal.Daily=true;
        GreetingDraft.SetTimed(hidden,true);
        Check(hidden.Visible&&hidden.HasCaption&&hidden.Personal.Timed,"enabling timed greetings reveals a hidden caption");
        GreetingDraft.SetTimed(hidden,false);
        Check(!hidden.Visible&&!hidden.HasCaption&&!hidden.Personal.Timed&&hidden.Text==""&&hidden.Personal.Daily,
            "empty fixed greeting returns to a valid hidden state");
        var fixedText=new Style{Text="DunGlow"};
        GreetingDraft.SetTimed(fixedText,true);
        GreetingDraft.SetTimed(fixedText,false);
        Check(fixedText.Visible&&fixedText.Shown=="DunGlow","keep a valid fixed greeting visible");
        var signed=new Style{Text=""};
        signed.Personal.Signature=new Handwriting(new[]{new[]{new Handwriting.Sample(30,50,0)}});
        signed.Personal.UseInk=true;
        GreetingDraft.SetTimed(signed,true);
        GreetingDraft.SetTimed(signed,false);
        Check(signed.Visible&&signed.HasInk&&signed.HasCaption,"an empty fixed label must not hide a signature");
        var profile=new SceneProfile{Timed=true,Daily=true};
        string[] previous={"原早晨","午间 ☀","傍晚","原深夜"};
        profile.Greetings=new[]{"新早晨","",new string('字',41),"新深夜"};
        Check(!GreetingDraft.RestoreDisabled(profile,previous)&&profile.Greetings[1]=="","preserve ongoing edits while enabled");
        profile.Timed=false;
        Reject(profile.Validate,"unrecoverable disabled fields before repair");
        Check(GreetingDraft.RestoreDisabled(profile,previous),"restore incomplete periods on disabling");
        profile.Validate();
        Check(profile.Greetings.SequenceEqual(new[]{"新早晨","午间 ☀","傍晚","新深夜"})&&profile.Daily&&!profile.Timed,
            "only invalid periods restored, playback choice retained");
        Check(!GreetingDraft.RestoreDisabled(profile,previous),"no change on valid entries");
        profile.Greetings=new[]{"   ","line\nbreak",new string('A',40),"晚安"};
        Check(GreetingDraft.RestoreDisabled(profile,new string[4]),"missing history falls back to defaults");
        profile.Validate();
        var defaults=new SceneProfile();
        Check(profile.Greetings[0]==defaults.Greetings[0]&&profile.Greetings[1]==defaults.Greetings[1]&&
            profile.Greetings[2]==new string('A',40)&&profile.Greetings[3]=="晚安","per-period defaults preserve valid edits");
    }
    static void Profile(string root){
        string file=Path.Combine(root,SceneProfile.FileName);
        var profile=SceneProfile.Read(root);
        Check(profile.Same(new SceneProfile())&&!profile.Timed&&!profile.Shuffle&&!profile.Daily,"absent profile");
        profile.Daily=profile.Shuffle=profile.Timed=true;
        profile.Greetings[3]="夜深了 🌙";
        var photo=new SceneAsset(root,new string('a',64)+".jpg","",800,600);
        profile.Add(photo);profile.Add(photo);
        profile.Excluded.Add("photo");
        Check(profile.Library.Count==1&&profile.Active==photo.Key,"deduplicate imports");
        profile.Validate();
        var bytes=profile.Encode();
        File.WriteAllBytes(file,bytes);
        var read=Style.Read(root).Personal;
        Check(profile.Same(read)&&read.Find(photo.Key).Folder==Path.Combine(root,SceneProfile.AssetFolder),
              "player reads profile with local asset directory");
        var copy=read.Copy();
        copy.Greetings[3]="Changed";copy.Excluded.Add(photo.Key);
        Reject(copy.Validate,"two choices required for shuffle");
        copy.Remove(copy.Find(photo.Key));
        Check(!copy.Shuffle&&copy.Active==""&&!copy.Excluded.Contains(photo.Key),"remove last custom choice");
        Check(profile.Same(read),"editing copy keeps original lists and messages");
        foreach(var value in new[]{"","   ","line\nbreak",new string('A',41)}){
            var invalid=profile.Copy();invalid.Greetings[1]=value;
            Reject(invalid.Validate,"invalid greeting");
        }
        for(int i=1;i<SceneProfile.MaxScenes;i++)
            profile.Add(new SceneAsset(root,new string((char)('a'+i),64)+".jpg","",16,16));
        Reject(()=>profile.Add(new SceneAsset(root,new string('0',64)+".jpg","",16,16)),"scene limit");
        var badFlags=(byte[])bytes.Clone();badFlags[4]=0x80;
        foreach(var bad in new[]{badFlags,bytes.Take(bytes.Length-1).ToArray(),bytes.Concat(new byte[]{1}).ToArray(),
                                new byte[SceneProfile.Limit+1]}){
            File.WriteAllBytes(file,bad);
            Check(SceneProfile.Read(root).Same(new SceneProfile()),"invalid profile falls back to defaults");
        }
    }
    static void Daily(string root){
        var draft=new Style();
        string state=Path.Combine(root,"Playback.state");
        Check(!OpeningPolicy.SaveIfComplete(root,draft,Launch,true)&&!File.Exists(state),"default launch leaves no history");
        draft.Personal.Daily=true;
        Check(OpeningPolicy.Read(root).Due(draft.Personal,Launch),"new local day");
        Check(!OpeningPolicy.SaveIfComplete(root,draft,Launch,false)&&!File.Exists(state),"interruption before first completion");
        Check(OpeningPolicy.SaveIfComplete(root,draft,Launch,true)&&File.ReadAllText(state)=="20261231|","daily stores only launch date");
        var policy=OpeningPolicy.Read(root);
        Check(!policy.Due(draft.Personal,Launch.Date)&&!policy.Due(draft.Personal,Launch),"same local day skipped");
        var midnight=Launch.AddSeconds(1);
        Check(policy.Due(draft.Personal,midnight),"midnight starts a new day");
        Check(!OpeningPolicy.SaveIfComplete(root,draft,midnight,false)&&File.ReadAllText(state)=="20261231|",
              "skipped or failed playback cannot consume next day");
        draft.Personal.Daily=false;
        Check(policy.Due(draft.Personal,Launch),"disabled daily ignores history");
    }
    static void Shuffle(string root){
        var draft=new Style{Scene="photo"};
        var prefs=draft.Personal;prefs.Shuffle=true;
        string state=Path.Combine(root,"Playback.state");
        var first=OpeningPolicy.Read(root).Resolve(draft,Launch,new Pick());
        Check(first.Scene=="ink"&&draft.Scene=="photo","random choice leaves fixed preference alone");
        Check(OpeningPolicy.SaveIfComplete(root,first,Launch,true)&&File.ReadAllText(state)=="|ink","shuffle stores only the key");
        var policy=OpeningPolicy.Read(root);
        Check(policy.Due(prefs,Launch)&&policy.Resolve(draft,Launch,new Pick()).Scene=="photo","avoid previous built-in");
        string folder=Directory.CreateDirectory(Path.Combine(root,SceneProfile.AssetFolder)).FullName;
        var photo=new SceneAsset(folder,new string('a',64)+".jpg","",800,600);
        var video=new SceneAsset(folder,new string('b',64)+".jpg",new string('c',64)+".mp4",800,600);
        prefs.Add(photo);prefs.Add(video);prefs.Excluded.Add("ink");prefs.Excluded.Add("photo");
        prefs.Validate();
        // These markers test presence checks only. They are never decoded.
        File.WriteAllBytes(photo.StillPath,new byte[]{1});
        File.WriteAllBytes(video.StillPath,new byte[]{1});
        Check(prefs.Pool(true).SequenceEqual(new[]{photo.Key}),"exclude built-ins and missing clip");
        var single=policy.Resolve(draft,Launch,new Pick(true));
        Check(single.Background==photo&&prefs.Active==video.Key,"only available custom photo");
        Check(OpeningPolicy.SaveIfComplete(root,single,Launch,true),"save custom still");
        policy=OpeningPolicy.Read(root);
        Check(policy.Resolve(draft,Launch,new Pick()).Background==photo,"repeat allowed if only one asset remains");
        File.WriteAllBytes(video.ClipPath,new byte[]{1});
        prefs.Daily=true;
        var movie=policy.Resolve(draft,Launch,new Pick());
        Check(movie.Background==video,"previous photo removed when clip returns");
        Check(OpeningPolicy.SaveIfComplete(root,movie,Launch,true)&&File.ReadAllText(state)=="20261231|"+video.Key,
              "daily shuffle stores launch date and movie key");
        policy=OpeningPolicy.Read(root);
        Check(!policy.Due(prefs,Launch)&&policy.Resolve(draft,Launch.AddDays(1),new Pick(true)).Background==photo,
              "next day avoids previous clip");
        File.Delete(video.StillPath);File.Delete(photo.StillPath);
        draft.Scene="custom";
        Check(prefs.Pool(true).Count==0&&policy.Resolve(draft,Launch,new Pick()).Scene=="ink","empty pool and missing posters");
        prefs.Shuffle=false;
        Check(policy.Resolve(draft,Launch,new Pick()).Scene=="ink"&&draft.Background==video,"missing fixed scene keeps preference");
    }
    static void StateFiles(string root){
        string file=Path.Combine(root,"Playback.state");
        var draft=new Style();draft.Personal.Daily=draft.Personal.Shuffle=true;
        foreach(string damaged in new[]{"20261231","20261231|bad","20261231|ink|photo","20260229|ink","invalid|ink"}){
            File.WriteAllText(file,damaged,Encoding.ASCII);
            var policy=OpeningPolicy.Read(root);
            Check(policy.Due(draft.Personal,Launch)&&policy.Resolve(draft,Launch,new Pick()).Scene=="ink",
                  "discard corrupt state "+damaged);
        }
        File.WriteAllBytes(file,new byte[0]);
        Check(OpeningPolicy.Read(root).Due(draft.Personal,Launch)&&OpeningPolicy.SaveIfComplete(root,draft,Launch,true)
              &&!OpeningPolicy.Read(root).Due(draft.Personal,Launch),"recover from empty state");
        using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None)){
            Check(OpeningPolicy.Read(root).Due(draft.Personal,Launch),"unreadable state does not block playback");
            Check(!OpeningPolicy.SaveIfComplete(root,draft,Launch.AddDays(1),true),"locked state cannot be replaced");
        }
        Check(File.ReadAllText(file)=="20261231|ink","preserve existing state on write failure");
        File.WriteAllBytes(file,new byte[97]);
        Check(!OpeningPolicy.SaveIfComplete(root,draft,Launch,true)&&new FileInfo(file).Length==97,"preserve oversized file");
        Check(Directory.GetFiles(root,"*.tmp").Length==0,"no temporary writes left");
    }
    internal static int Run(){
        count=0;
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"policy-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try{
            Greetings();DisabledGreetings();Profile(root);Daily(root);Shuffle(root);StateFiles(root);
            Console.WriteLine("PASS "+count+" local greeting, profile and playback policy checks.");
            return count;
        }finally{Directory.Delete(root,true);}
    }
}
