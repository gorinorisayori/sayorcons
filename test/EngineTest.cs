using System.Text;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Sayorcons;

/// <summary>runs on COPIES of the real shortcuts in a temp folder. never writes to the desktop, taskbar or start menu.</summary>
static class EngineTest
{
    static int fails;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) fails++; }
    static string Sha(string f) { using (SHA1 h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(f))); }

    // if sayorcons already restyled the real one, test with the original it kept
    static string Untouched(string f) { string o = Path.Combine(Library.DefaultRoot, "originals", Library.KeyOf(f) + Path.GetExtension(f).ToLowerInvariant()); return File.Exists(o) ? o : f; }

    [STAThread]
    static int Main(string[] a)
    {
        string tmp = a[0];
        if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
        string fake = Path.Combine(tmp, "fake desktop"), data = Path.Combine(tmp, "data");
        Directory.CreateDirectory(fake);
        int skipped = 0;
        foreach (KeyValuePair<string, string> pl in Library.RealPlaces())
            if (Directory.Exists(pl.Value)) foreach (string f in Directory.GetFiles(pl.Value, "*", Library.Deep(pl) ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly))
                if (Library.IsShortcut(f)) { string to = Path.Combine(fake, Path.GetFileName(f)); if (File.Exists(to)) skipped++; else File.Copy(Untouched(f), to); }

        Library lib = new Library(data); lib.AllowAdmin = false;
        lib.Places.Add(new KeyValuePair<string, string>(Library.Desktop, fake));
        List<Shortcut> all = lib.Scan();
        foreach (Shortcut s in all) lib.LoadSource(s);
        Console.WriteLine(all.Count + " shortcut copies (" + skipped + " same-name ones skipped)");
        foreach (Shortcut s in all.Where(x => x.Source == null)) Console.WriteLine("  no picture for: " + s.Name);
        List<Shortcut> use = all.Where(x => x.Source != null).ToList();
        Check(use.Count > all.Count * .95, "nearly every shortcut has a readable icon (" + use.Count + "/" + all.Count + ")");

        Dictionary<string, string> sha = use.ToDictionary(s => s.Key, s => Sha(s.Path)), target = use.ToDictionary(s => s.Key, s => ShortcutFile.GetTarget(s.Path));

        // a drawn folder isn't a poster: the cut has to leave it whole
        Img folder = IconReader.Extract(Environment.ExpandEnvironmentVariables(@"%windir%\explorer.exe"), 0);
        Check(folder != null && !Logo.From(folder, "auto", new Look().CutOut, true).WasCut, "the file explorer folder doesn't get cut up");

        // pins that hide one folder deeper, like steam's
        string pins = Path.Combine(tmp, "User Pinned"), bar = Path.Combine(pins, "TaskBar"), deep = Path.Combine(pins, Library.HiddenPins); Directory.CreateDirectory(bar); Directory.CreateDirectory(Path.Combine(deep, "d1"));
        string src = use.First(s => s.Path.EndsWith(".lnk") && File.Exists(ShortcutFile.GetTarget(s.Path) ?? "")).Path, hid = Path.Combine(deep, "d1", "hidden.lnk"); File.Copy(src, hid);
        Library lp = new Library(Path.Combine(tmp, "data pins")); lp.AllowAdmin = false; lp.Places.Add(new KeyValuePair<string, string>(Library.Taskbar, bar)); lp.Places.Add(new KeyValuePair<string, string>(Library.Taskbar, deep));
        List<Shortcut> pinned = lp.Scan(); Shortcut h = pinned.FirstOrDefault(s => s.Path == hid); string was = Sha(hid); Check(h != null && h.Group == Library.Taskbar, "finds pins hidden one folder deeper");
        if (h != null) { lp.LoadSource(h); lp.Apply(new[] { new KeyValuePair<Shortcut, byte[]>(h, Renderer.RenderIco(Logo.From(h.Source, "auto", 50, true), new Look(), null)) }, null); bool on = lp.IsOurs(ShortcutFile.GetIcon(hid).File) && ShortcutFile.GetTarget(hid) == ShortcutFile.GetTarget(src); lp.Restore(new[] { h }, null); Check(on && Sha(hid) == was, "hidden pins change and go back byte for byte"); }

        // 1.1 bug: a repinned icon got its restyled picture saved as the original
        {
            Img other = Imaging.Decode(Imaging.Png(use[1].Source), 512);
            string menu3 = Path.Combine(tmp, "menu3"), item3 = Path.Combine(menu3, "app.lnk"), pin3 = Path.Combine(menu3, "pin.lnk"), data3 = Path.Combine(tmp, "data 3"); Directory.CreateDirectory(menu3); File.Copy(src, item3);
            Library old = new Library(data3); old.AllowAdmin = false; old.Places.Add(new KeyValuePair<string, string>(Library.Start, menu3)); Shortcut m3 = old.Scan().First(); old.LoadSource(m3); string plain3 = Convert.ToBase64String(Imaging.Png(m3.Source)), icon3 = ShortcutFile.GetIcon(item3).File;
            byte[] ico3 = Renderer.RenderIco(Logo.From(m3.Source, "auto", 50, true), new Look(), null); old.Apply(new[] { new KeyValuePair<Shortcut, byte[]>(m3, ico3) }, null); File.Copy(item3, pin3); string key3 = Library.KeyOf(pin3), badIco = Path.Combine(data3, "icons", key3 + "-00000000.ico");
            File.Copy(pin3, Path.Combine(data3, "originals", key3 + ".lnk")); File.WriteAllBytes(Path.Combine(data3, "originals", key3 + ".png"), Imaging.Png(other)); File.WriteAllBytes(badIco, ico3); ShortcutFile.SetIcon(pin3, new ShortcutFile.IconRef(badIco, 0)); old.Data.Backups[key3] = new Backup { Path = pin3, OldIcon = "", OurIcon = badIco }; old.Save();
            Library fixedUp = new Library(data3); fixedUp.AllowAdmin = false; fixedUp.Places.Add(new KeyValuePair<string, string>(Library.Start, menu3)); Shortcut p4 = fixedUp.Scan().First(x => x.Path == pin3); fixedUp.LoadSource(p4); bool same = Convert.ToBase64String(Imaging.Png(p4.Source)) == plain3; fixedUp.Restore(new[] { p4 }, null);
            Check(same && ShortcutFile.GetIcon(pin3).File == icon3, "repairs originals that 1.1 saved wrong");
        }

        // steam has two files for one pin: one tile, both change
        {
            string p7 = Path.Combine(tmp, "pins 7"), bar7 = Path.Combine(p7, "TaskBar"), deep7 = Path.Combine(p7, Library.HiddenPins, "d1"); Directory.CreateDirectory(bar7); Directory.CreateDirectory(deep7);
            string a7 = Path.Combine(bar7, "twin.lnk"), b7 = Path.Combine(deep7, "twin.lnk"), c7 = Path.Combine(deep7, "alone.lnk"); File.Copy(src, a7); File.Copy(src, b7); File.Copy(src, c7); string[] all7 = { a7, b7, c7 }; string[] was7 = all7.Select(f => Sha(f)).ToArray();
            Library l7 = new Library(Path.Combine(tmp, "data 7")); l7.AllowAdmin = false; l7.Places.Add(new KeyValuePair<string, string>(Library.Taskbar, bar7)); l7.Places.Add(new KeyValuePair<string, string>(Library.Taskbar, Path.GetDirectoryName(deep7)));
            List<Shortcut> s7 = l7.Scan(); foreach (Shortcut x in s7) l7.LoadSource(x); Check(s7.Count == 2 && s7.First(x => x.Path == a7).Twins.Single().Path == b7, "one pin with two files shows up once");
            List<string> told7 = new List<string>(); Result r7 = l7.Apply(s7.Select(x => new KeyValuePair<Shortcut, byte[]>(x, Renderer.RenderIco(Logo.From(x.Source, "auto", 50, true), new Look(), null))).ToList(), delegate(string k, bool ok) { told7.Add(k); });
            bool on7 = all7.All(f => l7.IsOurs(ShortcutFile.GetIcon(f).File)) && r7.Done.Count == 2 && told7.Count == 2; l7.CleanUp(); on7 = on7 && all7.All(f => File.Exists(ShortcutFile.GetIcon(f).File));
            List<Shortcut> later7 = l7.Scan(); foreach (Shortcut x in later7) l7.LoadSource(x); Result u7 = l7.Restore(later7, null); Check(on7 && u7.Done.Count == 2 && all7.Select(f => Sha(f)).SequenceEqual(was7) && later7.All(x => !x.Themed), "both files change and go back together");
        }

        // what's on the taskbar
        {
            byte[] words = Encoding.Unicode.GetBytes("xx\0Maker.App_abcdefgh12345!Main\0C:\\a_b!c\0Other.Thing_0123456789abc!App.One\0Maker.App_abcdefgh12345!Main\0"); List<string> even = Taskbar.StorePins(words), odd = Taskbar.StorePins(new byte[] { 7 }.Concat(words).ToArray());
            Check(even.SequenceEqual(new[] { "Maker.App_abcdefgh12345!Main", "Other.Thing_0123456789abc!App.One" }) && odd.SequenceEqual(even) && Taskbar.StorePins(null).Count == 0, "reads store apps out of the taskbar's list");
            string[] to = { @"C:\Program Files\Steam\steam.exe", @"C:\Users\x\Chat\Update.exe", @"C:\Windows\explorer.exe" };
            Check(Taskbar.HasShortcut(@"c:\program files\steam\STEAM.exe", to) && Taskbar.HasShortcut(@"C:\Program Files\Steam\bin\web.exe", to) && Taskbar.HasShortcut(@"C:\Users\x\Chat\app-1.2\Chat.exe", to) && !Taskbar.HasShortcut(@"C:\Program Files\Steam\steamapps\common\g\g.exe", to) && !Taskbar.HasShortcut(@"C:\Windows\System32\mspaint.exe", to) && !Taskbar.HasShortcut(@"C:\Users\x\Chat2\a.exe", to), "knows which open apps already have a shortcut");
            System.Windows.Window w6 = new System.Windows.Window { Title = "test", Left = -4000, Top = -4000, Width = 90, Height = 60, ShowActivated = false }; string me6 = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName; bool before6 = Taskbar.OpenApps().Contains(me6, StringComparer.OrdinalIgnoreCase); w6.Show(); IntPtr h6 = new System.Windows.Interop.WindowInteropHelper(w6).Handle; string id6 = ShortcutFile.WindowAppId(h6); ShortcutFile.SetWindowAppId(h6, "sayorcons.test"); Check(id6 != "sayorcons.test" && ShortcutFile.WindowAppId(h6) == "sayorcons.test", "a window can move to another taskbar button"); bool with6 = Taskbar.OpenApps().Contains(me6, StringComparer.OrdinalIgnoreCase); w6.Close();
            Check(!before6 && with6 && !Taskbar.OpenApps().Contains(me6, StringComparer.OrdinalIgnoreCase), "sees an app when it's open and not when it's closed");
        }

        // bigger than the square on purpose
        {
            Func<Look, int, double> inked = (l5, n5) => { Img m5 = Renderer.Render(Logo.From(use[0].Source, "auto", 50, true), l5, null, n5, n5 <= 32); double a5 = 0; for (int i = 3; i < m5.D.Length; i += 4) a5 += m5.D[i]; return a5 / (n5 * n5); };
            Look plain5 = new Look { ShadowOpacity = 0 }, big5 = new Look { ShadowOpacity = 0, PlateSize = 130 }, logo5 = new Look { Shape = "none", ShadowOpacity = 0, LogoSize = 100 }, logoBig5 = new Look { Shape = "none", ShadowOpacity = 0, LogoSize = 140 };
            Check(inked(big5, 256) > inked(plain5, 256) && inked(big5, 32) > inked(plain5, 32) && inked(logoBig5, 128) != inked(logo5, 128) && Look.FromRope(big5.ToRope()).PlateSize == 130, "icons can go past 100% at every size and a .rope remembers it");
            Check(Look.FromRope("{\"version\":1,\"style\":{\"plateSize\":100}}").PlateSize == 100, "old .ropes don't get bigger than full size");
        }

        // shortcuts we make for exes and store apps
        {
            string d4 = Path.Combine(tmp, "desk 4"), root4 = Path.Combine(tmp, "data 4"); Directory.CreateDirectory(d4); string exe4 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe");
            string a4 = StoreApps.MakeExe(exe4, d4), again4 = StoreApps.MakeExe(exe4, d4), other4 = Path.Combine(d4, "x.txt"); File.WriteAllText(other4, "");
            Check(a4 == again4 && Directory.GetFiles(d4, "*.lnk").Length == 1 && string.Equals(ShortcutFile.GetTarget(a4), exe4, StringComparison.OrdinalIgnoreCase), "makes one shortcut for an exe, not two");
            AppVm calc = StoreApps.List(d4).FirstOrDefault(x => x.Id.StartsWith("Microsoft.WindowsCalculator_")); if (calc == null) calc = StoreApps.List(d4).First();
            string s4 = StoreApps.Make(calc, d4, root4); Library l4 = new Library(root4); l4.AllowAdmin = false; l4.Places.Add(new KeyValuePair<string, string>(Library.Desktop, d4)); List<Shortcut> both4 = l4.Scan(); foreach (Shortcut x in both4) l4.LoadSource(x);
            Type st = Type.GetTypeFromProgID("Shell.Application"); dynamic sh4 = Activator.CreateInstance(st); Func<string, string> idOf = f => (string)sh4.NameSpace(d4).ParseName(Path.GetFileName(f)).ExtendedProperty("System.AppUserModel.ID");
            Check(idOf(s4) == Taskbar.IdFor(calc.Id) && idOf(s4) != calc.Id && Taskbar.Opens(s4) == calc.Id && Taskbar.Opens(a4) == null && File.Exists(ShortcutFile.GetTarget(s4)) && ShortcutFile.GetTarget(s4).StartsWith(root4), "store shortcut opens the app through our own taskbar id"); byte[][] was4 = both4.Select(x => File.ReadAllBytes(x.Path)).ToArray();
            double off = 0; Img real4 = IconReader.FromShell("shell:AppsFolder\\" + calc.Id).Resize(64, 64), src4 = both4.First(x => x.Path == s4).Source.Resize(64, 64); for (int i = 0; i < real4.D.Length; i++) off += Math.Abs(real4.D[i] - src4.D[i]); Check(off / real4.D.Length < .02, "and the app's own picture as its original");
            var r4 = l4.Apply(both4.Select(x => new KeyValuePair<Shortcut, byte[]>(x, Renderer.RenderIco(Logo.From(x.Source, "auto", 50, true), new Look(), null))).ToList(), null);
            Check(r4.Done.Count == 2 && both4.All(x => l4.IsOurs(ShortcutFile.GetIcon(x.Path).File)) && idOf(s4) == Taskbar.IdFor(calc.Id), "both take a new icon and the store one keeps its id"); l4.CleanUp(); l4.Restore(both4, null);
            Check(both4.Select((x, i) => File.ReadAllBytes(x.Path).SequenceEqual(was4[i])).All(x => x) && File.Exists(ShortcutFile.GetIcon(s4).File), "and both go back byte for byte");
            string ico4 = ShortcutFile.GetIcon(s4).File; File.Delete(s4); ShortcutFile.Make(s4, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:AppsFolder\\" + calc.Id, new ShortcutFile.IconRef(ico4, 0), calc.Id);
            Shortcut first4 = l4.Scan().First(x => x.Path == s4); l4.LoadSource(first4); l4.Apply(new[] { new KeyValuePair<Shortcut, byte[]>(first4, Renderer.RenderIco(Logo.From(first4.Source, "auto", 50, true), new Look(), null)) }, null); byte[] other = File.ReadAllBytes(a4); StoreApps.KeepUp(l4, l4.Scan());
            bool moved4 = Taskbar.Opens(s4) == calc.Id && idOf(s4) == Taskbar.IdFor(calc.Id) && l4.IsOurs(ShortcutFile.GetIcon(s4).File) && other.SequenceEqual(File.ReadAllBytes(a4)); l4.Restore(new[] { first4 }, null);
            Check(moved4 && Taskbar.Opens(s4) == calc.Id && ShortcutFile.GetIcon(s4).File == ico4, "shortcuts from the first try move over, keep their look, and still go back");
        }

        // the taskbar's own notes, on a copy of this pc's list. nothing gets written
        using (Microsoft.Win32.RegistryKey rk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband"))
        {
            byte[] real = rk == null ? null : rk.GetValue("Favorites") as byte[]; List<string> links = Library.RealPlaces().Where(p => p.Key == Library.Taskbar && Directory.Exists(p.Value)).SelectMany(p => Directory.GetFiles(p.Value, "*.lnk", SearchOption.AllDirectories)).ToList();
            if (real != null && links.Count > 0)
            {
                byte[] a1 = (byte[])real.Clone(); Library.FreshNotes(a1, links); byte[] a2 = (byte[])a1.Clone(); string newer = Path.Combine(tmp, "notes"); Directory.CreateDirectory(newer);
                List<string> moved = links.Select(p => { string to = Path.Combine(newer, Path.GetFileName(p)); File.Copy(p, to, true); File.SetLastWriteTimeUtc(to, new DateTime(2030, 1, 2, 3, 4, 5)); return to; }).Distinct().ToList();
                int hit = Library.FreshNotes(a2, moved), diff = a1.Where((b, q) => b != a2[q]).Count();
                Check(Library.FreshNotes((byte[])a1.Clone(), links) == 0 && hit > 0 && a2.Length == real.Length && diff > 0 && diff <= hit * 8 && Library.FreshNotes(a2, moved) == 0, "freshens the taskbar's notes and touches nothing else (" + hit + " pins, " + diff + " bytes)");
            }
        }
        Look v1 = Look.FromRope("{\"version\":1,\"style\":{\"plateSize\":90}}"), v2 = Look.FromRope(v1.ToRope()); v2.PlateSize = 80; Check(Math.Abs(v1.PlateSize - 100) < .01 && Look.FromRope(v2.ToRope()).PlateSize == 80 && Look.Presets().All(p => p.PlateSize == 100), "icons are full size, old styles too");

        // unpin + pin again: the new pin is a copy of a shortcut we already changed
        string menu = Path.Combine(tmp, "menu"), pin = Path.Combine(bar, "again.lnk"), data2 = Path.Combine(tmp, "data again"); Directory.CreateDirectory(menu); string item = Path.Combine(menu, "app.lnk"); File.Copy(src, item);
        Func<Library> open = delegate { Library lb = new Library(data2); lb.AllowAdmin = false; lb.Places.Add(new KeyValuePair<string, string>(Library.Start, menu)); lb.Places.Add(new KeyValuePair<string, string>(Library.Taskbar, bar)); return lb; };
        Func<Library, string, Shortcut> get = (lb, path) => { Shortcut sc = lb.Scan().First(x => x.Path == path); lb.LoadSource(sc); return sc; };
        Action<Library, Shortcut, string> dress = (lb, sc, look2) => lb.Apply(new[] { new KeyValuePair<Shortcut, byte[]>(sc, Renderer.RenderIco(Logo.From(sc.Source, "auto", 50, true), Look.Presets().First(p => p.Name == look2), null)) }, null);
        Library l1 = open(); Shortcut m1 = get(l1, item); string plain = Convert.ToBase64String(Imaging.Png(m1.Source)), iconWas = ShortcutFile.GetIcon(item).File; dress(l1, m1, "midnight"); File.Copy(item, pin);
        Library l2 = open(); Shortcut p2 = get(l2, pin); Check(p2.Themed && Convert.ToBase64String(Imaging.Png(p2.Source)) == plain, "a repinned icon still knows its real original");
        l2.Restore(new[] { get(l2, item) }, null); dress(l2, p2, "sayori"); Library l3 = open(); Shortcut p3 = get(l3, pin); bool still = p3.Themed; l3.Restore(new[] { p3 }, null);
        Check(still && !l3.IsOurs(ShortcutFile.GetIcon(pin).File) && ShortcutFile.GetIcon(pin).File == iconWas && ShortcutFile.GetTarget(pin) == ShortcutFile.GetTarget(src), "a repinned icon goes back to the real original");

        // apply
        Look look = new Look();
        Func<Look, List<KeyValuePair<Shortcut, byte[]>>> paint = lk => use.AsParallel().Select(s => new KeyValuePair<Shortcut, byte[]>(s, Renderer.RenderIco(Logo.From(s.Source, "auto", lk.CutOut, true), lk, null))).ToList();
        System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
        Result r = lib.Apply(paint(look), null);
        Console.WriteLine("applied in " + sw.ElapsedMilliseconds + " ms");
        foreach (KeyValuePair<string, string> f in r.Failed) Console.WriteLine("  failed " + f.Key + ": " + f.Value);
        Check(r.Done.Count == use.Count, "apply changed all of them (" + r.Done.Count + "/" + use.Count + ")");
        Check(use.All(s => lib.IsOurs(ShortcutFile.GetIcon(s.Path).File) && File.Exists(ShortcutFile.GetIcon(s.Path).File)), "every shortcut points at a real sayorcons .ico");
        Check(use.All(s => ShortcutFile.GetTarget(s.Path) == target[s.Key]), "what each shortcut opens didn't change");

        // windows itself agrees
        Shortcut one = use[0];
        Img shell = IconReader.FromShell(one.Path);
        Img want = Renderer.Render(Logo.From(one.Source, "auto", look.CutOut, true), look, null, 256, false);
        Check(shell != null && Diff(shell, want) < .02, "explorer's own icon loader shows the new picture");
        System.Drawing.Icon ic = new System.Drawing.Icon(ShortcutFile.GetIcon(one.Path).File, 16, 16);
        Check(ic.Width == 16, "the .ico has a proper 16px version");

        // second style on top, then a fresh start of the program
        Look pink = Look.Presets().First(p => p.Name == "sayori");
        r = lib.Apply(paint(pink), null);
        Check(r.Done.Count == use.Count, "a second style goes over the first");
        Library again = new Library(data); again.AllowAdmin = false; again.Places = lib.Places;
        List<Shortcut> all2 = again.Scan();
        foreach (Shortcut s in all2) again.LoadSource(s);
        Shortcut d2 = all2.First(s => s.Key == one.Key);
        Check(d2.Themed && Diff(d2.Source, one.Source) < .01, "after a restart it still knows the original picture, not the themed one");
        again.CleanUp();
        Check(use.All(s => File.Exists(ShortcutFile.GetIcon(s.Path).File)), "clean-up keeps icons that are in use");
        Check(Directory.GetFiles(again.Icons).Length <= use.Count, "clean-up removes the old ones");

        // an app rebuilds its own shortcut
        Shortcut rebuilt = all2.First(s => s.Key == use[1].Key);
        ShortcutFile.SetIcon(rebuilt.Path, new ShortcutFile.IconRef(@"C:\Windows\System32\shell32.dll", 4));
        string rebuiltSha = Sha(rebuilt.Path);

        // restore
        r = again.Restore(all2.Where(s => sha.ContainsKey(s.Key)).ToList(), null);
        foreach (KeyValuePair<string, string> f in r.Failed) Console.WriteLine("  failed " + f.Key + ": " + f.Value);
        List<Shortcut> wrong = use.Where(s => s.Key != rebuilt.Key && Sha(s.Path) != sha[s.Key]).ToList();
        foreach (Shortcut s in wrong) Console.WriteLine("  differs: " + s.Name);
        Check(wrong.Count == 0, "restore gives back the exact original files, byte for byte");
        Check(Sha(rebuilt.Path) == rebuiltSha, "a shortcut its app rebuilt is left alone");
        Check(again.Data.Backups.Count == 0, "nothing left marked as changed");

        // the slower restore path (used for shortcuts that need admin, or whose target moved)
        ShortcutFile.IconRef before = ShortcutFile.GetIcon(use[2].Path);
        string tg = use[2].Path;
        ShortcutFile.SetIcon(tg, new ShortcutFile.IconRef(@"C:\x.ico", 0)); ShortcutFile.SetIcon(tg, before);
        Check(ShortcutFile.GetIcon(tg).File == before.File && Diff(ShortcutFile.LoadIcon(tg), use[2].Source) < .001, "icon-only restore works too");

        // locked file
        using (FileStream lockIt = File.Open(one.Path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            r = again.Apply(paint(look).Where(k => k.Key.Key == one.Key).ToList(), null);
            Check(r.Failed.Count == 1, "a locked shortcut is reported, not hidden");
        }

        // .rope
        pink.Icons["App One"] = new IconTweak { Cut = "keep", Image = Imaging.Png(one.Source) };
        pink.BackImage = Imaging.Png(want); pink.Name = "hi \"there\" \u2122";
        pink.Icons["App Two"] = new IconTweak { Mask = Imaging.Png(want), Own = Look.Presets().First(p => p.Name == "blossom") }; pink.LayerFx = 42; pink.TintMode = "recolor"; pink.LogoRotate = -33;
        string rope = pink.ToRope(); Look rb = Look.FromRope(rope);
        Check(rb.ToRope() == rope && rb.LayerFx == 42 && rb.TintMode == "recolor" && rb.LogoRotate == -33 && rb.Icons["app two"].Mask.SequenceEqual(pink.Icons["App Two"].Mask) && rb.Icons["app two"].Own.Shape == "flower" && Look.FromRope(rope).Name == pink.Name && Look.FromRope(rope).Icons["app one"].Cut == "keep", ".rope saves and loads the same, pictures included");
        Look bad = Look.FromRope("{\"style\":{\"corner\":99999,\"logoSize\":99999,\"plateSize\":\"abc\",\"color1\":\"red\",\"shape\":\"banana\",\"angle\":-5,\"backImage\":\"zzz\"},\"icons\":{\"a\":5}}");
        Check(bad.Corner == 100 && bad.LogoSize == 150 && bad.PlateSize == 100 && bad.Color1 == "#34343B" && bad.Shape == "rounded" && bad.Angle == 0 && bad.BackImage == null, "a broken .rope gets cleaned up instead of crashing");
        foreach (string junk in new string[] { "", "hello", "[]", "{}", "{\"style\":3}" })
        {
            bool threw = false; try { Look.FromRope(junk); } catch (InvalidDataException) { threw = true; }
            Check(threw, "says no to junk: " + (junk == "" ? "(empty)" : junk));
        }

        // painted mask: nothing painted out stays, everything painted back equals the original
        Img whole, kept; Logo.Cut(one.Source, "auto", 50, true, out whole, out kept);
        Img full = new Img(whole.W, whole.H), none = new Img(whole.W, whole.H), half = new Img(whole.W, whole.H); for (int i = 0; i < full.D.Length; i++) { full.D[i] = 1; half.D[i] = (i / 4 % whole.W) < whole.W / 2 ? 1 : 0; }
        Check(Diff(Logo.Painted(whole, kept, full), whole) < .002, "painting everything back gives the original picture"); Check(Logo.Painted(whole, kept, none).D.All(v => v == 0), "erasing everything leaves nothing");
        Img hp = Logo.Painted(whole, kept, half); bool okHalf = true; for (int y = 0; y < whole.H; y++) for (int x = 0; x < whole.W; x++) { float al = hp.D[(y * whole.W + x) * 4 + 3], w0 = whole.D[(y * whole.W + x) * 4 + 3]; if (x < whole.W / 2 ? Math.Abs(al - w0) > .01 : al > .01) okHalf = false; } Check(okHalf, "a half painted mask only brings back that half");
        Logo empty = Logo.From(one.Source, "auto", 50, true, none); Renderer.Render(empty, new Look(), null, 64, false); Check(true, "an icon with everything erased still paints");

        // odd settings never break the painter: every shape x glass x pattern, with all knobs at both ends
        Logo lg = Logo.From(one.Source, "auto", 50, true), art = Logo.From((use.FirstOrDefault(s => Logo.From(s.Source, "keep", 0, false).IsArt) ?? use[3]).Source, "auto", 50, true); List<Look> mix = new List<Look>(); int c0 = 0;
        string[] tints = { "wash", "multiply", "screen", "recolor" };
        foreach (string shape in new string[] { "rounded", "squircle", "circle", "heart", "hexagon", "diamond", "star", "flower", "cookie", "none" })
            foreach (string mat in new string[] { "flat", "frosted", "liquid" })
                foreach (string pat in new string[] { "none", "dots", "hearts", "stripes", "checks", "stars", "waves" })
                    foreach (double v in new double[] { 0, 100 })
                    {
                        bool hi = v > 0; c0++;
                        mix.Add(new Look { Shape = shape, Material = mat, Pattern = pat, Corner = v, Glass = v, GlassBlur = v, GlassShine = v, GlassBend = v, PatternOpacity = v, ShadowSize = v, BorderWidth = v / 10, PlateSize = 50 + v / 2, LogoSize = 25 + v * .85, AppColor = v, LogoMode = hi ? "tint" : "flat", LogoMix = hi ? 60 : 100, LogoRotate = hi ? 180 : -77, LogoX = hi ? 50 : -50, LogoY = hi ? -50 : 50, LogoFlip = hi, LogoAbove = hi, LogoOutline = v / 10, LogoGlow = v, LogoShadow = v, TintMode = tints[c0 % 4], TintStrength = v, Hue = hi ? 180 : -180, FxSaturation = hi ? 200 : 0, Contrast = hi ? 200 : 50, Vignette = v, Grain = v, Scanlines = v, Sparkles = v, BgOn = c0 % 5 != 0, LogoOn = c0 % 7 != 0 });
                    }
        int n = mix.AsParallel().Sum(x => new int[] { 16, 48, 96 }.Sum(size => new Logo[] { lg, art }.Count(l => Renderer.Render(l, x, want, size, size < 33).D.Any(f => float.IsNaN(f) || f < -.001 || f > 1.01))));
        Check(n == 0, "all " + mix.Count + " shape/glass/pattern combos with every knob at both ends paint clean (" + n + " bad)");

        Console.WriteLine(fails == 0 ? "ALL GOOD" : fails + " FAILED");
        return fails;
    }

    static double Diff(Img a, Img b)
    {
        if (a.W != b.W) b = b.Resize(a.W, a.H);
        double s = 0; for (int i = 0; i < a.D.Length; i++) s += Math.Abs(a.D[i] - b.D[i]);
        return s / a.D.Length;
    }
}
