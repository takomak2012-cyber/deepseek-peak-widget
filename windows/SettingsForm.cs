// DeepSeek Peak Widget — окно настроек (WinForms, тёмная тема в стиле Aurora).
using System.Globalization;
using System.Windows.Forms;

namespace DeepSeekPeakWidget;

internal sealed class SettingsForm : Form
{
    private const int PageLeft = 20;
    private const int PageWidth = 620;
    private const int Pad = 18;

    private readonly AppController _controller;
    private readonly System.Windows.Forms.Timer _resetTimer;

    private SettingsHeader? _header;
    private SettingsFooter? _footer;

    private DarkComboBox _themeCombo = null!;
    private DarkComboBox _scaleCombo = null!;
    private DarkComboBox _positionCombo = null!;
    private DarkComboBox _intervalCombo = null!;
    private DarkComboBox _timezoneCombo = null!;
    private readonly List<int> _intervalIds = new();
    private readonly List<string> _zoneIds = new();

    private DarkSlider _opacitySlider = null!;
    private Label _opacityValue = null!;
    private SettingCheck _showSecondsCheck = null!;
    private SettingCheck _showTimelineCheck = null!;
    private SettingCheck _alwaysOnTopCheck = null!;
    private SettingCheck _autostartCheck = null!;
    private SettingCheck _showBalanceCheck = null!;
    private SettingCheck _honorCheck = null!;
    private DayToggle?[] _dayToggles = new DayToggle?[7];

    private TextBox _apiKeyBox = null!;
    private FlatButton _toggleKeyButton = null!;
    private FlatButton _checkBalanceButton = null!;
    private FlatButton _resetPositionButton = null!;
    private FlatButton _resetSettingsButton = null!;
    private FlatButton _applyCustomTzButton = null!;
    private Label _balanceStatusLabel = null!;
    private Label _customTzError = null!;
    private Label _windowsError = null!;
    private Label _tzPreviewLabel = null!;
    private Label _previewSubLabel = null!;
    private Label _resetHint = null!;
    private TextBox _customTzBox = null!;
    private TextBox _windowsBox = null!;

    private bool _updating;
    private bool _apiKeyVisible;
    private bool _resetArmed;
    private bool _allowClose;

    public SettingsForm(AppController controller)
    {
        _controller = controller;

        Text = $"Настройки — DeepSeek Peak Widget {AppInfo.Version}";
        Icon = AppIcon.Load();
        Font = UiTheme.Font(12.5f);
        BackColor = UiTheme.Bg;
        ForeColor = UiTheme.Text;
        ClientSize = new Size(PageLeft * 2 + PageWidth, 850);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96f, 96f);
        DoubleBuffered = true;
        AutoScroll = true;
        KeyPreview = true;

        _resetTimer = new System.Windows.Forms.Timer { Interval = 3500 };
        _resetTimer.Tick += (_, _) => DisarmReset();

