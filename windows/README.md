# DeepSeek Peak Widget — Windows x64 (портативная версия)

Портативный виджет рабочего стола Windows в стиле одноимённой Linux-версии:
пиковые часы API DeepSeek (по МСК), обратный отсчёт до пика/конца пика, шкала
суток, чипы пиковых окон, необязательный баланс DeepSeek и окно настроек.

- Версия: **1.0.1**
- Платформа: Windows x64 (Electron 45.8.2, портативная сборка без установки)
- Интерфейс: русский, без внешних CDN и шрифтов (Segoe UI / Inter / системный fallback)
- Лицензия: MIT

## Возможности

- **Расписание DeepSeek** (всегда задано по Москве, UTC+3, без перехода на летнее
  время): по умолчанию Пн–Пт 04:00–07:00 и 09:00–13:00 МСК; окна и дни недели
  настраиваются; государственные праздники КНР 2026–2027 (по пекинской дате,
  UTC+8) — непиковое время.
- **Выбор часового пояса отображения** (IANA): 35 популярных зон + `UTC` +
  поле «Свой IANA-пояс». Расписание остаётся привязанным к МСК, а все
  отображаемые времена (часы, обратный отсчёт, чипы окон, шкала, «Пик: …»)
  пересчитываются в выбранный пояс с сокращением зоны (МСК, CET, YEKT…).
  По умолчанию — `Europe/Moscow`.
- **Виджет**: frameless/transparent карточка со скруглёнными углами и тенью,
  перетаскивание за карточку, запоминание позиции и ограничение рабочей
  областью (включая мультимониторные конфигурации), «поверх всех окон»,
  прозрачность 50–100 %, всегда скрыт из панели задач, иконка в трее.
- **Оформление**: 5 тем (Aurora, Midnight, Sunset, Forest, Frost) и 3 масштаба
  (компактный, обычный, крупный).
- **Баланс DeepSeek** (по желанию): API-ключ хранится локально в `config.json`,
  запрос `GET https://api.deepseek.com/user/balance` выполняется в main-процессе
  (таймаут 12 с), ключ не попадает в renderer виджета и не логируется.
  Поддержаны CNY (`¥`) и USD (`$`), состояния «укажите API-ключ», «загрузка…»,
  «нет связи», «неверный API-ключ», «недостаточно средств».
- **Настройки**: отдельное окно с рамкой; изменения сохраняются сразу.
  Контекстное меню виджета (правый клик): «Настройки…», «Обновить баланс»,
  «Сбросить позицию», «Выход».
- **Автозагрузка** при входе в Windows (`app.setLoginItemSettings`, только в
  упакованной сборке на win32).

## Запуск и сборка

```bash
cd windows
npm install                 # electron 45.8.2 + @electron/packager 20.3.1
npm test                    # node --test (39 тестов)
npm start                   # запуск в dev-режиме
npm run make-icon           # пересобрать assets/icon.png и assets/icon.ico (Python3 + cairo + Pillow)
npm run package:win         # сборка портативной папки в dist/DeepSeekPeakWidget-win32-x64
```

Для сборки под Windows из Linux нужен архив Electron для `win32-x64`
(`electron-v45.8.2-win32-x64.zip`, можно указать каталог через `--electron-zip-dir`).
Иконка и метаданные PE встраиваются встроенным JS-редактором ресурсов
(`resedit`), Wine не требуется. Готовый архив:
`DeepSeekPeakWidget-v1.0.1-Windows-x64.zip` (внутри папка `DeepSeekPeakWidget/`
с `DeepSeekPeakWidget.exe` и `resources/`).

## Файл настроек

`%APPDATA%\deepseek-peak-widget\config.json` (точный путь показывается в окне
настроек в разделе «О виджете»). Для отладки путь можно переопределить
переменной окружения `DEEPSEEK_WIDGET_CONFIG`.

Ключи: `theme`, `scale`, `opacity` (50–100), `show_seconds`, `show_timeline`,
`always_on_top`, `skip_taskbar`, `bounds` (`{x, y}`), `timezone` (IANA),
`windows` (список строк `ЧЧ:ММ-ЧЧ:ММ` по МСК), `days` (0 = Пн … 6 = Вс),
`honor_cn_holidays`, `autostart`, `show_balance`, `api_key`,
`balance_interval_min` (1–1440), `balance_cache`.

API-ключ хранится в открытом виде локально (как и требует портативный формат) —
не используйте общий компьютер с чужим ключом. В `resources/app.asar` ключ не
входит.

## Структура

```
windows/
├── assets/            icon.svg, icon.png, icon.ico (16–256 px)
├── scripts/
│   └── make_icon.py   генерация иконок из SVG-макета
├── src/
│   ├── main.js        main-процесс: окна, трей, IPC, баланс, автозагрузка
│   ├── preload.js     contextBridge → window.widgetApi
│   ├── widget.html/css/js    интерфейс виджета
│   ├── settings.html/css/js  окно настроек
│   ├── schedule.js    расписание, праздники КНР, окна (UMD)
│   ├── timezone.js    пояса, сокращения, пересчёт шкалы и окон (UMD)
│   ├── balance.js     форматирование/разбор баланса (UMD)
│   ├── balance-fetch.js HTTPS-запрос баланса (main-процесс)
│   └── config.js      значения по умолчанию и нормализация config.json
├── test/              node --test: schedule, timezone, balance
├── package.json
└── README.md
```

## Безопасность

- `contextIsolation: true`, `nodeIntegration: false`, `sandbox: true`.
- IPC-обработчики проверяют отправителя (webContents виджета или настроек).
- Внешние ссылки разрешены только на `https://takomak2012-cyber.github.io/`.
- CSP в HTML: только локальные скрипты и стили.
- API-ключ не передаётся в renderer виджета и не пишется в логи.

## Проверка

- `node --test` — 39 тестов: расписание (МСК, свои окна/дни, праздники КНР
  2026–2027), часовые пояса (Europe/Berlin, Asia/Yekaterinburg,
  America/Los_Angeles, DST-переходы, произвольные IANA-зоны), баланс.
- Рендер виджета и настроек и работа IPC проверены под Linux Electron
  (X11/headless-снимки); на реальной Windows сборка не запускалась.
