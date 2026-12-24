using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace Gamut;

public sealed record TrayConfig(string Id, string Name);

public sealed record TrayState(string Status, bool ColorOn, bool CrosshairOn, int Saturation, string LoadedId, TrayConfig[] Configs, Color Accent, bool Animate, UpdateState Update);

public sealed class TrayMenu : Form
{
    const int LogicalWidth = 284, Edge = 6, MaxConfigs = 6;
    static readonly Color Back = Color.FromArgb(27, 27, 27);

    readonly System.Windows.Forms.Timer animation = new() { Interval = 10 };
    readonly System.Windows.Forms.Timer watcher = new() { Interval = 60 };
    readonly float scale;
    readonly bool animate;
    readonly TrayHeader header;
    readonly TraySlider saturation;
    readonly TrayAction update;
    DateTime opened;
    Point resting;
    bool closing;
    int height;

    public bool ShowFocus { get; private set; }

    public event Action<bool>? ColorChanged;
    public event Action<bool>? CrosshairChanged;
    public event Action<int>? SaturationChanged;
    public event Action<string>? ConfigChosen;
    public event Action? OpenChosen, UpdateChosen, RestartChosen, QuitChosen;

    public TrayMenu(TrayState state, Point cursor)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Back;
        Text = "Gamut menu";
        AccessibleRole = AccessibleRole.MenuPopup;
        animate = state.Animate;
        Location = cursor;
        CreateHandle();
        scale = DeviceDpi / 96f;
        height = Px(Edge);

        header = new TrayHeader(state.Status);
        Add(header, 50);
        var color = new TrayToggle(DrawContrast, "Color", state.ColorOn, state.Accent);
        saturation = new TraySlider("Saturation", state.Saturation, state.Accent) { Enabled = state.ColorOn };
        color.Changed += on => { saturation.Enabled = on; ColorChanged?.Invoke(on); };
        saturation.Changed += value => SaturationChanged?.Invoke(value);
        Add(color, 36);
        Add(saturation, 50);
        var crosshair = new TrayToggle(DrawCrosshair, "Crosshair", state.CrosshairOn, state.Accent);
        crosshair.Changed += on => CrosshairChanged?.Invoke(on);
        Add(crosshair, 36);

        AddDivider();
        Add(new TrayLabel("Loaded config"), 26);
        var shown = state.Configs.OrderByDescending(c => c.Id == state.LoadedId).Take(MaxConfigs).Select(c => c.Id).ToHashSet();
        var choices = new List<TrayChoice>();
        foreach (var config in state.Configs.Where(c => shown.Contains(c.Id)))
        {
            var choice = new TrayChoice(config.Name, config.Id == state.LoadedId, state.Accent);
            choice.Click += (_, _) =>
            {
                foreach (var other in choices) other.Selected = other == choice;
                ConfigChosen?.Invoke(config.Id);
            };
            choices.Add(choice);
            Add(choice, 32);
        }
        if (state.Configs.Length > MaxConfigs) AddAction("\uE712", "More configs", () => OpenChosen?.Invoke());

        AddDivider();
        AddAction("\uE8A7", "Open Gamut", () => OpenChosen?.Invoke());
        update = new TrayAction("\uE896", state.Update.Phase is "current" or "failed" ? "Check for updates" : UpdateText(state.Update));
        update.Click += (_, _) => UpdateChosen?.Invoke();
        Add(update, 34);
        AddAction("\uE72C", "Restart Gamut", () => RestartChosen?.Invoke());
        AddAction("\uE7E8", "Quit and restore display", () => QuitChosen?.Invoke());

