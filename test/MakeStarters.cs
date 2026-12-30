using System; using System.IO; using System.Collections.Generic; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging; using Sayorcons;
/// <summary>makes the starter styles in workshop/ (previews use drawn shapes, nobody's real icons).</summary>
static class MakeStarters
{
    static Logo Glyph(string path, string color, string line)
    {
        DrawingVisual v = new DrawingVisual(); Geometry g = Geometry.Parse(path);
        using (DrawingContext dc = v.RenderOpen()) dc.DrawGeometry(Ui.B(color), line == null ? null : new Pen(Ui.B(line), 6) { LineJoin = PenLineJoin.Round }, g);
        RenderTargetBitmap b = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32); b.Render(v); return Logo.From(Imaging.FromBitmap(b), "keep", 0, false);
    }
    static Look P(string from, string name, string about, Action<Look> edit) { Look l = null; foreach (Look p in Look.Presets()) if (p.Name == from) l = p.Clone(); l.Name = name; l.About = about; l.Author = "sayorcons"; edit(l); return l; }

    [STAThread] static void Main(string[] a)
    {
        Bow bow = new Bow(); bow.Measure(new Size(60, 44)); bow.Arrange(new Rect(0, 0, 60, 44)); RenderTargetBitmap rt = new RenderTargetBitmap(256, 188, 96 * 256 / 60.0, 96 * 256 / 60.0, PixelFormats.Pbgra32); rt.Render(bow);
        Logo[] pics = { Logo.From(Imaging.FromBitmap(rt), "keep", 0, false), Glyph("M128,226 C40,160 20,116 30,78 C44,30 102,30 128,76 C154,30 212,30 226,78 C236,116 216,160 128,226 Z", "#FF6FA8", null), Glyph("M128,20 L160,92 L238,100 L180,152 L196,230 L128,190 L60,230 L76,152 L18,100 L96,92 Z", "#FFD45E", "#E8A33A") };
        List<Look> all = new List<Look> {
            P("pink glass", "cloud 9", "soft pink glass with lil sparkles", l => { l.Shape = "squircle"; l.Sparkles = 70; l.GlassBlur = 80; l.Color2 = "#FFFFFF"; }),
            P("midnight", "just monika", "dark green with scanlines. just monika.", l => { l.Color1 = "#14281F"; l.Color2 = "#050B08"; l.Scanlines = 55; l.LogoGlow = 55; l.LogoGlowColor = "#3FE08A"; l.Vignette = 45; l.BorderColor = "#3FE08A"; l.BorderWidth = 1.5; l.BorderOpacity = 70; }),
            P("sayori", "rainy day", "blue and a bit gloomy, with waves", l => { l.Color1 = "#7EA6D9"; l.Color2 = "#33507F"; l.Pattern = "waves"; l.PatternColor = "#FFFFFF"; l.PatternOpacity = 22; l.LogoMode = "flat"; l.LogoColor1 = "#FFFFFF"; l.BorderColor = "#C9DEFF"; }),
            P("red bow", "bow hearts", "red hearts on every icon", l => { l.Pattern = "hearts"; l.PatternColor = "#FFFFFF"; l.PatternOpacity = 25; l.LogoShadow = 80; }),
            P("frosted", "ghost", "barely there frosted glass", l => { l.PlateOpacity = 18; l.Glass = 60; l.LogoMode = "flat"; l.LogoColor1 = "#FFFFFF"; l.LayerLogo = 88; }),
            P("midnight", "cookie jar", "warm cookies with cream logos", l => { l.Shape = "cookie"; l.Color1 = "#E0A56B"; l.Color2 = "#A8673A"; l.LogoMode = "flat"; l.LogoColor1 = "#FFF4DE"; l.Pattern = "dots"; l.PatternColor = "#6B3A1E"; l.PatternOpacity = 35; l.Grain = 25; }),
            P("vaporwave", "act 2", "something feels off with this one", l => { l.Hue = 40; l.Grain = 60; l.Scanlines = 80; l.Contrast = 125; }),
            P("liquid glass", "star candy", "liquid glass stars", l => { l.Shape = "star"; l.Color1 = "#FFE08A"; l.Color2 = "#FF9AC6"; l.PlateOpacity = 60; l.Sparkles = 50; l.LogoSize = 62; }) };
        foreach (Look l in all)
        {
            Img r = new Img(396, 128); for (int i = 0; i < 3; i++) { Img m = Renderer.Render(pics[i], l, null, 128, false); for (int y = 0; y < 128; y++) Array.Copy(m.D, y * 512, r.D, (y * 396 + i * 134) * 4, 512); }
            l.Preview = Imaging.Png(r); File.WriteAllText(Path.Combine(a[0], l.Name + ".rope"), l.ToRope());
        }
        File.WriteAllText(Path.Combine(a[0], "featured.txt"), "cloud 9.rope\njust monika.rope\n"); Console.WriteLine(all.Count + " styles");
    }
}
