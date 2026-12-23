// DeepSeek Peak Widget — окно виджета (WinForms, по-пиксельная прозрачность через UpdateLayeredWindow).
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace DeepSeekPeakWidget;

internal sealed class WidgetForm : Form
{
    private const float Pad = 16f;

    private static readonly StringFormat Tf = new(StringFormat.GenericTypographic)
    {
        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces,
        Trimming = StringTrimming.None,
    };

    private readonly AppController _controller;
    private AppConfig _cfg;
    private PeakState? _state;
    private DisplayModel? _disp;
    private BalanceState _balance = new() { Status = "no_key" };

    private float _scale = 1f;
    private int _pixelW;
    private int _pixelH;
    private int _left;
    private int _top;
    private bool _initialized;
    private bool _allowClose;

    private bool _dragging;
    private bool _dragMoved;
    private bool _mouseDownOnGear;
    private Point _dragStartScreen;
    private int _dragStartLeft;
    private int _dragStartTop;

    private bool _gearHover;
    private RectangleF _gearRect = RectangleF.Empty;
    private string _lastSignature = "";

    public WidgetForm(AppController controller, AppConfig cfg)
    {
        _controller = controller;
        _cfg = cfg.Clone();

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;
        MinimizeBox = false;
        MaximizeBox = false;
        ControlBox = false;
        Text = AppInfo.Name;
        Icon = AppIcon.Load();
        BackColor = Color.Black;
        DoubleBuffered = true;
        SetStyle(
            ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer,
            true);

        // Создаём дескриптор сразу: применяются CreateParams (WS_EX_LAYERED) и DPI.
        _ = Handle;
        _scale = Math.Max(1f, DeviceDpi / 96f);
        TopMost = _cfg.AlwaysOnTop;
        DpiChanged += (_, e) =>
        {
            _scale = Math.Max(1f, e.DeviceDpiNew / 96f);
            _lastSignature = "";
            if (_initialized) RenderNow(true);
        };
    }

