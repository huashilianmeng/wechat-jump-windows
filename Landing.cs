using System;
using System.Collections.Generic;

// A jump pans the scene. Track edges of the destination block, not the pawn
// or the background, to recover the translation between the two screenshots.
internal static class Landing
{
    struct Edge
    {
        public int X,Y,U,V,A,B;
    }

    static int Quality(List<Edge> edges,Vision frame,Board now,int dx,int dy)
    {
        int n=0, score=0;
        foreach(Edge e in edges)
        {
            int x=e.X+dx,y=e.Y+dy;
            if(x<1 || x>=Board.W-4 || y<1 || y>=now.H-4) continue;
            if(Math.Abs(x-now.X)<16 && y<now.Y+10 && y>now.Y-70) continue;
            n++;
            int a=frame.Pixel(x,y), b=frame.Pixel(x+e.U,y+e.V);
            if(Vision.Diff(a,b)<14) continue;
            int diff=Vision.Diff(e.A,a)+Vision.Diff(e.B,b);
            score+=Math.Max(0,100-diff);
        }
        return n<32 || n*2<edges.Count ? 0 : score/n;
    }

    // Positive errors mean overshoot. A null result means no trusted match.
    public static int? Measure(Vision before,Board prev,Vision after,Board now)
    {
        if(prev.H!=now.H || prev.SameAs(now) || prev.Score<0 || now.Score<=prev.Score
            || now.Score-prev.Score>100) return null;
        List<Edge> edges=new List<Edge>();
        for(int y=prev.Top-4;y<Math.Min(prev.H-4,prev.AimY+88);y+=2)
        for(int x=Math.Max(1,prev.Target-78);x<Math.Min(Board.W-4,prev.Target+79);x+=2)
        {
            if(Math.Abs(x-prev.X)<18 && y>prev.Y-72) continue;
            int a=before.Pixel(x,y);
            for(int u=0;u<=3;u+=3)
            {
                int b=before.Pixel(x+u,y+3-u);
                if(Vision.Diff(a,b)>=26)
                    edges.Add(new Edge { X=x,Y=y,U=u,V=3-u,A=a,B=b });
            }
        }
        if(edges.Count<40) return null;
        int baseX=now.X-prev.Target,baseY=now.Y-prev.AimY;
        int best=0, ex=0, ey=0;
        // Coarse search over possible landing errors, then refine to one pixel.
        int[] peaks=new int[29];
        for(int x=-28;x<=28;x+=2)
        for(int y=-22;y<=22;y+=2)
        {
            int q=Quality(edges,after,now,baseX+x,baseY+y);
            int k=(x+28)/2;
            peaks[k]=Math.Max(peaks[k],q);
            if(q>best) { best=q; ex=x; ey=y; }
        }
        if(best<27) return null;
        int cx=ex,cy=ey;
        for(int x=cx-1;x<=cx+1;x++)
        for(int y=cy-1;y<=cy+1;y++)
        {
            int q=Quality(edges,after,now,baseX+x,baseY+y);
            if(q>best) { best=q; ex=x; ey=y; }
        }
        if(Math.Abs(ex)>=27 || Math.Abs(ey)>=21) return null;
        for(int k=0;k<peaks.Length;k++)
            if(Math.Abs(2*k-28-ex)>5 && peaks[k]>=best-5) return null;
        return -ex*Math.Sign(prev.Target-prev.X);
    }
}

internal sealed class Calibration
{
    // A few pixels of error on a short jump should not change the next
    // long jump by tens of milliseconds. Keep three independent histories.
    readonly List<double>[] samples={new List<double>(),new List<double>(),new List<double>()};
    readonly double[] gains=new double[3];
    public double Gain { get; private set; }
    readonly double initial;
    public Calibration(double start)
    {
        Gain=initial=start;
        for(int i=0;i<3;i++) gains[i]=start;
    }
    static int Band(Board b) { return b.Dx<100 ? 0 : b.Dx<155 ? 1 : 2; }
    public double For(Board b) { return gains[Band(b)]; }

    public void Observe(Board prev,int? error,double actualMs)
    {
        int band=Band(prev);
        Gain=gains[band];
        if(!error.HasValue || Math.Abs(error.Value)>15 || prev.Dx<55
            || Math.Abs(actualMs-prev.Duration(Gain))>12) return;
        double sample=actualMs/(prev.Distance+error.Value);
        List<double> history=samples[band];
        history.Add(sample);
        if(history.Count>9) history.RemoveAt(0);
        if(history.Count<3) return;
        double[] sorted=history.ToArray();
        Array.Sort(sorted);
        double median=(sorted[(sorted.Length-1)/2]+sorted[sorted.Length/2])/2;
        if(Math.Abs(median-Gain)<.035) return;
        double change=Math.Max(-.018,Math.Min(.018,(median-Gain)*.15));
        Gain=gains[band]=Math.Round(Math.Max(initial-.12,Math.Min(initial+.12,Gain+change)),3);
    }
}
