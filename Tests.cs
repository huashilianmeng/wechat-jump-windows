using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Offline checks. No game window, desktop capture, or simulated input.
internal static class Tests
{
    static int passed;
    static void Expect(bool ok,string what)
    {
        if(!ok) { Console.Error.WriteLine("FAIL: "+what); Environment.ExitCode=1; return; }
        passed++;
    }

    static void Score(Graphics g,int score)
    {
        int x=43;
        foreach(char ch in score.ToString())
        {
            int mask=new int[]{63,6,91,79,102,109,125,7,127,111}[ch-'0'];
            Rectangle[] bars={
                new Rectangle(x,114,23,6),new Rectangle(x+17,114,6,17),
                new Rectangle(x+17,126,6,17),new Rectangle(x,137,23,6),
                new Rectangle(x,126,6,17),new Rectangle(x,114,6,17),
                new Rectangle(x,126,23,6)};
            if(ch=='4') bars[6].Y=131;
            if(ch=='1')
            {
                g.FillRectangle(Brushes.Black,x,114,12,6);
                g.FillRectangle(Brushes.Black,x+6,114,6,29);
            }
            else if(ch=='7')
            {
                g.FillRectangle(Brushes.Black,x,114,23,6);
                g.FillRectangle(Brushes.Black,x+17,120,6,6);
                g.FillRectangle(Brushes.Black,x+11,126,6,6);
                g.FillRectangle(Brushes.Black,x+6,132,6,11);
            }
            else for(int i=0;i<7;i++) if((mask&(1<<i))!=0) g.FillRectangle(Brushes.Black,bars[i]);
            x+=27;
        }
    }

    static Vision Frame(int score,int pawnX,int pawnY,int targetX,int targetY,int dotOffset,bool broken)
    {
        using(Bitmap img=new Bitmap(372,676,PixelFormat.Format32bppArgb))
        using(Graphics g=Graphics.FromImage(img))
        using(Brush pawn=new SolidBrush(Color.FromArgb(49,46,84)))
        {
            g.Clear(Color.LightBlue);
            if(score>=0) Score(g,score);
            g.FillRectangle(Brushes.SeaGreen,targetX-54,targetY,108,56);
            g.FillEllipse(Brushes.DarkSeaGreen,targetX-54,targetY-30,108,60);
            if(broken) g.FillRectangle(Brushes.LightBlue,targetX-9,targetY-31,4,20);
            if(dotOffset!=99)
                g.FillEllipse(Brushes.White,targetX+dotOffset-7,targetY-4,14,8);
            g.FillEllipse(Brushes.White,targetX-9,targetY+30,14,8);
            g.FillEllipse(pawn,pawnX-10,pawnY-65,21,21);
            g.FillRectangle(pawn,pawnX-10,pawnY-38,21,44);
            return new Vision(img);
        }
    }

    static Vision CloseFrame(int side,int distance,bool dot,bool platform)
    {
        using(Bitmap img=new Bitmap(372,676,PixelFormat.Format32bppArgb))
        using(Graphics g=Graphics.FromImage(img))
        using(Brush pawn=new SolidBrush(Color.FromArgb(49,46,84)))
        {
            g.Clear(Color.LightBlue);
            Score(g,3160);
            int x=186-side*29, t=x+side*distance, y=378-(int)Math.Round(distance/Math.Sqrt(3));
            if(platform)
            {
                g.FillEllipse(Brushes.SeaGreen,t-20,y-11,40,23);
                if(dot) g.FillEllipse(Brushes.White,t-7,y-4,14,8);
            }
            g.FillPolygon(Brushes.Gold,new Point[]{new Point(x-48,378),new Point(x,350),
                new Point(x+48,378),new Point(x,406)});
            g.FillEllipse(pawn,x-10,313,21,21);
            g.FillRectangle(pawn,x-10,340,21,44);
            return new Vision(img);
        }
    }

    static void CheckSmallRim(int side,int width,int offset)
    {
        using(Bitmap img=new Bitmap(372,676,PixelFormat.Format32bppArgb))
        using(Graphics g=Graphics.FromImage(img))
        using(Brush pawn=new SolidBrush(Color.FromArgb(49,46,84)))
        {
            g.Clear(Color.MistyRose);
            Score(g,5693);
            int x=186-side*32, t=x+side*47, y=351+offset;
            int ry=(int)Math.Round(width/Math.Sqrt(12));
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.FillRectangle(Brushes.Gray,t-width/2,y,width,50);
            g.FillEllipse(Brushes.WhiteSmoke,t-width/2,y-ry,width,2*ry);
            g.FillEllipse(Brushes.Silver,t-width/2+4,y-ry+2,width-8,2*ry-4);
            g.FillEllipse(Brushes.WhiteSmoke,t-width/2+7,y-ry+4,width-14,2*ry-8);
            g.FillEllipse(Brushes.WhiteSmoke,x-20,367,40,23);
            g.FillEllipse(pawn,x-10,313,21,21);
            g.FillRectangle(pawn,x-10,340,21,44);
            Board b=new Vision(img).Read();
            // The narrowest ring also has a white centre the size of a marker.
            // Both paths must place the aim inside the same two-pixel tolerance.
            Expect(b!=null && (width==30 || !b.Dot) && Math.Abs(b.Target-t)<=1 && Math.Abs(b.AimY-y)<=2,
                "ring side="+side+" width="+width+" offset="+offset+" "+(b==null?"missing":b.Target+","+b.AimY+" dot="+b.Dot));
        }
    }