        ClientSize = new Size(Px(LogicalWidth), height + Px(Edge));
        var area = Screen.FromPoint(cursor).WorkingArea;
        resting = new Point(
            Math.Clamp(cursor.X - Width / 2, area.Left + Px(8), Math.Max(area.Left + Px(8), area.Right - Width - Px(8))),
            Math.Clamp(cursor.Y - Height - Px(8), area.Top + Px(8), Math.Max(area.Top + Px(8), area.Bottom - Height - Px(8))));
        Location = resting;
        watcher.Tick += (_, _) =>
        {
            var pressed = Native.GetAsyncKeyState(1) < 0 || Native.GetAsyncKeyState(2) < 0;
            if (pressed && !Capture && !Bounds.Contains(Cursor.Position) && !Controls.Cast<Control>().Any(c => c.Capture)) Dismiss();
        };
        animation.Tick += (_, _) => Animate();
    }

    public void ShowLoaded(string status, int level)
    {
        header.Show(status);
        saturation.Show(level);
    }

    static string UpdateText(UpdateState state) => state.Phase switch
    {
        "checking" => "Checking for updates",
        "current" => "Gamut is up to date",
        "available" => state.Error is null ? $"Update to {state.Version}" : "Update failed. Try again",
        "downloading" => $"Downloading {state.Share:P0}",
        "installing" => $"Installing {state.Version}",
        "failed" => "No connection. Try again",
        _ => "Check for updates"
    };

    public void ShowUpdate(UpdateState state) => update.Rename(UpdateText(state));

    int Px(int value) => (int)Math.Round(value * scale);

    static void DrawContrast(Graphics graphics, Pen pen, RectangleF box)
    {
        graphics.DrawEllipse(pen, box);
        using var fill = new SolidBrush(pen.Color);
        graphics.FillPie(fill, box.X, box.Y, box.Width, box.Height, -90, 180);
    }

    static void DrawCrosshair(Graphics graphics, Pen pen, RectangleF box)
    {
        graphics.DrawEllipse(pen, box);
        float x = box.X + box.Width / 2, y = box.Y + box.Height / 2, tick = box.Width * 0.28f;
        graphics.DrawLine(pen, x, box.Y, x, box.Y + tick);
        graphics.DrawLine(pen, x, box.Bottom, x, box.Bottom - tick);
        graphics.DrawLine(pen, box.X, y, box.X + tick, y);
        graphics.DrawLine(pen, box.Right, y, box.Right - tick, y);
    }

    void Add(TrayItem item, int logicalHeight)
    {
        item.Scaling = scale;
        item.SetBounds(Px(Edge), height, Px(LogicalWidth - Edge * 2), Px(logicalHeight));
        height += item.Height;
        Controls.Add(item);
    }

    void AddAction(string glyph, string text, Action run)
    {
        var action = new TrayAction(glyph, text);
        action.Click += (_, _) => { Dismiss(); run(); };
        Add(action, 34);
    }

    void AddDivider()
    {
        height += Px(5);
        Controls.Add(new Panel { BackColor = Color.FromArgb(52, 52, 52), Bounds = new Rectangle(Px(Edge + 10), height, Px(LogicalWidth - Edge * 2 - 20), Math.Max(1, Px(1))) });
        height += Px(6);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= 0x80;
            parameters.ClassStyle |= 0x20000;
            return parameters;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var round = 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
        var border = 0x00484848;
        Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
    }

    public void Popup()
    {
        if (animate) { Opacity = 0; Location = new Point(resting.X, resting.Y + Px(8)); }
        opened = DateTime.UtcNow;
        Show();
        Native.SetForegroundWindow(Handle);
        Activate();
        ActiveControl = null;
        if (animate) animation.Start();
        watcher.Start();
    }

    void Animate()
    {
        var progress = Math.Min(1, (DateTime.UtcNow - opened).TotalMilliseconds / 130);
        var eased = 1 - Math.Pow(1 - progress, 3);
        Opacity = eased;
        Location = new Point(resting.X, resting.Y + (int)((1 - eased) * Px(8)));
        if (progress >= 1) animation.Stop();
    }

    public void Dismiss()
    {
        if (closing) return;
        closing = true;
        animation.Stop();
        watcher.Stop();
        Hide();
        BeginInvoke(Close);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Dismiss();
    }

    protected override bool ProcessDialogKey(Keys key)
    {
        if (key == Keys.Escape) { Dismiss(); return true; }
        if (key is Keys.Down or Keys.Up or Keys.Tab or (Keys.Tab | Keys.Shift))
        {
            ShowFocus = true;
            SelectNextControl(ActiveControl, key is Keys.Down or Keys.Tab, true, true, true);
            ActiveControl?.Invalidate();
            return true;
        }
        return base.ProcessDialogKey(key);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { animation.Dispose(); watcher.Dispose(); }
        base.Dispose(disposing);
    }
}

public abstract class TrayItem : Control
{
    protected static readonly Color Ink = Color.FromArgb(244, 244, 244), Quiet = Color.FromArgb(160, 160, 160), Faint = Color.FromArgb(90, 90, 90);
    static readonly string TextFamily = Pick("Segoe UI Variable Text", "Segoe UI");
    static readonly string IconFamily = Pick("Segoe Fluent Icons", "Segoe MDL2 Assets");

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public float Scaling { get; set; } = 1;
    protected bool Hovered { get; private set; }
    protected bool Pressed { get; private set; }

