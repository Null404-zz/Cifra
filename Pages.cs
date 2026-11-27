using System.Text.RegularExpressions;
using Microsoft.Maui.Layouts;

namespace CifrasApp;

static class UI
{
    public static readonly Color Chord = Color.FromArgb("#e0463a"), Sec = Color.FromArgb("#c9a227"), Acc = Color.FromArgb("#1f7a64");
    public static Button B(string t, Action a) { var b = new Button { Text = t, Padding = new Thickness(10, 4), Margin = new Thickness(2), MinimumHeightRequest = 38 }; b.Clicked += (_, _) => a(); return b; }
    public static Label L(string t) => new() { Text = t, VerticalOptions = LayoutOptions.Center, Margin = new Thickness(4, 0), Opacity = .7 };
    public static FlexLayout Row(params View[] v) { var f = new FlexLayout { Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center }; foreach (var x in v) f.Children.Add(x); return f; }
}

public class MainPage : ContentPage
{
    readonly CollectionView list = new() { SelectionMode = SelectionMode.Single, EmptyView = "Sua biblioteca está vazia. Toque em “+ Nova cifra”." };
    readonly SearchBar sb = new() { Placeholder = "Buscar por música ou artista" };

    public MainPage()
    {
        Title = "Minhas cifras"; Store.Load();
        ToolbarItems.Add(new ToolbarItem { Text = "Backup", Order = ToolbarItemOrder.Secondary, Command = new Command(Backup) });
        list.ItemTemplate = new DataTemplate(() =>
        {
            var box = new BoxView { CornerRadius = 6 }; box.SetBinding(BoxView.ColorProperty, "Tint");
            var ini = new Label { HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center, TextColor = Colors.White, FontSize = 22, FontAttributes = FontAttributes.Bold };
            ini.SetBinding(Label.TextProperty, "Initial");
            var img = new Image { Aspect = Aspect.AspectFill }; img.SetBinding(Image.SourceProperty, "CoverSrc"); img.SetBinding(IsVisibleProperty, "HasCover");
            var cov = new Grid { WidthRequest = 56, HeightRequest = 56, Children = { box, ini, img } };
            var t = new Label { FontSize = 17, FontAttributes = FontAttributes.Bold }; t.SetBinding(Label.TextProperty, "Title");
            var sub = new Label { FontSize = 13, Opacity = .7 }; sub.SetBinding(Label.TextProperty, "Sub");
            var g = new Grid { ColumnDefinitions = { new ColumnDefinition(56), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 12, Padding = new Thickness(12, 8) };
            g.Add(cov, 0, 0); g.Add(new VerticalStackLayout { Children = { t, sub }, VerticalOptions = LayoutOptions.Center }, 1, 0);
            return g;
        });
        list.SelectionChanged += async (_, e) => { if (e.CurrentSelection.FirstOrDefault() is Song s) { list.SelectedItem = null; await Navigation.PushAsync(new SongPage(s)); } };
        sb.TextChanged += (_, _) => Refresh();
        var top = UI.Row(UI.B("Afinador", () => Navigation.PushAsync(new TunerPage())), UI.B("+ Nova cifra", () => Navigation.PushAsync(new EditPage(null))));
        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }, Padding = new Thickness(8) };
        grid.Add(top, 0, 0); grid.Add(sb, 0, 1); grid.Add(list, 0, 2);
        Content = grid;
    }
    protected override void OnAppearing() { base.OnAppearing(); Refresh(); }
    void Refresh() { var q = (sb.Text ?? "").ToLower(); list.ItemsSource = Store.All.Where(s => (s.Title + " " + s.Artist).ToLower().Contains(q)).OrderBy(s => s.Title).ToList(); }

    async void Backup()
    {
        var a = await DisplayActionSheet("Backup", "Cancelar", null, "Copiar backup", "Restaurar da área de transferência");
        if (a == "Copiar backup") { await Clipboard.Default.SetTextAsync(Store.Export()); await DisplayAlert("Backup", "Copiado. Guarde em um lugar seguro (as capas não vão no backup).", "OK"); }
        else if (a == "Restaurar da área de transferência")
        {
            try { var n = Store.Import(await Clipboard.Default.GetTextAsync()); Refresh(); await DisplayAlert("Backup", $"{n} cifra(s) restaurada(s).", "OK"); }
            catch { await DisplayAlert("Backup", "O texto copiado não é um backup válido.", "OK"); }
        }
    }
}

