using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Compile with Orb.cs only. No desktop integration, worker or scheduler.
class OrbSmoke {
    [DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr window, int message, int buttons, int position);

    static void Press(Orb orb) {
        SendMessage(orb.Handle, 513, 1, (69 << 16) | 258);
        SendMessage(orb.Handle, 514, 0, (69 << 16) | 258);
        Application.DoEvents();
    }

    static void Equal(string actual, string expected) {
        if (actual != expected)
            throw new Exception("Expected " + expected + ", got " + actual);
    }

    static void CheckText(Orb orb, string top, string bottom, bool pop = false) {
        string actualTop, actualBottom;
        bool digits;
        orb.Labels(pop, out actualTop, out actualBottom, out digits);
        Equal(actualTop, top);
        if (bottom != null) Equal(actualBottom, bottom);
        else if (!digits || !System.Text.RegularExpressions.Regex.IsMatch(actualBottom, @"^[0-9]{2,3}:[0-9]{2}:[0-9]{2}$"))
            throw new Exception("Missing countdown");
        using (var image = new Bitmap(327, 141))
        using (var g = Graphics.FromImage(image)) {
            g.ScaleTransform(1.5f, 1.5f);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            foreach (string text in new[] { actualTop, actualBottom }) {
                bool clock = digits && text == actualBottom;
                using (var font = new Font(clock ? "Consolas" : "Segoe UI", clock ? 21 : 14,
                                           FontStyle.Bold, GraphicsUnit.Pixel)) {
                    // Compare visible pixels, not the font line height (includes leading).
                    // Render without clipping, centered in the same 127 x 24 logical area.
                    g.Clear(Color.Transparent);
                    using (var format = new StringFormat {
                        Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip
                    }) {
                        g.DrawString(text, font, Brushes.White, new RectangleF(7, 44, 127, 24), format);
                    }
                    bool ink = false;
                    for (int x = 0; x < image.Width; ++x) {
                        for (int y = 0; y < image.Height; ++y) {
                            if (image.GetPixel(x, y).A == 0) continue;
                            ink = true;
                            if (x < 10 || x >= 201 || y < 66 || y >= 102)
                                throw new Exception("Text outside label: " + text + " at " + x + "," + y);
                        }
                    }
                    if (!ink) throw new Exception("Empty label: " + text);
                }
            }
        }
    }

    static void CheckEnglish(Orb orb, BindingFlags flags) {
        var hover = typeof(Orb).GetField("over", flags);
        hover.SetValue(orb, true);
        CheckText(orb, "Auto resume", "Start");
        orb.Panel("armed|0|0|0");
        CheckText(orb, "Watching", "Stop");
        var due = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 864000;
        orb.Panel("wait|" + due + "|0|0");
        CheckText(orb, "Cancel", null);
        hover.SetValue(orb, false);
        CheckText(orb, "Retry in", null);
        orb.Panel("armed|0|1|" + due);
        CheckText(orb, "On · Other chat", null);
        orb.Panel("off|0|2|0");
        CheckText(orb, "Other chats: 2", "Off here");
        orb.Panel("start|0|0|0");
        CheckText(orb, "Resuming", "Please wait");
        orb.Panel("off|0|0|0");
        orb.working = true;
        CheckText(orb, "Checking", "Please wait");
        orb.working = false;
        orb.focus = false;
        CheckText(orb, "Codex", "Back to chat");
        orb.focus = true;
        orb.Feedback("已开启");
        CheckText(orb, "On", "Watching", true);
        orb.Feedback("已取消");
        CheckText(orb, "Canceled", "Watch stopped", true);
        orb.Feedback("未开启", "未开启。无法确定重置时间");
        CheckText(orb, "Off", "Reset unknown", true);
        orb.Feedback("未开启", "标题重复，请重命名后按 F8");
        CheckText(orb, "Off", "Duplicate title", true);
        orb.Feedback("未开启", "未开启。仅支持执行中或刚因额度暂停的任务");
        CheckText(orb, "Off", "Start a task", true);
        Equal(orb.mode, "off");
        Equal(UiText.Notification("等待中 2 个会话"), "Pending chats: 2");
        Equal(UiText.Notification("已开启，预计 01月09日 13:04 续跑。再次点击取消"),
              "Retry on 01/09 at 13:04 (MM/DD). Click to cancel.");
        Equal(UiText.Notification("仍受额度限制，请检查对话；无法确定重置时间，已停止"),
              "Quota still exhausted. Check the chat. Reset time unknown. Retry disabled.");
        Equal(UiText.Notification("检查失败 OSError"), "Check failed: OSError");
        Equal(UiText.Notification("Check failed."), "Check failed.");
    }

    [STAThread]
    static int Main() {
        try { Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }

    static void Run() {
        using (var orb = new Orb()) {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            // Never persist a test drag to the real position file.
            typeof(Orb).GetField("position", flags).SetValue(orb, "");
            orb.Location = new Point(-9000, -9000);
            orb.Show();
            Application.DoEvents();
            int clicks = 0;
            orb.focus = true;
            orb.working = false;
            orb.Toggle = delegate {
                clicks++;
                orb.Panel(clicks == 1 ? "armed|0|0|0" : "off|0|0|0");
            };
            Press(orb);
            if (clicks != 1 || orb.mode != "armed") throw new Exception("Arm failed");
            Press(orb);
            if (clicks != 2 || orb.mode != "off") throw new Exception("Cancel failed");
            orb.Panel("wait|" + (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 300) + "|0|0");
            using (var image = orb.Frame()) {
                if (image.Size != orb.Size || image.GetPixel(56, 70).A == 0)
                    throw new Exception("Countdown frame missing");
            }
            SendMessage(orb.Handle, 513, 1, (69 << 16) | 258);
            typeof(Orb).GetField("start", flags).SetValue(orb, new Point(Cursor.Position.X - 60, Cursor.Position.Y - 70));
            SendMessage(orb.Handle, 512, 1, (69 << 16) | 258);
            SendMessage(orb.Handle, 514, 0, (69 << 16) | 258);
            if (clicks != 2 || orb.mode != "wait") throw new Exception("Drag toggled the orb");
            orb.Panel("off|0|0|0");
            CheckEnglish(orb, flags);
            Console.WriteLine("PASS: clicks, drag, countdown, English labels, layout, notifications");
        }
    }
}
