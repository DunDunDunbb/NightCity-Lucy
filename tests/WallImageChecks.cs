using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DunGlow.Wallpaper {
    internal static class WallImageChecks {
        const string Marker = "WALL_TEST_METADATA_43281";
        static int count;
        static void Check(bool ok, string name) {
            if (!ok) throw new Exception("FAIL wallpaper image: "+name);
            count++;
        }
        static void Reject(WallProfile profile, string name) {
            try { WallImage.DataUri(profile); }
            catch (InvalidDataException) { count++; return; }
            catch (IOException) { count++; return; }
            throw new Exception("Unexpectedly accepted: "+name);
        }
        static byte[] Payload(string uri, string kind) {
            string prefix="data:image/"+kind+";base64,";
            Check(uri.StartsWith(prefix,StringComparison.Ordinal) && uri.Length <= 6*1024*1024,"bounded "+kind+" URI");
            byte[] bytes=Convert.FromBase64String(uri.Substring(prefix.Length));
            Check(prefix+Convert.ToBase64String(bytes)==uri,"canonical base64 only");
            Check(!Encoding.ASCII.GetString(bytes).Contains(Marker),"no local metadata");
            return bytes;
        }
        static byte[] Art(int w,int h,bool png,bool noisy,bool opaque=false,bool translucentEdge=false) {
            using (var b=new Bitmap(w,h,PixelFormat.Format32bppArgb))
            using (var f=new MemoryStream()) {
                if (noisy) {
                    var raster=b.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,b.PixelFormat);
                    try {
                        var pixels=new byte[w*h*4];
                        new Random(714).NextBytes(pixels);
                        if (opaque) {
                            for (int i=3;i<pixels.Length;i+=4) pixels[i]=255;
                            if (translucentEdge) pixels[pixels.Length-1]=254;
                            // Keep the center marker crisp after a quality fallback.
                            for (int y=h/2-18;y<h/2+18;y++)
                                for (int x=w/2-40;x<w/2+40;x++) {
                                    int at=(y*w+x)*4;
                                    pixels[at]=pixels[at+1]=pixels[at+2]=(byte)(x%2==0?240:16);
                                }
                        }
                        Marshal.Copy(pixels,0,raster.Scan0,pixels.Length);
                    } finally { b.UnlockBits(raster); }
                } else using (var g=Graphics.FromImage(b)) {
                    g.Clear(png?Color.Transparent:Color.White);
                    g.FillRectangle(Brushes.Red,0,0,w/2,h/2);
                    g.FillRectangle(Brushes.Blue,w/2,h/2,w-w/2,h-h/2);
                }
                b.Save(f,png?ImageFormat.Png:ImageFormat.Jpeg);
                return f.ToArray();
            }
        }
        static byte[] Join(params byte[][] pieces) {
            using (var bytes=new MemoryStream()) {
                foreach (var p in pieces) bytes.Write(p,0,p.Length);
                return bytes.ToArray();
            }
        }
        static byte[] Big(uint x) {
            return new byte[]{(byte)(x>>24),(byte)(x>>16),(byte)(x>>8),(byte)x};
        }
        static bool PixelDataOnly(byte[] b,bool png) {
            int i=png?8:2;
            while (i<b.Length) {
                if (png) {
                    string chunk=Encoding.ASCII.GetString(b,i+4,4);
                    if (chunk=="IEND") return i+12==b.Length;
                    if (chunk!="IHDR"&&chunk!="IDAT") return false;
                    i+=12+(b[i]<<24)+(b[i+1]<<16)+(b[i+2]<<8)+b[i+3];
                } else {
                    int tag=b[i+1];
                    if (tag==218) return true;
                    if ((tag>=224&&tag<=239)||tag==254) return false;
                    i+=2+b[i+2]*256+b[i+3];
                }
            }
            return false;
        }
        static byte[] Extra(byte[] png, string type, byte[] body) {
            var data=Join(Encoding.ASCII.GetBytes(type),body);
            uint crc=0xffffffff;
            foreach (byte v in data) {
                crc ^= v;
                for (int bit=0;bit<8;bit++) crc=(crc&1)!=0 ? (crc>>1)^0xedb88320 : crc>>1;
            }
            return Join(png.Take(33).ToArray(),Big((uint)body.Length),data,Big(~crc),png.Skip(33).ToArray());
        }
        static byte[] Oriented(byte[] photo, bool png, byte direction) {
            var exif=new byte[]{73,73,42,0,8,0,0,0,1,0,18,1,3,0,1,0,0,0,direction,0,0,0,0,0,0,0};
            if (png) return Extra(Extra(photo,"eXIf",exif),"tEXt",Encoding.ASCII.GetBytes("Author\0"+Marker));
            return Join(new byte[]{255,216,255,225,0,34,69,120,105,102,0,0},exif,
                        new byte[]{255,254,0,(byte)(2+Marker.Length)},Encoding.ASCII.GetBytes(Marker),photo.Skip(2).ToArray());
        }
        internal static int Run() {
            count=0;
            var p=new WallProfile();
            byte[] original=Payload(WallImage.DataUri(p),"png");
            using (var embedded=typeof(WallImage).Assembly.GetManifestResourceStream("dunglow.lucy.png"))
            using (var copy=new MemoryStream()) {
                embedded.CopyTo(copy);
                Check(copy.ToArray().SequenceEqual(original),"embedded PNG is bit exact");
            }
            using (var image=WallImage.Read(p))
                Check(image.Width==1280 && image.Height==720,"Lucy original dimensions");
            string dir=Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Path.GetRandomFileName())).FullName;
            string png=Path.Combine(dir,Marker+".png"), jpg=Path.Combine(dir,Marker+".jpeg");
            try {
                foreach (bool alpha in new[]{true,false}) {
                    p.Image=alpha?png:jpg;
                    var clear=Art(80,48,alpha,false);
                    for (byte orientation=1;orientation<=8;orientation++) {
                        File.WriteAllBytes(p.Image,Oriented(clear,alpha,orientation));
                        var bytes=Payload(WallImage.DataUri(p),alpha?"png":"jpeg");
                        Check(PixelDataOnly(bytes,alpha),"no auxiliary chunks, comments or application metadata");
                        using (var file=new MemoryStream(bytes))
                        using (var d=new Bitmap(file))
                        using (var src=WallImage.Read(p)) {
                            int width=orientation<5?80:48, height=orientation<5?48:80;
                            Check(d.Width==width && d.Height==height && src.Size==d.Size,"oriented size "+orientation);
                            var c=d.GetPixel(orientation==2||orientation==3||orientation==6||orientation==7?width-8:8,
                                             orientation==3||orientation==4||orientation==7||orientation==8?height-8:8);
                            Check(c.R>200 && c.B<45 && c.G<45,"oriented red quadrant "+orientation);
                            Check(!d.PropertyIdList.Contains(274),"EXIF removed");
                            if (alpha && orientation==1) Check(d.GetPixel(64,8).A==0,"transparent pixel preserved");
                        }
                    }
                    File.WriteAllBytes(p.Image,clear.Take(clear.Length-4).ToArray());Reject(p,"truncated file");
                    File.WriteAllBytes(p.Image,Art(28,40,alpha,false));Reject(p,"too small");
                    File.WriteAllBytes(p.Image,Art(1024,48,alpha,false));Reject(p,"extreme aspect ratio");
                }
                p.Image=png;
                File.WriteAllBytes(png,Art(40,40,false,false));Reject(p,"wrong extension");
                var good=Art(128,72,true,false);
                File.WriteAllBytes(png,Art(96,64,true,true,true));
                Check(PixelDataOnly(Payload(WallImage.DataUri(p),"png"),true),"opaque PNG stays lossless when it fits");
                File.WriteAllBytes(png,Extra(good,"acTL",new byte[]{0,0,0,2,0,0,0,0}));Reject(p,"animation");
                File.WriteAllBytes(png,Join(good,new byte[]{1,2,3}));Reject(p,"after IEND");
                byte[] corrupt=(byte[])good.Clone();
                int idat=Encoding.ASCII.GetString(corrupt).IndexOf("IDAT",StringComparison.Ordinal);
                int dataLength=(corrupt[idat-4]<<24)+(corrupt[idat-3]<<16)+(corrupt[idat-2]<<8)+corrupt[idat-1];
                corrupt[idat+4+dataLength]^=1;
                File.WriteAllBytes(png,corrupt);Reject(p,"corrupt PNG data checksum");
                File.WriteAllBytes(png,Art(4608,512,true,false));
                using (var capped=WallImage.Read(p)) Check(capped.Width==4096 && capped.Height>=455 && capped.Height<=456,"edge cap");
                byte[] large=Art(1600,1100,true,true);
                Check(large.Length>6*1024*1024,"fixture requires reduction");
                File.WriteAllBytes(png,large);
                using (var encoded=new MemoryStream(Payload(WallImage.DataUri(p),"png")))
                using (var image=new Bitmap(encoded)) {
                    Check(image.Width<1600 && image.Height<1100,"large URI shrunk");
                    Check(image.GetPixel(80,100).A<255,"translucent PNG keeps alpha");
                }
                // A very detailed opaque PNG exceeds 6 MiB as a data URI.
                // At the same resolution a high-quality JPEG easily fits.
                var opaque=Art(1920,1080,true,true,true);
                Check(opaque.Length>4718592,"opaque fixture requires a smaller encoding");
                File.WriteAllBytes(png,Oriented(opaque,true,6));
                byte[] photo=Payload(WallImage.DataUri(p),"jpeg");
                Check(PixelDataOnly(photo,false),"no metadata in opaque fallback");
                using (var encoded=new MemoryStream(photo))
                using (var image=new Bitmap(encoded)) {
                    Check(image.Width==1080&&image.Height==1920,"large opaque image keeps oriented resolution");
                    Check(image.GetPixel(540,960).R-image.GetPixel(540,961).R>190,"fine detail preserved");
                }
                File.WriteAllBytes(png,Art(1920,1080,true,true,true,true));
                Check(PixelDataOnly(Payload(WallImage.DataUri(p),"png"),true),"even one non-opaque corner preserves PNG");
                using (var file=File.Open(png,FileMode.Open,FileAccess.ReadWrite,FileShare.None))
                    Check(file.Length>0,"decoder released input handle");
            } finally {
                File.Delete(png);File.Delete(jpg);Directory.Delete(dir,false);
            }
            Console.WriteLine("PASS "+count+" wallpaper image checks");
            return count;
        }
#if WALL_IMAGE_STANDALONE
        [STAThread] internal static int Main() {
            try {Run();return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
#endif
    }
}
