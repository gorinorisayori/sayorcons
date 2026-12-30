using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Reflection; using System.Windows; using System.Windows.Controls; using System.Windows.Controls.Primitives; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading; using Sayorcons;
/// <summary>opens the real window on COPIES of the shortcuts, clicks through it and saves pictures. never touches the real ones.</summary>
static class Shots {
  static MainWindow w; static string outDir, tmpDir; static int fails;
  static FrameworkElement Ui { get { return (FrameworkElement)w.Content; } }
  static T F<T>(string n) where T : class { return Ui.FindName(n) as T; }
  static void Wait(int ms) { DispatcherFrame f = new DispatcherFrame(); DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Background); t.Interval = TimeSpan.FromMilliseconds(ms); t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
  static void Snap(string name) { double k = 1.25; RenderTargetBitmap b = new RenderTargetBitmap((int)(Ui.ActualWidth * k), (int)(Ui.ActualHeight * k), 96 * k, 96 * k, PixelFormats.Pbgra32); b.Render(Ui); PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream s = File.Create(Path.Combine(outDir, name + ".png"))) e.Save(s); Console.WriteLine("pic " + name); }
  static void Click(string n) { F<Button>(n).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Wait(120); }
  static void Check(bool ok, string s) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + s); if (!ok) fails++; }
  static object Get(string n) { return typeof(MainWindow).GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w); }
  static object Call(string n, params object[] a) { return typeof(MainWindow).GetMethod(n, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).Invoke(w, a); }
  static void Until(Func<bool> f, int max) { for (int i = 0; i < max / 50 && !f(); i++) Wait(50); }
  static string Said { get { return F<TextBlock>("Talk").Text; } }

  // if sayorcons already restyled the real one, test with the original it kept
  static string Untouched(string f) { string o = Path.Combine(Library.DefaultRoot, "originals", Library.KeyOf(f) + Path.GetExtension(f).ToLowerInvariant()); return File.Exists(o) ? o : f; }

  [STAThread] static int Main(string[] a) {
    outDir = a[1]; Directory.CreateDirectory(outDir); string tmp = a[0]; if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
    Library lib = new Library(Path.Combine(tmp, "data")); lib.AllowAdmin = false; int i = 0;
    if (a.Length > 3) lib.Places.Add(new KeyValuePair<string, string>(Library.Desktop, a[3])); else
    foreach (KeyValuePair<string, string> p in Library.RealPlaces()) { string d = Path.Combine(tmp, "place" + i++); Directory.CreateDirectory(d); if (Directory.Exists(p.Value)) foreach (string f in Directory.GetFiles(p.Value, "*", Library.Deep(p) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)) if (Library.IsShortcut(f)) File.Copy(Untouched(f), Path.Combine(d, Path.GetFileName(f)), true); lib.Places.Add(new KeyValuePair<string, string>(p.Key, d)); }
    Application app = new Application(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
    w = new MainWindow(lib); w.IgnoreBox = true; w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -6000; w.Top = 0; w.Width = 1320; w.Height = 850; w.Show(); tmpDir = tmp;
    Until(delegate { return (bool)Get("loaded"); }, 15000); Wait(1200);
    ((Dictionary<string, RadioButton>)Get("tabs"))["desktop"].IsChecked = true; Wait(900);
    ShotsSteps.Run(a.Length > 2 ? a[2] : "");
    w.Close(); Console.WriteLine(fails == 0 ? "ALL GOOD" : fails + " FAILED"); return fails;
  }
  static class ShotsSteps {
    static string only; static bool Want(string n) { return only == "" || only.Split(',').Contains(n); }
    static Look L { get { return (Look)Get("look"); } }
    static Dictionary<string, IconTweak> Mine { get { return (Dictionary<string, IconTweak>)Get("mine"); } }
    static List<TileVm> Tiles { get { return (List<TileVm>)Get("tiles"); } }
    static void Tab(string t) { ((Dictionary<string, RadioButton>)Get("tabs"))[t].IsChecked = true; Wait(300); }
    static void Wear(string preset) { Call("SetLook", Look.Presets().First(p => p.Name == preset), true); Wait(900); }
    static TileVm Pick(int n) { ListBox l = F<ListBox>("TileList"); return Pick(l.Items.Cast<TileVm>().Where(x => x.Note.Length == 0).ElementAt(n)); }
    static TileVm Pick(TileVm t) { ListBox l = F<ListBox>("TileList"); l.SelectedItem = t; l.ScrollIntoView(t); Wait(500); return t; }
    static void Press(ButtonBase b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Wait(200); }
    static void Layer(int i) { F<ListBox>("LayerList").SelectedIndex = i; Wait(200); }
    static object In(object o, string f) { return o.GetType().GetField(f, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(o); }
    static void Do(object o, string m) { o.GetType().GetMethod(m, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null).Invoke(o, null); Wait(250); }
    static float Sum(float[] m) { float s = 0; foreach (float v in m) s += v; return s; }
    static IEnumerable<DependencyObject> Kids(DependencyObject o) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { DependencyObject k = VisualTreeHelper.GetChild(o, i); yield return k; foreach (DependencyObject d in Kids(k)) yield return d; } }
    static bool Idle() { return !(bool)Get("busy"); }

    /// <summary>records the icon area while it runs and saves it as a looping gif.</summary>
    static void Film(string name, int frames, int gap, Action start) {
      FrameworkElement stage = F<Border>("Stage"); List<BitmapSource> film = new List<BitmapSource>(); double k = .8; start();
      for (int i = 0; i < frames; i++) { RenderTargetBitmap b = new RenderTargetBitmap((int)(Ui.ActualWidth * k), (int)(Ui.ActualHeight * k), 96 * k, 96 * k, PixelFormats.Pbgra32); b.Render(Ui); Rect r = stage.TransformToAncestor(Ui).TransformBounds(new Rect(0, 0, stage.ActualWidth, Math.Min(stage.ActualHeight, 404))); film.Add(new CroppedBitmap(b, new Int32Rect((int)(r.X * k) + 1, (int)(r.Y * k) + 1, (int)(r.Width * k) - 2, (int)(r.Height * k) - 2))); Wait(gap); }
      using (FileStream f = File.Create(Path.Combine(outDir, name + ".gif"))) {
        for (int i = 0; i < film.Count; i++) {
          GifBitmapEncoder e = new GifBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(film[i])); MemoryStream m = new MemoryStream(); e.Save(m); byte[] d = m.ToArray(); int p = 13, tab = (d[10] & 0x80) != 0 ? 3 << ((d[10] & 7) + 1) : 0; byte[] pal = new byte[tab]; Array.Copy(d, 13, pal, 0, tab); p += tab;
          if (i == 0) { byte[] head = new byte[13]; Array.Copy(d, head, 13); head[10] = 0x70; head[11] = head[12] = 0; f.Write(head, 0, 13); f.Write(new byte[] { 0x21, 0xFF, 11, 78, 69, 84, 83, 67, 65, 80, 69, 50, 46, 48, 3, 1, 0, 0, 0 }, 0, 19); }
          while (d[p] == 0x21) { p += 2; while (d[p] != 0) p += d[p] + 1; p++; }
          int delay = i == film.Count - 1 ? 220 : i == 0 ? 90 : 7; f.Write(new byte[] { 0x21, 0xF9, 4, 4, (byte)delay, (byte)(delay >> 8), 0, 0 }, 0, 8);
          bool own = (d[p + 9] & 0x80) != 0; byte[] desc = new byte[10]; Array.Copy(d, p, desc, 0, 10); p += 10; if (own) { tab = 3 << ((desc[9] & 7) + 1); pal = new byte[tab]; Array.Copy(d, p, pal, 0, tab); p += tab; } int bits = 0; while (3 << (bits + 1) < tab) bits++; desc[9] = (byte)(0x80 | bits); f.Write(desc, 0, 10); f.Write(pal, 0, tab);
          int q = p + 1; while (d[q] != 0) q += d[q] + 1; f.Write(d, p, q - p + 1); }
        f.WriteByte(0x3B); }
      Console.WriteLine("gif " + name + " " + film.Count + " frames"); }

    public static void Run(string which) {
      only = which;
      bool readme = which == "readme"; if (readme) {
        Wear("pink glass"); Snap("pink-glass"); Film("cut", 46, 45, delegate { Click("BtnApply"); }); Until(Idle, 20000); if (F<Grid>("Ask").IsVisible) Click("AskNo"); Click("BtnRestore"); Until(Idle, 20000); Wait(500);
        TileVm r = F<ListBox>("TileList").Items.Cast<TileVm>().First(x => x.Name == "registry"); Pick(r); Do(w, "FixCut"); CutEditor c = F<CutEditor>("Brush"); c.Mode(false); Do(c, "Push"); c.Stroke(new Point(40, 180), new Point(120, 225)); Do(c, "Draw"); Do(c, "Preview"); Snap("brush"); c.Close(); only = "shop"; }
      if (Want("window")) { Snap("window"); foreach (string p in new[] { "pink glass", "liquid glass", "blossom", "just the logo" }) { Wear(p); Snap("style-" + p.Replace(' ', '-')); } Wear("midnight"); }
      if (Want("error")) {
        string bad = Path.Combine(tmpDir, "broken.rope"); File.WriteAllText(bad, "{ not a rope at all"); string before = L.ToRope();
        w.AddRope(bad); Wait(1500); Check(F<Chibi>("Chibi").Grumpy && Said.Contains("something went wrong") && Said.Contains(".rope isn't valid"), "bad .rope: grumpy sayori says \"" + Said + "\""); Check(L.ToRope() == before, "style unchanged by a bad .rope"); Snap("error");
        Call("Talk", "okie!", "open"); Wait(200); Check(!F<Chibi>("Chibi").Grumpy, "goes back to happy after"); }
      if (Want("layers")) {
        Pick(2); Layer(1); L.LogoOutline = 4; L.LogoRotate = -12; L.LogoGlow = 60; Call("Changed"); Call("Refresh"); Wait(900); Snap("layer-logo");
        Layer(0); L.TintStrength = 35; L.Sparkles = 90; L.Scanlines = 40; Call("Changed"); Call("Refresh"); Wait(900); Snap("layer-tint");
        Button eye = Kids(F<ListBox>("LayerList")).OfType<Button>().First(); Press(eye); Check(!L.FxOn, "eye hides the tint layer"); Press(eye); Check(L.FxOn, "eye shows it again"); Wait(700);
        for (int k = 0; k < 6; k++) Click("BtnUndo"); Check(L.LogoOutline == 0 && L.TintStrength == 0 && L.Sparkles == 0, "undo goes all the way back"); Layer(2); }
      if (Want("brush")) {
        Wear("pink glass"); TileVm t = Pick(F<ListBox>("TileList").Items.Cast<TileVm>().First(x => x.Note.StartsWith("couldn't split"))); Wait(400); Check(t.Note.Length > 0, t.Name + " is flagged before"); Do(w, "FixCut"); CutEditor b = F<CutEditor>("Brush"); Check(b.IsVisible, "brush editor opens");
        ((RadioButton[])In(b, "starts"))[1].IsChecked = true; Wait(300); Snap("brush-1-auto-cut"); float a0 = Sum((float[])In(b, "mask"));
        b.Mode(true); Do(b, "Push"); b.Stroke(new Point(40, 45), new Point(70, 60)); Do(b, "Draw"); float a1 = Sum((float[])In(b, "mask")); Check(a1 > a0 + 200, "restore brush brings pixels back (" + (int)a0 + " -> " + (int)a1 + ")");
        b.Mode(false); Do(b, "Push"); b.Stroke(new Point(110, 180), new Point(130, 190)); Do(b, "Draw"); float a2 = Sum((float[])In(b, "mask")); Check(a2 < a1 - 200, "erase brush removes pixels (-> " + (int)a2 + ")");
        Do(b, "Undo"); Check(Math.Abs(Sum((float[])In(b, "mask")) - a1) < 1, "undo takes back one stroke"); Do(b, "Preview"); Snap("brush-2-painted");
        Do(b, "Finish"); Wait(900); Check(!b.IsVisible && Mine[t.Name].Mask != null, "done saves the mask"); Check(t.Note.Length == 0, "flag is gone after fixing it"); Snap("brush-3-done");
        Do(w, "FixCut"); Check(Math.Abs(Sum((float[])In(b, "mask")) - a1) < a1 * .02, "opening it again keeps what u painted"); b.Close(); Click("BtnUndo"); Wait(500); Check(!Mine.ContainsKey(t.Name) || Mine[t.Name].Mask == null, "undo works on the cut too"); Wear("midnight"); }
      if (Want("own")) {
        TileVm t = Pick(2); CheckBox c = (CheckBox)Get("ownStyle"); c.IsChecked = true; Press(c); Check(Mine[t.Name].Own != null, "one icon gets its own style"); Wear("sayori"); Check(L.Name == "midnight" || L.Shape == "rounded" && L.Color1 != Mine[t.Name].Own.Color1, "only that one changed"); Wait(400); Snap("own-style");
        Pick(1); Check(F<TextBlock>("EditWhat").Text.Contains("every"), "other icons still edit the shared style"); }
      if (Want("big")) {
        Panel shapes = ((IList<Panel>)Get("pages"))[2]; Slider size = shapes.Children.OfType<Grid>().SelectMany(g => g.Children.OfType<Slider>()).First(s => System.Windows.Automation.AutomationProperties.GetName(s) == "size"); TextBlock warn = shapes.Children.OfType<TextBlock>().First(t => t.Text.Contains("120%"));
        size.Value = 120; Wait(200); bool calm = warn.Visibility == Visibility.Collapsed; size.Value = 135; Wait(600); Check(calm && warn.Visibility == Visibility.Visible && L.PlateSize == 135, "icons go past 100, warning shows only after 120"); size.BringIntoView(); Wait(400); Snap("big"); Wear("sayori"); Wait(300); Check(warn.Visibility == Visibility.Collapsed, "warning goes away with a normal style"); }
      if (Want("ropes")) {
        Click("BtnSave"); F<TextBox>("ShareName").Text = "test vibes"; F<TextBox>("ShareBy").Text = "sayori"; F<TextBox>("ShareAbout").Text = "a lil test"; Wait(300); Snap("rope-save"); Click("ShareKeep"); Wait(900);
        ListBox rl = F<ListBox>("RopeList"); Check(rl.Items.Count == 1, "rope is in the collection"); Snap("rope-collection"); string file = ((RopeVm)rl.Items[0]).File; Look back = Look.FromRope(File.ReadAllText(file)); Check(back.Name == "test vibes" && back.Author == "sayori" && back.Preview != null, "name, creator and preview pic are inside it");
        Wear("natsuki"); w.AddRope(file); Wait(800); Check(rl.Items.Count == 1 && L.Name == "test vibes", "adding it again switches to it, no copies"); }
      if (Want("apply")) {
        ImageSource plainIcon = w.Icon; Func<ImageSource, string> look1 = x => { BitmapSource b = new FormatConvertedBitmap((BitmapSource)x, PixelFormats.Bgra32, null, 0); byte[] px = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(px, b.PixelWidth * 4, 0); return b.PixelWidth + ":" + px.Sum(v => (long)v); };
        Wear("frosted"); string[] files = Tiles.Where(t => t.Ticked).Select(t => t.S.Path).ToArray(); Dictionary<string, string> was = files.ToDictionary(f => f, f => Convert.ToBase64String(File.ReadAllBytes(f))); Stopwatch sw = Stopwatch.StartNew();
        Click("BtnApply"); Until(delegate { return Tiles.Count(t => t.S.Themed) >= 9; }, 20000); Wait(180); Snap("apply-cutting"); Until(Idle, 60000); Wait(900); Console.WriteLine("      apply took " + sw.ElapsedMilliseconds + " ms for " + files.Length + ", memory now " + Process.GetCurrentProcess().WorkingSet64 / 1048576 + " mb"); Console.WriteLine("      she says: " + Said); Snap("apply-done");
        Check(Tiles.Where(t => t.Ticked).All(t => t.S.Themed), "every ticked icon got changed"); Check(files.All(f => Convert.ToBase64String(File.ReadAllBytes(f)) != was[f]), "all " + files.Length + " files changed"); string dressed = look1(w.Icon); Check(dressed != look1(plainIcon), "sayorcons' own icon matches the style");
        if (F<Grid>("Ask").IsVisible) Click("AskNo");
        Click("BtnRestore"); Until(Idle, 60000); Wait(900); Console.WriteLine("      she says: " + Said); Check(files.All(f => Convert.ToBase64String(File.ReadAllBytes(f)) == was[f]), "put originals back: every file is byte for byte the same as before"); Check(look1(w.Icon) != dressed, "and its own icon goes back too"); if (F<Grid>("Ask").IsVisible) Click("AskNo"); Snap("restored"); Console.WriteLine("      memory after tidying " + Process.GetCurrentProcess().WorkingSet64 / 1048576 + " mb"); }
      if (which == "online") { Click("BtnShop"); Until(delegate { return !(bool)Get("shopping"); }, 30000); Wait(600); List<ShopVm> real = (List<ShopVm>)Get("goods"); int here = Directory.GetFiles(Path.GetFullPath(Path.Combine(outDir, "..", "..", "workshop")), "*.rope").Length; Console.WriteLine("      " + F<TextBlock>("ShopInfo").Text); Check(real.Count >= here && real.Any(g => g.Featured), "the real workshop on github opens (" + real.Count + " styles)"); Snap("workshop-online"); return; }
      if (Want("shop")) {
        string root = Path.GetFullPath(Path.Combine(outDir, "..", "..", "workshop")); List<string> asked = new List<string>(); Func<string, int, byte[]> real = Workshop.Fetch;
        Workshop.Fetch = delegate(string u, int max) { throw new System.Net.WebException("no internet"); }; Click("BtnShop"); Until(delegate { return !(bool)Get("shopping"); }, 5000); Wait(1200); Check(F<Chibi>("Chibi").Grumpy && Said.Contains("couldn't reach the workshop"), "offline: \"" + Said + "\"");
        List<string> extra = new List<string>(); string[] files = Directory.GetFiles(root, "*.rope"); byte[] junk = System.Text.Encoding.UTF8.GetBytes("{ nope");
        Func<string, byte[], string> row = delegate(string n, byte[] b) { return "{\"path\":\"workshop/" + n + "\",\"type\":\"blob\",\"sha\":\"" + Workshop.GitSha(b) + "\",\"size\":" + b.Length + "}"; };
        string tree = "{\"tree\":[" + string.Join(",", files.Select(f => row(Path.GetFileName(f), File.ReadAllBytes(f)))) + "," + row("featured.txt", junk) + (readme ? "]}" : "," + row("broken.rope", junk) + ",{\"path\":\"workshop/huge.rope\",\"type\":\"blob\",\"sha\":\"" + Workshop.GitSha(junk) + "\",\"size\":99999999},{\"path\":\"workshop/swapped.rope\",\"type\":\"blob\",\"sha\":\"" + new string('a', 40) + "\",\"size\":6}]}");
        Workshop.Fetch = delegate(string u, int max) { lock (asked) asked.Add(u); if (u.StartsWith("https://api.github.com/")) return System.Text.Encoding.UTF8.GetBytes(tree); string n = Uri.UnescapeDataString(u.Substring(u.LastIndexOf('/') + 1)); string f = Path.Combine(root, n); return File.Exists(f) ? File.ReadAllBytes(f) : junk; };
        Click("ShopReload"); Until(delegate { return !(bool)Get("shopping"); }, 8000); Wait(500); List<ShopVm> goods = (List<ShopVm>)Get("goods"); Check(goods.Count == files.Length, "all " + files.Length + " good styles show up"); Check(readme || F<TextBlock>("ShopInfo").Text.Contains("skipped 3"), "broken, huge and swapped files are skipped: \"" + F<TextBlock>("ShopInfo").Text + "\""); Check(goods.Any(g => g.Featured), "featured ones are on top"); Snap("workshop");
        asked.Clear(); Click("ShopReload"); Until(delegate { return !(bool)Get("shopping"); }, 8000); Wait(300); Check(!asked.Any(u => files.Any(f => u.EndsWith(Uri.EscapeDataString(Path.GetFileName(f))))), "second visit doesn't download them again");
        F<TextBox>("ShopSearch").Text = goods[0].Look.Name; Wait(200); Check(F<ItemsControl>("ShopTop").Items.Count + F<ItemsControl>("ShopAll").Items.Count >= 1, "search finds it"); F<TextBox>("ShopSearch").Text = ""; Wait(200);
        ShopVm one = goods.First(g => g.Featured); Press(Kids(F<ItemsControl>("ShopTop")).OfType<Button>().First(b => b.DataContext == one)); Wait(900); Check(L.Name == one.Look.Name && one.Got && F<ListBox>("RopeList").Items.Count == 1 && !F<Grid>("Shop").IsVisible, "get it: saved to my ropes and put on"); Snap("workshop-got");
        Click("BtnSave"); Snap("export"); Click("ShareUp"); Check(F<Grid>("Ask").IsVisible, "sharing asks first"); Snap("workshop-share"); Click("AskNo"); Workshop.Fetch = real; }
      if (Want("apps")) {
        Tab("taskbar"); Until(delegate { return ((List<AppVm>)Get("all")).Count > 0; }, 8000); Wait(300); List<AppVm> gone = (List<AppVm>)Get("all"); Console.WriteLine("      on the taskbar with no shortcut: " + gone.Count + " (" + gone.Count(a => a.Id != null) + " store, " + gone.Count(a => a.Exe != null) + " exe)"); bool shows = F<Border>("Missing").Visibility == Visibility.Visible; Snap("taskbar-missing"); Tab("desktop"); Check(shows == (gone.Count > 0) && F<Border>("Missing").Visibility == Visibility.Collapsed, "taskbar tab says which apps have no shortcut, other tabs don't");
        object kept0 = Get("all"); FieldInfo all0 = typeof(MainWindow).GetField("all", BindingFlags.NonPublic | BindingFlags.Instance); Tab("taskbar"); Wait(1500); all0.SetValue(w, new List<AppVm> { new AppVm { Name = "Claude", Old = true } }); typeof(MainWindow).GetMethod("ShowMissing", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(w, null); Wait(300);
        Check(F<TextBlock>("MissingText").Text.Contains("still pinned the normal way") && !F<Button>("BtnMissing").IsVisible, "says when an app still needs its pin swapped"); Snap("taskbar-swap"); all0.SetValue(w, kept0); Tab("desktop");
        Click("BtnAdd"); Until(delegate { return !(bool)Get("listing"); }, 25000); Wait(500); List<AppVm> found = (List<AppVm>)Get("apps"); Check(found.Count > 0, "lists store apps (" + found.Count + ")"); Check(!F<Button>("AppsAdd").IsEnabled, "nothing ticked, nothing to add");
        int can = found.Count(a => !a.Got); Click("AppsTick"); Wait(300); Snap("apps"); Check(found.All(a => a.Got || a.Ticked) && (string)F<Button>("AppsTick").Content == "untick all" && (string)F<Button>("AppsAdd").Content == "add " + can + " apps", "tick all ticks every app (" + can + ")");
        AppVm pick = found.First(x => !x.Got && x.Id != null); string desk = ((KeyValuePair<string, string>)((Library)Get("lib")).Places.First(p => p.Key == Library.Desktop)).Value, link = Path.Combine(desk, pick.Name + ".lnk"); int links0 = Directory.GetFiles(desk, "*.lnk").Length; if (can > 10) { Click("AppsAdd"); Check(F<Grid>("Ask").IsVisible && Directory.GetFiles(desk, "*.lnk").Length == links0, "asks before making a lot of shortcuts"); Snap("apps-ask"); Click("AskNo"); }
        Click("AppsTick"); Check(!found.Any(a => a.Ticked), "untick all works"); F<TextBox>("AppsSearch").Text = pick.Name; Wait(300); Click("AppsTick"); int some = found.Count(a => a.Ticked); Check(pick.Ticked && some < can, "tick all only ticks what u searched for (" + some + ")"); foreach (AppVm a in found) a.Ticked = a == pick;
        Click("AppsAdd"); Until(delegate { return !(bool)Get("adding"); }, 20000); Check(File.Exists(link) && pick.Got && Directory.GetFiles(desk, "*.lnk").Length == links0 + 1 && !F<Grid>("Apps").IsVisible, "makes a shortcut for " + pick.Name + " on the (fake) desktop"); Until(delegate { return !Tiles.Any(t => t.S.Path == link && t.S.Source == null) && Tiles.Any(t => t.S.Path == link); }, 20000); Wait(900);
        TileVm mine = Tiles.FirstOrDefault(t => t.S.Path == link); Check(mine != null && mine.S.Source != null, "it shows up in the list with its icon"); if (mine != null) { byte[] was = File.ReadAllBytes(link); var r = ((Library)Get("lib")).Apply(new[] { new KeyValuePair<Shortcut, byte[]>(mine.S, Renderer.RenderIco(mine.Logo ?? Logo.From(mine.S.Source, "auto", 50, true), Look.Presets()[1], null)) }, null); bool on = ((Library)Get("lib")).IsOurs(ShortcutFile.GetIcon(link).File); ((Library)Get("lib")).Restore(new[] { mine.S }, null); Check(on && was.SequenceEqual(File.ReadAllBytes(link)), "it takes a new icon and goes back"); } Snap("apps-added"); }
      if (Want("pin")) {
        Tab("taskbar"); Wait(600); Library lb = (Library)Get("lib"); string bar = lb.Places.First(p => p.Key == Library.Taskbar).Value, from = Tiles.First(t => t.S.Group == Library.Desktop && t.S.Path.EndsWith(".lnk")).S.Path, pin = Path.Combine(bar, "just pinned.lnk"); int n0 = Tiles.Count; File.Copy(from, pin, true);
        Until(delegate { return Tiles.Any(t => t.S.Path == pin && t.S.Source != null); }, 12000); Check(Tiles.Count == n0 + 1, "a new pin shows up while the window's open"); Snap("pinned"); File.Delete(pin); Until(delegate { return !Tiles.Any(t => t.S.Path == pin); }, 12000); Check(Tiles.Count == n0, "and it's gone when it's unpinned"); }
      if (Want("exe")) {
        string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe"), desk5 = ((Library)Get("lib")).Places.First(p => p.Key == Library.Desktop).Value; int had = Directory.GetFiles(desk5, "*.lnk").Length; w.Dropped(new[] { exe });
        Until(delegate { return Tiles.Any(t => string.Equals(ShortcutFile.GetTarget(t.S.Path), exe, StringComparison.OrdinalIgnoreCase) && t.S.Path.StartsWith(desk5) && t.S.Source != null); }, 20000); Wait(900); Console.WriteLine("      she says: " + Said); Check(Directory.GetFiles(desk5, "*.lnk").Length == had + 1, "dropping an .exe makes a shortcut and lists it"); Snap("exe-added"); }
      if (Want("small")) { w.Width = 1080; w.Height = 690; Wait(700); Snap("smallest"); }
    } }
}
