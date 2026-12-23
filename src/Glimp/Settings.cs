using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;

namespace Glimp;

/// <summary>
/// Instellingen per gebruiker in %APPDATA%\Glimp\settings.json (werkt met roaming profielen / FSLogix op RDS).
/// Beheerders kunnen standaardwaarden voor alle gebruikers zetten in %ProgramData%\Glimp\defaults.json.
/// </summary>
public sealed class Settings
{
    public Hotkey HotkeyRegion { get; set; } = new(0x2C, Mods.None);          // PrtScn
    public Hotkey HotkeyFullscreen { get; set; } = new(0x2C, Mods.Shift);     // Shift + PrtScn
    public Hotkey HotkeyRepeatLast { get; set; } = Hotkey.None;
    public Hotkey HotkeyOcr { get; set; } = Hotkey.None;
    public Hotkey HotkeyDelayed { get; set; } = Hotkey.None;
    /// <summary>Seconden wachten bij "vastleggen met vertraging" (3, 5 of 10).</summary>
    private int _delay = 3;
    public int DelaySeconds { get => _delay; set => _delay = value >= 10 ? 10 : value >= 5 ? 5 : 3; }
    /// <summary>"auto" (Windows-taal van de gebruiker), "nl", "en" of "de".</summary>
    public string Language { get; set; } = "auto";
    /// <summary>Screenshot-toets van bijv. Logitech MX Keys (via Logi Options+) legt een gebied vast. Zie HotkeyHook.ScreenshotKeyAction.</summary>
    public bool KeyboardScreenshotKey { get; set; } = true;

    public string SaveFolder { get; set; } = "";
    public bool RememberLastFolder { get; set; } = true;
    public string LastFolder { get; set; } = "";
    /// <summary>Leeg = standaardnaam in de taal van de gebruiker (zie L "file.default").</summary>
    public string FileNamePattern { get; set; } = "";
    public string Format { get; set; } = "png";
    public bool QuickSave { get; set; }

    public bool StartWithWindows { get; set; } = true;
    public bool DetectWindows { get; set; } = true;
    public bool ShowNotifications { get; set; } = true;

    public string Color { get; set; } = "#FFE53935";
    /// <summary>Laatst gebruikte tekentool; staat bij de volgende opname meteen klaar.</summary>
    public string LastTool { get; set; } = "None";
    /// <summary>Welkomstscherm (sneltoets kiezen, test, uitleg) is afgerond of overgeslagen. Beheerders: true in defaults.json.</summary>
    public bool WelcomeDone { get; set; }
    public int Thickness { get; set; } = 3;
    public string[] RecentColors { get; set; } = Array.Empty<string>();

    public string? LastRegionDevice { get; set; }
    public int[]? LastRegion { get; set; }   // x, y, w, h in fysieke pixels (virtueel scherm)

    [JsonIgnore]
    public string EffectiveSaveFolder =>
        RememberLastFolder && Directory.Exists(LastFolder) ? LastFolder :
        !string.IsNullOrWhiteSpace(SaveFolder) ? Environment.ExpandEnvironmentVariables(SaveFolder) :
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

