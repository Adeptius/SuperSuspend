using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

/// <summary>Піддослідне вікно: вдає гру в різних режимах. Навантажує одне ядро, щоб заморозку було видно по CPU.</summary>
internal static class Target
{
    [STAThread]
    private static void Main(string[] args)
    {
        string mode = args[0];
        Form form = new Form { Text = "SuperSuspend target " + mode, Width = 420, Height = 260 };
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(120, 120);

        if (mode == "maximized") form.WindowState = FormWindowState.Maximized;
        if (mode == "minimized") form.WindowState = FormWindowState.Minimized;
        if (mode == "fullscreen")
        {
            form.FormBorderStyle = FormBorderStyle.None;
            form.Bounds = Screen.PrimaryScreen.Bounds;
            form.TopMost = true;
        }
        if (mode == "stubborn") // щойно згорнули — розгортається назад
        {
            form.Resize += delegate
            {
                if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            };
        }
        if (mode == "dialog")
        {
            form.Shown += delegate { new Form { Text = "dialog", Width = 200, Height = 120 }.Show(form); };
        }
        if (mode == "slow") // велика гра: розгортається не миттєво
        {
            bool wasMinimized = false;
            form.Resize += delegate
            {
                bool minimized = form.WindowState == FormWindowState.Minimized;
                if (wasMinimized && !minimized) Thread.Sleep(700);
                wasMinimized = minimized;
            };
        }
        if (mode == "hung") form.Shown += delegate { form.BeginInvoke((Action) delegate { Thread.Sleep(5000); }); };

        new Thread(delegate() { while (true) { } }) { IsBackground = true }.Start();
        Application.Run(form);
    }
}
