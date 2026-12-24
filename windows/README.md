# DeepSeek Peak Widget — Windows x64 (портативная версия)

Портативный виджет рабочего стола Windows в стиле одноимённой Linux-версии:
пиковые часы API DeepSeek (по МСК), обратный отсчёт до пика/конца пика, шкала
суток, чипы пиковых окон, необязательный баланс DeepSeek и окно настроек.

- Версия: **1.0.3**
- Платформа: Windows 10/11 x64
- Технологии: нативный C#/.NET 8 + WinForms (`net8.0-windows`), без Electron и Node.js;
  отрисовка виджета через GDI+ и `UpdateLayeredWindow` (по-пиксельная прозрачность)
- Сборка: self-contained, single-file (`DeepSeekPeakWidget.exe` ~63,5 МиБ, .NET ставить не нужно;
  при первом запуске нативные библиотеки .NET распаковываются во временную папку)
- Интерфейс: русский, шрифт Segoe UI, без сети/CDN кроме запроса баланса
- Лицензия: MIT

## Возможности

- **Расписание DeepSeek** (всегда задано по Москве, UTC+3, без перехода на летнее
  время): по умолчанию Пн–Пт 04:00–07:00 и 09:00–13:00 МСК; окна и дни недели
  настраиваются; государственные праздники КНР 2026–2027 (по пекинской дате,
  UTC+8) — непиковое время; праздники КНР можно отключить.
- **Выбор часового пояса отображения** (IANA): 47 популярных поясов + `UTC` +
  поле «Свой IANA-пояс». Расписание остаётся привязанным к МСК, а все
  отображаемые времена (часы, обратный отсчёт, чипы окон, шкала, подписи)
  пересчитываются в выбранный пояс с сокращением зоны (МСК, CET, YEKT…).
  По умолчанию — `Europe/Moscow`.
- **Виджет**: безрамочная карточка со скруглёнными углами, градиентами,
  свечением и тенью; перетаскивание мышью за карточку с сохранением позиции
  (`position = "free"`, `custom_x`, `custom_y`) и ограничением рабочей областью;
  угловые позиции (`top-right`, `top-left`, `bottom-right`, `bottom-left`) и
  отступ `margin`; опция «Поверх всех окон»; прозрачность 45–100 %; всегда скрыт
  из панели задач и Alt+Tab; иконка в системном трее с меню.
- **Оформление**: 5 тем (Aurora, Midnight, Sunset, Forest, Frost) и 3 масштаба
  (компактный, обычный, крупный).
- **Баланс DeepSeek** (по желанию): API-ключ хранится только локально в
  `config.json`; в строке баланса показывается изменение за текущие сутки; запрос `GET https://api.deepseek.com/user/balance` с заголовком
  `Authorization: Bearer <ключ>` (таймаут 12 с) выполняется в фоне; ключ не
  логируется и не попадает в кэш `balance_cache`. Поддержаны CNY (`¥`) и USD
  (`$`), состояния «укажите API-ключ», «загрузка…», «нет связи», «неверный
  API-ключ», «недостаточно средств», интервал обновления 1–120 минут.
- **Настройки**: отдельное окно в тёмной теме приложения (внешний вид, окно и
  запуск, баланс, расписание, «О виджете»), изменения сохраняются сразу.
  Шестерёнка в виджете и правый клик открывают настройки / контекстное меню
  («Настройки…», «Обновить баланс», «Сбросить позицию», сайт разработчика,
  версия 1.0.3, «Выход»).
