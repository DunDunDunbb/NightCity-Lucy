// NightCity Glide / live greeting. All text is data. No command or markup parser.
// The flattened outlines are prepared once and sent to Direct2D as filled figures.
using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Numerics;
using Windows.Graphics;
using Windows.UI.Composition;
using Windows.UI;
using W = System.Windows;
using M = System.Windows.Media;
using Pt = System.Windows.Point;

[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class WelcomeGeometry : IGeometrySource2D, IMarkGeometryInterop {
    [DllImport("d2d1.dll",ExactSpelling=true)]static extern int D2D1CreateFactory(int kind,ref Guid id,IntPtr options,out IntPtr value);
    [StructLayout(LayoutKind.Sequential)]struct XY{
        internal float x,y;
        internal XY(Pt p){x=(float)p.X;y=(float)p.Y;}
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Create(IntPtr p,out IntPtr item);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void Begin(IntPtr s,XY p,int filled);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void Lines(IntPtr s,IntPtr p,int count);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate void Set(IntPtr s,int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Close(IntPtr s);
    static T Get<T>(IntPtr p,int slot){
        return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*IntPtr.Size),typeof(T));
    }
    readonly List<XY[]> paths=new List<XY[]>();
    readonly bool winding,open;
    internal WelcomeGeometry(M.Geometry geometry,bool openPath=false){
        open=openPath;
        var flat=open?(M.PathGeometry)geometry:geometry.GetFlattenedPathGeometry(.052,M.ToleranceType.Absolute);
        winding=flat.FillRule==M.FillRule.Nonzero;
        var transform=flat.Transform??M.Transform.Identity;
        foreach(M.PathFigure f in flat.Figures){
            var pts=new List<XY>();
            pts.Add(new XY(transform.Transform(f.StartPoint)));
            foreach(M.PathSegment s in f.Segments){
                var line=s as M.LineSegment;
                if(line!=null)pts.Add(new XY(transform.Transform(line.Point)));
                var poly=s as M.PolyLineSegment;
                if(poly!=null)foreach(Pt p in poly.Points)pts.Add(new XY(transform.Transform(p)));
            }
            if(pts.Count>=(open?2:3))paths.Add(pts.ToArray());
        }
        if(paths.Count==0)throw new InvalidDataException("Empty glyph.");
    }
    public int GetGeometry(out IntPtr result){
        result=IntPtr.Zero;
        IntPtr f;
        Guid id=new Guid("06152247-6F50-465A-9245-118BFD3B6007");
        int hr=D2D1CreateFactory(1,ref id,IntPtr.Zero,out f);
        if(hr<0)return hr;
        try{return TryGetGeometryUsingFactory(f,out result);}finally{Marshal.Release(f);}
    }
    public int TryGetGeometryUsingFactory(IntPtr f,out IntPtr result){
        result=IntPtr.Zero;
        IntPtr path=IntPtr.Zero,sink=IntPtr.Zero;
        try{
            if(f==IntPtr.Zero)return unchecked((int)0x80004003);
            Marshal.ThrowExceptionForHR(Get<Create>(f,10)(f,out path));
            Marshal.ThrowExceptionForHR(Get<Create>(path,17)(path,out sink));
            Get<Set>(sink,3)(sink,winding?1:0);
            var start=Get<Begin>(sink,5);
            var lines=Get<Lines>(sink,6);
            var end=Get<Set>(sink,8);
            foreach(var figure in paths){
                start(sink,figure[0],open?1:0);
                var pin=GCHandle.Alloc(figure,GCHandleType.Pinned);
                try{lines(sink,IntPtr.Add(pin.AddrOfPinnedObject(),8),figure.Length-1);}finally{pin.Free();}
                end(sink,open?0:1);
            }
            Marshal.ThrowExceptionForHR(Get<Close>(sink,9)(sink));
            result=path;path=IntPtr.Zero;
            return 0;
        }catch(Exception e){return e.HResult;}
        finally{if(sink!=IntPtr.Zero)Marshal.Release(sink);if(path!=IntPtr.Zero)Marshal.Release(path);}
    }
}
