<p align="center">
  <img src="assets/logo.png" alt="OledDesktopIcons logo" width="128" />
</p>

<h1 align="center">OledDesktopIcons</h1>

<p align="center">
  <b>Tiny OLED-friendly desktop icon auto-hider for Windows 10/11.</b><br />
  Hidden by default to protect OLED panels from static icon burn-in — click anywhere on the desktop to reveal, auto-hides again after a few seconds.
</p>

---

## Why OledDesktopIcons?

Static desktop icons are one of the fastest causes of uneven pixel wear on **OLED / QD-OLED** monitors. Classic auto-hide tools often break on modern Windows setups because they are 32-bit, DPI-unaware, or rely on legacy `WorkerW` hierarchies.

**OledDesktopIcons** is a lightweight (~85 KB including multi-size icon), zero-dependency 64-bit tray utility built specifically for modern Windows setups:

- **Hidden by default, click to reveal:** icons hide automatically on launch and appear immediately on any left- or right-click on the desktop.
- **Smart auto-hide timer:** keeps icons visible while you move across the desktop or use the right-click context menu, then hides them again after `3 / 5 / 10 / 20 / 30` seconds (saved in `%APPDATA%\OledDesktopIcons\settings.ini`).
- **Per-Monitor-V2 DPI aware:** pixel-accurate hit-testing across mixed-DPI multi-monitor setups (e.g., dual 4K OLEDs at 150% + 125%).
- **Windows 11 24H2 / 25H2 / 26H2 & live wallpaper ready:** works cleanly with Windows 11's Raised Desktop (`Progman -> SHELLDLL_DefView`) as well as [frame-rust](https://github.com/aliumutidiz/frame-rust), Wallpaper Engine, and TranslucentTB.
- **Zero mouse hook latency:** uses lightweight polling (`GetAsyncKeyState`, 35 ms) instead of a global `WH_MOUSE_LL` hook — 0% CPU and zero cursor lag in games.
- **Safe & clean:** recovers automatically after Explorer restarts and always restores desktop icons on exit or Windows logoff.
- **Auto-localized UI:** English & Russian tray menu (automatically matches Windows UI language) with a built-in *Start with Windows* toggle.

---

## Quick Start

1. Download **`OledDesktopIcons.exe`** from the [Releases](../../releases/latest) page (or build it yourself in 1 second).
2. Run **`OledDesktopIcons.exe`** — desktop icons hide immediately and an icon appears in the system tray.
3. Left- or right-click anywhere on the desktop to show your icons.
4. Right-click the tray icon to configure the auto-hide delay (`3–30 s`), pause hiding, or toggle *Start with Windows*.

## Build from Source

No Visual Studio or .NET SDK needed — compiles with Windows' built-in 64-bit `csc.exe`:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Output: `dist\OledDesktopIcons.exe`.

---

## Русский

Лёгкая 64-битная утилита для защиты **OLED / QD-OLED** мониторов от выгорания значков рабочего стола:

- **Скрывает значки по умолчанию** и мгновенно показывает их по левому или правому клику по рабочему столу.
- **Повторно прячет через 5 сек** (настраивается `3–30 сек` в трее, сохраняется между перезагрузками), пока водишь по столу или открыто контекстное меню — не мешает.
- **Корректно работает на Windows 11 24H2 / 25H2 / 26H2**, с разными масштабами DPI на двух 4K-мониторах (`Per-Monitor-V2`) и с живыми обоями (**frame-rust**, Wallpaper Engine) + **TranslucentTB**.
- **Не ставит глобальный хук мыши** — 0% нагрузки и нулевая задержка курсора в играх.
- При выходе из программы или завершении сеанса всегда возвращает значки на место.

## License

[MIT](LICENSE)
