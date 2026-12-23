// DeepSeek Peak Widget — общие элементы оформления окна настроек (тёмная тема Aurora).
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;

namespace DeepSeekPeakWidget;

internal static class UiTheme
{
    public static readonly Color Bg = Color.FromArgb(0x0B, 0x10, 0x24);
    public static readonly Color BgPanel = Color.FromArgb(0x12, 0x16, 0x30);
    public static readonly Color InputBg = Color.FromArgb(0x0A, 0x0F, 0x26);
    public static readonly Color InputBorder = Color.FromArgb(38, 45, 80);
    public static readonly Color Text = Color.FromArgb(0xF7, 0xF8, 0xFF);
    public static readonly Color TextSoft = Color.FromArgb(0xD5, 0xDA, 0xF4);
    public static readonly Color TextMuted = Color.FromArgb(0x9D, 0xA6, 0xC9);
    public static readonly Color TextDim = Color.FromArgb(0x78, 0x82, 0xA8);
    public static readonly Color Accent = Color.FromArgb(0x8E, 0x7C, 0xFF);
    public static readonly Color Accent2 = Color.FromArgb(0x22, 0xD3, 0xEE);
    public static readonly Color Ok = Color.FromArgb(0x3D, 0xE0, 0xB0);
    public static readonly Color Warn = Color.FromArgb(0xFF, 0x8F, 0x5E);
    public static readonly Color Danger = Color.FromArgb(0xFF, 0x6B, 0x6B);
    public static readonly Color ErrorText = Color.FromArgb(0xFF, 0x9B, 0x8A);

    public static Color Alpha(Color c, double alpha)
        => Color.FromArgb((int)Math.Round(Math.Clamp(alpha, 0.0, 1.0) * 255.0), c.R, c.G, c.B);

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return Color.FromArgb(
            (int)Math.Round(a.A + (b.A - a.A) * t),
            (int)Math.Round(a.R + (b.R - a.R) * t),
            (int)Math.Round(a.G + (b.G - a.G) * t),
            (int)Math.Round(a.B + (b.B - a.B) * t));
    }

    public static Font Font(float px, FontStyle style = FontStyle.Regular)
        => new("Segoe UI", Math.Max(6f, px), style, GraphicsUnit.Pixel);

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        if (r.Width <= 0 || r.Height <= 0)
        {
            path.AddRectangle(r);
            return path;
        }
        if (radius <= 0.01f)
        {
            path.AddRectangle(r);
            return path;
        }
        var d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRound(Graphics g, Color color, RectangleF rect, float radius)
    {
        using var path = RoundRect(rect, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRound(Graphics g, Color color, RectangleF rect, float radius, float width = 1f)
    {
        using var path = RoundRect(rect, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }
}

internal static class AppIcon
{
    private static Icon? _icon;

    public static Icon Load()
    {
        if (_icon is not null) return _icon;
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DeepSeekPeakWidget.icon.ico");
            if (stream is not null)
            {
                _icon = new Icon(stream);
                return _icon;
            }
        }
        catch (Exception)
        {
            // fallback ниже
        }
        try
        {
            var path = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(path))
            {
                var extracted = Icon.ExtractAssociatedIcon(path);
                if (extracted is not null)
                {
                    _icon = extracted;
                    return _icon;
                }
            }
        }
        catch (Exception)
        {
            // fallback ниже
        }
        _icon = (Icon)SystemIcons.Application.Clone();
        return _icon;
    }
}

internal enum ButtonKind
{
    Primary,
    Ghost,
    Danger,
}

internal sealed class FlatButton : Button
{
    private bool _hover;
    private bool _down;

    public ButtonKind Kind { get; set; } = ButtonKind.Ghost;