public class SongPage : ContentPage
{
    readonly Song s;
    readonly Label sheet = new()
{
    FontFamily = "monospace",
    LineBreakMode = LineBreakMode.WordWrap,
    HorizontalOptions = LayoutOptions.Fill,
    VerticalOptions = LayoutOptions.Start
};
    readonly Label info = new() { FontSize = 13, Margin = new Thickness(0, 6) };
    readonly ScrollView sv = new();
    readonly Picker keyPick = new() { WidthRequest = 140 };
    readonly Label capoLbl = new() { VerticalOptions = LayoutOptions.Center };
    readonly Image cov = new() { WidthRequest = 64, HeightRequest = 64, Aspect = Aspect.AspectFill, HorizontalOptions = LayoutOptions.Start };
    readonly Button noCapo, withCapo, capoM, capoP, tabBtn, autoBtn;
    readonly FlexLayout sug = new() { Wrap = FlexWrap.Wrap };
    readonly VerticalStackLayout panel = new() { Spacing = 2, Padding = new Thickness(8, 4) };
    IDispatcherTimer timer; bool auto, busy; double pos, last;

    public SongPage(Song song)
    {
        s = song;
        noCapo = UI.B("Sem capo", () => Set(() => { if (s.Capo > 0) s.CapoPrev = s.Capo; s.Capo = 0; }));
        withCapo = UI.B("Com capo", () => Set(() => { if (s.Capo == 0) { var g = Engine.CapoSug(s, s.St); s.Capo = s.CapoPrev > 0 ? s.CapoPrev : (g.Count > 0 ? g[0].capo : 2); } }));
        capoM = UI.B("−", () => Set(() => s.Capo = Math.Max(1, s.Capo - 1)));
        capoP = UI.B("+", () => Set(() => s.Capo = Math.Min(11, s.Capo + 1)));
        tabBtn = UI.B("", () => Set(() => s.HideTab = !s.HideTab));
        autoBtn = UI.B("Iniciar", ToggleAuto);
        keyPick.SelectedIndexChanged += (_, _) => { if (!busy && keyPick.SelectedIndex >= 0) Set(() => s.St = keyPick.SelectedIndex); };
        var sl = new Slider { Minimum = 1, Maximum = 10, WidthRequest = 160 }; sl.Value = s.Sp;
        sl.ValueChanged += (_, e) => { s.Sp = (int)Math.Round(e.NewValue); Store.Save(); };

        panel.Children.Add(cov);
        panel.Children.Add(UI.Row(UI.L("Tom"), UI.B("−", () => Set(() => s.St--)), keyPick, UI.B("+", () => Set(() => s.St++)), UI.B("Original", () => Set(() => s.St = 0))));
        panel.Children.Add(UI.Row(UI.L("Versão"), noCapo, withCapo, capoM, capoLbl, capoP));
        panel.Children.Add(sug);
        panel.Children.Add(UI.Row(UI.L("Rolagem"), autoBtn, sl));
        panel.Children.Add(UI.Row(UI.L("Letra"), UI.B("A−", () => Set(() => s.Fs = Math.Max(10, s.Fs - 1))), UI.B("A+", () => Set(() => s.Fs = Math.Min(30, s.Fs + 1))), tabBtn));

        sv.Content = new VerticalStackLayout { Padding = new Thickness(10, 0), Children = { info, new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = sheet } } };
        sv.Scrolled += (_, e) => { if (auto && Math.Abs(e.ScrollY - last) > 3) pos = e.ScrollY; };

