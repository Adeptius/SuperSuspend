using System;
using System.Windows.Forms;

namespace SuperSuspend
{
    /// <summary>Глобальні хоткеї: Ctrl+F1 — заморозити активне вікно, F1 — розморозити останнє.</summary>
    internal sealed class HotKeys : NativeWindow, IDisposable
    {
        private const int FreezeId = 1;
        private const int ThawId = 2;

        private bool freezeRegistered;
        private bool thawRegistered;

        public event Action FreezePressed;
        public event Action ThawPressed;

        /// <summary>Клавішу вже тримає інша програма. Windows віддає хоткей лише першому, хто попросив.</summary>
        public bool FreezeBusy { get; private set; }
        public bool ThawBusy { get; private set; }

        public HotKeys()
        {
            CreateHandle(new CreateParams());
        }

        /// <param name="hasFrozen">
        /// F1 забираємо в решти програм лише тоді, коли є що розморожувати, — інакше в них не відкривалась би довідка
        /// </param>
        public void Update(bool enabled, bool hasFrozen)
        {
            FreezeBusy = !Set(FreezeId, Native.MOD_CONTROL, enabled, ref freezeRegistered);

            // Пробуємо F1 завжди, щоб про конфлікт було видно одразу, а не коли гра вже заморожена
            ThawBusy = !Set(ThawId, 0, enabled, ref thawRegistered);
            if (!hasFrozen) Set(ThawId, 0, false, ref thawRegistered);
        }

        private bool Set(int id, uint modifiers, bool enabled, ref bool registered)
        {
            if (enabled && !registered)
            {
                registered = Native.RegisterHotKey(Handle, id, modifiers | Native.MOD_NOREPEAT, (uint) Keys.F1);
                return registered;
            }
            if (!enabled && registered)
            {
                Native.UnregisterHotKey(Handle, id);
                registered = false;
            }
            return true;
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == Native.WM_HOTKEY)
            {
                int id = (int) message.WParam;
                if (id == FreezeId && FreezePressed != null) FreezePressed();
                if (id == ThawId && ThawPressed != null) ThawPressed();
                return;
            }
            base.WndProc(ref message);
        }

        public void Dispose()
        {
            Update(false, false);
            DestroyHandle();
        }
    }
}
