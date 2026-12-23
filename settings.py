#!/usr/bin/env python3
"""Окно настроек виджета DeepSeek Peak Widget (GTK4 + libadwaita)."""
from __future__ import annotations

import argparse
import os
import sys
import traceback
from pathlib import Path

import gi

gi.require_version("Gtk", "4.0")
gi.require_version("Adw", "1")
gi.require_version("Gdk", "4.0")
gi.require_version("Graphene", "1.0")

from gi.repository import Adw, Gdk, Gio, GLib, Graphene, Gtk  # noqa: E402

BASE_DIR = Path(__file__).resolve().parent
if str(BASE_DIR) not in sys.path:
    sys.path.insert(0, str(BASE_DIR))

import config as config_mod  # noqa: E402
import logic  # noqa: E402

APP_ID = "local.ubdol.DeepSeekPeakWidget.Settings"
AUTOSTART_PATH = Path(GLib.get_user_config_dir()) / "autostart" / "deepseek-peak-widget.desktop"
LAUNCHER_PATH = Path.home() / ".local" / "bin" / "deepseek-peak-widget"

SCHEDULE_DESC = (
    "Официальный график DeepSeek API: 01:00–04:00 и 06:00–10:00 UTC по будням, "
    "кроме государственных праздников КНР. По московскому времени (UTC+3): "
    "04:00–07:00 и 09:00–13:00."
)

CUSTOM_CSS = """
.day-toggle {
    padding: 0;
    min-width: 32px;
    min-height: 30px;
    font-weight: 600;
}
.days-box {
    margin-top: 4px;
    margin-bottom: 4px;
}
.info-value {
    font-feature-settings: "tnum" 1;
}
"""


def _autostart_enabled() -> bool:
    return AUTOSTART_PATH.exists()


def _set_autostart(enabled: bool) -> None:
    if enabled:
        AUTOSTART_PATH.parent.mkdir(parents=True, exist_ok=True)
        exec_cmd = str(LAUNCHER_PATH) if LAUNCHER_PATH.exists() else (
            f"{sys.executable} {BASE_DIR / 'deepseek_widget.py'}"
        )
        if " " in exec_cmd and not exec_cmd.startswith('"'):
            exec_cmd = f'"{exec_cmd}"'
        content = f"""[Desktop Entry]
Type=Application
Name=DeepSeek Peak Widget
Name[ru]=Виджет пиковых часов DeepSeek
Comment=Countdown to DeepSeek API peak hours
Exec={exec_cmd}
Icon=deepseek-peak-widget
Terminal=false
X-GNOME-Autostart-enabled=true
X-GNOME-Autostart-Delay=3
OnlyShowIn=GNOME;
"""
        AUTOSTART_PATH.write_text(content, encoding="utf-8")
        os.chmod(AUTOSTART_PATH, 0o644)
    else:
        try:
            AUTOSTART_PATH.unlink()
        except FileNotFoundError:
            pass


