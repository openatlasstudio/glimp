# Glimp

Schermafbeeldingen maken en direct bewerken. Native Windows-app (C# / .NET Framework 4.8 / WPF),
volledig lokaal: geen cloud, geen account, geen telemetrie.

[English version](README.md)

![Glimp op een boekingspagina: een rood kader en een pijl wijzen naar de inchecktijd, en het e-mailadres, telefoonnummer en IBAN zijn zwart gemaakt](docs/screenshot.png)

## Downloaden

1. Download `Glimp-1.1.1-portable.zip` bij de [nieuwste release](https://github.com/openatlasstudio/glimp/releases/latest).
2. Pak hem uit in een map naar keuze en start `Glimp.exe`. Je hoeft niets te installeren.

De app is nieuw en nog niet ondertekend, dus Windows kan de eerste keer waarschuwen. Heb je hem van deze pagina
gedownload, kies dan "Meer informatie" en daarna "Toch uitvoeren".

## Wat het doet

**Vastleggen**
- Gebied selecteren, de rest van het scherm wordt gedimd; afmeting in pixels zichtbaar
- Eén klik zonder slepen legt het venster onder de muis vast (vensterherkenning)
- Volledig scherm, laatste gebied herhalen, of direct tekst herkennen (OCR) zonder editor
- Meerdere monitoren, ook met verschillende schaal (DPI)
- Selectie achteraf verplaatsen en vergroten met grepen of pijltjestoetsen (per pixel)

**Bewerken** (werkbalk rechts van de selectie)
pen · lijn · pijl · rechthoek · ellips · markeerstift · tekst · nummering (1, 2, 3…) · vervagen · gum ·
kleur en dikte (scrollwiel) · ongedaan maken / opnieuw

**Slim uit zichzelf**
- *Privacy*: één klik (of `Shift+X`) zoekt met OCR naar e-mailadressen, telefoonnummers, IBAN's, BSN's,
  creditcardnummers en kentekens in de selectie en schermt ze zwart af (IBAN/BSN/creditcard met controlegetal)
- Laatst gebruikte tool, kleur en dikte staan bij de volgende opname meteen klaar
- Tekst en lijnen krijgen automatisch een dunne lichte of donkere rand als ze slecht afsteken tegen de achtergrond
- Nummering loopt altijd door: wis je 2, dan worden 3 en 4 vanzelf 2 en 3
- Bestandsnaam bevat het programma dat voorop stond (`{app}`), bijv. `Outlook 2026-12-18 143012.png`
- Welkomstscherm bij de eerste start: sneltoets kiezen (of PrtScn houden), meteen testen met een echte opname
  en een korte uitleg; komt de toets niet aan (RDS, toetsenbordsoftware), dan zegt Glimp dat

**Acties** (werkbalk onder de selectie)
vastzetten op scherm · tekst herkennen en kopiëren · afdrukken · kopiëren · opslaan (standaard in *Afbeeldingen*) · sluiten

**Sneltoetsen**: elke toets of combinatie kan ingesteld worden (ook PrtScn, F-toetsen, Win-combinaties).
Standaard: `PrtScn` = gebied, `Shift+PrtScn` = volledig scherm.

| In de editor | |
|---|---|
| `Ctrl+C` / `Enter` | kopiëren en sluiten |
| `Ctrl+S` | opslaan |
| `Ctrl+P` | afdrukken |
| `Ctrl+T` | tekst herkennen |
| `Ctrl+Shift+P` | vastzetten op scherm |
| `Ctrl+Z` / `Ctrl+Y` | ongedaan maken / opnieuw |
| `P L A R E M T N B X G` | pen, lijn, pijl, rechthoek, ellips, marker, tekst, nummer, vervagen, afschermen, gum |
| `Shift+X` | privacy: gevoelige gegevens automatisch afschermen |
| Shift tijdens tekenen | rechte hoeken (45°), vierkant, cirkel |
| Scrollwiel | dikte |
| Pijltjes / Shift+pijltjes | selectie 1 px verschuiven / vergroten |
| `Esc` / rechtsklik | sluiten |

## Bouwen

Op een Windows-pc met de .NET SDK 8 of nieuwer als bouwgereedschap (en de Windows SDK voor MSIX en ondertekenen).
De app zelf draait op .NET Framework 4.8, dat in Windows 10 1903+, Windows 11 en Server 2022+ zit.
Op Server 2016 en 2019 moet 4.8 eerst eenmalig geïnstalleerd worden.

```powershell
.\build.ps1 -Version 1.1.1
```

Levert in `out\`: een portable exe (zip), een **MSI** voor RDS en een **MSIX** voor de Store.
GitHub Actions (`.github/workflows/build.yml`) doet hetzelfde bij elke push; een tag `v1.2.3` maakt een release met de zip.

Alleen de app bouwen (kan ook op Linux/macOS dankzij `EnableWindowsTargeting`):

```bash
dotnet build src/Glimp/Glimp.csproj -c Release
```

## Uitrollen

- **RDS-servers**: zie [docs/RDS.md](docs/RDS.md)

## Licentie

Copyright © 2026 Open Atlas Studio. Glimp is vrije software onder de [GNU GPL v3.0](LICENSE), zonder enige garantie.
De werkbalkiconen zijn afgeleid van Lucide, zie [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Projectindeling

| Bestand | Inhoud |
|---|---|
| `OverlayWindow.cs` | selecteren, werkbalken, alle tekentools, geschiedenis, export |
| `CaptureSession.cs` | één overlay per monitor, coördinatie |
| `Hotkey.cs` | globale sneltoetsen via low-level keyboard hook (eigen thread) |
| `ImageActions.cs` | klembord, opslaan, afdrukken, OCR (Windows.Media.Ocr, lokaal) |
| `PinWindow.cs`, `Toast.cs`, `TrayIcon.cs` | vastgezette knipsels, meldingen, systeemvak |
| `SettingsWindow.xaml` | instellingen |
| `Settings.cs`, `Autostart.cs` | opslag per gebruiker, starten met Windows (MSI / MSIX / losse exe) |
