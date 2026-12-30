using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// Only translate at the display boundary. The worker protocol stays unchanged.
static class UiText {
    internal static string Notification(string message) {
        return String.Join(" ",Array.ConvertAll(message.Split('；'),SingleNote));
    }

    static string SingleNote(string note) {
        switch(note) {
            case "标题重复，请重命名后按 F8": return "Duplicate title. Rename the chat and press F8.";
            case "未匹配到本地对话，请等标题稳定后重试": return "No matching chat. Wait for the title and retry.";
            case "仅支持本机 Codex 主对话": return "Only local Codex chats are supported.";
            case "已启动 CLI，等待确认":
            case "CLI 已启动，等待确认。不会重复启动":
            case "已启动 CLI，正在检查续跑结果": return "CLI started. Waiting for confirmation.";
            case "已开启 · 正在监控本轮任务。F8 可取消": return "Watching this turn. Press F8 to stop.";
            case "未开启 · 按 F8 可开启本轮自动续跑": return "Off. Press F8 to start.";
            case "未开启 · 请先发送任务，执行中再按 F8": return "Start a task first, then press F8.";
            case "已取消等待。不会中止已经启动的任务": return "Canceled. Running tasks are unaffected.";
            case "未开启。仅支持执行中或刚因额度暂停的任务": return "Choose a running or quota-limited task.";
            case "未开启。CLI 或原目录不存在":
            case "CLI 或目录不存在，已停止": return "CLI or workspace missing. Retry disabled.";
            case "未开启。无法确定重置时间":
            case "无法确定重置时间，已停止": return "Reset time unknown. Retry disabled.";
            case "已开启，若本轮额度耗尽将自动续跑。再次点击取消": return "Watching for the quota limit. Click to stop.";
            case "已超过十天，已取消": return "Watch expired after 10 days.";
            case "会话设置已变更，已取消": return "Chat settings changed. Retry canceled.";
            case "仍受额度限制，请检查对话": return "Quota still exhausted. Check the chat.";
            case "原会话已有新一轮，自动等待已结束": return "New turn detected. Monitoring stopped.";
            case "未检测到新一轮，请检查 CLI 登录或会话占用": return "No new turn. Check CLI login or a locked chat.";
            case "原轮次已结束或切换，已解除等待": return "Turn ended or changed. Monitoring stopped.";
            case "CLI 启动失败，请检查原对话": return "CLI failed to start. Check the chat.";
            case "已取消全部等待，不影响已启动的任务": return "All retries canceled. Running tasks are unaffected.";
        }
        var pending=Regex.Match(note,@"^等待中 ([0-9]+) 个会话$");
        if(pending.Success)return "Pending chats: "+pending.Groups[1].Value;
        var date=Regex.Match(note,@"^(?:已开启 · 预计 |已开启，预计 |额度暂停，预计 )([0-9]{2})月([0-9]{2})日 ([0-9]{2}:[0-9]{2}) 续跑(。再次点击取消)?$");
        if(date.Success)return "Retry on "+date.Groups[1].Value+"/"+date.Groups[2].Value+
            " at "+date.Groups[3].Value+" (MM/DD)."+(date.Groups[4].Success?" Click to cancel.":"");
        if(note.StartsWith("检查失败 "))return "Check failed: "+note.Substring("检查失败 ".Length);
        return note;
    }
}

