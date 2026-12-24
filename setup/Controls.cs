using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace GamutSetup
{
    static class Style
    {
        public static readonly Color Back = Color.FromArgb(18, 18, 18), Panel = Color.FromArgb(27, 27, 27), Raised = Color.FromArgb(43, 43, 43);
        public static readonly Color Line = Color.FromArgb(48, 48, 48), Edge = Color.FromArgb(87, 87, 87);
        public static readonly Color Ink = Color.FromArgb(244, 244, 244), Soft = Color.FromArgb(185, 185, 185), Quiet = Color.FromArgb(152, 152, 152), Focus = Color.FromArgb(116, 179, 240);
        public static float Scale = 1;
        static readonly string[] Families = new InstalledFontCollection().Families.Select(f => f.Name).ToArray();
        static readonly string TextFamily = Families.Contains("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
        static readonly string TitleFamily = Families.Contains("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";

        public static int Px(float value) => (int)Math.Round(value * Scale);
        public static Font Text(float size, bool strong = false) => new Font(TextFamily, size * Scale, strong ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        public static Font Title(float size) => new Font(TitleFamily, size * Scale, FontStyle.Bold, GraphicsUnit.Pixel);

        public static GraphicsPath Round(RectangleF box, float radius)
        {
            var path = new GraphicsPath();
            var size = radius * 2;
            path.AddArc(box.X, box.Y, size, size, 180, 90);
            path.AddArc(box.Right - size, box.Y, size, size, 270, 90);
            path.AddArc(box.Right - size, box.Bottom - size, size, size, 0, 90);
            path.AddArc(box.X, box.Bottom - size, size, size, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void Mark(Graphics graphics, float x, float y, float size)
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var unit = size / 32f;
            using (var pen = new Pen(Ink, 3 * unit) { LineJoin = LineJoin.Round })
                graphics.DrawPolygon(pen, new[] { new PointF(x + 16 * unit, y + 5 * unit), new PointF(x + 28 * unit, y + 26 * unit), new PointF(x + 4 * unit, y + 26 * unit) });
            using (var fill = new SolidBrush(Ink)) graphics.FillEllipse(fill, x + 12.8f * unit, y + 15.4f * unit, 6.4f * unit, 6.4f * unit);
        }

        public static void Ring(Graphics graphics, Control control, float radius)
        {
            if (!control.Focused || !(control.FindForm() is SetupWindow window) || !window.ShowFocus) return;
            using (var pen = new Pen(Focus, 2 * Scale))
            using (var shape = Round(new RectangleF(1, 1, control.Width - 3, control.Height - 3), radius)) graphics.DrawPath(pen, shape);
        }
    }

    sealed class FlatButton : Button
    {
        readonly bool primary;
        bool hovered, pressed;

        public FlatButton(string text, bool primary)
        {
            this.primary = primary;
            Text = text;
            Font = Style.Text(14, true);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent.BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var level = pressed ? 200 : hovered ? 222 : 255;
            var back = primary ? Color.FromArgb(level, level, level) : hovered ? Style.Raised : Parent.BackColor;
            var ink = primary ? Color.FromArgb(17, 17, 17) : Style.Ink;
            if (!Enabled) { back = Style.Raised; ink = Style.Quiet; }
            using (var shape = Style.Round(new RectangleF(1, 1, Width - 3, Height - 3), Style.Px(5)))
            {
                using (var fill = new SolidBrush(back)) graphics.FillPath(fill, shape);
                if (!primary) using (var pen = new Pen(Style.Edge, Math.Max(1, Style.Scale))) graphics.DrawPath(pen, shape);
            }
            Style.Ring(graphics, this, Style.Px(5));
            TextRenderer.DrawText(graphics, Text, Font, ClientRectangle, ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    sealed class CloseButton : Button
    {
        bool hovered;
        public CloseButton()
        {
            AccessibleName = "Close";
            TabStop = false;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnMouseEnter(EventArgs e) { hovered = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent.BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (hovered && Enabled)
                using (var fill = new SolidBrush(Color.FromArgb(196, 43, 28)))
                using (var shape = Style.Round(new RectangleF(0, 0, Width - 1, Height - 1), Style.Px(5))) graphics.FillPath(fill, shape);
            float x = Width / 2f, y = Height / 2f, arm = 4.5f * Style.Scale;
            using (var pen = new Pen(!Enabled ? Style.Edge : hovered ? Color.White : Style.Soft, 1.3f * Style.Scale))
            {
                graphics.DrawLine(pen, x - arm, y - arm, x + arm, y + arm);
                graphics.DrawLine(pen, x - arm, y + arm, x + arm, y - arm);
            }
        }
    }

    sealed class ChoiceRow : Button
    {
        readonly string detail;
        bool hovered, pressed;

        public ChoiceRow(string text, string detail)
        {
            this.detail = detail;
            Text = text;
            AccessibleDescription = detail;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; base.OnMouseDown(e); Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; base.OnMouseUp(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent.BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = Style.Round(new RectangleF(1, 1, Width - 3, Height - 3), Style.Px(6)))
            {
                using (var fill = new SolidBrush(pressed ? Color.FromArgb(50, 50, 50) : hovered ? Style.Raised : Style.Panel)) graphics.FillPath(fill, shape);
                using (var pen = new Pen(hovered ? Style.Edge : Style.Line, Math.Max(1, Style.Scale))) graphics.DrawPath(pen, shape);
            }
            Style.Ring(graphics, this, Style.Px(6));
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            using (var font = Style.Text(15, true)) TextRenderer.DrawText(graphics, Text, font, new Rectangle(Style.Px(18), Style.Px(12), Width - Style.Px(66), Style.Px(22)), Style.Ink, flags);
            using (var font = Style.Text(12.5f)) TextRenderer.DrawText(graphics, detail, font, new Rectangle(Style.Px(18), Style.Px(35), Width - Style.Px(66), Style.Px(18)), Style.Quiet, flags);
            float x = Width - Style.Px(26), y = Height / 2f, arm = 4.5f * Style.Scale;
            using (var pen = new Pen(hovered ? Style.Ink : Style.Quiet, 1.6f * Style.Scale))
                graphics.DrawLines(pen, new[] { new PointF(x - arm / 2, y - arm), new PointF(x + arm / 2, y), new PointF(x - arm / 2, y + arm) });
        }
    }

    sealed class SwitchRow : CheckBox
    {
        readonly string detail;
        readonly Timer timer = new Timer { Interval = 12 };
        float position;
        bool hovered;

        public SwitchRow(string text, string detail, bool on)
        {
            this.detail = detail;
            Text = text;
            AccessibleDescription = detail;
            Checked = on;
            position = on ? 1 : 0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            timer.Tick += (s, e) =>
            {
                var goal = Checked ? 1f : 0f;
                position += (goal - position) * 0.35f;
                if (Math.Abs(goal - position) < 0.02f) { position = goal; timer.Stop(); }
                Invalidate();
            };
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            if (timer == null) return;
            if (SystemInformation.UIEffectsEnabled && IsHandleCreated) timer.Start();
            else { position = Checked ? 1 : 0; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hovered = false; base.OnMouseLeave(e); Invalidate(); }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent.BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var left = Style.Px(10);
            if (hovered)
                using (var fill = new SolidBrush(Color.FromArgb(35, 35, 35)))
                using (var shape = Style.Round(new RectangleF(0, 0, Width - 1, Height - 1), Style.Px(5))) graphics.FillPath(fill, shape);
            Style.Ring(graphics, this, Style.Px(5));
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            using (var font = Style.Text(14, true)) TextRenderer.DrawText(graphics, Text, font, new Rectangle(left, Style.Px(5), Width - Style.Px(80), Style.Px(20)), Style.Ink, flags);
            using (var font = Style.Text(12.5f)) TextRenderer.DrawText(graphics, detail, font, new Rectangle(left, Style.Px(25), Width - Style.Px(80), Style.Px(18)), Style.Quiet, flags);

            float width = 40 * Style.Scale, tall = 21 * Style.Scale, knob = 11 * Style.Scale, inset = (tall - knob) / 2;
            var track = new RectangleF(Width - width - left, (Height - tall) / 2, width, tall);
            var shade = (int)(27 + (255 - 27) * position);
            using (var shape = Style.Round(track, tall / 2 - 0.1f))
            {
                using (var fill = new SolidBrush(Color.FromArgb(shade, shade, shade))) graphics.FillPath(fill, shape);
                if (position < 1) using (var pen = new Pen(Color.FromArgb(122, 122, 122), Style.Scale)) graphics.DrawPath(pen, shape);
            }
            using (var fill = new SolidBrush(position > 0.5f ? Color.FromArgb(17, 17, 17) : Color.FromArgb(201, 201, 201)))
                graphics.FillEllipse(fill, track.X + inset + (width - inset * 2 - knob) * position, track.Y + inset, knob, knob);
        }
    }

    sealed class ProgressLine : Control
    {
        readonly Timer timer = new Timer { Interval = 15 };
        double shown, wanted;

        public ProgressLine()
        {
            AccessibleRole = AccessibleRole.ProgressBar;
            AccessibleName = "Progress";
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            timer.Tick += (s, e) => { shown += (wanted - shown) * 0.18; Invalidate(); };
            timer.Start();
        }

        public void Set(double value)
        {
            wanted = value;
            AccessibleDescription = $"{value:P0}";
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.Clear(Parent.BackColor);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var rail = new SolidBrush(Color.FromArgb(59, 59, 59)))
            using (var shape = Style.Round(new RectangleF(0, 0, Width - 1, Height - 1), (Height - 1) / 2f)) graphics.FillPath(rail, shape);
            var width = (float)Math.Max(Height, (Width - 1) * shown);
            using (var fill = new SolidBrush(Style.Ink))
            using (var shape = Style.Round(new RectangleF(0, 0, width, Height - 1), (Height - 1) / 2f)) graphics.FillPath(fill, shape);
        }
    }
}