    public static string UserDir { get; } = Autostart.IsPackaged
        ? Autostart.PackagedDataDir
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppInfo.Name);
    private static string UserFile => Path.Combine(UserDir, "settings.json");
    private static string DefaultsFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), AppInfo.Name, "defaults.json");

    public static Settings Load()
    {
        foreach (var f in new[] { UserFile, DefaultsFile })
        {
            try
            {
                if (File.Exists(f)) return FromJson(File.ReadAllText(f));
            }
            catch { /* kapot bestand: val terug op standaard */ }
        }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(UserDir);
            var tmp = UserFile + ".tmp";
            File.WriteAllText(tmp, ToJson(), new UTF8Encoding(false));
            if (File.Exists(UserFile)) File.Replace(tmp, UserFile, null);
            else File.Move(tmp, UserFile);
        }
        catch { }
    }

    /// <summary>Het patroon dat gebruikt wordt: een standaardnaam (in welke taal ook opgeslagen) volgt de huidige taal.</summary>
    [JsonIgnore]
    public string EffectiveFileNamePattern =>
        IsDefaultPattern(FileNamePattern) ? L.T("file.default") : FileNamePattern;

    /// <summary>Standaardnamen van eerdere versies (zonder {app}); die volgen ook de nieuwe standaard.</summary>
    private static readonly string[] LegacyDefaults =
        { "Schermafbeelding {datum} {tijd}", "Screenshot {date} {time}", "Bildschirmfoto {Datum} {Uhrzeit}" };

    public static bool IsDefaultPattern(string? p) =>
        string.IsNullOrWhiteSpace(p) || Array.IndexOf(L.All("file.default"), p) >= 0 || Array.IndexOf(LegacyDefaults, p) >= 0;

    /// <param name="app">Programma dat voorop stond (bijv. "Outlook"); leeg = {app} vervalt netjes.</param>
    public string BuildFileName(string? app = null)
    {
        var now = DateTime.Now;
        var name = EffectiveFileNamePattern;
        foreach (var t in new[] { "{app}", "{programma}", "{programm}" }) name = name.ReplaceIgnoreCase(t, app ?? "");
        // Plaatshouders in alle drie de talen, hoofdletterongevoelig.
        foreach (var t in new[] { "{datum}", "{date}" }) name = name.ReplaceIgnoreCase(t, now.ToString("yyyy-MM-dd"));
        foreach (var t in new[] { "{tijd}", "{time}", "{uhrzeit}" }) name = name.ReplaceIgnoreCase(t, now.ToString("HHmmss"));
        foreach (var t in new[] { "{gebruiker}", "{user}", "{benutzer}" }) name = name.ReplaceIgnoreCase(t, Environment.UserName);
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = System.Text.RegularExpressions.Regex.Replace(name, @"\s{2,}", " ").Trim();
        if (name.Length == 0) name = now.ToString("yyyy-MM-dd HHmmss");
        return name + "." + (Format == "jpg" ? "jpg" : Format == "bmp" ? "bmp" : "png");
    }
    // ---------------------------------------------------------------- JSON
    // Eigen, kleine JSON-lezer/schrijver (alleen wat settings.json nodig heeft), zodat Glimp niets nodig heeft
    // buiten .NET Framework 4.8 dat in Windows zit. Zelfde formaat als eerdere versies:
    // sneltoets = {"Vk": 44, "Mods": "Ctrl, Shift"}.

    private static IEnumerable<PropertyInfo> Persisted =>
        typeof(Settings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite && p.GetCustomAttribute<JsonIgnoreAttribute>() == null);

    internal static Settings FromJson(string text)
    {
        var s = new Settings();
        if (!(new JsonReader(text).ReadValue() is Dictionary<string, object?> obj)) return s;
        foreach (var p in Persisted)
        {
            var hit = obj.Keys.FirstOrDefault(k => string.Equals(k, p.Name, StringComparison.OrdinalIgnoreCase));
            if (hit == null) continue;
            try
            {
                var v = Convert(obj[hit], p.PropertyType);
                if (v != null || !p.PropertyType.IsValueType) p.SetValue(s, v);
            }
            catch { /* één onleesbare waarde: standaard houden */ }
        }
        return s;
    }

    private static object? Convert(object? v, Type t)
    {
        if (v == null) return null;
        if (t == typeof(string)) return v as string ?? System.Convert.ToString(v, CultureInfo.InvariantCulture);
        if (t == typeof(bool)) return v is bool b ? b : bool.Parse(v.ToString()!);
        if (t == typeof(int)) return System.Convert.ToInt32(v, CultureInfo.InvariantCulture);
        if (t == typeof(string[])) return ((List<object?>)v).Select(x => x?.ToString() ?? "").ToArray();
        if (t == typeof(int[])) return ((List<object?>)v).Select(x => System.Convert.ToInt32(x, CultureInfo.InvariantCulture)).ToArray();
        if (t == typeof(Hotkey))
        {
            var d = (Dictionary<string, object?>)v;
            object? Get(string name) => d.FirstOrDefault(kv => string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)).Value;
            int vk = System.Convert.ToInt32(Get("Vk") ?? 0, CultureInfo.InvariantCulture);
            var m = Get("Mods");
            var mods = m is string ms ? (Mods)Enum.Parse(typeof(Mods), ms, true) : (Mods)System.Convert.ToInt32(m ?? 0, CultureInfo.InvariantCulture);
            return new Hotkey(vk, mods);
        }
        return null;
    }

    internal string ToJson()
    {
        var sb = new StringBuilder("{");
        bool first = true;
        foreach (var p in Persisted)
        {
            sb.Append(first ? "\n  " : ",\n  ");
            first = false;
            sb.Append(Quote(p.Name)).Append(": ");
            Write(sb, p.GetValue(this));
        }
        return sb.Append("\n}").ToString();
    }

    private static void Write(StringBuilder sb, object? v)
    {
        switch (v)
        {
            case null: sb.Append("null"); break;
            case string s: sb.Append(Quote(s)); break;
            case bool b: sb.Append(b ? "true" : "false"); break;
            case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
            case Hotkey h: sb.Append("{ \"Vk\": ").Append(h.Vk.ToString(CultureInfo.InvariantCulture)).Append(", \"Mods\": ").Append(Quote(h.Mods.ToString())).Append(" }"); break;
            case IEnumerable e:
                sb.Append('[');
                bool first = true;
                foreach (var x in e) { if (!first) sb.Append(", "); first = false; Write(sb, x); }
                sb.Append(']');
                break;
            default: sb.Append(Quote(v.ToString() ?? "")); break;
        }
    }

    private static string Quote(string s)
    {
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    /// <summary>Minimale JSON-parser: objecten, arrays, strings, getallen, true/false/null.</summary>
    private sealed class JsonReader
    {
        private readonly string _s;
        private int _i;
        public JsonReader(string s) { _s = s; }

        private void Ws() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
        private char Peek() { Ws(); if (_i >= _s.Length) throw new FormatException("einde"); return _s[_i]; }
        private void Expect(char c) { if (Peek() != c) throw new FormatException($"'{c}' verwacht"); _i++; }

        public object? ReadValue()
        {
            char c = Peek();
            if (c == '{')
            {
                _i++;
                var d = new Dictionary<string, object?>();
                if (Peek() == '}') { _i++; return d; }
                while (true)
                {
                    var key = ReadString();
                    Expect(':');
                    d[key] = ReadValue();
                    if (Peek() == ',') { _i++; continue; }
                    Expect('}');
                    return d;
                }
            }
            if (c == '[')
            {
                _i++;
                var l = new List<object?>();
                if (Peek() == ']') { _i++; return l; }
                while (true)
                {
                    l.Add(ReadValue());
                    if (Peek() == ',') { _i++; continue; }
                    Expect(']');
                    return l;
                }
            }
            if (c == '"') return ReadString();
            if (Word("true")) return true;
            if (Word("false")) return false;
            if (Word("null")) return null;
            int start = _i;
            while (_i < _s.Length && "+-0123456789.eE".IndexOf(_s[_i]) >= 0) _i++;
            if (_i == start) throw new FormatException("onverwacht teken");
            return double.Parse(_s.Substring(start, _i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        private bool Word(string w)
        {
            if (string.CompareOrdinal(_s, _i, w, 0, w.Length) != 0) return false;
            _i += w.Length;
            return true;
        }

        private string ReadString()
        {
            Expect('"');
            var sb = new StringBuilder();
            while (true)
            {
                if (_i >= _s.Length) throw new FormatException("string niet afgesloten");
                char c = _s[_i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                char e = _s[_i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u': sb.Append((char)int.Parse(_s.Substring(_i, 4), NumberStyles.HexNumber)); _i += 4; break;
                    default: sb.Append(e); break;
                }
            }
        }
    }
}

public static class AppInfo
{
    public const string Name = "Glimp";
    public const string DisplayName = "Glimp";
    public const string StartupTaskId = "GlimpStartup";
}
