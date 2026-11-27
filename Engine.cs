using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace CifrasApp;

public class Song
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Url { get; set; } = "";
    public string Text { get; set; } = "";
    public string Key { get; set; } = "C";
    public int St { get; set; }
    public int Capo { get; set; }
    public int CapoPrev { get; set; }
    public int Fs { get; set; } = 14;
    public int Sp { get; set; } = 3;
    public bool HideTab { get; set; }
    public string Cover { get; set; } = "";

    [JsonIgnore] public bool HasCover => !string.IsNullOrEmpty(Cover) && File.Exists(Cover);
    [JsonIgnore] public ImageSource CoverSrc => HasCover ? ImageSource.FromFile(Cover) : null;
    [JsonIgnore] public string Initial => Title.Length > 0 ? Title[..1].ToUpper() : "?";
    [JsonIgnore] public Color Tint { get { int h = 0; foreach (var c in Title) h = (h * 31 + c) % 360; return Color.FromHsla(h / 360.0, .38, .38, 1); } }
    [JsonIgnore] public string Sub => $"{(Artist.Length > 0 ? Artist : "Sem artista")} · tom {Engine.KeyName(Key, St)}{(Capo > 0 ? $" · capo {Capo}" : "")}";
}

public static class Engine
{
    public static readonly string[] NS = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    static readonly string[] NF = { "C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B" };
    static readonly HashSet<string> FlatKeys = new() { "F", "Bb", "Eb", "Ab", "Db", "Gb", "Dm", "Gm", "Cm", "Fm", "Bbm", "Ebm" };
    static readonly Regex Chord = new(@"^[A-G][#b]?(?:maj|min|dim|aug|sus|add|m|M|º|°|\+|-|\d|#|b|\(|\))*(?:/[A-G][#b]?)?$");
    static readonly Regex Neutral = new(@"^(\||\|\||x\d+|\d+x|\(\d+x\)|N\.?C\.?|-+|/|%|\[.*|.*\]|.*:)$", RegexOptions.IgnoreCase);
    static readonly Regex Easy = new(@"^(C|D|E|G|A|Am|Em|Dm)(7|maj7|sus4|sus2)?$");
    static readonly Regex TabRx = new(@"^[A-Ga-g]?[#b]?\s*[|:]?[-0-9hpbrxsv/\\~()|^.*\s]+$");
    static readonly Regex Ch = new(@"^([A-G][#b]?)(.*?)(?:/([A-G][#b]?))?$");