    public FlatButton(string text, ButtonKind kind = ButtonKind.Ghost)
    {
        Text = text;
        Kind = kind;
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Color.Transparent;
        ForeColor = UiTheme.Text;
        Font = UiTheme.Font(12.5f, FontStyle.Bold);
        Cursor = Cursors.Hand;
        TabStop = true;
        UseVisualStyleBackColor = false;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        _down = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        if (mevent.Button == MouseButtons.Left) _down = true;
        Invalidate();
        base.OnMouseDown(mevent);
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        _down = false;
        Invalidate();
        base.OnMouseUp(mevent);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        if (rect.Width <= 1f || rect.Height <= 1f) return;

        Color fill, border, text;
        switch (Kind)
        {
            case ButtonKind.Primary:
                fill = _down ? UiTheme.Mix(UiTheme.Accent, Color.Black, 0.18) : _hover ? UiTheme.Mix(UiTheme.Accent, Color.White, 0.14) : UiTheme.Accent;
                border = UiTheme.Alpha(Color.White, 0.22);
                text = Color.White;
                break;
            case ButtonKind.Danger:
                fill = UiTheme.Alpha(UiTheme.Danger, _down ? 0.28 : _hover ? 0.22 : 0.14);
                border = UiTheme.Alpha(UiTheme.Danger, _hover ? 0.62 : 0.45);
                text = UiTheme.ErrorText;
                break;
            default:
                fill = UiTheme.Alpha(Color.White, _down ? 0.15 : _hover ? 0.11 : 0.06);
                border = UiTheme.Alpha(Color.White, _hover ? 0.22 : 0.14);
                text = UiTheme.TextSoft;
                break;
        }

        if (!Enabled)
        {
            fill = UiTheme.Alpha(fill, 0.45);
            border = UiTheme.Alpha(border, 0.45);
            text = UiTheme.Alpha(text, 0.5);
        }

        UiTheme.FillRound(g, fill, rect, 10f);
        UiTheme.DrawRound(g, border, rect, 10f, 1f);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            Rectangle.Round(rect),
            text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }
}

