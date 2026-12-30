using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using WPF = System.Windows.Media;

namespace DunGlow.Wallpaper {
    // Only a bundled, known PNG may pass through byte for byte. All local
    // images cross the application boundary as newly encoded pixels.
    internal static class WallImage {
        const string Resource = "dunglow.lucy.png";
        const string Png = "data:image/png;base64,", Jpeg = "data:image/jpeg;base64,";
        const int MaxUri = 6 * 1024 * 1024, MaxBytes = ((MaxUri - 23) / 4) * 3;
        const int MaxSide = 4096;

        static Stream BuiltIn() {
            Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Resource);
            if (s == null) throw new InvalidDataException("缺少内置的 Lucy 壁纸。");
            return s;
        }
        static InvalidDataException Bad() {
            return new InvalidDataException("图片不完整或格式不支持，请选择单帧 PNG 或 JPEG。");
        }
        static void Dimensions(int w, int h) {
            if (w < 32 || h < 32 || w > 16384 || h > 16384 || (long)w*h > 50000000 ||
                Math.Max(w,h) > 12*Math.Min(w,h))
                throw new InvalidDataException("请选择常规比例、5000 万像素以内的图片。");
        }
        static int Big(byte[] b, int i) {
            return b[i]<<24 | b[i+1]<<16 | b[i+2]<<8 | b[i+3];
        }

        // WIC sometimes returns pixels even for a damaged IDAT. Verify the
        // data on import/application, without rechecking it for the UI preview.
        static readonly uint[] CrcTable=MakeCrcTable();
        static uint[] MakeCrcTable() {
            var table=new uint[256];
            for (uint i=0; i<256; i++) {
                uint value=i;
                for (int n=0;n<8;n++) value=(value&1)==0?value>>1:(value>>1)^0xedb88320u;
                table[i]=value;
            }
            return table;
        }
        static void CheckData(Stream s,byte[] header,int length,byte[] block) {
            uint crc=0xffffffffu;
            var table=CrcTable;
            for (int i=4;i<8;i++) crc=(crc>>8)^table[(crc^header[i])&255];
            while (length>0) {
                int read=s.Read(block,0,Math.Min(length,block.Length));
                if (read==0) throw Bad();
                for (int i=0;i<read;i++) crc=(crc>>8)^table[(crc^block[i])&255];
                length-=read;
            }
            if (s.Read(block,0,4)!=4 || Big(block,0)!=unchecked((int)~crc)) throw Bad();
        }

        // WIC may expose APNG as a single still and may not expose eXIf
        // orientation on PNG. Read only the bounded orientation field.
        static int PngOrientation(Stream s,bool verify) {
            s.Position = 8;
            int orientation = 1;
            var b = new byte[8];
            var block = verify ? new byte[16384] : null;
            for (int n=0; n<32768; n++) {
                if (s.Read(b,0,8)!=8) throw Bad();
                int length = Big(b,0), type = Big(b,4);
                long next = s.Position + length + 4;
                if (length < 0 || next > s.Length) throw Bad();
                if (n == 0) {
                    if (type != 0x49484452 || length != 13 || s.Read(b,0,8)!=8) throw Bad();
                    Dimensions(Big(b,0),Big(b,4));
                } else if (type == 0x49484452 || type == 0x6163544C ||
                           type == 0x6663544C || type == 0x66644154) throw Bad();
                if (verify && type==0x49444154) { CheckData(s,b,length,block);continue; }
                if (type == 0x65584966 && length >= 10) {
                    long start = s.Position;
                    if (s.Read(b,0,8)!=8) throw Bad();
                    bool le = Big(b,0)==0x49492A00;
                    if (le || Big(b,0)==0x4D4D002A) {
                        if (le) Array.Reverse(b,4,4);
                        int dir = Big(b,4);
                        if (dir >= 8 && dir <= length-2) {
                            s.Position = start + dir;
                            int a=s.ReadByte(), c=s.ReadByte();
                            int entries=le ? a+256*c : 256*a+c;
                            byte[] item=new byte[12];
                            for (int i=0; i<entries && s.Position+12<=start+length; i++) {
                                if (s.Read(item,0,12)!=12) throw Bad();
                                if (Big(item,0)!=(le?0x12010300:0x01120003) ||
                                    Big(item,4)!=(le?0x01000000:1)) continue;
                                orientation=le ? item[8]+256*item[9] : item[9]+256*item[8];
                                break;
                            }
                        }
                    }
                }
                if (type == 0x49454E44) {
                    if (length!=0 || next!=s.Length) throw Bad();
                    return orientation;
                }
                s.Position = next;
            }
            throw Bad();
        }

