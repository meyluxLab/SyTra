# SyTra — Personal Screen & Text Translator

**SyTra** is a lightweight, fast, and privacy-focused personal translator built for **Windows** and **Android**, designed to translate English text (including games, PDFs, images, and browsers) into Persian (`Farsi`) without leaving your current app.

## Features

### Windows (`SyTra.Windows`)
- **Screen Region OCR (`Alt + Q`):** Drag a box anywhere on screen to extract text offline using `Windows.Media.Ocr` and view the Persian translation in a sleek floating popup.
- **Selected Text Translation (`Alt + W`):** Highlight text in any app and translate instantly without losing your clipboard.
- **Clipboard Image & File OCR:** Paste screenshots directly (`Ctrl + V`) or translate via Windows Explorer right-click menu.
- **12 Modern Themes:** Includes *Emerald Night*, *White & Gold*, *Black & Gold*, *Nord Frost*, *Catppuccin*, *Tokyo Night*, *Royal Violet*, and more.
- **Lightweight Tray Mode:** Runs quietly in the System Tray with minimal RAM/CPU usage.

### Android (`SyTra.Android`)
- **Dockable Floating Bubble:** Semi-transparent edge tab that stays tucked at the side of your screen during games; tap to pop out, drag a selection box over any text, and translate via offline **Google ML Kit** + single-frame `MediaProjection` (near-zero idle battery drain).
- **Text Selection & Share Integration:** Appears directly in Android's text selection menu (`PROCESS_TEXT`) and Share sheet.
- **Gallery OCR & 12 Themes:** Pick screenshots from gallery, customize bubble opacity, and switch between 12 themes.

## Downloads
Download the latest Windows installer (`SyTra-Setup-1.0.exe`) and Android APK (`SyTra.apk`) from the **[Releases](https://github.com/meyluxLab/SyTra/releases)** page.

## Tech Stack
- **Windows:** C#, .NET 8 (WPF), `Windows.Media.Ocr`, Inno Setup
- **Android:** Kotlin, Android SDK (XML Views), Google ML Kit Text Recognition
- **Translation:** Google Translate