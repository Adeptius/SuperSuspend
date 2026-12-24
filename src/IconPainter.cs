using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace SuperSuspend
{
    /// <summary>
    /// Малює іконку: пауза, коли нічого не заморожено, або цифра — скільки заморожено. Публічний, бо ним же
    /// tools\make-icon.ps1 малює app.ico.
    /// </summary>
    public static class IconPainter
    {
        private static readonly Color Idle = Color.FromArgb(0x6E, 0x76, 0x86);
        private static readonly Color Active = Color.FromArgb(0x2F, 0x6B, 0xFF);

        public static Bitmap Draw(int size, int count)
        {
            return Draw(size, count, count > 0 ? Active : Idle);
        }

        /// <summary>Іконка самого exe: кольорова пауза.</summary>
        public static Bitmap DrawAppIcon(int size)
        {
            return Draw(size, 0, Active);
        }

        private static Bitmap Draw(int size, int count, Color background)
        {
            Bitmap bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (GraphicsPath square = RoundedSquare(size))
                using (Brush brush = new SolidBrush(background))
                {
                    graphics.FillPath(brush, square);
                }
                if (count > 0) DrawNumber(graphics, size, count > 9 ? "9+" : count.ToString());
                else DrawPause(graphics, size);
            }
            return bitmap;
        }

        private static void DrawPause(Graphics graphics, int size)
        {
            // по цілих пікселях: на 16–20 px розмита пауза перетворюється на пляму
            int width = Math.Max(2, (int) Math.Round(size * 0.16));
            int gap = Math.Max(2, (int) Math.Round(size * 0.16));
            if ((size - 2 * width - gap) % 2 != 0) gap++;
            int left = (size - 2 * width - gap) / 2;
            int top = (int) Math.Round(size * 0.25);
            graphics.FillRectangle(Brushes.White, left, top, width, size - 2 * top);
            graphics.FillRectangle(Brushes.White, left + width + gap, top, width, size - 2 * top);
        }

        /// <summary>Цифра на всю висоту іконки: у треї вона завбільшки з літеру, і поля з'їли б половину.</summary>
        private static void DrawNumber(Graphics graphics, int size, string text)
        {
            using (GraphicsPath path = new GraphicsPath())
            using (FontFamily family = new FontFamily("Segoe UI"))
            {
                path.AddString(text, family, (int) FontStyle.Bold, 100, PointF.Empty, StringFormat.GenericTypographic);
                RectangleF bounds = path.GetBounds();
                float scale = Math.Min(size * 0.74f / bounds.Height, size * 0.84f / bounds.Width);
                using (Matrix matrix = new Matrix())
                {
                    matrix.Translate(size / 2f, size / 2f);
                    matrix.Scale(scale, scale);
                    matrix.Translate(-bounds.X - bounds.Width / 2, -bounds.Y - bounds.Height / 2);
                    path.Transform(matrix);
                }
                graphics.FillPath(Brushes.White, path);
            }
        }

        private static GraphicsPath RoundedSquare(int size)
        {
            float diameter = size * 0.44f;
            float far = size - diameter;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(0, 0, diameter, diameter, 180, 90);
            path.AddArc(far, 0, diameter, diameter, 270, 90);
            path.AddArc(far, far, diameter, diameter, 0, 90);
            path.AddArc(0, far, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
