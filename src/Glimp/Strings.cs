using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;

namespace Glimp;

/// <summary>
/// Alle teksten van de interface in drie talen (Nederlands, Engels, Duits), per tekst naast elkaar,
/// zodat er nooit een vertaling ontbreekt. Instelling "auto" volgt de Windows-taal van de gebruiker
/// (CurrentUICulture; op RDS de taal van de sessie). Onbekende talen vallen terug op Engels.
/// In XAML: {DynamicResource L.sleutel}; in code: L.T("sleutel") of L.F("sleutel", args).
/// </summary>
public static class L
{
    public static readonly string[] Languages = { "nl", "en", "de" };

    /// <summary>Actieve taal: "nl", "en" of "de".</summary>
    public static string Lang { get; private set; } = "nl";
    private static int _i;

    public static string Resolve(string? setting)
    {
        var s = (setting ?? "auto").ToLowerInvariant();
        if (Array.IndexOf(Languages, s) >= 0) return s;
        var os = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
        return Array.IndexOf(Languages, os) >= 0 ? os : "en";
    }

    /// <summary>Stelt de taal in en zet alle teksten als resources (voor DynamicResource in XAML).</summary>
    public static void Apply(string? setting)
    {
        Lang = Resolve(setting);
        _i = Array.IndexOf(Languages, Lang);
        var res = Application.Current?.Resources;
        if (res == null) return;
        foreach (var (k, v) in Table) res["L." + k] = v[_i];
    }

    public static string T(string key) => Table.TryGetValue(key, out var v) ? v[_i] : key;
    public static string F(string key, params object[] args) => string.Format(T(key), args);

    /// <summary>Alle vertalingen van één sleutel (bijv. om een standaardwaarde in elke taal te herkennen).</summary>
    public static string[] All(string key) => Table[key];

