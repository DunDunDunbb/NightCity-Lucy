// Forward a closed sequence of authored centreline samples to Direct2D.
// IGeometrySource2DInterop uses caller-owned factory references. Returned
// path geometry references belong to the Windows composition runtime.
using System;
using System.Runtime.InteropServices;
using System.Numerics;
using Windows.Graphics;
using Windows.UI;
using Windows.UI.Composition;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Collections.Generic;

[ComVisible(true),Guid("0657AF73-53FD-47CF-84FF-C8492D2A80A3"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IMarkGeometryInterop {
    [PreserveSig] int GetGeometry(out IntPtr value);
    [PreserveSig] int TryGetGeometryUsingFactory(IntPtr factory,out IntPtr value);
}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class DockGeometry : IGeometrySource2D, IMarkGeometryInterop {
    [DllImport("d2d1.dll", ExactSpelling=true)]
    static extern int D2D1CreateFactory(int kind, ref Guid id,IntPtr options,out IntPtr value);
    [StructLayout(LayoutKind.Sequential)]
    struct Point { public float x,y; }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Create(IntPtr p,out IntPtr next);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void Start(IntPtr sink,Point p,int fill);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void Lines(IntPtr sink,IntPtr p,int count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void End(IntPtr sink,int closed);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Finish(IntPtr sink);
    static T Method<T>(IntPtr p,int n){
        var address=Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),IntPtr.Size*n);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(address,typeof(T));
    }
    readonly Point[] controls;
    static Point[] ReadPoints(string name,bool outer){
        var list=new List<Point>();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using(var reader=new StreamReader(stream)){
            string json=reader.ReadToEnd();
            if(outer){
                int start=json.IndexOf("\"shell\"",StringComparison.Ordinal);
                int stop=json.IndexOf("\"chevron\"",StringComparison.Ordinal);
                if(start<0||stop<=start)throw new InvalidDataException("Path data");
                json=json.Substring(start,stop-start);
            }
            foreach(Match m in Regex.Matches(json,@"\[\s*([\d.]+)\s*,\s*([\d.]+)\s*\]"))
                list.Add(new Point{x=16*(float.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)-10f),
                                   y=16*(float.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture)-10f)});
        }
        if(list.Count!=801)throw new InvalidDataException("Shape point count");
        return list.ToArray();
    }
    static readonly Point[] source=ReadPoints("motion.json",true);
    internal static System.Windows.Point TraceSample(int i){
        var p=source[Math.Max(0,Math.Min(source.Length-1,i))];
        return new System.Windows.Point(p.x/264.0,p.y/264.0);
    }
    static readonly Point[] destination=ReadPoints("landing.json",false);
    internal DockGeometry(float p){
        controls=new Point[801];
        for(int i=0;i<controls.Length;i++) {
            controls[i].x=source[i].x+(destination[i].x-source[i].x)*p;
            controls[i].y=source[i].y+(destination[i].y-source[i].y)*p;
        }
    }
    public int GetGeometry(out IntPtr value){
        value=IntPtr.Zero;
        var iid=new Guid("06152247-6F50-465A-9245-118BFD3B6007");
        IntPtr factory;
        int hr=D2D1CreateFactory(1,ref iid,IntPtr.Zero,out factory);
        if(hr<0)return hr;
        try{return TryGetGeometryUsingFactory(factory,out value);}
        finally{Marshal.Release(factory);}
    }
    public int TryGetGeometryUsingFactory(IntPtr factory,out IntPtr value){
        value=IntPtr.Zero;
        IntPtr path=IntPtr.Zero,sink=IntPtr.Zero;
        try{
            if(factory==IntPtr.Zero)return unchecked((int)0x80004003);
            Marshal.ThrowExceptionForHR(Method<Create>(factory,10)(factory,out path));
            Marshal.ThrowExceptionForHR(Method<Create>(path,17)(path,out sink));
            Method<Start>(sink,5)(sink,controls[0],1);
            var handle=GCHandle.Alloc(controls,GCHandleType.Pinned);
            try{Method<Lines>(sink,6)(sink,IntPtr.Add(handle.AddrOfPinnedObject(),8),controls.Length-2);}
            finally{handle.Free();}
            Method<End>(sink,8)(sink,1);
            Marshal.ThrowExceptionForHR(Method<Finish>(sink,9)(sink));
            value=path;path=IntPtr.Zero;
            return 0;
        }catch(Exception e){return e.HResult;}
        finally{if(sink!=IntPtr.Zero)Marshal.Release(sink);if(path!=IntPtr.Zero)Marshal.Release(path);}
    }
}

