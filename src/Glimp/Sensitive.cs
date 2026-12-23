using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;

namespace Glimp;

/// <summary>
/// Vindt gevoelige gegevens in herkende tekst (OCR): e-mailadressen, telefoonnummers, IBAN's,
/// BSN's, creditcardnummers en Nederlandse kentekens. Nummers met een controlegetal (IBAN, BSN,
/// creditcard) worden gecontroleerd, zodat gewone getallen zo min mogelijk worden afgeschermd.
/// Puur rekenwerk, geen UI: werkt op regels met woorden en hun rechthoek.
/// </summary>
public static class Sensitive
{
    public readonly record struct Word(string Text, Rect Box);

    private const RegexOptions O = RegexOptions.CultureInvariant;

    private static readonly Regex Email = new(@"[A-Za-z0-9._%+\-]+ ?@ ?[A-Za-z0-9\-]+(?:(?: \. ?| ?\.)[A-Za-z0-9\-]+)*(?: \. ?| ?\.)[A-Za-z]{2,}", O);
    private static readonly Regex Iban = new(@"\b[A-Z]{2}\d{2}(?: ?[A-Z0-9]{4}){2,7}(?: ?[A-Z0-9]{1,3})?\b", O);
    private static readonly Regex PhoneNl = new(@"(?<![\d+])(?:\+31|0031|0)(?: ?- ?| )?(?:\(0\) ?)?[1-9](?: ?- ?| )?(?:(?: ?- ?| )?\d){7}\d(?!\d)", O);
    private static readonly Regex PhoneNlParen = new(@"\(0\d{1,3}\) ?\d(?:[ \-]?\d){4,7}(?!\d)", O);
    private static readonly Regex PhoneIntl = new(@"(?<![\w+])\+[1-9]\d{0,2}(?:[ .\-]?\(?\d{1,4}\)?){2,5}(?!\d)", O);
    private static readonly Regex Bsn = new(@"(?<![\d.])\d{4}[. ]?\d{2}[. ]?\d{3}(?![\d.])", O);
    private static readonly Regex Card = new(@"(?<!\d)(?:\d[ \-]?){12,18}\d(?!\d)", O);
    private static readonly Regex Plate = new(@"\b[A-Z0-9]{1,3}-[A-Z0-9]{1,3}-[A-Z0-9]{1,3}\b", O);

    // ---- Leesfouten van Windows OCR. Cijfers komen terug als letters die erop lijken ("00" als "OO", in Consolas als
    // "ee") en in nummers duiken losse spaties op ("11 1222333"). "NL2" wordt soms "NU". Lk = een cijfer of een teken dat er een kan zijn.
    private const string Lk = @"[0-9OoØøQDaeIil|!SsBgqZz?]";
    private static readonly Regex LooseNl = new(@"(?<![A-Za-z0-9])(?:IBAN ?)?(?:NL(?: ?" + Lk + @"){2}|NU ?" + Lk + @")(?: ?[A-Z0-9al|]){3,4}(?: ?" + Lk + @"){6,10}(?![A-Za-z0-9])", O);
    private static readonly Regex LooseBe = new(@"(?<![A-Za-z0-9])(?:IBAN ?)?BE(?: ?" + Lk + @"){11,14}(?![A-Za-z0-9])", O);
    private static readonly Regex LooseDe = new(@"(?<![A-Za-z0-9])(?:IBAN ?)?DE(?: ?" + Lk + @"){18,20}(?![A-Za-z0-9])", O);
    private static readonly Regex LooseCard = new(@"(?<![A-Za-z0-9])[3-6Ss]" + Lk + @"{3}(?:[ \-]" + Lk + @"{4}){3}(?![A-Za-z0-9])", O);
    private static readonly Regex LooseBsn = new(@"(?<![A-Za-z0-9.,])(?:" + Lk + @"[. ]?){8}" + Lk + @"(?![A-Za-z0-9]|[.,]\d)", O);

    /// <summary>Tekstfragmenten die als gevoelig gelden (voor tests en uitleg).</summary>
    public static IEnumerable<string> FindInText(string line) => Matches(line).Select(m => line.Substring(m.start, m.length));

