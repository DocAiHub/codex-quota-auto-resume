using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Windows.Automation;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
class Tray:Form {
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int n);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    Orb orb=new Orb();
    IntPtr main;
    string lastTitle="";
    bool refreshing,checkBusy;
    DateTime refreshAt,findAt;
    readonly object gate=new object();
    string Call(string cmd,string title){lock(gate){
        if(cmd=="check"&&Link.Window()==IntPtr.Zero)return "";
        return Run(cmd,title);
    }}
    bool Waiting(){
        var file=new FileInfo(Path.Combine(root,"watch.json"));return file.Exists&&file.Length>2;
    }
    async void RefreshPanel(IntPtr h,bool force){
        if(refreshing||busy)return;
        refreshing=true;
        try{
            if(!Waiting()){lastTitle="";orb.Panel("off|0|0|0");return;}
            var title=await Task.Run(delegate{try{return Front(h)?Title(h):lastTitle;}catch{return "";}});
            if(!force&&title==lastTitle)return;
            var result=await Task.Run(delegate{return Call("panel",title);});
            if(!busy){lastTitle=title;orb.Panel(result);}
        }catch{}finally{refreshing=false;}
    }
    async void MonitorTurns(){
        if(checkBusy||busy||!Waiting())return;
        checkBusy=true;
        try{
            string note=await Task.Run(delegate{return Call("check","");});
            if(note.Length>0)Note(note);
            RefreshPanel(GetForegroundWindow(),true);
        }catch{}finally{checkBusy=false;}
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w,int id,uint mod,uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr w,int id);
    static string root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string python=File.ReadAllText(Path.Combine(root,"python.path"),Encoding.UTF8).Trim();
    static bool Front(IntPtr h){
        if(h==IntPtr.Zero)return false;
        int id;GetWindowThreadProcessId(h,out id);
        try{using(Process p=Process.GetProcessById(id)){
            if(p.ProcessName!="ChatGPT" && p.ProcessName!="Codex")return false;
            return p.MainModule.FileName.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0;
        }}catch{return false;}
    }
    static string Title(IntPtr h){
        if(!Front(h))throw new Exception("Switch to a Codex chat.");
        var w=AutomationElement.FromHandle(h);
        var cond=new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Document);
        var doc=w.FindFirst(TreeScope.Descendants,cond);
        if(doc==null || !Convert.ToString(doc.GetCurrentPropertyValue(ValuePattern.ValueProperty)).StartsWith("app://-/index.html")) throw new Exception("No local chat found.");
        var title=doc.Current.Name;
        if(title=="ChatGPT"||title=="Codex"||String.IsNullOrWhiteSpace(title)){
            var bar=doc.FindFirst(TreeScope.Descendants,new AndCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ToolBar),
                new OrCondition(new PropertyCondition(AutomationElement.NameProperty,"聊天工具栏"),
                                new PropertyCondition(AutomationElement.NameProperty,"Chat toolbar"))));
            if(bar==null)throw new Exception("Open a chat first.");
            var btn=bar.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
            if(btn==null||btn.Current.IsOffscreen)throw new Exception("Chat not found. Try again.");
            title=btn.Current.Name;
        }
        if(String.IsNullOrWhiteSpace(title)||GetForegroundWindow()!=h)throw new Exception("Try again in the original chat.");
        return title;
    }
    static string Run(string cmd,string title){
        var info=new ProcessStartInfo(python,"-I -B watch.py "+cmd);
        info.WorkingDirectory=root;info.UseShellExecute=false;info.CreateNoWindow=true;
        info.RedirectStandardInput=true;info.RedirectStandardOutput=true;info.StandardOutputEncoding=Encoding.UTF8;
        using(var proc=Process.Start(info)){
            byte[] b=Encoding.UTF8.GetBytes(title);
            proc.StandardInput.BaseStream.Write(b,0,b.Length);proc.StandardInput.Close();
            string result=proc.StandardOutput.ReadToEnd().Trim();proc.WaitForExit();
            return proc.ExitCode==0?result:"Check failed.";
        }
    }
    NotifyIcon icon=new NotifyIcon();
    Timer timer=new Timer();
    bool registered,busy,warn,query;
    DateTime next=DateTime.MinValue;
    void Note(string s){
        if(String.IsNullOrEmpty(s))return;
        IntPtr front=GetForegroundWindow();

        string message=UiText.Notification(s);
        const string prefix="Codex: ";
        icon.Text=prefix+message.Substring(0,Math.Min(message.Length,63-prefix.Length));
        if(!Front(front))icon.ShowBalloonTip(4500,"Codex Auto Resume",message,ToolTipIcon.Info);
        try{File.AppendAllText(Path.Combine(root,"events.log"),DateTime.Now.ToString("s")+" "+s+Environment.NewLine);}catch{}
    }
    async void Request(string cmd){
        if(busy){if(cmd!="check")Note("Checking. Try again shortly.");return;}
        busy=true;
        orb.working=true;
        IntPtr h=GetForegroundWindow();
        try{
            var result=await Task.Run(delegate{
                var title=cmd=="toggle"||cmd=="inspect"?Title(h):"";
                lock(gate){
                    if(cmd=="toggle"&&(h!=GetForegroundWindow()||title!=Title(h)))throw new Exception("Chat changed. Click again.");
                    return new[]{Run(cmd,title),Run("panel",title),title};
                }
            });
            lastTitle=result[2];orb.Panel(result[1]);
            if(cmd=="toggle"||cmd=="inspect")orb.Feedback(result[0].StartsWith("已开启")?"已开启":result[0].StartsWith("已取消")?"已取消":result[0].StartsWith("已启动")?"正在续跑":"未开启",result[0]);
            Note(result[0]);
        }catch(Exception ex){Note(ex.Message);orb.Feedback("未开启",ex.Message);}
        finally{busy=false;orb.working=false;refreshAt=DateTime.MinValue;next=DateTime.UtcNow.AddSeconds(3);}
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x312 && m.WParam.ToInt32()==8){if(Front(GetForegroundWindow()))Request("toggle");return;}
        if(m.Msg==0x312 && m.WParam.ToInt32()==9){if(Front(GetForegroundWindow()))Request("inspect");return;}
        base.WndProc(ref m);
    }
    protected override void SetVisibleCore(bool v){base.SetVisibleCore(false);}
    Tray(){
        orb.Toggle=delegate{
            if(Front(GetForegroundWindow()))Request("toggle");
            else if(main!=IntPtr.Zero){
                if(IsIconic(main))ShowWindowAsync(main,9);
                SetForegroundWindow(main);
            }
        };
        var menu=new ContextMenuStrip();
        menu.Items.Add("Show pending count",null,delegate{Request("status");});
        menu.Items.Add("Cancel all pending retries",null,delegate{Request("clear");});
        menu.Items.Add("Open log folder",null,delegate{Process.Start("explorer.exe",root);});
        menu.Items.Add("Show orb",null,delegate{var a=Screen.PrimaryScreen.WorkingArea;orb.Location=new Point(a.Right-350,a.Top+a.Height/2);orb.Show();});
        icon.Icon=SystemIcons.Information;icon.Text="Codex Auto Resume · F8 to toggle";icon.ContextMenuStrip=menu;icon.Visible=true;
        icon.DoubleClick+=delegate{Request("status");};
        IntPtr hwnd=Handle;
        timer.Interval=300;
        timer.Tick+=delegate{
            var now=DateTime.UtcNow;
            if(now>=findAt){
                main=Link.Window();findAt=now.AddSeconds(1.5);
                if(main==IntPtr.Zero){Application.Exit();return;}
            }
            IntPtr h=GetForegroundWindow();
            bool front=Front(h);
            orb.focus=front;
            if(front||Waiting()){
                if(!orb.Visible){orb.Clamp();orb.Show();orb.PaintFrame();}
            }else if(orb.Visible)orb.Hide();
            if(now>=refreshAt){
                refreshAt=now.AddSeconds(1.2);
                if(front)RefreshPanel(h,false);
            }
            if(front&&!query)query=RegisterHotKey(hwnd,9,0x4004,0x77);
            if(!front&&query){UnregisterHotKey(hwnd,9);query=false;}
            if(front&&!registered){
                registered=RegisterHotKey(hwnd,8,0x4000,0x77);
                if(!registered&&!warn){Note("F8 is in use by another app.");warn=true;}
            }else if(!front&&registered){UnregisterHotKey(hwnd,8);registered=false;}
            if(!busy&&now>=next){
                next=now.AddSeconds(6);
                MonitorTurns();
            }
        };
        timer.Start();
        Application.ApplicationExit+=delegate{timer.Stop();UnregisterHotKey(hwnd,8);UnregisterHotKey(hwnd,9);orb.Dispose();icon.Dispose();};
    }
    [STAThread] static void Main(){
        SetProcessDPIAware();
        bool first;
        using(var mutex=new System.Threading.Mutex(true,@"Local\CodexQuotaResumeV1",out first)){
            if(!first)return;
            Application.EnableVisualStyles();Application.Run(new Tray());
        }
    }
}