        ToolbarItems.Add(new ToolbarItem { Text = "Controles", Command = new Command(() => panel.IsVisible = !panel.IsVisible) });
        ToolbarItems.Add(new ToolbarItem { Text = "Editar", Order = ToolbarItemOrder.Secondary, Command = new Command(() => Navigation.PushAsync(new EditPage(s))) });
        ToolbarItems.Add(new ToolbarItem { Text = "Spotify", Order = ToolbarItemOrder.Secondary, Command = new Command(() => Launcher.OpenAsync("https://open.spotify.com/search/" + Uri.EscapeDataString(s.Title + " " + s.Artist))) });
        ToolbarItems.Add(new ToolbarItem { Text = "Excluir", Order = ToolbarItemOrder.Secondary, Command = new Command(async () => { if (await DisplayAlert("Excluir", "Excluir esta cifra?", "Excluir", "Cancelar")) { Store.All.Remove(s); Store.Save(); await Navigation.PopAsync(); } }) });

        var grid = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
        grid.Add(new ScrollView { Content = panel, MaximumHeightRequest = 300 }, 0, 0); grid.Add(sv, 0, 1);
        Content = grid;
    }

    protected override void OnAppearing() { base.OnAppearing(); Refresh(); }
    protected override void OnDisappearing() { StopAuto(); base.OnDisappearing(); }
    void Set(Action a) { a(); Store.Save(); Refresh(); }

    void Refresh()
    {
        Title = s.Title;
        int shape = s.St - s.Capo; bool flat = Engine.UseFlat(s.Key, shape); bool tabs = Engine.HasTabs(s.Text);
        var fs = new FormattedString();
        foreach (var l in Engine.TransposeText(s.HideTab ? Engine.StripTabs(s.Text) : s.Text, shape, flat))
        {
            var sp = new Span { Text = l + "\n" };
            if (Engine.IsChordLine(l)) { sp.TextColor = UI.Chord; sp.FontAttributes = FontAttributes.Bold; }
            else if (Regex.IsMatch(l, @"^\s*\[.*\]\s*$")) { sp.TextColor = UI.Sec; sp.FontAttributes = FontAttributes.Bold; }
            fs.Spans.Add(sp);
        }
        sheet.FormattedText = fs; sheet.FontSize = s.Fs;
        info.Text = $"Soando em {Engine.KeyName(s.Key, s.St)}" + (s.Capo > 0 ? $" · capo na {s.Capo}ª casa, toque nas formas de {Engine.KeyName(s.Key, shape)}" : " · sem capo")
                    + (tabs && !s.HideTab && shape != 0 ? "\nA tablatura não acompanha o tom nem o capo. Oculte-a se for tocar em outra tonalidade." : "");
        busy = true;
        keyPick.ItemsSource = Enumerable.Range(0, 12).Select(i => Engine.KeyName(s.Key, i) + (i == 0 ? " (original)" : "")).ToList();
        keyPick.SelectedIndex = ((s.St % 12) + 12) % 12; busy = false;
        noCapo.BackgroundColor = s.Capo == 0 ? UI.Acc : null; withCapo.BackgroundColor = s.Capo > 0 ? UI.Acc : null;
        capoM.IsVisible = capoP.IsVisible = capoLbl.IsVisible = s.Capo > 0; capoLbl.Text = $"Capo {s.Capo}";
        tabBtn.IsVisible = tabs; tabBtn.Text = s.HideTab ? "Tablatura: oculta" : "Tablatura: visível";
        autoBtn.Text = auto ? "Pausar" : "Iniciar";
        cov.IsVisible = s.HasCover; cov.Source = s.CoverSrc;
        sug.Children.Clear();
        if (s.Capo == 0) foreach (var g in Engine.CapoSug(s, s.St)) { var c = g.capo; sug.Children.Add(UI.B($"Capo {c}: {string.Join(" ", g.shapes.Take(5))}", () => Set(() => s.Capo = c))); }
    }

    void ToggleAuto()
    {
        if (auto) { StopAuto(); return; }
        auto = true; pos = sv.ScrollY; last = pos;
        if (timer == null) { timer = Dispatcher.CreateTimer(); timer.Interval = TimeSpan.FromMilliseconds(33); timer.Tick += (_, _) => Tick(); }
        timer.Start(); autoBtn.Text = "Pausar"; panel.IsVisible = false;
    }
    void StopAuto() { auto = false; timer?.Stop(); autoBtn.Text = "Iniciar"; }
    void Tick()
    {
        pos += (s.Sp * 6 + 4) * 0.033;
        double max = Math.Max(0, sv.ContentSize.Height - sv.Height);
        if (pos >= max) { StopAuto(); return; }
        last = pos; _ = sv.ScrollToAsync(0, pos, false);
    }
}

