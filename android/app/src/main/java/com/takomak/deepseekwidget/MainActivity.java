package com.takomak.deepseekwidget;

import android.app.Activity;
import android.appwidget.AppWidgetManager;
import android.content.ActivityNotFoundException;
import android.content.ComponentName;
import android.content.Context;
import android.content.Intent;
import android.content.res.ColorStateList;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.text.InputType;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.AdapterView;
import android.widget.ArrayAdapter;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.RadioButton;
import android.widget.RadioGroup;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.Spinner;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;

import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** Настройки виджета DeepSeek (только android.*, без AndroidX). */
public class MainActivity extends Activity {

    private static final String[] WEEKDAYS = {"Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс"};

    private static final String[] ZONE_IDS = {
            "Europe/Moscow",
            "Europe/Kaliningrad",
            "Europe/Berlin",
            "Europe/London",
            "Europe/Istanbul",
            "Asia/Yekaterinburg",
            "Asia/Novosibirsk",
            "Asia/Vladivostok",
            "Asia/Dubai",
            "Asia/Almaty",
            "Asia/Shanghai",
            "Asia/Tokyo",
            "Asia/Singapore",
            "Asia/Kolkata",
            "America/New_York",
            "America/Los_Angeles",
            "UTC"
    };
    private static final String CUSTOM_ZONE_LABEL = "Другой (ввести IANA)";

    private static final int COLOR_TEXT = Color.parseColor("#F7F8FF");
    private static final int COLOR_MUTED = Color.parseColor("#9DA6C9");
    private static final int COLOR_DIM = Color.parseColor("#7C88AB");
    private static final int COLOR_ACCENT = Color.parseColor("#8E7CFF");
    private static final int COLOR_ERROR = Color.parseColor("#FF8F5E");

    private RadioGroup themeGroup;
    private RadioGroup sizeGroup;
    private Switch showBalanceSwitch;
    private Switch timelineSwitch;
    private SeekBar opacitySeek;
    private TextView opacityLabel;
    private EditText apiKeyInput;
    private EditText windowsInput;
    private CheckBox honorCheck;
    private final CheckBox[] dayChecks = new CheckBox[7];
    private Spinner zoneSpinner;
    private EditText customZoneInput;
    private TextView scheduleError;
    private TextView zoneError;
    private TextView balanceLineView;

    private boolean zoneLoading = true;
    private int lastZonePosition = 0;

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        getWindow().setStatusBarColor(Color.parseColor("#0B1024"));
        getWindow().setNavigationBarColor(Color.parseColor("#0B1024"));

        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setBackgroundColor(Color.parseColor("#0B1024"));

        LinearLayout content = new LinearLayout(this);
        content.setOrientation(LinearLayout.VERTICAL);
        content.setPadding(dp(18), dp(20), dp(18), dp(28));
        scroll.addView(content, new ScrollView.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        setContentView(scroll);

        TextView title = makeText("DeepSeek Виджет", 26, true, COLOR_TEXT);
        content.addView(title, matchWrap());
        TextView subtitle = makeText("Пиковые часы DeepSeek API и баланс · время отображения настраивается", 13, false, COLOR_MUTED);
        LinearLayout.LayoutParams subLp = matchWrap();
        subLp.topMargin = dp(4);
        subLp.bottomMargin = dp(18);
        content.addView(subtitle, subLp);

        buildThemePanel(content);
        buildWidgetPanel(content);
        buildApiPanel(content);
        buildSchedulePanel(content);
        buildTimezonePanel(content);
        buildAboutPanel(content);

        loadSettings();
    }

