using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SuperSuspend
{
    /// <summary>Вигляд меню: темний або світлий, як у Windows.</summary>
    internal sealed class MenuTheme : ToolStripProfessionalRenderer
    {
        private Color background;
        private Color hover;
        private Color line;
        private Color text;
        private Color textDim;
        private Color accent;

        private MenuTheme(bool dark)
        {
            RoundedEdges = false;
            background = dark ? Color.FromArgb(0x19, 0x1C, 0x23) : Color.FromArgb(0xFB, 0xFB, 0xFD);
            hover = dark ? Color.FromArgb(0x30, 0x36, 0x44) : Color.FromArgb(0xE6, 0xEA, 0xF4);
            line = dark ? Color.FromArgb(0x34, 0x3A, 0x48) : Color.FromArgb(0xDD, 0xE0, 0xE8);
            text = dark ? Color.FromArgb(0xEC, 0xEE, 0xF3) : Color.FromArgb(0x1B, 0x1E, 0x26);
            textDim = dark ? Color.FromArgb(0x8C, 0x95, 0xA6) : Color.FromArgb(0x6E, 0x76, 0x86);
            accent = dark ? Color.FromArgb(0x7C, 0x9C, 0xFF) : Color.FromArgb(0x2F, 0x6B, 0xFF);
        }

        public static void Apply(ContextMenuStrip menu)
        {
            MenuTheme theme = new MenuTheme(IsWindowsDark());
            menu.Renderer = theme;
            menu.BackColor = theme.background;
            int roundCorners = 2;
            Native.DwmSetWindowAttribute(menu.Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref roundCorners, 4);
        }

        private static bool IsWindowsDark()
        {
            const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            return Equals(Registry.GetValue(key, "AppsUseLightTheme", 1), 0);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(background);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // без сірої смуги під іконками
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen pen = new Pen(line))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            using (Brush brush = new SolidBrush(hover))
            {
                e.Graphics.FillRectangle(brush, 4, 0, e.Item.Width - 8, e.Item.Height);
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            // текст малюємо самі: вимкнений пункт стандартно виходить з тінню, нечитабельною на темному
            bool secondary = !e.Item.Enabled || e.Text != e.Item.Text;
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, secondary ? textDim : text, e.TextFormat);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle box = e.ImageRectangle;
            float unit = box.Width / 16f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(accent, 2 * unit))
            {
                e.Graphics.DrawLines(pen, new[]
                {
                    new PointF(box.X + 3 * unit, box.Y + 8.5f * unit),
                    new PointF(box.X + 6.5f * unit, box.Y + 12 * unit),
                    new PointF(box.X + 13 * unit, box.Y + 4.5f * unit)
                });
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen pen = new Pen(line)) e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
        }
    }
}