    /// <summary>Per gevonden gegeven één rechthoek (samengevoegd over de woorden die erbij horen).</summary>
    public static List<Rect> Find(IEnumerable<IReadOnlyList<Word>> lines)
    {
        var result = new List<Rect>();
        foreach (var words in lines)
        {
            if (words.Count == 0) continue;
            // Regel opbouwen met één spatie tussen woorden; per woord onthouden waar het staat.
            var spans = new List<(int start, int end, Rect box)>();
            var sb = new System.Text.StringBuilder();
            foreach (var w in words)
            {
                if (sb.Length > 0) sb.Append(' ');
                int s = sb.Length;
                sb.Append(w.Text);
                spans.Add((s, sb.Length, w.Box));
            }
            foreach (var (start, length) in Matches(sb.ToString()))
            {
                Rect r = Rect.Empty;
                foreach (var (s, e, box) in spans)
                    if (s < start + length && e > start) r.Union(box);
                if (!r.IsEmpty) result.Add(r);
            }
        }
        return result;
    }

    /// <summary>Voegt rechthoeken samen die grotendeels hetzelfde gegeven bedekken (gevonden in twee leesrondes).</summary>
    public static void Merge(List<Rect> all, Rect r)
    {
        for (int i = 0; i < all.Count; i++)
        {
            var o = Rect.Intersect(all[i], r);
            if (o.IsEmpty) continue;
            double smallest = Math.Min(all[i].Width * all[i].Height, r.Width * r.Height);
            if (o.Width * o.Height < smallest * 0.5) continue;
            all[i] = Rect.Union(all[i], r);
            return;
        }
        all.Add(r);
    }

    private static List<(int start, int length)> Matches(string line)
    {
        var found = new List<(int start, int length)>();
        void Add(Match m) { if (!found.Any(f => f.start <= m.Index && f.start + f.length >= m.Index + m.Length)) found.Add((m.Index, m.Length)); }

        foreach (Match m in Email.Matches(line)) Add(m);
        Numbers(line, found, Add);
        foreach (Match m in Plate.Matches(line)) if (IsPlate(m.Value)) Add(m);

        // Nog een keer met de letters in nummers teruggezet naar cijfers (zelfde lengte, dus dezelfde posities).
        var repaired = RepairDigits(line);
        if (repaired != line) Numbers(repaired, found, Add);

        // Aan de vorm herkenbare nummers met leesfouten; het controlegetal klopt dan niet meer.
        foreach (var rx in new[] { LooseNl, LooseBe, LooseDe })
            foreach (Match m in rx.Matches(line)) if (Digits(m.Value).Length >= 6) Add(m);
        foreach (Match m in LooseCard.Matches(line))
            if (Digits(m.Value).Length is >= 4 and < 16) Add(m); // 16 echte cijfers: dan moet het controlegetal kloppen
        foreach (Match m in LooseBsn.Matches(line))
            if (Digits(m.Value).Length >= 5 && LooksLikeBsn(m.Value)) Add(m);
        return found;
    }

    private static void Numbers(string line, List<(int start, int length)> found, Action<Match> Add)
    {
        foreach (Match m in Iban.Matches(line))
        {
            // Het laatste groepje kan een los woord zijn ("BE68 5390 0754 7034 EUR"): dan korter proberen.
            var v = m.Value;
            while (!IsIban(v) && v.LastIndexOf(' ') > 4) v = v.Substring(0, v.LastIndexOf(' '));
            if (IsIban(v)) found.Add((m.Index, v.Length));
        }
        foreach (Match m in Card.Matches(line)) if (IsCard(m.Value)) Add(m);
        foreach (Match m in PhoneNl.Matches(line)) Add(m);
        foreach (Match m in PhoneNlParen.Matches(line)) if (Digits(m.Value).Length == 10) Add(m);
        foreach (Match m in PhoneIntl.Matches(line)) { int d = Digits(m.Value).Length; if (d is >= 9 and <= 15) Add(m); }
        foreach (Match m in Bsn.Matches(line)) if (IsBsn(m.Value)) Add(m);
    }

    private static bool IsLookalike(char c) => "OoØøQDaeIil|!SsBgqZz?".IndexOf(c) >= 0;

