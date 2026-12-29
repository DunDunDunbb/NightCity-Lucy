// One 4K decoder, one shared BGRA texture, one flip-sequential composition chain.
// The decoder callback supplies the cadence. The UI thread never copies pixels,
// advances the media clock or waits for a display refresh.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Media.Playback;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.UI.Composition;

internal sealed class FramePresenter : IDisposable {
    // DXGI_SWAP_CHAIN_DESC1, D3D11_TEXTURE2D_DESC and the ICompositorInterop
    // ABI use 32-bit fields here (including BOOL and each sample descriptor).
    [StructLayout(LayoutKind.Sequential)]
    struct Desc {
      internal uint width,height,format,stereo,samples,quality,usage,count,scale,swap,alpha,flags;
    }
    [ComImport,Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Interop {
      [PreserveSig]int CreateCompositionSurfaceForHandle(IntPtr swap,out IntPtr surface);
      [PreserveSig]int CreateCompositionSurfaceForSwapChain(IntPtr swap,out IntPtr surface);
    }
    [DllImport("d3d11.dll", ExactSpelling=true)]
    static extern int D3D11CreateDevice(IntPtr adapter,int driver,IntPtr software,uint flags,IntPtr levels,uint count,uint sdk,out IntPtr device,out uint level,out IntPtr context);
    [DllImport("d3d11.dll", ExactSpelling=true)]
    static extern int CreateDirect3D11SurfaceFromDXGISurface(IntPtr texture,out IntPtr surface);
    [DllImport("dxgi.dll", ExactSpelling=true)]
    static extern int CreateDXGIFactory2(uint flags,ref Guid iid,out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int ForComposition(IntPtr self,IntPtr dev,ref Desc desc,IntPtr restriction,out IntPtr chain);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetBuffer(IntPtr self,uint index,ref Guid iid,out IntPtr buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Present(IntPtr self,uint sync,uint flags);
    static T Method<T>(IntPtr p,int index) where T : class {
        IntPtr entry=Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),index*IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(entry,typeof(T));
    }
    static void Check(int hr) { if(hr<0) Marshal.ThrowExceptionForHR(hr); }
    static void Release(ref IntPtr p) {
        if(p!=IntPtr.Zero) { Marshal.Release(p); p=IntPtr.Zero; }
    }
    [StructLayout(LayoutKind.Sequential)]struct TexDesc{
        internal uint width,height,mips,layers,format,samples,quality,usage,bind,cpu,flags;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int NewTexture(IntPtr self,ref TexDesc desc,IntPtr initial,out IntPtr texture);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void Copy(IntPtr self,IntPtr dst,IntPtr src);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Acquire(IntPtr self,ulong key,uint ms);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Unlock(IntPtr self,ulong key);
    Copy copy;
    Acquire enter;
    Unlock exit;
    IntPtr key;
    IntPtr gpu,context,chain,upload,output;
    IDirect3DSurface transfer;
    Present present;
    internal ICompositionSurface Surface {get; private set;}
    readonly object gate=new object();
    volatile bool closed;
    internal volatile bool Ready,Failed;
    MediaPlayer player;
    long last;
    internal bool Stalled {
        get {
            long at=Interlocked.Read(ref last);
            return at!=0 && Stopwatch.GetTimestamp()-at>Stopwatch.Frequency/4;
        }
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void UploadPixels(IntPtr self,IntPtr target,uint subresource,IntPtr box,IntPtr data,uint pitch,uint depth);
    internal void StartStill(Compositor c,System.Windows.Media.Imaging.BitmapSource src){
        var b=new System.Windows.Media.Imaging.FormatConvertedBitmap(src,System.Windows.Media.PixelFormats.Bgra32,null,0);
        int w=b.PixelWidth,h=b.PixelHeight;
        byte[] pixels=new byte[checked(w*h*4)];b.CopyPixels(pixels,w*4,0);
        StartCore(c,null,(uint)w,(uint)h,pixels);
    }
    internal void Start(Compositor compositor,MediaPlayer source){
        StartCore(compositor,source,3840,2160,null);
    }
    void StartCore(Compositor compositor,MediaPlayer source,uint width,uint height,byte[] pixels){
        player=source;
        IntPtr factory=IntPtr.Zero,com=IntPtr.Zero,surf=IntPtr.Zero,wrap=IntPtr.Zero;
        try{
            uint level;
            int hr=D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out gpu,out level,out context);
            if(hr<0&&pixels!=null)hr=D3D11CreateDevice(IntPtr.Zero,5,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out gpu,out level,out context);
            Check(hr);
            Guid id=new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
            Check(CreateDXGIFactory2(0,ref id,out factory));
            // IDXGIFactory2::CreateSwapChainForComposition, format BGRA8, opaque.
            var d=new Desc{width=width,height=height,format=87,samples=1,usage=0x20|0x10,count=3,swap=3,alpha=3};
            Check(Method<ForComposition>(factory,24)(factory,gpu,ref d,IntPtr.Zero,out chain));
            present=Method<Present>(chain,8);
            Check(((Interop)(object)compositor).CreateCompositionSurfaceForSwapChain(chain,out com));
            Surface=(ICompositionSurface)Marshal.GetObjectForIUnknown(com);
            var textureID=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            Check(Method<GetBuffer>(chain,9)(chain,0,ref textureID,out output));
            if(pixels!=null){
                var pin=GCHandle.Alloc(pixels,GCHandleType.Pinned);
                try{
                    Method<UploadPixels>(context,48)(context,output,0,IntPtr.Zero,pin.AddrOfPinnedObject(),width*4,0);
                    Check(present(chain,0,0));Ready=true;
                }finally{pin.Free();}
                return;
            }
            copy=Method<Copy>(context,47);
            id=new Guid("cafcb56c-6ac3-4889-bf47-9e23bbd260ec");
            // A keyed mutex lets MediaPlayer hand the decoded image to this device
            // without reading the 32 MiB image back through system memory.
            var desc=new TexDesc{width=3840,height=2160,mips=1,layers=1,format=87,samples=1,bind=0x28,flags=0x100};
            Check(Method<NewTexture>(gpu,5)(gpu,ref desc,IntPtr.Zero,out upload));
            Guid qi=new Guid("9d8e1289-d7b3-465f-8126-250e349af85d");
            Check(Marshal.QueryInterface(upload,ref qi,out key));
            enter=Method<Acquire>(key,8);exit=Method<Unlock>(key,9);
            Check(Marshal.QueryInterface(upload,ref id,out surf));
            Check(CreateDirect3D11SurfaceFromDXGISurface(surf,out wrap));
            transfer=(IDirect3DSurface)Marshal.GetObjectForIUnknown(wrap);
            player.IsVideoFrameServerEnabled=true;
            player.VideoFrameAvailable+=Arrived;
        }finally{Release(ref factory);Release(ref com);Release(ref surf);Release(ref wrap);}
    }
    void Arrived(MediaPlayer sender,object args){
        lock(gate){
            if(closed || Failed)return;
            try{
                sender.CopyFrameToVideoSurface(transfer);
                // AcquireSync may return a positive timeout or abandonment code.
                // Never submit a texture unless the decoder released ownership.
                if(enter(key,0,24)!=0){Failed=true;return;}
                try{copy(context,output,upload);}
                finally{Check(exit(key,0));}
                Check(present(chain,0,0));
                Interlocked.Exchange(ref last,Stopwatch.GetTimestamp());
                Ready=true;
            }catch(Exception){Failed=true;}
        }
    }
    public void Dispose(){
        if(closed)return;
        closed=true;
        if(player!=null)try{player.VideoFrameAvailable-=Arrived;}catch{}
        lock(gate){
            if(transfer!=null)try{transfer.Dispose();}catch{}
            transfer=null; Surface=null; player=null;
            Release(ref key); Release(ref output); Release(ref upload);
            Release(ref chain); Release(ref context); Release(ref gpu);
        }
    }
}
