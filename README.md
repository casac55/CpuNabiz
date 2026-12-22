<p align="center">
  <img src="CpuNabiz_preview.png" width="112" alt="CPU Nabız Icon" />
</p>

<h1 align="center">CPU Nabız</h1>

<p align="center">
  <strong>Ultra-lightweight Dynamic Island CPU & RAM Monitor for Windows 10/11</strong><br />
  <sub>~88 KB native single-file C# WinForms executable · No Electron · No WebView2 · ~0.2% CPU overhead</sub>
</p>

<p align="center">
  <img alt="Platform" src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6?style=flat-square&logo=windows" />
  <img alt="Size" src="https://img.shields.io/badge/size-~88%20KB-34D399?style=flat-square" />
  <img alt="Runtime" src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square&logo=dotnet" />
  <img alt="License" src="https://img.shields.io/badge/license-MIT-38BDF8?style=flat-square" />
</p>

---

## ✨ Features

- **Ultra-Thin Dynamic Island Line:** Sits flush at the top center of your screen as an **8 px glowing line** (no text clutter, never blocks browser tabs). Click to smoothly expand; click outside or press `×` to collapse back.
- **4-Tier Visual Load Colors:** Instantly read system health at a glance:
  - 🟢 **0–39%** — Calm / Relaxed (`Emerald`)
  - 🔵 **40–59%** — Normal Load (`Cyan`)
  - 🟡 **60–79%** — High / Consider Checking (`Amber`)
  - 🔴 **80%+** — Critical / Freeze Risk (`Crimson Red`)
- **What-If Simulator (`Simülatör`):** Pick any tracked app and simulate **opening** or **closing** it to see projected CPU %, RAM %, and freeze risk based on your own historical measurements.
- **Local History & Spike Detection (`Geçmiş`):** Learns every app's average CPU %, peak CPU %, RAM usage, spike count, and peak hour locally in `data/history.json` — zero telemetry, 100% offline.
- **Actionable Tips (`Öneriler`):** Dynamic *"If you do X, Y happens"* cards showing estimated CPU/RAM savings, high WebView2/RAM alerts, uptime reminders, and one-click actions.
- **Live System Tray Icon & Notifications:** Color-coded live CPU% tray icon with optional Windows Startup toggle and non-spammy high-load alerts.
- **Zero Dependencies:** Compiles with Windows' built-in `csc.exe` (.NET Framework 4.8) — no installers, no runtimes to download.

## ⚡ Why CPU Nabız?

| Metric | Typical Electron / WebView2 Notch Apps | **CPU Nabız** |
| :--- | :---: | :---: |
| Executable size | 80–250 MB | **~88 KB** |
| Idle CPU usage | 2–10%+ | **~0.2%** |
| External runtimes | Chromium / Node / WebView2 | **None (built-in .NET 4.8)** |
| Privacy | Cloud / Telemetry varies | **100% local & open source** |

## 🚀 Download & Run

1. Go to [**Releases**](https://github.com/casac55/CpuNabiz/releases) and download **`CpuNabiz.exe`**.
2. Double-click **`CpuNabiz.exe`** (no installation required).
3. Look at the **thin glowing line** at the top center of your screen:
   - **Click** to expand the Dynamic Island summary card.
   - **Click outside** or press **`×`** to collapse it back to a thin line.
   - **Right-click the system tray icon** to toggle *"Windows ile Otomatik Başlat"* or re-center the notch.

> **Note:** On first launch, Windows SmartScreen may show a warning for unsigned open-source executables. Click *More info → Run anyway* or build directly from source below.

## 🛠️ Build from Source (Windows)

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Uses the built-in Windows compiler (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) — no Visual Studio or SDK installation needed.

## 🇹🇷 Türkçe Özet

**CPU Nabız**, Windows 10/11 için yazılmış **~88 KB** boyutunda, sıfır bağımlılıklı ve çok hafif bir **Dynamic Island** CPU/RAM izleme aracıdır:
- Ekranın en üst ortasında **yazısız, 8 px inceliğinde renkli bir çizgi** olarak durur (Yeşil → Mavi → Sarı → Kırmızı).
- **Üzerine tıkladığında** yumuşakça aşağı iner; dışarı tıkladığında veya `×` ile tekrar ince çizgiye döner.
- Kendi geçmiş kullanımını tamamen **bilgisayarında yerel** (`data/history.json`) olarak öğrenir.
- **Simülatör** sekmesiyle bir uygulamayı açıp/kapatmadan önce CPU ve RAM etkisini tahmin eder.
- **Öneriler** sekmesiyle *"Şunu yaparsan CPU/RAM şu kadar düşer"* şeklinde net aksiyon önerileri sunar.

## ⭐ Support

If you find **CPU Nabız** useful, consider giving the repo a **star** ⭐ — it helps others discover a truly lightweight alternative!

## 📄 License

Licensed under the [MIT License](LICENSE).