    static int Idx(string n)
    {
        int b = n[0] switch { 'C' => 0, 'D' => 2, 'E' => 4, 'F' => 5, 'G' => 7, 'A' => 9, _ => 11 };
        if (n.Length > 1) b += n[1] == '#' ? 1 : -1;
        return (b + 12) % 12;
    }
    static string Note(int i, bool f) => (f ? NF : NS)[((i % 12) + 12) % 12];
    static string[] W(string l) => l.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);

    public static string TChord(string t, int n, bool f)
    {
        var m = Ch.Match(t);
        if (!m.Success) return t;
        return Note(Idx(m.Groups[1].Value) + n, f) + m.Groups[2].Value +
               (m.Groups[3].Success ? "/" + Note(Idx(m.Groups[3].Value) + n, f) : "");
    }
    static (string a, string c, string b) Split(string t)
    {
        var lead = t.StartsWith("(") ? "(" : "";
        var rest = t[lead.Length..];
        var trail = lead != "" && rest.EndsWith(")") ? ")" : "";
        return (lead, rest[..(rest.Length - trail.Length)], trail);
    }
    static bool IsTok(string t) => Chord.IsMatch(Split(t).c);

    public static bool IsChordLine(string l)
    {
        if (string.IsNullOrWhiteSpace(l)) return false;
        int n = 0;
        foreach (var t in W(l)) { if (IsTok(t)) n++; else if (!Neutral.IsMatch(t)) return false; }
        return n > 0;
    }
    static string TLine(string l, int n, bool f)
    {
        var o = new StringBuilder();
        foreach (Match m in Regex.Matches(l, @"\S+"))
        {
            var t = m.Value;
            if (IsTok(t)) { var (a, c, b) = Split(t); t = a + TChord(c, n, f) + b; }
            while (o.Length < m.Index) o.Append(' ');
            if (o.Length > 0 && o[^1] != ' ') o.Append(' ');
            o.Append(t);
        }
        return o.ToString();
    }
    public static string[] TransposeText(string text, int n, bool f) =>
        text.Replace("\r", "").Split('\n').Select(l => IsChordLine(l) ? (n == 0 && !f ? l : TLine(l, n, f)) : l).ToArray();

    public static string FirstChord(string text)
    {
        foreach (var l in text.Split('\n'))
            if (IsChordLine(l))
                foreach (var t in W(l))
                    if (IsTok(t))
                    {
                        var c = Split(t).c.Split('/')[0];
                        var m = Regex.Match(c, @"^([A-G][#b]?)(m(?!aj|in)|min)?");
                        return m.Groups[1].Value + (m.Groups[2].Success ? "m" : "");
                    }
        return "C";
    }
    public static string KeyName(string orig, int n)
    {
        bool mi = orig.EndsWith("m");
        int tg = Idx(orig.Replace("m", "")) + n;
        var sh = Note(tg, false); var fl = Note(tg, true);
        return (FlatKeys.Contains(fl + (mi ? "m" : "")) ? fl : sh) + (mi ? "m" : "");
    }
    public static bool UseFlat(string orig, int n) => FlatKeys.Contains(KeyName(orig, n));

    static List<string> AllChords(string text)
    {
        var r = new List<string>();
        foreach (var l in text.Split('\n'))
            if (IsChordLine(l))
                foreach (var t in W(l)) if (IsTok(t)) { var c = Split(t).c; if (!r.Contains(c)) r.Add(c); }
        return r;
    }
    public static List<(int capo, List<string> shapes)> CapoSug(Song s, int sound)
    {
        var chords = AllChords(s.Text).Select(c => TChord(c, sound, false)).ToList();
        int bs = chords.Count(x => Easy.IsMatch(x.Split('/')[0]));
        var res = new List<(int c, int score, List<string> sh)>();
        for (int c = 1; c <= 7; c++)
        {
            var sh = chords.Select(x => TChord(x, -c, UseFlat(s.Key, sound - c))).ToList();
            res.Add((c, sh.Count(x => Easy.IsMatch(x.Split('/')[0])), sh));
        }
        return res.Where(r => r.score > bs).OrderByDescending(r => r.score).ThenBy(r => r.c).Take(3)
                  .Select(r => (r.c, r.sh)).ToList();
    }

    public static bool IsTabLine(string l)
    {
        var t = l.Trim();
        if (t == "" || IsChordLine(l)) return false;
        if (t.Count(c => c == '-') < 4 || !Regex.IsMatch(t, @"[|0-9]")) return false;
        return TabRx.IsMatch(t);
    }
    public static bool HasTabs(string x) => x.Split('\n').Any(IsTabLine);

    // Remove tablaturas e junta, na mesma linha, os acordes que ficavam entre os blocos.
    public static string StripTabs(string text)
    {
        var L = text.Replace("\r", "").Split('\n'); var o = new List<string>(); bool pend = false;
        for (int i = 0; i < L.Length; i++)
        {
            if (IsTabLine(L[i])) { pend = true; continue; }
            if (Regex.IsMatch(L[i], @"^\s*\[?\s*(tab|tablatura)\b", RegexOptions.IgnoreCase))
            {
                int j = i + 1; while (j < L.Length && L[j].Trim() == "") j++;
                if (j < L.Length && IsTabLine(L[j])) { pend = true; continue; }
            }
            if (pend && IsChordLine(L[i]))
            {
                int k = o.Count - 1; while (k >= 0 && o[k].Trim() == "") k--;
                if (k >= 0 && IsChordLine(o[k]))
                {
                    o[k] = o[k].TrimEnd() + "   " + L[i].Trim();
                    o.RemoveRange(k + 1, o.Count - k - 1); pend = false; continue;
                }
            }
            if (L[i].Trim() != "" && !IsChordLine(L[i])) pend = false;
            o.Add(L[i]);
        }
        return Regex.Replace(string.Join("\n", o), @"\n{3,}", "\n\n");
    }

    public static string CleanPdf(string t) => Regex.Replace(string.Join("\n", t.Split('\n').Where(l =>
        !Regex.IsMatch(l, "cifraclub", RegexOptions.IgnoreCase) &&
        !Regex.IsMatch(l, @"^\s*(p[áa]gina\s*)?\d+\s*(/|de)\s*\d+\s*$", RegexOptions.IgnoreCase))), @"\n{3,}", "\n\n").Trim();

    // Detecção de altura da nota por autocorrelação (afinador).
    public static double Pitch(float[] b, int sr)
    {
        int n = b.Length; double rms = 0; foreach (var v in b) rms += v * v;
        if (Math.Sqrt(rms / n) < 0.01) return -1;
        int r1 = 0, r2 = n - 1; const double th = .2;
        for (int i = 0; i < n / 2; i++) if (Math.Abs(b[i]) < th) { r1 = i; break; }
        for (int i = 1; i < n / 2; i++) if (Math.Abs(b[n - i]) < th) { r2 = n - i; break; }
        var x = b[r1..r2]; n = x.Length; if (n < 200) return -1;
        var c = new double[n];
        for (int i = 0; i < n; i++) for (int j = 0; j < n - i; j++) c[i] += x[j] * x[j + i];
        int d = 0; while (d < n - 1 && c[d] > c[d + 1]) d++;
        double mx = -1; int mp = -1;
        for (int i = d; i < n; i++) if (c[i] > mx) { mx = c[i]; mp = i; }
        if (mp <= 0 || mp >= n - 1) return -1;
        double T = mp, x1 = c[mp - 1], x2 = c[mp], x3 = c[mp + 1], a = (x1 + x3 - 2 * x2) / 2, bb = (x3 - x1) / 2;
        if (a != 0) T -= bb / (2 * a);
        return sr / T;
    }
}
