using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SuperSuspend
{
    /// <summary>Заморозити не вдалося; текст — для користувача.</summary>
    internal sealed class FreezeException : Exception
    {
        public FreezeException(string message) : base(message) { }
    }

    /// <summary>Яким вікно було до заморозки — таким його й повертаємо.</summary>
    internal enum WindowState
    {
        Normal = 0,
        Maximized = 1,
        Minimized = 2,
        Secondary = 3 // діалог чи панель: ми їх не згортаємо, лише ховаємо
    }

    internal sealed class FrozenWindow
    {
        public IntPtr Handle;
        public WindowState State;
    }

    internal sealed class FrozenProcess
    {
        public int Pid;
        public long Started; // разом з pid однозначно визначає процес: сам pid Windows видає повторно
        public DateTime FrozenAt;
        public string Name;
        public string Title;
        public string Path;
        public IntPtr MainWindow;
        public List<FrozenWindow> Windows = new List<FrozenWindow>();

        public IntPtr Handle;
        public ManualResetEvent ExitSignal; // володіє Handle: спрацьовує, коли процес завершився
        public RegisteredWaitHandle ExitWait;
    }

    /// <summary>Заморожує процеси й повертає їх назад разом з вікнами.</summary>
    internal sealed class Freezer
    {
        private const uint ProcessAccess =
            Native.PROCESS_SUSPEND_RESUME | Native.PROCESS_QUERY_LIMITED_INFORMATION | Native.SYNCHRONIZE;

        private Settings settings;
        private SynchronizationContext ui;
        private List<FrozenProcess> frozen = new List<FrozenProcess>();

        /// <summary>Список замороженого змінився. Приходить у потоці інтерфейсу.</summary>
        public event Action Changed;

        /// <summary>У порядку заморозки: останній заморожений — останній.</summary>
        public IList<FrozenProcess> Frozen
        {
            get { return frozen.AsReadOnly(); }
        }

        public Freezer(Settings settings, SynchronizationContext ui)
        {
            this.settings = settings;
            this.ui = ui;
            RestoreAfterCrash();
        }

        public void Freeze(int pid)
        {
            if (frozen.Any(p => p.Pid == pid)) return;

            string name = ProcessWindows.NameOf(pid);
            if (ProcessWindows.IsUntouchable(pid, name))
            {
                throw new FreezeException("Це частина Windows, її морозити не можна: " + name);
            }

            // спершу права, потім вікна: якщо доступу немає, гра не повинна навіть мигнути
            FrozenProcess process = Open(pid);
            if (process == null) throw new FreezeException("Windows не дає доступу до процесу " + name);
            process.Name = name;
            process.Path = Native.ProcessPath(pid);
            process.FrozenAt = DateTime.Now;

            List<IntPtr> windows = ProcessWindows.VisibleWindows(pid);
            process.MainWindow = ChooseMainWindow(windows);
            process.Title = process.MainWindow == IntPtr.Zero ? "" : Native.WindowTitle(process.MainWindow);

            // Стан — до згортання: зависле вікно його потім або не змінить, або змінить уже після розморозки
            process.Windows = windows.Select(w => new FrozenWindow { Handle = w, State = StateOf(w) }).ToList();
            Minimize(process.Windows
                .Where(w => w.State == WindowState.Normal || w.State == WindowState.Maximized)
                .Select(w => w.Handle).ToList());

            // Діалоги згорнутого вікна Windows сховала сама і сама покаже разом з ним
            process.Windows.RemoveAll(w => w.State == WindowState.Secondary && !Native.IsWindowVisible(w.Handle));

            frozen.Add(process);
            Save(); // до того, як вікно зникне: якщо програма впаде далі, наступний запуск його поверне
            Hide(process);

            int status = Native.NtSuspendProcess(process.Handle);
            if (status != 0)
            {
                Forget(process);
                ShowWindows(process);
                Close(process);
                throw new FreezeException("Не вдалося заморозити " + name + " (код 0x" + status.ToString("X8") + ")");
            }
            WatchExit(process);
            RaiseChanged();
        }

        /// <param name="activate">Вивести вікно наперед і передати йому фокус</param>
        public void Thaw(FrozenProcess process, bool activate)
        {
            if (!frozen.Contains(process)) return;
            Native.NtResumeProcess(process.Handle);
            ShowWindows(process);
            Forget(process);
            Close(process);
            if (activate) Activate(process);
            RaiseChanged();
        }

        public void ThawAll()
        {
            foreach (FrozenProcess process in frozen.ToList()) Thaw(process, false);
        }

        #region Вікна

        private static WindowState StateOf(IntPtr window)
        {
            if (Native.IsIconic(window)) return WindowState.Minimized;
            if (!ProcessWindows.IsMainWindow(window)) return WindowState.Secondary;
            return Native.IsZoomed(window) ? WindowState.Maximized : WindowState.Normal;
        }

        private static IntPtr ChooseMainWindow(List<IntPtr> windows)
        {
            IntPtr foreground = Native.GetForegroundWindow();
            if (windows.Contains(foreground) && ProcessWindows.IsMainWindow(foreground)) return foreground;

            IntPtr titled = windows.FirstOrDefault(w => ProcessWindows.IsMainWindow(w) && Native.WindowTitle(w).Length > 0);
            return titled != IntPtr.Zero ? titled : windows.FirstOrDefault();
        }

        /// <summary>
        /// Згортає вікна й чекає, поки гра це обробить: їй треба вийти з повноекранного режиму й відпустити мишу, а
        /// заморожена вона вже не зможе.
        /// </summary>
        private static void Minimize(List<IntPtr> windows)
        {
            if (windows.Count == 0) return;
            foreach (IntPtr window in windows) Native.ShowWindowAsync(window, Native.SW_MINIMIZE);
            WaitUntil(() => windows.All(Native.IsIconic), 1500);

            // Зависле або вперте вікно згортаємо без його участі
            foreach (IntPtr window in windows.Where(w => !Native.IsIconic(w)))
            {
                Native.ShowWindow(window, Native.SW_FORCEMINIMIZE);
            }
            Thread.Sleep(250);
            foreach (IntPtr window in windows) Native.WaitForWindowThread(window, 1000);
        }

        /// <summary>Сховане вікно зникає і з панелі завдань, і з Alt+Tab.</summary>
        private static void Hide(FrozenProcess process)
        {
            foreach (FrozenWindow window in process.Windows) Native.ShowWindowAsync(window.Handle, Native.SW_HIDE);
            WaitUntil(() => process.Windows.All(w => !Native.IsWindowVisible(w.Handle)), 1000);

            // Зависле вікно фокуса саме не віддає, і клавіші йшли б у сховане
            if (ProcessWindows.OwnerPid(Native.GetForegroundWindow()) != process.Pid) return;
            IntPtr next = ProcessWindows.TopWindowExcept(process.Pid);
            if (next != IntPtr.Zero) Native.BringToFront(next);
        }

        private static void ShowWindows(FrozenProcess process)
        {
            // Знизу вгору, щоб верхнє вікно знову опинилось верхнім
            foreach (FrozenWindow window in Enumerable.Reverse(process.Windows))
            {
                Native.ShowWindowAsync(window.Handle, ShowCommand(window));
            }
        }

        private static int ShowCommand(FrozenWindow window)
        {
            if (window.State == WindowState.Minimized) return Native.SW_SHOWMINNOACTIVE;
            if (window.State == WindowState.Secondary) return Native.SW_SHOWNA;

            // Згорнуте з розгорнутого на весь екран RESTORE сам поверне на весь екран. А вікно, яке згортатись
            // відмовилось, RESTORE з повного екрана, навпаки, вивів би.
            bool stayedMaximized = window.State == WindowState.Maximized && !Native.IsIconic(window.Handle);
            return stayedMaximized ? Native.SW_SHOWMAXIMIZED : Native.SW_RESTORE;
        }

        private static void Activate(FrozenProcess process)
        {
            IntPtr window = process.MainWindow;
            if (!Native.IsWindow(window)) return;
            if (process.Windows.Any(w => w.Handle == window && w.State == WindowState.Minimized))
            {
                Native.ShowWindowAsync(window, Native.SW_RESTORE); // розморожують, щоб повернутись у вікно
            }
            WaitUntil(() => Native.IsWindowVisible(window) && !Native.IsIconic(window), 2000);
            Native.BringToFront(window);
        }

        private static void WaitUntil(Func<bool> condition, int timeoutMs)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (!condition() && watch.ElapsedMilliseconds < timeoutMs) Thread.Sleep(15);
        }

        #endregion

        #region Список замороженого

        private static FrozenProcess Open(int pid)
        {
            IntPtr handle = Native.OpenProcess(ProcessAccess, false, pid);
            if (handle == IntPtr.Zero) return null;
            long started, exit, kernel, user;
            Native.GetProcessTimes(handle, out started, out exit, out kernel, out user);
            ManualResetEvent exitSignal = new ManualResetEvent(false);
            exitSignal.SafeWaitHandle = new SafeWaitHandle(handle, true);
            return new FrozenProcess { Pid = pid, Handle = handle, ExitSignal = exitSignal, Started = started };
        }

        /// <summary>Заморожений процес можуть завершити з диспетчера завдань — тоді він зникає зі списку.</summary>
        private void WatchExit(FrozenProcess process)
        {
            WaitOrTimerCallback onExit = delegate
            {
                ui.Post(delegate
                {
                    if (!frozen.Contains(process)) return;
                    Forget(process);
                    Close(process);
                    RaiseChanged();
                }, null);
            };
            process.ExitWait = ThreadPool.RegisterWaitForSingleObject(process.ExitSignal, onExit, null, Timeout.Infinite, true);
        }

        private static void Close(FrozenProcess process)
        {
            if (process.ExitWait != null) process.ExitWait.Unregister(null);
            process.ExitSignal.Dispose();
        }

        private void Forget(FrozenProcess process)
        {
            frozen.Remove(process);
            Save();
        }

        private void RaiseChanged()
        {
            if (Changed != null) Changed();
        }

        private void Save()
        {
            settings.Frozen = frozen.Select(Serialize).ToList();
            settings.TrySave();
        }

        /// <summary>Програму вбили, а процеси лишились замороженими зі схованими вікнами — беремо їх назад у список.</summary>
        private void RestoreAfterCrash()
        {
            foreach (string line in settings.Frozen)
            {
                FrozenProcess saved = Deserialize(line);
                FrozenProcess process = saved == null ? null : Open(saved.Pid);
                if (process == null) continue;
                if (process.Started != saved.Started) // той процес завершився, а його pid дістався іншому
                {
                    Close(process);
                    continue;
                }
                saved.Handle = process.Handle;
                saved.ExitSignal = process.ExitSignal;
                saved.Name = ProcessWindows.NameOf(saved.Pid);
                saved.Path = Native.ProcessPath(saved.Pid);
                frozen.Add(saved);
                WatchExit(saved);
            }
            if (settings.Frozen.Count != frozen.Count) Save();
        }

        // pid|запущено|заморожено|головне вікно|вікно:стан,…|заголовок
        private static string Serialize(FrozenProcess process)
        {
            IEnumerable<string> windows = process.Windows.Select(w => (long) w.Handle + ":" + (int) w.State);
            return string.Join("|", new[]
            {
                process.Pid.ToString(CultureInfo.InvariantCulture),
                process.Started.ToString(CultureInfo.InvariantCulture),
                process.FrozenAt.Ticks.ToString(CultureInfo.InvariantCulture),
                ((long) process.MainWindow).ToString(CultureInfo.InvariantCulture),
                string.Join(",", windows),
                process.Title.Replace('\r', ' ').Replace('\n', ' ')
            });
        }

        private static FrozenProcess Deserialize(string line)
        {
            try
            {
                string[] parts = line.Split(new[] { '|' }, 6);
                FrozenProcess process = new FrozenProcess
                {
                    Pid = int.Parse(parts[0], CultureInfo.InvariantCulture),
                    Started = long.Parse(parts[1], CultureInfo.InvariantCulture),
                    FrozenAt = new DateTime(long.Parse(parts[2], CultureInfo.InvariantCulture)),
                    MainWindow = new IntPtr(long.Parse(parts[3], CultureInfo.InvariantCulture)),
                    Title = parts[5]
                };
                foreach (string window in parts[4].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] fields = window.Split(':');
                    process.Windows.Add(new FrozenWindow
                    {
                        Handle = new IntPtr(long.Parse(fields[0], CultureInfo.InvariantCulture)),
                        State = (WindowState) int.Parse(fields[1], CultureInfo.InvariantCulture)
                    });
                }
                return process;
            }
            catch (Exception) // файл правили руками — пропускаємо рядок, решта списку важливіша
            {
                return null;
            }
        }

        #endregion
    }
}
