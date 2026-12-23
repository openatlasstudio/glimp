# Uitrol op RDS-servers

## Installeren

```bat
msiexec /i Glimp-1.0.0.msi /qn
```

Het MSI-pakket:
- installeert per machine in `C:\Program Files\Glimp` (gebruikt .NET Framework 4.8: standaard aanwezig op Server 2022 en nieuwer; op Server 2016 en 2019 eerst eenmalig installeren. Patches komen via Windows Update)
- zet een snelkoppeling in het Startmenu (opent de instellingen)
- zet `HKLM\...\Run` zodat Glimp bij elke gebruiker start bij aanmelden.
  Niet gewenst? Installeer met `msiexec /i Glimp.msi /qn AUTOSTART=0`.

Zet de server eerst in installatiemodus zoals gebruikelijk (`change user /install`, na afloop `change user /execute`).

Updaten = nieuwe MSI installeren (MajorUpgrade verwijdert de oude versie). Verwijderen: `msiexec /x Glimp.msi /qn`.

## Hoe het zich gedraagt op RDS

| Onderwerp | Gedrag |
|---|---|
| Meerdere gebruikers | Eén exemplaar per sessie (`Local\` mutex), sneltoetsen werken per sessie |
| Instellingen | Per gebruiker in `%APPDATA%\Glimp\settings.json` (roaming / FSLogix / UPD) |
| Standaardinstellingen voor iedereen | Leg een `defaults.json` in `C:\ProgramData\Glimp\` (zelfde opbouw als settings.json); geldt voor gebruikers die nog geen eigen instellingen hebben |
| Taal | Standaard volgt Glimp de Windows-taal van de sessie (Nederlands, Engels of Duits; anders Engels). Vastzetten kan met `"Language": "nl"` (of `"en"`, `"de"`) in `defaults.json` |
| Geheugen | Circa 60–90 MB per actieve gebruiker; schermafbeeldingen worden na sluiten direct vrijgegeven |
| Geen GPU | WPF valt automatisch terug op softwarematig tekenen |
| Klembord | Werkt via rdpclip naar de lokale pc (mits klembordomleiding aanstaat); bij een bezet klembord wordt een paar keer opnieuw geprobeerd |
| Opslaan | Standaard in *Afbeeldingen* van de gebruiker (volgt folder redirection) |
| Logbestand | `%APPDATA%\Glimp\fouten.log` |

## Let op: PrtScn en Win-toetsen via Extern bureaublad

Of PrtScn in de sessie aankomt, hangt af van de RDP-client en de instellingen (volledig scherm,
*Windows-toetscombinaties toepassen*). Bij de eerste start toont Glimp een welkomstscherm: de gebruiker kiest een
sneltoets (of houdt PrtScn) en test die meteen met een echte opname. Komt de toets niet aan, dan wijst het scherm
na 10 seconden op een andere combinatie (bijv. `Ctrl+Alt+S`). Overslaan voor iedereen: `"WelcomeDone": true`
in `defaults.json`.

- De **Extern bureaublad-client** kan `PrtScn` naar de *lokale* pc sturen in plaats van naar de sessie
  (vooral in een venster, niet in volledig scherm). Werkt PrtScn in de sessie niet, dan:
  - kies in Glimp een andere sneltoets (bijv. `Ctrl+Shift+S` of `F9`) via een standaard-`defaults.json`, of
  - laat gebruikers PrtScn gebruiken in volledig scherm met *Windows-toetscombinaties toepassen: op de externe computer*
    (RDP-instelling `keyboardhook:i:1`).
- Win-combinaties komen alleen in de sessie aan bij `keyboardhook:i:1` of in volledig scherm.
- Op de lokale pc kan Windows 11 PrtScn claimen voor het Knipprogramma; Glimp vangt de toets vóór Windows af, dus dat is geen probleem zolang Glimp lokaal draait.
- Heeft een programma dat **als administrator** draait de focus (Taakbeheer, PowerShell als admin, MMC-consoles),
  dan laat Windows de sneltoets niet bij Glimp aankomen (UIPI) en opent PrtScn het Knipprogramma. Eerst op een
  ander venster klikken lost het op. Echt oplossen kan alleen met een ondertekende exe met `uiAccess=true` in Program Files.

## Screenshot-toets van Logitech MX Keys (en vergelijkbare toetsenborden)

Deze toetsenborden hebben geen PrtScn-toets maar een aparte screenshot-toets. Logi Options+ laat die
Ctrl + Shift + S of Win + Shift + S versturen. Glimp reageert daarop **alleen als de toets gesimuleerd is**
(door software verstuurd); zelf getypt Ctrl + Shift + S blijft "Opslaan als" in Office.
Instelling: *Screenshot-toets van het toetsenbord gebruiken* (standaard aan).
Kanttekening: ook het schermtoetsenbord en macro's (AutoHotkey) versturen gesimuleerde toetsen. Wie via die weg
Ctrl + Shift + S gebruikt, zet de instelling uit.

## Tekst herkennen (OCR) op Windows Server

OCR gebruikt de ingebouwde Windows OCR en heeft een OCR-taalpakket nodig. Controleren/installeren (PowerShell als beheerder):

```powershell
Get-WindowsCapability -Online | Where-Object Name -like 'Language.OCR*'
Add-WindowsCapability -Online -Name "Language.OCR~~~nl-NL~0.0.1.0"
```

Zonder taalpakket meldt Glimp "Geen OCR-taal geïnstalleerd"; de rest werkt gewoon.