    protected TrayItem(string name, bool interactive = true)
    {
        AccessibleName = name;
        TabStop = interactive;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, interactive);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        BackColor = Color.FromArgb(27, 27, 27);
    }

    static string Pick(string wanted, string fallback)
    {
        using var installed = new InstalledFontCollection();
        return installed.Families.Any(f => f.Name == wanted) ? wanted : fallback;
    }

    protected int Px(float value) => (int)Math.Round(value * Scaling);

    protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hovered = Pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override bool IsInputKey(Keys key) => key == Keys.Enter || base.IsInputKey(key);

    protected static GraphicsPath Round(RectangleF box, float radius)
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

    protected void PaintSurface(Graphics graphics)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var box = new RectangleF(1, 1, Width - 2, Height - 2);
        using var shape = Round(box, Px(5));
        if (Hovered && Enabled)
        {
            using var fill = new SolidBrush(Pressed ? Color.FromArgb(54, 54, 54) : Color.FromArgb(43, 43, 43));
            graphics.FillPath(fill, shape);
        }
        if (Focused && FindForm() is TrayMenu { ShowFocus: true })
        {
            using var ring = new Pen(Color.FromArgb(116, 179, 240), Math.Max(1.5f, Scaling * 1.5f));
            graphics.DrawPath(ring, shape);
        }
    }

    protected void Write(Graphics graphics, string text, Color color, int left, int top, int width, int height, float size = 13, bool strong = false, bool right = false)
    {
        using var font = new Font(TextFamily, size * Scaling, strong ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | (right ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(graphics, text, font, new Rectangle(left, top, width, height), color, flags);
    }

    protected void Icon(Graphics graphics, string glyph, Color color)
    {
        using var font = new Font(IconFamily, 15 * Scaling, GraphicsUnit.Pixel);
        TextRenderer.DrawText(graphics, glyph, font, new Rectangle(Px(8), 0, Px(22), Height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
    }
}

public sealed class TrayHeader(string text) : TrayItem($"Gamut. {text}", false)
{
    string status = text;

    public void Show(string next)
    {
        status = next;
        AccessibleName = $"Gamut. {next}";
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var unit = Scaling * 22 / 32f;
        var origin = new PointF(Px(9), (Height - 22 * Scaling) / 2);
        using var pen = new Pen(Ink, 3 * unit) { LineJoin = LineJoin.Round };
        graphics.DrawPolygon(pen, new PointF[] { new(origin.X + 16 * unit, origin.Y + 5 * unit), new(origin.X + 28 * unit, origin.Y + 26 * unit), new(origin.X + 4 * unit, origin.Y + 26 * unit) });
        using var fill = new SolidBrush(Ink);
        graphics.FillEllipse(fill, origin.X + 12.8f * unit, origin.Y + 15.4f * unit, 6.4f * unit, 6.4f * unit);
        Write(graphics, "Gamut", Ink, Px(42), Px(6), Width - Px(52), Px(20), 14, true);
        Write(graphics, status, Quiet, Px(42), Px(25), Width - Px(52), Px(18), 12);
    }
}

public sealed class TrayLabel(string text) : TrayItem(text, false)
{
    protected override void OnPaint(PaintEventArgs e) => Write(e.Graphics, AccessibleName!, Quiet, Px(10), 0, Width - Px(20), Height, 12);
}

public sealed class TrayAction : TrayItem
{
    readonly string glyph;
    public TrayAction(string glyph, string text) : base(text) { this.glyph = glyph; AccessibleRole = AccessibleRole.MenuItem; }

    public void Rename(string text)
    {
        AccessibleName = text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PaintSurface(e.Graphics);
        Icon(e.Graphics, glyph, Ink);
        Write(e.Graphics, AccessibleName!, Ink, Px(42), 0, Width - Px(52), Height);
    }
}

public sealed class TrayChoice : TrayItem
{
    readonly Color accent;
    bool selected;

    public TrayChoice(string text, bool selected, Color accent) : base(text)
    {
        this.accent = accent;
        AccessibleRole = AccessibleRole.RadioButton;
        Selected = selected;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => selected;
        set { selected = value; AccessibleDescription = value ? "Loaded" : ""; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PaintSurface(e.Graphics);
        var size = 14 * Scaling;
        var box = new RectangleF(Px(19) - size / 2, (Height - size) / 2, size, size);
        using var ring = new Pen(selected ? accent : Color.FromArgb(120, 120, 120), 1.4f * Scaling);
        e.Graphics.DrawEllipse(ring, box);
        if (selected)
        {
            using var dot = new SolidBrush(accent);
            box.Inflate(-3.5f * Scaling, -3.5f * Scaling);
            e.Graphics.FillEllipse(dot, box);
        }
        Write(e.Graphics, AccessibleName!, selected ? Ink : Color.FromArgb(200, 200, 200), Px(42), 0, Width - Px(52), Height, strong: selected);
    }
}

public sealed class TrayToggle : TrayItem
{
    readonly Action<Graphics, Pen, RectangleF> draw;
    readonly Color accent;
    bool on;
    public event Action<bool>? Changed;

    public TrayToggle(Action<Graphics, Pen, RectangleF> draw, string text, bool on, Color accent) : base(text)
    {
        (this.draw, this.on, this.accent) = (draw, on, accent);
        AccessibleRole = AccessibleRole.CheckButton;
        AccessibleDescription = on ? "On" : "Off";
    }

    protected override void OnClick(EventArgs e)
    {
        on = !on;
        AccessibleDescription = on ? "On" : "Off";
        Invalidate();
        Changed?.Invoke(on);
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        PaintSurface(graphics);
        using var line = new Pen(Ink, 1.5f * Scaling);
        var art = 14 * Scaling;
        draw(graphics, line, new RectangleF(Px(19) - art / 2, (Height - art) / 2, art, art));
        Write(graphics, AccessibleName!, Ink, Px(42), 0, Width - Px(100), Height);
        float width = 36 * Scaling, tall = 19 * Scaling;
        var track = new RectangleF(Width - Px(10) - width, (Height - tall) / 2, width, tall);
        using var shape = Round(track, tall / 2 - 0.1f);
        var knob = 11 * Scaling;
        var inset = (tall - knob) / 2;
        if (on)
        {
            using var fill = new SolidBrush(accent);
            graphics.FillPath(fill, shape);
        }
        else
        {
            using var edge = new Pen(Color.FromArgb(122, 122, 122), Scaling);
            graphics.DrawPath(edge, shape);
        }
        using var ink = new SolidBrush(on ? (accent.GetBrightness() > 0.45 ? Color.FromArgb(17, 17, 17) : Color.White) : Color.FromArgb(201, 201, 201));
        graphics.FillEllipse(ink, on ? track.Right - inset - knob : track.X + inset, track.Y + inset, knob, knob);
    }
}

public sealed class TraySlider : TrayItem
{
    const int Neutral = 50, Most = 200;
    readonly Color accent;
    int value;
    bool dragging;
    public event Action<int>? Changed;

    public TraySlider(string text, int value, Color accent) : base(text)
    {
        (this.value, this.accent) = (value, accent);
        AccessibleRole = AccessibleRole.Slider;
        AccessibleDescription = Label;
    }

    public void Show(int next)
    {
        value = next;
        AccessibleDescription = Label;
        Invalidate();
    }

    string Label => value == 50 ? "0" : $"{(value > 50 ? "+" : "")}{(value - 50) * 2}";
    float RailLeft => Px(43);
    float RailWidth => Width - RailLeft - Px(17);

    void Set(int next)
    {
        next = Math.Clamp(next, 0, Most);
        if (next == value) return;
        value = next;
        AccessibleDescription = Label;
        Invalidate();
        Changed?.Invoke(value);
    }

    void Follow(int x) => Set((int)Math.Round((x - RailLeft) / RailWidth * Most));

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { dragging = true; Follow(e.X); } }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) Follow(e.X); }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
    protected override void OnMouseCaptureChanged(EventArgs e) { dragging = Capture && dragging; Invalidate(); base.OnMouseCaptureChanged(e); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Set(value + Math.Sign(e.Delta) * 2); }
    protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right || base.IsInputKey(key);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Right) Set(value + 1);
        else if (e.KeyCode == Keys.Left) Set(value - 1);
        else base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (Focused) PaintSurface(graphics);
        var ink = Enabled ? Ink : Faint;
        Write(graphics, AccessibleName!, ink, Px(42), Px(4), Width - Px(110), Px(20));
        Write(graphics, Label, Enabled ? Quiet : Faint, Width - Px(70), Px(4), Px(60), Px(20), right: true);
        var y = Px(35);
        var middle = RailLeft + RailWidth * Neutral / Most;
        var place = RailLeft + RailWidth * value / Most;
        using var rail = new Pen(Color.FromArgb(62, 62, 62), 4 * Scaling) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        graphics.DrawLine(rail, RailLeft, y, RailLeft + RailWidth, y);
        using var fill = new Pen(Enabled ? accent : Faint, 4 * Scaling);
        graphics.DrawLine(fill, middle, y, place, y);
        var knob = (dragging ? 16 : 13) * Scaling;
        using var gap = new SolidBrush(BackColor);
        graphics.FillEllipse(gap, place - knob / 2 - 2 * Scaling, y - knob / 2 - 2 * Scaling, knob + 4 * Scaling, knob + 4 * Scaling);
        using var thumb = new SolidBrush(Enabled ? accent : Faint);
        graphics.FillEllipse(thumb, place - knob / 2, y - knob / 2, knob, knob);
    }
}
