// In-memory structural recognition of the Codex landing mark.
// Coordinates describe the OUTSIDE of the cloud, with pixel (0,0) centered at (.5,.5).
// No title strings, application API, screen capture, I/O or retained input pixels.
using System;

internal sealed class MarkLocator {
    internal sealed class Match {
        public double X,Y,Size,Confidence;
        public uint Paper,Ink;
    }

    // Shell medial radius / outside width. Derived from the even-odd paths
    // of Continuum-v3/codex.svg (stroke-paths.json), averaged across its six
    // lobes at half-degree increments, clockwise from the right axis.
    static readonly double[] Profile = {
        0.4517906,0.4528288,0.4538359,0.4548067,0.4557404,0.4566408,0.4575078,0.4583368,0.4591334,0.4598934,
        0.4606185,0.4613097,0.4619642,0.4625807,0.4631666,0.4637253,0.4642384,0.4647243,0.4651668,0.4655737,
        0.4659536,0.4662954,0.4665901,0.4668590,0.4670951,0.4672950,0.4674582,0.4675855,0.4676765,0.4677300,
        0.4677457,0.4677302,0.4676760,0.4675852,0.4674577,0.4672938,0.4670940,0.4668576,0.4665878,0.4662938,
        0.4659518,0.4655716,0.4651645,0.4647223,0.4642371,0.4637247,0.4631698,0.4625893,0.4619722,0.4613188,
        0.4606265,0.4599034,0.4591406,0.4583462,0.4575150,0.4566492,0.4557493,0.4548137,0.4538433,0.4528383,
        0.4517994,0.4507249,0.4496157,0.4484711,0.4472945,0.4460825,0.4448362,0.4435559,0.4422428,0.4408950,
        0.4395143,0.4380996,0.4366521,0.4351720,0.4336589,0.4321119,0.4305330,0.4289195,0.4272750,0.4255953,
        0.4238843,0.4221406,0.4203655,0.4185578,0.4167183,0.4148555,0.4130523,0.4114444,0.4100460,0.4088431,
        0.4081936,0.4088470,0.4100479,0.4114468,0.4130560,0.4148588,0.4167217,0.4185575,0.4203636,0.4221382,
        0.4238799,0.4255899,0.4272680,0.4289134,0.4305258,0.4321048,0.4336502,0.4351643,0.4366451,0.4380919,
        0.4395065,0.4408880,0.4422342,0.4435493,0.4448289,0.4460747,0.4472869,0.4484637,0.4496086,0.4507178,
    };

    // The stencil never holds color data. Reuse one per thread so repeated
    // probes do not allocate a fresh 1-3 MB buffer per frame.
    [ThreadStatic] static byte[] mask;
    [ThreadStatic] static int[] queue;
    static int Luma(byte[] b,int at) {
        return (b[at]+2*b[at+1]+b[at+2]+2)>>2;
    }
    static uint ColorAt(byte[] b,int at) {
        return (uint)(b[at+2]<<16 | b[at+1]<<8 | b[at]);
    }
    static double Sat(double v){return v<0?0:v>1?1:v;}
    static double Distance(double x,double y,double a,double b,double c,double d) {
        double u=c-a,v=d-b;
        x-=a;y-=b;
        double k=Sat((x*u+y*v)/(u*u+v*v));
        x-=k*u;y-=k*v;
        return Math.Sqrt(x*x+y*y);
    }
    static double Radius(double dx,double dy) {
        double a=Math.Atan2(dy,dx)*(360.0/Math.PI)+360.0;
        int i=(int)a;
        double u=a-i;
        i%=120;
        if(i<0)i+=120;
        return Profile[i]+(Profile[i==119?0:i+1]-Profile[i])*u;
    }
    struct Score {
        double dot,normA,normB;
        public void Add(double refValue,double value) {
            dot+=refValue*value;normA+=refValue*refValue;normB+=value*value;
        }
        public double Value {
            get {return normA>1 && normB>1?dot/Math.Sqrt(normA*normB):0;}
        }
    }

    static double Fit(byte[] b,int w,double cx,double cy,double size,int bg,int peak,bool thin) {
        Score ring=new Score(),chevron=new Score(),dash=new Score();
        int stride=Math.Max(1,(int)(size/64));
        int x0=(int)(cx-size*.635),x1=(int)(cx+size*.635);
        int y0=(int)(cy-size*.635),y1=(int)(cy+size*.635);
        double outer=thin?1.00545:1.0,half=thin?.03065:.04155;
        double px=size/48.0;
        double range=peak-bg;
        for(int y=y0;y<y1;y+=stride) {
            double dy=(y+.5-cy)/size;
            for(int x=x0;x<x1;x+=stride) {
                double dx=(x+.5-cx)/size;
                double r=Math.Sqrt(dx*dx+dy*dy);
                double value=Sat((Luma(b,4*(y*w+x))-bg)/range);
                if(r>.321){
                    double z=r>.526?0:Sat(.5+(half-Math.Abs(r-Radius(dx,dy)*outer))*size/1.18);
                    ring.Add(z,value);
                } else if(dx<-.025) {
                    // Native title and legacy filled SVG differ very slightly in
                    // line weight and the chevron's left bearing. Fit both.
                    double u=dx*48+24,v=Math.Abs(dy*48-(thin?.29:0));
                    double dist=thin?Distance(u,v,13.198,6.597,16.839,0):
                                     Distance(u,v,15.514,6.06,19.15,0);
                    chevron.Add(Sat(.5+((thin?1.593:1.934)-dist)*px),value);
                } else {
                    double dist=thin?Distance(dx*48,dy*48,1.594,6.827,10.611,6.843):
                                     Distance(dx*48,dy*48,2.423,6.06,9.697,6.06);
                    dash.Add(Sat(.5+((thin?1.569:1.934)-dist)*px),value);
                }
            }
        }
        double a=ring.Value,c=chevron.Value,d=dash.Value;
        if(a<.83 || c<.70 || d<.70)return 0;
        return .54*a+.25*c+.21*d;
    }