        static Bitmap Decode(Stream s, bool png, bool verify) {
            int orientation=1;
            if (png) orientation=PngOrientation(s,verify);
            else {
                if (s.Length<4) throw Bad();
                s.Position=s.Length-2;
                if (s.ReadByte()!=255 || s.ReadByte()!=217) throw Bad();
            }
            s.Position=0;
            const BitmapCreateOptions options=BitmapCreateOptions.IgnoreColorProfile |
                                               BitmapCreateOptions.PreservePixelFormat;
            BitmapDecoder decoder = png ?
                (BitmapDecoder)new PngBitmapDecoder(s,options,BitmapCacheOption.OnDemand) :
                new JpegBitmapDecoder(s,options,BitmapCacheOption.OnDemand);
            if (decoder.Frames.Count!=1) throw Bad();
            var frame=decoder.Frames[0];
            int w=frame.PixelWidth, h=frame.PixelHeight;
            Dimensions(w,h);
            if (!png) {
                var meta=frame.Metadata as BitmapMetadata;
                const string tag="/app1/ifd/{ushort=274}";
                if (meta!=null && meta.ContainsQuery(tag)) orientation=Convert.ToInt32(meta.GetQuery(tag));
            }
            BitmapSource source=frame;
            if (Math.Max(w,h)>MaxSide) {
                s.Position=0;
                var reduced=new BitmapImage();
                reduced.BeginInit();
                reduced.CreateOptions=options;
                reduced.CacheOption=BitmapCacheOption.OnLoad;
                reduced.StreamSource=s;
                if (w>=h) reduced.DecodePixelWidth=MaxSide;
                else reduced.DecodePixelHeight=MaxSide;
                reduced.EndInit();
                source=reduced;
            }
            var pixels=new FormatConvertedBitmap(source,WPF.PixelFormats.Pbgra32,null,0);
            w=pixels.PixelWidth; h=pixels.PixelHeight;
            if (Math.Max(w,h)>MaxSide) throw Bad();
            var result=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            try {
                var data=result.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,result.PixelFormat);
                try {pixels.CopyPixels(System.Windows.Int32Rect.Empty,data.Scan0,h*data.Stride,data.Stride);}
                finally {result.UnlockBits(data);}
                switch (orientation) {
                    case 2: result.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                    case 3: result.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 4: result.RotateFlip(RotateFlipType.RotateNoneFlipY); break;
                    case 5: result.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                    case 6: result.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                    case 7: result.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                    case 8: result.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
                return result;
            } catch { result.Dispose(); throw; }
        }

        internal static Bitmap Read(WallProfile p,bool verify=false) {
            string path=p.Image;
            bool builtin=String.IsNullOrEmpty(path);
            try {
                using (var s=builtin ? BuiltIn() : WallProfile.OpenImage(path))
                    return Decode(s,builtin || path.EndsWith(".png",StringComparison.OrdinalIgnoreCase),verify);
            } catch (Exception e) {
                if (e is ArgumentException || e is NotSupportedException || e is ExternalException ||
                    e is InvalidOperationException || e is FormatException || e is OverflowException)
                    throw Bad();
                throw;
            }
        }

        static Bitmap Scale(Bitmap original,int w,int h) {
            var b=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
            try {
                using (var g=Graphics.FromImage(b))
                using (var settings=new ImageAttributes()) {
                    settings.SetWrapMode(WrapMode.TileFlipXY);
                    g.CompositingMode=CompositingMode.SourceCopy;
                    g.PixelOffsetMode=PixelOffsetMode.Half;
                    g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                    g.DrawImage(original,new Rectangle(0,0,w,h),0,0,original.Width,
                                original.Height,GraphicsUnit.Pixel,settings);
                }
                return b;
            } catch { b.Dispose(); throw; }
        }

