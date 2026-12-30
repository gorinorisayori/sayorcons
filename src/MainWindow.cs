using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Sayorcons
{
    public sealed class RopeVm
    {
        public string Name { get; set; }
        public string By { get; set; }
        public string Info { get; set; }
        public ImageSource Pic { get; set; }
        public Look Look;
        public string File;
    }

    public sealed class MainWindow : Window
    {
        readonly Library lib;
        readonly FrameworkElement ui;
        /// <summary>tests turn this on, they only touch copies.</summary>
        public bool IgnoreBox;

        Look look = new Look();
        Dictionary<string, IconTweak> mine = new Dictionary<string, IconTweak>(StringComparer.OrdinalIgnoreCase);   // own pics + cut choices, kept across styles
        readonly List<TileVm> tiles = new List<TileVm>();
        string tab = Library.Taskbar, backdrop = "dark";
        bool loading, busy, loaded;
        Logo bow;

        T F<T>(string name) where T : class { return (T)ui.FindName(name); }

        public MainWindow(Library library)
        {
            lib = library;
            Version ver = typeof(MainWindow).Assembly.GetName().Version; Title = "sayorcons " + ver.Major + "." + ver.Minor + (ver.Build > 0 ? "." + ver.Build : ""); Width = Math.Min(1320, SystemParameters.WorkArea.Width - 20); Height = Math.Min(880, SystemParameters.WorkArea.Height - 20); MinWidth = 1080; MinHeight = 690;
            WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = Ui.B("#FFC9E3"); AllowDrop = true;
            using (Stream s = Asset("Ui.xaml")) ui = (FrameworkElement)XamlReader.Load(s);
            Content = ui;
            Icon = Picture("app.ico");
            Dress();
            BuildLists();
            BuildEditor();
            WireButtons();
            Talk("hiii! pick a style on the left, tick the icons u want, then hit apply.", "open");
            SourceInitialized += delegate { PinkFrame(); };
            Loaded += delegate { StartLoading(); };
            Closing += delegate { Remember(); };
        }

        // ------------------------------------------------------------ looks

        static Stream Asset(string name) { return Assembly.GetExecutingAssembly().GetManifestResourceStream(name); }

        internal static BitmapSource Picture(string name)
        {
            using (Stream s = Asset(name))
            {
                BitmapDecoder d = BitmapDecoder.Create(s, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                BitmapFrame f = d.Frames.OrderByDescending(x => x.PixelWidth).First(); f.Freeze(); return f;
            }
        }

        double Dpi { get { PresentationSource p = PresentationSource.FromVisual(this); return p == null ? 1 : p.CompositionTarget.TransformToDevice.M11; } }

        void Dress()
        {
            UseFonts();
            BitmapSource back = Picture("back.jpg");
            F<Image>("BackPic").Source = back;
            Img soft = Imaging.FromBitmap(back).Resize(240, 135).Blur(5);
            F<Image>("FrostPic").Source = Imaging.ToBitmap(soft);
            F<Polaroid>("PhotoGolf").Source = Picture("golf.jpg"); F<Polaroid>("PhotoBox").Source = Picture("box.jpg");
            foreach (string n in new string[] { "PhotoGolf", "PhotoBox" })
            {
                Polaroid p = F<Polaroid>(n);
                p.MouseLeftButtonUp += delegate { F<Image>("ViewerPic").Source = p.Source; F<Grid>("Viewer").Visibility = Visibility.Visible; };
            }
            F<Grid>("Viewer").MouseLeftButtonUp += delegate { F<Grid>("Viewer").Visibility = Visibility.Collapsed; };

            // dots drift like the ddlc menu, and stop when you're in another window
            TranslateTransform drift = new TranslateTransform();
            F<FrameworkElement>("DotLayer").RenderTransform = drift; F<FrameworkElement>("FrostLayer").RenderTransform = drift;
            DoubleAnimation da = new DoubleAnimation(0, -72, TimeSpan.FromSeconds(9)); da.RepeatBehavior = RepeatBehavior.Forever; Timeline.SetDesiredFrameRate(da, 30);
            Action go = delegate { if (Ui.Motion) { drift.BeginAnimation(TranslateTransform.XProperty, da); drift.BeginAnimation(TranslateTransform.YProperty, da); } };
            Activated += delegate { go(); };
            Activated += delegate { LookAgain(); }; DispatcherTimer again = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; again.Tick += delegate { if (tab == Library.Taskbar && WindowState != WindowState.Minimized) LookAgain(); }; again.Start(); Closed += delegate { again.Stop(); };
            Deactivated += delegate { drift.BeginAnimation(TranslateTransform.XProperty, null); drift.BeginAnimation(TranslateTransform.YProperty, null); };

            // the frost only shows behind panels
            ui.LayoutUpdated += delegate { Frost(); };
            SizeChanged += delegate { Fit(); };
        }

        string frostKey;
        void Frost()
        {
            GeometryGroup g = new GeometryGroup(); StringBuilder k = new StringBuilder();
            foreach (string n in new string[] { "PanelLeft", "PanelMid", "PanelRight", "PanelTalk" })
            {
                FrameworkElement p = F<FrameworkElement>(n); if (p.ActualWidth < 1) return;
                Rect r = p.TransformToAncestor(ui).TransformBounds(new Rect(0, 0, p.ActualWidth, p.ActualHeight));
                g.Children.Add(new RectangleGeometry(r, 16, 16)); k.Append(r.ToString(CultureInfo.InvariantCulture)).Append('|');
            }
            if (k.ToString() == frostKey) return;
            frostKey = k.ToString(); F<Grid>("FrostBox").Clip = g;
        }

        void Fit()
        {
            bool wide = ActualWidth > 1190;
            F<ColumnDefinition>("PhotoCol").Width = new GridLength(wide ? 236 : 150);
            F<Polaroid>("PhotoBox").Visibility = wide ? Visibility.Visible : Visibility.Hidden;
            F<TextBlock>("ShowOn").Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("SearchHint").Text = wide ? "find an icon" : "find";
            F<Button>("BtnAll").Content = wide ? "tick all" : "all"; F<Button>("BtnNone").Content = wide ? "untick all" : "none"; F<Button>("BtnAdd").Content = wide ? "add an app" : "add";
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                Canvas c = F<Canvas>("Photos"); FrameworkElement b = F<FrameworkElement>("TalkButtons");
                c.Margin = new Thickness(0, 0, b.ActualWidth + 18 + 3 + 8 - (wide ? 0 : 78), 8);
            }));
        }

        void PinkFrame()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            int cap = 0xE8D3FF, text = 0x452A5C, edge = 0xE1BDFF;   // bgr
            DwmSetWindowAttribute(h, 35, ref cap, 4); DwmSetWindowAttribute(h, 36, ref text, 4); DwmSetWindowAttribute(h, 34, ref edge, 4);
        }
        [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);

        // ------------------------------------------------------------ talking

        DispatcherTimer typing;
        void Talk(string text, string mood)
        {
            TextBlock t = F<TextBlock>("Talk"); Chibi c = F<Chibi>("Chibi");
            c.Mood(mood);
            if (typing != null) typing.Stop();
            System.Windows.Automation.AutomationProperties.SetName(t, text);
            if (!Ui.Motion || !IsLoaded) { t.Text = text; return; }
            int i = 0; t.Text = "";
            typing = new DispatcherTimer(DispatcherPriority.Render); typing.Interval = TimeSpan.FromMilliseconds(16);
            typing.Tick += delegate { i = Math.Min(text.Length, i + 2); t.Text = text.Substring(0, i); if (i == text.Length) typing.Stop(); };
            typing.Start();
        }

        /// <summary>grumpy sayori + what broke.</summary>
        public void Oops(string why) { Talk(One("uh oh, something went wrong! ", "hey! something went wrong... ", "hmph, something went wrong. ") + why, "worry"); }

        Action askYes, askNo;
        void Ask(string text, string yes, string no, Action onYes, Action onNo)
        {
            F<TextBlock>("AskText").Text = text; F<Button>("AskYes").Content = yes; F<Button>("AskNo").Content = no;
            askYes = onYes; askNo = onNo; F<Grid>("Ask").Visibility = Visibility.Visible; F<Button>("AskNo").Focus();
        }
        void Answer(bool yes) { F<Grid>("Ask").Visibility = Visibility.Collapsed; Action a = yes ? askYes : askNo; askYes = askNo = null; if (a != null) a(); }

        void Progress(double part)
        {
            Border box = F<Border>("BarBox"); box.Visibility = part < 0 ? Visibility.Collapsed : Visibility.Visible;
            F<Border>("Bar").Width = Math.Max(0, part) * box.ActualWidth;
        }

        // ------------------------------------------------------------ left menu, tabs

        RadioButton Pill(Panel host, string group, string text, bool on, Action click)
        {
            RadioButton r = new RadioButton(); r.Content = text; r.GroupName = group; r.IsChecked = on;
            r.Checked += delegate { if (!loading) click(); };
            host.Children.Add(r); return r;
        }

        readonly Dictionary<string, RadioButton> tabs = new Dictionary<string, RadioButton>();

        void BuildLists()
        {
            Bow b = new Bow(); b.Measure(new Size(60, 44)); b.Arrange(new Rect(0, 0, 60, 44));
            RenderTargetBitmap rt = new RenderTargetBitmap(256, 188, 96 * 256 / 60.0, 96 * 256 / 60.0, PixelFormats.Pbgra32); rt.Render(b);
            bow = Logo.From(Imaging.FromBitmap(rt), "keep", 0, false);
            OwnIcon();

            ListBox pl = F<ListBox>("PresetList");
            pl.ItemsSource = Look.Presets().Select(p => new RopeVm { Name = p.Name, Look = p, Pic = Thumb(p) }).ToList();
            pl.SelectedIndex = 0;
            pl.SelectionChanged += delegate { RopeVm v = pl.SelectedItem as RopeVm; if (v != null && !loading) Wear(v); };
            ListBox rl = F<ListBox>("RopeList");
            rl.SelectionChanged += delegate { RopeVm v = rl.SelectedItem as RopeVm; if (v != null && !loading) Wear(v); };
            rl.AddHandler(Button.ClickEvent, new RoutedEventHandler(delegate(object o, RoutedEventArgs e)
            {
                Button x = e.OriginalSource as Button; RopeVm v = x == null ? null : x.Tag as RopeVm; if (v == null) return;
                Ask("remove \"" + v.Name + "\" from ur ropes? this deletes its file from the collection.", "remove", "nah", delegate { try { File.Delete(v.File); } catch (Exception ex) { Oops("couldn't remove it: " + ex.Message); } LoadRopes(null); }, null);
            }));

            Panel lt = F<Panel>("ListTabs");
            Pill(lt, "list", "built in", true, delegate { ShowRopes(false); });
            ropeTab = Pill(lt, "list", "my ropes", false, delegate { ShowRopes(true); });

            Panel tp = F<Panel>("Tabs");
            foreach (string t in new string[] { Library.Taskbar, Library.Desktop, Library.Start, Library.Added, "flagged" })
            {
                string tt = t; tabs[t] = Pill(tp, "tabs", t, t == tab, delegate { tab = tt; Filter(); if (tt == Library.Taskbar) FindMissing(); });
                if (t == Library.Added || t == "flagged") tabs[t].Visibility = Visibility.Collapsed;
            }
            Panel bp = F<Panel>("Backdrops");
            foreach (string t in new string[] { "dark", "light", "wallpaper", "golf" }) { string tt = t; Pill(bp, "back", t, t == backdrop, delegate { backdrop = tt; Backdrop(); }); }
            Backdrop();
            F<ListBox>("TileList").SelectionChanged += delegate { ShowPick(); };
            F<ListBox>("TileList").PreviewKeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Space && Pick != null) { Pick.Ticked = !Pick.Ticked; Counts(); Repaint(false); e.Handled = true; } };
            F<ListBox>("TileList").MouseDoubleClick += delegate(object o, MouseButtonEventArgs e) { if (Pick != null && !(e.OriginalSource is Border)) { Pick.Ticked = !Pick.Ticked; Counts(); Repaint(false); } };
            LoadRopes(null);
        }

        RadioButton ropeTab;
        void ShowRopes(bool on)
        {
            F<ListBox>("PresetList").Visibility = on ? Visibility.Collapsed : Visibility.Visible; F<ListBox>("RopeList").Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            F<TextBlock>("NoRopes").Visibility = on && F<ListBox>("RopeList").Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        ImageSource Thumb(Look l) { return Imaging.ToBitmap(Renderer.Render(bow, l, l.BackImage == null ? null : Imaging.Decode(l.BackImage, 256), 80, false)); }

        void Wear(RopeVm v)
        {
            SetLook(v.Look, true);
            string by = v.Look.Author.Length > 0 ? " by " + v.Look.Author : "";
            Talk("ooh, " + v.Name + by + "! " + (v.Look.About.Length > 0 ? v.Look.About : "mess with it on the right if u want."), "happy");
            F<Chibi>("Chibi").Hop(1);
        }

        void Backdrop()
        {
            Brush b = Ui.B(backdrop == "light" ? "#E8EDF4" : "#1A1A1A"); bool pic = false;
            if (backdrop == "wallpaper" || backdrop == "golf")
            {
                BitmapSource s = backdrop == "golf" ? Picture("golf.jpg") : Wallpaper();
                if (s != null) { b = new ImageBrush(s) { Stretch = Stretch.UniformToFill }; pic = true; }
                else Talk("couldn't open ur wallpaper, so here's plain dark.", "worry");
            }
            F<Border>("Stage").Background = b;
            F<ListBox>("TileList").Background = pic ? Ui.B("#52000000") : Brushes.Transparent;
            F<Border>("BeforeBox").Background = b; F<Border>("AfterBox").Background = b;
            ui.Resources["TileText"] = Ui.B(backdrop == "light" ? "#3A2331" : "#FFFFFF");
        }

        static BitmapSource Wallpaper()
        {
            try
            {
                StringBuilder s = new StringBuilder(520); SystemParametersInfo(0x73, s.Capacity, s, 0);
                if (!File.Exists(s.ToString())) return null;
                return Imaging.ToBitmap(Imaging.Decode(File.ReadAllBytes(s.ToString()), 1400));
            }
            catch (Exception) { return null; }
        }
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int a, int n, StringBuilder s, int f);

        // ------------------------------------------------------------ shortcuts on screen

        string LastFile { get { return Path.Combine(lib.Root, "last.rope"); } }
        string MineFile { get { return Path.Combine(lib.Root, "mine.rope"); } }

        void StartLoading()
        {
            try { if (File.Exists(MineFile)) mine = Look.FromRope(File.ReadAllText(MineFile)).Icons; } catch (Exception) { }
            Look start = null;
            try { if (File.Exists(LastFile)) start = Look.FromRope(File.ReadAllText(LastFile)); } catch (Exception) { }
            SetLook(start ?? new Look(), false);
            settled = Shot(); undo.Clear(); F<Button>("BtnUndo").IsEnabled = false;
            Fit();
            if (Library.Boxed && !IgnoreBox) Talk("psst, another app opened me, and then windows hides my changes. close me and open sayorcons.exe from file explorer.", "worry");
            Scan(null);
        }

        bool looking;
        /// <summary>picks up anything that got pinned, added or removed while the window was open.</summary>
        void LookAgain()
        {
            if (busy || looking || adding || !loaded || F<Grid>("Apps").IsVisible) return; looking = true; HashSet<string> had = new HashSet<string>(tiles.SelectMany(t => new Shortcut[] { t.S }.Concat(t.S.Twins)).Select(s => s.Path), StringComparer.OrdinalIgnoreCase);
            OnSta(delegate
            {
                bool changed = false; try { changed = !had.SetEquals(lib.Scan().SelectMany(s => new Shortcut[] { s }.Concat(s.Twins)).Select(s => s.Path)); } catch (Exception) { }
                Dispatcher.BeginInvoke(new Action(delegate { looking = false; if (busy || adding) return; if (changed) Scan(null); }));
            });
        }

        bool kept;
        void Scan(Action then)
        {
            string keep = Pick == null ? null : Pick.S.Key;
            List<Shortcut> found = lib.Scan(); if (!kept) { kept = true; StoreApps.KeepUp(lib, found); }
            HashSet<string> on = new HashSet<string>(lib.Data.Ticked ?? new List<string>()), off = new HashSet<string>(lib.Data.Unticked ?? new List<string>());
            Dictionary<string, TileVm> old = tiles.ToDictionary(t => t.S.Key);
            tiles.Clear();
            ConcurrentQueue<TileVm> todo = new ConcurrentQueue<TileVm>();
            foreach (Shortcut s in found)
            {
                TileVm t;
                if (!old.TryGetValue(s.Key, out t))
                {
                    t = new TileVm(); t.S = s; t.Ticked = on.Contains(s.Key) || (!off.Contains(s.Key) && s.Group != Library.Start);
                    t.PropertyChanged += delegate(object o, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == "Ticked" && !bulk) { Counts(); Repaint(false); } };
                    todo.Enqueue(t);
                }
                tiles.Add(t);
            }
            if (tab == Library.Taskbar && !tiles.Any(t => t.S.Group == Library.Taskbar)) { tab = Library.Desktop; loading = true; tabs[tab].IsChecked = true; loading = false; }
            FindMissing();
            Filter(); Counts();
            int workers = Math.Min(4, Environment.ProcessorCount), left = workers;
            for (int i = 0; i < workers; i++)
            {
                Thread th = new Thread(delegate()
                {
                    TileVm t;
                    while (todo.TryDequeue(out t))
                    {
                        TileVm tt = t; BitmapSource orig = null, cur = null;
                        try
                        {
                            lib.LoadSource(tt.S);
                            if (tt.S.Source != null) { orig = Imaging.ToBitmap(Fit(tt.S.Source, 128)); cur = orig; }
                            Backup b;
                            if (tt.S.Themed && lib.Data.Backups.TryGetValue(tt.S.Key, out b)) { Img m = IconReader.Extract(b.OurIcon, 0); if (m != null) cur = Imaging.ToBitmap(m.Resize(128, 128)); }
                        }
                        catch (Exception) { }
                        Dispatcher.BeginInvoke(new Action(delegate { tt.Original = orig; tt.Current = cur; tt.ThemedChanged(); if (tt.S.Source == null) tt.Note = NoteText("nopic"); }));
                    }
                    if (Interlocked.Decrement(ref left) == 0) Dispatcher.BeginInvoke(new Action(delegate { loaded = true; Repaint(true); ShowPick(); MoveOpen(); if (then != null) then(); }));
                });
                th.IsBackground = true; th.SetApartmentState(ApartmentState.STA); th.Start();
            }
            if (keep != null) { TileVm again = tiles.FirstOrDefault(t => t.S.Key == keep); if (again != null) F<ListBox>("TileList").SelectedItem = again; }
        }

        /// <summary>centred in a square, never stretched.</summary>
        static Img Fit(Img m, int n)
        {
            if (m.W == m.H) return m.Resize(n, n);
            float k = (float)n / Math.Max(m.W, m.H); Img s = m.Resize((int)(m.W * k), (int)(m.H * k)), r = new Img(n, n);
            int ox = (n - s.W) / 2, oy = (n - s.H) / 2;
            for (int y = 0; y < s.H; y++) Array.Copy(s.D, y * s.W * 4, r.D, ((y + oy) * n + ox) * 4, s.W * 4);
            return r;
        }

        TileVm Pick { get { return F<ListBox>("TileList").SelectedItem as TileVm; } }

        List<TileVm> shown = new List<TileVm>();
        void Filter()
        {
            string q = F<TextBox>("Search").Text.Trim();
            shown = tiles.Where(t => (q.Length > 0 || (tab == "flagged" ? t.Note.Length > 0 : t.S.Group == tab)) && (q.Length == 0 || t.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)).ToList();
            ListBox l = F<ListBox>("TileList"); TileVm keep = Pick;
            l.ItemsSource = shown; if (keep != null && shown.Contains(keep)) l.SelectedItem = keep; else if (shown.Count > 0) l.SelectedIndex = 0;
            TextBlock e = F<TextBlock>("Empty"); e.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            e.Text = q.Length > 0 ? "nothing called \"" + q + "\" here" : "nothing in here";
            ShowMissing();
            Repaint(false);
        }

        bool bulk;
        void Counts()
        {
            int n = tiles.Count(t => t.Ticked), flags = tiles.Count(t => t.Note.Length > 0);
            F<Button>("BtnApply").Content = n == 0 ? "tick some icons" : n == 1 ? "apply to 1 icon" : "apply to " + n + " icons";
            F<Button>("BtnApply").IsEnabled = n > 0 && !busy; F<Button>("BtnRestore").IsEnabled = !busy && tiles.Any(t => t.S.Themed);
            foreach (string g in new string[] { Library.Taskbar, Library.Desktop, Library.Start, Library.Added }) tabs[g].Content = g + " " + tiles.Count(t => t.S.Group == g);
            tabs[Library.Added].Visibility = tiles.Any(t => t.S.Group == Library.Added) ? Visibility.Visible : Visibility.Collapsed;
            tabs["flagged"].Content = "flagged " + flags; tabs["flagged"].Visibility = flags > 0 || tab == "flagged" ? Visibility.Visible : Visibility.Collapsed;
        }

        static string NoteText(string code)
        {
            if (code == "unsure") return "couldn't split the logo from this picture cleanly, so it keeps the whole pic. hit \"fix the cut\" to paint it urself, or give it ur own pic.";
            if (code == "tiny") return "this app only comes with a tiny icon, so it'll look kinda blurry. giving it ur own pic fixes that.";
            if (code == "nopic") return "couldn't read this one's icon, so it can't be changed. giving it ur own pic works tho.";
            return "";
        }

        // ------------------------------------------------------------ painting previews

        int version; bool running;
        DispatcherTimer soon;

        void Repaint(bool changed)
        {
            if (changed) { version++; foreach (TileVm t in tiles) t.ShowReal = false; }
            if (soon == null) { soon = new DispatcherTimer(DispatcherPriority.Background); soon.Interval = TimeSpan.FromMilliseconds(20); soon.Tick += delegate { soon.Stop(); Kick(); }; }
            soon.Start();
        }

        IconTweak TweakOf(Look l, string name) { IconTweak t; return mine.TryGetValue(name, out t) ? t : l.TweakFor(name); }

        /// <summary>cut-out logo for a tile, remembered until something that matters changes. safe off the ui thread.</summary>
        static Logo LogoFor(TileVm t, Look l, IconTweak w)
        {
            string cut = w == null ? "auto" : w.Cut; byte[] img = w == null ? null : w.Image; bool pics = l.CutPictures || l.Shape == "none";
            if (img == null && t.S.Source == null) return null;
            string key = cut + "|" + l.CutOut + "|" + pics + "|" + Id(img) + "|" + Id(w == null ? null : w.Mask);
            lock (t)
            {
                if (t.LogoKey != key) { t.Logo = Logo.From(img == null ? t.S.Source : Imaging.Decode(img, 512), cut, l.CutOut, pics, w == null || w.Mask == null ? null : Imaging.Decode(w.Mask, 512)); t.LogoKey = key; }
                return t.Logo;
            }
        }

        static string Id(byte[] b) { return b == null ? "" : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(b).ToString(); }

        readonly System.Runtime.CompilerServices.ConditionalWeakTable<byte[], Img> backs = new System.Runtime.CompilerServices.ConditionalWeakTable<byte[], Img>();
        /// <summary>sayorcons wears the style it put on everything else, so it matches on the taskbar.</summary>
        void OwnIcon()
        {
            ImageSource plain = Picture("app.ico");
            try
            {
                if (File.Exists(AppliedFile)) { Look l = Look.FromRope(File.ReadAllText(AppliedFile)); Icon = BitmapFrame.Create(new MemoryStream(Renderer.RenderIco(bow, l, Back(l))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); return; }
            }
            catch (Exception) { }
            Icon = plain;
        }
        string AppliedFile { get { return Path.Combine(lib.Root, "applied.rope"); } }
        string applying;

        Img Back(Look l)
        {
            if (l.BackImage == null) return null;
            try { return backs.GetValue(l.BackImage, delegate(byte[] b) { return Imaging.Decode(b, 512); }); } catch (Exception) { return null; }
        }

        /// <summary>the style an icon really uses: its own if it has one, else everyone's.</summary>
        static Look Worn(Look all, IconTweak w) { return w != null && w.Own != null ? w.Own : all; }

        void Kick()
        {
            if (running) return;
            int v = version; Look snap = look.Clone(); TileVm pick = Pick;
            Dictionary<TileVm, IconTweak> todo = new Dictionary<TileVm, IconTweak>();
            foreach (TileVm t in shown) if ((t.Ticked || t == pick) && t.PaintedFor != v) { IconTweak w = TweakOf(snap, t.Name); todo[t] = w == null ? null : w.Clone(); }
            if (todo.Count == 0) { ShowAfter(); return; }
            running = true; int n = (int)Math.Ceiling(64 * Dpi);
            Task.Factory.StartNew(delegate
            {
                Parallel.ForEach(todo, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, kv =>
                {
                    TileVm t = kv.Key; BitmapSource b = null; string note = "nopic";
                    try { Look on = Worn(snap, kv.Value); Logo lg = LogoFor(t, on, kv.Value); if (lg != null) { b = Imaging.ToBitmap(Renderer.Render(lg, on, Back(on), n, false)); note = lg.Note; } } catch (Exception) { }
                    Dispatcher.BeginInvoke(new Action(delegate { if (b != null || t.S.Source == null) { t.Preview = b; t.PaintedFor = v; } if (loaded) t.Note = NoteText(note); }));
                });
            }).ContinueWith(delegate { Dispatcher.BeginInvoke(new Action(delegate { running = false; Counts(); ShowAfter(); if (version != v) Kick(); else if (shown.Any(t => t.Ticked && t.PaintedFor != v && t.S.Source != null)) Kick(); })); });
        }

        // ------------------------------------------------------------ the picked icon

        Button ownPic, dropPic, fixCut; CheckBox ownStyle;

        /// <summary>the style the knobs are changing right now.</summary>
        Look Ed { get { TileVm t = Pick; IconTweak w; return t != null && mine.TryGetValue(t.Name, out w) && w.Own != null ? w.Own : look; } }
        bool Solo { get { return !ReferenceEquals(Ed, look); } }

        void ShowPick()
        {
            TileVm t = Pick; F<TextBlock>("PickName").Text = t == null ? "" : t.Name;
            F<Image>("PicBefore").Source = t == null ? null : t.Original;
            IconTweak w = t == null ? null : TweakOf(look, t.Name);
            if (w != null && w.Own != null && !mine.ContainsKey(t.Name)) { w = w.Clone(); mine[t.Name] = w; }   // came with a .rope: edit a copy
            ownPic.IsEnabled = ownStyle.IsEnabled = t != null; fixCut.IsEnabled = t != null && (t.S.Source != null || (w != null && w.Image != null));
            dropPic.Visibility = w != null && w.Image != null ? Visibility.Visible : Visibility.Collapsed;
            ownStyle.IsChecked = w != null && w.Own != null;
            F<TextBlock>("EditWhat").Text = Solo ? "layers, only for " + t.Name : "layers, for every icon";
            Refresh(); Repaint(false); ShowAfter();
        }

        void FixCut()
        {
            TileVm t = Pick; if (t == null) return;
            IconTweak w = TweakOf(look, t.Name) ?? new IconTweak(); Look on = Ed; bool pics = on.CutPictures || on.Shape == "none";
            Img src; try { src = w.Image != null ? Imaging.Decode(w.Image, 512) : t.S.Source; } catch (Exception e) { Oops(e.Message); return; }
            F<CutEditor>("Brush").Open(t.Name, src, w.Cut, on.CutOut, pics, w.Mask,
                delegate(Img m, string cut) { return Renderer.Render(Logo.From(src, cut, on.CutOut, pics, m), on, Back(on), (int)Math.Ceiling(80 * Dpi), false); },
                delegate(string cut, byte[] mask) { Mark(); Tweak(t, delegate(IconTweak k) { k.Cut = cut; k.Mask = mask; }); Talk(mask != null ? "perfect, " + t.Name + " keeps exactly what u painted." : "okie, " + t.Name + " is set.", "happy"); });
        }

        void ShowAfter()
        {
            TileVm t = Pick; if (t == null) { F<Image>("PicAfter").Source = null; return; }
            try { Logo l = LogoFor(t, Ed, TweakOf(look, t.Name)); F<Image>("PicAfter").Source = l == null ? null : Imaging.ToBitmap(Renderer.Render(l, Ed, Back(Ed), (int)Math.Ceiling(62 * Dpi), false)); LayerPics(l); } catch (Exception) { }
            F<Border>("NoteBox").Visibility = t.Note.Length > 0 ? Visibility.Visible : Visibility.Collapsed; F<TextBlock>("Note").Text = t.Note;
        }

        void Tweak(TileVm t, Action<IconTweak> change)
        {
            if (t == null) return;
            IconTweak w = TweakOf(look, t.Name); w = w == null ? new IconTweak() : w.Clone(); change(w);
            mine[t.Name] = w;
            foreach (TileVm same in tiles.Where(x => string.Equals(x.Name, t.Name, StringComparison.OrdinalIgnoreCase))) { same.PaintedFor = -1; same.ShowReal = false; }
            ShowPick();
        }

        void OwnPicture(TileVm t, string file)
        {
            try { byte[] b = Imaging.LoadPicture(file); Mark(); Tweak(t, delegate(IconTweak w) { w.Image = b; w.Mask = null; }); Talk("cute! " + t.Name + " uses ur pic now.", "happy"); }
            catch (Exception e) { Oops(e.Message); }
        }

        void BackPicture(string file)
        {
            try { byte[] b = Imaging.LoadPicture(file); Ed.BackImage = b; Changed(); Refresh(); Talk("ur pic's behind every icon now.", "happy"); }
            catch (Exception e) { Oops(e.Message); }
        }

        static string PickFile(string title, string filter)
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog(); d.Title = title; d.Filter = filter;
            return d.ShowDialog() == true ? d.FileName : null;
        }
        const string PicFilter = "pictures and icons|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.ico;*.exe|everything|*.*";

        // ------------------------------------------------------------ style editor

        readonly List<Action> refresh = new List<Action>();
        void Refresh() { bool was = loading; loading = true; foreach (Action a in refresh) a(); loading = was; }

        static FieldInfo Field(string n) { return typeof(Look).GetField(n); }

        Panel page;   // settings page of the layer being built
        void Head(string text) { page.Children.Add(new OutlinedText { Text = text, Size = 17, Thickness = 2.8, Margin = new Thickness(0, page.Children.Count == 0 ? 0 : 14, 0, 4), HorizontalAlignment = HorizontalAlignment.Left }); }

        void Row(UIElement e, Func<bool> show)
        {
            page.Children.Add(e);
            if (show != null) refresh.Add(delegate { e.Visibility = show() ? Visibility.Visible : Visibility.Collapsed; });
        }

        void Choice(string field, string[] values, string[] labels, Func<bool> show)
        {
            WrapPanel w = new WrapPanel(); Border b = new Border { CornerRadius = new CornerRadius(11), Background = Ui.B("#66FFFFFF"), Padding = new Thickness(3), Child = w, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
            for (int i = 0; i < values.Length; i++)
            {
                string v = values[i];
                RadioButton r = Pill(w, field, labels[i], false, delegate { Field(field).SetValue(Ed, v); Changed(); Refresh(); });
                refresh.Add(delegate { r.IsChecked = (string)Field(field).GetValue(Ed) == v; });
            }
            Row(b, show);
        }

        void Knob(string label, string field, Func<bool> show)
        {
            double[] range = Look.Ranges[field];
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Slider s = new Slider { Minimum = range[0], Maximum = range[1] }; if (range[1] <= 10) { s.SmallChange = .1; s.LargeChange = 1; }
            System.Windows.Automation.AutomationProperties.SetName(s, label);
            Grid.SetColumn(s, 1); g.Children.Add(s);
            TextBlock n = new TextBlock { TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(n, 2); g.Children.Add(n);
            Action text = delegate { n.Text = s.Value.ToString(range[1] <= 10 ? "0.0" : "0", CultureInfo.InvariantCulture); };
            s.ValueChanged += delegate { text(); if (loading) return; Field(field).SetValue(Ed, Math.Round(s.Value, 1)); foreach (Action w in warnings) w(); Changed(); };
            refresh.Add(delegate { s.Value = (double)Field(field).GetValue(Ed); text(); });
            Row(g, show);
        }

        /// <summary>windows gives every icon one square, so past this size the edges go missing.</summary>
        void BigWarning(string field, Func<bool> show)
        {
            TextBlock t = new TextBlock { Text = "careful, over 120% the edges get cut off", FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 0, 0, 5), Foreground = Ui.B("#C2245E") };
            Action look = delegate { t.Visibility = (show == null || show()) && (double)Field(field).GetValue(Ed) > 120 ? Visibility.Visible : Visibility.Collapsed; };
            page.Children.Add(t); refresh.Add(look); warnings.Add(look);
        }
        readonly List<Action> warnings = new List<Action>();

        void Colors(string label, string[] fields, Func<bool> show)
        {
            Grid g = new Grid { Margin = new Thickness(0, 3, 0, 3) }; g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            StackPanel p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; Grid.SetColumn(p, 1); g.Children.Add(p);
            foreach (string f in fields)
            {
                string ff = f; ColorButton c = new ColorButton { Margin = new Thickness(5, 0, 0, 0) };
                System.Windows.Automation.AutomationProperties.SetName(c, label);
                c.Picked += delegate(string hex) { Field(ff).SetValue(Ed, hex); Changed(); };
                refresh.Add(delegate { c.Hex = (string)Field(ff).GetValue(Ed); }); p.Children.Add(c);
            }
            Row(g, show);
        }

        void Switch(string label, string field, Func<bool> show)
        {
            CheckBox c = new CheckBox { Content = label, Margin = new Thickness(0, 5, 0, 3) };
            c.Click += delegate { Field(field).SetValue(Ed, c.IsChecked == true); Changed(); Refresh(); };
            refresh.Add(delegate { c.IsChecked = (bool)Field(field).GetValue(Ed); });
            Row(c, show);
        }

        // the 3 layers, top one first like in a drawing app
        static readonly string[] layerName = { "tint + effects", "logo", "bg / glass" }, layerOn = { "FxOn", "LogoOn", "BgOn" }, layerFade = { "LayerFx", "LayerLogo", "LayerBg" };
        readonly Image[] layerPic = new Image[3]; readonly StackPanel[] pages = new StackPanel[3];

        void BuildLayers()
        {
            ListBox l = F<ListBox>("LayerList"); l.ItemContainerStyle = null;
            for (int i = 0; i < 3; i++)
            {
                int k = i; Grid g = new Grid();
                foreach (double wd in new double[] { 28, 32, 0, 78, 30 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = wd == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(wd) });
                System.Windows.Shapes.Path eye = Ui.Shape("M1,8 C4,3 8,1 12,1 C16,1 20,3 23,8 C20,13 16,15 12,15 C8,15 4,13 1,8 Z M12,4.5 A3.5,3.5 0 1 1 11.99,4.5 Z", null, "#BB5599", 1.8); eye.Stretch = Stretch.Uniform; eye.Width = 17; eye.Height = 12;
                System.Windows.Shapes.Path shut = Ui.Shape("M3,14 L21,2", null, "#BB5599", 1.8); shut.Stretch = Stretch.Uniform; shut.Width = 17; shut.Height = 13;
                Grid both = new Grid(); both.Children.Add(eye); both.Children.Add(shut);
                Button b = new Button { Content = both, Padding = new Thickness(3, 5, 3, 5), BorderThickness = new Thickness(0), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, ToolTip = "show or hide this layer" };
                System.Windows.Automation.AutomationProperties.SetName(b, "show or hide " + layerName[i]);
                b.Click += delegate { FieldInfo f = Field(layerOn[k]); f.SetValue(Ed, !(bool)f.GetValue(Ed)); Changed(); Refresh(); };
                g.Children.Add(b);
                layerPic[i] = new Image { Width = 26, Height = 26 }; Grid.SetColumn(layerPic[i], 1); g.Children.Add(layerPic[i]);
                TextBlock n = new TextBlock { Text = layerName[i], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 0, 0), FontWeight = FontWeights.SemiBold, FontSize = 12.5 }; Grid.SetColumn(n, 2); g.Children.Add(n);
                Slider s = new Slider { Maximum = 100, ToolTip = "layer opacity" }; System.Windows.Automation.AutomationProperties.SetName(s, layerName[i] + " opacity"); Grid.SetColumn(s, 3); g.Children.Add(s);
                TextBlock v = new TextBlock { TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 }; Grid.SetColumn(v, 4); g.Children.Add(v);
                s.ValueChanged += delegate { v.Text = s.Value.ToString("0"); if (loading) return; Field(layerFade[k]).SetValue(Ed, Math.Round(s.Value)); Changed(); };
                refresh.Add(delegate
                {
                    bool on = (bool)Field(layerOn[k]).GetValue(Ed); s.Value = (double)Field(layerFade[k]).GetValue(Ed); v.Text = s.Value.ToString("0");
                    shut.Visibility = on ? Visibility.Collapsed : Visibility.Visible; g.Opacity = on ? 1 : .55;
                });
                ListBoxItem it = new ListBoxItem { Content = g, HorizontalContentAlignment = HorizontalAlignment.Stretch }; it.SetResourceReference(StyleProperty, "PresetItem"); l.Items.Add(it);
                pages[i] = new StackPanel { Visibility = Visibility.Collapsed }; F<Panel>("Editor").Children.Add(pages[i]);
            }
            l.SelectionChanged += delegate { for (int i = 0; i < 3; i++) pages[i].Visibility = i == l.SelectedIndex ? Visibility.Visible : Visibility.Collapsed; F<ScrollViewer>("EditScroll").ScrollToTop(); };
            l.SelectedIndex = 2;
        }

        void LayerPics(Logo l)
        {
            if (l == null) return; int n = (int)Math.Ceiling(26 * Dpi);
            for (int i = 0; i < 3; i++)
            {
                Look k = Ed.Clone(); k.BgOn = k.BgOn && i != 1; k.LogoOn = k.LogoOn && i != 2; if (i != 0) k.FxOn = false;
                layerPic[i].Source = Imaging.ToBitmap(Renderer.Render(l, k, Back(k), n, false));
            }
        }

        void BuildEditor()
        {
            BuildLayers();
            Func<bool> plate = delegate { return Ed.Shape != "none"; };

            page = pages[2];
            Head("shape");
            Choice("Shape", new string[] { "rounded", "squircle", "circle", "heart", "hexagon", "diamond", "star", "flower", "cookie", "none" }, new string[] { "rounded", "squircle", "circle", "heart", "hexagon", "diamond", "star", "flower", "cookie", "just logo" }, null);
            Knob("corners", "Corner", delegate { return plate() && Ed.Shape != "circle" && Ed.Shape != "heart" && Ed.Shape != "flower"; });
            Knob("size", "PlateSize", plate); BigWarning("PlateSize", plate);
            Head("glass");
            Choice("Material", new string[] { "flat", "frosted", "liquid" }, new string[] { "no glass", "frosted", "liquid" }, plate);
            Func<bool> glass = delegate { return plate() && Ed.Material != "flat"; };
            Knob("strength", "Glass", glass); Knob("blur", "GlassBlur", glass); Knob("shine", "GlassShine", glass);
            Knob("edge bend", "GlassBend", delegate { return plate() && Ed.Material == "liquid"; });
            Knob("see-through", "PlateOpacity", plate);
            Head("color");
            Colors("colors", new string[] { "Color1", "Color2" }, plate);
            Knob("angle", "Angle", plate); Knob("app's own color", "AppColor", plate);
            Head("pattern");
            Choice("Pattern", new string[] { "none", "dots", "hearts", "stripes", "checks", "stars", "waves" }, new string[] { "none", "dots", "hearts", "stripes", "checks", "stars", "waves" }, plate);
            Func<bool> pat = delegate { return plate() && Ed.Pattern != "none"; };
            Colors("color", new string[] { "PatternColor" }, pat); Knob("opacity", "PatternOpacity", pat); Knob("size", "PatternSize", pat);
            Head("border");
            Colors("color", new string[] { "BorderColor" }, plate); Knob("width", "BorderWidth", plate); Knob("opacity", "BorderOpacity", plate);
            Head("shadow");
            Colors("color", new string[] { "ShadowColor" }, null); Knob("size", "ShadowSize", null); Knob("opacity", "ShadowOpacity", null);
            Head("ur own pic");
            StackPanel bp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            Button pickBack = new Button { Content = "choose pic" }; pickBack.Click += delegate { string f = PickFile("pick a background picture", PicFilter); if (f != null) BackPicture(f); };
            Button noBack = new Button { Content = "remove", Margin = new Thickness(6, 0, 0, 0) }; noBack.Click += delegate { Ed.BackImage = null; Changed(); Refresh(); };
            bp.Children.Add(pickBack); bp.Children.Add(noBack); Row(bp, plate); refresh.Add(delegate { noBack.Visibility = Ed.BackImage != null ? Visibility.Visible : Visibility.Collapsed; });
            Knob("opacity", "BackImageOpacity", delegate { return plate() && Ed.BackImage != null; });

            page = pages[1];
            Head("logo color");
            Choice("LogoMode", new string[] { "original", "tint", "flat" }, new string[] { "original", "two colors", "one color" }, null);
            Colors("colors", new string[] { "LogoColor1", "LogoColor2" }, delegate { return Ed.LogoMode == "tint"; });
            Colors("color", new string[] { "LogoColor1" }, delegate { return Ed.LogoMode == "flat"; });
            Knob("recolor", "LogoMix", delegate { return Ed.LogoMode != "original"; });
            Knob("saturation", "Saturation", delegate { return Ed.LogoMode == "original"; }); Knob("brightness", "Brightness", null);
            Switch("keep dark logos readable", "AutoContrast", delegate { return plate() && Ed.LogoMode == "original"; });
            Head("size + place");
            Knob("size", "LogoSize", null); BigWarning("LogoSize", delegate { return !plate(); }); Knob("rotate", "LogoRotate", null); Knob("left / right", "LogoX", null); Knob("up / down", "LogoY", null);
            Switch("flip it", "LogoFlip", null); Switch("put it above the glass shine", "LogoAbove", glass);
            Head("cut out");
            Knob("cut strength", "CutOut", null); Switch("cut the subject out of game pics", "CutPictures", plate); Knob("dim full pics", "ArtDim", plate);
            Head("outline + glow");
            Colors("outline", new string[] { "LogoOutlineColor" }, null); Knob("outline", "LogoOutline", null);
            Colors("glow", new string[] { "LogoGlowColor" }, null); Knob("glow", "LogoGlow", null); Knob("shadow", "LogoShadow", plate);

            page = pages[0];
            Head("tint");
            Colors("color", new string[] { "TintColor" }, null); Knob("strength", "TintStrength", null);
            Choice("TintMode", new string[] { "wash", "multiply", "screen", "recolor" }, new string[] { "wash", "darken", "lighten", "recolor" }, null);
            Head("color");
            Knob("hue shift", "Hue", null); Knob("saturation", "FxSaturation", null); Knob("contrast", "Contrast", null);
            Head("effects");
            Knob("sparkles", "Sparkles", null); Knob("scanlines", "Scanlines", null); Knob("grain", "Grain", null); Knob("dark edges", "Vignette", null);

            // tools for just the picked icon
            StackPanel tools = F<StackPanel>("PickTools");
            WrapPanel own = new WrapPanel();
            fixCut = new Button { Content = "fix the cut", Margin = new Thickness(0, 0, 6, 0), ToolTip = "paint parts back in or erase leftovers" }; fixCut.Click += delegate { FixCut(); };
            ownPic = new Button { Content = "use my own pic", Margin = new Thickness(0, 0, 6, 0) }; ownPic.Click += delegate { string f = PickFile("pick a picture for " + (Pick == null ? "it" : Pick.Name), PicFilter); if (f != null) OwnPicture(Pick, f); };
            dropPic = new Button { Content = "undo pic", Visibility = Visibility.Collapsed, ToolTip = "go back to the app's own logo" }; dropPic.Click += delegate { Mark(); Tweak(Pick, delegate(IconTweak w) { w.Image = null; w.Mask = null; }); };
            own.Children.Add(fixCut); own.Children.Add(ownPic); own.Children.Add(dropPic); tools.Children.Add(own);
            ownStyle = new CheckBox { Content = "give this one its own style", Margin = new Thickness(2, 8, 0, 0) };
            ownStyle.Click += delegate { bool on = ownStyle.IsChecked == true; Mark(); Tweak(Pick, delegate(IconTweak w) { if (on) { w.Own = look.Clone(); w.Own.Icons.Clear(); w.Own.Preview = null; } else w.Own = null; }); Talk(on ? "now the layers + styles only change " + Pick.Name + ". untick it to go back." : Pick.Name + " matches the rest again.", "happy"); };
            tools.Children.Add(ownStyle);
        }

        // ------------------------------------------------------------ changing + undo

        sealed class Moment { public Look Look; public Dictionary<string, IconTweak> Mine; }
        Moment Shot() { Moment m = new Moment(); m.Look = look.Clone(); m.Mine = new Dictionary<string, IconTweak>(StringComparer.OrdinalIgnoreCase); foreach (KeyValuePair<string, IconTweak> k in mine) m.Mine[k.Key] = k.Value.Clone(); return m; }

        readonly Stack<Moment> undo = new Stack<Moment>(); Moment settled; DispatcherTimer settle;

        /// <summary>call right before a one-off change (not a slider drag) so it can be undone.</summary>
        void Mark() { if (settle != null) settle.Stop(); undo.Push(Shot()); F<Button>("BtnUndo").IsEnabled = true; Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { settled = Shot(); })); }

        void Changed()
        {
            if (settle == null) { settle = new DispatcherTimer(); settle.Interval = TimeSpan.FromMilliseconds(600); settle.Tick += delegate { settle.Stop(); settled = Shot(); }; }
            if (!settle.IsEnabled && settled != null) undo.Push(settled);
            settle.Stop(); settle.Start();
            F<Button>("BtnUndo").IsEnabled = true;
            Repaint(true);
        }

        /// <summary>puts a whole style on: every icon, or just the picked one if it has its own.</summary>
        void SetLook(Look l, bool record)
        {
            if (record) Mark();
            Look c = l.Clone(); IconTweak w;
            if (record && Solo && mine.TryGetValue(Pick.Name, out w)) { c.Icons.Clear(); c.Preview = null; w.Own = c; } else look = c;
            settled = Shot(); Refresh(); Repaint(true); if (loaded) ShowPick();
            F<Button>("BtnUndo").IsEnabled = undo.Count > 0;
        }

        void Undo()
        {
            if (undo.Count == 0) return;
            if (settle != null) settle.Stop();
            Moment m = undo.Pop(); look = m.Look; mine = m.Mine; foreach (TileVm t in tiles) t.PaintedFor = -1;
            settled = Shot(); Refresh(); Repaint(true); if (loaded) ShowPick(); F<Button>("BtnUndo").IsEnabled = undo.Count > 0;
            loading = true; F<ListBox>("PresetList").SelectedIndex = -1; F<ListBox>("RopeList").SelectedIndex = -1; loading = false;
        }

        static readonly Random dice = new Random();
        static readonly string[][] palettes =
        {
            new string[] { "#34343B", "#151518", "#FFFFFF", "#8A8A99" }, new string[] { "#FFD9EC", "#FF9FC6", "#B02668", "#E0709F" }, new string[] { "#A9DBFF", "#4E9BE0", "#FFFFFF", "#1F4F86" },
            new string[] { "#F7A992", "#E2465A", "#FFFFFF", "#FFD9C9" }, new string[] { "#2B1F4B", "#7A2E7F", "#FFC2F2", "#C06AD6" }, new string[] { "#20333A", "#0F1A1E", "#9BF0E1", "#3C8C82" },
            new string[] { "#FFF1D6", "#FFC08A", "#A8441F", "#E08952" }, new string[] { "#3A1420", "#16070C", "#FF8FA3", "#B9253A" }
        };
        static T One<T>(params T[] a) { return a[dice.Next(a.Length)]; }

        void Surprise()
        {
            string[] p = One(palettes); Look l = new Look(); l.Name = "surprise";
            l.Color1 = p[0]; l.Color2 = p[1]; l.LogoColor1 = p[2]; l.LogoColor2 = p[3];
            l.Shape = One("rounded", "rounded", "squircle", "squircle", "circle", "heart"); l.Corner = dice.Next(30, 75); l.PlateSize = 100; l.Angle = One(45, 90, 90, 135, 225);
            l.Material = One("flat", "flat", "frosted", "liquid"); l.Glass = dice.Next(55, 95); l.PlateOpacity = l.Material == "flat" ? 100 : dice.Next(38, 72);
            l.Pattern = One("none", "none", "dots", "hearts", "stripes"); l.PatternOpacity = dice.Next(10, 34); l.PatternSize = dice.Next(14, 30); l.PatternColor = p[2];
            l.LogoMode = One("original", "tint", "flat"); l.LogoSize = dice.Next(56, 68); l.AppColor = One(0, 0, 0, 45);
            l.BorderColor = p[2]; l.BorderWidth = l.Material == "liquid" ? 0 : dice.Next(8, 30) / 10.0; l.BorderOpacity = dice.Next(20, 80); l.ShadowColor = p[1]; l.ShadowOpacity = dice.Next(25, 50);
            loading = true; F<ListBox>("PresetList").SelectedIndex = -1; F<ListBox>("RopeList").SelectedIndex = -1; loading = false;
            SetLook(l, true); Talk(One("tadaaa! how's this one?", "hmm, what about this?", "ehehe, i like this one."), "happy"); F<Chibi>("Chibi").Hop(2);
        }

        // ------------------------------------------------------------ .rope collection

        string RopeDir { get { return Path.Combine(lib.Root, "ropes"); } }

        void LoadRopes(string select)
        {
            Directory.CreateDirectory(RopeDir); List<RopeVm> l = new List<RopeVm>(); int bad = 0;
            foreach (string f in Directory.GetFiles(RopeDir, "*.rope").OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
            {
                try { l.Add(RopeCard(Look.FromRope(File.ReadAllText(f)), f)); } catch (Exception) { bad++; }
            }
            ListBox rl = F<ListBox>("RopeList"); loading = true; rl.ItemsSource = l; rl.SelectedItem = l.FirstOrDefault(v => v.File == select); loading = false;
            ShowRopes(ropeTab != null && ropeTab.IsChecked == true);
            if (bad > 0) Oops(bad + " of ur .rope files couldn't be read, so i skipped " + (bad == 1 ? "it." : "them."));
        }

        RopeVm RopeCard(Look l, string file)
        {
            ImageSource pic = null; try { if (l.Preview != null) pic = Imaging.ToBitmap(Imaging.Decode(l.Preview, 400)); } catch (Exception) { }
            return new RopeVm { Name = l.Name, By = l.Author.Length > 0 ? "by " + l.Author : "", Info = l.About.Length > 0 ? l.About : null, Look = l, File = file, Pic = pic ?? Thumb(l) };
        }

        static string SafeName(string n)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, ' ');
            n = n.Trim().TrimEnd('.'); return n.Length == 0 ? "style" : n;
        }

        string Keep(Look l)
        {
            Directory.CreateDirectory(RopeDir); string text = l.ToRope(), stem = SafeName(l.Name), f = Path.Combine(RopeDir, stem + ".rope");
            for (int i = 2; File.Exists(f) && File.ReadAllText(f) != text; i++) f = Path.Combine(RopeDir, stem + " " + i + ".rope");
            File.WriteAllText(f, text); return f;
        }

        /// <summary>drag-and-drop or "add .rope": goes into the collection and gets put on right away.</summary>
        public void AddRope(string file)
        {
            try
            {
                if (new FileInfo(file).Length > Look.MaxRopeBytes) throw new InvalidDataException("that .rope is way too big (over 64 mb)");
                Look l = Look.FromRope(File.ReadAllText(file)); if (l.Name.Length == 0) l.Name = Path.GetFileNameWithoutExtension(file);
                string kept = Keep(l); LoadRopes(kept); ropeTab.IsChecked = true; SetLook(l, true);
                Talk("got \"" + l.Name + "\"" + (l.Author.Length > 0 ? " by " + l.Author : "") + "! it's in ur ropes now." + (l.About.Length > 0 ? " " + l.About : ""), "happy"); F<Chibi>("Chibi").Hop(2);
            }
            catch (Exception e) { Oops(e.Message); }
        }

        void OpenShare()
        {
            F<TextBox>("ShareName").Text = look.Name; F<TextBox>("ShareBy").Text = look.Author; F<TextBox>("ShareAbout").Text = look.About;
            int own = Merged().Icons.Count(k => k.Value.Image != null);
            F<TextBlock>("ShareInfo").Text = own > 0 || look.BackImage != null ? "heads up: ur own pics go in the file too, so whoever gets it can see them." : "";
            F<TextBlock>("ShareInfo").Visibility = F<TextBlock>("ShareInfo").Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            F<Image>("SharePic").Source = Imaging.ToBitmap(PreviewPic()); F<Grid>("Share").Visibility = Visibility.Visible; F<TextBox>("ShareName").Focus(); F<TextBox>("ShareName").SelectAll();
        }

        /// <summary>current style + the user's own per-icon tweaks.</summary>
        Look Merged() { Look l = look.Clone(); foreach (KeyValuePair<string, IconTweak> kv in mine) l.Icons[kv.Key] = kv.Value.Clone(); return l; }

        /// <summary>three icons side by side, saved inside the .rope.</summary>
        Img PreviewPic()
        {
            Img r = new Img(396, 128); List<Logo> l = new List<Logo>();
            foreach (TileVm t in shown.Where(x => x.S.Source != null).Concat(tiles.Where(x => x.S.Source != null))) { IconTweak w = TweakOf(look, t.Name); if (w != null && w.Own != null) continue; Logo g = LogoFor(t, look, w); if (g != null && !l.Contains(g)) l.Add(g); if (l.Count == 3) break; }
            while (l.Count < 3) l.Add(bow);
            for (int i = 0; i < 3; i++) { Img m = Renderer.Render(l[i], look, Back(look), 128, false); for (int y = 0; y < 128; y++) Array.Copy(m.D, y * 512, r.D, (y * 396 + i * 134) * 4, 512); }
            return r;
        }

        Look FromSheet()
        {
            look.Name = F<TextBox>("ShareName").Text.Trim(); if (look.Name.Length == 0) look.Name = "my style";
            look.Author = F<TextBox>("ShareBy").Text.Trim(); look.About = F<TextBox>("ShareAbout").Text.Replace("\r", " ").Replace("\n", " ").Trim();
            Look l = Merged(); l.Preview = Imaging.Png(PreviewPic()); return l;
        }

        // ------------------------------------------------------------ buttons

        void WireButtons()
        {
            F<Button>("BtnOpen").Click += delegate { string f = PickFile("pick a .rope", "rope styles (*.rope)|*.rope|everything|*.*"); if (f != null) AddRope(f); };
            F<Button>("BtnSave").Click += delegate { OpenShare(); };
            F<Button>("BtnShop").Click += delegate { OpenShop(); }; F<Button>("ShopClose").Click += delegate { CloseShop(); }; F<Button>("ShopReload").Click += delegate { LoadShop(); };
            F<Button>("ShopShare").Click += delegate { CloseShop(); OpenShare(); }; F<Button>("ShareUp").Click += delegate { ShareOnline(); }; F<TextBox>("ShopSearch").TextChanged += delegate { Shelves(); };
            foreach (string n in new string[] { "ShopTop", "ShopAll" }) F<ItemsControl>(n).AddHandler(Button.ClickEvent, new RoutedEventHandler(delegate(object o, RoutedEventArgs e) { Button b = e.OriginalSource as Button; ShopVm v = b == null ? null : b.DataContext as ShopVm; if (v != null) TakeHome(v); }));
            F<Button>("ShareNo").Click += delegate { F<Grid>("Share").Visibility = Visibility.Collapsed; };
            F<Button>("ShareKeep").Click += delegate
            {
                try { Look l = FromSheet(); string f = Keep(l); F<Grid>("Share").Visibility = Visibility.Collapsed; ropeTab.IsChecked = true; LoadRopes(f); Talk("saved \"" + l.Name + "\" to ur ropes!", "happy"); }
                catch (Exception e) { Oops("couldn't save it: " + e.Message); }
            };
            F<Button>("ShareFile").Click += delegate
            {
                Look l = FromSheet(); Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog(); d.Filter = "rope style (*.rope)|*.rope"; d.FileName = SafeName(l.Name) + ".rope";
                if (d.ShowDialog() != true) return;
                try { File.WriteAllText(d.FileName, l.ToRope()); F<Grid>("Share").Visibility = Visibility.Collapsed; Talk("saved " + Path.GetFileName(d.FileName) + ". send it to anyone, they just drag it into sayorcons.", "happy"); }
                catch (Exception e) { Oops("couldn't save it: " + e.Message); }
            };
            F<Button>("BtnUndo").Click += delegate { Undo(); }; F<Button>("BtnUndo").IsEnabled = false;
            F<Button>("BtnDice").Click += delegate { Surprise(); };
            F<Button>("BtnPng").Click += delegate { SavePngs(); };
            F<Button>("BtnAll").Click += delegate { TickAll(true); }; F<Button>("BtnNone").Click += delegate { TickAll(false); };
            F<Button>("BtnAdd").Click += delegate { OpenApps(); }; F<Button>("AppsClose").Click += delegate { CloseApps(); };
            F<Button>("AppsFiles").Click += delegate
            {
                Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog(); d.Title = "pick apps or shortcuts"; d.Filter = "apps and shortcuts|*.exe;*.lnk;*.url"; d.Multiselect = true; d.DereferenceLinks = false;
                if (d.ShowDialog() == true) { CloseApps(); AddShortcuts(d.FileNames); }
            };
            TextBox aq = F<TextBox>("AppsSearch"); aq.TextChanged += delegate { F<TextBlock>("AppsHint").Visibility = aq.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; ShowApps(); };
            F<Button>("BtnMissing").Click += delegate { OpenApps(); };
            F<ItemsControl>("AppsAll").MouseLeftButtonUp += delegate(object o, MouseButtonEventArgs e) { FrameworkElement b = e.OriginalSource as FrameworkElement; AppVm a = b == null ? null : b.DataContext as AppVm; if (a != null && !a.Got && !adding) a.Ticked = !a.Ticked; };
            F<Button>("AppsTick").Click += delegate { List<AppVm> l = AppsShown(); bool on = l.Any(a => !a.Ticked); foreach (AppVm a in l) a.Ticked = on; };
            F<Button>("AppsAdd").Click += delegate
            {
                List<AppVm> l = apps.Where(a => a.Ticked && !a.Got).ToList(); if (l.Count == 0 || adding) return;
                if (l.Count > 10) Ask("that puts " + l.Count + " shortcuts on ur desktop. add them all?", "add them", "nah", delegate { AddApps(l); }, null); else AddApps(l);
            };
            F<Button>("BtnApply").Click += delegate { Apply(); }; F<Button>("BtnRestore").Click += delegate { Restore(); };
            F<Button>("BtnTaskbar").Click += delegate { AskTaskbar("restart explorer to refresh the taskbar? open folder windows will close, nothing else does."); };
            F<Button>("AskYes").Click += delegate { Answer(true); }; F<Button>("AskNo").Click += delegate { Answer(false); };
            TextBox q = F<TextBox>("Search"); q.TextChanged += delegate { F<TextBlock>("SearchHint").Visibility = q.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; Filter(); };
            PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                CutEditor brush = F<CutEditor>("Brush");
                if (brush.IsVisible)
                {
                    if (e.Key == Key.Escape) brush.Close(); else if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) brush.Undo();
                    else if (e.Key == Key.OemOpenBrackets) brush.Nudge(-4); else if (e.Key == Key.OemCloseBrackets) brush.Nudge(4); else if (e.Key == Key.B) brush.Mode(true); else if (e.Key == Key.E) brush.Mode(false); else return;
                    e.Handled = true; return;
                }
                if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && !(Keyboard.FocusedElement is TextBox)) { Undo(); e.Handled = true; }
                if (e.Key == Key.Escape) { if (F<Grid>("Ask").IsVisible) { Answer(false); e.Handled = true; return; } CloseShop(); CloseApps(); F<Grid>("Share").Visibility = Visibility.Collapsed; F<Grid>("Viewer").Visibility = Visibility.Collapsed; }
            };
            DragOver += delegate(object o, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && !busy ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            Drop += delegate(object o, DragEventArgs e) { string[] f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null && !busy) Dropped(f); };
        }

        public void Dropped(string[] files)
        {
            foreach (string f in files.Where(f => f.EndsWith(".rope", StringComparison.OrdinalIgnoreCase))) AddRope(f);
            string[] fonts = files.Where(f => IsFont(f) || f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)).ToArray(); if (fonts.Length > 0) { AddFonts(fonts); files = files.Except(fonts).ToArray(); }
            string[] links = files.Where(f => Library.IsShortcut(f) || IsExe(f)).ToArray(); if (links.Length > 0) AddShortcuts(links);
            string pic = files.FirstOrDefault(f => !f.EndsWith(".rope", StringComparison.OrdinalIgnoreCase) && !Library.IsShortcut(f) && !IsExe(f)); if (pic == null) return;
            TileVm t = Pick; if (t == null || Ed.Shape == "none") { if (t != null) OwnPicture(t, pic); else BackPicture(pic); return; }
            Ask("where should this pic go?", "on " + t.Name, "behind every icon", delegate { OwnPicture(t, pic); }, delegate { BackPicture(pic); });
        }

        // ------------------------------------------------------------ workshop

        readonly List<ShopVm> goods = new List<ShopVm>(); bool shopping; int shopRun;

        void OpenShop() { F<Grid>("Shop").Visibility = Visibility.Visible; F<TextBox>("ShopSearch").Focus(); if (goods.Count == 0) LoadShop(); else Shelves(); }
        void CloseShop() { F<Grid>("Shop").Visibility = Visibility.Collapsed; }

        void LoadShop()
        {
            if (shopping) return;
            shopping = true; int run = ++shopRun; goods.Clear(); Shelves(); F<Button>("ShopReload").IsEnabled = false; F<TextBlock>("ShopInfo").Text = "opening the workshop...";
            HashSet<string> own = Owned(); string cache = Path.Combine(lib.Root, "workshop");
            Task.Factory.StartNew(delegate
            {
                string bad = null; int skipped = 0;
                try
                {
                    skipped = Workshop.Load(cache, delegate(ShopItem i)
                    {
                        Look l = i.Look; ImageSource pic = null; try { if (l.Preview != null) pic = Imaging.ToBitmap(Imaging.Decode(l.Preview, 512)); } catch (Exception) { }
                        ShopVm v = new ShopVm { Look = l, Featured = i.Featured, Key = i.File, Pic = pic ?? Thumb(l), Name = l.Name.Length > 22 ? l.Name.Substring(0, 21).TrimEnd() + "..." : l.Name, By = l.Author.Length > 0 ? "by " + l.Author : "by someone", About = l.About.Length > 0 ? l.About : null, Got = own.Contains(l.ToRope()) };
                        Dispatcher.BeginInvoke(new Action(delegate { if (run == shopRun) { goods.Add(v); Shelves(); } }));
                    });
                }
                catch (Exception e) { bad = e.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    shopping = false; F<Button>("ShopReload").IsEnabled = true;
                    if (bad != null) { F<TextBlock>("ShopInfo").Text = bad; Oops(bad); return; }
                    F<TextBlock>("ShopInfo").Text = goods.Count == 0 ? "nothing in here yet, be the first!" : goods.Count + (goods.Count == 1 ? " style" : " styles") + " in here" + (skipped > 0 ? ", skipped " + skipped + " that didn't look right" : "");
                }));
            });
        }

        HashSet<string> Owned() { return new HashSet<string>(F<ListBox>("RopeList").Items.OfType<RopeVm>().Select(r => r.Look.ToRope())); }

        void Shelves()
        {
            string q = F<TextBox>("ShopSearch").Text.Trim(); F<TextBlock>("ShopHint").Visibility = F<TextBox>("ShopSearch").Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            List<ShopVm> hit = goods.Where(v => q.Length == 0 || (v.Look.Name + " " + v.Look.Author + " " + v.Look.About).IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).OrderBy(v => v.Look.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            List<ShopVm> top = hit.Where(v => v.Featured).ToList(), rest = hit.Where(v => !v.Featured).ToList();
            F<ItemsControl>("ShopTop").ItemsSource = top; F<ItemsControl>("ShopAll").ItemsSource = rest;
            F<FrameworkElement>("ShopTopHead").Visibility = top.Count > 0 ? Visibility.Visible : Visibility.Collapsed; F<FrameworkElement>("ShopAllHead").Visibility = top.Count > 0 && rest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>get it (or put it back on if u already have it).</summary>
        void TakeHome(ShopVm v)
        {
            try
            {
                bool had = v.Got; string f = Keep(v.Look); LoadRopes(f); ropeTab.IsChecked = true; SetLook(v.Look, true); v.Got = true; CloseShop();
                Talk((had ? "putting \"" : "got \"") + v.Look.Name + "\" " + (had ? "back on!" : v.By + "! it's in ur ropes now.") + " u can still change anything on the right.", "happy"); F<Chibi>("Chibi").Hop(2);
            }
            catch (Exception e) { Oops(e.Message); }
        }

        /// <summary>saves the style, shows its file and opens github's upload page. the user does the actual uploading.</summary>
        void ShareOnline()
        {
            string file; Look l; try { l = FromSheet(); file = Keep(l); LoadRopes(file); } catch (Exception e) { Oops("couldn't save it: " + e.Message); return; }
            F<Grid>("Share").Visibility = Visibility.Collapsed;
            if (new FileInfo(file).Length > Workshop.MaxRope) { Oops("that .rope is over 4 mb, too big for the workshop. use fewer or smaller own pics."); return; }
            bool pics = l.BackImage != null || l.Icons.Any(k => k.Value.Image != null);
            Ask("this opens the workshop's github page and the folder with \"" + Path.GetFileName(file) + "\". drag it onto the page and hit the green button (needs a github account)." + (pics ? "\n\nheads up: ur own pics are inside, and everyone will be able to see them + the names of the apps u changed." : "\n\neveryone can see what u upload, that means the preview pic and the names of any apps u gave their own style, cut or pic."), "open it", "nah", delegate
            {
                try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + file + "\""); System.Diagnostics.Process.Start(Workshop.UploadPage); Talk("drag the file onto the page. once it's accepted it shows up in the workshop!", "happy"); }
                catch (Exception e) { Oops(e.Message); }
            }, null);
        }

        // ------------------------------------------------------------ ddlc fonts

        string FontDir { get { return Path.Combine(lib.Root, "fonts"); } }

        void UseFonts()
        {
            Ui.FindFonts(FontDir, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts"));
            ui.Resources["Round"] = Ui.Round; TextElement.SetFontFamily(ui, Ui.Text); Restyle(ui);
        }
        static void Restyle(DependencyObject o)
        {
            OutlinedText t = o as OutlinedText; if (t != null) { t.InvalidateMeasure(); t.InvalidateVisual(); }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) Restyle(VisualTreeHelper.GetChild(o, i));
        }

        static bool IsFont(string f) { string e = Path.GetExtension(f).ToLowerInvariant(); return e == ".ttf" || e == ".otf"; }

        /// <summary>takes riffic / aller as .ttf, .otf or the .zip they get downloaded in.</summary>
        void AddFonts(IEnumerable<string> files)
        {
            try
            {
                Directory.CreateDirectory(FontDir); bool had = Ui.HasRiffic, hadA = Ui.HasAller;
                foreach (string f in files)
                {
                    if (IsFont(f)) { File.Copy(f, Path.Combine(FontDir, Path.GetFileName(f)), true); continue; }
                    using (System.IO.Compression.ZipArchive z = System.IO.Compression.ZipFile.OpenRead(f))
                        foreach (System.IO.Compression.ZipArchiveEntry e in z.Entries.Where(x => IsFont(x.Name) && x.Length < 8000000).Take(20))
                            using (Stream s = e.Open()) using (FileStream d = File.Create(Path.Combine(FontDir, SafeName(Path.GetFileNameWithoutExtension(e.Name)) + Path.GetExtension(e.Name)))) s.CopyTo(d);
                }
                UseFonts();
                if (Ui.HasRiffic == had && Ui.HasAller == hadA && !(had && hadA)) Oops("that's not one of the ddlc fonts. they're called riffic and aller.");
                else Talk(Ui.HasRiffic && Ui.HasAller ? "ooh, now i talk like in the game!" : "got it! now i just need " + (Ui.HasRiffic ? "aller." : "riffic."), "happy");
            }
            catch (IOException) { Oops("couldn't copy that font, it might be in use already."); }
            catch (Exception e) { Oops(e.Message); }
        }

        // ------------------------------------------------------------ store apps

        List<AppVm> apps = new List<AppVm>(); readonly List<string> madeFor = new List<string>(); bool listing;
        string DesktopDir { get { return lib.Places.First(p => p.Key == Library.Desktop).Value; } }

        List<AppVm> all = new List<AppVm>(); int lookup;
        /// <summary>finds taskbar apps with no shortcut, so they don't just silently stay the same.</summary>
        void FindMissing()
        {
            int mine = ++lookup; string desk = DesktopDir; List<string> links = tiles.Select(t => t.S.Path).ToList();
            OnSta(delegate { List<AppVm> l; try { l = Taskbar.Missing(links, desk); } catch (Exception) { return; } Dispatcher.BeginInvoke(new Action(delegate { if (mine != lookup) return; all = l; ShowMissing(); })); });
        }

        void ShowMissing()
        {
            F<Border>("Missing").Visibility = tab == Library.Taskbar && all.Count > 0 && F<TextBox>("Search").Text.Trim().Length == 0 ? Visibility.Visible : Visibility.Collapsed; if (all.Count == 0) return;
            List<AppVm> missing = all.Where(a => !a.Old).ToList(); F<Button>("BtnMissing").Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (missing.Count == 0) { F<TextBlock>("MissingText").Text = string.Join(" + ", all.Select(a => a.Name)) + (all.Count == 1 ? " is" : " are") + " still pinned the normal way. hit apply, unpin the old icon, then pin " + (all.Count == 1 ? "its" : "their") + " new desktop shortcut"; return; }
            string who = missing[0].Name; if (missing.Count == 2) who += " and " + missing[1].Name; else if (missing.Count > 2) who += ", " + missing[1].Name + " and " + (missing.Count - 2) + " more";
            F<TextBlock>("MissingText").Text = who + (missing.Count == 1 ? " is" : " are") + " on ur taskbar with no shortcut, so i can't change " + (missing.Count == 1 ? "it" : "them") + " yet"; F<Button>("BtnMissing").Content = missing.Count == 1 ? "add it" : "add them";
        }

        void OpenApps()
        {
            if (busy || listing) return;
            F<Grid>("Apps").Visibility = Visibility.Visible; F<TextBox>("AppsSearch").Text = ""; F<TextBox>("AppsSearch").Focus(); apps = new List<AppVm>(); ShowApps(); F<TextBlock>("AppsInfo").Text = "one sec, looking for apps..."; listing = true; string desk = DesktopDir; List<string> links = tiles.Select(t => t.S.Path).ToList();
            OnSta(delegate
            {
                List<AppVm> l = null; string bad = null; try { l = Taskbar.Missing(links, desk).Where(a => !a.Old).ToList(); HashSet<string> top = new HashSet<string>(l.Where(a => a.Id != null).Select(a => a.Id)); l.AddRange(StoreApps.List(desk).Where(a => !top.Contains(a.Id))); } catch (Exception x) { bad = x.Message; }
                Dispatcher.BeginInvoke(new Action(delegate { listing = false; if (l == null) { F<Grid>("Apps").Visibility = Visibility.Collapsed; Oops(bad); return; } apps = l; foreach (AppVm a in l) a.PropertyChanged += delegate(object o, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName == "Ticked") CountApps(); }; ShowApps(); }));
            });
        }

        bool adding;
        List<AppVm> AppsShown() { string q = F<TextBox>("AppsSearch").Text.Trim(); return apps.Where(a => !a.Got && a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList(); }
        void CountApps()
        {
            int n = apps.Count(a => a.Ticked && !a.Got); List<AppVm> l = AppsShown(); F<Button>("AppsAdd").IsEnabled = n > 0 && !adding; F<Button>("AppsAdd").Content = n == 0 ? "add" : "add " + n + (n == 1 ? " app" : " apps");
            F<Button>("AppsTick").IsEnabled = l.Count > 0 && !adding; F<Button>("AppsTick").Content = l.Count > 0 && l.All(a => a.Ticked) ? "untick all" : "tick all";
        }

        void ShowApps()
        {
            string q = F<TextBox>("AppsSearch").Text.Trim(); List<AppVm> l = apps.Where(a => a.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0).ToList();
            F<ItemsControl>("AppsAll").ItemsSource = l; if (!listing) F<TextBlock>("AppsInfo").Text = l.Count == 0 ? "nothing called that. try picking its .exe" : l.Count + (l.Count == 1 ? " app" : " apps"); CountApps();
        }

        void AddApps(List<AppVm> l)
        {
            adding = true; CountApps(); F<TextBlock>("AppsInfo").Text = "making shortcuts..."; string desk = DesktopDir, root = lib.Root;
            OnSta(delegate
            {
                List<AppVm> ok = new List<AppVm>(); string bad = null; foreach (AppVm a in l) { try { StoreApps.Make(a, desk, root); ok.Add(a); } catch (Exception x) { bad = a.Name + ": " + x.Message; } }
                Dispatcher.BeginInvoke(new Action(delegate { adding = false; foreach (AppVm a in ok) { a.Added(); madeFor.Add(a.Name); } CountApps(); CloseApps(); if (bad != null) Oops(bad); }));
            });
        }

        void CloseApps()
        {
            if (adding) return;
            F<Grid>("Apps").Visibility = Visibility.Collapsed; if (madeFor.Count == 0) return;
            string who = madeFor.Count == 1 ? madeFor[0] : madeFor.Count + " apps"; madeFor.Clear(); tabs[Library.Desktop].IsChecked = true;
            Scan(delegate { Talk(who + (who.EndsWith(" apps") ? " are" : " is") + " in the list now! hit apply. store apps that are open change right away. then pin them to the taskbar so it stays.", "happy"); });
        }

        static bool IsExe(string f) { return f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase); }

        void AddShortcuts(string[] files)
        {
            string[] exes = files.Where(IsExe).ToArray(); files = files.Except(exes).ToArray();
            if (exes.Length > 0)
            {
                List<string> made = new List<string>(); foreach (string f in exes) { try { made.Add(Path.GetFileNameWithoutExtension(StoreApps.MakeExe(f, DesktopDir))); } catch (Exception x) { Oops(x.Message); return; } }
                if (files.Length == 0) { tabs[Library.Desktop].IsChecked = true; Scan(delegate { Talk((made.Count == 1 ? made[0] + " has" : made.Count + " apps have") + " a desktop shortcut now! hit apply, then pin that one to the taskbar if u want it there.", "happy"); }); return; }
            }
            int n = 0; foreach (string f in files) if (!tiles.Any(t => string.Equals(t.S.Path, f, StringComparison.OrdinalIgnoreCase)) && !lib.Data.Added.Contains(f)) { lib.Data.Added.Add(f); n++; }
            if (n == 0) { Talk("already got " + (files.Length == 1 ? "that one." : "those."), "open"); return; }
            lib.Save(); Scan(delegate { Talk("added " + n + (n == 1 ? " shortcut." : " shortcuts."), "happy"); }); tabs[Library.Added].IsChecked = true;
        }

        void TickAll(bool on) { bulk = true; foreach (TileVm t in shown) t.Ticked = on && t.S.Source != null; bulk = false; Counts(); Repaint(false); }

        void SavePngs()
        {
            List<TileVm> pick = tiles.Where(t => t.Ticked).ToList(); if (pick.Count == 0) { Talk("tick some icons first.", "open"); return; }
            string dir;
            using (System.Windows.Forms.FolderBrowserDialog d = new System.Windows.Forms.FolderBrowserDialog()) { d.Description = "where should the pngs go?"; if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return; dir = d.SelectedPath; }
            string stem = Path.Combine(dir, "sayorcons " + SafeName(look.Name)), to = stem; for (int i = 2; Directory.Exists(to); i++) to = stem + " " + i;
            Look snap = Merged(); Busy(true); Talk("saving " + pick.Count + " pngs...", "open");
            Task.Factory.StartNew(delegate
            {
                Directory.CreateDirectory(to); int n = 0; HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (TileVm t in pick) { IconTweak w = snap.TweakFor(t.Name); Look on = Worn(snap, w); Logo l = LogoFor(t, on, w); if (l == null || !used.Add(SafeName(t.Name))) continue; File.WriteAllBytes(Path.Combine(to, SafeName(t.Name) + ".png"), Imaging.Png(Renderer.Render(l, on, Back(on), 256, false))); n++; }
                return n;
            }).ContinueWith(delegate(Task<int> r) { Dispatcher.BeginInvoke(new Action(delegate { Busy(false); if (r.IsFaulted) Oops("couldn't save them: " + r.Exception.InnerException.Message); else Talk("saved " + r.Result + " pngs in \"" + Path.GetFileName(to) + "\".", "happy"); })); });
        }

        void Busy(bool on) { busy = on; F<Border>("PanelLeft").IsEnabled = !on; F<Border>("PanelRight").IsEnabled = !on; F<Border>("PanelMid").IsHitTestVisible = !on; F<Button>("BtnTaskbar").IsEnabled = !on; Counts(); }

        // ------------------------------------------------------------ apply + restore

        readonly Queue<Action> show = new Queue<Action>(); DispatcherTimer pace; Action after;

        /// <summary>plays the cuts one after another so it looks smooth no matter how fast the files change.</summary>
        void Pace(int count)
        {
            show.Clear(); after = null; int total = count, done = 0;
            pace = new DispatcherTimer(DispatcherPriority.Render); pace.Interval = TimeSpan.FromMilliseconds(Math.Max(15, Math.Min(90, 2600 / Math.Max(1, count))));
            pace.Tick += delegate
            {
                if (show.Count > 0) { show.Dequeue()(); done++; Progress(.3 + .7 * done / Math.Max(1, total)); }
                else if (after != null) { pace.Stop(); Action a = after; after = null; Progress(-1); a(); }
            };
            pace.Start();
        }

        void Swap(TileVm t, BitmapSource now)
        {
            ImageSource old = t.Current; t.Current = now; t.ThemedChanged();
            FrameworkElement box = F<ListBox>("TileList").ItemContainerGenerator.ContainerFromItem(t) as FrameworkElement;
            IconTile tile = box == null ? null : Find(box); if (tile != null) tile.PlayCut(old);
        }
        static IconTile Find(DependencyObject o)
        {
            IconTile i = o as IconTile; if (i != null) return i;
            for (int k = 0; k < VisualTreeHelper.GetChildrenCount(o); k++) { i = Find(VisualTreeHelper.GetChild(o, k)); if (i != null) return i; }
            return null;
        }

        void OnSta(Action a) { Thread th = new Thread(delegate() { a(); }); th.IsBackground = true; th.SetApartmentState(ApartmentState.STA); th.Start(); }

        public void Apply()
        {
            if (busy) return;
            if (Library.Boxed && !IgnoreBox) { Talk("can't do it from here, windows would hide the changes. close me and open sayorcons.exe from file explorer.", "worry"); return; }
            Look snap = Merged();
            List<TileVm> pick = tiles.Where(t => t.Ticked && (t.S.Source != null || (snap.TweakFor(t.Name) != null && snap.TweakFor(t.Name).Image != null))).ToList(); if (pick.Count == 0) return;
            applying = look.ToRope();
            Dictionary<string, TileVm> by = pick.ToDictionary(t => t.S.Key); Busy(true); foreach (TileVm t in pick) t.ShowReal = true;
            Talk("okie, making " + pick.Count + (pick.Count == 1 ? " icon" : " icons") + "! if windows asks for permission, that's for the shortcuts every user shares.", "open"); Progress(0); Pace(pick.Count);
            ConcurrentDictionary<string, BitmapSource> pics = new ConcurrentDictionary<string, BitmapSource>(); int made = 0;
            OnSta(delegate
            {
                Result res = null; string error = null; ConcurrentDictionary<string, string> skipped = new ConcurrentDictionary<string, string>();
                try
                {
                    ConcurrentDictionary<string, byte[]> icos = new ConcurrentDictionary<string, byte[]>();
                    Parallel.ForEach(pick, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) }, t =>
                    {
                        try
                        {
                            IconTweak w = snap.TweakFor(t.Name); Look on = Worn(snap, w); Logo l = LogoFor(t, on, w); icos[t.S.Key] = Renderer.RenderIco(l, on, Back(on));
                            pics[t.S.Key] = Imaging.ToBitmap(Renderer.Render(l, on, Back(on), 128, false));
                        }
                        catch (Exception e) { skipped[t.Name] = e.Message; }
                        int m = Interlocked.Increment(ref made); Dispatcher.BeginInvoke(new Action(delegate { if (show.Count == 0) Progress(.3 * m / pick.Count); }));
                    });
                    res = lib.Apply(pick.Where(t => icos.ContainsKey(t.S.Key)).Select(t => new KeyValuePair<Shortcut, byte[]>(t.S, icos[t.S.Key])).ToList(), delegate(string key, bool ok)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate { TileVm t = by[key]; show.Enqueue(delegate { if (ok) Swap(t, pics[key]); }); }));
                    });
                    foreach (KeyValuePair<string, string> k in skipped) res.Failed[k.Key] = k.Value;
                }
                catch (Exception e) { error = e.Message; }
                Dispatcher.BeginInvoke(new Action(delegate { after = delegate { Finish(res, error, pick, true); }; }));
            });
        }

        public void Restore()
        {
            if (busy) return;
            if (Library.Boxed && !IgnoreBox) { Talk("can't do it from here, windows would hide the changes. close me and open sayorcons.exe from file explorer.", "worry"); return; }
            List<TileVm> pick = tiles.Where(t => t.Ticked && t.S.Themed).ToList(), all = tiles.Where(t => t.S.Themed).ToList();
            if (all.Count == 0) { Talk("everything's already normal!", "happy"); return; }
            if (pick.Count == 0) Ask("none of the ticked ones are changed. put all " + all.Count + " originals back?", "put all back", "nah", delegate { Undress(all); }, null);
            else Undress(pick);
        }

        void Undress(List<TileVm> pick)
        {
            Dictionary<string, TileVm> by = pick.ToDictionary(t => t.S.Key); Busy(true); foreach (TileVm t in pick) t.ShowReal = true;
            Talk("putting " + pick.Count + (pick.Count == 1 ? " original" : " originals") + " back...", "open"); Pace(pick.Count);
            OnSta(delegate
            {
                Result res = null; string error = null;
                try { res = lib.Restore(pick.Select(t => t.S).ToList(), delegate(string key, bool ok) { Dispatcher.BeginInvoke(new Action(delegate { TileVm t = by[key]; show.Enqueue(delegate { if (ok) Swap(t, t.Original); }); })); }); }
                catch (Exception e) { error = e.Message; }
                Dispatcher.BeginInvoke(new Action(delegate { after = delegate { Finish(res, error, pick, false); }; }));
            });
        }

        /// <summary>lets go of big pictures nobody is looking at.</summary>
        void Tidy()
        {
            HashSet<TileVm> keep = new HashSet<TileVm>(shown);
            foreach (TileVm t in tiles) if (!keep.Contains(t)) lock (t) { t.Logo = null; t.LogoKey = null; }
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate { System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(); }));
        }

        void Finish(Result r, string error, List<TileVm> pick, bool on)
        {
            Tidy();
            Busy(false); foreach (TileVm t in pick) t.ThemedChanged(); Counts(); Remember();
            if (on) foreach (TileVm t in pick) if (r != null && r.Done.Contains(t.S.Key)) t.ShowReal = false;
            Chibi c = F<Chibi>("Chibi");
            if (error != null) { Oops(error); return; }
            try { if (on && r.Done.Count > 0) File.WriteAllText(AppliedFile, applying); else if (!on && !tiles.Any(t => t.S.Themed)) File.Delete(AppliedFile); OwnIcon(); } catch (Exception) { }
            if (on) MoveOpen();
            string head = on ? "yayyy, " + r.Done.Count + (r.Done.Count == 1 ? " icon" : " icons") + " changed!" : "all good, " + r.Done.Count + (r.Done.Count == 1 ? " original's" : " originals are") + " back.";
            if (r.Failed.Count > 0)
            {
                string names = string.Join(", ", r.Failed.Keys.Take(3)) + (r.Failed.Count > 3 ? " +" + (r.Failed.Count - 3) + " more" : "");
                Talk((r.Done.Count > 0 ? head + " but s" : "uh oh, s") + "omething went wrong with " + names + (r.AdminRefused ? ", those need the permission popup." : ": " + r.Failed.Values.First()), "worry");
            }
            else { Talk(head + (on ? " u can put the originals back anytime." : ""), "happy"); c.Hop(4); }
            if (pick.Any(t => t.S.Group == Library.Taskbar && r.Done.Contains(t.S.Key))) AskTaskbar("the taskbar keeps its old pics till explorer restarts. do it now? open folder windows will close, nothing else does.");
        }

        /// <summary>store apps that are open switch to their new look right away.</summary>
        void MoveOpen() { List<string> links = tiles.Where(t => t.S.Themed).Select(t => t.S.Path).ToList(); OnSta(delegate { try { Taskbar.MoveOpen(links); } catch (Exception) { } }); }

        void AskTaskbar(string text)
        {
            Ask(text, "refresh it", "later", delegate
            {
                Busy(true); Talk("one sec, the taskbar's gonna blink...", "open");
                OnSta(delegate { string e = null; try { Library.RestartExplorer(); } catch (Exception x) { e = x.Message; } Dispatcher.BeginInvoke(new Action(delegate { Busy(false); Talk(e == null ? "taskbar's fresh! if one still has its old pic, unpin it and pin it again." : "uh oh, something went wrong: " + e, e == null ? "happy" : "worry"); })); });
            }, null);
        }

        void Remember()
        {
            try
            {
                lib.Data.Ticked = tiles.Where(t => t.Ticked).Select(t => t.S.Key).ToList(); lib.Data.Unticked = tiles.Where(t => !t.Ticked).Select(t => t.S.Key).ToList(); lib.Save();
                File.WriteAllText(LastFile, look.ToRope()); Look m = new Look(); m.Icons = mine; File.WriteAllText(MineFile, m.ToRope());
            }
            catch (Exception) { }
        }
    }

    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--set-icons") { try { return Library.RunElevated(args[1]); } catch (Exception) { return -1; } }
            if (args.Length == 2 && args[0] == "--open") { try { return Taskbar.Open(args[1]); } catch (Exception) { return -1; } }
            bool first; Mutex one = new Mutex(true, "sayorcons-is-open", out first);
            if (!first) { MessageBox.Show("sayorcons is already open!", "sayorcons"); return 0; }
            Application app = new Application();
            app.DispatcherUnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e)
            {
                try { File.AppendAllText(Path.Combine(Library.DefaultRoot, "errors.txt"), DateTime.Now + "\r\n" + e.Exception + "\r\n\r\n"); } catch (Exception) { }
                e.Handled = true; MainWindow open = app.MainWindow as MainWindow;
                if (open != null && open.IsLoaded) open.Oops(e.Exception.Message); else MessageBox.Show("uh oh, something went wrong: " + e.Exception.Message, "sayorcons");
            };
            Library lib = new Library(Library.DefaultRoot); lib.Places = Library.RealPlaces();
            try { lib.CleanUp(); } catch (Exception) { }
            MainWindow w = new MainWindow(lib);
            string rope = args.FirstOrDefault(a => a.EndsWith(".rope", StringComparison.OrdinalIgnoreCase) && File.Exists(a));
            if (rope != null) w.Loaded += delegate { w.AddRope(rope); };
            app.Run(w); GC.KeepAlive(one);
            return 0;
        }
    }
}