public class EditPage : ContentPage
{
    readonly Song s; readonly bool isNew;
    readonly Entry url = new() { Placeholder = "Link do Cifra Club (opcional)", Keyboard = Keyboard.Url };
    readonly Entry title = new() { Placeholder = "Música" }, artist = new() { Placeholder = "Artista" };
    readonly Entry spot = new() { Placeholder = "Link da música no Spotify (opcional)", Keyboard = Keyboard.Url };
    readonly Editor text = new() { FontFamily = "monospace", FontSize = 12, HeightRequest = 320, AutoSize = EditorAutoSizeOption.Disabled, Placeholder = "Importe um PDF/HTML ou cole a cifra aqui" };
    readonly Switch noTab = new();
    readonly Label status = new() { FontSize = 12, Opacity = .7 };
    readonly Image cv = new() { WidthRequest = 96, HeightRequest = 96, Aspect = Aspect.AspectFill, HorizontalOptions = LayoutOptions.Start };
    string cover;

    static readonly FilePickerFileType Types = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        { DevicePlatform.Android, new[] { "application/pdf", "text/html" } },
        { DevicePlatform.iOS, new[] { "com.adobe.pdf", "public.html" } }
    });

    public EditPage(Song song)
    {
        isNew = song == null; s = song ?? new Song(); Title = isNew ? "Nova cifra" : "Editar cifra";
        url.Text = s.Url; title.Text = s.Title; artist.Text = s.Artist; text.Text = s.Text; SetCover(s.Cover);
        url.TextChanged += (_, e) =>
        {
            try { var p = new Uri(e.NewTextValue).AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries); if (p.Length >= 2) { Fill(title, p[1]); Fill(artist, p[0]); } } catch { }
        };
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 12, Spacing = 8,
                Children =
                {
                    url, UI.B("Buscar cifra no link", async () => await FromLink()), title, artist,
                    UI.Row(UI.B("Importar PDF ou HTML", async () => await ImportFile()), UI.L("Remover tablaturas"), noTab),
                    status, text,
                    UI.B("Colar da área de transferência", async () => text.Text = await Clipboard.Default.GetTextAsync()),
                    UI.L("Capa"), spot, cv,
                    UI.Row(UI.B("Buscar capa", async () => await FindCover()), UI.B("Escolher imagem", async () => await PickCover()), UI.B("Remover capa", () => SetCover(null))),
                    new Button { Text = "Salvar", BackgroundColor = UI.Acc, TextColor = Colors.White, Command = new Command(async () => await SaveAsync()) }
                }
            }
        };
    }

    static void Fill(Entry e, string slug) { if (string.IsNullOrWhiteSpace(e.Text)) e.Text = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(Uri.UnescapeDataString(slug).Replace('-', ' ')); }
    void SetCover(string p) { cover = p; cv.Source = string.IsNullOrEmpty(p) ? null : ImageSource.FromFile(p); cv.IsVisible = !string.IsNullOrEmpty(p); }
    void Apply(string t, string ti, string ar)
    {
        if (noTab.IsToggled) t = Engine.StripTabs(t);
        text.Text = t;
        if (string.IsNullOrWhiteSpace(title.Text)) title.Text = ti;
        if (string.IsNullOrWhiteSpace(artist.Text)) artist.Text = ar;
    }

    async Task FromLink()
    {
        if (string.IsNullOrWhiteSpace(url.Text)) return;
        status.Text = "Buscando…";
        try { var r = await HtmlImport.FromUrlAsync(url.Text); Apply(r.text, r.title, r.artist); status.Text = "Cifra importada. Confira antes de salvar."; }
        catch { status.Text = "O Cifra Club não deixou o app abrir esta página. Salve o PDF ou HTML e use “Importar”."; }
    }

    async Task ImportFile()
    {
        var f = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Escolha o PDF ou HTML", FileTypes = Types });
        if (f == null) return;
        status.Text = "Lendo arquivo…";
        try
        {
            using var st = await f.OpenReadAsync(); using var ms = new MemoryStream(); await st.CopyToAsync(ms); ms.Position = 0;
            if (f.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                var t = await Task.Run(() => PdfImport.Read(ms));
                var ls = t.Split('\n').Where(l => l.Trim() != "" && !Engine.IsChordLine(l)).ToList();
                Apply(t, ls.Count > 0 ? ls[0].Trim() : "", ls.Count > 1 && ls[1].Length < 50 ? ls[1].Trim() : "");
            }
            else { var r = HtmlImport.Read(new StreamReader(ms).ReadToEnd()); Apply(r.text, r.title, r.artist); }
            status.Text = "Arquivo importado. Confira título, artista e texto antes de salvar.";
        }
        catch { status.Text = "Não consegui ler este arquivo (talvez seja uma imagem). Cole o texto manualmente."; }
    }

    async Task FindCover()
    {
        status.Text = "Buscando capa…";
        try
        {
            var b = !string.IsNullOrWhiteSpace(spot.Text) && spot.Text.Contains("spotify") ? await CoverService.SpotifyAsync(spot.Text.Trim()) : await CoverService.ItunesAsync(title.Text + " " + artist.Text);
            if (b == null) { status.Text = "Capa não encontrada. Tente colar o link da música no Spotify."; return; }
            SetCover(CoverService.Save(b, s.Id)); status.Text = "Capa encontrada.";
        }
        catch { status.Text = "Não consegui buscar a capa. Verifique a internet ou escolha uma imagem."; }
    }
    async Task PickCover()
    {
        var f = await MediaPicker.Default.PickPhotoAsync(); if (f == null) return;
        using var st = await f.OpenReadAsync(); using var ms = new MemoryStream(); await st.CopyToAsync(ms);
        SetCover(CoverService.Save(ms.ToArray(), s.Id));
    }

    async Task SaveAsync()
    {
        var t = (text.Text ?? "").Replace("\r", "");
        if (string.IsNullOrWhiteSpace(t) || string.IsNullOrWhiteSpace(title.Text)) { await DisplayAlert("Faltou algo", "Preencha o nome da música e a cifra.", "OK"); return; }
        if (string.IsNullOrEmpty(cover)) { try { var b = await CoverService.ItunesAsync(title.Text + " " + artist.Text); if (b != null) SetCover(CoverService.Save(b, s.Id)); } catch { } }
        s.Title = title.Text.Trim(); s.Artist = (artist.Text ?? "").Trim(); s.Url = (url.Text ?? "").Trim(); s.Text = t; s.Cover = cover ?? "";
        var k = Engine.FirstChord(t); if (!isNew && k != s.Key) s.St = 0; s.Key = k;
        if (isNew) Store.All.Add(s);
        Store.Save(); await Navigation.PopAsync();
    }
}
