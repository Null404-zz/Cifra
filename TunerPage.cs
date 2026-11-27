using Android.Media;

namespace CifrasApp;

public class TunerPage : ContentPage
{
    static readonly (string n, double f)[] Strings = { ("E2", 82.41), ("A2", 110), ("D3", 146.83), ("G3", 196), ("B3", 246.94), ("E4", 329.63) };
    readonly Label note = new() { Text = "–", FontSize = 72, FontAttributes = FontAttributes.Bold, HorizontalOptions = LayoutOptions.Center };
    readonly Label freq = new() { Text = "Ligue o microfone e toque uma corda", HorizontalOptions = LayoutOptions.Center };
    readonly Label hint = new() { FontSize = 12, Opacity = .7, Text = "Toque em uma nota para ouvir a referência (violão em afinação padrão)." };
    readonly BoxView marker = new() { Color = UI.Chord, CornerRadius = 3 };
    readonly Button go;
    readonly List<(Button b, double f)> chips = new();
    AudioRecord rec; CancellationTokenSource cts;

    public TunerPage()
    {
        Title = "Afinador";
        go = UI.B("Ligar microfone", Toggle); go.BackgroundColor = UI.Acc; go.TextColor = Colors.White;
        var bar = new AbsoluteLayout { HeightRequest = 22, Margin = new Thickness(0, 16), BackgroundColor = Colors.Gray.WithAlpha(.25f) };
        AbsoluteLayout.SetLayoutFlags(marker, Microsoft.Maui.Layouts.AbsoluteLayoutFlags.XProportional);
        AbsoluteLayout.SetLayoutBounds(marker, new Rect(.5, 0, 8, 22)); bar.Children.Add(marker);
        var row = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Center };
        foreach (var (n, f) in Strings) { var b = UI.B(n, () => Play(f)); chips.Add((b, f)); row.Children.Add(b); }
        Content = new VerticalStackLayout { Padding = 16, Spacing = 8, Children = { note, freq, bar, row, hint, go } };
    }

    void Show(double f)
    {
        double m = 69 + 12 * Math.Log2(f / 440); int n = (int)Math.Round(m); double ct = (m - n) * 100;
        note.Text = Engine.NS[((n % 12) + 12) % 12] + (n / 12 - 1);
        freq.Text = $"{f:F1} Hz · " + (Math.Abs(ct) < 5 ? "afinado" : ct > 0 ? "alto, afrouxe um pouco" : "baixo, aperte um pouco");
        marker.Color = Math.Abs(ct) < 5 ? UI.Acc : UI.Chord;
        AbsoluteLayout.SetLayoutBounds(marker, new Rect((Math.Clamp(ct, -50, 50) + 50) / 100, 0, 8, 22));
        double bd = 9; Button best = null;
        foreach (var (b, sf) in chips) { b.BackgroundColor = null; var x = Math.Abs(Math.Log2(f / sf)); if (x < bd) { bd = x; best = b; } }
        if (best != null && bd < .25) best.BackgroundColor = UI.Acc;
    }

    async void Toggle()
    {
        if (rec != null) { Stop(); return; }
        if (await Permissions.RequestAsync<Permissions.Microphone>() != PermissionStatus.Granted) { hint.Text = "Permita o microfone nas configurações do app."; return; }
        const int sr = 44100, N = 2048;
        int min = AudioRecord.GetMinBufferSize(sr, ChannelIn.Mono, Android.Media.Encoding.Pcm16bit);
        var r = new AudioRecord(AudioSource.Mic, sr, ChannelIn.Mono, Android.Media.Encoding.Pcm16bit, Math.Max(min, N * 4));
        r.StartRecording(); rec = r; cts = new(); var tk = cts.Token; go.Text = "Parar"; hint.Text = "Ouvindo… toque uma corda por vez.";
        _ = Task.Run(() =>
        {
            try
            {
                var sb = new short[N]; var fb = new float[N]; var hist = new List<double>();
                while (!tk.IsCancellationRequested)
                {
                    int got = 0;
                    while (got < N && !tk.IsCancellationRequested) { int k = r.Read(sb, got, N - got); if (k <= 0) break; got += k; }
                    if (got < N) continue;
                    for (int i = 0; i < N; i++) fb[i] = sb[i] / 32768f;
                    double f = Engine.Pitch(fb, sr); if (f < 50 || f > 1200) continue;
                    hist.Add(f); if (hist.Count > 3) hist.RemoveAt(0);
                    var med = hist.OrderBy(x => x).ElementAt(hist.Count / 2);
                    MainThread.BeginInvokeOnMainThread(() => Show(med));
                }
            }
            catch { }
        });
    }

    void Stop() { cts?.Cancel(); try { rec?.Stop(); rec?.Release(); } catch { } rec = null; go.Text = "Ligar microfone"; }
    protected override void OnDisappearing() { Stop(); base.OnDisappearing(); }

    static void Play(double f)
    {
        const int sr = 22050; int n = sr * 2; var d = new short[n];
        for (int i = 0; i < n; i++) d[i] = (short)(Math.Sin(2 * Math.PI * f * i / sr) * 12000 * Math.Exp(-1.8 * i / sr));
        var t = new AudioTrack(Android.Media.Stream.Music, sr, ChannelOut.Mono, Android.Media.Encoding.Pcm16bit, n * 2, AudioTrackMode.Static);
        t.Write(d, 0, n); t.Play();
        _ = Task.Delay(2500).ContinueWith(_ => t.Release());
    }
}
