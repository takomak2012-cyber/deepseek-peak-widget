# DeepSeek Peak Widget

Красивый настольный виджет с обратным отсчётом до пиковых часов DeepSeek API.

Версия **1.0.2**. Бесплатно, исходный код открыт.

## Возможности

- Обратный отсчёт до начала пикового времени DeepSeek (или до его окончания, если пик уже идёт).
- Расписание DeepSeek по умолчанию: Пн–Пт, 04:00–07:00 и 09:00–13:00 МСК; выходные и государственные праздники КНР — непиковое время.
- Гибкая настройка окон и дней недели, учёт или отключение праздников КНР.
- Выбор часового пояса отображения (Москва по умолчанию, популярные IANA-пояса и произвольный свой пояс). Сами пиковые окна заданы по МСК, а все отображаемые времена, шкала и подписи пересчитываются в выбранный пояс.
- Показ баланса DeepSeek API (официальный endpoint `/user/balance`, API-ключ хранится только локально).
- Свободное перемещение виджета по рабочему столу.
- 5 тем оформления, 3 размера, регулировка прозрачности.
- Версии для Linux (GTK3), Windows (нативный C#/Win32) и Android (нативный AppWidget).
- Ссылка на сайт разработчика: <https://takomak2012-cyber.github.io/>

## Скачать

Готовые сборки публикуются в разделе **Releases** этого репозитория:

- `DeepSeekPeakWidget-v1.0.2-Android.apk` — Android 7.0+ (minSdk 24)
- `DeepSeekPeakWidget-v1.0.2-Windows-x64.zip` — нативная портативная сборка Windows x64 (C#/Win32)
- `DeepSeekPeakWidget-v1.0.2-Linux.tar.gz` — исходники для Linux + установщик

Подробнее на странице проекта: <https://takomak2012-cyber.github.io/deepseek-peak-widget/>

## Linux

Требования: Python 3.10+, GTK 3, PyGObject, Cairo, libadwaita 1 (для окна настроек).

```bash
tar -xzf DeepSeekPeakWidget-v1.0.2-Linux.tar.gz
cd DeepSeekPeakWidget-v1.0.2-Linux
./install-linux.sh
deepseek-peak-widget
```

Настройки: `deepseek-peak-widget-settings` или шестерёнка на карточке / правый клик → «Настройки…».

Ручной запуск из исходников:

```bash
python3 deepseek_widget.py
python3 settings.py
```

Конфигурация: `~/.config/deepseek-peak-widget/config.json`.

## Windows

Нативная сборка C#/.NET 8 + WinForms (Windows 10/11 x64, self-contained — .NET устанавливать не нужно). Распакуйте `DeepSeekPeakWidget-v1.0.2-Windows-x64.zip` в любую папку и запустите `DeepSeekPeakWidget.exe`. Установка не требуется. Настройки доступны через шестерёнку, правый клик по виджету или меню в системном трее.

Исходники находятся в каталоге [`windows/`](windows/).

## Android

Скопируйте `DeepSeekPeakWidget-v1.0.2-Android.apk` на устройство и установите (разрешите установку из неизвестных источников). После запуска добавьте виджет на главный экран кнопкой «Добавить виджет на главный экран» или через меню лаунчера.

Исходники находятся в каталоге [`android/`](android/).

## Проверка и тесты

```bash
python3 -m unittest discover -s tests -v
```

## Лицензия

MIT. См. [LICENSE](LICENSE).
