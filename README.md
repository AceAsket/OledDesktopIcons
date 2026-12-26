<p align="center">
  <img src="assets/logo.png" alt="OledDesktopIcons logo" width="128" />
</p>

<h1 align="center">OledDesktopIcons</h1>

<p align="center">
  <b>Tiny OLED-friendly desktop icon auto-hider for Windows 10/11.</b><br />
  Hidden by default to protect OLED panels from static icon burn-in — click anywhere on the desktop to reveal, auto-hides again automatically.
</p>

---

## Why OledDesktopIcons?

Static desktop icons are one of the fastest causes of uneven pixel wear on **OLED / QD-OLED** monitors. Classic auto-hide tools often break on modern Windows setups because they are 32-bit, DPI-unaware, or rely on legacy `WorkerW` hierarchies.

**OledDesktopIcons** is a lightweight (~80 KB including multi-size icon), zero-dependency 64-bit tray utility built specifically for modern Windows setups:

- **Hidden by default, click to reveal:** icons hide automatically on launch and appear immediately on any left- or right-click on the desktop (catches even ultra-fast clicks/taps via 20 ms edge + press-bit detection).
- **Smart auto-hide (`1–3600 s`):** quick presets (`3 / 5 / 10 / 20 / 30 s`) plus a **Custom interval…** dialog (`1–3600 s`); keeps icons visible while moving across the desktop, navigating with the keyboard, renaming a file (`F2`), dragging icons, or using the right-click context menu.
- **Native dark OLED tray menu & dialog:** automatically matches Windows dark/light theme.
- **Hide on clicking another app *(ideal for dual OLEDs)*:** immediately hides icons when you click back into a regular app window (toggleable in tray).
- **Optional `Win + D` reveal:** show icons automatically when focusing the desktop via `Win + D` (off by default to keep `Win + D` clean for wallpapers).
- **Per-Monitor-V2 DPI aware:** pixel-accurate hit-testing across mixed-DPI multi-monitor setups (e.g., dual 4K OLEDs at 150% + 125%).
- **Windows 11 24H2 / 25H2 / 26H2 & live wallpaper ready:** works cleanly with Windows 11's Raised Desktop (`Progman -> SHELLDLL_DefView`) as well as [frame-rust](https://github.com/aliumutidiz/frame-rust), Wallpaper Engine, and TranslucentTB.
- **Zero mouse hook latency:** uses lightweight polling (`GetAsyncKeyState`) instead of a global `WH_MOUSE_LL` hook — 0% CPU and zero cursor lag in games.
- **Safe & persistent:** saves settings in `%APPDATA%\OledDesktopIcons\settings.ini`, auto-repairs its autostart path if moved, respects Windows' native `HideIcons` setting, recovers from Explorer restarts, and always restores icons on exit or logoff.
- **Auto-localized UI:** English & Russian tray menu (matches Windows UI language automatically).

---

## Quick Start

1. Download **`OledDesktopIcons.exe`** from [Releases](../../releases/latest) (or build it yourself in 1 second).
2. Run **`OledDesktopIcons.exe`** — desktop icons hide immediately and an icon appears in the system tray.
3. Left- or right-click anywhere on the desktop to reveal your icons.
4. Right-click the tray icon to configure the auto-hide delay (`3–30 s`), toggle *Hide when clicking another app*, *Show on Win + D*, pause, or *Start with Windows*.

## Build from Source

No Visual Studio or .NET SDK needed — compiles with Windows' built-in 64-bit `csc.exe`:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Output: `dist\OledDesktopIcons.exe`.

---

## Русский

Лёгкая 64-битная утилита для защиты **OLED / QD-OLED** мониторов от выгорания значков рабочего стола:

- **Скрывает значки по умолчанию** и мгновенно показывает их по левому или правому клику по рабочему столу (не пропускает даже сверхбыстрые тапы).
- **Умное автоскрытие (`1–3600 сек`):** пресеты (`3 / 5 / 10 / 20 / 30 сек`) + **«Свой интервал…»** (от 1 сек до 1 часа); не прячет значки во время переименования файла (`F2`), перетаскивания, навигации с клавиатуры или открытого контекстного меню.
- **Тёмное OLED-меню в трее и диалог настроек:** автоматически подстраивается под тёмную/светлую тему Windows.
- **Скрытие при клике в окно:** удобно для двух OLED-мониторов — при возврате в браузер/IDE значки сразу прячутся (переключается в трее).
- **Опция «Показывать по `Win + D`»** и переключатель **«Автозапуск с Windows»** с автопочинкой пути при переносе `.exe`.
- **Полная совместимость с Windows 11 24H2 / 25H2 / 26H2**, разными масштабами DPI на двух 4K-мониторах (`Per-Monitor-V2`) и живыми обоями (**frame-rust**, Wallpaper Engine) + **TranslucentTB**.
- **Без глобального хука мыши** — 0% нагрузки и нулевая задержка курсора в играх.

## License

[MIT](LICENSE)
