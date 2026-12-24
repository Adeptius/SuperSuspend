using System;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SuperSuspend
{
    /// <summary>Автозапуск через HKCU\…\Run — єдине, що програма пише поза своєю текою, і лише за бажанням.</summary>
    internal static class Autostart
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SuperSuspend";

        private static string Command
        {
            get { return "\"" + Application.ExecutablePath + "\""; }
        }

        /// <summary>Запис зі старим шляхом — після переїзду теки — автозапуском не вважаємо: він уже нічого не запустить.</summary>
        public static bool Enabled
        {
            get
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                {
                    string command = key == null ? null : key.GetValue(ValueName) as string;
                    return string.Equals(command, Command, StringComparison.OrdinalIgnoreCase);
                }
            }
            set
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue(ValueName, Command);
                    else key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