    static Match Candidate(byte[] b,int w,int h,int row,int col,int length,int stride,
                           int x0,int y0,int x1,int y1,double center,double slack,int[] hist) {
        double size=(x1-x0+1+y1-y0+1)*.5,cx=(x1+x0+1)*.5,cy=(y1+y0+1)*.5;
        if(cx<size*.72+2 || cx+size*.72+2>w || cy<size*.72+2 || cy+size*.72+2>h ||
           Math.Abs(cx-center)>slack || cy<h*.195 || cy>h*.612)return null;
        // Read luminance only through the surrounding clearance band.
        Array.Clear(hist,0,256);
        int mode=0,total=0,span=(int)Math.Ceiling(size*.6);
        for(int d=-span;d<=span;d++)
        for(int k=0;k<4;k++){
            int i=(int)cx+(k<2?d:k==2?-span:span);
            int j=(int)cy+(k>1?d:k==0?-span:span);
            int t=Luma(b,(i+w*j)*4);
            if(++hist[t]>hist[mode])mode=t;
            ++total;
        }
        int near=0;
        for(int t=Math.Max(0,mode-3);t<=Math.Min(255,mode+3);t++)near+=hist[t];
        if(near<total*.95)return null;
        // Use an actual modal paper pixel. A single dust speck or text edge
        // at the top midpoint cannot contaminate the background estimate.
        uint paper=0; int votes=0;
        for(int d=-span;d<=span;d++)
        for(int k=0;k<4;k++){
            int i=(int)cx+(k<2?d:k==2?-span:span);
            int j=(int)cy+(k>1?d:k==0?-span:span);
            int pos=(i+w*j)*4;
            if(Luma(b,pos)!=mode)continue;
            uint color=ColorAt(b,pos);
            if(votes==0)paper=color;
            votes+=(color==paper?1:-1);
        }
        Array.Clear(hist,0,256);
        int high=0,low=0;
        for(int k=0;k<length;k++){
            int at=queue[k],j=at/stride,i=at-j*stride;
            int light=Luma(b,4*((j+row)*w+i+col));
            ++hist[light];
            if(light>mode)high++; else low++;
        }
        if(Math.Min(high,low)>length*.03)return null;
        int sign=high>low?1:-1;
        int edge=mode,sum=0;
        for(int i=(sign>0?255:0);i!=mode;i-=sign){
            sum+=hist[i];
            if(sum>=Math.Max(3,length*.07)){edge=i;break;}
        }
        int contrast=Math.Abs(edge-mode);
        if(contrast<24)return null;
        int threshold=Math.Max(8,(int)(.34*contrast));
        int xmin=w,xmax=0,ymin=h,ymax=0,n=0;
        long rr=0,gg=0,bb=0;
        double centerX=0,centerY=0,weight=0;
        for(int k=0;k<length;k++){
            int at=queue[k],j=at/stride,i=at-j*stride;
            i+=col;j+=row;
            int p=4*(i+j*w);
            int z=(Luma(b,p)-mode)*sign;
            if(z>=threshold) {
                if(i<xmin)xmin=i;if(i>xmax)xmax=i;
                if(j<ymin)ymin=j;if(j>ymax)ymax=j;
            }
            if(z>0){centerX+=z*(i+.5);centerY+=z*(j+.5);weight+=z;}
            if(z>=contrast-1){
                rr+=b[p+2];gg+=b[p+1];bb+=b[p];n++;
            }
        }
        if(n==0 || weight<=0 || Math.Abs(xmax-xmin-ymax+ymin)>2)return null;
        cx=.5*(xmin+xmax+1);cy=.5*(ymin+ymax+1);
        size=.5*(xmax-xmin+ymax-ymin+2);
        if(size<17.5)return null;
        // Recover fractional positions where antialiasing covers unequal
        // portions of two edge columns. Keep exact integer alignment intact.
        double u=centerX/weight,v=centerY/weight;
        if(Math.Abs(cx-u)>.70 || Math.Abs(cy-v)>.70)return null;
        if(Math.Abs(cx-u)>.085)cx=u;
        if(Math.Abs(cy-v)>.085)cy=v;
        double best=0,fitSize=size;
        for(int m=0;m<2;m++) {
            double s=Fit(b,w,cx,cy,size,mode,edge,m==0);
            if(s>best){best=s;fitSize=size;}
            if(s>.97)break;
            for(int i=-1;i<=1;i+=2){
                double step=Math.Min(.75,size*.024)*i;
                s=Fit(b,w,cx,cy,size+step,mode,edge,m==0);
                if(s>best+.007){best=s;fitSize=size+step;}
            }
        }
        if(best<.839)return null;
        uint ink=(uint)(((int)((rr+n/2)/n)<<16)|((int)((gg+n/2)/n)<<8)|(int)((bb+n/2)/n));
        return new Match { X=cx,Y=cy,Size=fitSize,Confidence=best,Paper=paper,Ink=ink };
    }

