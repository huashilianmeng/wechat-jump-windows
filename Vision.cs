using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// All measurements are in a 372-pixel-wide image, regardless of desktop DPI.
internal sealed class Board
{
    public const int W = 372;
    public int X, Y, Target, Top, H, AimY, Score=-1;
    public bool Dot;
    public int Dx { get { return Math.Abs(Target - X); } }
    public int Surface { get { return Y - (int)Math.Round(Dx / Math.Sqrt(3)); } }
    // Convert the projected distance back to the horizontal units of v1's gain.
    public double Distance
    {
        get
        {
            double d=Math.Sqrt(.75*(Dx*Dx+(Y-AimY)*(Y-AimY)));
            return Math.Max(Dx-7,Math.Min(Dx+7,d));
        }
    }
    public int Duration(double gain) { return (int)Math.Round(Distance*gain); }
    public bool SameAs(Board b)
    {
        return b != null && H == b.H && Math.Abs(X-b.X)<=2 && Math.Abs(Y-b.Y)<=2
            && Math.Abs(Target-b.Target)<=3 && Math.Abs(Top-b.Top)<=3
            && Score==b.Score && Dot==b.Dot && Math.Abs(AimY-b.AimY)<=3;
    }
}

internal sealed class Vision
{
    const int W = Board.W;
    readonly int[] pixels;
    readonly int h;
    readonly bool[] purple;
    public string Reason = "未找到棋子";
    public int Score { get; private set; }
    public int PawnY { get; private set; }
    public string FailureAfter(Board last)
    {
        if(last!=null && Score>=0 && last.Score==Score && PawnY>0)
            return "本跳未加分，请检查是否已结束";
        return Reason;
    }

    public static Bitmap Normalize(Bitmap src)
    {
        Bitmap dst = new Bitmap(W, (int)Math.Round((double)src.Height * W / src.Width),
                                PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(src, new Rectangle(0,0,W,dst.Height));
        }
        return dst;
    }

