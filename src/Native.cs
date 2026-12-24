using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SuperSuspend
{
    /// <summary>Усі виклики WinAPI в одному місці.</summary>
    internal static class Native
    {
        public const int SW_HIDE = 0;
        public const int SW_SHOWMAXIMIZED = 3;
        public const int SW_MINIMIZE = 6;
        public const int SW_SHOWMINNOACTIVE = 7;
        public const int SW_SHOWNA = 8;
        public const int SW_RESTORE = 9;
        public const int SW_FORCEMINIMIZE = 11;

        public const uint PROCESS_SUSPEND_RESUME = 0x0800;
        public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        public const uint SYNCHRONIZE = 0x00100000;

        public const uint GW_OWNER = 4;
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x80;
        public const int DWMWA_CLOAKED = 14;
        public const int DWM_CLOAKED_APP = 1;
        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

        public const int WM_NULL = 0;
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_NOREPEAT = 0x4000;

        public delegate bool EnumWindowsProc(IntPtr window, IntPtr param);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);
        [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr param);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, int x, int y, int data, IntPtr extra);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int max);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
        private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);

        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] public static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);

        [DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr process);
        [DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr process);

        public static string WindowTitle(IntPtr window)
        {
            StringBuilder text = new StringBuilder(512);
            GetWindowText(window, text, text.Capacity);
            return text.ToString();
        }

        public static string WindowClass(IntPtr window)
        {
            StringBuilder text = new StringBuilder(256);
            GetClassName(window, text, text.Capacity);
            return text.ToString();
        }

        public static bool IsToolWindow(IntPtr window)
        {
            return ((long) GetWindowLongPtr(window, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0;
        }

        /// <summary>Вікно «видиме», але програма сама сховала його від користувача (фонові вікна UWP).</summary>
        public static bool IsCloakedByApp(IntPtr window)
        {
            int cloaked;
            return DwmGetWindowAttribute(window, DWMWA_CLOAKED, out cloaked, 4) == 0 && (cloaked & DWM_CLOAKED_APP) != 0;
        }

        /// <summary>Повний шлях до exe або null, якщо процес його не віддає.</summary>
        public static string ProcessPath(int pid)
        {
            IntPtr process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (process == IntPtr.Zero) return null;
            try
            {
                StringBuilder path = new StringBuilder(1024);
                int size = path.Capacity;
                return QueryFullProcessImageName(process, 0, path, ref size) ? path.ToString() : null;
            }
            finally
            {
                CloseHandle(process);
            }
        }

        /// <summary>
        /// Виводить вікно наперед. Право на це Windows дає тому, хто останнім отримав ввід, і забирає вже тоді, коли
        /// користувач відпускає F1, — гра за цей час розгорнутись не встигає. Порожня подія миші повертає право нам.
        /// </summary>
        public static void BringToFront(IntPtr window)
        {
            const uint move = 1; // зсув на 0,0: курсор стоїть на місці
            mouse_event(move, 0, 0, 0, IntPtr.Zero);
            SetForegroundWindow(window);
        }

        /// <summary>Чекає, поки потік вікна розбере надіслане раніше. Завислого вікна довше за таймаут не чекає.</summary>
        public static void WaitForWindowThread(IntPtr window, int timeoutMs)
        {
            IntPtr result;
            SendMessageTimeout(window, WM_NULL, IntPtr.Zero, IntPtr.Zero, 0, (uint) timeoutMs, out result);
        }
    }
}
