using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class Desktop
{
    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left,Top,Right,Bottom; }
    delegate bool EnumProc(IntPtr h, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder title,int length);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point point);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint dx,uint dy,uint buttons,UIntPtr extra);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref Point p);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint message,IntPtr wParam,IntPtr lParam);
    public static int StopCode=0x78;
    public static bool StopKey { get { return GetAsyncKeyState(StopCode)<0; } }
    public static bool Focused(IntPtr h) { return GetForegroundWindow()==h; }

    static bool IsGame(IntPtr h)
    {
        StringBuilder title=new StringBuilder(128);
        GetWindowText(h,title,title.Capacity);
        if(title.ToString()!="跳一跳" || !IsWindowVisible(h)) return false;
        int pid;
        GetWindowThreadProcessId(h,out pid);
        try
        {
            using(Process p=Process.GetProcessById(pid))
                return p.ProcessName.Equals("WeChatAppEx",StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static IntPtr FindGame()
    {
        IntPtr result=IntPtr.Zero;
        int count=0;
        EnumWindows(delegate(IntPtr h,IntPtr data) {
            if(IsGame(h)) { result=h; count++; }
            return true;
        },IntPtr.Zero);
        if(count!=1) throw new Exception(count==0 ? "请先打开微信「跳一跳」" : "请只保留一个跳一跳窗口");
        return result;
    }

    public static Rectangle Bounds(IntPtr h)
    {
        Rect r;
        Point origin=Point.Empty;
        if(IsIconic(h) || !GetClientRect(h,out r) || !ClientToScreen(h,ref origin) || r.Right<230 || r.Bottom<360)
            throw new Exception("请恢复游戏窗口");
        return new Rectangle(origin.X,origin.Y,r.Right,r.Bottom);
    }

    static bool OnGame(IntPtr h, Point pt) { return GetAncestor(WindowFromPoint(pt),2)==h; }
    public static void Check(IntPtr h,Rectangle area)
    {
        if(StopKey) throw new Exception("已用快捷键停止");
        if(h!=GetForegroundWindow() || !IsGame(h)) throw new Exception("游戏已失去焦点，已停止");
        if(Bounds(h)!=area) throw new Exception("游戏窗口已移动，请重新启动跳跃");
        for(int y=1;y<=9;y+=2)
        for(int x=1;x<=9;x+=2)
            if(!OnGame(h,new Point(area.X+x*area.Width/10,area.Y+y*area.Height/10)))
                throw new Exception("请完整露出游戏窗口");
    }

    public static Bitmap Capture(IntPtr h,Rectangle area)
    {
        Check(h,area);
        using(Bitmap b=new Bitmap(area.Width,area.Height,PixelFormat.Format32bppRgb))
        {
            using(Graphics g=Graphics.FromImage(b))
                g.CopyFromScreen(area.Location,Point.Empty,area.Size,CopyPixelOperation.SourceCopy);
            return Vision.Normalize(b);
        }
    }

    public static double Hold(IntPtr h,Rectangle area,int ms,bool local,out bool finish)
    {
        finish=false;
        Check(h,area);
        Point pt=new Point(area.X+area.Width/2,area.Y+area.Height*79/100);
        IntPtr child=IntPtr.Zero, coords=IntPtr.Zero;
        if(local)
        {
            child=WindowFromPoint(pt);
            if(GetAncestor(child,2)!=h || !ScreenToClient(child,ref pt) || GetAsyncKeyState(1)<0)
                throw new Exception("未能定位游戏区域");
            coords=new IntPtr((pt.Y<<16)|(pt.X&65535));
        }
        else
        {
            if(GetAsyncKeyState(1)<0 || !SetCursorPos(pt.X,pt.Y)) throw new Exception("鼠标正忙，已停止");
            Thread.Sleep(35);
            Check(h,area);
            if(!OnGame(h,pt) || Cursor.Position!=pt || GetAsyncKeyState(1)<0)
                throw new Exception("鼠标或窗口已移动，已停止");
        }
        Stopwatch watch=new Stopwatch();
        bool down=false;
        try
        {
            if(local)
            {
                if(!PostMessage(child,0x201,new IntPtr(1),coords)) throw new Exception("无法在游戏窗口按压");
            }
            else mouse_event(2,0,0,0,UIntPtr.Zero);
            down=true;
            watch.Start();
            while(watch.ElapsedMilliseconds<ms)
            {
                // Finish an already charged jump on a normal stop. Loss of
                // focus or user mouse movement always releases immediately.
                if(StopKey) finish=true;
                if(GetForegroundWindow()!=h || (!local && Cursor.Position!=pt))
                    throw new Exception("已中止按压并松开按键");
                if(ms-watch.ElapsedMilliseconds>16) Thread.Sleep(5);
                else Thread.SpinWait(300);
            }
        }
        finally
        {
            if(down && local) PostMessage(child,0x202,IntPtr.Zero,coords);
            else if(down) mouse_event(4,0,0,0,UIntPtr.Zero);
        }
        return watch.Elapsed.TotalMilliseconds;
    }
}

internal class JumpForm : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    bool displayRequested;
    bool hotkey;
    readonly float scale;
    readonly Button run=new Button(), step=new Button(), preview=new Button();
    readonly Label status=new Label(), info=new Label(), feedback=new Label(), hot=new Label();
    readonly Label points=new Label(), high=new Label(), total=new Label(), msText=new Label();
    readonly NumericUpDown factor=new NumericUpDown();
    readonly CheckBox tune=new CheckBox(), save=new CheckBox(), keepLit=new CheckBox();
    readonly ComboBox input=new ComboBox();
    bool WindowInput { get { return input.SelectedIndex==0; } }
    readonly PictureBox picture=new PictureBox();
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    readonly Stopwatch since=new Stopwatch();
    readonly Color ink=Color.FromArgb(26,44,56), muted=Color.FromArgb(78,100,110);
    readonly Color accent=Color.FromArgb(0,116,92);
    readonly string folder=AppDomain.CurrentDomain.BaseDirectory;
    IntPtr game;
    Rectangle area;
    Board candidate,last;
    Vision previous;
    Bitmap priorImage;
    Image alternatePreview;
    string alternateInfo;
    bool showingAim;
    Calibration calibration;
    int count, best, firstScore, lastScore;
    int tracked, close;
    double appliedGain;
    double actual;
    bool loggingFailed;
    enum Mode { Preview, Once, Repeat, Finishing }
    Mode mode;

    [STAThread] static void Main()
    {
        Desktop.SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(new JumpForm());
    }

    protected override void WndProc(ref Message msg)
    {
        if(msg.Msg==0x312 && msg.WParam.ToInt32()==1 && timer.Enabled)
            RequestStop();
        base.WndProc(ref msg);
    }

    JumpForm()
    {
        Text="跳跃助手 2.2.1";
        ImeMode=ImeMode.Disable;
        AutoScaleMode=AutoScaleMode.None;
        using(Graphics g=CreateGraphics()) scale=g.DpiX/96f;
        ClientSize=new Size(Px(396),Px(550));
        Font=new Font("Microsoft YaHei UI",10);
        BackColor=Color.White;
        ForeColor=ink;
        FormBorderStyle=FormBorderStyle.FixedSingle;
        MaximizeBox=false;
        Label title=new Label { Text="跳一跳", Font=new Font(Font.FontFamily,15,FontStyle.Bold) };
        Place(title,16,10,86,33);
        Place(new Label { Text="V2.2.1", ForeColor=accent, Font=new Font("Segoe UI",10,FontStyle.Bold) },96,17,66,22);
        hot.Text="单人模式"; hot.TextAlign=ContentAlignment.MiddleRight; hot.ForeColor=accent;
        Place(hot,166,12,211,27);
        ReadBest();
        Stat(points,"当前分数",18,80);
        Stat(high,"历史最高",107,83);
        Stat(total,"本次按压",196,80);
        Stat(msText,"预计时长 (ms)",283,103);
        high.Text=best==0 ? "—" : best.ToString();
        picture.BackColor=Color.FromArgb(235,242,243);
        picture.SizeMode=PictureBoxSizeMode.StretchImage;
        picture.Paint+=delegate(object sender, PaintEventArgs e) {
            if(picture.Image==null)
                TextRenderer.DrawText(e.Graphics,"开始单人游戏后，点「只识别」预览落点",Font,
                    picture.ClientRectangle,muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        };
        Place(picture,17,107,362,204);
        picture.Click+=delegate {
            if(timer.Enabled || alternatePreview==null) return;
            Image temp=picture.Image;
            picture.Image=alternatePreview;
            alternatePreview=temp;
            string label=info.Text;
            info.Text=alternateInfo;
            alternateInfo=label;
            showingAim=!showingAim;
            feedback.Text=showingAim ? "上跳瞄点 · 点击切回停止画面" : "点击画面回看上跳瞄点";
        };
        info.ForeColor=ink; info.Text="青圈为棋子，橙圈为目标，虚线为估计轨迹";
        Place(info,17,320,367,24);
        feedback.ForeColor=muted; feedback.Text="等待第一跳";
        Place(feedback,17,345,367,24);
        Place(new Label { Text="系数" },17,382,45,24);
        factor.DecimalPlaces=3; factor.Increment=.025m; factor.Minimum=2; factor.Maximum=7;
        factor.ImeMode=ImeMode.Disable;
        factor.Value=4.62m;
        Place(factor,63,378,85,29);
        tune.Checked=true; tune.Text="自动校准";
        input.DropDownStyle=ComboBoxStyle.DropDownList;
        input.Items.AddRange(new string[] {"窗口","鼠标"});
        input.SelectedIndex=0;
        Place(tune,170,377,99,30); Place(input,277,378,102,30);
        save.Text="保存异常截图"; save.ForeColor=muted;
        Place(save,17,413,138,26);
        keepLit.Text="连跳时亮屏"; keepLit.Checked=true;
        Place(keepLit,170,413,122,26);
        LinkLabel history=new LinkLabel { Text="查看记录", LinkColor=accent, ActiveLinkColor=ink };
        Place(history,294,416,85,24);
        history.LinkClicked+=delegate {
            if(timer.Enabled) Stop("已暂停");
            ShowHistory();
        };
        status.Text="请保持游戏窗口可见"; status.ForeColor=accent;
        Place(status,17,446,366,27);
        Style(run,"连续跳",17,132,true);
        Style(step,"单步试跳 W",158,111,false);
        Style(preview,"只识别",278,101,false);
        ActiveControl=step;
        run.Click+=delegate { if(timer.Enabled) Stop("已停止"); else Begin(Mode.Repeat); };
        step.Click+=delegate { Begin(Mode.Once); };
        preview.Click+=delegate { Begin(Mode.Preview); };
        KeyPreview=true;
        KeyDown+=delegate(object sender,KeyEventArgs e) {
            if(e.KeyCode==Keys.W && e.Modifiers==Keys.None && !timer.Enabled && !input.DroppedDown)
            {
                e.SuppressKeyPress=true;
                Begin(Mode.Once);
            }
        };
        timer.Interval=110;
        timer.Tick+=Tick;
        Shown+=delegate { try { Beside(Desktop.Bounds(Desktop.FindGame())); } catch(Exception e) { status.Text=e.Message; } };
        FormClosing+=delegate {
            if(timer.Enabled) Stop("已停止");
            if(picture.Image!=null) picture.Image.Dispose();
            if(alternatePreview!=null) alternatePreview.Dispose();
        };
    }

    int Px(int n) { return (int)Math.Round(n*scale); }
    void Place(Control ctrl,int x,int y,int w,int h)
    {
        ctrl.SetBounds(Px(x),Px(y),Px(w),Px(h));
        Controls.Add(ctrl);
    }
    void Style(Button b,string text,int x,int width,bool main)
    {
        b.Text=text; b.BackColor=main ? accent : Color.FromArgb(232,243,241);
        b.ForeColor=main ? Color.White : accent;
        b.FlatStyle=FlatStyle.Flat; b.FlatAppearance.BorderSize=0;
        b.Cursor=Cursors.Hand; b.Font=new Font(Font,FontStyle.Bold);
        Place(b,x,482,width,47);
    }
    void Stat(Label label,string text,int x,int width)
    {
        Place(new Label { Text=text,ForeColor=muted,Font=new Font(Font.FontFamily,9) },x,49,width,20);
        label.Text="—"; label.Font=new Font("Segoe UI",15,FontStyle.Bold);
        Place(label,x-1,68,width,34);
    }
    void Beside(Rectangle rect)
    {
        Rectangle screen=Screen.FromRectangle(rect).WorkingArea;
        int x=rect.Right+Px(14);
        if(x+Width>screen.Right) x=rect.Left-Width-Px(14);
        Location=new Point(Math.Max(screen.Left,x),Math.Max(screen.Top,Math.Min(rect.Top,screen.Bottom-Height)));
    }

    string HistoryFile { get { return Path.Combine(folder,"history.csv"); } }
    void ReadBest()
    {
        try
        {
            if(File.Exists(HistoryFile))
            foreach(string line in File.ReadLines(HistoryFile))
            {
                string[] v=line.Split(',');
                int n;
                if(v.Length>=3 && Int32.TryParse(v[2],out n)) best=Math.Max(n,best);
            }
        }
        catch(IOException) { loggingFailed=true; }
        catch(UnauthorizedAccessException) { loggingFailed=true; }
    }
    void ShowHistory()
    {
        try
        {
            if(!File.Exists(HistoryFile)) { status.Text="还没有完成的试跳记录"; return; }
            using(Form f=new Form())
            {
                f.Text="跳跃记录  ·  最近 100 次运行";
                f.ClientSize=new Size(Px(510),Px(370)); f.StartPosition=FormStartPosition.CenterParent;
                ListView list=new ListView { Dock=DockStyle.Fill, View=View.Details, FullRowSelect=true, Font=Font };
                string[] labels={"结束时间","开始","末次","按压","系数","方式"};
                int[] widths={165,62,62,62,75,60};
                for(int i=0;i<labels.Length;i++) list.Columns.Add(labels[i],Px(widths[i]));
                string[] rows=File.ReadAllLines(HistoryFile);
                for(int i=rows.Length-1;i>=Math.Max(1,rows.Length-100);i--)
                {
                    string[] cells=rows[i].Split(',');
                    if(cells.Length==6) list.Items.Add(new ListViewItem(cells));
                }
                f.Controls.Add(list); f.ShowDialog(this);
            }
        }
        catch(Exception e) { status.Text=e.Message; }
    }
    static string ScoreText(int n) { return n<0 ? "—" : n.ToString(); }
    void LogRun()
    {
        if(count==0) return;
        try
        {
            string row=String.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0:yyyy-MM-dd HH:mm:ss},{1},{2},{3},{4:F3},{5}\r\n",
                DateTime.Now,ScoreText(firstScore),ScoreText(lastScore),count,appliedGain,input.Text);
            if(!File.Exists(HistoryFile)) row="结束时间,初始分,末次识别分,按压次数,最终系数,输入\r\n"+row;
            File.AppendAllText(HistoryFile,row,Encoding.UTF8);
        }
        catch(IOException) { loggingFailed=true; }
        catch(UnauthorizedAccessException) { loggingFailed=true; }
    }
    void Begin(Mode requested)
    {
        if(timer.Enabled) return;
        count=tracked=close=0; mode=requested;
        try
        {
            game=Desktop.FindGame();
            area=Desktop.Bounds(game);
            Beside(area);
            foreach(int code in new int[] {0x78,0x79,0x76,0x77})
            {
                Desktop.StopCode=code;
                hotkey=RegisterHotKey(Handle,1,0x4000,(uint)code);
                if(hotkey) break;
            }
            if(!hotkey) Desktop.StopCode=0x78;
            string shortcut=(hotkey ? "" : "按住 ")+"F"+(Desktop.StopCode-0x6F);
            hot.Text=shortcut+" 停止";
            Desktop.SetForegroundWindow(game);
            if(mode==Mode.Repeat && keepLit.Checked)
            {
                // ES_CONTINUOUS | ES_DISPLAY_REQUIRED on this UI thread only.
                displayRequested=SetThreadExecutionState(0x80000002)!=0;
                if(!displayRequested) throw new Exception("亮屏请求失败，可取消勾选再试");
            }
            last=candidate=null; previous=null; firstScore=lastScore=-1;
            calibration=new Calibration((double)factor.Value);
            total.Text="0"; points.Text=msText.Text="—";
            if(alternatePreview!=null) { alternatePreview.Dispose(); alternatePreview=null; }
            picture.Cursor=Cursors.Default;
            Image old=picture.Image;
            picture.Image=null;
            if(old!=null) old.Dispose();
            step.Enabled=preview.Enabled=factor.Enabled=tune.Enabled=save.Enabled=input.Enabled=keepLit.Enabled=false;
            run.Text="停止  "+shortcut;
            status.Text=mode==Mode.Preview ? "只识别，不会按压" : "正在识别游戏画面…";
            info.Text="等待画面稳定"; feedback.Text="等待第一跳";
            since.Restart(); timer.Start();
        }
        catch(Exception e) { Stop(e.Message); }
    }
    void RequestStop()
    {
        if(last!=null)
        {
            mode=Mode.Finishing;
            status.Text="已停止按压，正在核对末次分数";
            hot.Text="正在停止";
        }
        else Stop("已用快捷键停止");
    }
    void Stop(string message)
    {
        if(displayRequested) { SetThreadExecutionState(0x80000000); displayRequested=false; }
        if(hotkey) { UnregisterHotKey(Handle,1); hotkey=false; }
        if(timer.Enabled) LogRun();
        if(priorImage!=null) { priorImage.Dispose(); priorImage=null; }
        previous=null;
        timer.Stop(); status.Text=message;
        hot.Text=loggingFailed ? "记录文件不可写" : "已停止";
        run.Text="连续跳";
        step.Enabled=preview.Enabled=factor.Enabled=tune.Enabled=save.Enabled=input.Enabled=keepLit.Enabled=true;
    }

    static Bitmap Mark(Bitmap image,Board b)
    {
        Bitmap result=(Bitmap)image.Clone();
        using(Graphics g=Graphics.FromImage(result))
        using(Pen source=new Pen(Color.FromArgb(0,161,148),3))
        using(Pen target=new Pen(Color.FromArgb(230,75,15),3))
        using(Pen arc=new Pen(Color.FromArgb(40,65,83),2))
        using(Pen outline=new Pen(Color.White,5))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            arc.DashStyle=DashStyle.Dash;
            int dx=b.Target-b.X, peak=Math.Min(96,55+b.Dx/5);
            g.DrawBezier(arc,b.X,b.Y,b.X+dx/3,b.Y-peak,b.Target-dx/3,b.AimY-peak,b.Target,b.AimY);
            g.DrawEllipse(outline,b.X-10,b.Y-10,20,20); g.DrawEllipse(source,b.X-10,b.Y-10,20,20);
            g.DrawEllipse(outline,b.Target-11,b.AimY-11,22,22); g.DrawEllipse(target,b.Target-11,b.AimY-11,22,22);
            g.FillEllipse(Brushes.OrangeRed,b.Target-2,b.AimY-2,4,4);
        }
        return result;
    }
    void Render(Bitmap image,Board b,int ms)
    {
        int top=Math.Max(0,Math.Min(b.H-210,b.Y-177));
        using(Bitmap marked=Mark(image,b))
        {
            Image old=picture.Image;
            picture.Image=marked.Clone(new Rectangle(0,top,Board.W,210),PixelFormat.Format32bppArgb);
            if(old!=null) old.Dispose();
        }
        UpdateScore(b.Score); msText.Text=ms.ToString();
        info.Text=String.Format("{0} ({1},{2}) → ({3},{4})  {5}  ×{6:F3}",
            b.Target>b.X ? "向右" : "向左",b.X,b.Y,b.Target,b.AimY,b.Dot ? "白点" : "台面",calibration.For(b));
    }

    void UpdateScore(int score)
    {
        points.Text=ScoreText(score);
        if(score<0) return;
        if(count==0) firstScore=score;
        lastScore=score;
        best=Math.Max(best,score); high.Text=best.ToString();
    }

    void ShowUnconfirmed(Bitmap image,Vision v)
    {
        int y=v.PawnY>0 ? v.PawnY : image.Height/2;
        int top=Math.Max(0,Math.Min(image.Height-210,y-155));
        Image old=picture.Image;
        picture.Image=image.Height<210 ? null :
            image.Clone(new Rectangle(0,top,Board.W,210),PixelFormat.Format32bppArgb);
        if(old!=null && last!=null)
        {
            alternatePreview=old;
            alternateInfo=info.Text+"  "+Math.Round(actual)+" ms";
            showingAim=false;
            picture.Cursor=Cursors.Hand;
        }
        else if(old!=null) old.Dispose();
        UpdateScore(v.Score);
        msText.Text="—";
        info.Text="当前画面未确认落点，已暂停";
        feedback.Text=alternatePreview==null ? "可点「只识别」重新检查" : "点击画面回看上跳瞄点";
    }

    void SaveFailure(Bitmap current,string reason)
    {
        if(!save.Checked || mode==Mode.Preview) return;
        try
        {
            string dir=Path.Combine(folder,"diagnostic");
            Directory.CreateDirectory(dir);
            string detail=reason;
            if(priorImage!=null && last!=null)
            {
                priorImage.Save(Path.Combine(dir,"before.png"),ImageFormat.Png);
                using(Bitmap m=Mark(priorImage,last)) m.Save(Path.Combine(dir,"aim.png"),ImageFormat.Png);
                detail+=String.Format("\r\n棋子 {0},{1}  目标 {2},{3}  白点 {4}  系数 {5:F3}  实际 {6:F1} ms",
                    last.X,last.Y,last.Target,last.AimY,last.Dot,appliedGain,actual);
            }
            current.Save(Path.Combine(dir,"after.png"),ImageFormat.Png);
            File.WriteAllText(Path.Combine(dir,"last.txt"),detail,Encoding.UTF8);
        }
        catch(Exception) { loggingFailed=true; }
    }
    void Tick(object sender,EventArgs evt)
    {
        try
        {
            if(Desktop.StopKey)
            {
                if(mode!=Mode.Finishing) RequestStop();
                return;
            }
            if(since.ElapsedMilliseconds>300 && !Desktop.Focused(game))
            {
                Stop("游戏已失去焦点，已停止");
                return;
            }
            // The visible score can settle later than the board, especially
            // on bonus blocks. Take a later pair of frames at the end of a run.
            bool ending=last!=null && (mode==Mode.Once || mode==Mode.Finishing);
            if(since.ElapsedMilliseconds<(last==null ? 400 : ending ? 2850 : 1450)) return;
            using(Bitmap image=Desktop.Capture(game,area))
            {
                Vision v=new Vision(image);
                Board b=v.Read();
                bool unchanged=b!=null && last!=null &&
                    (b.SameAs(last) || (b.Score>=0 && last.Score>=0 && b.Score<=last.Score));
                if(b==null || unchanged || !b.SameAs(candidate))
                {
                    candidate=b;
                    if(since.ElapsedMilliseconds>(ending ? 5100 : 3900))
                    {
                        string reason=b==null ? v.FailureAfter(last) : WindowInput && unchanged ?
                            "输入未生效，请切换鼠标模式" : "画面或分数未更新，已停止";
                        ShowUnconfirmed(image,v);
                        SaveFailure(image,reason);
                        Stop(reason);
                    }
                    return;
                }
                if(last!=null)
                {
                    int? error=Landing.Measure(previous,last,v,b);
                    if(tune.Checked) calibration.Observe(last,error,actual);
                    if(error.HasValue)
                    {
                        tracked++;
                        if(Math.Abs(error.Value)<=3) close++;
                    }
                    string note=!error.HasValue ? "未匹配到落点" :
                        Math.Abs(error.Value)<=2 ? "接近中心" :
                        (error>0 ? "偏远 " : "偏近 ")+Math.Abs(error.Value)+" px";
                    feedback.Text=String.Format("上跳 {0:F0} ms  ·  {1}  ·  水平差≤3 px  {2}/{3}",actual,note,close,tracked);
                }
                int ms=b.Duration(calibration.For(b));
                Render(image,b,ms);
                if(mode==Mode.Finishing) { Stop("已用快捷键停止"); return; }
                if(mode==Mode.Preview) { feedback.Text="只识别模式，没有发送输入"; Stop("识别完成"); return; }
                if(mode==Mode.Once && last!=null) { Stop("单步完成，已识别落地后的画面"); return; }
                if(ms<(b.Dx<55 ? 145 : 180) || ms>1300) { Stop("距离异常，已停止"); return; }
                status.Text="正在用"+input.Text+"蓄力…"; Update();
                bool finish;
                appliedGain=calibration.For(b);
                actual=Desktop.Hold(game,area,ms,WindowInput,out finish);
                count++; total.Text=count.ToString();
                if(save.Checked)
                {
                    if(priorImage!=null) priorImage.Dispose();
                    priorImage=(Bitmap)image.Clone();
                }
                last=b; previous=v; candidate=null; since.Restart();
                status.Text="等待落地和画面稳定";
                if(finish) RequestStop();
            }
        }
        catch(Exception e) { Stop(e.Message); }
    }
}