        _updating = true;
        BuildUi();
        _updating = false;
    }

    public void CloseForExit()
    {
        _allowClose = true;
        DisarmReset();
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            FlushApiKey();
            DisarmReset();
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        FlushApiKey();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RefreshFromConfig();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        var r = ClientRectangle;
        if (r.Width <= 0 || r.Height <= 0) return;
        using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(r, Color.FromArgb(0x0B, 0x10, 0x24), Color.FromArgb(0x0A, 0x1B, 0x2E), 160f))
        {
            lg.InterpolationColors = new System.Drawing.Drawing2D.ColorBlend
            {
                Colors = new[] { Color.FromArgb(0x0B, 0x10, 0x24), Color.FromArgb(0x14, 0x15, 0x34), Color.FromArgb(0x0A, 0x1B, 0x2E) },
                Positions = new[] { 0f, 0.55f, 1f },
            };
            g.FillRectangle(lg, r);
        }
        DrawGlow(g, new PointF(r.Width * 0.92f, -r.Height * 0.04f), 520f,
            UiTheme.Alpha(Color.FromArgb(0x7C, 0x5C, 0xFF), 0.24),
            UiTheme.Alpha(Color.FromArgb(0x7C, 0x5C, 0xFF), 0.07));
        DrawGlow(g, new PointF(0f, r.Height * 1.04f), 460f,
            UiTheme.Alpha(Color.FromArgb(0x22, 0xD3, 0xEE), 0.15),
            UiTheme.Alpha(Color.FromArgb(0x22, 0xD3, 0xEE), 0.04));
    }

    private static void DrawGlow(Graphics g, PointF center, float radius, Color inner, Color mid)
    {
        var rect = new RectangleF(center.X - radius, center.Y - radius, radius * 2f, radius * 2f);
        using var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddEllipse(rect);
        using var pgb = new System.Drawing.Drawing2D.PathGradientBrush(path);
        pgb.CenterPoint = center;
        pgb.InterpolationColors = new System.Drawing.Drawing2D.ColorBlend
        {
            Colors = new[] { inner, mid, Color.FromArgb(0, mid.R, mid.G, mid.B) },
            Positions = new[] { 0f, 0.45f, 1f },
        };
        g.FillPath(pgb, path);
    }

    // ------------------------------------------------------------------
    // Построение интерфейса
    // ------------------------------------------------------------------

    private CardPanel CreatePanel(string title, int y, out int cy)
    {
        var panel = new CardPanel
        {
            Location = new Point(PageLeft, y),
            Width = PageWidth,
        };
        var lbl = new Label
        {
            Text = title,
            Font = UiTheme.Font(12.5f, FontStyle.Bold),
            ForeColor = UiTheme.TextMuted,
            BackColor = UiTheme.BgPanel,
            AutoSize = true,
            Location = new Point(Pad, Pad),
            UseMnemonic = false,
        };
        panel.Controls.Add(lbl);
        Controls.Add(panel);
        cy = Pad + 32;
        return panel;
    }

    private static void FinishPanel(CardPanel panel, int cy, ref int y)
    {
        panel.Height = cy + Pad;
        y = panel.Top + panel.Height + 14;
    }

    private static int MeasureTextHeight(string text, Font font, int width)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var size = TextRenderer.MeasureText(text, font, new Size(Math.Max(10, width), 4000),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        return size.Height + 2;
    }

    private static Label AddLabel(Control parent, string text, int x, int y, int width, int height,
        float px, Color color, FontStyle style = FontStyle.Regular,
        ContentAlignment align = ContentAlignment.MiddleLeft, Color? back = null)
    {
        var lbl = new Label
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(width, height),
            Font = UiTheme.Font(px, style),
            ForeColor = color,
            BackColor = back ?? UiTheme.BgPanel,
            AutoSize = false,
            UseMnemonic = false,
            TextAlign = align,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
        };
        parent.Controls.Add(lbl);
        return lbl;
    }

    private static Label AddWrapLabel(Control parent, string text, int x, int y, int width,
        float px, Color color, FontStyle style = FontStyle.Regular, Color? back = null)
    {
        var font = UiTheme.Font(px, style);
        var h = MeasureTextHeight(text, font, width);
        font.Dispose();
        return AddLabel(parent, text, x, y, width, h, px, color, style, ContentAlignment.TopLeft, back);
    }

    private static int AddRowLabel(CardPanel panel, string text, int cy, int innerW)
    {
        AddLabel(panel, text, Pad, cy, innerW, 20, 12.5f, UiTheme.TextSoft, FontStyle.Bold);
        return cy + 22;
    }

    private static DarkComboBox AddCombo(Control parent, int x, int y, int width)
    {
        var combo = new DarkComboBox
        {
            Location = new Point(x, y),
            Width = width,
        };
        parent.Controls.Add(combo);
        return combo;
    }

    private static TextBox AddTextBox(Control parent, int x, int y, int width, string placeholder = "")
    {
        var tb = new TextBox
        {
            Location = new Point(x, y),
            Width = width,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = UiTheme.InputBg,
            ForeColor = UiTheme.Text,
            Font = UiTheme.Font(12.5f),
            PlaceholderText = placeholder,
        };
        parent.Controls.Add(tb);
        return tb;
    }

    private static FlatButton AddButton(Control parent, string text, ButtonKind kind, int x, int y, int width, int height, float px = 12.5f)
    {
        var btn = new FlatButton(text, kind)
        {
            Location = new Point(x, y),
            Size = new Size(width, height),
            Font = UiTheme.Font(px, FontStyle.Bold),
        };
        parent.Controls.Add(btn);
        return btn;
    }

    private void BuildUi()
    {
        _header = new SettingsHeader
        {
            Location = new Point(PageLeft, 18),
            Width = PageWidth,
        };
        Controls.Add(_header);

        var y = 18 + 64 + 12;
        int cy, innerW = PageWidth - 2 * Pad;
        CardPanel panel;

        // ================= Внешний вид =================
        panel = CreatePanel("Внешний вид", y, out cy);
        cy = AddRowLabel(panel, "Тема оформления", cy, innerW);
        _themeCombo = AddCombo(panel, Pad, cy, innerW);
        foreach (var t in ThemeCatalog.Themes) _themeCombo.Items.Add(t.Label);
        _themeCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_updating || _themeCombo.SelectedIndex < 0) return;
            var id = ThemeCatalog.Themes[_themeCombo.SelectedIndex].Id;
            _controller.UpdateConfig(c => c.Theme = id);
        };
        cy += 38;

        cy = AddRowLabel(panel, "Размер виджета", cy, innerW);
        _scaleCombo = AddCombo(panel, Pad, cy, innerW);
        foreach (var s in ThemeCatalog.Scales) _scaleCombo.Items.Add(s.Label);
        _scaleCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_updating || _scaleCombo.SelectedIndex < 0) return;
            var id = ThemeCatalog.Scales[_scaleCombo.SelectedIndex].Id;
            _controller.UpdateConfig(c => c.Scale = id);
        };
        cy += 38;

        AddLabel(panel, $"Непрозрачность, %  (от {ConfigStore.MinOpacity} до {ConfigStore.MaxOpacity})",
            Pad, cy, innerW - 60, 20, 12.5f, UiTheme.TextSoft, FontStyle.Bold);
        _opacityValue = AddLabel(panel, "100%", Pad + innerW - 58, cy, 58, 20, 12.5f, UiTheme.Accent, FontStyle.Bold, ContentAlignment.MiddleRight);
        cy += 22;
        _opacitySlider = new DarkSlider
        {
            Location = new Point(Pad, cy),
            Width = innerW,
            Minimum = ConfigStore.MinOpacity,
            Maximum = ConfigStore.MaxOpacity,
        };
        _opacitySlider.SetValueSilently(ConfigStore.DefaultOpacity);
        _opacitySlider.ValueChanged += (_, _) =>
        {
            if (_updating) return;
            _opacityValue.Text = $"{_opacitySlider.Value}%";
            var value = _opacitySlider.Value;
            _controller.UpdateConfig(c => c.Opacity = value);
        };
        panel.Controls.Add(_opacitySlider);
        cy += 36;

        _showSecondsCheck = new SettingCheck("Показывать секунды", "Точный обратный отсчёт с секундами")
        {
            Location = new Point(Pad, cy),
            Width = innerW,
            BackColor = UiTheme.BgPanel,
        };
        _showSecondsCheck.CheckedChanged += (_, _) => { if (!_updating) { var v = _showSecondsCheck.Checked; _controller.UpdateConfig(c => c.ShowSeconds = v); } };
        panel.Controls.Add(_showSecondsCheck);
        cy += 45;

        _showTimelineCheck = new SettingCheck("Показывать шкалу 24 часов", "Полоса суток с пиковыми окнами и текущим временем")
        {
            Location = new Point(Pad, cy),
            Width = innerW,
            BackColor = UiTheme.BgPanel,
        };
        _showTimelineCheck.CheckedChanged += (_, _) => { if (!_updating) { var v = _showTimelineCheck.Checked; _controller.UpdateConfig(c => c.ShowTimeline = v); } };
        panel.Controls.Add(_showTimelineCheck);
        cy += 45;

        _alwaysOnTopCheck = new SettingCheck("Поверх всех окон", "Виджет остаётся видимым впереди остальных окон")
        {
            Location = new Point(Pad, cy),
            Width = innerW,
            BackColor = UiTheme.BgPanel,
        };
        _alwaysOnTopCheck.CheckedChanged += (_, _) => { if (!_updating) { var v = _alwaysOnTopCheck.Checked; _controller.UpdateConfig(c => c.AlwaysOnTop = v); } };
        panel.Controls.Add(_alwaysOnTopCheck);
        cy += 42;
        FinishPanel(panel, cy, ref y);

        // ================= Окно и запуск =================
        panel = CreatePanel("Окно и запуск", y, out cy);
        cy = AddRowLabel(panel, "Позиция на экране", cy, innerW);
        _positionCombo = AddCombo(panel, Pad, cy, innerW);
        foreach (var p in ConfigStore.Positions) _positionCombo.Items.Add(p.Label);
        _positionCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_updating || _positionCombo.SelectedIndex < 0) return;
            var id = ConfigStore.PositionIds[_positionCombo.SelectedIndex];
            _controller.UpdateConfig(c =>
            {
                c.Position = id;
                if (id != "free")
                {
                    c.CustomX = null;
                    c.CustomY = null;
                }
            });
        };
        cy += 38;

        _resetPositionButton = AddButton(panel, "Сбросить позицию", ButtonKind.Ghost, Pad, cy, 180, 32);
        _resetPositionButton.Click += (_, _) => _controller.ResetPosition();
        AddWrapLabel(panel, "Вернуть виджет в правый верхний угол основного экрана",
            Pad + 192, cy + 1, innerW - 192, 11f, UiTheme.TextDim);
        cy += 42;

        _autostartCheck = new SettingCheck("Запускать при входе в Windows", "Автозагрузка переносимой версии виджета")
        {
            Location = new Point(Pad, cy),
            Width = innerW,
            BackColor = UiTheme.BgPanel,
        };
        _autostartCheck.CheckedChanged += (_, _) => { if (!_updating) { var v = _autostartCheck.Checked; _controller.UpdateConfig(c => c.Autostart = v); } };
        panel.Controls.Add(_autostartCheck);
        cy += 42;
        FinishPanel(panel, cy, ref y);

        // ================= Баланс DeepSeek =================
        panel = CreatePanel("Баланс DeepSeek", y, out cy);
        _showBalanceCheck = new SettingCheck("Показывать баланс DeepSeek", "Строка с балансом под обратным отсчётом")
        {
            Location = new Point(Pad, cy),
            Width = innerW,
            BackColor = UiTheme.BgPanel,
        };
        _showBalanceCheck.CheckedChanged += (_, _) => { if (!_updating) { var v = _showBalanceCheck.Checked; _controller.UpdateConfig(c => c.ShowBalance = v); } };
        panel.Controls.Add(_showBalanceCheck);
        cy += 48;

        cy = AddRowLabel(panel, "API-ключ", cy, innerW);
        _apiKeyBox = AddTextBox(panel, Pad, cy, innerW - 100, "sk-...");
        _apiKeyBox.UseSystemPasswordChar = true;
        _apiKeyBox.Leave += (_, _) => FlushApiKey();
        _apiKeyBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                FlushApiKey();
            }
        };
        _toggleKeyButton = AddButton(panel, "Показать", ButtonKind.Ghost, Pad + innerW - 92, cy - 2, 92, 32, 10.5f);
        _toggleKeyButton.Click += (_, _) =>
        {
            _apiKeyVisible = !_apiKeyVisible;
            _apiKeyBox.UseSystemPasswordChar = !_apiKeyVisible;
            _toggleKeyButton.Text = _apiKeyVisible ? "Скрыть" : "Показать";
        };
        cy += 36;

        var keyHint = AddWrapLabel(panel,
            "Хранится только локально в config.json и отправляется только на api.deepseek.com. Ключ сохраняется при выходе из поля или по кнопке «Проверить баланс».",
            Pad, cy, innerW, 11f, UiTheme.TextDim);
        cy += keyHint.Height + 12;

        cy = AddRowLabel(panel, "Интервал обновления баланса", cy, innerW);
        _intervalCombo = AddCombo(panel, Pad, cy, innerW);
        foreach (var m in ConfigStore.BalanceIntervals)
        {
            _intervalIds.Add(m);
            _intervalCombo.Items.Add(IntervalLabel(m));
        }
        _intervalCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_updating || _intervalCombo.SelectedIndex < 0) return;
            var minutes = _intervalIds[_intervalCombo.SelectedIndex];
            _controller.UpdateConfig(c => c.BalanceRefreshMin = minutes);
        };
        cy += 38;

        _checkBalanceButton = AddButton(panel, "Проверить баланс", ButtonKind.Primary, Pad, cy, 168, 32);
        _checkBalanceButton.Click += (_, _) =>
        {
            FlushApiKey();
            _controller.RefreshBalance(manual: true);
        };
        _balanceStatusLabel = AddLabel(panel, "Баланс: укажите API-ключ", Pad + 180, cy, innerW - 180, 36,
            11f, UiTheme.TextMuted, FontStyle.Bold, ContentAlignment.MiddleLeft);
        _balanceStatusLabel.AutoEllipsis = true;
        cy += 42;
        FinishPanel(panel, cy, ref y);

        // ================= Расписание пиковых часов =================
        panel = CreatePanel("Расписание пиковых часов", y, out cy);
        cy = AddRowLabel(panel, "Часовой пояс отображения", cy, innerW);
        _timezoneCombo = AddCombo(panel, Pad, cy, innerW);
        foreach (var z in TimeZones.PopularZones)
        {
            _zoneIds.Add(z.Id);
            _timezoneCombo.Items.Add($"{z.City} · {z.Id}");
        }
        _timezoneCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_updating || _timezoneCombo.SelectedIndex < 0 || _timezoneCombo.SelectedIndex >= _zoneIds.Count) return;
            var id = _zoneIds[_timezoneCombo.SelectedIndex];
            _controller.UpdateConfig(c => c.Timezone = id);
        };
        cy += 38;
        var tzHint = AddWrapLabel(panel, "Время отображения; пиковые часы DeepSeek заданы по МСК",
            Pad, cy, innerW, 11f, UiTheme.TextDim);
        cy += tzHint.Height + 10;

        var preview = new Panel
        {
            Location = new Point(Pad, cy),
            Size = new Size(innerW, 52),
            BackColor = Color.FromArgb(0x17, 0x1C, 0x3A),
        };
        _tzPreviewLabel = AddLabel(preview, "Пик: 04:00–07:00, 09:00–13:00 МСК", 10, 6, innerW - 20, 20,
            12f, UiTheme.TextSoft, FontStyle.Bold, ContentAlignment.MiddleLeft, preview.BackColor);
        _previewSubLabel = AddLabel(preview, "Сейчас: --:--:-- МСК (UTC+3) · пояс: Europe/Moscow", 10, 27, innerW - 20, 18,
            10.8f, UiTheme.TextDim, FontStyle.Regular, ContentAlignment.MiddleLeft, preview.BackColor);
        panel.Controls.Add(preview);
        cy += 62;

        cy = AddRowLabel(panel, "Свой IANA-пояс", cy, innerW);
        _customTzBox = AddTextBox(panel, Pad, cy, innerW - 104, "например, Europe/Lisbon или Asia/Kolkata");
        _customTzBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                ApplyCustomTimeZone();
            }
        };
        _applyCustomTzButton = AddButton(panel, "Применить", ButtonKind.Ghost, Pad + innerW - 96, cy - 2, 96, 32, 10.5f);
        _applyCustomTzButton.Click += (_, _) => ApplyCustomTimeZone();
        cy += 34;
        _customTzError = AddLabel(panel, "", Pad, cy, innerW, 18, 11f, UiTheme.ErrorText, FontStyle.Regular, ContentAlignment.MiddleLeft);
        cy += 22;

        cy = AddRowLabel(panel, "Окна пиковых часов (МСК)", cy, innerW);
        _windowsBox = AddTextBox(panel, Pad, cy, innerW, "04:00-07:00, 09:00-13:00");
        _windowsBox.Leave += (_, _) => ApplyWindowsField();
        _windowsBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                ApplyWindowsField();
            }
        };
        cy += 34;
        var winHint = AddWrapLabel(panel,
            "Формат ЧЧ:ММ–ЧЧ:ММ через запятую; пустое поле отключает расписание. Время окон всегда задаётся по МСК.",
            Pad, cy, innerW, 11f, UiTheme.TextDim);
        cy += winHint.Height + 4;
        _windowsError = AddLabel(panel, "", Pad, cy, innerW, 18, 11f, UiTheme.ErrorText, FontStyle.Regular, ContentAlignment.MiddleLeft);
        cy += 22;

        cy = AddRowLabel(panel, "Дни недели", cy, innerW);
        var dayGap = 6;
        var dayW = (innerW - dayGap * 6) / 7;
        for (var i = 0; i < 7; i++)
        {
            var toggle = new DayToggle
            {
                Text = Schedule.WeekdayCap[i],
                Location = new Point(Pad + i * (dayW + dayGap), cy),
                Size = new Size(dayW, 32),
                BackColor = UiTheme.BgPanel,
            };
            var index = i;
            toggle.CheckedChanged += (_, _) => { if (!_updating && _dayToggles[index] is not null) ApplyDaysFromToggles(); };
            panel.Controls.Add(toggle);
            _dayToggles[i] = toggle;
        }
        cy += 42;

        _honorCheck = new SettingCheck("Учитывать праздники КНР", "Государственные праздники КНР (2026–2027) — непиковое время весь день")
        {
            Location = new Point(Pad, cy),
            Width = innerW,
            BackColor = UiTheme.BgPanel,
        };
        _honorCheck.CheckedChanged += (_, _) => { if (!_updating) { var v = _honorCheck.Checked; _controller.UpdateConfig(c => c.HonorCnHolidays = v); } };
        panel.Controls.Add(_honorCheck);
        cy += 42;
        FinishPanel(panel, cy, ref y);

        // ================= О виджете =================
        panel = CreatePanel("О виджете", y, out cy);
        void AddInfoRow(string label, string value)
        {
            using var lf = UiTheme.Font(11.5f, FontStyle.Bold);
            using var vf = UiTheme.Font(11.5f, FontStyle.Regular);
            var lh = MeasureTextHeight(label, lf, 150);
            var vh = MeasureTextHeight(value, vf, innerW - 150);
            var h = Math.Max(lh, vh);
            AddLabel(panel, label, Pad, cy, 150, h, 11.5f, UiTheme.TextDim, FontStyle.Bold, ContentAlignment.TopLeft);
            AddLabel(panel, value, Pad + 150, cy, innerW - 150, h, 11.5f, UiTheme.TextSoft, FontStyle.Regular, ContentAlignment.TopLeft);
            cy += h + 8;
        }
        AddInfoRow("Версия", AppInfo.Version);
        AddInfoRow("Платформа", "Windows x64 · портативная сборка (C#/.NET 8 WinForms, self-contained)");
        AddInfoRow("Часовой пояс расчёта", "Москва (МСК, UTC+3), без перехода на летнее время");
        AddInfoRow("Стандартное расписание", "Пн–Пт: 04:00–07:00 и 09:00–13:00 МСК; выходные и праздники КНР — непик");
        AddInfoRow("Праздники КНР", "Государственные праздники на 2026–2027 годы (по пекинской дате)");

        AddLabel(panel, "Файл настроек", Pad, cy, 150, 20, 11.5f, UiTheme.TextDim, FontStyle.Bold, ContentAlignment.MiddleLeft);
        var pathBox = new TextBox
        {
            Location = new Point(Pad + 150, cy - 2),
            Width = innerW - 150,
            Text = _controller.ConfigPath,
            ReadOnly = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = UiTheme.InputBg,
            ForeColor = UiTheme.TextSoft,
            Font = UiTheme.Font(10.8f),
            TabStop = false,
            ShortcutsEnabled = true,
        };
        panel.Controls.Add(pathBox);
        cy += 30;

        _resetSettingsButton = AddButton(panel, "Сбросить настройки", ButtonKind.Danger, Pad, cy, 190, 32);
        _resetSettingsButton.Click += (_, _) => OnResetSettingsClick();
        _resetHint = AddWrapLabel(panel, "Вернуть все параметры к значениям по умолчанию",
            Pad + 202, cy + 2, innerW - 202, 11f, UiTheme.TextDim);
        cy += 42;
        FinishPanel(panel, cy, ref y);

        _footer = new SettingsFooter(_controller.OpenSite)
        {
            Location = new Point(PageLeft, y + 2),
            Width = PageWidth,
        };
        Controls.Add(_footer);
        AutoScrollMinSize = new Size(0, _footer.Bottom + 22);
    }

    // ------------------------------------------------------------------
    // Обновление из конфигурации
    // ------------------------------------------------------------------

    public void RefreshFromConfig()
    {
        var cfg = _controller.Config;
        _updating = true;
        try
        {
            SelectId(_themeCombo, ThemeCatalog.ThemeIds, cfg.Theme);
            SelectId(_scaleCombo, ThemeCatalog.ScaleIds, cfg.Scale);
            SelectId(_positionCombo, ConfigStore.PositionIds, cfg.Position);

            _opacitySlider.SetValueSilently(cfg.Opacity);
            _opacityValue.Text = $"{cfg.Opacity}%";

            _showSecondsCheck.SetCheckedSilently(cfg.ShowSeconds);
            _showTimelineCheck.SetCheckedSilently(cfg.ShowTimeline);
            _alwaysOnTopCheck.SetCheckedSilently(cfg.AlwaysOnTop);
            _autostartCheck.SetCheckedSilently(cfg.Autostart);
            _showBalanceCheck.SetCheckedSilently(cfg.ShowBalance);
            _honorCheck.SetCheckedSilently(cfg.HonorCnHolidays);

            if (!_apiKeyBox.Focused)
            {
                _apiKeyBox.Text = cfg.ApiKey;
            }

            EnsureIntervalItem(cfg.BalanceRefreshMin);
            var intervalIdx = _intervalIds.IndexOf(cfg.BalanceRefreshMin);
            if (intervalIdx >= 0 && intervalIdx < _intervalCombo.Items.Count)
                _intervalCombo.SelectedIndex = intervalIdx;

            EnsureZoneItem(cfg.Timezone);
            SelectId(_timezoneCombo, _zoneIds, cfg.Timezone);

            if (!_customTzBox.Focused)
            {
                _customTzBox.Text = "";
                _customTzError.Text = "";
            }

            if (!_windowsBox.Focused)
            {
                _windowsBox.Text = string.Join(", ", cfg.Windows);
                _windowsError.Text = "";
            }

            for (var i = 0; i < 7; i++)
                _dayToggles[i]?.SetCheckedSilently(cfg.Days.Contains(i));
        }
        finally
        {
            _updating = false;
        }

        UpdateBalanceStatus(_controller.CurrentBalance);
        UpdateDynamic();
    }

    private static void SelectId(DarkComboBox combo, IReadOnlyList<string> ids, string id)
    {
        for (var i = 0; i < ids.Count; i++)
        {
            if (!string.Equals(ids[i], id, StringComparison.Ordinal)) continue;
            if (i < combo.Items.Count) combo.SelectedIndex = i;
            return;
        }
    }

    private static void SelectId(DarkComboBox combo, IReadOnlyList<int> ids, int id)
    {
        for (var i = 0; i < ids.Count; i++)
        {
            if (ids[i] != id) continue;
            if (i < combo.Items.Count) combo.SelectedIndex = i;
            return;
        }
    }

    private static string IntervalLabel(int minutes)
    {
        var mod10 = minutes % 10;
        var mod100 = minutes % 100;
        string unit;
        if (mod10 == 1 && mod100 != 11) unit = "минуту";
        else if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) unit = "минуты";
        else unit = "минут";
        return $"Каждые {minutes} {unit}";
    }

    private void EnsureIntervalItem(int minutes)
    {
        if (_intervalIds.Contains(minutes)) return;
        _intervalIds.Add(minutes);
        _intervalCombo.Items.Add(IntervalLabel(minutes));
    }

    private void EnsureZoneItem(string tz)
    {
        if (_zoneIds.Contains(tz)) return;
        _zoneIds.Add(tz);
        var city = TimeZones.TimezoneLabel(tz);
        _timezoneCombo.Items.Add(city == tz ? tz : $"{city} · {tz}");
    }

    public void UpdateBalanceStatus(BalanceState? state)
    {
        if (_balanceStatusLabel is null) return;
        var st = state ?? new BalanceState();
        var fmt = Balance.FormatBalance(st);
        var text = fmt.Text;
        if (st.Status == "ok" && st.FetchedAt > 0)
        {
            var tz = _controller.Config.Timezone;
            text += $" · обновлено {TimeZones.FormatClock(st.FetchedAt, tz, true)} {TimeZones.ZoneAbbr(st.FetchedAt, tz)}";
        }
        _balanceStatusLabel.Text = text;
        _balanceStatusLabel.ForeColor = fmt.Tone switch
        {
            "normal" => UiTheme.Ok,
            "warn" => UiTheme.Warn,
            "error" => UiTheme.ErrorText,
            _ => UiTheme.TextMuted,
        };
    }

    public void UpdateDynamic()
    {
        if (!Visible || _tzPreviewLabel is null || _previewSubLabel is null) return;
        var cfg = _controller.Config;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var st = Schedule.GetState(now, cfg);
        var disp = TimeZones.BuildDisplay(st, now, cfg);
        List<PeakWindow> parsed;
        try
        {
            parsed = Schedule.ParseWindows(cfg.Windows);
        }
        catch (FormatException)
        {
            parsed = new List<PeakWindow>();
        }

        string line1;
        if (disp.Windows.Count == 0)
        {
            line1 = "Пик: расписание отключено (окна не заданы)";
        }
        else
        {
            var displayLabels = string.Join(", ", disp.Windows.Select(w => w.Label));
            var mskLabels = string.Join(", ", parsed.Select(w => w.Label));
            if (disp.Tz == TimeZones.DefaultZone)
                line1 = $"Пик: {displayLabels} МСК";
            else
                line1 = $"Пик ({disp.Abbr}): {displayLabels} · МСК: {mskLabels}";
        }
        if (_tzPreviewLabel.Text != line1) _tzPreviewLabel.Text = line1;
        var nowClock = TimeZones.FormatClock(now, cfg.Timezone, true);
        var line2 = $"Сейчас: {nowClock} {disp.Abbr} ({disp.OffsetText}) · пояс: {disp.Tz}";
        if (_previewSubLabel.Text != line2) _previewSubLabel.Text = line2;
        UpdateBalanceStatus(_controller.CurrentBalance);
    }

    // ------------------------------------------------------------------
    // Обработчики полей
    // ------------------------------------------------------------------

    public void FlushApiKey()
    {
        if (_updating || _apiKeyBox is null) return;
        var value = _apiKeyBox.Text.Trim();
        if (_apiKeyBox.Text != value) _apiKeyBox.Text = value;
        if (string.Equals(value, _controller.Config.ApiKey, StringComparison.Ordinal)) return;
        _controller.UpdateConfig(c => c.ApiKey = value);
    }

    private void ApplyCustomTimeZone()
    {
        if (_updating) return;
        var raw = _customTzBox.Text.Trim();
        if (raw.Length == 0)
        {
            _customTzError.Text = "Укажите IANA-пояс, например Europe/Lisbon или Asia/Tokyo";
            _customTzBox.Focus();
            return;
        }
        var canonical = TimeZones.CanonicalTimeZone(raw);
        if (canonical is null)
        {
            _customTzError.Text = $"Неизвестный IANA-пояс: «{raw}». Пример: Europe/Lisbon или Asia/Tokyo";
            _customTzBox.Focus();
            return;
        }
        _customTzError.Text = "";
        _customTzBox.Text = "";
        if (!string.Equals(canonical, _controller.Config.Timezone, StringComparison.Ordinal))
            _controller.UpdateConfig(c => c.Timezone = canonical);
        else
            RefreshFromConfig();
    }

    private void ApplyWindowsField()
    {
        if (_updating) return;
        var raw = _windowsBox.Text.Trim();
        List<PeakWindow> parsed;
        try
        {
            parsed = Schedule.ParseWindows(raw);
        }
        catch (FormatException ex)
        {
            _windowsError.Text = ex.Message;
            return;
        }
        _windowsError.Text = "";
        var canonical = string.Join(", ", parsed.Select(w => w.Label.Replace('–', '-')));
        if (_windowsBox.Text != canonical) _windowsBox.Text = canonical;
        var current = string.Join(", ", _controller.Config.Windows);
        if (string.Equals(canonical, current, StringComparison.Ordinal)) return;
        var list = parsed.Select(w => w.Label.Replace('–', '-')).ToList();
        _controller.UpdateConfig(c => c.Windows = list);
    }

    private void ApplyDaysFromToggles()
    {
        if (_updating) return;
        var days = new List<int>();
        for (var i = 0; i < 7; i++)
        {
            if (_dayToggles[i]?.Checked == true) days.Add(i);
        }
        if (days.SequenceEqual(_controller.Config.Days)) return;
        _controller.UpdateConfig(c => c.Days = days);
    }

    private void OnResetSettingsClick()
    {
        if (!_resetArmed)
        {
            _resetArmed = true;
            _resetHint.Text = "Нажмите ещё раз, чтобы сбросить все настройки";
            _resetHint.ForeColor = UiTheme.Warn;
            _resetTimer.Stop();
            _resetTimer.Start();
            return;
        }
        DisarmReset();
        _apiKeyBox.Text = "";
        _controller.ResetAllSettings();
    }

    private void DisarmReset()
    {
        _resetArmed = false;
        _resetTimer.Stop();
        if (_resetHint is not null)
        {
            _resetHint.Text = "Вернуть все параметры к значениям по умолчанию";
            _resetHint.ForeColor = UiTheme.TextDim;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _resetTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
