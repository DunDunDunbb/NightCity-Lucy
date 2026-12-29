// Single-HWND Windows Graphics Capture stream for the in-memory transition.
// Caller verifies the Codex package/window, owns the feed on one thread, and
// must end the transition if its target stops responding or changes identity.
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;

internal sealed class WindowFeed : IDisposable {
    [ComImport, Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IItemForWindow {
        [PreserveSig] int CreateForWindow(IntPtr hwnd, ref Guid iid, out IntPtr obj);
    }
    [ComImport, Guid("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDxgiAccess {
        [PreserveSig] int GetInterface(ref Guid iid, out IntPtr obj);
    }
    [DllImport("d3d11.dll", ExactSpelling=true)]
    static extern int D3D11CreateDevice(IntPtr adapter,int driverType,IntPtr software,
        uint flags,IntPtr levels,uint count,uint sdk,out IntPtr device,out uint level,out IntPtr context);
    [DllImport("d3d11.dll", ExactSpelling=true)]
    static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr device);

    [StructLayout(LayoutKind.Sequential)] struct TextureDesc {
        public uint width,height,mips,layers,format,samples,quality,usage,bind,cpu,misc;
    }
    [StructLayout(LayoutKind.Sequential)] struct MappedResource {
        public IntPtr data;
        public uint pitch,depthPitch;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int NewTexture(IntPtr self,ref TextureDesc desc,IntPtr initial,out IntPtr texture);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int MapRead(IntPtr self,IntPtr texture,uint sub,uint mode,uint flags,out MappedResource data);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void UnmapRead(IntPtr self,IntPtr texture,uint sub);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void Copy(IntPtr self,IntPtr dst,IntPtr src);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void Submit(IntPtr self);

    static T Method<T>(IntPtr p,int index) where T : class {
        IntPtr entry=Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),index*IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(entry,typeof(T));
    }
    static void Check(int hr) { if(hr<0) Marshal.ThrowExceptionForHR(hr); }
    static void Release(ref IntPtr p) {
        if(p!=IntPtr.Zero) { Marshal.Release(p); p=IntPtr.Zero; }
    }
    static GraphicsCaptureItem ForWindow(IntPtr hwnd) {
        var f=(IItemForWindow)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
        Guid itemId=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
        IntPtr item;
        Check(f.CreateForWindow(hwnd,ref itemId,out item));
        try { return (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(item); }
        finally { Release(ref item); }
    }
    static IDirect3DDevice WinDevice(IntPtr device) {
        Guid iid=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        IntPtr dxgi=IntPtr.Zero,wrapped=IntPtr.Zero;
        try {
            Check(Marshal.QueryInterface(device,ref iid,out dxgi));
            Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out wrapped));
            return (IDirect3DDevice)Marshal.GetObjectForIUnknown(wrapped);
        } finally { Release(ref wrapped); Release(ref dxgi); }
    }
    const DirectXPixelFormat Format=DirectXPixelFormat.B8G8R8A8UIntNormalized;
    const uint DoNotWait=0x100000u;
    const int Busy=unchecked((int)0x887A000A);
    GraphicsCaptureItem item;
    Direct3D11CaptureFramePool pool;
    GraphicsCaptureSession session;
    IDirect3DDevice wrapped;
    IntPtr gpu,context;
    NewTexture create;
    MapRead map;
    UnmapRead unmap;
    Copy copy;
    Submit flush;
    readonly IntPtr[] staging=new IntPtr[2];
    readonly long[] pending=new long[2];
    int w,h;
    byte[] data;
    long last;
    bool disposed;

