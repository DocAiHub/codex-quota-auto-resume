using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Runtime.InteropServices;
class Link {
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    internal static bool Codex(Process p){
        try{return (p.ProcessName=="ChatGPT"||p.ProcessName=="Codex") && p.MainModule.FileName.IndexOf(@"\WindowsApps\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0;}catch{return false;}
    }
    internal static IntPtr Window(){
        foreach(string name in new[]{"ChatGPT","Codex"}){
            foreach(var p in Process.GetProcessesByName(name))using(p)try{
                if(p.SessionId==session && p.MainWindowHandle!=IntPtr.Zero && IsWindowVisible(p.MainWindowHandle) && Codex(p))return p.MainWindowHandle;
            }catch{}
        }
        return IntPtr.Zero;
    }
    static int session=Process.GetCurrentProcess().SessionId;
    static void Main(){
        string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CodexQuotaResume.exe");
        for(;;){
            try{
                if(Window()!=IntPtr.Zero){
                    using(var p=Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory})){
                        p.WaitForExit();
                    }
                }
            }catch{}
            Thread.Sleep(2200);
        }
    }
}