        // GDI+ adds display information (e.g. pHYs) even to a fresh bitmap.
        // Retain only image chunks or JPEG coding tables and scan data. This
        // routine only receives the two known encoders' own output.
        static int WithoutMetadata(byte[] b, int length, bool png) {
            int from=png ? 8 : 2, to=from;
            while (from<length) {
                bool keep;
                int size;
                if (png) {
                    if (length-from<12) throw Bad();
                    size=Big(b,from)+12;
                    if (size<12) throw Bad();
                    keep=(b[from+4]&32)==0;
                } else {
                    if (length-from<4 || b[from]!=255) throw Bad();
                    int tag=b[from+1];
                    // A baseline JPEG has one scan, followed by EOI.
                    size=tag==218 ? length-from : 2+256*b[from+2]+b[from+3];
                    keep=tag!=254 && (tag<224 || tag>239);
                }
                if (size>length-from) throw Bad();
                if (keep) {
                    if (to!=from) Buffer.BlockCopy(b,from,b,to,size);
                    to+=size;
                }
                from+=size;
            }
            return to;
        }

        // The source is always 32-bit premultiplied BGRA. Check every alpha
        // byte, including transparent pixels at the very edge of the picture.
        static bool Opaque(Bitmap pixels) {
            int width=pixels.Width,height=pixels.Height;
            var row=new int[width];
            var data=pixels.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try {
                for (int y=0;y<height;y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,width);
                    for (int x=0;x<width;x++) if ((row[x]>>24)!=-1) return false;
                }
                return true;
            } finally { pixels.UnlockBits(data); }
        }
        static void EncodeJpeg(MemoryStream bytes, Bitmap pixels,long quality) {
            bytes.SetLength(0);
            var codec=Array.Find(ImageCodecInfo.GetImageEncoders(),e=>e.FormatID==ImageFormat.Jpeg.Guid);
            using (var options=new EncoderParameters(1)) {
                options.Param[0]=new EncoderParameter(Encoder.Quality,quality);
                pixels.Save(bytes,codec,options);
            }
        }

        internal static string DataUri(WallProfile p) {
            if (String.IsNullOrEmpty(p.Image)) {
                using (var s=BuiltIn()) using (var bytes=new MemoryStream()) {
                    if (s.Length>MaxBytes) throw Bad();
                    s.CopyTo(bytes);
                    return Png+Convert.ToBase64String(bytes.GetBuffer(),0,(int)bytes.Length);
                }
            }
            bool png=p.Image.EndsWith(".png",StringComparison.OrdinalIgnoreCase);
            using (var original=Read(p,true)) {
                int w=original.Width,h=original.Height;
                for (int pass=0; pass<4; pass++) {
                    using (var reduced=pass==0 ? null : Scale(original,w,h))
                    using (var bytes=new MemoryStream()) {
                        Bitmap pixels=reduced ?? original;
                        if (png) {
                            pixels.Save(bytes,ImageFormat.Png);
                            // Keep lossless PNG whenever it fits. For oversized
                            // opaque images try full resolution before resizing.
                            if (pass==0 && bytes.Length>MaxBytes && Opaque(pixels)) {
                                png=false;
                                EncodeJpeg(bytes,pixels,96L);
                            }
                        } else EncodeJpeg(bytes,pixels,93L);
                        // Only retry a full-size JPEG when it is near the limit.
                        if (!png && pass==0 && bytes.Length>MaxBytes && bytes.Length<=MaxBytes*1.5)
                            EncodeJpeg(bytes,pixels,90L);
                        if (bytes.Length<=MaxBytes) {
                            byte[] buffer=bytes.GetBuffer();
                            int length=WithoutMetadata(buffer,(int)bytes.Length,png);
                            return (png?Png:Jpeg)+Convert.ToBase64String(buffer,0,length);
                        }
                        double scale=Math.Min(.85,.94*Math.Sqrt(MaxBytes/(double)bytes.Length));
                        w=Math.Max(32,(int)(w*scale));h=Math.Max(32,(int)(h*scale));
                    }
                }
            }
            throw new InvalidDataException("壁纸编码后仍然过大，请换用较小的图片。");
        }
    }
}