    // nl, en, de
    private static readonly Dictionary<string, string[]> Table = new()
    {
        // ---- toetsen
        ["key.ctrl"] = new[] { "Ctrl", "Ctrl", "Strg" },
        ["key.shift"] = new[] { "Shift", "Shift", "Umschalt" },
        ["key.none"] = new[] { "Geen", "None", "Keine" },
        ["key.prtscn"] = new[] { "PrtScn", "PrtScn", "Druck" },
        ["key.space"] = new[] { "Spatie", "Space", "Leertaste" },
        ["key.insert"] = new[] { "Insert", "Insert", "Einfg" },
        ["key.delete"] = new[] { "Delete", "Delete", "Entf" },
        ["key.home"] = new[] { "Home", "Home", "Pos1" },
        ["key.end"] = new[] { "End", "End", "Ende" },
        ["key.pgup"] = new[] { "Page Up", "Page Up", "Bild auf" },
        ["key.pgdn"] = new[] { "Page Down", "Page Down", "Bild ab" },
        ["key.left"] = new[] { "Pijl links", "Left", "Nach-links" },
        ["key.up"] = new[] { "Pijl omhoog", "Up", "Nach-oben" },
        ["key.right"] = new[] { "Pijl rechts", "Right", "Nach-rechts" },
        ["key.down"] = new[] { "Pijl omlaag", "Down", "Nach-unten" },
        ["key.mute"] = new[] { "Volume dempen", "Mute", "Stumm" },
        ["key.voldown"] = new[] { "Volume omlaag", "Volume down", "Leiser" },
        ["key.volup"] = new[] { "Volume omhoog", "Volume up", "Lauter" },
        ["key.next"] = new[] { "Volgende track", "Next track", "Nächster Titel" },
        ["key.prev"] = new[] { "Vorige track", "Previous track", "Vorheriger Titel" },
        ["key.play"] = new[] { "Afspelen/pauze", "Play/pause", "Wiedergabe/Pause" },
        ["key.unknown"] = new[] { "Toets 0x{0:X2}", "Key 0x{0:X2}", "Taste 0x{0:X2}" },

        // ---- editor: tools
        ["tool.pen"] = new[] { "Pen (P)", "Pen (P)", "Stift (P)" },
        ["tool.line"] = new[] { "Lijn (L)", "Line (L)", "Linie (L)" },
        ["tool.arrow"] = new[] { "Pijl (A)", "Arrow (A)", "Pfeil (A)" },
        ["tool.rect"] = new[] { "Rechthoek (R)  —  Shift: vierkant", "Rectangle (R)  —  Shift: square", "Rechteck (R)  —  Umschalt: Quadrat" },
        ["tool.ellipse"] = new[] { "Ellips (E)  —  Shift: cirkel", "Ellipse (E)  —  Shift: circle", "Ellipse (E)  —  Umschalt: Kreis" },
        ["tool.marker"] = new[] { "Markeerstift (M)", "Highlighter (M)", "Textmarker (M)" },
        ["tool.text"] = new[] { "Tekst (T)  —  klik op tekst om te bewerken", "Text (T)  —  click text to edit it", "Text (T)  —  Text anklicken zum Bearbeiten" },
        ["tool.number"] = new[] { "Nummering (N)", "Numbering (N)", "Nummerierung (N)" },
        ["tool.blur"] = new[] { "Vervagen (B)", "Blur (B)", "Weichzeichnen (B)" },
        ["tool.redact"] = new[] { "Afschermen (X)  —  zwart vlak, niet terug te halen", "Redact (X)  —  solid black box, cannot be recovered", "Schwärzen (X)  —  schwarzes Feld, nicht wiederherstellbar" },
        ["tool.eraser"] = new[] { "Gum (G)  —  klik of sleep over een object", "Eraser (G)  —  click or drag over an object", "Radierer (G)  —  Objekt anklicken oder überstreichen" },
        ["tool.color"] = new[] { "Kleur en dikte  —  scrollwiel: dikte", "Color and thickness  —  scroll wheel: thickness", "Farbe und Stärke  —  Mausrad: Stärke" },
        ["tool.undo"] = new[] { "Ongedaan maken (Ctrl+Z)", "Undo (Ctrl+Z)", "Rückgängig (Strg+Z)" },
        ["tool.redo"] = new[] { "Opnieuw (Ctrl+Y)", "Redo (Ctrl+Y)", "Wiederholen (Strg+Y)" },
        ["act.pin"] = new[] { "Vastzetten op scherm (Ctrl+Shift+P)", "Pin to screen (Ctrl+Shift+P)", "Auf dem Bildschirm anheften (Strg+Umschalt+P)" },
        ["act.ocr"] = new[] { "Tekst herkennen en kopiëren (Ctrl+T)", "Recognize and copy text (Ctrl+T)", "Text erkennen und kopieren (Strg+T)" },
        ["act.print"] = new[] { "Afdrukken (Ctrl+P)", "Print (Ctrl+P)", "Drucken (Strg+P)" },
        ["act.copy"] = new[] { "Kopiëren naar klembord (Ctrl+C)", "Copy to clipboard (Ctrl+C)", "In die Zwischenablage kopieren (Strg+C)" },
        ["act.save"] = new[] { "Opslaan (Ctrl+S)", "Save (Ctrl+S)", "Speichern (Strg+S)" },
        ["act.close"] = new[] { "Sluiten (Esc)", "Close (Esc)", "Schließen (Esc)" },
        ["color.more"] = new[] { "Meer kleuren…", "More colors…", "Weitere Farben…" },
        ["color.thickness"] = new[] { "Dikte", "Thickness", "Stärke" },
        ["hint.thickness"] = new[] { "Dikte: {0} px", "Thickness: {0} px", "Stärke: {0} px" },

        // ---- meldingen en fouten
        ["toast.copied"] = new[] { "Gekopieerd naar klembord", "Copied to clipboard", "In die Zwischenablage kopiert" },
        ["toast.busy"] = new[] { "Klembord is bezet, probeer opnieuw", "Clipboard is busy, please try again", "Zwischenablage ist belegt, bitte erneut versuchen" },
        ["toast.saved"] = new[] { "Opgeslagen: {0}", "Saved: {0}", "Gespeichert: {0}" },
        ["toast.openFolder"] = new[] { "Klik om de map te openen", "Click to open the folder", "Klicken, um den Ordner zu öffnen" },
        ["toast.ready"] = new[] { "{0} staat klaar. Druk op {1} om een gebied vast te leggen.", "{0} is ready. Press {1} to capture an area.", "{0} ist bereit. Drücken Sie {1}, um einen Bereich aufzunehmen." },
        ["toast.readyTray"] = new[] { "{0} staat klaar. Klik op het icoon in het systeemvak om een gebied vast te leggen.", "{0} is ready. Click the icon in the notification area to capture an area.", "{0} ist bereit. Klicken Sie auf das Symbol im Infobereich, um einen Bereich aufzunehmen." },
        ["err.save"] = new[] { "Opslaan is mislukt:\n{0}", "Saving failed:\n{0}", "Speichern fehlgeschlagen:\n{0}" },
        ["err.print"] = new[] { "Afdrukken is mislukt:\n{0}", "Printing failed:\n{0}", "Drucken fehlgeschlagen:\n{0}" },
        ["err.capture"] = new[] { "Schermafbeelding maken is mislukt:\n{0}", "Taking the screenshot failed:\n{0}", "Bildschirmfoto konnte nicht erstellt werden:\n{0}" },
        ["tool.privacy"] = new[] { "Privacy (Shift+X)  —  e-mailadressen, telefoonnummers, IBAN's, BSN's en kentekens automatisch afschermen", "Privacy (Shift+X)  —  automatically redact email addresses, phone numbers, IBANs, citizen service numbers (BSN) and license plates", "Datenschutz (Umschalt+X)  —  E-Mail-Adressen, Telefonnummern, IBANs, Bürgerservicenummern (BSN) und Kennzeichen automatisch schwärzen" },
        ["privacy.busy"] = new[] { "Zoeken naar gevoelige gegevens…", "Looking for sensitive data…", "Suche nach sensiblen Daten…" },
        ["privacy.none"] = new[] { "Geen gevoelige gegevens gevonden, controleer het zelf ook", "No sensitive data found, please check yourself too", "Keine sensiblen Daten gefunden, bitte selbst prüfen" },
        ["privacy.one"] = new[] { "1 gegeven afgeschermd, controleer het resultaat  ·  Ctrl+Z maakt ongedaan", "1 item redacted, please check the result  ·  Ctrl+Z to undo", "1 Angabe geschwärzt, bitte Ergebnis prüfen  ·  Strg+Z macht rückgängig" },
        ["privacy.many"] = new[] { "{0} gegevens afgeschermd, controleer het resultaat  ·  Ctrl+Z maakt ongedaan", "{0} items redacted, please check the result  ·  Ctrl+Z to undo", "{0} Angaben geschwärzt, bitte Ergebnis prüfen  ·  Strg+Z macht rückgängig" },
        ["wel.windowTitle"] = new[] { "Welkom bij {0}", "Welcome to {0}", "Willkommen bei {0}" },
        ["wel.title"] = new[] { "Welkom bij {0}", "Welcome to {0}", "Willkommen bei {0}" },
        ["wel.step"] = new[] { "Stap {0} van {1}", "Step {0} of {1}", "Schritt {0} von {1}" },
        ["wel.next"] = new[] { "Volgende", "Next", "Weiter" },
        ["wel.back"] = new[] { "Terug", "Back", "Zurück" },
        ["wel.skip"] = new[] { "Overslaan", "Skip", "Überspringen" },
        ["wel.skipTest"] = new[] { "Test overslaan", "Skip test", "Test überspringen" },
        ["wel.start"] = new[] { "Aan de slag", "Get started", "Los geht's" },
        ["wel.s1.title"] = new[] { "Met welke toets wil je een screenshot maken?", "Which key do you want to use for screenshots?", "Mit welcher Taste möchten Sie Screenshots erstellen?" },
        ["wel.s1.text"] = new[] { "Standaard is dat de PrtScn-toets. Liever een andere toets of combinatie? Klik op de knop en druk de toets(en) in.", "By default this is the Print Screen key. Prefer another key or combination? Click the button and press the key(s).", "Standardmäßig ist das die Druck-Taste. Lieber eine andere Taste oder Kombination? Klicken Sie auf die Schaltfläche und drücken Sie die Taste(n)." },
        ["wel.s1.special"] = new[] { "Heeft je toetsenbord een aparte screenshot-toets, zoals de Logitech MX Keys? Die werkt ook, daar hoef je niets voor in te stellen.", "Does your keyboard have a separate screenshot key, like the Logitech MX Keys? That works too, no setup needed.", "Hat Ihre Tastatur eine separate Screenshot-Taste, wie die Logitech MX Keys? Die funktioniert auch, ohne Einrichtung." },
        ["wel.s2.title"] = new[] { "Probeer het even uit", "Give it a try", "Probieren Sie es aus" },
        ["wel.s2.press"] = new[] { "Druk nu op", "Press", "Drücken Sie jetzt" },
        ["wel.s2.then"] = new[] { "Sleep daarna een gebied, of klik op een venster. Druk op Enter om te kopiëren of op Esc om te sluiten.", "Then drag an area, or click a window. Press Enter to copy or Esc to close.", "Ziehen Sie dann einen Bereich auf oder klicken Sie auf ein Fenster. Eingabe kopiert, Esc schließt." },
        ["wel.s2.waiting"] = new[] { "Wachten op je toets…", "Waiting for your key…", "Warte auf Ihre Taste…" },
        ["wel.s2.nothing"] = new[] { "Gebeurt er niets? Soms komt een toets niet aan, bijvoorbeeld via Extern bureaublad of door software van het toetsenbord. Kies dan via Terug een andere combinatie, bijvoorbeeld Ctrl+Alt+S.", "Nothing happening? Sometimes a key doesn't get through, for example over Remote Desktop or because of keyboard software. Use Back to choose another combination, such as Ctrl+Alt+S.", "Passiert nichts? Manchmal kommt eine Taste nicht an, z. B. über Remotedesktop oder wegen Tastatursoftware. Wählen Sie dann über Zurück eine andere Kombination, z. B. Strg+Alt+S." },
        ["wel.s3.title"] = new[] { "Zo werkt Glimp", "How Glimp works", "So funktioniert Glimp" },
        ["wel.s3.titleOk"] = new[] { "Gelukt! Zo werkt Glimp", "It works! Here's how Glimp works", "Geschafft! So funktioniert Glimp" },
        ["wel.s3.select"] = new[] { "gebied selecteren, of één klik op een venster", "select an area, or click once on a window", "Bereich auswählen oder einmal auf ein Fenster klicken" },
        ["wel.s3.toolsKey"] = new[] { "Werkbalk rechts", "Toolbar on the right", "Leiste rechts" },
        ["wel.s3.tools"] = new[] { "pijlen, kaders, tekst, nummers, vervagen en afschermen", "arrows, boxes, text, numbers, blur and redact", "Pfeile, Rahmen, Text, Nummern, Weichzeichnen und Schwärzen" },
        ["wel.s3.privacy"] = new[] { "e-mailadressen, IBAN's en telefoonnummers automatisch afschermen", "automatically redact email addresses, IBANs and phone numbers", "E-Mail-Adressen, IBANs und Telefonnummern automatisch schwärzen" },
        ["wel.s3.copy"] = new[] { "kopiëren en klaar  ·  Ctrl+S slaat op", "copy and done  ·  Ctrl+S saves", "kopieren und fertig  ·  Strg+S speichert" },
        ["wel.s3.dragKey"] = new[] { "Object slepen", "Drag an object", "Objekt ziehen" },
        ["wel.s3.drag"] = new[] { "verplaatsen  ·  Ctrl+Z maakt ongedaan", "move it  ·  Ctrl+Z to undo", "verschieben  ·  Strg+Z macht rückgängig" },
        ["wel.s3.trayKey"] = new[] { "Glimp-icoon", "Glimp icon", "Glimp-Symbol" },
        ["wel.s3.tray"] = new[] { "in het systeemvak: klik = vastleggen, rechtsklik = menu en instellingen", "in the notification area: click = capture, right-click = menu and settings", "im Infobereich: Klick = aufnehmen, Rechtsklick = Menü und Einstellungen" },
        ["wel.s3.later"] = new[] { "Sneltoetsen, taal en opslagmap pas je later aan via Instellingen.", "You can change shortcuts, language and save folder later in Settings.", "Tastenkombinationen, Sprache und Speicherordner ändern Sie später in den Einstellungen." },
        ["ocr.noLang"] = new[] { "Geen OCR-taal geïnstalleerd in Windows", "No OCR language installed in Windows", "Keine OCR-Sprache in Windows installiert" },
        ["ocr.none"] = new[] { "Geen tekst gevonden", "No text found", "Kein Text gefunden" },
        ["ocr.one"] = new[] { "Tekst gekopieerd (1 regel)", "Text copied (1 line)", "Text kopiert (1 Zeile)" },
        ["ocr.many"] = new[] { "Tekst gekopieerd ({0} regels)", "Text copied ({0} lines)", "Text kopiert ({0} Zeilen)" },
        ["ocr.failed"] = new[] { "Tekstherkenning mislukt: {0}", "Text recognition failed: {0}", "Texterkennung fehlgeschlagen: {0}" },
        ["countdown"] = new[] { "Vastleggen over {0}…", "Capturing in {0}…", "Aufnahme in {0}…" },
        ["countdown.cancel"] = new[] { "Klik om te annuleren", "Click to cancel", "Klicken zum Abbrechen" },

        // ---- systeemvak
        ["tray.region"] = new[] { "Gebied vastleggen", "Capture area", "Bereich aufnehmen" },
        ["tray.full"] = new[] { "Volledig scherm", "Full screen", "Vollbild" },
        ["tray.repeat"] = new[] { "Laatste gebied herhalen", "Repeat last area", "Letzten Bereich wiederholen" },
        ["tray.ocr"] = new[] { "Tekst herkennen", "Recognize text", "Text erkennen" },
        ["tray.delayed"] = new[] { "Gebied vastleggen na {0} s", "Capture area after {0} s", "Bereich nach {0} s aufnehmen" },
        ["tray.settings"] = new[] { "Instellingen…", "Settings…", "Einstellungen…" },
        ["tray.folder"] = new[] { "Map met afbeeldingen openen", "Open screenshots folder", "Bilderordner öffnen" },
        ["tray.quit"] = new[] { "Afsluiten", "Exit", "Beenden" },

        // ---- vastgezet knipsel
        ["pin.title"] = new[] { "vastgezet", "pinned", "angeheftet" },
        ["pin.copy"] = new[] { "Kopiëren", "Copy", "Kopieren" },
        ["pin.save"] = new[] { "Opslaan…", "Save…", "Speichern…" },
        ["pin.print"] = new[] { "Afdrukken…", "Print…", "Drucken…" },
        ["pin.actual"] = new[] { "Ware grootte", "Actual size", "Originalgröße" },
        ["pin.close"] = new[] { "Sluiten", "Close", "Schließen" },
        ["pin.tip"] = new[] { "Slepen: verplaatsen · Scrollen: zoomen · Ctrl+scrollen: doorzichtigheid · Dubbelklik: sluiten", "Drag: move · Scroll: zoom · Ctrl+scroll: opacity · Double-click: close", "Ziehen: verschieben · Mausrad: zoomen · Strg+Mausrad: Transparenz · Doppelklick: schließen" },

        // ---- opslaan
        ["save.title"] = new[] { "Schermafbeelding opslaan", "Save screenshot", "Bildschirmfoto speichern" },
        ["save.filter"] = new[] { "PNG-afbeelding (*.png)|*.png|JPEG-afbeelding (*.jpg)|*.jpg|Bitmap (*.bmp)|*.bmp", "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg|Bitmap (*.bmp)|*.bmp", "PNG-Bild (*.png)|*.png|JPEG-Bild (*.jpg)|*.jpg|Bitmap (*.bmp)|*.bmp" },
        ["file.default"] = new[] { "{app} {datum} {tijd}", "{app} {date} {time}", "{App} {Datum} {Uhrzeit}" },

        // ---- instellingen
        ["set.windowTitle"] = new[] { "Glimp – Instellingen", "Glimp – Settings", "Glimp – Einstellungen" },
        ["set.subtitle"] = new[] { "Instellingen", "Settings", "Einstellungen" },
        ["set.hotkeys"] = new[] { "Sneltoetsen", "Keyboard shortcuts", "Tastenkürzel" },
        ["hk.region"] = new[] { "Gebied vastleggen", "Capture area", "Bereich aufnehmen" },
        ["hk.full"] = new[] { "Volledig scherm", "Full screen", "Vollbild" },
        ["hk.repeat"] = new[] { "Laatste gebied herhalen", "Repeat last area", "Letzten Bereich wiederholen" },
        ["hk.delayed"] = new[] { "Gebied vastleggen met vertraging", "Capture area with delay", "Bereich verzögert aufnehmen" },
        ["hk.ocr"] = new[] { "Tekst herkennen (OCR)", "Recognize text (OCR)", "Text erkennen (OCR)" },
        ["set.hkTip"] = new[] { "Klik en druk een toets(combinatie) in", "Click and press a key (combination)", "Klicken und Taste(nkombination) drücken" },
        ["set.hkClear"] = new[] { "Sneltoets wissen", "Clear shortcut", "Tastenkürzel löschen" },
        ["set.notSet"] = new[] { "Niet ingesteld", "Not set", "Nicht festgelegt" },
        ["set.press"] = new[] { "Druk een toets(combinatie) in…", "Press a key (combination)…", "Taste(nkombination) drücken…" },
        ["set.dupes"] = new[] { "{0} is meer dan één keer ingesteld; alleen de eerste werkt.", "{0} is assigned more than once; only the first one works.", "{0} ist mehrfach belegt; nur die erste Belegung funktioniert." },
        ["set.hkHelp"] = new[] { "Klik op een sneltoets en druk de gewenste combinatie in. Elke toets mag, ook PrtScn en Win-combinaties.", "Click a shortcut and press the key combination you want. Any key works, including PrtScn and Win combinations.", "Klicken Sie auf ein Tastenkürzel und drücken Sie die gewünschte Kombination. Jede Taste ist möglich, auch Druck und Win-Kombinationen." },
        ["set.special"] = new[] { "Speciale screenshot-toets gebruiken", "Use dedicated screenshot key", "Separate Screenshot-Taste verwenden" },
        ["set.specialHint"] = new[] { "Voor toetsenborden met een aparte screenshot-toets, zoals de Logitech MX Keys.", "For keyboards with a dedicated screenshot key, such as the Logitech MX Keys.", "Für Tastaturen mit eigener Screenshot-Taste, z. B. Logitech MX Keys." },
        ["set.specialTip"] = new[] { "Logi Options+ laat die toets Ctrl + Shift + S of Win + Shift + S versturen. Glimp reageert alleen op die toets; zelf getypt Ctrl + Shift + S blijft 'Opslaan als'.", "Logi Options+ makes that key send Ctrl + Shift + S or Win + Shift + S. Glimp only responds to the key itself; typing Ctrl + Shift + S yourself still means 'Save as'.", "Logi Options+ lässt diese Taste Strg + Umschalt + S oder Win + Umschalt + S senden. Glimp reagiert nur auf die Taste selbst; selbst getipptes Strg + Umschalt + S bleibt 'Speichern unter'." },
        ["set.saving"] = new[] { "Opslaan", "Saving", "Speichern" },
        ["set.folder"] = new[] { "Opslagmap", "Save folder", "Speicherort" },
        ["set.folderPh"] = new[] { "Afbeeldingen", "Pictures", "Bilder" },
        ["set.browse"] = new[] { "Bladeren…", "Browse…", "Durchsuchen…" },
        ["set.browseTitle"] = new[] { "Standaardmap kiezen", "Choose default folder", "Standardordner wählen" },
        ["set.fileName"] = new[] { "Bestandsnaam", "File name", "Dateiname" },
        ["set.fileNameTip"] = new[] { "Gebruik {app} (programma), {datum}, {tijd} en {gebruiker}", "Use {app} (program), {date}, {time} and {user}", "Verwenden Sie {App} (Programm), {Datum}, {Uhrzeit} und {Benutzer}" },
        ["set.example"] = new[] { "Voorbeeld: {0}", "Example: {0}", "Beispiel: {0}" },
        ["set.format"] = new[] { "Bestandsformaat", "File format", "Dateiformat" },
        ["set.remember"] = new[] { "Laatst gebruikte map onthouden", "Remember last used folder", "Zuletzt verwendeten Ordner merken" },
        ["set.quick"] = new[] { "Opslaan zonder eerst een locatie te vragen", "Save without asking for a location", "Speichern, ohne nach dem Speicherort zu fragen" },
        ["set.general"] = new[] { "Algemeen", "General", "Allgemein" },
        ["set.language"] = new[] { "Taal", "Language", "Sprache" },
        ["lang.auto"] = new[] { "Automatisch", "Automatic", "Automatisch" },
        ["set.delay"] = new[] { "Wachttijd bij vertraagd vastleggen", "Delay for delayed capture", "Wartezeit bei verzögerter Aufnahme" },
        ["set.autostart"] = new[] { "Starten met Windows", "Start with Windows", "Mit Windows starten" },
        ["set.detect"] = new[] { "Vensters herkennen: één klik legt een heel venster vast", "Detect windows: one click captures a whole window", "Fenster erkennen: ein Klick nimmt ein ganzes Fenster auf" },
        ["set.notify"] = new[] { "Melding tonen na kopiëren of opslaan", "Show a notification after copying or saving", "Nach dem Kopieren oder Speichern eine Benachrichtigung anzeigen" },
        ["set.editing"] = new[] { "Tijdens het bewerken", "While editing", "Beim Bearbeiten" },
        ["set.version"] = new[] { "Versie {0}", "Version {0}", "Version {0}" },
        ["set.openFolder"] = new[] { "Instellingenmap openen", "Open settings folder", "Einstellungsordner öffnen" },
        ["set.done"] = new[] { "Klaar", "Done", "Fertig" },

        // ---- hulp "tijdens het bewerken"
        ["help.copy"] = new[] { "kopiëren", "copy", "kopieren" },
        ["help.save"] = new[] { "opslaan", "save", "speichern" },
        ["help.print"] = new[] { "afdrukken", "print", "drucken" },
        ["help.ocr"] = new[] { "tekst herkennen", "recognize text", "Text erkennen" },
        ["help.undo"] = new[] { "ongedaan maken", "undo", "rückgängig" },
        ["help.redo"] = new[] { "opnieuw", "redo", "wiederholen" },
        ["help.close"] = new[] { "sluiten", "close", "schließen" },
        ["help.pen"] = new[] { "pen", "pen", "Stift" },
        ["help.line"] = new[] { "lijn", "line", "Linie" },
        ["help.arrow"] = new[] { "pijl", "arrow", "Pfeil" },
        ["help.rect"] = new[] { "rechthoek", "rectangle", "Rechteck" },
        ["help.ellipse"] = new[] { "ellips", "ellipse", "Ellipse" },
        ["help.marker"] = new[] { "marker", "highlighter", "Textmarker" },
        ["help.text"] = new[] { "tekst", "text", "Text" },
        ["help.number"] = new[] { "nummer", "number", "Nummer" },
        ["help.blur"] = new[] { "vervagen", "blur", "weichzeichnen" },
        ["help.redact"] = new[] { "afschermen", "redact", "schwärzen" },
        ["help.privacy"] = new[] { "privacy", "privacy", "Datenschutz" },
        ["help.eraser"] = new[] { "gum", "eraser", "Radierer" },
        ["help.tail"] = new[] { "Scrollwiel: dikte  ·  Shift: rechte lijn, vierkant of cirkel\nObject slepen: verplaatsen (met een tool actief: Ctrl+slepen)", "Scroll wheel: thickness  ·  Shift: straight line, square or circle\nDrag an object: move it (with a tool active: Ctrl+drag)", "Mausrad: Stärke  ·  Umschalt: gerade Linie, Quadrat oder Kreis\nObjekt ziehen: verschieben (bei aktivem Werkzeug: Strg+ziehen)" },
    };

    static L()
    {
        foreach (var (k, v) in Table)
            if (v.Length != Languages.Length) throw new InvalidOperationException($"Vertaling onvolledig: {k}");
    }
}
