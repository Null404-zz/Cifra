using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Maui.Graphics.Platform;
using UglyToad.PdfPig;

namespace CifrasApp;

public static class Store
{
    static string P => Path.Combine(FileSystem.AppDataDirectory, "cifras.json");
    public static List<Song> All = new();
    public static void Load() { try { if (File.Exists(P)) All = JsonSerializer.Deserialize<List<Song>>(File.ReadAllText(P)) ?? new(); } catch { All = new(); } }
    public static void Save() { try { File.WriteAllText(P, JsonSerializer.Serialize(All)); } catch { } }
    public static string Export() => JsonSerializer.Serialize(All);
    public static int Import(string json)
    {
        var a = JsonSerializer.Deserialize<List<Song>>(json ?? "") ?? new(); int n = 0;
        foreach (var s in a) if (s.Text != "" && !All.Any(x => x.Id == s.Id)) { All.Add(s); n++; }
        Save(); return n;
    }
}

public static class Net
{
    public static readonly HttpClient Http = Make();
    static HttpClient Make()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Mobile Safari/537.36");
        return h;
    }
}

public static class CoverService
{
    // Capa exata: link da música no Spotify (oEmbed público, sem login).
    public static async Task<byte[]> SpotifyAsync(string link)
    {
        var j = await Net.Http.GetStringAsync("https://open.spotify.com/oembed?url=" + Uri.EscapeDataString(link));
        var u = JsonDocument.Parse(j).RootElement.GetProperty("thumbnail_url").GetString();
        return await Net.Http.GetByteArrayAsync(u);
    }
    // Busca automática por nome (mesma capa do álbum, via catálogo público da Apple).
    public static async Task<byte[]> ItunesAsync(string q)
    {
        var j = await Net.Http.GetStringAsync("https://itunes.apple.com/search?media=music&entity=song&limit=1&term=" + Uri.EscapeDataString(q));
        var r = JsonDocument.Parse(j).RootElement.GetProperty("results");
        if (r.GetArrayLength() == 0) return null;
        return await Net.Http.GetByteArrayAsync(r[0].GetProperty("artworkUrl100").GetString().Replace("100x100", "600x600"));
    }
    public static string Save(byte[] data, string id)
    {
        using var ms = new MemoryStream(data);
        var img = PlatformImage.FromStream(ms).Downsize(300, true);
        var dir = Path.Combine(FileSystem.AppDataDirectory, "covers"); Directory.CreateDirectory(dir);
        foreach (var old in Directory.GetFiles(dir, id + "_*.jpg")) { try { File.Delete(old); } catch { } }
        var p = Path.Combine(dir, $"{id}_{DateTime.Now.Ticks}.jpg");
        File.WriteAllBytes(p, img.AsBytes(ImageFormat.Jpeg, 0.85f));
        return p;
    }
}

public static class HtmlImport
{
    public static (string title, string artist, string text) Read(string html)
    {
        string Tag(string t) { var m = Regex.Match(html, $@"<{t}[^>]*>(.*?)</{t}>", RegexOptions.Singleline | RegexOptions.IgnoreCase); return m.Success ? WebUtility.HtmlDecode(Regex.Replace(m.Groups[1].Value, "<[^>]+>", "")).Trim() : ""; }
        var pre = Regex.Matches(html, @"<pre[^>]*>(.*?)</pre>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        var body = pre.Count > 0 ? string.Join("\n\n", pre.Select(m => m.Groups[1].Value)) : html;
        body = Regex.Replace(body, @"<(script|style)[^>]*>.*?</\1>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        body = Regex.Replace(body, @"<br\s*/?>", "\n", RegexOptions.IgnoreCase);
        body = WebUtility.HtmlDecode(Regex.Replace(body, "<[^>]+>", "")).Replace("\r", "");
        var text = Engine.CleanPdf(body);
        if (string.IsNullOrWhiteSpace(text)) throw new Exception("vazio");
        return (Tag("h1"), Tag("h2"), text);
    }
    public static async Task<(string title, string artist, string text)> FromUrlAsync(string url)
    {
        var u = url.Trim();
        if (!u.Contains("imprimir")) u = u.TrimEnd('/') + "/imprimir.html?notation=american";
        return Read(await Net.Http.GetStringAsync(u));
    }
}

public static class PdfImport
{
    public static string Read(Stream input)
    {
        using var doc = PdfDocument.Open(input);
        var pages = new List<string>();
        foreach (var page in doc.GetPages())
        {
            var ls = page.Letters.Where(l => !string.IsNullOrEmpty(l.Value)).ToList();
            if (ls.Count == 0) continue;
            var ws = ls.Where(l => l.Value.Trim().Length > 0 && l.Width > 0).Select(l => l.Width).OrderBy(x => x).ToList();
            double cw = ws.Count > 0 ? ws[ws.Count / 2] : 6;
            double minX = ls.Min(l => l.StartBaseLine.X);
            var gs = new List<(double y, List<UglyToad.PdfPig.Content.Letter> l)>();
            foreach (var l in ls.OrderByDescending(l => l.StartBaseLine.Y).ThenBy(l => l.StartBaseLine.X))
            {
                if (gs.Count > 0 && Math.Abs(gs[^1].y - l.StartBaseLine.Y) < Math.Max(2, l.PointSize * .45)) gs[^1].l.Add(l);
                else gs.Add((l.StartBaseLine.Y, new() { l }));
            }
            var ds = new List<double>();
            for (int i = 1; i < gs.Count; i++) ds.Add(gs[i - 1].y - gs[i].y);
            ds.Sort(); double med = ds.Count > 0 ? ds[ds.Count / 2] : 12;
            var lines = new List<string>();
            for (int i = 0; i < gs.Count; i++)
            {
                if (i > 0 && gs[i - 1].y - gs[i].y > 1.7 * med) lines.Add("");
                var sb = new StringBuilder();
                foreach (var l in gs[i].l.OrderBy(l => l.StartBaseLine.X))
                {
                    int col = (int)Math.Round((l.StartBaseLine.X - minX) / cw);
                    while (sb.Length < col) sb.Append(' ');
                    sb.Append(l.Value);
                }
                lines.Add(sb.ToString().TrimEnd());
            }
            pages.Add(string.Join("\n", lines));
        }
        return Engine.CleanPdf(string.Join("\n\n", pages));
    }
}