    readonly bool highRate;
    public WindowFeed(IntPtr hwnd, bool highRate=false) {
        this.highRate=highRate;
        if(hwnd==IntPtr.Zero) throw new ArgumentException("Expected an existing window handle.");
        if(!GraphicsCaptureSession.IsSupported()) throw new NotSupportedException("Single window capture unavailable.");
        try {
            item=ForWindow(hwnd);
            uint level;
            // D3D_DRIVER_TYPE_HARDWARE, D3D11_CREATE_DEVICE_BGRA_SUPPORT.
            Check(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,0x20,IntPtr.Zero,0,7,out gpu,out level,out context));
            wrapped=WinDevice(gpu);
            create=Method<NewTexture>(gpu,5);
            map=Method<MapRead>(context,14);
            unmap=Method<UnmapRead>(context,15);
            copy=Method<Copy>(context,47);
            flush=Method<Submit>(context,111);
            Configure(item.Size);
            session=pool.CreateCaptureSession(item);
            session.IsCursorCaptureEnabled=false;
            if(highRate)try{session.MinUpdateInterval=TimeSpan.FromMilliseconds(3);}catch{}
            session.StartCapture();
            lastRequest=ClockTicks();
        } catch { Dispose(); throw; }
    }
    void Configure(SizeInt32 size) {
        if(size.Width<1 || size.Height<1 || size.Width>16384 || size.Height>16384)
            throw new InvalidOperationException("Window is not drawable.");
        if(pool==null) pool=Direct3D11CaptureFramePool.CreateFreeThreaded(wrapped,Format,2,size);
        else pool.Recreate(wrapped,Format,2,size);
        w=size.Width;h=size.Height;
        TextureDesc desc=new TextureDesc { width=(uint)w,height=(uint)h,mips=1,layers=1,
            format=87,samples=1,usage=3,cpu=0x20000 };
        for(int i=0;i<staging.Length;i++) {
            Release(ref staging[i]);
            pending[i]=0;
            Check(create(gpu,ref desc,IntPtr.Zero,out staging[i]));
        }
        data=new byte[checked(w*h*4)];
    }
    // Windows can stop presenting when an Electron surface has no dirty regions.
    // In this case ask the compositor for a fresh sample of the *same* window.
    // The previous delivery remains active until its successor has started.
    long lastRequest;
    static long ClockTicks(){
        return (long)(System.Diagnostics.Stopwatch.GetTimestamp()*
              (10000000.0/System.Diagnostics.Stopwatch.Frequency));
    }
    void RefreshIfIdle(){
        if(disposed)return;
        long now=ClockTicks();
        // The first presentation may never arrive on an already idle surface.
        // A replacement session must not invalidate a pending texture.
        if(pending[0]!=0||pending[1]!=0||now-last<1710000 ||
           now-lastRequest<(last<=0?3600000:1980000))return;
        lastRequest=now;
        Direct3D11CaptureFramePool p=null;
        GraphicsCaptureSession s=null;
        try {
            p=Direct3D11CaptureFramePool.CreateFreeThreaded(wrapped,Format,2,item.Size);
            s=p.CreateCaptureSession(item);
            s.IsCursorCaptureEnabled=false;
            if(highRate)try{s.MinUpdateInterval=TimeSpan.FromMilliseconds(3);}catch{}
            s.StartCapture();
            var oldSession=session;
            var oldPool=pool;
            session=s;pool=p;s=null;p=null;
            Close(oldSession);Close(oldPool);
        } finally { Close(s);Close(p); }
    }
    void Schedule() {
        int slot=pending[0]==0?0:(pending[1]==0?1:-1);
        if(slot<0)return;
        var frame=pool.TryGetNextFrame();
        if(frame==null)return;
        SizeInt32 size;
        try {
            var newer=pool.TryGetNextFrame();
            if(newer!=null){frame.Dispose();frame=newer;}
            size=frame.ContentSize;
            if(size.Width<1 || size.Height<1)return;
            if(size.Width==w && size.Height==h) {
                long ticks=frame.SystemRelativeTime.Ticks;
                if(ticks<=last || ticks<=Math.Max(pending[0],pending[1]))return;
                var surface=frame.Surface;
                var desc=surface.Description;
                if(desc.Width!=w || desc.Height!=h || desc.Format!=Format)return;
                Guid id=new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
                IntPtr tex;
                Check(((IDxgiAccess)(object)surface).GetInterface(ref id,out tex));
                try {
                    copy(context,staging[slot],tex);
                    flush(context);
                    pending[slot]=ticks;
                } finally { Release(ref tex); }
                return;
            }
        } finally {frame.Dispose();}
        Configure(size);
    }
    // Never wait on the GPU. The returned array is tightly packed BGRA,
    // valid until the next successful read. The timestamp is QPC in 100ns.
    public bool TryGet(out byte[] bgra,out int width,out int height,out long timestamp) {
        bgra=null;width=height=0;timestamp=0;
        if(disposed) return false;
        RefreshIfIdle();
        Schedule();
        int newest=pending[0]>=pending[1]?0:1;
        for(int k=0;k<2;k++) {
            int slot=k==0?newest:1-newest;
            if(pending[slot]<=last) {pending[slot]=0;continue;}
            MappedResource mapped;
            int hr=map(context,staging[slot],0,1,DoNotWait,out mapped);
            if(hr==Busy)continue;
            Check(hr);
            try {
                int stride=checked(w*4);
                if(mapped.pitch<stride)throw new InvalidOperationException("Window stride too small.");
                if(mapped.pitch==stride) Marshal.Copy(mapped.data,data,0,data.Length);
                else for(int i=0;i<h;i++)
                    Marshal.Copy(IntPtr.Add(mapped.data,i*(int)mapped.pitch),data,i*stride,stride);
            } finally {unmap(context,staging[slot],0);}
            last=pending[slot];pending[slot]=0;
            if(pending[1-slot]<=last)pending[1-slot]=0;
            timestamp=last;bgra=data;width=w;height=h;
            return true;
        }
        return false;
    }
    static void Close(IDisposable p) {
        if(p!=null)try {p.Dispose();} catch(COMException) {}
    }
    public void Dispose() {
        if(disposed)return;
        disposed=true;
        Close(session);session=null;
        Close(pool);pool=null;
        for(int i=0;i<staging.Length;i++)Release(ref staging[i]);
        Close(wrapped);wrapped=null;
        Release(ref context);
        Release(ref gpu);
        data=null;item=null;
    }
}
