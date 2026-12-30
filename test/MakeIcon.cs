using System; using System.Collections.Generic; using System.IO; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging; using Sayorcons;
/// <summary>draws the app's own icon with the app's own engine.</summary>
static class MakeIcon {
  [STAThread] static void Main(string[] a) {
    Bow b = new Bow(); b.Measure(new Size(60, 44)); b.Arrange(new Rect(0, 0, 60, 44));
    RenderTargetBitmap rt = new RenderTargetBitmap(256, 188, 96 * 256 / 60.0, 96 * 256 / 60.0, PixelFormats.Pbgra32); rt.Render(b);
    Look l = Look.Presets().Find(p => p.Name == "sayori"); l.LogoSize = 74; l.PlateSize = 94;
    File.WriteAllBytes(a[0], Renderer.RenderIco(Logo.From(Imaging.FromBitmap(rt), "keep", 0, false), l, null));
  } }