class SettingsWindow(Adw.PreferencesWindow):
    def __init__(self, app: Adw.Application, config_path: Path, snapshot_path: str | None = None):
        super().__init__()
        self.set_application(app)
        self.config_path = config_path
        self._snapshot_path = snapshot_path
        self._loading = True
        self.cfg = config_mod.load_config(config_path)
        self._win_group: Adw.PreferencesGroup | None = None
        self._windows_row: Adw.EntryRow | None = None
        self._day_buttons: dict[int, Gtk.ToggleButton] = {}

        self.set_title("Настройки виджета DeepSeek")
        self.set_default_size(580, 780)
        self.set_resizable(True)

        self._install_css()
        self._build_pages()
        self._load_values()
        self._loading = False

        if snapshot_path:
            GLib.timeout_add(1000, self._take_snapshot)

    def _install_css(self) -> None:
        provider = Gtk.CssProvider()
        provider.load_from_data(CUSTOM_CSS.encode("utf-8"))
        display = Gdk.Display.get_default()
        if display is not None:
            Gtk.StyleContext.add_provider_for_display(
                display, provider, Gtk.STYLE_PROVIDER_PRIORITY_APPLICATION
            )

    # ------------------------------------------------------------------
    # Построение интерфейса
    # ------------------------------------------------------------------
    def _build_pages(self) -> None:
        self._build_main_page()
        self._build_schedule_page()
        self._build_balance_page()
        self._build_about_page()

    def _build_main_page(self) -> None:
        page = Adw.PreferencesPage()
        page.set_title("Основное")
        page.set_icon_name("preferences-system-symbolic")
        self.add(page)

        # --- Внешний вид
        appearance = Adw.PreferencesGroup()
        appearance.set_title("Внешний вид")
        appearance.set_description("Тема, размер, прозрачность и отображаемые элементы")
        page.add(appearance)

        self.theme_row = Adw.ComboRow()
        self.theme_row.set_title("Тема оформления")
        self.theme_row.set_model(Gtk.StringList.new([label for _, label in config_mod.THEMES]))
        self.theme_row.connect("notify::selected", self._on_theme_changed)
        appearance.add(self.theme_row)

        self.scale_row = Adw.ComboRow()
        self.scale_row.set_title("Размер виджета")
        self.scale_row.set_model(Gtk.StringList.new([label for _, label in config_mod.SCALES]))
        self.scale_row.connect("notify::selected", self._on_scale_changed)
        appearance.add(self.scale_row)

        self.opacity_row = Adw.SpinRow.new(
            Gtk.Adjustment(value=100, lower=45, upper=100, step_increment=5, page_increment=10),
            1,
            0,
        )
        self.opacity_row.set_title("Непрозрачность, %")
        self.opacity_row.set_subtitle("От 45 до 100 %")
        self.opacity_row.set_numeric(True)
        self.opacity_row.connect("notify::value", self._on_opacity_changed)
        appearance.add(self.opacity_row)

        self.seconds_row = Adw.SwitchRow()
        self.seconds_row.set_title("Показывать секунды")
        self.seconds_row.set_subtitle("Точный обратный отсчёт с секундами")
        self.seconds_row.connect("notify::active", self._on_seconds_changed)
        appearance.add(self.seconds_row)

        self.timeline_row = Adw.SwitchRow()
        self.timeline_row.set_title("Показывать шкалу 24 часов")
        self.timeline_row.set_subtitle("Полоса суток с пиковыми окнами и текущим временем")
        self.timeline_row.connect("notify::active", self._on_timeline_changed)
        appearance.add(self.timeline_row)

        # --- Расположение
        position = Adw.PreferencesGroup()
        position.set_title("Расположение на рабочем столе")
        position.set_description("Угол экрана и отступ карточки от края")
        page.add(position)

        self.position_row = Adw.ComboRow()
        self.position_row.set_title("Угол экрана")
        self.position_row.set_model(Gtk.StringList.new([label for _, label in config_mod.POSITIONS]))
        self.position_row.connect("notify::selected", self._on_position_changed)
        position.add(self.position_row)

        self.margin_row = Adw.SpinRow.new(
            Gtk.Adjustment(value=24, lower=8, upper=96, step_increment=4, page_increment=16),
            1,
            0,
        )
        self.margin_row.set_title("Отступ от края, px")
        self.margin_row.set_subtitle("Минимум 8 px, максимум 96 px")
        self.margin_row.set_numeric(True)
        self.margin_row.connect("notify::value", self._on_margin_changed)
        position.add(self.margin_row)

        # --- Запуск
        startup = Adw.PreferencesGroup()
        startup.set_title("Запуск")
        startup.set_description("Виджет работает как фоновая программа рабочего стола")
        page.add(startup)

        self.autostart_row = Adw.SwitchRow()
        self.autostart_row.set_title("Запускать при входе в систему")
        self.autostart_row.set_subtitle("Автозагрузка виджета вместе с рабочим столом GNOME")
        self.autostart_row.connect("notify::active", self._on_autostart_changed)
        startup.add(self.autostart_row)

        open_config_row = Adw.ButtonRow()
        open_config_row.set_title("Открыть папку с настройками")
        open_config_row.set_start_icon_name("folder-open-symbolic")
        open_config_row.connect("activated", self._on_open_config_folder)
        startup.add(open_config_row)

        site_row = Adw.ActionRow()
        site_row.set_title("Сайт и бесплатные версии")
        site_row.set_subtitle(config_mod.APP_WEBSITE)
        site_row.set_subtitle_selectable(True)
        site_row.set_activatable(True)
        site_row.add_suffix(Gtk.Image.new_from_icon_name("external-link-symbolic"))
        site_row.connect("activated", self._on_open_website)
        startup.add(site_row)

    def _build_schedule_page(self) -> None:
        page = Adw.PreferencesPage()
        page.set_title("Расписание")
        page.set_icon_name("x-office-calendar-symbolic")
        self.add(page)

        group = Adw.PreferencesGroup()
        group.set_title("Пиковые часы DeepSeek")
        group.set_description(SCHEDULE_DESC)
        self._win_group = group
        page.add(group)

        self._windows_row = Adw.EntryRow()
        self._windows_row.set_title("Окна пиковых часов (МСК)")
        self._windows_row.set_show_apply_button(False)
        self._windows_row.set_text(", ".join(self.cfg.get("windows", [])))
        self._windows_row.connect("changed", self._on_windows_changed)
        group.add(self._windows_row)

        days_row = Adw.ActionRow()
        days_row.set_title("Дни недели")
        days_row.set_subtitle("Выходные дни по умолчанию — непиковое время")
        days_row.set_activatable(False)
        days_box = Gtk.Box(orientation=Gtk.Orientation.HORIZONTAL, spacing=4)
        days_box.set_valign(Gtk.Align.CENTER)
        days_box.add_css_class("days-box")
        selected_days = set(self.cfg.get("days", []))
        for idx, short in enumerate(logic.WEEKDAY_CAP):
            btn = Gtk.ToggleButton(label=short)
            btn.add_css_class("day-toggle")
            btn.set_active(idx in selected_days)
            btn.set_tooltip_text(logic.day_name_full(idx))
            btn.connect("toggled", self._on_day_toggled, idx)
            days_box.append(btn)
            self._day_buttons[idx] = btn
        days_row.add_suffix(days_box)
        group.add(days_row)

        self.holidays_row = Adw.SwitchRow()
        self.holidays_row.set_title("Учитывать праздники КНР")
        self.holidays_row.set_subtitle("Государственные праздники КНР — непиковое время весь день")
        self.holidays_row.connect("notify::active", self._on_holidays_changed)
        group.add(self.holidays_row)

        reset_schedule = Adw.ButtonRow()
        reset_schedule.set_title("Сбросить расписание DeepSeek (Пн–Пт, 04:00–07:00 и 09:00–13:00 МСК)")
        reset_schedule.set_start_icon_name("view-refresh-symbolic")
        reset_schedule.connect("activated", self._on_reset_schedule)
        group.add(reset_schedule)

        tz_group = Adw.PreferencesGroup()
        tz_group.set_title("Часовой пояс отображения")
        tz_group.set_description("Время отображения; пиковые часы DeepSeek заданы по МСК")
        self.tz_row = Adw.ComboRow()
        self.tz_row.set_title("Часовой пояс")
        self._tz_labels = [f"{label} · {name}" for name, label in logic.TZ_OPTIONS] + ["Свой IANA-пояс…"]
        self.tz_row.set_model(Gtk.StringList.new(self._tz_labels))
        self.tz_row.connect("notify::selected", self._on_timezone_changed)
        tz_group.add(self.tz_row)

        self.tz_custom_row = Adw.EntryRow()
        self.tz_custom_row.set_title("Свой IANA-пояс")
        self.tz_custom_row.set_text("")
        self.tz_custom_row.connect("changed", self._on_timezone_custom_changed)
        tz_group.add(self.tz_custom_row)
        page.add(tz_group)

        info = Adw.PreferencesGroup()
        info.set_title("Как считается обратный отсчёт")
        info.set_description(
            "В непиковое время виджет показывает, сколько осталось до начала следующего "
            "пикового окна. В пиковое время — сколько осталось до его окончания. "
            "Все пиковые часы указаны по московскому времени (MSK, UTC+3); "
            "московское время не переходит на летнее время. Если все дни отключены, "
            "расписание считается выключенным."
        )
        page.add(info)

    def _build_balance_page(self) -> None:
        page = Adw.PreferencesPage()
        page.set_title("Баланс")
        page.set_icon_name("utilities-system-monitor-symbolic")
        self.add(page)

        group = Adw.PreferencesGroup()
        group.set_title("Баланс DeepSeek API")
        group.set_description(
            "Показывает баланс через официальный эндпоинт api.deepseek.com/user/balance. "
            "API-ключ хранится только локально в config.json и не записывается в журналы."
        )
        page.add(group)

        self.balance_switch_row = Adw.SwitchRow()
        self.balance_switch_row.set_title("Показывать баланс")
        self.balance_switch_row.set_subtitle("Строка баланса под обратным отсчётом")
        self.balance_switch_row.connect("notify::active", self._on_show_balance_changed)
        group.add(self.balance_switch_row)

        self.api_key_row = Adw.PasswordEntryRow()
        self.api_key_row.set_title("API-ключ DeepSeek")
        self.api_key_row.set_show_apply_button(True)
        self.api_key_row.connect("apply", self._on_api_key_apply)
        group.add(self.api_key_row)

        self.balance_refresh_row = Adw.SpinRow.new(
            Gtk.Adjustment(value=5, lower=1, upper=120, step_increment=1, page_increment=5),
            1,
            0,
        )
        self.balance_refresh_row.set_title("Интервал обновления, мин")
        self.balance_refresh_row.set_subtitle("От 1 до 120 минут")
        self.balance_refresh_row.set_numeric(True)
        self.balance_refresh_row.connect("notify::value", self._on_balance_refresh_changed)
        group.add(self.balance_refresh_row)

        info = Adw.PreferencesGroup()
        info.set_title("Как это работает")
        info.set_description(
            "Ключ передаётся только на api.deepseek.com по HTTPS. Последний результат "
            "кэшируется в ~/.cache/deepseek-peak-widget/balance.json без ключа. "
            "Чтобы получить ключ, откройте platform.deepseek.com."
        )
        page.add(info)

    def _build_about_page(self) -> None:
        page = Adw.PreferencesPage()
        page.set_title("О виджете")
        page.set_icon_name("help-about-symbolic")
        self.add(page)

        group = Adw.PreferencesGroup()
        group.set_title("Виджет пиковых часов DeepSeek")
        group.set_description(
            "Удобный виджет на рабочем столе: обратный отсчёт до пикового времени "
            "DeepSeek API, пиковые часы по московскому времени и шкала суток."
        )

        version_row = Adw.ActionRow()
        version_row.set_title("Версия")
        version_row.set_subtitle(config_mod.APP_VERSION)
        group.add(version_row)

        self.about_tz_row = Adw.ActionRow()
        self.about_tz_row.set_title("Часовой пояс отображения")
        self.about_tz_row.set_subtitle("Москва (МСК, UTC+03:00)")
        group.add(self.about_tz_row)

        website_row = Adw.ActionRow()
        website_row.set_title("Сайт и бесплатные версии")
        website_row.set_subtitle(config_mod.APP_WEBSITE)
        website_row.set_subtitle_selectable(True)
        website_row.set_activatable(True)
        website_row.add_suffix(Gtk.Image.new_from_icon_name("external-link-symbolic"))
        website_row.connect("activated", self._on_open_website)
        group.add(website_row)

        schedule_row = Adw.ActionRow()
        schedule_row.set_title("Стандартное расписание")
        schedule_row.set_subtitle("Пн–Пт: 04:00–07:00 и 09:00–13:00 МСК; выходные и праздники КНР — непик")
        group.add(schedule_row)

        holidays_row = Adw.ActionRow()
        holidays_row.set_title("Праздники КНР")
        holidays_row.set_subtitle("Учтены государственные праздники на 2026–2027 годы")
        group.add(holidays_row)

        config_row = Adw.ActionRow()
        config_row.set_title("Файл настроек")
        config_row.set_subtitle(str(self.config_path))
        config_row.set_subtitle_selectable(True)
        group.add(config_row)

        page.add(group)

        reset_group = Adw.PreferencesGroup()
        reset_group.set_title("Сброс")
        reset_btn = Adw.ButtonRow()
        reset_btn.set_title("Сбросить все настройки")
        reset_btn.set_start_icon_name("edit-clear-all-symbolic")
        reset_btn.connect("activated", self._on_reset_all)
        reset_group.add(reset_btn)
        page.add(reset_group)

    # ------------------------------------------------------------------
    # Загрузка и сохранение значений
    # ------------------------------------------------------------------
    def _load_values(self) -> None:
        self._loading = True
        cfg = self.cfg
        for row, keys, value in (
            (self.theme_row, config_mod.THEME_KEYS, cfg["theme"]),
            (self.scale_row, config_mod.SCALE_KEYS, cfg["scale"]),
            (self.position_row, config_mod.POSITION_KEYS, cfg["position"]),
        ):
            row.set_selected(keys.index(value) if value in keys else 0)
        self.opacity_row.set_value(float(cfg["opacity"]))
        self.margin_row.set_value(float(cfg["margin"]))
        self.seconds_row.set_active(bool(cfg["show_seconds"]))
        self.timeline_row.set_active(bool(cfg["show_timeline"]))
        self.holidays_row.set_active(bool(cfg["honor_cn_holidays"]))
        self.autostart_row.set_active(_autostart_enabled())
        days = set(cfg.get("days", []))
        for idx, btn in self._day_buttons.items():
            btn.set_active(idx in days)
        if self._windows_row is not None:
            self._windows_row.set_text(", ".join(cfg.get("windows", [])))
            self._windows_row.remove_css_class("error")
        if self._win_group is not None:
            self._win_group.set_description(SCHEDULE_DESC)

        tz = cfg.get("timezone", logic.DEFAULT_TIMEZONE)
        if tz in logic.TZ_KEYS:
            self.tz_row.set_selected(logic.TZ_KEYS.index(tz))
            self.tz_custom_row.set_text("")
            self.tz_custom_row.remove_css_class("error")
        else:
            self.tz_row.set_selected(len(logic.TZ_KEYS))
            self.tz_custom_row.set_text(tz)
            self.tz_custom_row.remove_css_class("error")
        self._update_about_timezone()

        self.balance_switch_row.set_active(bool(cfg.get("show_balance")))
        self.api_key_row.set_text(cfg.get("api_key", ""))
        self.balance_refresh_row.set_value(float(cfg.get("balance_refresh_min", 5)))
        self._loading = False

    def _save(self) -> None:
        if self._loading:
            return
        try:
            self.cfg = config_mod.save_config(self.cfg, self.config_path)
        except Exception as exc:
            self._toast(f"Не удалось сохранить настройки: {exc}")

    def _toast(self, message: str) -> None:
        try:
            self.add_toast(Adw.Toast.new(message))
        except Exception:
            pass

    # ------------------------------------------------------------------
    # Обработчики
    # ------------------------------------------------------------------
    def _update_about_timezone(self) -> None:
        tz = self.cfg.get("timezone", logic.DEFAULT_TIMEZONE)
        offset = logic.tz_offset_text(tz)
        label = logic.timezone_label(tz)
        self.about_tz_row.set_subtitle(f"{label} · {tz} ({offset})")

    def _on_timezone_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        idx = row.get_selected()
        if 0 <= idx < len(logic.TZ_KEYS):
            self.cfg["timezone"] = logic.TZ_KEYS[idx]
            self._loading = True
            self.tz_custom_row.set_text("")
            self.tz_custom_row.remove_css_class("error")
            self._loading = False
            self._save()
            self._update_about_timezone()
            self._toast(f"Часовой пояс: {logic.timezone_label(self.cfg['timezone'])}")

    def _on_timezone_custom_changed(self, row) -> None:
        if self._loading:
            return
        text = row.get_text().strip()
        if not text:
            row.remove_css_class("error")
            return
        if logic.normalize_timezone(text) == text:
            row.remove_css_class("error")
            self.cfg["timezone"] = text
            self._loading = True
            idx = logic.TZ_KEYS.index(text) if text in logic.TZ_KEYS else len(logic.TZ_KEYS)
            self.tz_row.set_selected(idx)
            self._loading = False
            self._save()
            self._update_about_timezone()
        else:
            row.add_css_class("error")

    def _on_show_balance_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        self.cfg["show_balance"] = bool(row.get_active())
        self._save()

    def _on_api_key_apply(self, row) -> None:
        key = row.get_text().strip()
        row.set_text(key)
        self._loading = True
        self._loading = False
        self.cfg["api_key"] = key
        self._save()
        self._toast("API-ключ сохранён" if key else "API-ключ очищен")

    def _on_balance_refresh_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        self.cfg["balance_refresh_min"] = max(1, min(120, int(round(row.get_value()))))
        self._save()

    def _on_open_website(self, *_args) -> None:
        try:
            Gio.AppInfo.launch_default_for_uri(config_mod.APP_WEBSITE, None)
        except Exception as exc:
            self._toast(f"Не удалось открыть сайт: {exc}")

    def _on_theme_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        idx = row.get_selected()
        if 0 <= idx < len(config_mod.THEME_KEYS):
            self.cfg["theme"] = config_mod.THEME_KEYS[idx]
            self._save()

    def _on_scale_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        idx = row.get_selected()
        if 0 <= idx < len(config_mod.SCALE_KEYS):
            self.cfg["scale"] = config_mod.SCALE_KEYS[idx]
            self._save()

    def _on_position_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        idx = row.get_selected()
        if 0 <= idx < len(config_mod.POSITION_KEYS):
            self.cfg["position"] = config_mod.POSITION_KEYS[idx]
            self._save()

    def _on_opacity_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        self.cfg["opacity"] = int(round(row.get_value()))
        self._save()

    def _on_margin_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        self.cfg["margin"] = int(round(row.get_value()))
        self._save()

    def _on_seconds_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        self.cfg["show_seconds"] = bool(row.get_active())
        self._save()

    def _on_timeline_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        self.cfg["show_timeline"] = bool(row.get_active())
        self._save()

    def _on_holidays_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        self.cfg["honor_cn_holidays"] = bool(row.get_active())
        self._save()

    def _on_windows_changed(self, row) -> None:
        if self._loading or self._win_group is None:
            return
        text = row.get_text().strip()
        try:
            parsed = logic.parse_windows(text)
            if not parsed:
                raise ValueError("укажите хотя бы одно окно, например 04:00-07:00")
            self.cfg["windows"] = [w.label.replace("–", "-") for w in parsed]
            row.remove_css_class("error")
            self._win_group.set_description(SCHEDULE_DESC)
            self._save()
        except ValueError as exc:
            row.add_css_class("error")
            self._win_group.set_description(f"Ошибка в окнах: {exc}")

    def _on_day_toggled(self, btn: Gtk.ToggleButton, day_index: int) -> None:
        if self._loading:
            return
        days = [idx for idx, b in self._day_buttons.items() if b.get_active()]
        self.cfg["days"] = sorted(days)
        self._save()

    def _on_autostart_changed(self, row, _pspec) -> None:
        if self._loading:
            return
        wanted = bool(row.get_active())
        try:
            _set_autostart(wanted)
            self._toast("Автозапуск включён" if wanted else "Автозапуск отключён")
        except Exception as exc:
            self._loading = True
            row.set_active(not wanted)
            self._loading = False
            self._toast(f"Не удалось изменить автозапуск: {exc}")

    def _on_open_config_folder(self, *_args) -> None:
        try:
            uri = self.config_path.parent.expanduser().resolve().as_uri()
            Gio.AppInfo.launch_default_for_uri(uri, None)
        except Exception as exc:
            self._toast(f"Не удалось открыть папку: {exc}")

    def _on_reset_schedule(self, *_args) -> None:
        self.cfg["windows"] = list(logic.DEFAULT_WINDOWS)
        self.cfg["days"] = list(logic.DEFAULT_DAYS)
        self.cfg["honor_cn_holidays"] = True
        self._save()
        self._load_values()
        self._toast("Расписание сброшено к стандартному графику DeepSeek")

    def _on_reset_all(self, *_args) -> None:
        self.cfg = config_mod.save_config(dict(config_mod.DEFAULTS), self.config_path)
        self._load_values()
        self._toast("Все настройки сброшены")

    # ------------------------------------------------------------------
    def _take_snapshot(self) -> bool:
        try:
            width = self.get_width()
            height = self.get_height()
            native = self.get_native()
            renderer = native.get_renderer()
            paintable = Gtk.WidgetPaintable.new(self)
            snapshot = Gtk.Snapshot.new()
            paintable.snapshot(snapshot, width, height)
            node = snapshot.to_node()
            rect = Graphene.Rect().init(0, 0, width, height)
            texture = renderer.render_texture(node, rect)
            texture.save_to_png(self._snapshot_path)
            print(f"snapshot: {self._snapshot_path} {width}x{height}", flush=True)
        except Exception as exc:
            print("snapshot error:", exc, traceback.format_exc(), flush=True)
        self.close()
        return False


