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
        List<string> exp = Library.RealPlaces().Where(p => p.Key == Library.Taskbar).Select(p => Path.Combine(p.Value, "File Explorer.lnk")).Where(File.Exists).ToList(); if (exp.Count > 0) File.Copy(exp[0], Path.Combine(bar, "File Explorer.lnk"));
        Library lp = new Library(Path.Combine(tmp, "data pins")); lp.AllowAdmin = false; lp.Places.Add(new KeyValuePair<string, string>(Library.Taskbar, bar)); lp.Places.Add(new KeyValuePair<string, string>(Library.Taskbar, deep));
        List<Shortcut> pinned = lp.Scan(); Shortcut h = pinned.FirstOrDefault(s => s.Path == hid); string was = Sha(hid); Check(h != null && h.Group == Library.Taskbar && !h.Stuck, "finds pins hidden one folder deeper");
        if (h != null) { lp.LoadSource(h); lp.Apply(new[] { new KeyValuePair<Shortcut, byte[]>(h, Renderer.RenderIco(Logo.From(h.Source, "auto", 50, true), new Look(), null)) }, null); bool on = lp.IsOurs(ShortcutFile.GetIcon(hid).File) && ShortcutFile.GetTarget(hid) == ShortcutFile.GetTarget(src); lp.Restore(new[] { h }, null); Check(on && Sha(hid) == was, "hidden pins change and go back byte for byte"); }
        if (exp.Count > 0) Check(pinned.Any(s => s.Stuck && s.Name == "File Explorer"), "knows file explorer's taskbar icon is stuck");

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
        Look bad = Look.FromRope("{\"style\":{\"corner\":99999,\"plateSize\":\"abc\",\"color1\":\"red\",\"shape\":\"banana\",\"angle\":-5,\"backImage\":\"zzz\"},\"icons\":{\"a\":5}}");
        Check(bad.Corner == 100 && bad.PlateSize == 90 && bad.Color1 == "#34343B" && bad.Shape == "rounded" && bad.Angle == 0 && bad.BackImage == null, "a broken .rope gets cleaned up instead of crashing");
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
