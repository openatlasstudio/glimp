<img src="docs/icon.png" width="96" alt="Glimp icon">

# Glimp

Take a screenshot, mark it up on the spot and hide private details. Glimp is a small, free and open source app for
Windows. It works entirely on your own PC: no account, no cloud, no tracking.

[Nederlandse versie](README.nl.md)

![Glimp on a booking page: a red box and an arrow point at the check-in time, and the email address, phone number and IBAN are blacked out](docs/screenshot.png)

## Download

1. Download `Glimp-1.1.1-portable.zip` from the [latest release](https://github.com/openatlasstudio/glimp/releases/latest).
2. Unpack it in a folder of your choice and start `Glimp.exe`. There is nothing to install.

The app is new and not signed yet, so Windows may show a warning the first time. If you downloaded it from this page,
choose "More info" and then "Run anyway".

## What it does

- **Capture** a region, a window with one click, the full screen or the last region again. Delayed capture is there for
  menus and tooltips.
- **Edit in place** with pen, line, arrow, rectangle, ellipse, highlighter, text and numbered steps.
- **Hide details** by blurring or blacking them out. The original pixels are removed from the exported image.
- **Privacy scan** (`Shift+X`) finds email addresses, phone numbers, IBANs (NL, BE, DE), credit card numbers, and Dutch
  citizen service numbers and license plates, and blacks them out. It can miss something, so always check the result.
- **Copy text** from an image, using the text recognition built into Windows.
- **Copy, save, print or pin** the result on top of your other windows.
- **Any key** or combination can be your shortcut. The default is `PrtScn`.
- Available in English, Dutch and German.

## Requirements

Windows 10 version 1903 or later, or Windows 11. Glimp uses .NET Framework 4.8, which is already part of these versions.

## Shortcuts while editing

| Key | Action |
|---|---|
| `Ctrl+C` or `Enter` | Copy and close |
| `Ctrl+S` | Save |
| `Ctrl+P` | Print |
| `Ctrl+T` | Copy text from the image |
| `Ctrl+Shift+P` | Pin to screen |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| `P L A R E M T N B X G` | Pen, line, arrow, rectangle, ellipse, marker, text, number, blur, black out, eraser |
| `Shift+X` | Privacy scan |
| `Esc` | Close |

## Build

You need Windows and the .NET SDK 8 or later.

```powershell
dotnet build src/Glimp/Glimp.csproj -c Release   # app only
.\build.ps1                                      # zip, MSI and MSIX in out\
```

The code comments are in Dutch. For installing the MSI on servers, see [docs/RDS.md](docs/RDS.md) (Dutch).

## Privacy

Glimp makes no network connections of its own. Read the [privacy policy](https://openatlasstudio.com/glimp/privacy).

## Contact

Questions or problems? Email contact@openatlasstudio.com.

## License

Copyright © 2026 Open Atlas Studio. Glimp is free software under the
[GNU General Public License v3.0](LICENSE) and comes without any warranty.
The toolbar icons are based on Lucide; see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