    public bool ShowWithoutActivationOverride => true;
    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.Style = Win32.WS_POPUP;
            cp.ExStyle |= Win32.WS_EX_LAYERED | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Win32.WM_MOUSEACTIVATE)
        {
            m.Result = (IntPtr)Win32.MA_NOACTIVATE;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    // ------------------------------------------------------------------
    // Обновление данных
    // ------------------------------------------------------------------

    public void UpdateView(PeakState state, DisplayModel disp, BalanceState balance, AppConfig cfg)
    {
        _state = state;
        _disp = disp;
        _balance = balance;
        _cfg = cfg.Clone();
        TopMost = cfg.AlwaysOnTop;

        var sig = ComputeSignature(state, disp, balance, cfg);
        if (sig == _lastSignature && _initialized) return;
        _lastSignature = sig;
        RenderNow(false);
    }

    public void ApplyConfig(AppConfig cfg, bool reposition)
    {
        _cfg = cfg.Clone();
        TopMost = cfg.AlwaysOnTop;
        _lastSignature = "";
        if (_initialized && _state is not null && _disp is not null)
            RenderNow(reposition);
    }

    private static string ComputeSignature(PeakState st, DisplayModel disp, BalanceState bal, AppConfig cfg)
    {
        var sb = new StringBuilder(256);
        sb.Append(cfg.Theme).Append('|').Append(cfg.Scale).Append('|')
          .Append(cfg.ShowSeconds ? '1' : '0').Append(cfg.ShowTimeline ? '1' : '0')
          .Append(cfg.ShowBalance ? '1' : '0').Append('|')
          .Append(cfg.Timezone).Append('|').Append(cfg.Position).Append('|')
          .Append(cfg.Margin).Append('|').Append(cfg.Opacity).Append('|')
          .Append(cfg.AlwaysOnTop ? '1' : '0').Append('|')
          .Append(string.Join(",", cfg.Windows)).Append('|')
          .Append(string.Join(",", cfg.Days)).Append('|')
          .Append(cfg.HonorCnHolidays ? '1' : '0').Append('#');

        sb.Append(st.IsPeak ? '1' : '0').Append(st.Disabled ? '1' : '0')
          .Append(st.RemainingSeconds).Append('|').Append(st.TodayHasPeak ? '1' : '0').Append('#');
        sb.Append(disp.TimeText).Append('|').Append(disp.TimeTextShort).Append('|')
          .Append(disp.Abbr).Append('|').Append(disp.DetailText).Append('|')
          .Append(disp.BoundaryTimeText).Append('|')
          .Append(disp.MarkerFraction.ToString("F4", CultureInfo.InvariantCulture)).Append('|')
          .Append(disp.TodayActive ? '1' : '0').Append('#');
        foreach (var w in disp.Windows)
            sb.Append(w.Label).Append(w.Active ? '+' : '-').Append(';');
        sb.Append('#');
        foreach (var s in disp.Segments)
            sb.Append(s.Start.ToString("F4", CultureInfo.InvariantCulture)).Append('-')
              .Append(s.End.ToString("F4", CultureInfo.InvariantCulture)).Append(s.Active ? '+' : '-').Append(';');
        sb.Append('#');
        var fmt = Balance.FormatBalance(bal);
        sb.Append(fmt.Text).Append('|').Append(fmt.Tone);
        return sb.ToString();
    }

    // ------------------------------------------------------------------
    // Позиционирование
    // ------------------------------------------------------------------

    private static bool IsCornerPosition(string position)
        => position is "top-right" or "top-left" or "bottom-right" or "bottom-left";

    private Point ComputePosition(int w, int h)
    {
        var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        var edge = Math.Max(0, _cfg.Margin - (int)Pad);
        switch (_cfg.Position)
        {
            case "top-left":
                return new Point(area.Left + edge, area.Top + edge);
            case "bottom-right":
                return new Point(area.Right - w - edge, area.Bottom - h - edge);
            case "bottom-left":
                return new Point(area.Left + edge, area.Bottom - h - edge);
            case "free":
                if (_cfg.CustomX is int x && _cfg.CustomY is int y)
                    return ClampToWorkArea(x, y, w, h);
                return new Point(area.Right - w - edge, area.Top + edge);
            default:
                return new Point(area.Right - w - edge, area.Top + edge);
        }
    }

    private static Point ClampToWorkArea(int x, int y, int w, int h)
    {
        var center = new Point(x + w / 2, y + h / 2);
        Rectangle area;
        try
        {
            area = Screen.FromPoint(center).WorkingArea;
        }
        catch (Exception)
        {
            area = new Rectangle(0, 0, 1920, 1080);
        }
        var maxX = Math.Max(area.Left, area.Right - w);
        var maxY = Math.Max(area.Top, area.Bottom - h);
        return new Point(Math.Clamp(x, area.Left, maxX), Math.Clamp(y, area.Top, maxY));
    }

    // ------------------------------------------------------------------
    // Отрисовка
    // ------------------------------------------------------------------

    private void RenderNow(bool reposition)
    {
        if (_state is null || _disp is null) return;
        if (!IsHandleCreated) _ = Handle;

        using var measureBmp = new Bitmap(1, 1);
        using var measureG = Graphics.FromImage(measureBmp);
        using var layout = BuildLayout(measureG);

        var pixelW = Math.Max(1, (int)Math.Round(layout.WindowW * _scale));
        var pixelH = Math.Max(1, (int)Math.Round(layout.WindowH * _scale));
        var sizeChanged = pixelW != _pixelW || pixelH != _pixelH;

        if (reposition || !_initialized)
        {
            var p = IsCornerPosition(_cfg.Position) || _cfg.Position == "free" || _pixelW == 0
                ? ComputePosition(pixelW, pixelH)
                : ClampToWorkArea(_left, _top, pixelW, pixelH);
            _left = p.X;
            _top = p.Y;
        }
        else if (sizeChanged)
        {
            if (IsCornerPosition(_cfg.Position))
            {
                var p = ComputePosition(pixelW, pixelH);
                _left = p.X;
                _top = p.Y;
            }
            else
            {
                var p = ClampToWorkArea(_left, _top, pixelW, pixelH);
                _left = p.X;
                _top = p.Y;
            }
        }

        using (var bmp = new Bitmap(pixelW, pixelH, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.ScaleTransform(_scale, _scale);
                DrawWidget(g, layout);
            }
            PushToLayeredWindow(bmp, pixelW, pixelH);
        }

        _pixelW = pixelW;
        _pixelH = pixelH;
        _gearRect = layout.GearRect;
        _initialized = true;
    }

    private void PushToLayeredWindow(Bitmap bmp, int w, int h)
    {
        const int bpp = 4;
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBitmap = IntPtr.Zero, oldObj = IntPtr.Zero;
        try
        {
            screenDc = Win32.GetDC(IntPtr.Zero);
            memDc = Win32.CreateCompatibleDC(screenDc);
            var bmi = new Win32.BITMAPINFO();
            bmi.bmiHeader.biSize = (uint)Marshal.SizeOf<Win32.BITMAPINFOHEADER>();
            bmi.bmiHeader.biWidth = w;
            bmi.bmiHeader.biHeight = -h;
            bmi.bmiHeader.biPlanes = 1;
            bmi.bmiHeader.biBitCount = 32;
            bmi.bmiHeader.biCompression = Win32.BI_RGB;
            hBitmap = Win32.CreateDIBSection(memDc, ref bmi, Win32.DIB_RGB_COLORS, out var bits, IntPtr.Zero, 0);
            if (hBitmap == IntPtr.Zero || bits == IntPtr.Zero) return;

            var opacity = Math.Clamp(_cfg.Opacity, ConfigStore.MinOpacity, ConfigStore.MaxOpacity);
            var rowBytes = w * bpp;
            var row = new byte[rowBytes];
            for (var y = 0; y < h; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, rowBytes);
                if (opacity < 100)
                {
                    for (var i = 0; i < rowBytes; i += bpp)
                    {
                        row[i] = (byte)((row[i] * opacity + 50) / 100);
                        row[i + 1] = (byte)((row[i + 1] * opacity + 50) / 100);
                        row[i + 2] = (byte)((row[i + 2] * opacity + 50) / 100);
                        row[i + 3] = (byte)((row[i + 3] * opacity + 50) / 100);
                    }
                }
                Marshal.Copy(row, 0, IntPtr.Add(bits, y * rowBytes), rowBytes);
            }

            oldObj = Win32.SelectObject(memDc, hBitmap);
            var ptDst = new Win32.POINT(_left, _top);
            var psize = new Win32.SIZE(w, h);
            var ptSrc = new Win32.POINT(0, 0);
            var blend = new Win32.BLENDFUNCTION
            {
                BlendOp = Win32.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = Win32.AC_SRC_ALPHA,
            };
            Win32.UpdateLayeredWindow(Handle, IntPtr.Zero, ref ptDst, ref psize, memDc, ref ptSrc, 0, ref blend, Win32.ULW_ALPHA);
        }
        finally
        {
            if (oldObj != IntPtr.Zero && memDc != IntPtr.Zero) Win32.SelectObject(memDc, oldObj);
            if (hBitmap != IntPtr.Zero) Win32.DeleteObject(hBitmap);
            if (memDc != IntPtr.Zero) Win32.DeleteDC(memDc);
            if (screenDc != IntPtr.Zero) Win32.ReleaseDC(IntPtr.Zero, screenDc);
            bmp.UnlockBits(data);
        }
    }

    // ------------------------------------------------------------------
    // Расчёт раскладки
    // ------------------------------------------------------------------

    private sealed class WidgetLayout : IDisposable
    {
        public float WindowW, WindowH, CardX, CardY, CardW, CardH, Radius, ContentX, ContentW;
        public float LogoX, LogoY, LogoSize, TitleX, TitleY, SubtitleY;
        public string TitleText = "DeepSeek";
        public string SubtitleText = "";
        public string StatusText = "";
        public RectangleF StatusPill;
        public Color StatusFill, StatusBorder, StatusTextColor, StatusDotColor;
        public string Caption = "";
        public float CaptionY, DetailX, DetailY;
        public string Detail = "";
        public List<TileLayout> Tiles = new();
        public bool HasBalance;
        public string BalanceText = "";
        public string BalanceTone = "muted";
        public float BalanceY, BalanceRowH;
        public string ScheduleHead = "";
        public float ScheduleHeadY;
        public bool HasTimeline;
        public RectangleF TimelineRect, TrackRect;
        public float TicksY, TimelineWidth, BarHeight, MarkerFrac;
        public List<SegmentLayout> Segments = new();
        public List<ChipLayout> Chips = new();
        public string FooterNote = "";
        public float FooterY, FooterH;
        public RectangleF GearRect;
        public string Mode = "off";
        public bool Light;
        public double ShadowAlpha;
        public Color CardBg1, CardBg2, CardBg3, Glow1, Glow2, Text, TextSoft, TextMuted, TextDim;
        public Color Accent, Peak, PeakFg, Offpeak, OffpeakFg, Surface, SurfaceBorder, Track;
        public Font TitleFont = null!, SubtitleFont = null!, StatusFont = null!, CaptionFont = null!;
        public Font DetailFont = null!, BalanceFont = null!, TileNumFont = null!, TileUnitFont = null!;
        public Font ScheduleHeadFont = null!, ChipFont = null!, FooterFont = null!, TickFont = null!;

        public void Dispose()
        {
            TitleFont?.Dispose();
            SubtitleFont?.Dispose();
            StatusFont?.Dispose();
            CaptionFont?.Dispose();
            DetailFont?.Dispose();
            BalanceFont?.Dispose();
            TileNumFont?.Dispose();
            TileUnitFont?.Dispose();
            ScheduleHeadFont?.Dispose();
            ChipFont?.Dispose();
            FooterFont?.Dispose();
            TickFont?.Dispose();
        }
    }

    private sealed class TileLayout
    {
        public RectangleF Rect;
        public string Value = "";
        public string Unit = "";
    }

    private sealed class SegmentLayout
    {
        public double Start, End;
        public bool Active;
    }

    private sealed class ChipLayout
    {
        public RectangleF Rect;
        public string Text = "";
        public bool Active, Placeholder;
    }

    private static float MeasureW(Graphics g, string text, Font font)
        => string.IsNullOrEmpty(text) ? 0f : g.MeasureString(text, font, int.MaxValue, Tf).Width;

    private static string FitText(Graphics g, string text, Font font, float maxWidth)
    {
        if (string.IsNullOrEmpty(text)) return "";
        if (maxWidth <= 0f) return "…";
        if (MeasureW(g, text, font) <= maxWidth) return text;
        var lo = 0;
        var hi = text.Length;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            var candidate = text[..mid].TrimEnd() + "…";
            if (MeasureW(g, candidate, font) <= maxWidth) lo = mid;
            else hi = mid - 1;
        }
        return lo <= 0 ? "…" : text[..lo].TrimEnd() + "…";
    }

    private static Color C(uint argb)
        => Color.FromArgb((int)((argb >> 24) & 0xFF), (int)((argb >> 16) & 0xFF), (int)((argb >> 8) & 0xFF), (int)(argb & 0xFF));

    private WidgetLayout BuildLayout(Graphics g)
    {
        var cfg = _cfg;
        var st = _state!;
        var disp = _disp!;
        var m = ThemeCatalog.GetMetrics(cfg.Scale);
        var pal = ThemeCatalog.GetPalette(cfg.Theme);
        var L = new WidgetLayout();

        L.Mode = st.Disabled ? "off" : (st.IsPeak ? "peak" : "offpeak");
        L.Light = pal.Light;
        L.ShadowAlpha = pal.ShadowAlpha;
        L.CardBg1 = C(pal.Bg1);
        L.CardBg2 = C(pal.Bg2);
        L.CardBg3 = C(pal.Bg3);
        L.Glow1 = C(pal.Glow1);
        L.Glow2 = C(pal.Glow2);
        L.Text = C(pal.Text);
        L.TextSoft = C(pal.TextSoft);
        L.TextMuted = C(pal.TextMuted);
        L.TextDim = C(pal.TextDim);
        L.Accent = C(pal.Accent);
        L.Peak = C(pal.Peak);
        L.PeakFg = C(pal.PeakFg);
        L.Offpeak = C(pal.Offpeak);
        L.OffpeakFg = C(pal.OffpeakFg);
        L.Surface = C(pal.Surface);
        L.SurfaceBorder = C(pal.SurfaceBorder);
        L.Track = C(pal.Track);

        L.TitleFont = UiTheme.Font(m.Title, FontStyle.Bold);
        L.SubtitleFont = UiTheme.Font(m.Subtitle, FontStyle.Regular);
        L.StatusFont = UiTheme.Font(m.StatusFont, FontStyle.Bold);
        L.CaptionFont = UiTheme.Font(m.Caption, FontStyle.Bold);
        L.DetailFont = UiTheme.Font(m.Detail, FontStyle.Regular);
        L.BalanceFont = UiTheme.Font(m.Detail, FontStyle.Bold);
        L.TileNumFont = UiTheme.Font(m.TileNum, FontStyle.Bold);
        L.TileUnitFont = UiTheme.Font(m.TileUnit, FontStyle.Bold);
        L.ScheduleHeadFont = UiTheme.Font(m.TimelineHead, FontStyle.Bold);
        L.ChipFont = UiTheme.Font(m.Chip, FontStyle.Bold);
        L.FooterFont = UiTheme.Font(m.Footer, FontStyle.Regular);
        L.TickFont = UiTheme.Font(m.TickFont, FontStyle.Regular);

        var cardW = m.CardW;
        var contentW = cardW - 2f * m.CardPad;
        var contentX = Pad + m.CardPad;
        var y = Pad + m.CardPad;

        // --- Шапка ---
        var logo = m.Logo;
        var titleH = L.TitleFont.GetHeight(g);
        var subH = L.SubtitleFont.GetHeight(g);
        var titleBlockH = titleH + 1f + subH;
        var headerH = Math.Max(logo, Math.Max(titleBlockH, 24f));
        L.LogoX = contentX;
        L.LogoY = y + (headerH - logo) / 2f;
        L.LogoSize = logo;
        L.TitleX = contentX + logo + 10f;
        L.TitleY = y + (headerH - titleBlockH) / 2f;
        L.SubtitleY = L.TitleY + titleH + 1f;

        var timeStr = cfg.ShowSeconds ? disp.TimeText : disp.TimeTextShort;
        var subtitle = $"Пиковые часы API · {timeStr} {disp.Abbr}";
        L.StatusText = st.Disabled ? "ВЫКЛ" : (st.IsPeak ? "ПИК" : "НЕ ПИК");

        var statusTw = MeasureW(g, L.StatusText, L.StatusFont);
        var dot = m.Dot;
        var statusTextH = L.StatusFont.GetHeight(g);
        var pillH = 2f * m.StatusPadY + Math.Max(dot, statusTextH);
        var pillW = 2f * m.StatusPadX + dot + 6f + statusTw;
        var pillX = contentX + contentW - pillW;
        L.StatusPill = new RectangleF(pillX, y + (headerH - pillH) / 2f, pillW, pillH);

        if (L.Mode == "peak")
        {
            L.StatusFill = UiTheme.Alpha(L.Peak, 0.17);
            L.StatusBorder = UiTheme.Alpha(L.Peak, 0.45);
            L.StatusTextColor = L.PeakFg;
            L.StatusDotColor = L.Peak;
        }
        else if (L.Mode == "offpeak")
        {
            L.StatusFill = UiTheme.Alpha(L.Offpeak, 0.15);
            L.StatusBorder = UiTheme.Alpha(L.Offpeak, 0.40);
            L.StatusTextColor = L.OffpeakFg;
            L.StatusDotColor = L.Offpeak;
        }
        else
        {
            L.StatusFill = L.Surface;
            L.StatusBorder = L.SurfaceBorder;
            L.StatusTextColor = L.TextMuted;
            L.StatusDotColor = L.TextMuted;
        }

        var titleMaxW = Math.Max(20f, pillX - 8f - L.TitleX);
        L.TitleText = FitText(g, "DeepSeek", L.TitleFont, titleMaxW);
        L.SubtitleText = FitText(g, subtitle, L.SubtitleFont, titleMaxW);
        y += headerH + m.GapHeader;

        // --- Обратный отсчёт ---
        var caption = st.Disabled
            ? "Расписание не задано"
            : (st.IsPeak ? "До окончания пикового времени" : "До пикового времени");
        var detail = st.Disabled ? "откройте настройки" : disp.DetailText;
        var capH = L.CaptionFont.GetHeight(g);
        var detH = L.DetailFont.GetHeight(g);
        var capRowH = Math.Max(capH, detH);
        var detailW = MeasureW(g, detail, L.DetailFont);
        var capMaxW = Math.Max(20f, contentW - detailW - 8f);
        L.Caption = FitText(g, caption, L.CaptionFont, capMaxW);
        L.CaptionY = y + (capRowH - capH) / 2f;
        L.Detail = detail;
        L.DetailX = contentX + contentW - detailW;
        L.DetailY = y + (capRowH - detH) / 2f;
        y += capRowH + m.GapTile;

        List<(string Unit, string Value)> parts;
        if (st.Disabled)
        {
            parts = new List<(string, string)> { ("ч", "--"), ("мин", "--"), ("сек", "--") };
            if (!cfg.ShowSeconds) parts.RemoveAt(2);
        }
        else
        {
            parts = Schedule.CountdownParts(st.RemainingSeconds, cfg.ShowSeconds);
        }

        var count = parts.Count;
        var tileW = (contentW - (count - 1) * m.GapTile) / count;
        var numH = L.TileNumFont.GetHeight(g);
        var unitH = L.TileUnitFont.GetHeight(g);
        var tileH = 2f * m.TilePadV + numH + 1f + unitH;
        for (var i = 0; i < count; i++)
        {
            L.Tiles.Add(new TileLayout
            {
                Rect = new RectangleF(contentX + i * (tileW + m.GapTile), y, tileW, tileH),
                Value = parts[i].Value,
                Unit = parts[i].Unit,
            });
        }
        y += tileH;
        y += cfg.ShowBalance ? m.GapTile + 2f : m.GapSmall + 3f;

        // --- Баланс ---
        if (cfg.ShowBalance)
        {
            var fmt = Balance.FormatBalance(_balance);
            L.HasBalance = true;
            L.BalanceTone = fmt.Tone;
            var balH = Math.Max(6f, L.BalanceFont.GetHeight(g));
            var balX = contentX + 12f;
            L.BalanceText = FitText(g, fmt.Text, L.BalanceFont, Math.Max(20f, contentX + contentW - balX));
            L.BalanceY = y;
            L.BalanceRowH = balH;
            y += balH + m.GapSmall + 1f;
        }

        // --- Шкала суток ---
        L.ScheduleHead = FitText(g, $"Пиковые часы · {disp.Abbr}", L.ScheduleHeadFont, contentW);
        L.ScheduleHeadY = y;
        var headH = L.ScheduleHeadFont.GetHeight(g);
        y += headH + m.GapSmall;

        if (cfg.ShowTimeline)
        {
            L.HasTimeline = true;
            L.TimelineRect = new RectangleF(contentX, y, contentW, m.TimelineH);
            L.TrackRect = new RectangleF(contentX, y + 2f, contentW, m.TimelineBar);
            L.TimelineWidth = contentW;
            L.BarHeight = m.TimelineBar;
            L.TicksY = y + 2f + m.TimelineBar + m.TickGap;
            L.MarkerFrac = (float)Math.Clamp(disp.MarkerFraction, 0.005, 0.995);
            foreach (var seg in disp.Segments)
                L.Segments.Add(new SegmentLayout { Start = seg.Start, End = seg.End, Active = seg.Active });
            y += m.TimelineH + m.GapSmall;
        }

        // --- Чипы окон ---
        var chipH = 2f * m.ChipPadY + L.ChipFont.GetHeight(g);
        var cx = contentX;
        var cy = y;
        void AddChip(string text, bool active, bool placeholder)
        {
            var fitted = FitText(g, text, L.ChipFont, Math.Max(20f, contentW - 2f * m.ChipPadX));
            var tw = MeasureW(g, fitted, L.ChipFont);
            var cw = Math.Min(contentW, 2f * m.ChipPadX + tw);
            if (cx > contentX && cx + cw > contentX + contentW + 0.5f)
            {
                cx = contentX;
                cy += chipH + 6f;
            }
            L.Chips.Add(new ChipLayout
            {
                Rect = new RectangleF(cx, cy, cw, chipH),
                Text = fitted,
                Active = active,
                Placeholder = placeholder,
            });
            cx += cw + 6f;
        }
        if (disp.Windows.Count == 0)
        {
            AddChip("Пиковые окна не заданы", false, true);
        }
        else
        {
            foreach (var w in disp.Windows)
                AddChip(w.Active ? "● " + w.Label : w.Label, w.Active, false);
        }
        if (L.Chips.Count > 0) y = cy + chipH;
        y += m.GapSmall;

        // --- Нижняя строка ---
        var footerNote = st.Disabled ? "Расписание отключено — задайте окна и дни" : Schedule.FooterNote(cfg);
        var noteH = L.FooterFont.GetHeight(g);
        var footerH = Math.Max(m.Gear, noteH);
        L.GearRect = new RectangleF(contentX + contentW - m.Gear, y + (footerH - m.Gear) / 2f, m.Gear, m.Gear);
        L.FooterNote = FitText(g, footerNote, L.FooterFont, Math.Max(20f, contentW - m.Gear - 8f));
        L.FooterY = y + (footerH - noteH) / 2f;
        L.FooterH = footerH;
        y += footerH;

        var cardH = (y - Pad) + m.CardPad;
        L.CardX = Pad;
        L.CardY = Pad;
        L.CardW = cardW;
        L.CardH = cardH;
        L.Radius = m.Radius;
        L.ContentX = contentX;
        L.ContentW = contentW;
        L.WindowW = cardW + 2f * Pad;
        L.WindowH = cardH + 2f * Pad;
        return L;
    }

    // ------------------------------------------------------------------
    // Отрисовка виджета
    // ------------------------------------------------------------------

    private static void DrawString(Graphics g, string text, Font font, Color color, float x, float y)
    {
        if (string.IsNullOrEmpty(text)) return;
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, x, y, Tf);
    }

    private static void DrawRadial(Graphics g, RectangleF ellipse, PointF center, float[] positions, Color[] colors)
    {
        if (ellipse.Width <= 0 || ellipse.Height <= 0) return;
        using var path = new GraphicsPath();
        path.AddEllipse(ellipse);
        using var pgb = new PathGradientBrush(path);
        pgb.CenterPoint = center;
        pgb.InterpolationColors = new ColorBlend { Positions = positions, Colors = colors };
        g.FillPath(pgb, path);
    }

    private void DrawWidget(Graphics g, WidgetLayout L)
    {
        var card = new RectangleF(L.CardX, L.CardY, L.CardW, L.CardH);
        var mode = L.Mode;

        // Мягкая тень (имитация box-shadow).
        for (var i = 8; i >= 0; i--)
        {
            var expand = 1.5f + i * 1.0f;
            var yOff = 2f + i * 0.28f;
            var alpha = (int)Math.Round(255 * L.ShadowAlpha * 0.095 * (1.0 - i / 9.0));
            if (alpha <= 0) continue;
            var r = new RectangleF(card.X - expand, card.Y - expand + yOff, card.Width + expand * 2f, card.Height + expand * 2f);
            UiTheme.FillRound(g, Color.FromArgb(Math.Min(255, alpha), 0, 0, 0), r, L.Radius + expand);
        }

        using (var cardPath = UiTheme.RoundRect(card, L.Radius))
        {
            var saved = g.Save();
            g.SetClip(cardPath);

            // Фон карточки (диагональный градиент из трёх цветов).
            var bgRect = RectangleF.Inflate(card, 1f, 1f);
            using (var bg = new LinearGradientBrush(bgRect, L.CardBg1, L.CardBg3, LinearGradientMode.ForwardDiagonal))
            {
                bg.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { L.CardBg1, L.CardBg2, L.CardBg3 },
                    Positions = new[] { 0f, 0.52f, 1f },
                };
                g.FillRectangle(bg, bgRect);
            }

            // Верхний блик (sheen).
            using (var sheen = new LinearGradientBrush(bgRect, Color.White, Color.White, LinearGradientMode.ForwardDiagonal))
            {
                var a0 = L.Light ? 0.14 : 0.075;
                sheen.InterpolationColors = new ColorBlend
                {
                    Colors = new[]
                    {
                        UiTheme.Alpha(Color.White, a0),
                        UiTheme.Alpha(Color.White, 0.015),
                        UiTheme.Alpha(Color.White, 0.0),
                    },
                    Positions = new[] { 0f, 0.45f, 1f },
                };
                g.FillRectangle(sheen, bgRect);
            }

            // Цветные свечения по углам.
            var glowCur = mode == "peak" ? L.Peak : L.Glow1;
            var f1 = L.Light ? 0.86f : 1f;
            var c1 = new PointF(card.X + 0.86f * card.Width, card.Y + 0.02f * card.Height);
            const float r1 = 260f;
            DrawRadial(g,
                new RectangleF(c1.X - r1, c1.Y - r1, r1 * 2f, r1 * 2f), c1,
                new[] { 0f, 0.35f, 0.70f, 1f },
                new[]
                {
                    UiTheme.Alpha(glowCur, 0.48 * f1),
                    UiTheme.Alpha(glowCur, 0.20 * f1),
                    UiTheme.Alpha(glowCur, 0.05 * f1),
                    UiTheme.Alpha(glowCur, 0.0),
                });

            var f2 = L.Light ? 0.66f : 1f;
            var c2 = new PointF(card.X + 0.03f * card.Width, card.Y + 0.98f * card.Height);
            const float r2 = 230f;
            DrawRadial(g,
                new RectangleF(c2.X - r2, c2.Y - r2, r2 * 2f, r2 * 2f), c2,
                new[] { 0f, 0.45f, 1f },
                new[]
                {
                    UiTheme.Alpha(L.Glow2, 0.30 * f2),
                    UiTheme.Alpha(L.Glow2, 0.105 * f2),
                    UiTheme.Alpha(L.Glow2, 0.0),
                });

            // Декоративные кольца.
            var ringColor = L.Light ? L.Text : glowCur;
            using (var ringPen = new Pen(UiTheme.Alpha(ringColor, L.Light ? 0.10 : 0.09), 1f))
            {
                var d1 = card.Width * 0.54f;
                g.DrawEllipse(ringPen, c1.X - d1 / 2f, c1.Y - d1 / 2f, d1, d1);
            }
            using (var ringPen2 = new Pen(UiTheme.Alpha(ringColor, L.Light ? 0.055 : 0.05), 1f))
            {
                var d2 = card.Width * 0.80f;
                g.DrawEllipse(ringPen2, c1.X - d2 / 2f, c1.Y - d2 / 2f, d2, d2);
            }

            // --- Логотип ---
            var logo = new RectangleF(L.LogoX, L.LogoY, L.LogoSize, L.LogoSize);
            var logoR = L.LogoSize * 0.29f;
            var logoEnd = mode == "peak" ? L.Peak : L.Glow2;
            using (var logoPath = UiTheme.RoundRect(logo, logoR))
            {
                using (var lg = new LinearGradientBrush(logo, L.Accent, logoEnd, LinearGradientMode.ForwardDiagonal))
                    g.FillPath(lg, logoPath);
                var logoSaved = g.Save();
                g.SetClip(logoPath);
                using (var sheen = new LinearGradientBrush(logo, UiTheme.Alpha(Color.White, 0.30), UiTheme.Alpha(Color.White, 0.0), 45f))
                    g.FillRectangle(sheen, logo);
                var k = L.LogoSize / 38f;
                var star = new[]
                {
                    new PointF(logo.X + 17.10f * k, logo.Y + 7.41f * k),
                    new PointF(logo.X + 18.77f * k, logo.Y + 14.67f * k),
                    new PointF(logo.X + 26.03f * k, logo.Y + 16.34f * k),
                    new PointF(logo.X + 18.77f * k, logo.Y + 18.01f * k),
                    new PointF(logo.X + 17.10f * k, logo.Y + 25.27f * k),
                    new PointF(logo.X + 15.43f * k, logo.Y + 18.01f * k),
                    new PointF(logo.X + 8.17f * k, logo.Y + 16.34f * k),
                    new PointF(logo.X + 15.43f * k, logo.Y + 14.67f * k),
                };
                using (var sb = new SolidBrush(UiTheme.Alpha(Color.White, 0.97)))
                    g.FillPolygon(sb, star);
                using (var db = new SolidBrush(UiTheme.Alpha(Color.White, 0.92)))
                    g.FillEllipse(db, logo.X + (26.98f - 2.09f) * k, logo.Y + (26.22f - 2.09f) * k, 4.18f * k, 4.18f * k);
                g.Restore(logoSaved);
                UiTheme.DrawRound(g, UiTheme.Alpha(Color.White, 0.32),
                    new RectangleF(logo.X + 0.5f, logo.Y + 0.5f, logo.Width - 1f, logo.Height - 1f), logoR, 1f);
            }

            // --- Заголовок и статус ---
            DrawString(g, L.TitleText, L.TitleFont, L.Text, L.TitleX, L.TitleY);
            DrawString(g, L.SubtitleText, L.SubtitleFont, L.TextMuted, L.TitleX, L.SubtitleY);

            var pill = L.StatusPill;
            var pillRadius = Math.Min(14f, pill.Height / 2f);
            UiTheme.FillRound(g, L.StatusFill, pill, pillRadius);
            UiTheme.DrawRound(g, L.StatusBorder, pill, pillRadius, 1f);
            var dotSize = Math.Min(16f, Math.Max(8f, pill.Height - 2f * 3.5f));
            var dotCx = pill.X + 10f + dotSize * 0.35f;
            var dotCy = pill.Y + pill.Height / 2f;
            var m = ThemeCatalog.GetMetrics(_cfg.Scale);
            var dotActual = Math.Min(m.Dot, pill.Height - 4f);
            dotCx = pill.X + m.StatusPadX + dotActual / 2f;
            // свечение + ядро точки
            DrawRadial(g,
                new RectangleF(dotCx - dotActual, dotCy - dotActual, dotActual * 2f, dotActual * 2f), new PointF(dotCx, dotCy),
                new[] { 0f, 0.40f, 0.62f, 1f },
                new[]
                {
                    UiTheme.Alpha(L.StatusDotColor, 0.45),
                    UiTheme.Alpha(L.StatusDotColor, 0.18),
                    UiTheme.Alpha(L.StatusDotColor, 0f),
                    UiTheme.Alpha(L.StatusDotColor, 0f),
                });
            var core = dotActual * 0.58f;
            using (var coreBrush = new SolidBrush(L.StatusDotColor))
                g.FillEllipse(coreBrush, dotCx - core / 2f, dotCy - core / 2f, core, core);
            var statusTextW = MeasureW(g, L.StatusText, L.StatusFont);
            var statusTextH = L.StatusFont.GetHeight(g);
            DrawString(g, L.StatusText, L.StatusFont, L.StatusTextColor,
                pill.X + m.StatusPadX + dotActual + 6f,
                pill.Y + (pill.Height - statusTextH) / 2f);

            // --- Подписи обратного отсчёта ---
            DrawString(g, L.Caption, L.CaptionFont, L.TextSoft, L.ContentX, L.CaptionY);
            DrawString(g, L.Detail, L.DetailFont, L.TextMuted, L.DetailX, L.DetailY);

            // --- Плитки ---
            foreach (var tile in L.Tiles)
            {
                var r = tile.Rect;
                UiTheme.FillRound(g, L.Surface, r, m.TileRadius);
                if (mode == "peak")
                    UiTheme.FillRound(g, UiTheme.Alpha(L.Peak, 0.085), r, m.TileRadius);
                UiTheme.DrawRound(g, mode == "peak" ? UiTheme.Alpha(L.Peak, 0.30) : L.SurfaceBorder, r, m.TileRadius, 1f);

                var valueColor = mode == "peak" ? L.PeakFg : (mode == "off" ? L.TextMuted : L.Text);
                var vw = MeasureW(g, tile.Value, L.TileNumFont);
                var numH = L.TileNumFont.GetHeight(g);
                DrawString(g, tile.Value, L.TileNumFont, valueColor, r.X + (r.Width - vw) / 2f, r.Y + m.TilePadV);
                var uw = MeasureW(g, tile.Unit, L.TileUnitFont);
                DrawString(g, tile.Unit, L.TileUnitFont, L.TextMuted,
                    r.X + (r.Width - uw) / 2f, r.Y + m.TilePadV + numH + 1f);
            }

            // --- Баланс ---
            if (L.HasBalance)
            {
                Color dotColor;
                Color textColor;
                if (L.BalanceTone == "normal")
                {
                    dotColor = L.Offpeak;
                    textColor = L.TextSoft;
                }
                else if (L.BalanceTone == "warn")
                {
                    dotColor = L.Peak;
                    textColor = L.PeakFg;
                }
                else
                {
                    dotColor = L.Peak;
                    textColor = L.TextMuted;
                }
                var bcx = L.ContentX + 3f;
                var bcy = L.BalanceY + L.BalanceRowH / 2f;
                DrawRadial(g, new RectangleF(bcx - 7f, bcy - 7f, 14f, 14f), new PointF(bcx, bcy),
                    new[] { 0f, 0.45f, 1f },
                    new[] { UiTheme.Alpha(dotColor, 0.55), UiTheme.Alpha(dotColor, 0.20), UiTheme.Alpha(dotColor, 0f) });
                using (var bdb = new SolidBrush(dotColor))
                    g.FillEllipse(bdb, bcx - 3f, bcy - 3f, 6f, 6f);
                var bh = L.BalanceFont.GetHeight(g);
                DrawString(g, L.BalanceText, L.BalanceFont, textColor, L.ContentX + 12f, L.BalanceY + (L.BalanceRowH - bh) / 2f);
            }

            // --- Шкала суток ---
            DrawString(g, L.ScheduleHead, L.ScheduleHeadFont, L.TextMuted, L.ContentX, L.ScheduleHeadY);

            if (L.HasTimeline)
            {
                var track = L.TrackRect;
                var trackR = L.BarHeight / 2f;
                using (var trackPath = UiTheme.RoundRect(track, trackR))
                {
                    var tlSaved = g.Save();
                    g.SetClip(trackPath);
                    using (var tb = new SolidBrush(L.Track))
                        g.FillRectangle(tb, track);

                    var segAlpha = 0.95 * (_disp!.TodayActive ? 1.0 : 0.36);
                    foreach (var seg in L.Segments)
                    {
                        var x1 = track.X + (float)seg.Start * track.Width;
                        var x2 = track.X + (float)seg.End * track.Width;
                        var w = Math.Max(1.5f, x2 - x1);
                        var sr = new RectangleF(x1, track.Y, w, track.Height);
                        using (var sg = new LinearGradientBrush(
                            new RectangleF(x1, track.Y - 1f, Math.Max(2f, w), track.Height + 2f),
                            UiTheme.Alpha(L.PeakFg, segAlpha),
                            UiTheme.Alpha(L.Peak, segAlpha),
                            LinearGradientMode.Vertical))
                        using (var sp = UiTheme.RoundRect(sr, trackR))
                        {
                            g.FillPath(sg, sp);
                        }
                        if (seg.Active)
                        {
                            var ar = RectangleF.Inflate(sr, 1f, 1f);
                            UiTheme.DrawRound(g, UiTheme.Alpha(L.Peak, 0.22), ar, trackR + 1f, 2f);
                        }
                    }
                    g.Restore(tlSaved);
                }

                // Маркер текущего времени.
                var mx = track.X + L.MarkerFrac * track.Width;
                var midY = track.Y + track.Height / 2f;
                using (var linePen = new Pen(UiTheme.Alpha(L.Text, 0.45), 1.2f))
                    g.DrawLine(linePen, mx, track.Y - 2.5f, mx, track.Y + track.Height + 2.5f);
                var halo = L.BarHeight * 2.2f;
                using (var hb = new SolidBrush(UiTheme.Alpha(L.Text, 0.18)))
                    g.FillEllipse(hb, mx - halo / 2f, midY - halo / 2f, halo, halo);
                var dotD = L.BarHeight * 1.24f;
                using (var db = new SolidBrush(L.Text))
                    g.FillEllipse(db, mx - dotD / 2f, midY - dotD / 2f, dotD, dotD);
                var coreD = dotD * 0.40f;
                using (var cb = new SolidBrush(UiTheme.Alpha(L.CardBg2, 0.95)))
                    g.FillEllipse(cb, mx - coreD / 2f, midY - coreD / 2f, coreD, coreD);

                // Деления 00:00 … 24:00.
                var tickH = L.TickFont.GetHeight(g);
                var tickLabels = new[] { "00:00", "06:00", "12:00", "18:00", "24:00" };
                var fracs = new[] { 0.0, 0.25, 0.50, 0.75, 1.0 };
                for (var i = 0; i < tickLabels.Length; i++)
                {
                    var tw = MeasureW(g, tickLabels[i], L.TickFont);
                    float tx;
                    if (i == 0) tx = track.X;
                    else if (i == tickLabels.Length - 1) tx = track.X + track.Width - tw;
                    else tx = track.X + (float)fracs[i] * track.Width - tw / 2f;
                    DrawString(g, tickLabels[i], L.TickFont, L.TextDim, tx, L.TicksY);
                }
            }

            // --- Чипы ---
            foreach (var chip in L.Chips)
            {
                Color fill, border, text;
                if (chip.Placeholder)
                {
                    fill = L.Surface;
                    border = L.SurfaceBorder;
                    text = L.TextMuted;
                }
                else if (chip.Active)
                {
                    fill = UiTheme.Alpha(L.Peak, 0.26);
                    border = UiTheme.Alpha(L.Peak, 0.72);
                    text = L.Light ? L.PeakFg : L.Text;
                }
                else
                {
                    fill = UiTheme.Alpha(L.Peak, 0.12);
                    border = UiTheme.Alpha(L.Peak, 0.28);
                    text = L.PeakFg;
                }
                UiTheme.FillRound(g, fill, chip.Rect, 8f);
                UiTheme.DrawRound(g, border, chip.Rect, 8f, 1f);
                var th = L.ChipFont.GetHeight(g);
                DrawString(g, chip.Text, L.ChipFont, text,
                    chip.Rect.X + m.ChipPadX, chip.Rect.Y + (chip.Rect.Height - th) / 2f);
            }

            // --- Нижняя строка ---
            DrawString(g, L.FooterNote, L.FooterFont, L.TextDim, L.ContentX, L.FooterY);

            // Шестерёнка.
            var gear = L.GearRect;
            if (_gearHover)
                UiTheme.FillRound(g, L.Surface, gear, 8f);
            var gearColor = _gearHover ? L.Text : L.TextMuted;
            var gcx = gear.X + gear.Width / 2f;
            var gcy = gear.Y + gear.Height / 2f;
            var ic = m.GearIcon;
            using (var gp = new Pen(gearColor, Math.Max(1.3f, ic * 0.10f))
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
            })
            {
                for (var i = 0; i < 8; i++)
                {
                    var ang = i * Math.PI / 4.0;
                    var cos = (float)Math.Cos(ang);
                    var sin = (float)Math.Sin(ang);
                    g.DrawLine(gp,
                        gcx + cos * ic * 0.30f, gcy + sin * ic * 0.30f,
                        gcx + cos * ic * 0.44f, gcy + sin * ic * 0.44f);
                }
                g.DrawEllipse(gp, gcx - ic * 0.27f, gcy - ic * 0.27f, ic * 0.54f, ic * 0.54f);
                g.DrawEllipse(gp, gcx - ic * 0.07f, gcy - ic * 0.07f, ic * 0.14f, ic * 0.14f);
            }

            g.Restore(saved);
        }

        // --- Градиентная рамка карточки ---
        var borderRect = new RectangleF(card.X + 0.575f, card.Y + 0.575f, card.Width - 1.15f, card.Height - 1.15f);
        using (var borderPath = UiTheme.RoundRect(borderRect, Math.Max(1f, L.Radius - 0.575f)))
        using (var bpen = new Pen(Color.White, 1.15f))
        {
            Color b1, b2, b3;
            if (L.Light)
            {
                b1 = UiTheme.Alpha(Color.White, 0.98);
                b2 = UiTheme.Alpha(Color.White, 0.55);
                b3 = UiTheme.Alpha(Color.FromArgb(20, 46, 94), 0.16);
            }
            else
            {
                b1 = UiTheme.Alpha(Color.White, 0.42);
                b2 = UiTheme.Alpha(Color.White, 0.16);
                b3 = UiTheme.Alpha(Color.White, 0.06);
            }
            var gradRect = RectangleF.Inflate(borderRect, 2f, 2f);
            using var lg = new LinearGradientBrush(gradRect, b1, b3, LinearGradientMode.ForwardDiagonal);
            lg.InterpolationColors = new ColorBlend
            {
                Colors = new[] { b1, b2, b3 },
                Positions = new[] { 0f, 0.40f, 1f },
            };
            bpen.Brush = lg;
            g.DrawPath(bpen, borderPath);
        }
    }

    // ------------------------------------------------------------------
    // Мышь: перетаскивание, шестерёнка, контекстное меню
    // ------------------------------------------------------------------

    private PointF ToLogical(Point pt) => new(pt.X / _scale, pt.Y / _scale);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var logical = ToLogical(e.Location);
        _mouseDownOnGear = _gearRect.Contains(logical);
        _dragging = true;
        _dragMoved = false;
        _dragStartScreen = PointToScreen(e.Location);
        _dragStartLeft = _left;
        _dragStartTop = _top;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            var screen = PointToScreen(e.Location);
            var dx = screen.X - _dragStartScreen.X;
            var dy = screen.Y - _dragStartScreen.Y;
            if (Math.Abs(dx) + Math.Abs(dy) > 2) _dragMoved = true;
            if (!_mouseDownOnGear && _dragMoved)
            {
                var nx = _dragStartLeft + dx;
                var ny = _dragStartTop + dy;
                if (nx != _left || ny != _top)
                {
                    _left = nx;
                    _top = ny;
                    Win32.SetWindowPos(Handle, IntPtr.Zero, nx, ny, 0, 0,
                        Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
                }
            }
            return;
        }

        var hover = _gearRect.Contains(ToLogical(e.Location));
        if (hover != _gearHover)
        {
            _gearHover = hover;
            if (_initialized && _state is not null && _disp is not null) RenderNow(false);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Right)
        {
            _controller.ShowWidgetMenu(this);
            return;
        }
        if (e.Button != MouseButtons.Left || !_dragging) return;

        _dragging = false;
        Capture = false;
        var wasGear = _mouseDownOnGear;
        var moved = _dragMoved;
        _mouseDownOnGear = false;

        if (wasGear && !moved)
        {
            _controller.OpenSettings();
            return;
        }
        if (moved && !wasGear)
        {
            var clamped = ClampToWorkArea(_left, _top, _pixelW, _pixelH);
            _left = clamped.X;
            _top = clamped.Y;
            if (IsHandleCreated)
                Win32.SetWindowPos(Handle, IntPtr.Zero, _left, _top, 0, 0,
                    Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
            _controller.SaveWidgetPosition(_left, _top);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_gearHover && !_dragging)
        {
            _gearHover = false;
            if (_initialized && _state is not null && _disp is not null) RenderNow(false);
        }
    }

    public Point GetLogicalClientPoint(Point client) => Point.Round(ToLogical(client));
}