    public Vision(Bitmap image)
    {
        h = image.Height;
        pixels = new int[W*h];
        BitmapData data = image.LockBits(new Rectangle(0,0,W,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try { Marshal.Copy(data.Scan0,pixels,0,pixels.Length); }
        finally { image.UnlockBits(data); }
        purple = new bool[pixels.Length];
        for (int i=0;i<pixels.Length;i++)
        {
            int c=pixels[i], r=c>>16&255, g=c>>8&255, b=c&255;
            purple[i]=r>=21 && r<=123 && g>=18 && g<=119 && b>=45 && b<=170
                && b-r>=8 && b-g>=13 && r-g>=-12 && r-g<=32;
        }
    }

    internal static int Diff(int a,int b)
    {
        return Math.Max(Math.Abs((a&255)-(b&255)),
            Math.Max(Math.Abs((a>>8&255)-(b>>8&255)),Math.Abs((a>>16&255)-(b>>16&255))));
    }

    internal int Pixel(int x,int y) { return pixels[y*W+x]; }

    // Fit both the circular head and the tapered body. Negative samples outside
    // the head reject purple platforms and the lower part of the pawn.
    bool FindPawn(Board p)
    {
        int best=0;
        for(int y=h*32/100;y<h*68/100;y++)
        for(int x=23;x<W-23;x++)
        {
            int i=y*W+x;
            if(!purple[i+36*W] || !purple[i+50*W] || (!purple[i-6] && !purple[i+6])) continue;
            int score=0;
            for(int dy=-12;dy<=12;dy+=2)
            for(int dx=-12;dx<=12;dx+=2)
            {
                int d=dx*dx+dy*dy;
                if (purple[i+dy*W+dx]) score+= d<=100 ? 2 : -2;
            }
            for(int dy=21;dy<=54;dy+=3)
            for(int dx=-6;dx<=6;dx+=3)
                if(purple[i+dy*W+dx]) score++;
            if(score>best) { best=score; p.X=x; p.Y=y+55; }
        }
        if(best>=156) return true;
        Reason="未找到棋子（轮廓 "+best+"）";
        return false;
    }

    bool Ink(int x,int y)
    {
        int c=pixels[y*W+x],r=c>>16&255,g=c>>8&255,b=c&255;
        return Math.Max(r,Math.Max(g,b))<126 && Math.Abs(r-b)<25 && Math.Abs(r-g)<22;
    }

    // The score uses rectangular, seven-segment digits. Read the ink bounds
    // separately for each glyph because '1' is narrower than the other digits.
    int Digit(int left,int right,int top,int bottom)
    {
        int w=right-left+1, height=bottom-top+1;
        if(height<23 || height>35 || w<5 || w>28) return -1;
        if(w<16) return 1;
        int mask=0;
        int[] u={5,9,9,5,1,1,5},v={1,3,7,9,7,3,5};
        for(int i=0;i<7;i++)
        {
            int x=left+(w-1)*u[i]/10, y=top+(height-1)*v[i]/10, hits=0;
            for(int dy=-1;dy<=1;dy++)
            for(int dx=-1;dx<=1;dx++) if(Ink(x+dx,y+dy)) hits++;
            if(hits>=5) mask|=1<<i;
        }
        // In the game's font 4 has a low crossbar and 7 has a stepped,
        // left-shifted stem. Neither always matches a seven-segment mask.
        if((mask & 47)==38) return 4;
        if((mask & 55)==3 && Ink(left+w/3,top+height*4/5)) return 7;
        return Array.IndexOf(new int[]{63,6,91,79,102,109,125,7,127,111},mask);
    }

    bool ReadScore(Board p)
    {
        int start=-1, top=h, bottom=0, value=0, digits=0;
        bool found=false, valid=true;
        for(int x=28;x<=188;x++)
        {
            int count=0;
            for(int y=h/10;y<h*27/100;y++)
                if(Ink(x,y)) { count++; top=Math.Min(top,y); bottom=Math.Max(bottom,y); }
            if(count>0) { if(start<0) start=x; continue; }
            if(start<0) continue;
            if(digits==0 && start>=32 && start<=62 && bottom-top>=21 && bottom-top<=35) found=true;
            int d=Digit(start,x-1,top,bottom);
            if(d<0) valid=false;
            value=value*10+d; digits++;
            start=-1; top=h; bottom=0;
        }
        if(found && valid && digits<=5 && start<0) p.Score=value;
        return found;
    }

    // Sample both margins and the middle. The gradient is almost constant
    // across each row above the two blocks.
    int Background(int y)
    {
        int a=pixels[y*W+8], b=pixels[y*W+W-9], c=pixels[y*W+W/2];
        if(Diff(a,b)<=6 || Diff(a,c)<=6) return a;
        if(Diff(b,c)<=6) return b;
        return pixels[(y-15)*W+W/2];
    }

    // Combine the top band column by column. Tiny texture gaps are bridged
    // locally, without joining neighbouring blocks or the pawn.
    int RefineTop(int x,int y,int left,int right)
    {
        int lo=Math.Max(left,x-76),hi=Math.Min(right,x+76);
        bool[] cols=new bool[W];
        for(int row=y;row<y+16;row++)
        {
            int bg=Background(row);
            for(int i=lo;i<=hi;i++) if(Diff(pixels[row*W+i],bg)>10) cols[i]=true;
        }
        int a=x,b=x;
        for(int i=x-1;i>=lo && a-i<=5;i--) if(cols[i]) a=i;
        for(int i=x+1;i<=hi && i-b<=5;i++) if(cols[i]) b=i;
        int mid=(a+b+1)/2;
        if(a==lo || b==hi || Math.Abs(mid-x)>18) return x;
        return mid;
    }

    static bool White(int c)
    {
        int r=c>>16&255,g=c>>8&255,b=c&255;
        int min=Math.Min(r,Math.Min(g,b));
        return min>210 && Math.Max(r,Math.Max(g,b))-min<30;
    }

    void Aim(Board p)
    {
        double perspective=h*.522-.435*Math.Abs(p.Target-W*.5);
        double correction=Math.Max(-15,Math.Min(15,perspective-p.Surface));
        p.AimY=p.Surface+(int)Math.Round(correction*.72);
        int x0=p.Target-25,x1=p.Target+25,y0=p.AimY-17,y1=p.AimY+17;
        if(x0<1 || x1>=W-1 || y0<1 || y1>=h-1) return;
        bool[] seen=new bool[(x1-x0+1)*(y1-y0+1)];
        int[] queue=new int[seen.Length];
        int best=Int32.MaxValue, tx=p.Target, ty=p.AimY;
        int stride=x1-x0+1;
        int[] offsets={-1,1,-stride,stride};
        for(int j=0;j<seen.Length;j++)
        {
            if(seen[j] || !White(pixels[(y0+j/stride)*W+x0+j%stride])) continue;
            int a=x1,b=x0,c=y1,d=y0,n=1;
            queue[0]=j; seen[j]=true;
            for(int k=0;k<n;k++)
            {
                int id=queue[k], x=x0+id%stride, y=y0+id/stride;
                a=Math.Min(a,x); b=Math.Max(b,x); c=Math.Min(c,y); d=Math.Max(d,y);
                foreach(int delta in offsets)
                {
                    int t=id+delta;
                    if(t<0 || t>=seen.Length || seen[t] || Math.Abs(t%stride-id%stride)>1) continue;
                    if(!White(pixels[(y0+t/stride)*W+x0+t%stride])) continue;
                    queue[n++]=t; seen[t]=true;
                }
            }
            int w=b-a+1, height=d-c+1, cx=(a+b+1)/2, cy=(c+d+1)/2;
            if(a==x0 || b==x1 || c==y0 || d==y1 || w<7 || w>18 || height<4 || height>12
                || w<height*1.18 || w>height*2.5 || n<w*height*.57 || n>w*height*.96
                || cy-p.Top<9 || Math.Abs(cy-p.AimY)>12 || Math.Abs(cx-p.Target)>15) continue;
            // A genuine centre mark lies on a contrasting surface.
            int around=0;
            foreach(int i in new int[]{cy*W+a-2,cy*W+b+2,(c-2)*W+cx,(d+2)*W+cx})
                if(Diff(pixels[i],pixels[cy*W+cx])>32) around++;
            int cost=Math.Abs(cx-p.Target)*2+Math.Abs(cy-p.AimY);
            if(around>=3 && cost<best) { best=cost; tx=cx; ty=cy; }
        }
        p.Dot=best<Int32.MaxValue; p.Target=tx; p.AimY=ty;
    }

    // A circular top projects to an ellipse with vertical radius width/sqrt(12).
    // Check its upper arc before trusting that radius. Straight diamond edges,
    // clipped rims and the stem below the top must not determine the centre.
    static int RimRadius(int[] widths,int span)
    {
        if(span<19 || span>55 || widths[8]<span-2) return 0;
        double radius=span/Math.Sqrt(12);
        int hits=0;
        for(int k=1;k<=8;k++)
        {
            double t=Math.Max(0,1-(k+.5)/radius);
            double expected=span*Math.Sqrt(1-t*t);
            if(Math.Abs(widths[k]-expected)<=Math.Max(3,span*.12)) hits++;
        }
        return hits>=6 ? (int)Math.Round(radius) : 0;
    }

    // Close platforms may be inside the normal 30 px pawn exclusion band.
    // Look for a separate, widening crown. Don't follow a sloping edge of the
    // platform under the pawn as it gets farther from the pawn on each row.
    bool NearPlatform(Board p,int side)
    {
        int left=side>0 ? p.X+16 : Math.Max(5,p.X-118);
        int right=side>0 ? Math.Min(W-6,p.X+118) : p.X-16;
        for(int y=p.Y-76;y<=p.Y-23;y++)
        {
            int bg=Background(y), start=left;
            for(int x=left;x<=right+1;x++)
            {
                if(x<=right && Diff(pixels[y*W+x],bg)>10) continue;
                int a=start, b=x-1;
                start=x+1;
                if(b-a<4 || b-a>27 || a<=left || b>=right) continue;
                int center=(a+b+1)/2, dx=Math.Abs(center-p.X);
                if(dx<33 || dx>61 || Diff(pixels[(y-2)*W+center],Background(y-2))>10) continue;
                int[] mids=new int[7], widths=new int[9];
                bool clipped=false;
                int rows=0, span=0;
                for(int k=0;k<9;k++)
                {
                    int i=(y+k)*W, baseColor=Background(y+k), l=center,r=center;
                    if(Diff(pixels[i+center],baseColor)<=9) continue;
                    while(l>left && Diff(pixels[i+l-1],baseColor)>9) l--;
                    while(r<right && Diff(pixels[i+r+1],baseColor)>9) r++;
                    if(k<3 && (l==left || r==right)) break;
                    if(r-l<4 || r-l>75 || Math.Abs((l+r+1)/2-center)>5) break;
                    clipped|=l==left || r==right;
                    widths[k]=r-l+1;
                    if(rows<mids.Length) mids[rows]=(l+r+1)/2;
                    rows++; span=Math.Max(span,r-l+1);
                }
                if(rows<7 || span<17 || span<b-a+6) continue;
                Array.Sort(mids);
                p.Target=mids[3]; p.Top=y;
                if(p.Surface-y<4 || p.Surface-y>43) continue;
                Aim(p);
                if(!p.Dot)
                {
                    int radius=clipped ? 0 : RimRadius(widths,span);
                    if(radius>0 && Math.Abs(y+radius-p.Surface)<=9)
                        p.AimY=y+radius;
                    else
                        p.AimY=p.Surface+Math.Max(-3,Math.Min(3,p.AimY-p.Surface));
                }
                if(p.Dx>=33 && p.Dx<=64 && p.AimY-y>=6 && p.AimY-y<=45 &&
                    Math.Abs(p.Target-center)<=8 && p.Y-p.AimY>=11) return true;
            }
        }
        return false;
    }

    public Board Read()
    {
        Score=-1; PawnY=0;
        Board p=new Board { H=h };
        if(h<480 || h>900) { Reason="请把游戏恢复为竖屏窗口"; return null; }
        if(!ReadScore(p)) { Reason="未看到分数，请先开始单人游戏"; return null; }
        Score=p.Score;
        if(!FindPawn(p)) return null;
        PawnY=p.Y;
        Reason="未找到下一块平台";
        int side=p.X<W/2 ? 1 : -1;
        int left=side>0 ? p.X+30 : 5, right=side>0 ? W-6 : p.X-30;
        int low=Math.Max(h*27/100,p.Y-205);
        for(int y=low;y<p.Y-33;y++)
        {
            int bg=Background(y), start=left;
            for(int x=left;x<=right+1;x++)
            {
                if(x<=right && Diff(pixels[y*W+x],bg)>10) continue;
                if(x-start>=5)
                {
                    int center=(start+x-1)/2;
                    if(Math.Abs(center-p.X)>=53 && center>19 && center<W-20)
                    {
                        List<int> centers=new List<int>();
                        for(int k=0;k<=10;k++)
                        {
                            int row=(y+k)*W, baseColor=Background(y+k), l=center,r=center;
                            if(Diff(pixels[row+center],baseColor)<=9) continue;
                            while(l>left && Diff(pixels[row+l-1],baseColor)>9) l--;
                            while(r<right && Diff(pixels[row+r+1],baseColor)>9) r++;
                            if(r-l>=4 && r-l<158) centers.Add((l+r+1)/2);
                        }
                        if(centers.Count>=6)
                        {
                            centers.Sort();
                            p.Target=RefineTop(centers[centers.Count/2],y,left,right);
                            p.Top=y;
                            if(p.Surface-p.Top>=-15 && p.Surface-p.Top<=79 && p.Dx>=55 && p.Dx<=266)
                            {
                                Aim(p);
                                if(p.Dx>=55 && p.Dx<=266) return p;
                            }
                        }
                    }
                }
                start=x+1;
            }
        }
        return NearPlatform(p,side) ? p : null;
    }
}
