// Dominant neutral paint in the central work area, not the sidebar.
// Returns RGB only, independent of DPI. No sampled window contents are written.
using System;
internal static class ThemeColor {
    public static uint Read(byte[] bgra,int w,int h,int sidebarPx) {
        int x0=Math.Max(w/5,sidebarPx+Math.Max(10,w/45));
        int x1=w-w/24;
        if(x0>=x1 || h<24 || bgra==null || bgra.Length<w*h*4) return 0;
        var count=new int[32768];
        int top=0;
        for(int y=h/10;y<h-h/8;y+=6)
        for(int x=x0;x<x1;x+=7) {
            int k=4*(x+y*w);
            int b=bgra[k],g=bgra[k+1],r=bgra[k+2];
            if(bgra[k+3]<230 || Math.Max(Math.Abs(b-r),Math.Max(Math.Abs(b-g),Math.Abs(g-r)))>84)continue;
            int ix=(r>>3)*1024+(g>>3)*32+(b>>3);
            ++count[ix];
            if(count[ix]>count[top])top=ix;
        }
        if(count[top]==0)return 0;
        int[] rr=new int[8],gg=new int[8],bb=new int[8];
        for(int y=h/10;y<h-h/8;y+=6)
        for(int x=x0;x<x1;x+=7) {
            int k=4*(x+y*w),b=bgra[k],g=bgra[k+1],r=bgra[k+2];
            if(bgra[k+3]<230 || (r>>3)*1024+(g>>3)*32+(b>>3)!=top)continue;
            rr[r&7]++;gg[g&7]++;bb[b&7]++;
        }
        return (uint)((((top>>10)*8+Peak(rr))<<16)|((((top>>5)&31)*8+Peak(gg))<<8)|((top&31)*8+Peak(bb)));
    }
    static int Peak(int[] q) {int n=0;for(int i=1;i<8;i++)if(q[i]>q[n])n=i;return n;}
    public static bool Drawable(byte[] pixels,int w,int h) {
        if(w<300 || h<180 || pixels==null || pixels.Length<w*h*4)return false;
        int lo=255,hi=0,solid=0;
        for(int y=3;y<h;y+=11)for(int x=4;x<w;x+=13){
            int i=(y*w+x)*4;if(pixels[i+3]<226)continue;
            int c=pixels[i+1];
            lo=Math.Min(c,lo);hi=Math.Max(c,hi);solid++;
        }
        return solid>w*h/328 && hi-lo>38;
    }
}
