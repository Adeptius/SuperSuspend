using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SuperSuspend
{
    /// <summary>Іконка в треї, меню й хоткеї.</summary>
    internal sealed class TrayApp : ApplicationContext
    {
        private NotifyIcon tray = new NotifyIcon();
        private ContextMenuStrip menu = new ContextMenuStrip();
        private HotKeys hotKeys = new HotKeys();
        private Dictionary<string, Image> exeIcons = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        private Settings settings;
        private Freezer freezer;

        public TrayApp(string settingsFile)
        {
            menu.Font = new Font("Segoe UI", 10.5f);
            menu.ShowItemToolTips = false;
            menu.ImageScalingSize = SystemInformation.SmallIconSize;
            menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                FillMenu();
                e.Cancel = false; // порожнє меню WinForms скасовує ще до того, як ми його заповнимо
            };

            // меню — Control, тож контекст інтерфейсу вже створений
            settings = new Settings(settingsFile);
            freezer = new Freezer(settings, SynchronizationContext.Current);
            freezer.Changed += Refresh;
            hotKeys.FreezePressed += FreezeActive;
            hotKeys.ThawPressed += delegate
            {
                if (freezer.Frozen.Count > 0) freezer.Thaw(freezer.Frozen.Last(), true);
            };

            // Інакше заморожені програми не змогли б нормально закритись і затримали б вимкнення комп'ютера
            SystemEvents.SessionEnding += delegate { freezer.ThawAll(); };

            tray.ContextMenuStrip = menu;
            Refresh();
            tray.Visible = true;
            WarnOnStart();
        }

        private void WarnOnStart()
        {
            List<string> problems = new List<string>();
            if (hotKeys.FreezeBusy) problems.Add("Ctrl+F1 уже зайнята іншою програмою.");
            if (hotKeys.ThawBusy) problems.Add("F1 уже зайнята іншою програмою.");
            if (!settings.TrySave())
            {
                problems.Add("У теку програми не можна писати: після збою заморожені вікна не повернуться самі.");
            }
            if (problems.Count > 0) Warn(string.Join("\n", problems));
        }

        private void Refresh()
        {
            int count = freezer.Frozen.Count;
            hotKeys.Update(settings.HotKeysEnabled, count > 0);

            Icon previous = tray.Icon;
            using (Bitmap bitmap = IconPainter.Draw(SystemInformation.SmallIconSize.Width, count))
            {
                tray.Icon = Icon.FromHandle(bitmap.GetHicon());
            }
            if (previous != null)
            {
                Native.DestroyIcon(previous.Handle); // Icon.FromHandle сам свою іконку не звільняє
                previous.Dispose();
            }
            tray.Text = count == 0 ? "SuperSuspend" : "SuperSuspend — заморожено: " + count;
        }

        #region Дії

        private void FreezeActive()
        {
            IntPtr window = Native.GetForegroundWindow();
            if (window != IntPtr.Zero) Freeze(ProcessWindows.OwnerPid(window));
        }

        private void Freeze(int pid)
        {
            try
            {
                freezer.Freeze(pid);
            }
            catch (FreezeException e)
            {
                Warn(e.Message);
            }
        }

        private void Warn(string text)
        {
            tray.ShowBalloonTip(5000, "SuperSuspend", text, ToolTipIcon.Warning);
        }

        private void Quit()
        {
            freezer.ThawAll();
            tray.Visible = false;
            hotKeys.Dispose();
            ExitThread();
        }

        #endregion

        #region Меню

        private void FillMenu()
        {
            hotKeys.Update(settings.HotKeysEnabled, freezer.Frozen.Count > 0); // раптом клавішу вже звільнили
            MenuTheme.Apply(menu);
            foreach (ToolStripItem item in menu.Items.Cast<ToolStripItem>().ToList()) item.Dispose();
            menu.Items.Clear();

            AddFrozen();
            AddCandidates();
            AddOptions();
        }

        private void AddFrozen()
        {
            if (freezer.Frozen.Count == 0) return;
            AddHeader("Заморожені — клік розморозить");
            foreach (FrozenProcess process in freezer.Frozen.Reverse()) // зверху той, кого розморозить F1
            {
                FrozenProcess frozen = process;
                string details = frozen.Name + ", з " + frozen.FrozenAt.ToString("HH:mm");
                AddProcess(frozen.Title, details, frozen.Path, delegate { freezer.Thaw(frozen, true); });
            }
            if (freezer.Frozen.Count > 1) AddItem("Розморозити всі", delegate { freezer.ThawAll(); });
            menu.Items.Add(new ToolStripSeparator());
        }

        private void AddCandidates()
        {
            AddHeader("Можна заморозити");
            foreach (Candidate process in ProcessWindows.Candidates())
            {
                Candidate candidate = process;
                string details = candidate.Name + ", " + FormatMemory(candidate.Memory);
                AddProcess(candidate.Title, details, candidate.Path, delegate { Freeze(candidate.Pid); });
            }
            menu.Items.Add(new ToolStripSeparator());
        }

        private void AddOptions()
        {
            string busy = hotKeys.FreezeBusy && hotKeys.ThawBusy ? " — зайняті іншою програмою"
                : hotKeys.FreezeBusy ? " — Ctrl+F1 зайнята іншою програмою"
                : hotKeys.ThawBusy ? " — F1 зайнята іншою програмою"
                : "";
            ToolStripMenuItem keys = AddItem("Хоткеї: Ctrl+F1 заморозити, F1 розморозити" + busy, delegate
            {
                settings.HotKeysEnabled = !settings.HotKeysEnabled;
                settings.TrySave();
                Refresh();
            });
            keys.Checked = settings.HotKeysEnabled;

            ToolStripMenuItem autostart = AddItem("Запускати разом з Windows", delegate
            {
                Autostart.Enabled = !Autostart.Enabled;
            });
            autostart.Checked = Autostart.Enabled;

            menu.Items.Add(new ToolStripSeparator());
            AddItem(freezer.Frozen.Count == 0 ? "Вихід" : "Розморозити все й вийти", delegate { Quit(); });
        }

        private void AddHeader(string text)
        {
            AddItem(text, null).Enabled = false;
        }

        private void AddProcess(string title, string details, string path, EventHandler onClick)
        {
            const int maxTitle = 60;
            if (title.Length == 0) title = details;
            if (title.Length > maxTitle) title = title.Substring(0, maxTitle - 1).TrimEnd() + "…";
            ToolStripMenuItem item = AddItem(title, onClick);
            item.ShortcutKeyDisplayString = details; // друга колонка меню, справа
            item.Image = ExeIcon(path);
        }

        private ToolStripMenuItem AddItem(string text, EventHandler onClick)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text.Replace("&", "&&"), null, onClick);
            item.Padding = new Padding(0, 3, 0, 3);
            menu.Items.Add(item);
            return item;
        }

        private Image ExeIcon(string path)
        {
            if (path == null) return null;
            Image image;
            if (exeIcons.TryGetValue(path, out image)) return image;
            try
            {
                using (Icon icon = Icon.ExtractAssociatedIcon(path)) image = icon == null ? null : icon.ToBitmap();
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is ArgumentException || e is UnauthorizedAccessException)) throw;
                image = null; // без іконки пункт меню теж працює
            }
            exeIcons[path] = image;
            return image;
        }

        private static string FormatMemory(long bytes)
        {
            double megabytes = bytes / 1024.0 / 1024;
            return megabytes >= 1000 ? (megabytes / 1024).ToString("0.0") + " ГБ" : megabytes.ToString("0") + " МБ";
        }

        #endregion
    }
}
