using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SuperSuspend
{
    /// <summary>
    /// Файл поруч з exe: чи увімкнені хоткеї і що зараз заморожено. Друге потрібне на випадок, якщо програму вб'ють:
    /// заморожене вікно сховане, і без цього запису повернути його було б нічим.
    /// </summary>
    internal sealed class Settings
    {
        private string file;

        public bool HotKeysEnabled = true;
        public List<string> Frozen = new List<string>();

        public Settings(string file)
        {
            this.file = file;
            if (!File.Exists(file)) return;
            foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
            {
                int separator = line.IndexOf('=');
                if (separator < 0) continue;
                string key = line.Substring(0, separator);
                string value = line.Substring(separator + 1);
                if (key == "hotkeys") HotKeysEnabled = value != "0";
                if (key == "frozen") Frozen.Add(value);
            }
        }

        /// <returns>false — у теку програми не можна писати</returns>
        public bool TrySave()
        {
            try
            {
                Save();
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        private void Save()
        {
            List<string> lines = new List<string>();
            lines.Add("hotkeys=" + (HotKeysEnabled ? "1" : "0"));
            foreach (string frozen in Frozen) lines.Add("frozen=" + frozen);

            // через тимчасовий файл: обірваний запис не повинен зіпсувати список замороженого
            string temp = file + ".tmp";
            File.WriteAllLines(temp, lines, Encoding.UTF8);
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        }
    }
}