class SettingsApp(Adw.Application):
    def __init__(self, config_path: Path, snapshot_path: str | None):
        super().__init__(application_id=APP_ID, flags=Gio.ApplicationFlags.DEFAULT_FLAGS)
        self.config_path = config_path
        self.snapshot_path = snapshot_path
        self.window: SettingsWindow | None = None
        self.connect("activate", self._on_activate)

    def _on_activate(self, _app) -> None:
        if self.window is not None:
            self.window.present()
            return
        self.window = SettingsWindow(self, self.config_path, self.snapshot_path)
        self.window.connect("close-request", self._on_close)
        self.window.present()

    def _on_close(self, *_args) -> bool:
        self.quit()
        return False


def parse_args(argv: list[str] | None = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Настройки виджета DeepSeek")
    parser.add_argument("--config", help="путь к файлу настроек")
    parser.add_argument("--snapshot", help="сохранить снимок окна и выйти (для отладки)")
    return parser.parse_args(argv)


def main(argv: list[str] | None = None) -> int:
    opts = parse_args(argv)
    config_path = Path(opts.config).expanduser() if opts.config else config_mod.config_path()
    app = SettingsApp(config_path, opts.snapshot)
    # GtkApplication не должен разбирать наши аргументы
    return app.run([sys.argv[0]])


if __name__ == "__main__":
    sys.exit(main())
