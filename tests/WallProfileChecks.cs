using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DunGlow.Wallpaper {
    // This suite creates a fresh profile next to the disposable test binary.
    // It never touches startup, Codex, the user's gallery or production settings.
    internal static class WallProfileChecks {
        static int count;
        static void Check(bool ok, string name) {
            if (!ok) throw new InvalidOperationException("FAIL wallpaper profile: " + name);
            count++;
        }
        static void Reject(Action action, string name) {
            try { action(); }
            catch (IOException) { count++; return; }
            catch (UnauthorizedAccessException) { count++; return; }
            throw new InvalidOperationException("Unexpected write: " + name);
        }
        static bool Default(WallProfile p) {
            return !p.Enabled && p.Motion && !p.AutoDim && p.Image == "" &&
                p.Opacity == 36 && p.Reading == 17 && p.Frost == 50 &&
                p.FocusX == 54 && p.FocusY == 34;
        }
        static void Bounds() {
            var p = new WallProfile();
            var other = p.Copy();
            other.Enabled = true;
            other.Image = null;
            other.Reading = Int32.MaxValue;
            other.Opacity = Int32.MaxValue;
            other.Frost = Int32.MinValue;
            other.FocusX = Int32.MaxValue;
            other.FocusY = Int32.MinValue;
            other.Normalize();
            Check(Default(p) && !Object.ReferenceEquals(p, other), "copy isolation");
            Check(other.Enabled && other.Opacity == 75 && other.Reading == 32 &&
                  other.Frost == 0 && other.Image == "", "upper/lower bounds");
            Check(other.FocusX == 100 && other.FocusY == 0, "clamp right and top");
            other.Opacity = 6;
            other.Frost = Int32.MaxValue;
            other.FocusX = -1;
            other.FocusY = 101;
            other.Normalize();
            Check(other.FocusX == 0 && other.FocusY == 100, "clamp left and bottom");
            Check(other.Reading == 6 && other.Frost == 100, "reading strength cannot increase opacity");
            other.Opacity = Int32.MinValue;
            other.Reading = Int32.MinValue;
            other.Normalize();
            Check(other.Opacity == 0 && other.Reading == 0, "zero");
        }

        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool CreateHardLinkW(string file, string existing, IntPtr security);
        static void Storage(string root) {
            string cfg = Path.Combine(root, "Wallpaper.ini");
            string image = Path.Combine(root, "蓝 色=Test.PnG");
            byte[] png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");
            File.WriteAllBytes(image, png);
            using (var opened = WallProfile.OpenImage(image))
                Check(opened.Position == 0 && opened.Length == png.Length && opened.ReadByte() == 137 && !opened.CanWrite,
                      "validated PNG stream starts at byte zero and is read only");
            Check(Default(WallProfile.Load(root)) && !File.Exists(cfg), "load does not opt in");
            bool invalid;
            Check(!WallProfile.Load(root,out invalid).Enabled&&!invalid,"new profile distinct from bad profile");
            File.WriteAllText(cfg,"v=2\r\nenabled=1");
            Check(!WallProfile.Load(root,out invalid).Enabled&&invalid,"interrupted profile routes to settings");
            var stale=new WallProfile{Enabled=true,Image=image};
            stale.Save(root);
            File.Delete(image);
            Check(!WallProfile.Load(root,out invalid).Enabled&&invalid,"missing wallpaper routes to settings");
            File.WriteAllBytes(image,png);
            Check(WallProfile.Load(root,out invalid).Enabled&&!invalid,"reattached file");
            new WallProfile().Save(root);
            Check(!WallProfile.Load(root,out invalid).Enabled&&!invalid,"explicit off permits ordinary quick launch");
            byte[] snapshot;
            var first=WallProfile.Load(root,out invalid,out snapshot);
            var other=first.Copy();other.Frost=13;other.Save(root);
            first.Frost=27;
            Check(!first.SaveIfCurrent(root,snapshot)&&WallProfile.Load(root).Frost==13,"reject actual concurrent edit");
            Check(other.SaveIfCurrent(root,snapshot),"accept matching concurrent save");
            var inactive=new WallProfile{Enabled=false,Image=image,Frost=86,FocusX=42,Motion=false};
            inactive.Save(root);
            string disabledText=File.ReadAllText(cfg);
            File.Delete(image);
            var disabled=WallProfile.Load(root,out invalid,out snapshot);
            Check(!invalid&&!disabled.Enabled&&disabled.Image==""&&disabled.Frost==86&&
                !disabled.Motion&&disabled.FocusX==42,"missing disabled image keeps preferences and quick launch");
            inactive.Enabled=true;
            for(int attempt=0;attempt<2;attempt++){
                bool rejected=false;
                try{inactive.SaveIfCurrent(root,snapshot);}catch(InvalidDataException){rejected=true;}
                Check(rejected&&inactive.Image==image&&File.ReadAllText(cfg)==disabledText,
                    "missing image retry cannot switch to enabled built-in art");
            }
            File.WriteAllBytes(image,png);
            Check(WallProfile.Load(root,out invalid).Image==image&&!invalid,"reconnected image restored without an edit");
            new WallProfile().Save(root);
            Check(Default(WallProfile.Load(root)), "saving untouched defaults leaves all opt-ins off");
            string legacy = "v=1\r\nmotion=1\r\nautoDim=0\r\nopacity=26\r\nreading=11\r\nfrost=45\r\nimage=\r\nenabled=1\r\n";
            File.WriteAllText(cfg, legacy);
            var migrated = WallProfile.Load(root);
            Check(migrated.Enabled && !migrated.AutoDim && migrated.Motion && migrated.Opacity == 26 &&
                  migrated.Reading == 11 && migrated.Frost == 45 && migrated.FocusX == 54 &&
                  migrated.FocusY == 34, "version 1 retains all previous choices and gains default focus");
            Check(File.ReadAllText(cfg) == legacy, "legacy read does not write");
            migrated.Opacity = 75;
            migrated.FocusX = 0;
            migrated.FocusY = 100;
            migrated.Save(root);
            var upgraded = WallProfile.Load(root);
            Check(upgraded.Opacity == 75 && upgraded.Reading == 11 &&
                  upgraded.FocusX == 0 && upgraded.FocusY == 100 && upgraded.Enabled &&
                  !upgraded.AutoDim && File.ReadAllText(cfg).StartsWith("v=2\r\n", StringComparison.Ordinal),
                  "version 2 focus endpoints and maximum opacity");
            Check(File.ReadAllLines(cfg).Length == 10, "only ten display preferences including the version");
            var a = new WallProfile { Enabled=true, Motion=false, AutoDim=true,
                Opacity=39, Reading=30, Frost=90, FocusX=63, FocusY=23, Image=image };
            a.Save(root + "\\");
            var b = WallProfile.Load(root);
            Check(b.Enabled && !b.Motion && b.AutoDim && b.Opacity == 39 && b.Reading == 30 &&
                  b.Frost == 90 && b.FocusX == 63 && b.FocusY == 23 && b.Image == image,
                  "roundtrip, independent focal points and Unicode");
            string valid = File.ReadAllText(cfg);
            b.Motion = true; b.AutoDim = false; b.Enabled = false;
            b.Save(root);
            var c = WallProfile.Load(root);
            Check(!c.Enabled && !c.AutoDim && c.Motion && c.Image == image, "replace and disable");
            string before = File.ReadAllText(cfg);
            using (var locked = File.Open(cfg, FileMode.Open, FileAccess.Read, FileShare.Read))
                Reject(delegate { a.Save(root); }, "open destination");
            Check(before == File.ReadAllText(cfg) && Directory.GetFiles(root, "*.tmp").Length == 0,
                  "atomic failure retains the old file and removes its own temporary");
            a.Save(root);
            File.WriteAllText(cfg, valid.Replace("\r\n", "\n"), new UTF8Encoding(true));
            Check(WallProfile.Load(root).Enabled, "UTF8 BOM and LF");
            string truncated = valid.TrimEnd('\r','\n');
            bool safe = true;
            for (int i = 0; i < truncated.Length && safe; i++) {
                File.WriteAllText(cfg, truncated.Substring(0, i));
                safe = Default(WallProfile.Load(root));
            }
            Check(safe, "truncated writes fail closed at every partial prefix");
            foreach (string changed in new[] {
                "", "enabled=1", valid.Replace("v=2","v=1"), valid.Replace("v=2","v=3"),
                legacy.Replace("v=1","v=2"), legacy+"focusX=20", legacy.Replace("frost=45",""),
                valid.Replace("enabled=1","enabled=yes"),
                valid.Replace("motion=0","motion=2"), valid.Replace("autoDim=1","autoDim=01"),
                valid.Replace("opacity=39","opacity=76"), valid.Replace("opacity=39","opacity=-1"),
                valid.Replace("opacity=39","opacity=20"), valid.Replace("reading=30","reading=33"),
                valid.Replace("frost=90","frost=101"), valid.Replace("frost=90","frost=4294967296"),
                valid.Replace("focusX=63","focusX=-1"), valid.Replace("focusY=23","focusY=101"),
                valid.Replace("focusX=63","focusX=101"), valid.Replace("focusY=23","focusY=-1"),
                valid.Replace("focusX=63","focusX=63.5"), valid.Replace("focusY=23","focusY=NaN"),
                valid.Replace("focusX=63",""), valid.Replace("focusY=23",""),
                valid.Replace("focusX=63","other=63"), valid.Replace("focusY=23","focusX=23"),
                valid+"debug=1", valid+"port=3000",
                valid+"enabled=1", valid+"ENABLED=0", valid+"another=1", valid+"#",
                valid.Replace("motion=0",""), valid.Replace("motion=0","missing=1"), valid+"\0"
            }) {
                File.WriteAllText(cfg, changed);
                Check(Default(WallProfile.Load(root)), "malformed input");
            }
            File.WriteAllBytes(cfg, new byte[]{0xC3,0x28});
            Check(Default(WallProfile.Load(root)), "malformed UTF8");
            File.WriteAllBytes(cfg, new byte[4097]);
            Check(Default(WallProfile.Load(root)), "oversize config");
            Reject(delegate { b.Save(root); }, "never replace oversize file");
            Check(new FileInfo(cfg).Length == 4097, "oversize config retained");
            File.WriteAllText(cfg, valid);
            string alias = Path.Combine(root,"alias.ini");
            if (CreateHardLinkW(alias, cfg, IntPtr.Zero)) {
                Check(Default(WallProfile.Load(root)), "do not read a hard-linked ini");
                Reject(delegate { b.Save(root); }, "do not replace a hard-linked ini");
                Check(File.ReadAllText(alias) == valid, "hard link preserved");
                File.Delete(alias);
            }
            File.Delete(image);
            var absent = WallProfile.Load(root);
            Check(Default(absent), "missing source does not enable another image");
            File.Delete(cfg);
            Directory.CreateDirectory(cfg);
            try {
                Reject(delegate { a.Save(root); }, "directory instead of ini");
                Check(Default(WallProfile.Load(root)), "not a regular file");
            } finally { Directory.Delete(cfg); }
            string missing = Path.Combine(root, "absent");
            Reject(delegate { a.Save(missing); }, "missing directory");
            Check(!Directory.Exists(missing), "no folder implicitly created");
            string child = Directory.CreateDirectory(Path.Combine(root, "child")).FullName;
            try {
                Reject(delegate { a.Save(child + @"\.."); }, "folder traversal");
                Check(!File.Exists(cfg), "no write outside requested directory");
            } finally { Directory.Delete(child); }
        }
        static void ConcurrentSaves(string root){
            const int writers=4;
            string cfg=Path.Combine(root,"Wallpaper.ini");
            for(int n=0;n<4;n++){
                // Exercise both an absent INI and an existing profile.
                if(n==0)File.Delete(cfg);
                else new WallProfile().Save(root);
                bool invalid;
                byte[] revision;
                WallProfile.Load(root,out invalid,out revision);
                Check(!invalid,"concurrent save baseline");
                var workers=new Thread[writers];
                var errors=new Exception[writers];
                var saved=new bool[writers];
                using(var start=new ManualResetEvent(false))
                using(var ready=new CountdownEvent(writers)){
                    for(int i=0;i<writers;i++){
                        int index=i;
                        workers[i]=new Thread(delegate(){
                            try{
                                var change=new WallProfile{Frost=20+index};
                                ready.Signal();start.WaitOne();
                                saved[index]=change.SaveIfCurrent(root,revision);
                            }catch(Exception ex){errors[index]=ex;}
                        }){IsBackground=true};
                        workers[i].Start();
                    }
                    bool allReady=ready.Wait(5000);
                    start.Set();
                    var observed=WallProfile.Load(root,out invalid);
                    foreach(var worker in workers)Check(worker.Join(6000),"concurrent save completed");
                    Check(allReady,"synchronized save attempts");
                    Check(!invalid&&(observed.Frost==50||(observed.Frost>=20&&observed.Frost<20+writers)),
                        "concurrent reader sees a complete revision");
                }
                int winner=-1;
                for(int i=0;i<writers;i++){
                    if(errors[i]!=null)throw new InvalidOperationException("Concurrent save failed",errors[i]);
                    if(!saved[i])continue;
                    Check(winner<0,"one distinct revision wins");
                    winner=i;
                }
                Check(winner>=0&&WallProfile.Load(root,out invalid).Frost==20+winner&&!invalid,
                    "winning revision remains on disk");
                Check(Directory.GetFiles(root,".wall-*.tmp").Length==0,"concurrent save temp cleanup");
            }
        }
        static void Paths(string root) {
            string jpeg = Path.Combine(root,"landscape.JPEG");
            string jpg = Path.Combine(root,"landscape.jpg");
            string txt = Path.Combine(root,"document.txt");
            string empty = Path.Combine(root,"empty.png");
            string wrong = Path.Combine(root,"wrong.png");
            string text = Path.Combine(root,"text.jpg");
            File.WriteAllBytes(jpeg, new byte[]{255,216,255,224,0,16,74,70,73,70,0,1,255,217});
            File.Copy(jpeg, jpg); File.Copy(jpeg, txt);
            File.Copy(jpeg, wrong);
            File.WriteAllBytes(empty, new byte[0]);
            File.WriteAllText(text,"Renamed text");
            foreach (string name in new[] {jpeg, jpg}) {
                var p = new WallProfile { Image=name.Replace('\\','/') };
                p.Normalize();
                Check(p.Image == name, "local JPEG extension");
                using (var opened = WallProfile.OpenImage(name))
                    Check(opened.Position == 0 && opened.ReadByte() == 255, "validated JPEG stream at byte zero");
            }
            foreach (string name in new[] {
                "", null, " ", empty, txt, wrong, text, jpg + ":ads.jpg", jpeg + "\n", jpeg + "\0",
                @"\\localhost\share\file.png", @"\\?\"+jpg, "file:///"+jpg, "file.jpg",
                @"C:relative.jpg", @"\driveRelative.png", root+@"\.\landscape.jpg",
                root+@"\not-a-folder\..\landscape.jpg", root+@"\*.jpg", jpeg+"  ", root,
                root+@"\AUX.jpg", root+@"\conin$.jpg", root+@"\lpt1.JPEG", root+@"\COM².jpg"
            }) {
                var p = new WallProfile { Image=name };
                p.Normalize();
                Check(p.Image == "", "unsafe image path");
            }
        }
        internal static int Run() {
            count = 0;
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wp-"+Path.GetRandomFileName());
            if (Directory.Exists(path)) throw new IOException("Profile test folder already exists");
            Directory.CreateDirectory(path);
            try {
                Bounds(); Storage(path); ConcurrentSaves(path); Paths(path);
                Console.WriteLine("PASS " + count + " wallpaper profile and atomic save checks.");
                return count;
            } finally {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Unexpected replacement of test folder");
                foreach (string name in new[]{"Wallpaper.ini", "alias.ini", "蓝 色=Test.PnG",
                        "landscape.JPEG", "landscape.jpg", "document.txt", "empty.png","wrong.png","text.jpg"})
                    File.Delete(Path.Combine(path,name));
                Directory.Delete(path);
            }
        }
    }
}