    static void CheckCapture(string path,int score)
    {
        // Optional local regression using the original 2880 x 1800 desktop
        // capture. Only the game client is processed, nothing is written.
        using(Bitmap desktop=new Bitmap(path))
        using(Bitmap crop=desktop.Clone(new Rectangle(1069,172,744,1350),PixelFormat.Format32bppRgb))
        using(Bitmap normalized=Vision.Normalize(crop))
        {
            Vision v=new Vision(normalized);
            Board b=v.Read();
            if(b==null) { Expect(false,score+" frame: "+v.Reason); return; }
            Console.WriteLine("score={0}, pawn=({1},{2}), aim=({3},{4}), dot={5}, dx={6}, ms={7}",
                b.Score,b.X,b.Y,b.Target,b.AimY,b.Dot,b.Dx,b.Duration(4.618));
            int x=score==3160 ? 170 : 171, y=score==3160 ? 351 : 353;
            Expect(b.Score==score && b.Dot==(score==3160) && Math.Abs(b.Target-x)<=1 &&
                Math.Abs(b.AimY-y)<=2 && b.Duration(4.618)>=192 && b.Duration(4.618)<=230,score+" near jump");
        }
    }
    public static void Main(string[] args)
    {
        if(args.Length>0) CheckCapture(args[0],3160);
        if(args.Length>1) CheckCapture(args[1],5693);
        foreach(int side in new int[]{-1,1})
        {
            foreach(int width in new int[]{30,34,36,38,40,44})
            foreach(int offset in new int[]{-2,0,2,4}) CheckSmallRim(side,width,offset);
            foreach(int distance in new int[]{36,40,44,48,52,54,56,60})
            foreach(bool dotPresent in new bool[]{false,true})
            {
                Board close=CloseFrame(side,distance,dotPresent,true).Read();
                Expect(close!=null && Math.Abs(close.Dx-distance)<=2 && close.Dot==dotPresent &&
                    Math.Sign(close.Target-close.X)==side,"short jump "+side+" "+distance+" "+dotPresent);
            }
            Vision empty=CloseFrame(side,45,false,false);
            Expect(empty.Read()==null && empty.Score==3160 && empty.PawnY>0,"ignore current tile");
            Expect(empty.FailureAfter(new Board {Score=3160}).Contains("未加分"),"unconfirmed landing");
            Expect(empty.FailureAfter(new Board {Score=3158}).Contains("平台"),"missing next target");
        }
        foreach(int score in new int[] {0,1,2,3,4,5,6,7,8,9,10,24,47,176,143,4173,98765})
        {
            Board b=Frame(score,117,412,272,323,99,false).Read();
            Expect(b!=null && b.Score==score,"score "+score);
            Expect(!b.Dot && Math.Abs(b.Target-272)<=2,"decoration rejection");
        }
        Expect(Frame(-1,117,412,272,323,99,false).Read()==null,"no score");
        Board dot=Frame(32,253,407,122,329,7,false).Read();
        Expect(dot!=null && dot.Dot && Math.Abs(dot.Target-129)<=1,"dot adjustment");
        Board broken=Frame(10,117,412,272,323,99,true).Read();
        Expect(broken!=null && Math.Abs(broken.Target-272)<=2,"texture gap");
        Vision original=Frame(0,117,412,272,323,99,false);
        Board old=original.Read();
        Expect(old.Duration(4.67)>700 && old.Duration(4.67)<760,"projection");
        Expect(Landing.Measure(original,old,original,old)==null,"stale frame");
        foreach(int error in new int[]{-11,0,9})
        {
            Vision moved=Frame(2,238+error,397,238,397,99,false);
            Board next=new Board{X=238+error,Y=397,Score=2,H=676};
            int? observed=Landing.Measure(original,old,moved,next);
            Expect(observed.HasValue && Math.Abs(observed.Value-error)<=1,"camera translation "+error);
        }
        Calibration c=new Calibration(4.67);
        c.Observe(old,8,old.Duration(c.Gain)); c.Observe(old,8,old.Duration(c.Gain));
        c.Observe(old,null,old.Duration(c.Gain)); c.Observe(old,-25,old.Duration(c.Gain));
        Expect(c.Gain==4.67,"reject outliers and wait for samples");
        c.Observe(old,8,old.Duration(c.Gain));
        Expect(c.Gain<4.67 && c.Gain>=4.635,"bounded gain adjustment");
        for(int i=0;i<20;i++) c.Observe(old,10,old.Duration(c.Gain));
        Expect(c.Gain>=4.55,"total adjustment limit");
        Board shortJump=new Board {X=135,Y=390,Target=215,AimY=344};
        Expect(c.For(shortJump)==4.67,"long jump errors must not affect short jumps");
        double prior=c.For(old);
        for(int i=0;i<4;i++) c.Observe(shortJump,-6,shortJump.Duration(c.For(shortJump)));
        Expect(c.For(shortJump)>4.67 && c.For(old)==prior,"independent short jump tuning");
        Calibration stable=new Calibration(4.62);
        foreach(int error in new int[]{1,-2,0,14,-1,0,1,-1,0})
            stable.Observe(old,error,old.Duration(stable.For(old)));
        Expect(stable.For(old)==4.62,"resist isolated error");
        Console.WriteLine(passed+" checks passed");
    }
}
