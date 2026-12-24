using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace SuperSuspend
{
    /// <summary>
    /// Перевіряє заморозку на справжніх вікнах піддослідного процесу (Target.cs). На кілька секунд забирає фокус.
    /// </summary>
    internal static class FreezerTest
    {
        private static string folder = AppDomain.CurrentDomain.BaseDirectory;
        private static string settingsFile = Path.Combine(folder, "test.ini");
        private static List<string> failures = new List<string>();
        private static string current;
        private static string[] modes; // порожньо — усі; інакше лише названі режими

        [STAThread]
        private static int Main(string[] only)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            modes = only;
            Stopwatch watch = Stopwatch.StartNew();
            Run("normal", FreezeAndThaw);
            Run("maximized", FreezeAndThaw);
            Run("fullscreen", FreezeAndThaw);
            Run("dialog", FreezeAndThaw);
            Run("stubborn", FreezeAndThaw);
            Run("hung", FreezeAndThaw);
            Run("slow", FreezeAndThaw);
            Run("minimized", FreezeAndThaw);
            Run("normal", KilledWhileFrozen);
            Run("normal", SurvivesOurCrash);
            Run("maximized", SurvivesOurCrash);
            if (modes.Length == 0)
            {
                Several();
                Protected();
            }
            if (modes.Length == 0 || modes.Contains("tray")) Tray();

            Console.WriteLine((failures.Count == 0 ? "OK" : "FAILED: " + failures.Count) + ", " + watch.Elapsed.TotalSeconds.ToString("0") + " с");
            return failures.Count;
        }

        private static void FreezeAndThaw(Process target)
        {
            Freezer freezer = NewFreezer();
            List<IntPtr> before = ProcessWindows.VisibleWindows(target.Id);
            IntPtr main = before.First(ProcessWindows.IsMainWindow);
            string placement = Placement(before);
            if (current != "minimized" && current != "hung") Native.BringToFront(main);

            Stopwatch watch = Stopwatch.StartNew();
            freezer.Freeze(target.Id);
            Console.WriteLine("  заморозка " + watch.ElapsedMilliseconds + " мс");
            Check(freezer.Frozen.Count == 1, "у списку");
            Check(ProcessWindows.VisibleWindows(target.Id).Count == 0, "вікон не видно");
            if (current != "stubborn" && current != "hung") Check(Native.IsIconic(main), "вікно згорнуте");
            Check(CpuPerSecond(target) < 5, "процесор не їсть");
            Check(ProcessWindows.OwnerPid(Native.GetForegroundWindow()) != target.Id, "фокус пішов до іншого вікна");
            Check(ProcessWindows.Candidates().All(c => c.Pid != target.Id), "немає серед тих, що можна заморозити");

            watch.Restart();
            freezer.Thaw(freezer.Frozen.Last(), true);
            Console.WriteLine("  розморозка " + watch.ElapsedMilliseconds + " мс");
            Wait(() => ProcessWindows.VisibleWindows(target.Id).Count == before.Count, 7000);
            Wait(() => !Native.IsIconic(main), 1000);
            Check(freezer.Frozen.Count == 0, "списку більше немає");
            Check(CpuPerSecond(target) > 200, "знову працює");
            List<IntPtr> after = ProcessWindows.VisibleWindows(target.Id);
            Check(after.OrderBy(w => (long) w).SequenceEqual(before.OrderBy(w => (long) w)), "ті самі вікна на місці");
            Check(!Native.IsIconic(main), "вікно розгорнуте");
            if (current != "minimized") Check(Placement(after) == placement, "розмір і місце ті самі: " + placement + " → " + Placement(after));
            if (current != "hung") // фокус не дати вікну, яке й після розморозки ще кілька секунд не відповідає
            {
                Check(ProcessWindows.OwnerPid(Native.GetForegroundWindow()) == target.Id, "фокус повернувся");
            }
        }

        private static void KilledWhileFrozen(Process target)
        {
            Freezer freezer = NewFreezer();
            bool changed = false;
            freezer.Freeze(target.Id);
            freezer.Changed += delegate { changed = true; };
            target.Kill();
            Wait(() => changed, 3000);
            Check(changed && freezer.Frozen.Count == 0, "завершений процес зник зі списку");
            Check(!File.ReadAllText(settingsFile).Contains("frozen="), "і з файлу");
        }

        private static void SurvivesOurCrash(Process target)
        {
            NewFreezer().Freeze(target.Id); // цей екземпляр кидаємо, ніби програму вбили
            Freezer next = new Freezer(new Settings(settingsFile), SynchronizationContext.Current);
            Check(next.Frozen.Count == 1 && next.Frozen[0].Title == target.MainWindowTitleSaved(), "список відновлено після збою");
            next.Thaw(next.Frozen.Last(), true);
            Check(ProcessWindows.VisibleWindows(target.Id).Count == 1, "вікно повернулось");
            Check(CpuPerSecond(target) > 200, "процес працює");
        }

        private static void Several()
        {
            current = "several";
            Console.WriteLine(current);
            Process first = Start("normal");
            Process second = Start("maximized");
            try
            {
                Freezer freezer = NewFreezer();
                freezer.Freeze(first.Id);
                freezer.Freeze(second.Id);
                freezer.Freeze(second.Id);
                Check(freezer.Frozen.Count == 2, "заморожено два, повтор не рахується");
                freezer.Thaw(freezer.Frozen.Last(), true);
                Check(freezer.Frozen.Count == 1 && freezer.Frozen[0].Pid == first.Id, "першим розморожується останній");
                freezer.ThawAll();
                Check(freezer.Frozen.Count == 0 && CpuPerSecond(first) > 200, "розморожено всі");
            }
            finally
            {
                first.Kill();
                second.Kill();
            }
        }

        private static void Protected()
        {
            current = "protected";
            Console.WriteLine(current);
            Check(ProcessWindows.IsUntouchable(777777, "Explorer"), "Провідник не чіпаємо");
            Check(ProcessWindows.IsUntouchable(Process.GetCurrentProcess().Id, "будь-що"), "себе не чіпаємо");
            Check(ProcessWindows.Candidates().All(c => !ProcessWindows.IsUntouchable(c.Pid, c.Name)), "у списку їх немає");
        }

        /// <summary>Увесь шлях: справжнє натискання Ctrl+F1 на піддослідному вікні, меню, F1.</summary>
        private static void Tray()
        {
            current = "tray";
            Console.WriteLine(current);
            File.Delete(settingsFile);
            Process target = Start("normal");
            TrayApp app = new TrayApp(settingsFile);
            Freezer freezer = Field<Freezer>(app, "freezer");
            HotKeys hotKeys = Field<HotKeys>(app, "hotKeys");
            NotifyIcon tray = Field<NotifyIcon>(app, "tray");
            ContextMenuStrip menu = Field<ContextMenuStrip>(app, "menu");
            try
            {
                Console.WriteLine("  Ctrl+F1 зайнята: " + hotKeys.FreezeBusy + ", F1 зайнята: " + hotKeys.ThawBusy);
                Native.BringToFront(ProcessWindows.VisibleWindows(target.Id).First());
                Thread.Sleep(200);
                if (ProcessWindows.OwnerPid(Native.GetForegroundWindow()) != target.Id) // не заморозити чуже
                {
                    Check(false, "піддослідне вікно не активне, Ctrl+F1 не натискаю");
                    return;
                }
                keybd_event(0x11, 0, 0, IntPtr.Zero);
                keybd_event(0x70, 0, 0, IntPtr.Zero);
                keybd_event(0x70, 0, 2, IntPtr.Zero);
                keybd_event(0x11, 0, 2, IntPtr.Zero);
                Wait(() => freezer.Frozen.Count > 0, 3000);
                Check(freezer.Frozen.Count == 1 && freezer.Frozen[0].Pid == target.Id, "Ctrl+F1 заморозив активне вікно");
                Check(tray.Text.EndsWith(": 1"), "лічильник у треї: " + tray.Text);

                menu.Show(new System.Drawing.Point(300, 100));
                Application.DoEvents();
                using (System.Drawing.Bitmap picture = new System.Drawing.Bitmap(menu.Width, menu.Height))
                {
                    menu.DrawToBitmap(picture, menu.ClientRectangle);
                    picture.Save(Path.Combine(folder, "menu.png"));
                }
                Check(menu.Items.Count > 5 && menu.Items[1].Text.StartsWith("SuperSuspend target"), "заморожений — угорі меню");
                menu.Close();

                // Саму F1 не натискаємо: якщо її тримає інша програма, спрацювала б вона. Подаємо те, що надсилає Windows
                Message pressed = Message.Create(hotKeys.Handle, Native.WM_HOTKEY, new IntPtr(2), IntPtr.Zero);
                SendMessage(pressed.HWnd, pressed.Msg, pressed.WParam, pressed.LParam);
                Check(freezer.Frozen.Count == 0 && CpuPerSecond(target) > 200, "F1 розморозила");
                Check(tray.Text == "SuperSuspend", "лічильника більше немає");
            }
            finally
            {
                freezer.ThawAll();
                tray.Visible = false;
                hotKeys.Dispose();
                target.Kill();
            }
        }

        #region Помічники

        private static T Field<T>(object owner, string name)
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            return (T) owner.GetType().GetField(name, flags).GetValue(owner);
        }

        private static void Run(string mode, Action<Process> test)
        {
            if (modes.Length > 0 && !modes.Contains(mode)) return;
            current = mode;
            Console.WriteLine(mode + " " + test.Method.Name);
            Process target = Start(mode);
            try
            {
                test(target);
            }
            catch (Exception e)
            {
                Check(false, e.ToString());
            }
            finally
            {
                if (!target.HasExited) target.Kill();
            }
        }

        private static Process Start(string mode)
        {
            Process target = Process.Start(Path.Combine(folder, "target.exe"), mode);
            int windows = mode == "dialog" ? 2 : 1;
            Wait(() => ProcessWindows.VisibleWindows(target.Id).Count == windows, 5000);
            Thread.Sleep(200);
            return target;
        }

        private static string MainWindowTitleSaved(this Process target)
        {
            return "SuperSuspend target " + target.StartInfo.Arguments;
        }

        private static Freezer NewFreezer()
        {
            File.Delete(settingsFile);
            return new Freezer(new Settings(settingsFile), SynchronizationContext.Current);
        }

        private static string Placement(List<IntPtr> windows)
        {
            return string.Join("; ", windows.OrderBy(w => (long) w).Select(w =>
            {
                Rect rect;
                GetWindowRect(w, out rect);
                return rect.Left + "," + rect.Top + "," + rect.Right + "," + rect.Bottom;
            }));
        }

        private static double CpuPerSecond(Process target)
        {
            target.Refresh();
            TimeSpan before = target.TotalProcessorTime;
            Thread.Sleep(250);
            target.Refresh();
            return (target.TotalProcessorTime - before).TotalMilliseconds * 4;
        }

        private static void Wait(Func<bool> condition, int timeoutMs)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (!condition() && watch.ElapsedMilliseconds < timeoutMs)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
        }

        private static void Check(bool ok, string what)
        {
            Console.WriteLine((ok ? "  + " : "  - ПОМИЛКА: ") + what);
            if (!ok) failures.Add(current + ": " + what);
        }

        private struct Rect
        {
            public int Left, Top, Right, Bottom;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr window, out Rect rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

        #endregion
    }
}
