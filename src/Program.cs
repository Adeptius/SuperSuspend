using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SuperSuspend
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (new Mutex(true, "SuperSuspend.SingleInstance", out first))
            {
                if (!first) return;

                // Помилка не повинна валити програму: разом з нею лишились би замороженими сховані вікна
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    string entry = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + e.Exception + Environment.NewLine;
                    File.AppendAllText(Path.ChangeExtension(Application.ExecutablePath, ".log"), entry);
                };

                Application.EnableVisualStyles();
                Application.Run(new TrayApp(Path.ChangeExtension(Application.ExecutablePath, ".ini")));
            }
        }
    }
}
