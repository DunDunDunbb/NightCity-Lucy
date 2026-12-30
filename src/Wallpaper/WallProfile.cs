using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace DunGlow.Wallpaper {
    // This portable profile never reads the splash preferences or changes login settings.
    internal sealed class WallProfile {
        // A visual preference only. This setting does not grant debugging access.
        public bool Enabled { get; set; }
        public bool Motion { get; set; }
        // CSS may use the page structure to distinguish a conversation from a blank page.
        public bool AutoDim { get; set; }
        public int Opacity { get; set; }
        public int Reading { get; set; }
        public int Frost { get; set; }
        public int FocusX { get; set; }
        public int FocusY { get; set; }
        public string Image { get; set; }

        public WallProfile() {
            Motion = true;
            Enabled = AutoDim = false;
            Opacity = 36;
            Reading = 17;
            Frost = 50;
            FocusX = 54;
            FocusY = 34;
            Image = "";
        }

        public WallProfile Copy() { return (WallProfile)MemberwiseClone(); }

        public void Normalize() {
            Opacity = Math.Max(0, Math.Min(75, Opacity));
            Reading = Math.Max(0, Math.Min(Math.Min(32, Opacity), Reading));
            Frost = Math.Max(0, Math.Min(100, Frost));
            FocusX = Math.Max(0, Math.Min(100, FocusX));
            FocusY = Math.Max(0, Math.Min(100, FocusY));
            Image = LocalImage(Image);
        }

        const int MaxIni = 4096, MaxImage = 64 * 1024 * 1024;
        const FileAttributes Link = FileAttributes.ReparsePoint | FileAttributes.Device | FileAttributes.Offline;
        static readonly UTF8Encoding Utf = new UTF8Encoding(false, true);
        static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;

        static IOException UnsafePath() {
            return new IOException("请使用本机普通文件和目录，避免链接、网络位置和异常大小的配置文件。");
        }

        // Check the drive and then each directory from the root down. An intermediate
        // junction must not lead us to enumerate or open anything on a network share.
        static string LocalPath(string value, bool folder) {
            if (String.IsNullOrEmpty(value)) throw UnsafePath();
            string path = value.Replace('/', '\\');
            if (path.Length < 3 || path[1] != ':' || path[2] != '\\' ||
                path.IndexOf(':', 2) >= 0 || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                throw UnsafePath();
            char letter = Char.ToUpperInvariant(path[0]);
            if (letter < 'A' || letter > 'Z') throw UnsafePath();
            if (folder && path.Length > 3) path = path.TrimEnd('\\');
            string root = path.Substring(0, 3);
            var drive = new DriveInfo(root).DriveType;
            if (drive != DriveType.Fixed && drive != DriveType.Removable && drive != DriveType.Ram)
                throw UnsafePath();
            string current = root;
            var parts = path.Substring(3).Split('\\');
            for (int i = 0; i < parts.Length; i++) {
                string part = parts[i];
                if (part.Length == 0 || part.EndsWith(" ", StringComparison.Ordinal) ||
                    part.EndsWith(".", StringComparison.Ordinal) ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) throw UnsafePath();
                // Windows interprets reserved basenames such as CON.jpg as devices.
                string stem = part.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
                if (stem == "CON" || stem == "NUL" || stem == "PRN" || stem == "AUX" ||
                    stem == "CONIN$" || stem == "CONOUT$" ||
                    (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                     stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".IndexOf(stem[3]) >= 0))
                    throw UnsafePath();
                if (i == parts.Length - 1 && !folder) break;
                current = Path.Combine(current, part);
                if ((File.GetAttributes(current) & (Link | FileAttributes.Directory)) != FileAttributes.Directory)
                    throw UnsafePath();
            }
            if (!String.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase))
                throw UnsafePath();
            return path;
        }

        static bool Expected(Exception error) {
            return error is IOException || error is UnauthorizedAccessException ||
                   error is ArgumentException || error is NotSupportedException || error is SecurityException;
        }

        static string LocalImage(string value) {
            if (String.IsNullOrWhiteSpace(value)) return "";
            try {
                using (OpenImage(value)) return value.Replace('/', '\\');
            } catch (Exception e) {
                if (!Expected(e)) throw;
                return "";
            }
        }

        static readonly byte[] Png = {137,80,78,71,13,10,26,10};
        static readonly byte[] Jpeg = {255,216,255};
        static readonly byte[] Gif = {71,73,70,56};
        // Return the very handle checked here to the decoder. The caller still
        // validates pixel dimensions before decoding and disposes this stream.
        internal static FileStream OpenImage(string path) {
            path = LocalPath(path, false);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext != ".jpg" && ext != ".jpeg" && ext != ".png" && ext != ".gif") throw UnsafePath();
            FileStream file = OpenRegular(path, true);
            try {
                foreach (byte mark in ext == ".gif" ? Gif : ext == ".png" ? Png : Jpeg)
                    if (file.ReadByte() != mark) throw UnsafePath();
                file.Position = 0;
                return file;
            } catch {
                file.Dispose();
                throw;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct FileRecord {
            internal uint Attributes, CL, CH, AL, AH, WL, WH, Volume, SizeHi, SizeLo, Links, FileHi, FileLo;
        }
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileRecord info);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
        static extern SafeFileHandle CreateFileW(string file, uint access, uint share, IntPtr security,
                                                uint disposition, uint flags, IntPtr template);

        static FileStream OpenRegular(string path, bool image) {
            // OPEN_EXISTING | FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_OPEN_NO_RECALL.
            var handle = CreateFileW(path, 0x80000000, 1, IntPtr.Zero, 3, 0x00300000, IntPtr.Zero);
            try {
                if (handle.IsInvalid) {
                    if (!image && Marshal.GetLastWin32Error() == 2) { handle.Dispose(); return null; }
                    throw new IOException("无法读取壁纸或设置，请确认文件未被占用。");
                }
                FileRecord info;
                if (!GetFileInformationByHandle(handle, out info) || (!image && info.Links != 1) ||
                    ((FileAttributes)info.Attributes & (Link | FileAttributes.Directory)) != 0 ||
                    info.SizeHi != 0 || info.SizeLo > (image ? MaxImage : MaxIni)) throw UnsafePath();
                return new FileStream(handle, FileAccess.Read);
            } catch {
                handle.Dispose();
                throw;
            }
        }

        static byte[] ReadFile(string path) {
            using (var file = OpenRegular(path, false)) {
                if (file == null) return null;
                var bytes = new byte[file.Length];
                for (int offset = 0; offset < bytes.Length;) {
                    int n = file.Read(bytes, offset, bytes.Length - offset);
                    if (n <= 0) throw new EndOfStreamException();
                    offset += n;
                }
                return bytes;
            }
        }

        static string Config(string folder) { return Path.Combine(LocalPath(folder, true), "Wallpaper.ini"); }
        static string Bit(bool value) { return value ? "1" : "0"; }
        byte[] Encode() {
            // Emit opt-in last. No truncated image path can turn into an enabled default.
            string body = String.Format(Numbers,
                "v=2\r\nmotion={0}\r\nautoDim={1}\r\nopacity={2}\r\nreading={3}\r\nfrost={4}\r\n" +
                "focusX={5}\r\nfocusY={6}\r\nimage={7}\r\nenabled={8}\r\n",
                Bit(Motion), Bit(AutoDim), Opacity, Reading, Frost, FocusX, FocusY, Image, Bit(Enabled));
            byte[] data = Utf.GetBytes(body);
            if (data.Length > MaxIni) throw UnsafePath();
            return data;
        }

        // Require all keys exactly once. An interrupted or malformed edit must never
        // opt in a user who previously disabled the wallpaper.
        public static WallProfile Load(string folder) {
            bool invalid;
            return Load(folder,out invalid);
        }
        internal static WallProfile Load(string folder,out bool invalid) {
            byte[] revision;
            return Load(folder,out invalid,out revision);
        }
        internal static WallProfile Load(string folder,out bool invalid,out byte[] revision) {
            invalid=true;revision=null;
            try {
                var data = WithSettings(delegate{return ReadFile(Config(folder));});
                revision=data;
                if (data == null) { invalid=false; return new WallProfile(); }
                string text = Utf.GetString(data).TrimStart('\uFEFF').Replace("\r\n", "\n");
                var values = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string row in text.Split('\n')) {
                    if (row.Length == 0) continue;
                    int mark = row.IndexOf('=');
                    if (mark <= 0 || row.IndexOf('\r') >= 0 || row.IndexOf('\0') >= 0) return new WallProfile();
                    string key = row.Substring(0, mark);
                    if (values.ContainsKey(key)) return new WallProfile();
                    values.Add(key, row.Substring(mark + 1));
                }
                foreach (string key in new[]{"v","enabled","motion","autoDim","opacity","reading","frost","image"})
                    if (!values.ContainsKey(key)) return new WallProfile();
                // Version 1 had no focal point. Only a complete eight-key record may
                // use the new defaults, not a damaged version 2 missing its coordinates.
                bool legacy = values["v"] == "1";
                if (legacy ? values.Count != 8 :
                    values["v"] != "2" || values.Count != 10 ||
                    !values.ContainsKey("focusX") || !values.ContainsKey("focusY")) return new WallProfile();
                foreach (string key in new[]{"enabled","motion","autoDim"})
                    if (values[key] != "0" && values[key] != "1") return new WallProfile();
                int opacity, reading, frost;
                if (!Int32.TryParse(values["opacity"], NumberStyles.None, Numbers, out opacity) ||
                    !Int32.TryParse(values["reading"], NumberStyles.None, Numbers, out reading) ||
                    !Int32.TryParse(values["frost"], NumberStyles.None, Numbers, out frost) ||
                    opacity > (legacy ? 55 : 75) || reading > 32 || reading > opacity || frost > 100)
                    return new WallProfile();
                var p = new WallProfile {
                    Enabled = values["enabled"] == "1", Motion = values["motion"] == "1",
                    AutoDim = values["autoDim"] == "1", Opacity = opacity, Reading = reading,
                    Frost = frost, Image = values["image"]
                };
                if (!legacy) {
                    int x, y;
                    if (!Int32.TryParse(values["focusX"], NumberStyles.None, Numbers, out x) ||
                        !Int32.TryParse(values["focusY"], NumberStyles.None, Numbers, out y) ||
                        x > 100 || y > 100) return new WallProfile();
                    p.FocusX = x;
                    p.FocusY = y;
                }
                p.Normalize();
                // A missing image must never opt an active profile into the built-in
                // art. An explicitly disabled profile can still launch normally.
                if (p.Enabled && values["image"].Length != 0 && p.Image.Length == 0) return new WallProfile();
                invalid=false;
                return p;
            } catch (Exception e) {
                if (!Expected(e)) throw;
                return new WallProfile();
            }
        }

        static bool Same(byte[] a, byte[] b) {
            if (a == null || b == null) return a == b;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public void Save(string folder) {
            SaveCore(folder,false,null);
        }
        // Compare the bytes read when the settings page opened. An image being
        // moved must not be confused with a concurrent edit to the INI itself.
        internal bool SaveIfCurrent(string folder,byte[] revision){
            return SaveCore(folder,true,revision);
        }
        bool SaveCore(string folder,bool guard,byte[] revision) {
            return WithSettings(delegate{return WriteCurrent(folder,guard,revision);});
        }
        static T WithSettings<T>(Func<T> operation){
            // Serialize the revision check and replacement across editor processes.
            // Readers also need a stable snapshot: opening an INI during the Windows
            // replacement can fail with a sharing violation and look like corruption.
            using(var gate=new Mutex(false,@"Local\DunGlow.Wallpaper.Settings.1")){
                bool acquired=false;
                try{
                    try{acquired=gate.WaitOne(1500);}catch(AbandonedMutexException){acquired=true;}
                    if(!acquired)throw new IOException("其他窗口正在保存壁纸设置，请稍后重试。");
                    return operation();
                }finally{if(acquired)gate.ReleaseMutex();}
            }
        }
        bool WriteCurrent(string folder,bool guard,byte[] revision){
            string file = Config(folder);
            byte[] prior = ReadFile(file);
            // Work on a copy. A failed attempt must not turn a moved image into
            // an empty path, which is a valid request for the built-in image.
            var snapshot=Copy();
            snapshot.Normalize();
            if(snapshot.Enabled&&!String.IsNullOrEmpty(Image)&&snapshot.Image=="")
                throw new InvalidDataException("原壁纸已不可用。");
            byte[] next = snapshot.Encode();
            if (Same(prior, next)) return true;
            if(guard&&!Same(prior,revision))return false;
            string temp = Path.Combine(Path.GetDirectoryName(file), ".wall-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool own = false;
            try {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write,
                        FileShare.None, 4096, FileOptions.WriteThrough)) {
                    own = true;
                    stream.Write(next, 0, next.Length);
                    stream.Flush(true);
                }
                if (Config(folder) != file || !Same(prior, ReadFile(file)) || !Same(next, ReadFile(temp)))
                    throw new IOException("壁纸设置已变更，请重新打开设置。");
                if (prior == null) File.Move(temp, file);
                else File.Replace(temp, file, null);
                own = false;
                return true;
            } finally {
                if (own) {
                    try {
                        if (Config(folder) == file && (File.GetAttributes(temp) & Link) == 0) File.Delete(temp);
                    } catch (Exception e) { if (!Expected(e)) throw; }
                }
            }
        }
    }
}