internal sealed class VectorPen : IDisposable {
    const int Last=48;
    readonly CompositionPath[] forms=new CompositionPath[Last+1];
    int previous;
#if FIT_NATIVE
    internal float finishWidth=2.81f,finishScale=1f,inkWidth=3.16f;
#else
    // Calibrated against native Direct2D output at the 48 px landing size.
    const float finishWidth=2.596f,finishScale=1.0035f,inkWidth=3.174f;
#endif
    readonly CompositionPathGeometry outline;
    readonly CompositionLineGeometry[] marks=new CompositionLineGeometry[3];
    readonly CompositionSpriteShape[] lines=new CompositionSpriteShape[4];
    readonly CompositionColorBrush pigment;
    internal readonly ShapeVisual visual;
    static float Mix(double a,double b,double t){return (float)(a+(b-a)*t);}
    internal VectorPen(Compositor compositor,int w,int h){
        pigment=compositor.CreateColorBrush(Color.FromArgb(255,232,241,254));
        visual=compositor.CreateShapeVisual();visual.Size=new Vector2(w,h);
        forms[0]=new CompositionPath(new DockGeometry(0));
        outline=compositor.CreatePathGeometry(forms[0]);
        lines[0]=compositor.CreateSpriteShape(outline);
        for(int i=0;i<3;i++){
            marks[i]=compositor.CreateLineGeometry();
            lines[i+1]=compositor.CreateSpriteShape(marks[i]);
        }
        foreach(var node in lines) {
            node.StrokeBrush=pigment;
            node.StrokeLineJoin=CompositionStrokeLineJoin.Round;
            node.StrokeStartCap=CompositionStrokeCap.Round;
            node.StrokeEndCap=CompositionStrokeCap.Round;
            visual.Shapes.Add(node);
        }
    }
    internal void Pose(double cx,double cy,double size,double thinning,Color color){
        var origin=new Vector2((float)cx,(float)cy);
        float d=(float)size, u=d/16.5f;
        var shell=lines[0];
        int phase=(int)Math.Round(thinning*Last);
        if(phase!=previous){
            if(forms[phase]==null)forms[phase]=new CompositionPath(new DockGeometry(phase/(float)Last));
            outline.Path=forms[phase];previous=phase;
        }
        float weight=d*Mix(1.329/16.5,finishWidth/48.0,thinning);
#if !FIT_NATIVE
        // Compensate for raster coverage in physical pixels, including
        // fractional DPI. The optical adjustment is not proportional to DPI.
        weight+=(float)thinning*Math.Max(-.103f,(d/48f-1f)*.229f);
#endif
        float scale=d/(16.5f*16f)*Mix(1,finishScale,thinning);
        shell.Offset=origin;shell.Scale=new Vector2(scale,scale);shell.StrokeThickness=weight/scale;
        Vector2 A=new Vector2(Mix(-2.917*u,-10.8*d/48.0,thinning),Mix(-2.083*u,-6.31*d/48.0,thinning));
        Vector2 B=new Vector2(Mix(-1.667*u,-7.16*d/48.0,thinning),Mix(0.0,.29*d/48.0,thinning));
        Vector2 C=new Vector2(A.X,Mix(2.083*u,6.89*d/48.0,thinning));
        Vector2 D=new Vector2(Mix(.833*u,1.59*d/48.0,thinning),Mix(2.083*u,6.83*d/48.0,thinning));
        Vector2 E=new Vector2(Mix(3.333*u,10.61*d/48.0,thinning),D.Y);
        marks[0].Start=A;marks[0].End=B;
        marks[1].Start=B;marks[1].End=C;
        marks[2].Start=D;marks[2].End=E;
        for(int i=1;i<4;i++) {
            lines[i].Offset=origin;lines[i].StrokeThickness=d*Mix(1.33/16.5,inkWidth/48.0,thinning);
        }
        pigment.Color=color;
    }
    internal void Trace(double seconds){
        double cap=SceneTiming.Contour(seconds);
        outline.TrimEnd=(float)cap;
        for(int i=0;i<marks.Length;i++){
            double q=SceneTiming.Detail(seconds,i);
            marks[i].TrimEnd=(float)q;
            lines[i+1].StrokeThickness=q>.00001?lines[i+1].StrokeThickness:0;
        }
        visual.Opacity=(float)SceneTiming.Light(seconds);
    }
    public void Dispose(){
        visual.Dispose();
        foreach(var x in lines)x.Dispose();
        foreach(var x in marks)x.Dispose();
        pigment.Dispose();outline.Dispose();GC.KeepAlive(forms);
    }
}
