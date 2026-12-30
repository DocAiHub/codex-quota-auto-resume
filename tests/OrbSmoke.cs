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

    [STAThread]
    static void Main() {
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
            Console.WriteLine("PASS: arm, cancel, countdown frame, drag");
        }
    }
}