    /// <summary>De cijfers waar een teken voor kan staan; S is even vaak een 8 als een 5, e een 0 of 6.</summary>
    private static string Options(char c) => c switch
    {
        'O' or 'o' or 'Ø' or 'ø' or 'Q' or 'D' or 'a' => "0",
        'e' => "06",
        'I' or 'i' or 'l' or '|' or '!' => "1",
        'S' or 's' => "58",
        'B' => "8",
        'g' or 'q' => "9",
        'Z' or 'z' => "2",
        '?' => "72",
        _ => c.ToString(),
    };

    /// <summary>Zet letters om naar cijfers, alleen in woorden die verder vooral uit cijfers bestaan.</summary>
    private static string RepairDigits(string line)
    {
        var words = line.Split(' ');
        for (int i = 0; i < words.Length; i++)
        {
            var w = words[i];
            int digits = w.Count(Compat.IsAsciiDigit), look = w.Count(IsLookalike);
            if (look == 0 || digits < look || w.Any(c => Compat.IsAsciiLetter(c) && !IsLookalike(c))) continue;
            words[i] = new string(w.Select(c => IsLookalike(c) ? Options(c)[0] : c).ToArray());
        }
        return string.Join(" ", words);
    }

    /// <summary>Is er een lezing van de twijfelachtige tekens die een geldig BSN oplevert?</summary>
    private static bool LooksLikeBsn(string s)
    {
        // Losse getallen naast elkaar ("12 345 678 9") zijn geen BSN: er moet één lang stuk in zitten, of de vorm 4-2-3.
        var parts = s.Split(' ', '.');
        bool shape = parts.Length == 3 && parts[0].Length == 4 && parts[1].Length == 2;
        if (!shape && parts.Max(p => p.Length) < 6) return false;
        IEnumerable<string> read = new[] { "" };
        foreach (char c in s)
            if (c != ' ' && c != '.') read = read.SelectMany(r => Options(c).Select(o => r + o));
        return read.Any(IsBsn); // hooguit 2^4 mogelijkheden: minstens vijf tekens zijn echte cijfers
    }

    private static string Digits(string s) => new(s.Where(Compat.IsAsciiDigit).ToArray());

    private static readonly Regex IbanShape = new(@"^(?:NL\d{2}[A-Z]{4}\d{10}|BE\d{14}|DE\d{20})$", O);

    /// <summary>
    /// IBAN-controle (mod 97). Een NL/BE/DE-IBAN telt ook bij een fout controlegetal: OCR leest soms één
    /// teken verkeerd, en dan moet het nummer toch afgeschermd worden.
    /// </summary>
    public static bool IsIban(string s)
    {
        var v = new string(s.Where(Compat.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();
        if (v.Length < 15 || v.Length > 34) return false;
        if (IbanShape.IsMatch(v)) return true;
        var r = v.Substring(4) + v.Substring(0, 4);
        int mod = 0;
        foreach (char c in r)
        {
            int n = Compat.IsAsciiDigit(c) ? c - '0' : c - 'A' + 10;
            mod = n >= 10 ? (mod * 100 + n) % 97 : (mod * 10 + n) % 97;
        }
        return mod == 1;
    }

    /// <summary>BSN-controle (elfproef).</summary>
    public static bool IsBsn(string s)
    {
        var d = Digits(s);
        if (d.Length != 9 || d.All(c => c == d[0])) return false;
        int sum = 0;
        for (int i = 0; i < 8; i++) sum += (d[i] - '0') * (9 - i);
        sum -= d[8] - '0';
        return sum % 11 == 0;
    }

    /// <summary>Creditcard-controle (Luhn).</summary>
    public static bool IsCard(string s)
    {
        var d = Digits(s);
        if (d.Length < 13 || d.Length > 19) return false;
        int sum = 0; bool dbl = false;
        for (int i = d.Length - 1; i >= 0; i--)
        {
            int n = d[i] - '0';
            if (dbl) { n *= 2; if (n > 9) n -= 9; }
            sum += n; dbl = !dbl;
        }
        return sum % 10 == 0;
    }

    /// <summary>Nederlands kenteken: 6 tekens in drie groepen, letters én cijfers.</summary>
    public static bool IsPlate(string s)
    {
        var v = s.Replace("-", "");
        return v.Length == 6 && v.Any(Compat.IsAsciiLetter) && v.Any(Compat.IsAsciiDigit);
    }
}
