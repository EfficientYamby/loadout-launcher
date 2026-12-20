using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

class Card
{
    static readonly Brush Accent = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x4B, 0x1F)));
    static readonly Brush Update = Freeze(new SolidColorBrush(Color.FromRgb(0xE8, 0x43, 0x1B)));
    static readonly Brush Empty = Freeze(new LinearGradientBrush(Color.FromRgb(0x2B, 0x2F, 0x42), Color.FromRgb(0x19, 0x1B, 0x26), 90));

    public readonly Game Game;
    public readonly StackPanel View = new StackPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 14) };
    readonly Border cover = new Border { CornerRadius = new CornerRadius(10), Background = Empty };
    readonly Border ring = new Border { CornerRadius = new CornerRadius(13), BorderThickness = new Thickness(3), Padding = new Thickness(2), BorderBrush = Brushes.Transparent };
    readonly ScaleTransform zoom = new ScaleTransform(1, 1);
    readonly Border star = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(8),
        Background = Freeze(new SolidColorBrush(Color.FromArgb(0xC0, 0x10, 0x11, 0x18))),
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
    public BitmapSource Art; // jaquette, pour la fiche
    public bool Asked;       // jeu non installé : image demandée
    public Card Main;        // carte d’origine, si celle-ci est sa copie dans « Reprendre »
    Card copy;
    BitmapSource icon;

    static Brush Freeze(Brush b) { b.Freeze(); return b; }

    public Card(Game g, Card main = null)
    {
        Game = g;
        Main = main ?? this;
        if (main != null)
        {
            main.copy = this;
            if (main.Art != null) SetCover(main.Art); else if (main.icon != null) SetIcon(main.icon);
        }
        star.Child = new TextBlock { Text = "\uE735", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 15,
            Foreground = Brushes.Gold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var stack = new Grid();
        stack.Children.Add(cover);
        stack.Children.Add(star);
        ring.Child = stack;
        ShowStar();
        if (g.NotInstalled)
        {
            cover.Opacity = 0.5;
            stack.Children.Add(new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(8), Background = star.Background,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, ToolTip = L.T("Non installé"),
                Child = new TextBlock { Text = "\uE896", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14,
                    Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        }
        else if (g.NewUpdate)
            stack.Children.Add(new Border { CornerRadius = new CornerRadius(11), Height = 22, Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(8), Background = Update,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, ToolTip = L.T("Nouvelle mise à jour disponible"),
                Child = new TextBlock { Text = L.T("Mise à jour"), FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center } });
        var logo = Logos.Of(g.Source);
        if (logo != null)
            stack.Children.Add(new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(8), Background = star.Background,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, ToolTip = g.Source,
                Child = new System.Windows.Shapes.Path { Data = logo, Fill = Brushes.White, Width = 17, Height = 17, Stretch = Stretch.Uniform } });
        ring.RenderTransform = zoom;
        ring.RenderTransformOrigin = new Point(0.5, 0.5);
        View.Children.Add(ring);
        View.Children.Add(new TextBlock { Text = g.Name, Margin = new Thickness(6, 6, 6, 0), FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = g.Name });
    }

    public double Width
    {
        set { View.Width = value; ring.Margin = new Thickness(4, 4, 4, 0); ring.Height = (value - 18) * 1.5 + 10; }
    }

    public void ShowStar() { star.Visibility = Game.Favorite ? Visibility.Visible : Visibility.Collapsed; }

    public void SetCover(BitmapSource b)
    {
        Art = b;
        if (copy != null) copy.SetCover(b);
        cover.Child = null;
        cover.Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill };
    }

    public void DropCover()
    {
        Art = null;
        Asked = false;
        cover.Background = Empty;
    }

    public void SetIcon(BitmapSource b)
    {
        icon = b;
        if (copy != null) copy.SetIcon(b);
        cover.Child = new Image { Source = b, Width = 96, Height = 96 };
    }

    public bool Selected
    {
        set
        {
            ring.BorderBrush = value ? Accent : Brushes.Transparent;
            var a = new DoubleAnimation(value ? 1.03 : 1, TimeSpan.FromMilliseconds(120));
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
    }
}

class Launcher
{
    const string All = "Tous les jeux", Favorites = "Favoris", Recent = "Reprendre";
    readonly Window win;
    readonly TextBox search;
    readonly TextBlock hint, refreshText;
    readonly Button refresh;
    readonly StackPanel cats, sections;
    readonly ScrollViewer scroll;

    List<Card> cards = new List<Card>(), shown = new List<Card>();
    List<Game> otherGames = new List<Game>(); // disponibles (Steam, Epic, Game Pass) mais pas installés
    List<Card> otherCards = new List<Card>();
    List<Card> recentCards = new List<Card>(); // copies : un jeu récent reste aussi dans sa catégorie
    readonly Grid sheet;
    Card selected, open; // open : jeu dont la fiche est affichée
    string category = All;
    Point lastMouse;
    bool busy;

    Launcher()
    {
        using (var s = typeof(Launcher).Assembly.GetManifestResourceStream("Fenetre.xaml"))
            win = (Window)XamlReader.Load(s);
        search = (TextBox)win.FindName("Search");
        hint = (TextBlock)win.FindName("Hint");
        refresh = (Button)win.FindName("Refresh");
        refreshText = (TextBlock)win.FindName("RefreshText");
        cats = (StackPanel)win.FindName("Cats");
        sections = (StackPanel)win.FindName("Sections");
        scroll = (ScrollViewer)win.FindName("Scroll");
        sheet = (Grid)win.FindName("Sheet");
        ShowTexts();
        Find<Button>("LangButton").Click += delegate { ShowLanguages(); };
        Find<Button>("HideOthers").Click += delegate
        {
            Try(() => Library.HideNotInstalled = !Library.HideNotInstalled);
            ShowHideButton();
            CloseSheet();
            ShowGames();
            scroll.ScrollToTop();
        };
        Find<Button>("Back").Click += delegate { CloseSheet(); };
        Find<Button>("Play").Click += delegate { Launch(open); };
        Find<Button>("Fav").Click += delegate { Try(() => ToggleFavorite(open)); };
        win.PreviewMouseDown += (s, e) => { if (e.ChangedButton == MouseButton.XButton1) CloseSheet(); };

        search.TextChanged += delegate
        {
            hint.Visibility = search.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            CloseSheet();
            ShowGames();
        };
        refresh.Click += delegate { Reload(true); };
        scroll.SizeChanged += delegate { Resize(); };
        scroll.ScrollChanged += delegate { LoadVisible(); };
        win.PreviewKeyDown += OnKey;
        win.Drop += (s, e) =>
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            Try(() => { foreach (var f in files) Library.Add(f); });
            Reload();
        };
        win.SourceInitialized += delegate
        {
            // Barre de titre sombre, assortie à la fenêtre.
            var h = new WindowInteropHelper(win).Handle;
            int dark = 1, color = 0x1B1413;
            DwmSetWindowAttribute(h, 20, ref dark, 4);
            DwmSetWindowAttribute(h, 35, ref color, 4);
        };
        win.Loaded += delegate { search.Focus(); if (L.Saved() == null) ShowLanguages(); else Reload(); ThreadPool.QueueUserWorkItem(delegate { CheckUpdate(); }); };
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);

    void Try(Action a)
    {
        try { a(); }
        catch (Exception e) { MessageBox.Show(win, e.Message, "Loadout", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    void CheckUpdate()
    {
        Update u;
        try { Update.CleanUp(); u = Update.Check(); }
        catch (Exception e) { Log.Write(e); return; }
        if (u == null) return;
        UI(() =>
        {
            var b = Find<Button>("UpdateButton");
            b.Content = L.T("Mettre à jour ({0})", u.Version);
            b.Visibility = Visibility.Visible;
            b.Click += delegate
            {
                b.IsEnabled = false;
                b.Content = L.T("Téléchargement…");
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { u.Install(); UI(() => { Update.Restart(); win.Close(); }); }
                    catch (Exception e)
                    {
                        Log.Write(e);
                        UI(() => { b.IsEnabled = true; b.Content = L.T("Réessayer la mise à jour"); MessageBox.Show(win, e.Message, "Loadout"); });
                    }
                });
            };
        });
    }

    void ShowTexts()
    {
        hint.Text = L.T("Rechercher un jeu");
        refresh.ToolTip = L.T("Chercher les nouveaux jeux (F5)");
        refreshText.Text = L.T("Actualiser");
        Find<Button>("Back").Content = "←  " + L.T("Retour");
        Find<TextBlock>("LangText").Text = L.Current.Name;
        Find<Button>("LangButton").ToolTip = L.T("Changer de langue");
        ShowHideButton();
    }

    // Au premier lancement, puis avec le bouton en bas à gauche.
    void ShowLanguages()
    {
        var list = Find<StackPanel>("Languages");
        list.Children.Clear();
        foreach (var l in L.All)
        {
            var language = l;
            var b = new Button { Height = 48, Margin = new Thickness(0, 0, 0, 10), FontSize = 16,
                Content = new TextBlock { Text = l.Name, HorizontalAlignment = HorizontalAlignment.Center } };
            if (l == L.Current) { b.Background = new SolidColorBrush(Color.FromRgb(0xE8, 0x43, 0x1B)); b.Foreground = Brushes.White; }
            b.Click += delegate
            {
                Try(() => L.Choose(language));
                Find<Grid>("Welcome").Visibility = Visibility.Collapsed;
                CloseSheet();
                ShowTexts();
                otherGames = new List<Game>(); // pour refaire aussi leurs cartes
                if (busy) ShowGames(); else Reload();
            };
            list.Children.Add(b);
        }
        Find<Grid>("Welcome").Visibility = Visibility.Visible;
    }

    void ShowHideButton()
    {
        bool hide = Library.HideNotInstalled;
        Find<TextBlock>("HideIcon").Text = hide ? "\uED1A" : "\uE7B3";
        Find<TextBlock>("HideIcon").Foreground = hide ? Brushes.Gray : Brushes.White;
        Find<Button>("HideOthers").ToolTip = L.T(hide ? "Afficher les jeux non installés" : "Masquer les jeux non installés");
    }

    T Find<T>(string name) { return (T)win.FindName(name); }

    void OpenSheet(Card c)
    {
        open = c;
        Find<TextBlock>("Title").Text = c.Game.Name;
        Find<TextBlock>("Genres").Text = L.T(CatOf(c));
        Find<TextBlock>("Text").Text = L.T("Chargement de la fiche…");
        Find<TextBlock>("Infos").Text = "";
        Find<Border>("Art").Background = c.Art == null ? Brushes.DimGray : (Brush)new ImageBrush(c.Art) { Stretch = Stretch.UniformToFill };
        Find<ImageBrush>("Hero").ImageSource = c.Art;
        Find<System.Windows.Controls.Primitives.UniformGrid>("Shots").Children.Clear();
        Find<ScrollViewer>("SheetScroll").ScrollToTop();
        Find<TextBlock>("Time").Text = TimeText(c.Game);
        var place = PlaceText(c.Game);
        Find<TextBlock>("Place").Text = place;
        Find<DockPanel>("PlaceRow").Visibility = place == "" ? Visibility.Collapsed : Visibility.Visible;
        Find<TextBlock>("PlayIcon").Text = c.Game.NotInstalled ? "\uE896" : "\uE768";
        Find<TextBlock>("PlayText").Text = L.T(c.Game.NotInstalled ? "Installer" : "Jouer");
        ShowFavorite();
        sheet.Visibility = Visibility.Visible;

        ThreadPool.QueueUserWorkItem(delegate
        {
            Sheet s = null;
            var problem = L.T("Pas de fiche trouvée pour ce jeu.");
            try { s = Sheet.Load(c.Game); }
            catch (WebException) { problem = L.T("Fiche indisponible : pas de connexion."); }
            catch (Exception e) { Log.Write(e); }
            UI(() => { if (open == c) FillSheet(s, problem); });
            if (s == null) return;
            for (int i = 0; i < s.Shots.Count && open == c; i++)
                try
                {
                    var b = Covers.Read(s.ShotFile(c.Game, i), i == 0 ? 1280 : 640);
                    int n = i;
                    UI(() => { if (open == c) AddShot(b, n); });
                }
                catch (Exception e) { Log.Write(e); } // une capture manquante n'empêche pas les autres
        });
    }

    // « Steam  ·  D:\SteamLibrary\...\Stardew Valley », puis les autres plateformes où le jeu est disponible.
    static string PlaceText(Game g)
    {
        var t = string.Join("  ·  ", new[] { g.Source, g.Folder }.Where(x => x != ""));
        return g.Also == "" ? t : t + "\n" + L.T("Aussi disponible sur : {0}", g.Also);
    }

    static string TimeText(Game g)
    {
        if (g.Minutes == 0 && g.LastPlayed == null)
            return L.T(g.SteamId != null ? "Jamais joué" : g.NotInstalled ? "Non installé" : "Temps de jeu compté à partir du prochain lancement d’ici");
        var t = g.Minutes < 1 ? L.T("Moins d’une minute de jeu") : g.Minutes < 60 ? L.T("{0} min de jeu", g.Minutes)
            : L.T("{0:N0} h {1:00} de jeu", g.Minutes / 60, g.Minutes % 60);
        return g.LastPlayed == null ? t : t + "  ·  " + L.T("dernière partie le {0:d MMMM yyyy}", g.LastPlayed.Value);
    }

    void FillSheet(Sheet s, string problem)
    {
        if (s == null) { Find<TextBlock>("Text").Text = problem; return; }
        if (s.Genres != "") Find<TextBlock>("Genres").Text = s.Genres;
        Find<TextBlock>("Text").Text = s.Description;
        var infos = new List<string>();
        if (s.Reviews > 0) infos.Add(s.Stars > 0 ? L.T("{0:0.0} sur 5 dans le Microsoft Store ({1:N0} avis)", s.Stars, s.Reviews)
            : L.T("{0} % d’avis positifs sur Steam ({1:N0} avis)", s.Score, s.Reviews));
        if (s.Modes != "") infos.Add(s.Modes);
        if (open.Game.Shared) infos.Add(L.T("Partage familial Steam"));
        if (open.Game.GamePass && !open.Game.NotInstalled) infos.Add(L.T("Inclus dans le PC Game Pass"));
        if (s.Studio != "" || s.Date != "") infos.Add(string.Join("  ·  ", new[] { s.Studio, s.Date }.Where(x => x != "")));
        Find<TextBlock>("Infos").Text = string.Join("\n", infos);
    }

    void AddShot(BitmapSource b, int i)
    {
        if (i == 0) { Find<ImageBrush>("Hero").ImageSource = b; return; }
        var grid = Find<System.Windows.Controls.Primitives.UniformGrid>("Shots");
        var shot = new Border { CornerRadius = new CornerRadius(10), Margin = new Thickness(6), Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill } };
        shot.SizeChanged += (x, e) => shot.Height = e.NewSize.Width * 9 / 16;
        shot.Height = 150;
        grid.Children.Add(shot);
    }

    void CloseSheet()
    {
        open = null;
        sheet.Visibility = Visibility.Collapsed;
    }

    void ShowFavorite()
    {
        Find<TextBlock>("FavIcon").Text = open.Game.Favorite ? "\uE735" : "\uE734";
        Find<TextBlock>("FavText").Text = L.T(open.Game.Favorite ? "Dans tes favoris" : "Ajouter aux favoris");
    }

    void ToggleFavorite(Card c)
    {
        Library.SetFavorite(c.Game, !c.Game.Favorite);
        c.ShowStar();
        ShowGames();
        if (open != null) ShowFavorite();
    }

    void UI(Action a) { win.Dispatcher.BeginInvoke(a); }

    // Recherche les jeux installés, affiche la liste, puis complète images et catégories en arrière-plan.
    void Reload(bool retry = false)
    {
        if (busy) return;
        busy = true;
        refresh.IsEnabled = false;
        refreshText.Text = L.T("Recherche…");
        var t = new Thread(() =>
        {
            try
            {
                var games = Library.Load();
                List<Card> made = null;
                win.Dispatcher.Invoke((Action)(() =>
                {
                    made = cards = games.Select(MakeCard).ToList();
                    ShowGames();
                }));
                ShowOthers(games, false);
                foreach (var c in made) LoadPicture(c);
                UI(() => refreshText.Text = L.T("Images…"));
                foreach (var c in made.Where(c => c.Game.Category == null || Covers.Local(c.Game) == null))
                {
                    bool missing = Covers.Local(c.Game) == null;
                    // Déjà cherché sans succès : inutile de redemander à chaque lancement (Actualiser réessaie).
                    if (!retry && missing && c.Game.Category != null && c.Game.SteamId == null) continue;
                    try { Covers.Fetch(c.Game); }
                    catch (WebException) { break; } // hors ligne
                    catch (Exception e) { Log.Write(e); continue; }
                    if (missing) LoadPicture(c);
                    UI(ShowGames);
                }
                UI(() => refreshText.Text = L.T("Bibliothèque…"));
                // Epic ne donne pas le genre de ses jeux : on le demande à Steam, une seule fois par jeu.
                foreach (var g in ShowOthers(games, true).Where(g => g.Category == null))
                    try { Covers.Fetch(g); }
                    catch (WebException) { break; } // hors ligne ou trop de demandes : la suite au prochain lancement
                    catch (Exception e) { Log.Write(e); }
                ShowOthers(games, false);
            }
            catch (Exception e) { Log.Write(e); UI(() => MessageBox.Show(win, e.Message, "Loadout")); }
            UI(() => { busy = false; refresh.IsEnabled = true; refreshText.Text = L.T("Actualiser"); });
        });
        t.IsBackground = true;
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    List<Game> ShowOthers(List<Game> installed, bool online)
    {
        var list = Library.NotInstalled(installed, online);
        UI(() =>
        {
            if (list.Select(g => g.Target + g.Category).SequenceEqual(otherGames.Select(g => g.Target + g.Category))) return;
            otherGames = list;
            otherCards = list.Select(MakeCard).ToList();
            ShowGames();
        });
        return list;
    }


    // Les jeux non installés sont nombreux : seules les images proches de l'écran restent en mémoire.
    void LoadVisible()
    {
        double h = scroll.ViewportHeight;
        foreach (var card in shown.Where(c => c.Game.NotInstalled))
        {
            var c = card;
            double y = c.View.TranslatePoint(new Point(0, 0), scroll).Y;
            if (y < -3 * h || y > 4 * h) { if (c.Art != null) c.DropCover(); continue; }
            if (c.Asked || y < -h || y > 2 * h) continue;
            c.Asked = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    var file = Covers.LocalOrDownload(c.Game);
                    if (file == null) return;
                    var b = Covers.Read(file, 300);
                    UI(() =>
                    {
                        if (c.Asked) c.SetCover(b);
                        if (open == c) Find<Border>("Art").Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill };
                    });
                }
                catch (Exception e) { Log.Write(e); } // le nom reste affiché sans image
            });
        }
    }

    void LoadPicture(Card c)
    {
        try
        {
            var file = Covers.Local(c.Game);
            if (file != null) { var b = Covers.Read(file); UI(() => c.SetCover(b)); }
            else if (c.Game.Icon != null) { var b = Covers.Icon(c.Game.Icon); UI(() => c.SetIcon(b)); }
        }
        catch (Exception e) { Log.Write(e); } // le nom reste affiché sans image
    }

    Card MakeCard(Game g) { return MakeCard(g, null); }

    Card MakeCard(Game g, Card main)
    {
        var c = new Card(g, main);
        c.View.MouseLeftButtonUp += delegate { Select(c); OpenSheet(c.Main); };
        c.View.MouseMove += (s, e) =>
        {
            // Ignore les « mouvements » dus au défilement sous une souris immobile.
            var p = e.GetPosition(win);
            if (p != lastMouse) { lastMouse = p; Select(c); }
        };
        c.View.MouseRightButtonUp += delegate { Select(c); Menu(c.Main).IsOpen = true; };
        return c;
    }

    ContextMenu Menu(Card c)
    {
        var m = new ContextMenu { PlacementTarget = c.View };
        m.Resources.MergedDictionaries.Add(win.Resources);
        Action<string, bool, Action> add = (text, check, act) =>
        {
            var i = new MenuItem { Header = text, IsChecked = check };
            i.Click += delegate { Try(act); };
            m.Items.Add(i);
        };
        Action line = () => m.Items.Add(new Separator { Background = Brushes.DimGray, Height = 1, Margin = new Thickness(6) });
        add(L.T(c.Game.NotInstalled ? "Installer" : "Jouer"), false, () => Launch(c));
        add(L.T("Favori"), c.Game.Favorite, () => ToggleFavorite(c));
        line();
        foreach (var cat in Covers.Categories)
        {
            var name = cat;
            add(L.T(name), CatOf(c) == name, () => { Library.SetCategory(c.Game, name); ShowGames(); });
        }
        line();
        add(L.T("Changer l’image…"), false, () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Images|*.jpg;*.jpeg;*.png;*.bmp" };
            if (d.ShowDialog(win) != true) return;
            Covers.Read(d.FileName);
            Covers.SetOwn(c.Game, d.FileName);
            LoadPicture(c);
        });
        add(L.T("Retirer de la liste"), false, () => { Library.Remove(c.Game); cards.Remove(c); otherCards.Remove(c); otherGames.Remove(c.Game); CloseSheet(); ShowGames(); });
        return m;
    }

    static string CatOf(Card c) { return c.Game.Category ?? "Autres"; }

    static int Rank(string cat)
    {
        if (cat == Favorites) return -1;
        int i = Array.IndexOf(Covers.Categories, cat);
        return i < 0 ? 99 : i;
    }

    void ShowGames()
    {
        var q = Library.Key(search.Text);
        // Les jeux installés passent devant dans chaque catégorie.
        var pool = Library.HideNotInstalled ? cards : cards.Concat(otherCards).ToList();
        var groups = pool.GroupBy(CatOf).OrderBy(g => Rank(g.Key)).ToList();
        if (category != All && category != Favorites && groups.All(g => g.Key != category)) category = All;

        cats.Children.Clear();
        AddCat(All, pool.Count);
        AddCat(Favorites, pool.Count(c => c.Game.Favorite));
        foreach (var g in groups) AddCat(g.Key, g.Count());

        foreach (var w in sections.Children.OfType<WrapPanel>()) w.Children.Clear();
        sections.Children.Clear();
        shown = new List<Card>();
        recentCards = category != All || q != "" ? new List<Card>() : cards.Where(c => c.Game.LastPlayed != null)
            .OrderByDescending(c => c.Game.LastPlayed).Take(5).Select(c => MakeCard(c.Game, c)).ToList();
        if (recentCards.Count > 0) AddSection(Recent, recentCards);
        // La recherche porte sur tous les jeux, quelle que soit la catégorie ouverte.
        var visible = pool.Where(c => q != "" ? c.Game.Key.Contains(q)
            : category == All || (category == Favorites ? c.Game.Favorite : category == CatOf(c)));
        // Les favoris passent en tête, sauf dans une catégorie précise.
        bool favFirst = q != "" || category == All || category == Favorites;
        foreach (var g in visible.GroupBy(c => favFirst && c.Game.Favorite ? Favorites : CatOf(c)).OrderBy(g => Rank(g.Key)))
            AddSection(g.Key, g.ToList());
        if (shown.Count == 0 && cards.Count > 0)
            sections.Children.Add(new TextBlock { Text = L.T(category == Favorites && q == "" ? "Aucun favori pour l’instant : ouvre la fiche d’un jeu pour l’ajouter." : "Aucun jeu trouvé"), Foreground = Brushes.Gray, FontSize = 16, Margin = new Thickness(8, 24, 0, 0) });
        Resize();
        if (!shown.Contains(selected)) Select(shown.FirstOrDefault());
    }

    void AddSection(string title, List<Card> list)
    {
        sections.Children.Add(new TextBlock { Text = L.T(title), FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 12, 0, 6) });
        var wrap = new WrapPanel();
        foreach (var c in list) wrap.Children.Add(c.View);
        sections.Children.Add(wrap);
        shown.AddRange(list);
    }

    void AddCat(string name, int count)
    {
        var r = new RadioButton { Content = L.T(name), Tag = count.ToString(), IsChecked = name == category, Style = (Style)win.Resources["Cat"] };
        r.Click += delegate { category = name; search.Text = ""; CloseSheet(); ShowGames(); scroll.ScrollToTop(); };
        cats.Children.Add(r);
    }

    void Resize()
    {
        double w = scroll.ActualWidth - 34; // barre de défilement et marge
        if (w <= 0) return;
        double each = Math.Floor(w / Math.Max(2, Math.Floor(w / 184)));
        foreach (var c in cards.Concat(otherCards).Concat(recentCards)) c.Width = each;
    }

    void Select(Card c)
    {
        if (c == selected) return;
        if (selected != null) selected.Selected = false;
        selected = c;
        if (c != null) c.Selected = true;
    }

    void Move(int dx, int dy)
    {
        if (selected == null) return;
        Card next;
        if (dx != 0) next = shown.ElementAtOrDefault(shown.IndexOf(selected) + dx);
        else
        {
            Func<Card, Point> pos = c => c.View.TranslatePoint(new Point(0, 0), sections);
            var from = pos(selected);
            next = shown.Where(c => (pos(c).Y - from.Y) * dy > 1)
                .OrderBy(c => Math.Abs(pos(c).Y - from.Y)).ThenBy(c => Math.Abs(pos(c).X - from.X)).FirstOrDefault();
        }
        if (next == null) return;
        Select(next);
        next.View.BringIntoView();
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (Find<Grid>("Welcome").Visibility == Visibility.Visible)
        {
            if (e.Key == Key.System) e.Handled = false; // Alt+F4
            else if (e.Key == Key.Escape && L.Saved() == null) win.Close();
            else if (e.Key == Key.Escape) Find<Grid>("Welcome").Visibility = Visibility.Collapsed;
            return;
        }
        if (open != null)
        {
            if (e.Key == Key.Enter) Launch(open);
            else if (e.Key == Key.Escape) CloseSheet();
            else e.Handled = false;
            return;
        }
        switch (e.Key)
        {
            case Key.Left: Move(-1, 0); break;
            case Key.Right: Move(1, 0); break;
            case Key.Up: Move(0, -1); break;
            case Key.Down: Move(0, 1); break;
            case Key.Enter: if (selected != null) OpenSheet(selected.Main); break;
            case Key.F5: Reload(true); break;
            case Key.Escape: if (search.Text != "") search.Text = ""; else win.Close(); break;
            default: e.Handled = false; break;
        }
    }

    void Launch(Card c)
    {
        Try(() =>
        {
            Library.Launch(c.Game);
            if (c.Game.NotInstalled) { Find<TextBlock>("PlayText").Text = L.T("Ouvert dans {0}", c.Game.SteamId != null ? "Steam" : c.Game.Epic ? "Epic Games" : "Xbox"); return; }
            if (c.Game.SteamId == null) Tracker.Start(c.Game);
            win.Close();
        });
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--suivi") Tracker.Run(args[1], args[2]);
        else Open();
    }

    static void Open()
    {
        ServicePointManager.DefaultConnectionLimit = 8;
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write((Exception)e.ExceptionObject);
        string renamed = null;
        try { renamed = Update.Rename(Update.ShortcutFolders); } catch (Exception e) { Log.Write(e); }
        if (renamed != null) { System.Diagnostics.Process.Start(renamed); return; }
        new Application().Run(new Launcher().win);
    }
}
