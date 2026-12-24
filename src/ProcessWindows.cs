using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace SuperSuspend
{
    /// <summary>Процес з вікном, який можна заморозити.</summary>
    internal sealed class Candidate
    {
        public int Pid;
        public string Name;
        public string Title;
        public string Path;
        public long Memory;
    }

    /// <summary>Які вікна кому належать і які процеси взагалі можна чіпати.</summary>
    internal static class ProcessWindows
    {
        private const string UwpFrame = "ApplicationFrameWindow";
        private const string UwpContent = "Windows.UI.Core.CoreWindow";

        /// <summary>Оболонка й системні процеси: без них немає ні панелі завдань, ні самого трею.</summary>
        private static readonly HashSet<string> Untouchable = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "ApplicationFrameHost", "ShellExperienceHost", "ShellHost", "StartMenuExperienceHost", "SearchHost",
            "SearchApp", "TextInputHost", "LockApp", "LogonUI", "sihost", "dwm", "csrss", "winlogon", "wininit", "services",
            "lsass", "smss", "svchost", "fontdrvhost", "ctfmon", "conhost", "System", "Idle"
        };

        public static bool IsUntouchable(int pid, string name)
        {
            return pid <= 4 || pid == Process.GetCurrentProcess().Id || Untouchable.Contains(name);
        }

        /// <summary>
        /// Процес, що стоїть за вікном. Рамку UWP-застосунку малює спільний ApplicationFrameHost, а сам застосунок —
        /// власник дочірнього CoreWindow, тож морозити треба його.
        /// </summary>
        public static int OwnerPid(IntPtr window)
        {
            int pid;
            Native.GetWindowThreadProcessId(window, out pid);
            if (Native.WindowClass(window) != UwpFrame) return pid;

            int contentPid = pid;
            Native.EnumChildWindows(window, delegate(IntPtr child, IntPtr param)
            {
                if (Native.WindowClass(child) != UwpContent) return true;
                Native.GetWindowThreadProcessId(child, out contentPid);
                return false;
            }, IntPtr.Zero);
            return contentPid;
        }

        /// <summary>Видимі вікна процесу верхнього рівня, від верхнього до нижнього.</summary>
        public static List<IntPtr> VisibleWindows(int pid)
        {
            List<IntPtr> result = new List<IntPtr>();
            foreach (IntPtr window in AllVisibleWindows())
            {
                if (OwnerPid(window) == pid) result.Add(window);
            }
            return result;
        }

        /// <summary>Верхнє розгорнуте вікно серед решти програм.</summary>
        public static IntPtr TopWindowExcept(int pid)
        {
            return AllVisibleWindows().Find(delegate(IntPtr window)
            {
                return IsMainWindow(window) && !Native.IsIconic(window) && Native.WindowTitle(window).Length > 0
                    && OwnerPid(window) != pid;
            });
        }

        /// <summary>Чи має вікно свою кнопку на панелі завдань, а не є діалогом чи панеллю іншого вікна.</summary>
        public static bool IsMainWindow(IntPtr window)
        {
            IntPtr owner = Native.GetWindow(window, Native.GW_OWNER);
            bool hasVisibleOwner = owner != IntPtr.Zero && Native.IsWindowVisible(owner);
            return !hasVisibleOwner && !Native.IsToolWindow(window);
        }

        /// <summary>Процеси, які можна заморозити. Найбільші за пам'яттю — першими: гра майже завжди серед них.</summary>
        public static List<Candidate> Candidates()
        {
            Dictionary<int, Candidate> byPid = new Dictionary<int, Candidate>();
            foreach (IntPtr window in AllVisibleWindows())
            {
                string title = Native.WindowTitle(window);
                if (title.Length == 0 || !IsMainWindow(window)) continue;

                int pid = OwnerPid(window);
                if (byPid.ContainsKey(pid)) continue; // заголовок беремо з верхнього вікна процесу
                byPid[pid] = new Candidate { Pid = pid, Title = title };
            }

            List<Candidate> result = new List<Candidate>();
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    Candidate candidate;
                    if (!byPid.TryGetValue(process.Id, out candidate)) continue;
                    if (IsUntouchable(process.Id, process.ProcessName)) continue;
                    candidate.Name = process.ProcessName;
                    candidate.Memory = process.PrivateMemorySize64;
                    candidate.Path = Native.ProcessPath(process.Id);
                    result.Add(candidate);
                }
            }
            result.Sort(delegate(Candidate a, Candidate b) { return b.Memory.CompareTo(a.Memory); });
            return result;
        }

        public static string NameOf(int pid)
        {
            string path = Native.ProcessPath(pid);
            if (path != null) return Path.GetFileNameWithoutExtension(path);
            try
            {
                using (Process process = Process.GetProcessById(pid)) return process.ProcessName;
            }
            catch (ArgumentException) // уже завершився
            {
                return "";
            }
        }

        private static List<IntPtr> AllVisibleWindows()
        {
            List<IntPtr> result = new List<IntPtr>();
            Native.EnumWindows(delegate(IntPtr window, IntPtr param)
            {
                if (Native.IsWindowVisible(window) && !Native.IsCloakedByApp(window)) result.Add(window);
                return true;
            }, IntPtr.Zero);
            return result;
        }
    }
}