- **Автозагрузка** при входе в Windows: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`,
  значение `DeepSeekPeakWidget` = `"путь\DeepSeekPeakWidget.exe"`.
- **Один экземпляр**: повторный запуск открывает настройки уже работающего
  виджета.

## Сборка

Требуется .NET SDK 8 (Windows или Linux; в проекте включён
`EnableWindowsTargeting=true`, поэтому кросс-сборка под `win-x64` работает с
Linux):

```bash
cd windows
dotnet run --project tests -c Release          # автотесты логики (47 тестов)
dotnet publish DeepSeekPeakWidget.csproj -c Release -o dist/publish
```

На выходе — один файл `dist/publish/DeepSeekPeakWidget.exe` (self-contained,
single-file, сжатый). При кросс-сборке с Linux NuGet скачивает runtime pack
`Microsoft.NETCore.App.Runtime.win-x64` и `Microsoft.WindowsDesktop.App.Runtime.win-x64`.

## Файл настроек

`%APPDATA%\deepseek-peak-widget\config.json` (точный путь показывается в разделе
«О виджете»). Для отладки путь можно переопределить переменной окружения
`DEEPSEEK_WIDGET_CONFIG`.

Ключи совместимы с Linux-версией: `version` (1), `theme`, `position`,
`custom_x`, `custom_y`, `margin` (8–96), `scale`, `opacity` (45–100),
`always_on_top`, `show_seconds`, `show_timeline`, `timezone` (IANA),
`show_balance`, `api_key`, `balance_refresh_min` (1–120), `windows` (список
строк `ЧЧ:ММ-ЧЧ:ММ` по МСК; пустой список отключает расписание), `days`
(0 = Пн … 6 = Вс), `honor_cn_holidays`. Дополнительно: `autostart`,
`balance_cache` (кэш ответа без API-ключа: `ok`, `is_available`,
`balance_infos`, `fetched_at`, а также дневные данные `daily_date`, `daily_baseline`,
`last_date`, `last_balances`). При чтении поддерживаются старые ключи
Electron-версии: `bounds` (`{x, y}` → `position = "free"`, `custom_x`,
`custom_y`) и `balance_interval_min` (→ `balance_refresh_min`).

API-ключ хранится в открытом виде локально (как требует портативный формат) —
не используйте общий компьютер с чужим ключом.

## Структура

```
windows/
├── DeepSeekPeakWidget.csproj  проект .NET 8 WinForms (win-x64, self-contained, single-file)
├── app.manifest               манифест (asInvoker, поддержка Windows 10/11, longPathAware)
├── Program.cs                 точка входа, один экземпляр, DPI PerMonitorV2
├── AppInfo.cs                 имя, версия 1.0.3, сайт (единый источник)
├── AppController.cs           трей, таймеры, баланс, автозагрузка, контекстные меню
├── WidgetForm.cs              слоёное окно виджета (UpdateLayeredWindow, GDI+, drag)
├── SettingsForm.cs            окно настроек
├── UiControls.cs              тёмные элементы управления и отрисовка настроек
├── Win32.cs                   P/Invoke (UpdateLayeredWindow, DIBSection, SetWindowPos)
├── Theme.cs                   палитры 5 тем и метрики 3 масштабов
├── Schedule.cs                расписание, праздники КНР 2026–2027, обратный отсчёт
├── TimeZones.cs               IANA-пояса, сокращения, пересчёт шкалы и окон, DST
├── Balance.cs                 запрос/разбор/форматирование баланса
├── Config.cs                  значения по умолчанию, нормализация, атомарное сохранение
├── assets/icon.ico            иконка приложения и трея (16–256 px)
├── tests/                     автотесты чистой логики (net8.0, 47 тестов, без NuGet-зависимостей)
└── README.md
```

## Проверка

- `dotnet run --project tests -c Release` — 47 тестов: расписание (МСК, свои
  окна/дни, праздники КНР 2026–2027, границы окон, `countdownParts`,
  `describeDays`, `footerNote`), часовые пояса (Europe/Moscow, Europe/Berlin
  зимой/летом и DST-переходы 23/25 часов, Asia/Yekaterinburg,
  America/Los_Angeles с переходом окна через полночь, America/New_York, UTC,
  Asia/Kolkata, все 47 популярных IANA-поясов + UTC), баланс (форматирование
  ¥/$/EUR, дневное изменение и переход через сутки, статусы, разбор ответов и ошибок, HTTP-заголовки, таймаут), темы и
  масштабы, конфигурация (значения по умолчанию, совместимость ключей,
  нормализация, кэш без ключа, сохранение/загрузка).
- `dotnet build`/`dotnet publish` под `win-x64` на Linux — компиляция без
  предупреждений и ошибок; метаданные PE проверены (`ProductName` =
  `DeepSeek Peak Widget`, `FileVersion`/`ProductVersion` = `1.0.3`,
  `CompanyName` = `takomak2012-cyber`).
- **Не проверено на реальной Windows**: запуск GUI (слоёное окно, отрисовка
  GDI+, перетаскивание, DPI, трей, автозагрузка, окно настроек) на Windows не
  выполнялся — сборка кросс-компилирована на Linux; требуется проверка на
  реальной Windows 10/11 x64.