class Orb:Form {
    [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {public byte op,flags,alpha,format;}
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dc,ref Point pos,ref Size size,IntPtr src,ref Point orig,int key,ref Blend b,int flags);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    protected override bool ShowWithoutActivation {get{return true;}}
    protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08080080;return p;}}
    protected override void WndProc(ref Message m){if(m.Msg==0x21){m.Result=(IntPtr)3;return;}base.WndProc(ref m);}
    internal Action Toggle;
    internal string mode="off";
    internal bool focus,working;
    long due,other;
    int count;
    string flash="";
    DateTime effect=DateTime.MinValue;
    bool over,drag,held;
    Point start,origin;
    Timer animation=new Timer();
    string position=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"position.txt");
    static Color blue=Color.FromArgb(113,186,255),green=Color.FromArgb(78,238,178),amber=Color.FromArgb(255,188,74),rose=Color.FromArgb(255,129,147);
    static Color ink=Color.FromArgb(16,26,46);
    public Orb(){
        Text="Codex Auto Resume";ShowInTaskbar=false;TopMost=true;FormBorderStyle=FormBorderStyle.None;
        StartPosition=FormStartPosition.Manual;Cursor=Cursors.Hand;AutoScaleMode=AutoScaleMode.None;
        Rectangle screen=Screen.PrimaryScreen.WorkingArea;
        Location=new Point(screen.Right-350,screen.Top+(int)(screen.Height*.65));
        try{string[] v=File.ReadAllText(position).Split(',');Location=new Point(int.Parse(v[0]),int.Parse(v[1]));}catch{}
        Size=new Size(327,141);Clamp();
        MouseEnter+=delegate{over=true;PaintFrame();};
        MouseLeave+=delegate{over=false;};
        MouseDown+=delegate(object s,MouseEventArgs e){if(e.Button!=MouseButtons.Left)return;held=true;drag=false;start=Cursor.Position;origin=Location;Capture=true;};
        MouseMove+=delegate{if(!held)return;int x=Cursor.Position.X-start.X,y=Cursor.Position.Y-start.Y;
            if(Math.Abs(x)+Math.Abs(y)>5)drag=true;
            if(drag){Location=new Point(origin.X+x,origin.Y+y);Clamp();}};
        MouseUp+=delegate(object s,MouseEventArgs e){if(!held||e.Button!=MouseButtons.Left)return;held=false;Capture=false;
            if(drag){try{File.WriteAllText(position,Left+","+Top);}catch{}}
            else if(Toggle!=null)Toggle();};
        animation.Interval=65;
        animation.Tick+=delegate{if(Visible){PaintFrame();animation.Interval=over||working||Age()<1?34:focus?80:200;}};
        animation.Start();
    }
    protected override void Dispose(bool disposing){if(disposing)animation.Dispose();base.Dispose(disposing);}
    internal void Clamp(){
        var a=Screen.FromPoint(new Point(Left+258,Top+70)).WorkingArea;
        Location=new Point(Math.Max(a.Left,Math.Min(Left,a.Right-Width)),Math.Max(a.Top,Math.Min(Top,a.Bottom-Height)));
    }
    double Age(){return (DateTime.UtcNow-effect).TotalSeconds;}
    string detail="";
    internal void Feedback(string msg,string reason=""){
        detail=reason.Contains("先发送")||reason.Contains("仅支持执行")?"Start a task":
            reason.Contains("按 F8 可")?"Start":reason.Contains("重复")?"Duplicate title":
            reason.Contains("重置时间")?"Reset unknown":"Check chat";
        flash=msg;effect=DateTime.UtcNow;PaintFrame();
    }
    internal void Panel(string data){
        string[] p=data.Split('|');
        if(p.Length!=4)return;
        mode=p[0];long.TryParse(p[1],out due);int.TryParse(p[2],out count);long.TryParse(p[3],out other);
        PaintFrame();
    }
    static string Clock(long target){
        long s=Math.Max(0,target-DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        return String.Format("{0:00}:{1:00}:{2:00}",s/3600,(s/60)%60,s%60);
    }
    static GraphicsPath Round(float x,float y,float w,float h,float r){
        var p=new GraphicsPath();float d=r*2;
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    static void Fill(Graphics g,Color c,float x,float y,float w,float h,float r){
        using(var b=new SolidBrush(c))using(var p=Round(x,y,w,h,r))g.FillPath(b,p);
    }
    static void Write(Graphics g,string s,Color c,float y,float size,bool digits){
        using(var f=new Font(digits?"Consolas":"Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var b=new SolidBrush(c))using(var fmt=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            g.DrawString(s,f,b,new RectangleF(7,y,127,24),fmt);
    }
    internal void Labels(bool pop,out string top,out string bottom,out bool digits){
        bool armed=mode=="armed",wait=mode=="wait",active=mode!="off";
        top=wait?"Retry in":armed?"Watching":active?"Resuming":"Off";
        bottom=wait?Clock(due):armed?"Stop":active?"Please wait":"Start";
        digits=wait;
        if(!wait&&other>0){top=armed?"On · Other chat":"Other chat";bottom=Clock(other);digits=true;}
        else if(!active&&count>0){top="Other chats: "+count;bottom="Off here";}
        if(over&&focus){
            if(wait)top="Cancel";
            else{top=armed?"Watching":active?"Resuming":"Auto resume";bottom=armed?"Stop":active?"Please wait":"Start";digits=false;}
        }
        if(!focus&&!digits){top="Codex";bottom="Back to chat";}
        if(pop){
            top=flash=="已取消"?"Canceled":flash=="未开启"?"Off":flash=="正在续跑"?"Resuming":wait?"Retry in":"On";
            if(!wait){
                bottom=flash=="已取消"?"Watch stopped":flash=="未开启"?detail:flash=="正在续跑"?"Please wait":"Watching";
                digits=false;
            }
        }
        if(working){top="Checking";bottom="Please wait";digits=false;}
    }
    internal Bitmap Frame(){
        Bitmap img=new Bitmap(327,141,PixelFormat.Format32bppPArgb);
        using(Graphics g=Graphics.FromImage(img)){
            g.ScaleTransform(1.5f,1.5f);g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            double t=Environment.TickCount/1000.0,age=Age();
            bool pop=age<2.5,armed=mode=="armed",wait=mode=="wait",active=mode!="off";
            Color accent=wait?amber:active?green:blue;
            if(pop&&flash=="已取消")accent=rose;
            if(pop&&flash=="未开启")accent=amber;
            string top,bottom;
            bool digits;
            Labels(pop,out top,out bottom,out digits);
            if(over||active||count>0||pop||working){
                Fill(g,Color.FromArgb(45,0,0,0),4,21,170,61,28);
                Fill(g,Color.FromArgb(249,19,31,52),4,16,170,61,28);
                Write(g,top,accent,22,14,false);
                Write(g,bottom,Color.White,44,digits?21:14,digits);
            }
            g.TranslateTransform(172,46);
            float z=(float)(1+(over?.047:0)+(age<.65?.09*Math.Sin(12*age)*Math.Exp(-3*age):0)-(held?.08:0));
            g.ScaleTransform(z,z);
            for(int i=0;i<5;i++)using(var sh=new SolidBrush(Color.FromArgb(13,0,7,25)))g.FillEllipse(sh,-38+i,-34+i,76-2*i,76-2*i);
            using(var b=new LinearGradientBrush(new Rectangle(-36,-36,72,72),Color.FromArgb(53,74,104),ink,60))g.FillEllipse(b,-35,-35,70,70);
            using(var pen=new Pen(Color.FromArgb(155,accent),2))g.DrawEllipse(pen,-33,-33,66,66);
            using(var pen=new Pen(accent,3.7f)){
                pen.StartCap=pen.EndCap=LineCap.Round;
                float rot=(float)((t*(working?265:wait?42:armed?69:19))%360);
                g.DrawArc(pen,-33,-33,66,66,rot,active?108:48);
                g.DrawArc(pen,-33,-33,66,66,rot+180,26);
                if(age<.65){pen.Color=Color.FromArgb((int)(220*(1-age/.65)),accent);float a=(float)(31+10*age/.65);g.DrawEllipse(pen,-a,-a,a*2,a*2);}
            }
            g.TranslateTransform(0,(float)(1.65*Math.Sin(t*2.9)));
            using(var line=new Pen(accent,2.5f))g.DrawLine(line,0,-11,0,-19);
            Fill(g,accent,-3,-23,6,6,3);
            Fill(g,accent,-24,-6,48,13,6);
            Fill(g,Color.FromArgb(236,247,255),-21,-14,42,31,13);
            Fill(g,ink,-18,-10,36,22,10);
            if(age<1.3&&(flash=="已开启"||flash=="已取消")){
                using(var pen=new Pen(accent,3)){pen.StartCap=pen.EndCap=LineCap.Round;
                    if(flash=="已开启")g.DrawLines(pen,new[]{new Point(-8,0),new Point(-2,6),new Point(9,-5)});
                    else{g.DrawLine(pen,-5,-4,5,6);g.DrawLine(pen,-5,6,5,-4);}}
            }else{
                float eye=Math.Abs(t%4.7)<.16?2:over?11:9;
                foreach(int x in new[]{-7,7})Fill(g,accent,x-2.5f,1-eye/2,5,eye,Math.Min(2.4f,eye/2));
            }
        }
        return img;
    }
    internal void PaintFrame(){
        if(!Visible)return;
        using(Bitmap b=Frame()){
            IntPtr dc=CreateCompatibleDC(IntPtr.Zero),bmp=b.GetHbitmap(Color.FromArgb(0)),prior=SelectObject(dc,bmp);
            try{
                Point pos=Location,zero=Point.Empty;Size size=b.Size;
                Blend blend=new Blend{alpha=255,format=1};
                UpdateLayeredWindow(Handle,IntPtr.Zero,ref pos,ref size,dc,ref zero,0,ref blend,2);
            }finally{SelectObject(dc,prior);DeleteObject(bmp);DeleteDC(dc);}
        }
    }
}