internal sealed class DarkComboBox : ComboBox
{
    public DarkComboBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        ItemHeight = 24;
        BackColor = UiTheme.InputBg;
        ForeColor = UiTheme.Text;
        Font = UiTheme.Font(13f);
        IntegralHeight = false;
        DropDownHeight = 280;
        Cursor = Cursors.Hand;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var g = e.Graphics;
        var selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        var bg = selected ? UiTheme.Mix(UiTheme.InputBg, UiTheme.Accent, 0.35) : UiTheme.InputBg;
        using (var brush = new SolidBrush(bg))
            g.FillRectangle(brush, e.Bounds);
        var text = GetItemText(Items[e.Index]);
        TextRenderer.DrawText(
            g,
            text,
            Font,
            new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height),
            UiTheme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

internal sealed class SettingCheck : Control
{
    private bool _checked;
    private bool _hover;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
        }
    }

    public string Title { get; set; } = "";
    public string Hint { get; set; } = "";
    public event EventHandler? CheckedChanged;

    public SettingCheck(string title, string hint = "")
    {
        Title = title;
        Hint = hint;
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = UiTheme.BgPanel;
        Cursor = Cursors.Hand;
        TabStop = true;
        Height = string.IsNullOrEmpty(hint) ? 28 : 42;
    }

    public void SetCheckedSilently(bool value)
    {
        _checked = value;
        Invalidate();
    }

    public void Toggle()
    {
        Checked = !Checked;
        CheckedChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnClick(EventArgs e)
    {
        Toggle();
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
        {
            Toggle();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);

        var box = new RectangleF(0.5f, 3.5f, 17f, 17f);
        var boxFill = _checked
            ? (_hover ? UiTheme.Mix(UiTheme.Accent, Color.White, 0.12) : UiTheme.Accent)
            : UiTheme.Alpha(Color.White, _hover ? 0.10 : 0.05);
        var boxBorder = _checked ? UiTheme.Accent : UiTheme.Alpha(Color.White, _hover ? 0.32 : 0.20);
        UiTheme.FillRound(g, boxFill, box, 4f);
        UiTheme.DrawRound(g, boxBorder, box, 4f, Focused ? 1.8f : 1.1f);

        if (_checked)
        {
            using var pen = new Pen(Color.White, 1.8f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            g.DrawLines(pen, new[]
            {
                new PointF(4.6f, 12.2f),
                new PointF(8.0f, 15.5f),
                new PointF(13.8f, 8.6f),
            });
        }

        using var titleFont = UiTheme.Font(12.5f, FontStyle.Bold);
        var titleColor = Enabled ? UiTheme.Text : UiTheme.TextDim;
        TextRenderer.DrawText(
            g, Title, titleFont,
            new Rectangle(26, 1, Math.Max(10, Width - 26), 20),
            titleColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (!string.IsNullOrEmpty(Hint))
        {
            using var hintFont = UiTheme.Font(10.8f);
            TextRenderer.DrawText(
                g, Hint, hintFont,
                new Rectangle(26, 21, Math.Max(10, Width - 26), 19),
                UiTheme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

internal sealed class DarkSlider : Control
{
    private bool _dragging;

    public int Minimum { get; set; } = 45;
    public int Maximum { get; set; } = 100;
    public int Value { get; private set; } = 100;
    public event EventHandler? ValueChanged;

    public DarkSlider()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = UiTheme.BgPanel;
        Height = 28;
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    public void SetValueSilently(int value)
    {
        Value = Math.Clamp(value, Minimum, Maximum);
        Invalidate();
    }

    private void SetFromX(int x)
    {
        const float pad = 10f;
        var usable = Math.Max(1f, Width - pad * 2f);
        var t = Math.Clamp((x - pad) / usable, 0f, 1f);
        var next = (int)Math.Round(Minimum + t * (Maximum - Minimum));
        next = Math.Clamp(next, Minimum, Maximum);
        if (next == Value) return;
        Value = next;
        Invalidate();
        ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _dragging = true;
            Capture = true;
            Focus();
            SetFromX(e.X);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging) SetFromX(e.X);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_dragging)
        {
            _dragging = false;
            Capture = false;
        }
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var next = Value;
        var step = e.Shift ? 5 : 1;
        switch (e.KeyCode)
        {
            case Keys.Left: next -= step; break;
            case Keys.Right: next += step; break;
            case Keys.PageDown: next -= 5; break;
            case Keys.PageUp: next += 5; break;
            case Keys.Home: next = Minimum; break;
            case Keys.End: next = Maximum; break;
            default:
                base.OnKeyDown(e);
                return;
        }
        next = Math.Clamp(next, Minimum, Maximum);
        if (next != Value)
        {
            Value = next;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
        e.Handled = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);

        const float pad = 10f;
        var trackW = Math.Max(2f, Width - pad * 2f);
        var trackRect = new RectangleF(pad, Height / 2f - 3f, trackW, 6f);
        UiTheme.FillRound(g, UiTheme.Alpha(Color.White, 0.10), trackRect, 3f);

        var range = Math.Max(1, Maximum - Minimum);
        var t = Math.Clamp((Value - Minimum) / (float)range, 0f, 1f);
        var fillW = Math.Max(6f, trackW * t);
        var fillRect = new RectangleF(pad, trackRect.Y, fillW, trackRect.Height);
        using (var path = UiTheme.RoundRect(fillRect, 3f))
        using (var lg = new LinearGradientBrush(
            new RectangleF(pad - 1f, trackRect.Y - 1f, trackW + 2f, trackRect.Height + 2f),
            UiTheme.Accent,
            UiTheme.Accent2,
            LinearGradientMode.Horizontal))
        {
            g.FillPath(lg, path);
        }

        var thumbX = pad + trackW * t;
        var thumb = new RectangleF(thumbX - 8f, Height / 2f - 8f, 16f, 16f);
        if (_dragging || Focused)
            UiTheme.FillRound(g, UiTheme.Alpha(UiTheme.Accent, 0.35), new RectangleF(thumb.X - 3f, thumb.Y - 3f, 22f, 22f), 11f);
        using (var shadow = new SolidBrush(UiTheme.Alpha(Color.Black, 0.35)))
            g.FillEllipse(shadow, new RectangleF(thumb.X, thumb.Y + 1.5f, thumb.Width, thumb.Height));
        using (var thumbBrush = new SolidBrush(Color.FromArgb(0xF7, 0xF8, 0xFF)))
            g.FillEllipse(thumbBrush, thumb);
        using (var border = new Pen(UiTheme.Alpha(UiTheme.Accent, 0.75), 1.4f))
            g.DrawEllipse(border, thumb);
    }
}

internal sealed class DayToggle : Control
{
    private bool _checked;
    private bool _hover;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
        }
    }

    public event EventHandler? CheckedChanged;

    public DayToggle()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = UiTheme.BgPanel;
        Height = 32;
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    public void SetCheckedSilently(bool value)
    {
        _checked = value;
        Invalidate();
    }

    protected override void OnClick(EventArgs e)
    {
        _checked = !_checked;
        Invalidate();
        CheckedChanged?.Invoke(this, EventArgs.Empty);
        base.OnClick(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
        {
            _checked = !_checked;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        if (rect.Width <= 1 || rect.Height <= 1) return;
        Color fill, border, text;
        if (_checked)
        {
            fill = UiTheme.Alpha(UiTheme.Accent, _hover ? 0.30 : 0.22);
            border = Focused ? UiTheme.Mix(UiTheme.Accent, Color.White, 0.3) : UiTheme.Accent;
            text = UiTheme.Text;
        }
        else
        {
            fill = UiTheme.Alpha(Color.White, _hover ? 0.08 : 0.045);
            border = Focused ? UiTheme.Alpha(UiTheme.Accent, 0.65) : UiTheme.Alpha(Color.White, 0.12);
            text = UiTheme.TextMuted;
        }
        UiTheme.FillRound(g, fill, rect, 8f);
        UiTheme.DrawRound(g, border, rect, 8f, 1f);
        using var font = UiTheme.Font(11.5f, FontStyle.Bold);
        TextRenderer.DrawText(
            g, Text, font, Rectangle.Round(rect), text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}

internal sealed class CardPanel : Panel
{
    public CardPanel()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Фон рисует родительская форма (градиент); панель рисуется в OnPaint.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
        if (rect.Width <= 1 || rect.Height <= 1) return;
        UiTheme.FillRound(g, UiTheme.BgPanel, rect, 16f);
        UiTheme.DrawRound(g, UiTheme.InputBorder, rect, 16f, 1f);
        // Тонкий блик сверху.
        using var path = UiTheme.RoundRect(new RectangleF(1.5f, 1.5f, Width - 3f, Math.Min(48f, Height - 3f)), 15f);
        using var sheen = new LinearGradientBrush(
            new RectangleF(1f, 1f, Width - 2f, Math.Max(2f, Math.Min(64f, Height - 2f))),
            UiTheme.Alpha(Color.White, 0.05),
            UiTheme.Alpha(Color.White, 0f),
            LinearGradientMode.Vertical);
        g.FillPath(sheen, path);
    }
}

internal sealed class SettingsHeader : Control
{
    public SettingsHeader()
    {
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 64;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        var logo = new RectangleF(0f, 2f, 42f, 42f);
        using (var path = UiTheme.RoundRect(logo, 12f))
        using (var lg = new LinearGradientBrush(logo, UiTheme.Accent, UiTheme.Accent2, 45f))
        {
            var blend = new ColorBlend
            {
                Colors = new[] { Color.FromArgb(0x8E, 0x7C, 0xFF), Color.FromArgb(0x5B, 0x8C, 0xFF), Color.FromArgb(0x22, 0xD3, 0xEE) },
                Positions = new[] { 0f, 0.55f, 1f },
            };
            lg.InterpolationColors = blend;
            g.FillPath(lg, path);
            g.SetClip(path);
            using (var sheen = new LinearGradientBrush(logo, UiTheme.Alpha(Color.White, 0.30), UiTheme.Alpha(Color.White, 0f), 45f))
                g.FillRectangle(sheen, logo);
            // Искра (как в SVG-логотипе виджета, viewBox 38×38).
            float sx = logo.X + logo.Width / 38f;
            float sy = logo.Y + logo.Height / 38f;
            var star = new[]
            {
                new PointF(sx * 17.10f, sy * 7.41f),
                new PointF(sx * 18.77f, sy * 14.67f),
                new PointF(sx * 26.03f, sy * 16.34f),
                new PointF(sx * 18.77f, sy * 18.01f),
                new PointF(sx * 17.10f, sy * 25.27f),
                new PointF(sx * 15.43f, sy * 18.01f),
                new PointF(sx * 8.17f, sy * 16.34f),
                new PointF(sx * 15.43f, sy * 14.67f),
            };
            using (var starBrush = new SolidBrush(UiTheme.Alpha(Color.White, 0.97)))
                g.FillPolygon(starBrush, star);
            using (var dotBrush = new SolidBrush(UiTheme.Alpha(Color.White, 0.92)))
                g.FillEllipse(dotBrush, sx * 26.98f - sx * 2.09f, sy * 26.22f - sy * 2.09f, sx * 4.18f, sy * 4.18f);
            g.ResetClip();
            using var border = new Pen(UiTheme.Alpha(Color.White, 0.32), 1f);
            g.DrawPath(border, path);
        }

        using var titleFont = UiTheme.Font(21f, FontStyle.Bold);
        using var subFont = UiTheme.Font(12f);
        TextRenderer.DrawText(
            g, "Настройки виджета", titleFont,
            new Rectangle(56, 0, Math.Max(10, Width - 56), 26),
            UiTheme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(
            g, $"DeepSeek Peak Widget · {AppInfo.Version}", subFont,
            new Rectangle(57, 25, Math.Max(10, Width - 57), 20),
            UiTheme.TextMuted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

internal sealed class SettingsFooter : Control
{
    private Rectangle _linkRect;
    private bool _linkHover;
    private readonly Action _openSite;

    public SettingsFooter(Action openSite)
    {
        _openSite = openSite;
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);
        BackColor = Color.Transparent;
        Height = 46;
        Cursor = Cursors.Default;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var over = _linkRect.Contains(e.Location);
        if (over != _linkHover)
        {
            _linkHover = over;
            Cursor = over ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_linkHover)
        {
            _linkHover = false;
            Cursor = Cursors.Default;
            Invalidate();
        }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && _linkRect.Contains(e.Location))
            _openSite();
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var font = UiTheme.Font(11.5f);
        using var linkFont = UiTheme.Font(11.5f, FontStyle.Bold);
        g.DrawLine(new Pen(UiTheme.Alpha(Color.White, 0.08f), 1f), 0, 3, Width, 3);

        var line1 = $"DeepSeek Peak Widget · версия {AppInfo.Version}";
        TextRenderer.DrawText(g, line1, font, new Rectangle(0, 8, Width, 18), UiTheme.TextDim,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        const string prefix = "Разработчик: ";
        const string link = AppInfo.SiteHost;
        var prefixSize = TextRenderer.MeasureText(g, prefix, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        var linkSize = TextRenderer.MeasureText(g, link, linkFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        var y2 = 27;
        TextRenderer.DrawText(g, prefix, font, new Point(0, y2), UiTheme.TextDim, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var lx = prefixSize.Width + 1;
        _linkRect = new Rectangle(lx, y2 - 1, linkSize.Width + 2, linkSize.Height + 2);
        var linkColor = _linkHover ? UiTheme.Mix(UiTheme.Accent, Color.White, 0.30) : UiTheme.Accent;
        TextRenderer.DrawText(g, link, linkFont, new Point(lx, y2), linkColor, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        if (_linkHover)
        {
            using var underline = new Pen(linkColor, 1f);
            g.DrawLine(underline, lx, y2 + linkSize.Height, lx + linkSize.Width, y2 + linkSize.Height);
        }
    }
}