    internal static Match Find(byte[] bgra,int w,int h,int sidebar,double composerX=double.NaN) {
        try {return Locate(bgra,w,h,sidebar,composerX);}
        finally {
            // Even the temporary binary foreground map and point indexes
            // are scrubbed before control returns to the caller.
            if(mask!=null)Array.Clear(mask,0,mask.Length);
            if(queue!=null)Array.Clear(queue,0,queue.Length);
        }
    }
    static Match Locate(byte[] bgra,int w,int h,int sidebar,double composerX) {
        if(bgra==null || w<300 || h<220 || w>32768 || h>16384 ||
           (long)w*h*4>bgra.Length)return null;
        if(sidebar<0 || sidebar>w*.6)sidebar=0;
        double center=(w+sidebar)*.5, slack=Math.Max(30,(w-sidebar)*(sidebar<=0?.114:.083));
        // A collapsed navigation tree, an open right panel, or a narrow
        // window can put the conversation well off the window centerline.
        // Use the composer as a search hint; the contour, chevron and dash
        // must still pass exactly the same pixel-level fit.
        if(composerX>sidebar+74 && composerX<w-74 && composerX>w*.17 && composerX<w*.84){
            center=composerX;
            slack=Math.Max(66,Math.Min(230,(w-sidebar)*.11));
        }
        int max=(int)Math.Min(255,Math.Min(h*.25,(w-sidebar)*.30));
        int left=Math.Max(sidebar+1,(int)(center-slack)-max/2-3);
        int right=Math.Min(w-1,(int)(center+slack)+max/2+3);
        int top=Math.Max(1,(int)(h*.195)-max/2-3);
        int bottom=Math.Min(h-1,(int)(h*.612)+max/2+3);
        int stride=right-left+2,rows=bottom-top+2;
        if(stride<40 || rows<40)return null;
        int[] hist=new int[256];
        int peak=0,count=0;
        for(int y=top;y<bottom;y+=11)for(int x=left;x<right;x+=13) {
            int z=bgra[(x+y*w)*4+1];if(++hist[z]>hist[peak])peak=z;count++;
        }
        int countNear=0;
        for(int z=Math.Max(0,peak-4);z<=Math.Min(255,peak+4);z++)countNear+=hist[z];
        if(countNear<count*.63)return null;
        if(mask==null || mask.Length<rows*stride)mask=new byte[rows*stride];
        if(queue==null || queue.Length<max*max)queue=new int[max*max];
        byte[] map=mask;
        Array.Clear(map,0,stride);
        Array.Clear(map,(rows-1)*stride,stride);
        int lo=peak-9;
        for(int j=1;j<rows-1;j++){
            int pos=j*stride,last=pos+stride-1;
            map[pos++]=map[last]=0;
            int k=4*((top+j-1)*w+left)+1;
            for(;pos<last;pos++,k+=4)map[pos]=(byte)(((uint)(bgra[k]-lo)>18U)?1:0);
        }
        int[] delta={-stride-1,-stride,-stride+1,-1,1,stride-1,stride,stride+1};
        int attempts=0;Match found=null;
        for(int j=2;j<rows-1;j+=3)
        for(int i=2;i<stride-1;i+=3){
            int p=j*stride+i;
            if(map[p]==0)continue;
            int length=1,x0=i,x1=i,y0=j,y1=j;
            queue[0]=p;map[p]=0;
            for(int n=0;n<length;n++) {
                int at=queue[n],y=at/stride,x=at-y*stride;
                if(x<x0)x0=x;if(x>x1)x1=x;if(y<y0)y0=y;if(y>y1)y1=y;
                for(int d=0;d<8;d++){
                    int near=at+delta[d];
                    if(map[near]==0)continue;
                    if(length==queue.Length)return null;
                    map[near]=0;queue[length++]=near;
                }
            }
            int sx=x1-x0+1,sy=y1-y0+1;
            if(sx<17 || sy<17 || sx>max || sy>max || Math.Abs(sx-sy)>Math.Max(2,sx*.084) ||
               length<sx*sy*.098 || length>sx*sy*.47)continue;
            if(++attempts>18)return null;
            Match answer=Candidate(bgra,w,h,top-1,left-1,length,stride,x0+left-1,y0+top-1,
                                   x1+left-1,y1+top-1,center,slack,hist);
            if(answer==null)continue;
            if(found!=null)return null;
            found=answer;
        }
        return found;
    }
}