    private void buildThemePanel(LinearLayout parent) {
        LinearLayout panel = addPanel(parent, "Оформление");
        panel.addView(makeLabel("Тема виджета"), matchWrap());

        themeGroup = new RadioGroup(this);
        themeGroup.setOrientation(RadioGroup.VERTICAL);
        for (int i = 0; i < ThemePalette.KEYS.length; i++) {
            RadioButton rb = new RadioButton(this);
            rb.setId(View.generateViewId());
            rb.setTag(ThemePalette.KEYS[i]);
            rb.setText(ThemePalette.TITLES[i]);
            rb.setTextColor(COLOR_TEXT);
            rb.setTextSize(TypedValue.COMPLEX_UNIT_SP, 14);
            rb.setButtonTintList(ColorStateList.valueOf(COLOR_ACCENT));
            rb.setPadding(0, dp(2), 0, dp(2));
            themeGroup.addView(rb);
        }
        panel.addView(themeGroup, matchWrap());
    }

    private void buildWidgetPanel(LinearLayout parent) {
        LinearLayout panel = addPanel(parent, "Виджет");

        panel.addView(makeLabel("Размер виджета"), matchWrap());
        sizeGroup = new RadioGroup(this);
        sizeGroup.setOrientation(RadioGroup.VERTICAL);
        String[] sizes = {
                "Мини · 2×2",
                "Обычный · 4×2",
                "Крупный · 4×3",
                "Большой · 4×4"
        };
        for (int i = 0; i < sizes.length; i++) {
            RadioButton rb = new RadioButton(this);
            rb.setId(View.generateViewId());
            rb.setTag(i);
            rb.setText(sizes[i]);
            rb.setTextColor(COLOR_TEXT);
            rb.setTextSize(TypedValue.COMPLEX_UNIT_SP, 14);
            rb.setButtonTintList(ColorStateList.valueOf(COLOR_ACCENT));
            rb.setPadding(0, dp(2), 0, dp(2));
            sizeGroup.addView(rb);
        }
        panel.addView(sizeGroup, matchWrap());

        TextView sizeHint = makeText("Кнопка ниже добавляет виджет выбранного размера. Все 4 размера также доступны в меню виджетов лаунчера.",
                11, false, COLOR_DIM);
        sizeHint.setPadding(0, dp(4), 0, dp(10));
        panel.addView(sizeHint, matchWrap());

        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER_VERTICAL);
        TextView label = makeText("Показывать баланс DeepSeek", 14, false, COLOR_TEXT);
        row.addView(label, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));

        showBalanceSwitch = new Switch(this);
        showBalanceSwitch.setShowText(false);
        showBalanceSwitch.setThumbTintList(ColorStateList.valueOf(COLOR_ACCENT));
        showBalanceSwitch.setTrackTintList(ColorStateList.valueOf(Color.parseColor("#4A567C")));
        row.addView(showBalanceSwitch, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        panel.addView(row, matchWrap());

        TextView hint = makeText("Строка «Баланс DeepSeek: ¥ 12.34» внизу карточки виджета.", 11, false, COLOR_DIM);
        hint.setPadding(0, dp(6), 0, dp(10));
        panel.addView(hint, matchWrap());

        LinearLayout timelineRow = new LinearLayout(this);
        timelineRow.setOrientation(LinearLayout.HORIZONTAL);
        timelineRow.setGravity(Gravity.CENTER_VERTICAL);
        TextView timelineLabel = makeText("Показывать шкалу 24 часов", 14, false, COLOR_TEXT);
        timelineRow.addView(timelineLabel, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));

        timelineSwitch = new Switch(this);
        timelineSwitch.setShowText(false);
        timelineSwitch.setThumbTintList(ColorStateList.valueOf(COLOR_ACCENT));
        timelineSwitch.setTrackTintList(ColorStateList.valueOf(Color.parseColor("#4A567C")));
        timelineRow.addView(timelineSwitch, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        panel.addView(timelineRow, matchWrap());

        TextView timelineHint = makeText("Полоса суток 00:00–24:00 с пиковыми окнами, маркером текущего времени и подписями в выбранном часовом поясе.",
                11, false, COLOR_DIM);
        timelineHint.setPadding(0, dp(6), 0, dp(12));
        panel.addView(timelineHint, matchWrap());

        opacityLabel = makeText("Непрозрачность: 100%", 13, false, COLOR_TEXT);
        panel.addView(opacityLabel, matchWrap());

        opacitySeek = new SeekBar(this);
        opacitySeek.setMax(WidgetPrefs.OPACITY_MAX - WidgetPrefs.OPACITY_MIN);
        opacitySeek.setProgressTintList(ColorStateList.valueOf(COLOR_ACCENT));
        opacitySeek.setProgressBackgroundTintList(ColorStateList.valueOf(Color.parseColor("#33406A")));
        opacitySeek.setThumbTintList(ColorStateList.valueOf(COLOR_ACCENT));
        opacitySeek.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            @Override
            public void onProgressChanged(SeekBar seekBar, int progress, boolean fromUser) {
                updateOpacityLabel();
            }

            @Override
            public void onStartTrackingTouch(SeekBar seekBar) {
            }

            @Override
            public void onStopTrackingTouch(SeekBar seekBar) {
            }
        });
        panel.addView(opacitySeek, matchWrap());

        TextView opacityHint = makeText("От 45 до 100 %. Чем меньше значение, тем прозрачнее карточка виджета.",
                11, false, COLOR_DIM);
        opacityHint.setPadding(0, dp(2), 0, 0);
        panel.addView(opacityHint, matchWrap());
    }

    private void updateOpacityLabel() {
        if (opacitySeek == null || opacityLabel == null) {
            return;
        }
        int value = WidgetPrefs.OPACITY_MIN + opacitySeek.getProgress();
        opacityLabel.setText("Непрозрачность: " + value + "%");
    }

    private void buildApiPanel(LinearLayout parent) {
        LinearLayout panel = addPanel(parent, "API-ключ DeepSeek");

        TextView hint = makeText("Ключ создаётся на platform.deepseek.com/api_keys и хранится только на этом устройстве.", 12, false, COLOR_MUTED);
        LinearLayout.LayoutParams hintLp = matchWrap();
        hintLp.bottomMargin = dp(8);
        panel.addView(hint, hintLp);

        apiKeyInput = makeEditText("sk-...");
        apiKeyInput.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        apiKeyInput.setSingleLine(true);
        LinearLayout.LayoutParams keyLp = matchWrap();
        keyLp.bottomMargin = dp(12);
        panel.addView(apiKeyInput, keyLp);

        LinearLayout buttons = new LinearLayout(this);
        buttons.setOrientation(LinearLayout.HORIZONTAL);

        Button checkButton = makeButton("Проверить баланс", false);
        LinearLayout.LayoutParams checkLp = new LinearLayout.LayoutParams(
                0, dp(48), 1f);
        checkLp.rightMargin = dp(8);
        checkButton.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                onCheckBalanceClicked();
            }
        });
        buttons.addView(checkButton, checkLp);

        Button saveButton = makeButton("Сохранить", true);
        saveButton.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                onSaveClicked();
            }
        });
        buttons.addView(saveButton, new LinearLayout.LayoutParams(0, dp(48), 1f));
        panel.addView(buttons, matchWrap());

        balanceLineView = makeText("", 12, false, COLOR_ACCENT);
        balanceLineView.setPadding(0, dp(10), 0, 0);
        panel.addView(balanceLineView, matchWrap());
    }

    private void buildSchedulePanel(LinearLayout parent) {
        LinearLayout panel = addPanel(parent, "Расписание пиков (МСК)");
        panel.addView(makeLabel("Окна пиковых часов (МСК)"), matchWrap());

        windowsInput = makeEditText("04:00-07:00, 09:00-13:00");
        windowsInput.setInputType(InputType.TYPE_CLASS_TEXT
                | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        windowsInput.setSingleLine(true);
        LinearLayout.LayoutParams winLp = matchWrap();
        winLp.bottomMargin = dp(6);
        panel.addView(windowsInput, winLp);

        TextView winHint = makeText("Через запятую, формат ЧЧ:ММ-ЧЧ:ММ. По умолчанию 04:00-07:00, 09:00-13:00 МСК; окна заданы по московскому времени.", 11, false, COLOR_DIM);
        LinearLayout.LayoutParams winHintLp = matchWrap();
        winHintLp.bottomMargin = dp(12);
        panel.addView(winHint, winHintLp);

        panel.addView(makeLabel("Дни недели"), matchWrap());
        LinearLayout row1 = new LinearLayout(this);
        row1.setOrientation(LinearLayout.HORIZONTAL);
        LinearLayout row2 = new LinearLayout(this);
        row2.setOrientation(LinearLayout.HORIZONTAL);
        for (int i = 0; i < 7; i++) {
            final CheckBox cb = new CheckBox(this);
            cb.setText(WEEKDAYS[i]);
            cb.setTextColor(COLOR_TEXT);
            cb.setTextSize(TypedValue.COMPLEX_UNIT_SP, 13);
            cb.setButtonTintList(ColorStateList.valueOf(COLOR_ACCENT));
            cb.setPadding(0, 0, 0, 0);
            cb.setMinWidth(0);
            cb.setMinimumWidth(0);
            cb.setGravity(Gravity.CENTER_VERTICAL);
            dayChecks[i] = cb;
            LinearLayout target = i < 4 ? row1 : row2;
            target.addView(cb, new LinearLayout.LayoutParams(
                    0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));
        }
        View spacer = new View(this);
        row2.addView(spacer, new LinearLayout.LayoutParams(0, 1, 1f));
        panel.addView(row1, matchWrap());
        panel.addView(row2, matchWrap());

        honorCheck = new CheckBox(this);
        honorCheck.setText("Учитывать праздники КНР");
        honorCheck.setTextColor(COLOR_TEXT);
        honorCheck.setTextSize(TypedValue.COMPLEX_UNIT_SP, 13);
        honorCheck.setButtonTintList(ColorStateList.valueOf(COLOR_ACCENT));
        LinearLayout.LayoutParams honorLp = matchWrap();
        honorLp.topMargin = dp(8);
        panel.addView(honorCheck, honorLp);

        TextView honorHint = makeText("Государственные праздники КНР (2026–2027) — непик весь день (по пекинской дате).", 11, false, COLOR_DIM);
        panel.addView(honorHint, matchWrap());

        scheduleError = makeText("", 12, false, COLOR_ERROR);
        scheduleError.setVisibility(View.GONE);
        scheduleError.setPadding(0, dp(8), 0, 0);
        panel.addView(scheduleError, matchWrap());
    }

    private void buildTimezonePanel(LinearLayout parent) {
        LinearLayout panel = addPanel(parent, "Часовой пояс отображения");

        TextView hint = makeText("Время отображения; пиковые часы DeepSeek заданы по МСК", 12, false, COLOR_MUTED);
        LinearLayout.LayoutParams hintLp = matchWrap();
        hintLp.bottomMargin = dp(10);
        panel.addView(hint, hintLp);

        final List<String> items = new ArrayList<>();
        Collections.addAll(items, ZONE_IDS);
        items.add(CUSTOM_ZONE_LABEL);

        ArrayAdapter<String> adapter = new ArrayAdapter<String>(
                this, android.R.layout.simple_spinner_item, items) {
            @Override
            public View getView(int position, View convertView, ViewGroup parent) {
                View v = super.getView(position, convertView, parent);
                if (v instanceof TextView) {
                    TextView tv = (TextView) v;
                    tv.setTextColor(COLOR_TEXT);
                    tv.setTextSize(TypedValue.COMPLEX_UNIT_SP, 14);
                    tv.setPadding(dp(4), dp(8), dp(4), dp(8));
                }
                return v;
            }

            @Override
            public View getDropDownView(int position, View convertView, ViewGroup parent) {
                View v = super.getDropDownView(position, convertView, parent);
                if (v instanceof TextView) {
                    TextView tv = (TextView) v;
                    tv.setTextColor(COLOR_TEXT);
                    tv.setBackgroundColor(Color.parseColor("#151B36"));
                    tv.setTextSize(TypedValue.COMPLEX_UNIT_SP, 14);
                    tv.setPadding(dp(14), dp(10), dp(14), dp(10));
                }
                return v;
            }
        };
        adapter.setDropDownViewResource(android.R.layout.simple_spinner_dropdown_item);

        zoneSpinner = new Spinner(this);
        zoneSpinner.setAdapter(adapter);
        zoneSpinner.setBackgroundTintList(ColorStateList.valueOf(COLOR_ACCENT));
        LinearLayout.LayoutParams spinLp = matchWrap();
        spinLp.bottomMargin = dp(8);
        panel.addView(zoneSpinner, spinLp);

        zoneSpinner.setOnItemSelectedListener(new AdapterView.OnItemSelectedListener() {
            @Override
            public void onItemSelected(AdapterView<?> parent, View view, int position, long id) {
                if (zoneLoading) {
                    lastZonePosition = position;
                    return;
                }
                if (position != lastZonePosition) {
                    lastZonePosition = position;
                    if (position < ZONE_IDS.length) {
                        if (!customZoneInput.getText().toString().trim().isEmpty()) {
                            customZoneInput.setText("");
                        }
                    } else {
                        customZoneInput.requestFocus();
                    }
                }
                zoneError.setVisibility(View.GONE);
            }

            @Override
            public void onNothingSelected(AdapterView<?> parent) {
            }
        });

        customZoneInput = makeEditText("Свой IANA-идентификатор, например Asia/Kolkata");
        customZoneInput.setInputType(InputType.TYPE_CLASS_TEXT
                | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        customZoneInput.setSingleLine(true);
        LinearLayout.LayoutParams customLp = matchWrap();
        customLp.bottomMargin = dp(6);
        panel.addView(customZoneInput, customLp);

        TextView customHint = makeText("Необязательно. Если поле заполнено, используется указанный здесь IANA-идентификатор (приоритетнее списка).", 11, false, COLOR_DIM);
        panel.addView(customHint, matchWrap());

        zoneError = makeText("", 12, false, COLOR_ERROR);
        zoneError.setVisibility(View.GONE);
        zoneError.setPadding(0, dp(8), 0, 0);
        panel.addView(zoneError, matchWrap());
    }

    private void buildAboutPanel(LinearLayout parent) {
        LinearLayout panel = addPanel(parent, "Виджет и о приложении");

        Button pinButton = makeButton("Добавить виджет на главный экран", true);
        pinButton.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                requestPinWidget();
            }
        });
        LinearLayout.LayoutParams pinLp = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, dp(48));
        pinLp.bottomMargin = dp(12);
        panel.addView(pinButton, pinLp);

        TextView site = makeText("Сайт разработчика: https://takomak2012-cyber.github.io/", 13, false, COLOR_ACCENT);
        site.setPaintFlags(site.getPaintFlags() | Paint.UNDERLINE_TEXT_FLAG);
        site.setPadding(0, dp(4), 0, dp(4));
        site.setOnClickListener(new View.OnClickListener() {
            @Override
            public void onClick(View v) {
                openSite();
            }
        });
        LinearLayout.LayoutParams siteLp = matchWrap();
        siteLp.bottomMargin = dp(8);
        panel.addView(site, siteLp);

        TextView version = makeText("Версия " + BuildConfig.VERSION_NAME, 12, false, COLOR_MUTED);
        panel.addView(version, matchWrap());
    }

    private void loadSettings() {
        String themeKey = WidgetPrefs.getTheme(this);
        int themeIndex = ThemePalette.indexOfKey(themeKey);
        if (themeIndex >= 0 && themeIndex < themeGroup.getChildCount()) {
            ((RadioButton) themeGroup.getChildAt(themeIndex)).setChecked(true);
        }

        showBalanceSwitch.setChecked(WidgetPrefs.getShowBalance(this));
        int savedSize = WidgetPrefs.getWidgetSize(this);
        for (int i = 0; i < sizeGroup.getChildCount(); i++) {
            View child = sizeGroup.getChildAt(i);
            if (child instanceof RadioButton && child.getTag() instanceof Integer
                    && (Integer) child.getTag() == savedSize) {
                sizeGroup.check(child.getId());
                break;
            }
        }
        timelineSwitch.setChecked(WidgetPrefs.getShowTimeline(this));
        opacitySeek.setProgress(WidgetPrefs.getOpacity(this) - WidgetPrefs.OPACITY_MIN);
        updateOpacityLabel();
        apiKeyInput.setText(WidgetPrefs.getApiKey(this));
        windowsInput.setText(WidgetPrefs.getWindowsRaw(this));

        int mask = WidgetPrefs.getDaysMask(this);
        for (int i = 0; i < 7; i++) {
            dayChecks[i].setChecked((mask & (1 << i)) != 0);
        }
        honorCheck.setChecked(WidgetPrefs.getHonor(this));

        String savedZone = WidgetPrefs.getDisplayZoneRaw(this);
        int zoneIndex = indexOfZone(savedZone);
        zoneLoading = true;
        if (zoneIndex >= 0) {
            zoneSpinner.setSelection(zoneIndex, false);
            lastZonePosition = zoneIndex;
            customZoneInput.setText("");
        } else {
            zoneSpinner.setSelection(ZONE_IDS.length, false);
            lastZonePosition = ZONE_IDS.length;
            customZoneInput.setText(savedZone);
        }
        zoneSpinner.post(new Runnable() {
            @Override
            public void run() {
                lastZonePosition = zoneSpinner.getSelectedItemPosition();
                zoneLoading = false;
            }
        });

        updateBalanceView();
    }

    private static int indexOfZone(String zoneId) {
        if (zoneId == null) {
            return -1;
        }
        for (int i = 0; i < ZONE_IDS.length; i++) {
            if (ZONE_IDS[i].equals(zoneId)) {
                return i;
            }
        }
        return -1;
    }

    private boolean collectAndSave() {
        scheduleError.setVisibility(View.GONE);
        zoneError.setVisibility(View.GONE);

        String windowsText = windowsInput.getText().toString().trim();
        List<PeakLogic.PeakWindow> windows;
        try {
            windows = PeakLogic.parseWindows(windowsText);
        } catch (IllegalArgumentException e) {
            scheduleError.setText(e.getMessage());
            scheduleError.setVisibility(View.VISIBLE);
            windowsInput.requestFocus();
            return false;
        }
        String canonicalWindows = PeakLogic.formatWindowsPlain(windows);

        String customZone = customZoneInput.getText().toString().trim();
        String zoneId;
        if (!customZone.isEmpty()) {
            if (!TimeZones.isValid(customZone)) {
                zoneError.setText("Неизвестный часовой пояс: «" + customZone
                        + "». Укажите IANA-идентификатор, например Asia/Kolkata.");
                zoneError.setVisibility(View.VISIBLE);
                customZoneInput.requestFocus();
                return false;
            }
            zoneId = customZone;
        } else {
            int position = zoneSpinner.getSelectedItemPosition();
            if (position < 0 || position >= ZONE_IDS.length) {
                zoneError.setText("Укажите IANA-идентификатор часового пояса, например Asia/Kolkata.");
                zoneError.setVisibility(View.VISIBLE);
                customZoneInput.requestFocus();
                return false;
            }
            zoneId = ZONE_IDS[position];
        }

        String themeKey = ThemePalette.KEYS[0];
        int checkedId = themeGroup.getCheckedRadioButtonId();
        if (checkedId != View.NO_ID) {
            View checked = themeGroup.findViewById(checkedId);
            if (checked != null && checked.getTag() instanceof String) {
                themeKey = (String) checked.getTag();
            }
        }

        int daysMask = 0;
        for (int i = 0; i < 7; i++) {
            if (dayChecks[i].isChecked()) {
                daysMask |= (1 << i);
            }
        }

        String apiKey = apiKeyInput.getText().toString().trim();
        boolean showBalance = showBalanceSwitch.isChecked();
        boolean honor = honorCheck.isChecked();
        boolean showTimeline = timelineSwitch.isChecked();
        int opacity = WidgetPrefs.OPACITY_MIN + opacitySeek.getProgress();
        int widgetSize = selectedWidgetSize();

        WidgetPrefs.saveSettings(this, themeKey, showBalance, apiKey,
                canonicalWindows, daysMask, honor, zoneId,
                opacity, showTimeline, widgetSize);
        DeepSeekWidgetProvider.updateAllWidgets(this);
        updateBalanceView();
        return true;
    }

    private void onSaveClicked() {
        if (!collectAndSave()) {
            return;
        }
        String key = WidgetPrefs.getApiKey(this).trim();
        if (key.isEmpty()) {
            WidgetPrefs.clearBalance(this);
            DeepSeekWidgetProvider.updateAllWidgets(this);
            updateBalanceView();
        } else if (WidgetPrefs.shouldRefreshBalance(this, key)) {
            fetchBalance();
        }
        Toast.makeText(this, "Сохранено", Toast.LENGTH_SHORT).show();
    }

    private void onCheckBalanceClicked() {
        if (!collectAndSave()) {
            return;
        }
        String key = WidgetPrefs.getApiKey(this).trim();
        if (key.isEmpty()) {
            WidgetPrefs.clearBalance(this);
            DeepSeekWidgetProvider.updateAllWidgets(this);
            updateBalanceView();
            Toast.makeText(this, "Укажите API-ключ DeepSeek", Toast.LENGTH_SHORT).show();
            return;
        }
        fetchBalance();
    }

    private void fetchBalance() {
        final String key = WidgetPrefs.getApiKey(this).trim();
        if (key.isEmpty()) {
            updateBalanceView();
            return;
        }
        balanceLineView.setTextColor(COLOR_ACCENT);
        balanceLineView.setText("Баланс DeepSeek: проверка…");
        BalanceFetcher.fetch(this, key, new BalanceFetcher.Callback() {
            @Override
            public void onResult(BalanceFetcher.Result result) {
                Context app = getApplicationContext();
                try {
                    DeepSeekWidgetProvider.updateAllWidgets(app);
                } catch (Throwable ignored) {
                }
                if (!isFinishing() && !isDestroyed()) {
                    updateBalanceView();
                }
            }
        });
    }

    private void updateBalanceView() {
        if (balanceLineView == null) {
            return;
        }
        String line = WidgetPrefs.getBalanceLine(this);
        balanceLineView.setText(line);
        if (line.startsWith("Баланс: нет связи")) {
            balanceLineView.setTextColor(COLOR_ERROR);
        } else if (line.startsWith("Баланс: укажите")) {
            balanceLineView.setTextColor(COLOR_MUTED);
        } else {
            balanceLineView.setTextColor(COLOR_ACCENT);
        }
    }

    private int selectedWidgetSize() {
        if (sizeGroup != null) {
            int checkedId = sizeGroup.getCheckedRadioButtonId();
            if (checkedId != View.NO_ID) {
                View checked = sizeGroup.findViewById(checkedId);
                if (checked != null && checked.getTag() instanceof Integer) {
                    return Math.max(0, Math.min(3, (Integer) checked.getTag()));
                }
            }
        }
        return WidgetPrefs.getWidgetSize(this);
    }

    private void requestPinWidget() {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.O) {
            Toast.makeText(this,
                    "Добавление виджета с экрана настроек доступно с Android 8.0. Добавьте виджет через меню главного экрана.",
                    Toast.LENGTH_LONG).show();
            return;
        }
        AppWidgetManager manager = AppWidgetManager.getInstance(this);
        if (!manager.isRequestPinAppWidgetSupported()) {
            Toast.makeText(this,
                    "Лаунчер не поддерживает запрос из приложения. Добавьте «DeepSeek Виджет» через меню главного экрана.",
                    Toast.LENGTH_LONG).show();
            return;
        }
        ComponentName provider = new ComponentName(this,
                DeepSeekWidgetProvider.PROVIDER_CLASSES[selectedWidgetSize()]);
        boolean requested = manager.requestPinAppWidget(provider, null, null);
        Toast.makeText(this,
                requested ? "Запрос на добавление виджета отправлен"
                        : "Не удалось запросить добавление. Добавьте виджет через меню главного экрана.",
                Toast.LENGTH_LONG).show();
    }

    private void openSite() {
        Intent intent = new Intent(Intent.ACTION_VIEW,
                Uri.parse("https://takomak2012-cyber.github.io/"));
        try {
            startActivity(intent);
        } catch (ActivityNotFoundException e) {
            Toast.makeText(this, "Не найдено приложение для открытия ссылки", Toast.LENGTH_SHORT).show();
        }
    }

    // ---------------------------------------------------------------- UI helpers

    private LinearLayout addPanel(LinearLayout parent, String heading) {
        LinearLayout panel = new LinearLayout(this);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setBackgroundResource(R.drawable.panel_bg);
        int pad = dp(16);
        panel.setPadding(pad, pad, pad, pad);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        lp.bottomMargin = dp(14);
        parent.addView(panel, lp);

        TextView title = makeText(heading, 15, true, COLOR_TEXT);
        LinearLayout.LayoutParams titleLp = matchWrap();
        titleLp.bottomMargin = dp(10);
        panel.addView(title, titleLp);
        return panel;
    }

    private TextView makeText(String text, float sp, boolean bold, int color) {
        TextView tv = new TextView(this);
        tv.setText(text);
        tv.setTextSize(TypedValue.COMPLEX_UNIT_SP, sp);
        tv.setTextColor(color);
        if (bold) {
            tv.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        }
        tv.setLineSpacing(0f, 1.1f);
        return tv;
    }

    private TextView makeLabel(String text) {
        TextView tv = makeText(text, 13, false, COLOR_TEXT);
        tv.setPadding(0, 0, 0, dp(6));
        return tv;
    }

    private EditText makeEditText(String hint) {
        EditText et = new EditText(this);
        et.setHint(hint);
        et.setTextSize(TypedValue.COMPLEX_UNIT_SP, 15);
        et.setTextColor(COLOR_TEXT);
        et.setHintTextColor(COLOR_DIM);
        et.setBackgroundTintList(ColorStateList.valueOf(COLOR_ACCENT));
        et.setPadding(dp(4), dp(8), dp(4), dp(10));
        return et;
    }

    private Button makeButton(String text, boolean primary) {
        Button button = new Button(this);
        button.setText(text);
        button.setTextSize(TypedValue.COMPLEX_UNIT_SP, 13);
        button.setAllCaps(false);
        button.setTextColor(Color.WHITE);
        button.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        button.setBackgroundResource(primary ? R.drawable.button_primary : R.drawable.button_secondary);
        button.setStateListAnimator(null);
        button.setPadding(dp(10), 0, dp(10), 0);
        button.setMinHeight(0);
        button.setMinimumHeight(0);
        button.setSingleLine(true);
        button.setGravity(Gravity.CENTER);
        return button;
    }

    private LinearLayout.LayoutParams matchWrap() {
        return new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
    }

    private int dp(int value) {
        return Math.round(value * getResources().getDisplayMetrics().density);
    }
}
