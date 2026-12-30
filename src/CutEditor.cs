using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Sayorcons
{
    /// <summary>
    /// canva-style background remover touch-up: paint parts of the picture back in or rub out leftovers.
    /// works on one icon, on a copy, and only hands the result back when you hit done.
    /// </summary>
    public sealed class CutEditor : Grid
    {
        const double View = 440;
        Img source, whole, kept; float[] mask; float[] start;
        string cut; double strength; bool pictures;
        Func<Img, string, Img> preview; Action<string, byte[]> done;
        readonly Stack<float[]> undo = new Stack<float[]>();

        readonly Grid board = new Grid(); readonly Image pic = new Image(), after = new Image(); readonly Ellipse ring = new Ellipse();
        readonly Slider size, soft, power, reach; readonly TextBlock hint = new TextBlock(); readonly OutlinedText title = new OutlinedText();
        readonly RadioButton[] modes, tools, starts; readonly CheckBox ghost = new CheckBox(); readonly Button undoBtn;
        readonly FrameworkElement brushRows, areaRow;
        readonly DispatcherTimer later = new DispatcherTimer(); bool quiet; Point last;

        public bool Restoring { get { return modes[0].IsChecked == true; } }

        public CutEditor()
        {
            Background = Ui.B("#99FFC9E3"); Visibility = Visibility.Collapsed;
            Border shell = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(20) };
            shell.CornerRadius = new CornerRadius(18); shell.Background = Ui.B("#F5FFF3F9"); shell.BorderBrush = Ui.B("#FFBDE1"); shell.BorderThickness = new Thickness(4);
            StackPanel cols = new StackPanel { Orientation = Orientation.Horizontal }; shell.Child = cols; Children.Add(shell);

            // the canvas
            DrawingBrush check = new DrawingBrush { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 20, 20), ViewportUnits = BrushMappingMode.Absolute };
            DrawingGroup dg = new DrawingGroup();
            dg.Children.Add(new GeometryDrawing(Ui.B("#FFFFFF"), null, new RectangleGeometry(new Rect(0, 0, 20, 20))));
            dg.Children.Add(new GeometryDrawing(Ui.B("#F3DCE8"), null, Geometry.Parse("M0,0 H10 V10 H0 Z M10,10 H20 V20 H10 Z"))); check.Drawing = dg;
            board.Width = View; board.Height = View; board.Background = check; board.ClipToBounds = true; board.Cursor = Cursors.None;
            pic.HorizontalAlignment = HorizontalAlignment.Center; pic.VerticalAlignment = VerticalAlignment.Center; pic.Stretch = Stretch.Fill; board.Children.Add(pic);
            Canvas over = new Canvas { IsHitTestVisible = false }; ring.StrokeThickness = 2; ring.Visibility = Visibility.Hidden; over.Children.Add(ring); board.Children.Add(over);
            cols.Children.Add(new Border { BorderBrush = Ui.B("#FFBDE1"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(4), Child = board });

            // the tools
            StackPanel p = new StackPanel { Width = 252, Margin = new Thickness(20, 0, 0, 0) }; cols.Children.Add(p);
            title.Size = 21; title.Thickness = 3.2; title.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(title);
            hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(2, 6, 0, 8); hint.Foreground = Ui.B("#80496A"); hint.MinHeight = 34; p.Children.Add(hint);
            modes = Pills(p, "cutmode", new string[] { "bring back", "erase" }, delegate { Hint(); });
            tools = Pills(p, "cuttool", new string[] { "brush", "whole area" }, delegate { Hint(); });
            StackPanel br = new StackPanel(); p.Children.Add(br); brushRows = br;
            size = Knob(br, "brush size", 2, 90, 26); soft = Knob(br, "softness", 0, 100, 30); power = Knob(br, "strength", 5, 100, 100);
            StackPanel ar = new StackPanel(); p.Children.Add(ar); areaRow = ar; reach = Knob(ar, "color range", 2, 60, 18);
            ghost.Content = "show the removed parts faded"; ghost.IsChecked = true; ghost.Margin = new Thickness(0, 6, 0, 8); ghost.Click += delegate { Draw(); }; p.Children.Add(ghost);
            p.Children.Add(new TextBlock { Text = "start from", Margin = new Thickness(2, 0, 0, 2) });
            starts = Pills(p, "cutstart", new string[] { "auto", "cut it", "leave whole" }, delegate { if (!quiet) StartFrom(starts[1].IsChecked == true ? "cut" : starts[2].IsChecked == true ? "keep" : "auto"); });

            Border stage = new Border { Background = Ui.B("#1A1A1A"), CornerRadius = new CornerRadius(12), Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Left, Child = after, Padding = new Thickness(8) };
            Grid row = new Grid { Margin = new Thickness(0, 10, 0, 12) }; row.Children.Add(stage);
            StackPanel side = new StackPanel { Margin = new Thickness(108, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; row.Children.Add(side); p.Children.Add(row);
            undoBtn = new Button { Content = "undo" }; undoBtn.Click += delegate { Undo(); }; side.Children.Add(undoBtn);
            Button again = new Button { Content = "start over", Margin = new Thickness(0, 6, 0, 0) }; again.Click += delegate { Push(); mask = (float[])start.Clone(); Draw(); Soon(); }; side.Children.Add(again);

            StackPanel end = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(end);
            Button ok = new Button { Content = "done", MinWidth = 120 }; ok.SetResourceReference(StyleProperty, "Big"); ok.Click += delegate { Finish(); }; end.Children.Add(ok);
            Button no = new Button { Content = "nah", MinWidth = 80, Margin = new Thickness(10, 0, 0, 0) }; no.Click += delegate { Close(); }; end.Children.Add(no);

            board.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                Push(); last = Spot(e);
                if (tools[1].IsChecked == true) { Area(last); Draw(); Soon(); return; }
                board.CaptureMouse(); Stroke(last, last); Draw(); Soon();
            };
            board.MouseMove += delegate(object o, MouseEventArgs e) { Ring(e.GetPosition(board)); if (!board.IsMouseCaptured) return; Point q = Spot(e); Stroke(last, q); last = q; Draw(); Soon(); };
            board.MouseLeftButtonUp += delegate { board.ReleaseMouseCapture(); };
            board.MouseLeave += delegate { ring.Visibility = Visibility.Hidden; };
            board.MouseWheel += delegate(object o, MouseWheelEventArgs e) { size.Value += Math.Sign(e.Delta) * 3; Ring(e.GetPosition(board)); e.Handled = true; };
            later.Interval = TimeSpan.FromMilliseconds(90); later.Tick += delegate { later.Stop(); Preview(); };
        }

        RadioButton[] Pills(Panel host, string group, string[] names, Action click)
        {
            StackPanel s = new StackPanel { Orientation = Orientation.Horizontal }; RadioButton[] r = new RadioButton[names.Length];
            for (int i = 0; i < names.Length; i++) { r[i] = new RadioButton { Content = names[i], GroupName = group, IsChecked = i == 0 }; r[i].Checked += delegate { click(); }; s.Children.Add(r[i]); }
            host.Children.Add(new Border { CornerRadius = new CornerRadius(11), Background = Ui.B("#FFE3F0"), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), Child = s });
            return r;
        }

        static Slider Knob(Panel host, string label, double min, double max, double val)
        {
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            g.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            Slider s = new Slider { Minimum = min, Maximum = max, Value = val }; System.Windows.Automation.AutomationProperties.SetName(s, label); SetColumn(s, 1); g.Children.Add(s);
            TextBlock n = new TextBlock { Text = val.ToString("0"), TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center }; SetColumn(n, 2); g.Children.Add(n);
            s.ValueChanged += delegate { n.Text = s.Value.ToString("0"); }; host.Children.Add(g); return s;
        }

        void Hint()
        {
            if (tools == null || tools[1] == null || areaRow == null) return;
            bool area = tools[1].IsChecked == true, back = Restoring;
            brushRows.Visibility = area ? Visibility.Collapsed : Visibility.Visible; areaRow.Visibility = area ? Visibility.Visible : Visibility.Collapsed;
            hint.Text = area ? (back ? "click a faded spot to bring that whole color area back." : "click a leftover spot to remove that whole color area.")
                             : (back ? "paint over the faded parts to bring them back." : "paint over anything that should go.");
        }

        /// <summary>preview paints the icon with a mask, done gets (cut mode, mask png or null when nothing was painted).</summary>
        public void Open(string name, Img src, string cutMode, double cutStrength, bool pics, byte[] oldMask, Func<Img, string, Img> show, Action<string, byte[]> finished)
        {
            source = src; strength = cutStrength; pictures = pics; preview = show; done = finished; title.Text = "fix " + (name.Length > 16 ? name.Substring(0, 15) + "..." : name).ToLowerInvariant();
            undo.Clear(); quiet = true; starts[cutMode == "cut" ? 1 : cutMode == "keep" ? 2 : 0].IsChecked = true; quiet = false;
            StartFrom(cutMode); undo.Clear();
            if (oldMask != null) { Img m = Imaging.Decode(oldMask, 512); if (m.W != whole.W || m.H != whole.H) m = m.Resize(whole.W, whole.H); for (int i = 0; i < mask.Length; i++) mask[i] = m.D[i * 4 + 3]; }
            Hint(); Visibility = Visibility.Visible; Draw(); Preview(); Focusable = true; Focus();
        }

        void StartFrom(string mode)
        {
            if (mask != null && whole != null) Push();
            cut = mode; Logo.Cut(source, cut, strength, pictures, out whole, out kept);
            start = new float[whole.W * whole.H]; for (int i = 0; i < start.Length; i++) start[i] = kept.D[i * 4 + 3];
            mask = (float[])start.Clone();
            double k = View / 256; pic.Width = whole.W * k; pic.Height = whole.H * k;
            if (IsVisible) { Draw(); Soon(); }
        }

        void Push() { undo.Push((float[])mask.Clone()); undoBtn.IsEnabled = true; }
        public void Undo() { if (undo.Count == 0) return; float[] m = undo.Pop(); if (m.Length == mask.Length) mask = m; undoBtn.IsEnabled = undo.Count > 0; Draw(); Soon(); }
        public void Nudge(int d) { size.Value += d; }
        public void Mode(bool back) { modes[back ? 0 : 1].IsChecked = true; }
        public void Close() { Visibility = Visibility.Collapsed; later.Stop(); board.ReleaseMouseCapture(); mask = null; undo.Clear(); }

        void Finish()
        {
            bool same = true; for (int i = 0; i < mask.Length && same; i++) same = Math.Abs(mask[i] - start[i]) < .004f;
            byte[] png = same ? null : Imaging.Png(MaskPic()); string c = cut; Action<string, byte[]> d = done; Close(); d(c, png);
        }

        Img MaskPic() { Img m = new Img(whole.W, whole.H); for (int i = 0; i < mask.Length; i++) for (int c = 0; c < 4; c++) m.D[i * 4 + c] = mask[i]; return m; }

        Point Spot(MouseEventArgs e) { Point q = e.GetPosition(pic); return new Point(q.X * 256 / View, q.Y * 256 / View); }

        void Ring(Point q)
        {
            bool area = tools[1].IsChecked == true; double d = area ? 12 : size.Value * View / 256; ring.Width = ring.Height = d; Canvas.SetLeft(ring, q.X - d / 2); Canvas.SetTop(ring, q.Y - d / 2);
            ring.Stroke = Ui.B(Restoring ? "#2B76BD" : "#C92F45"); ring.Fill = Ui.B(Restoring ? "#332B76BD" : "#33C92F45"); ring.Visibility = Visibility.Visible;
        }

        /// <summary>one brush move, in picture pixels.</summary>
        public void Stroke(Point a, Point b)
        {
            double r = size.Value / 2, len = (b - a).Length; int steps = Math.Max(1, (int)Math.Ceiling(len / Math.Max(.7, r / 4)));
            float sf = (float)soft.Value / 100, pw = (float)power.Value / 100; bool back = Restoring; int w = whole.W, h = whole.H;
            for (int s = 0; s <= steps; s++)
            {
                double cx = a.X + (b.X - a.X) * s / steps, cy = a.Y + (b.Y - a.Y) * s / steps;
                for (int y = Math.Max(0, (int)(cy - r - 1)); y <= Math.Min(h - 1, (int)(cy + r + 1)); y++)
                    for (int x = Math.Max(0, (int)(cx - r - 1)); x <= Math.Min(w - 1, (int)(cx + r + 1)); x++)
                    {
                        double d = Math.Sqrt((x + .5 - cx) * (x + .5 - cx) + (y + .5 - cy) * (y + .5 - cy));
                        float f = 1 - Mathf.Smooth((float)(r * (1 - sf)) - .7f, (float)r + .7f, (float)d); if (f > 0) Dab(y * w + x, f * pw, back);
                    }
            }
        }

        void Dab(int i, float f, bool back) { float full = whole.D[i * 4 + 3]; mask[i] = back ? Math.Max(mask[i], Math.Min(full, f)) : Math.Min(mask[i], 1 - f); }

        /// <summary>everything connected to the clicked spot with a similar colour.</summary>
        public void Area(Point q)
        {
            int w = whole.W, h = whole.H, sx = (int)q.X, sy = (int)q.Y; if (sx < 0 || sy < 0 || sx >= w || sy >= h) return;
            float lim = (float)reach.Value / 100; int s = sy * w + sx; Img hit = new Img(w, h); Stack<int> st = new Stack<int>(); bool[] seen = new bool[w * h]; st.Push(s); seen[s] = true;
            float[] c = Col(s);
            while (st.Count > 0)
            {
                int i = st.Pop(), x = i % w, y = i / w; hit.D[i * 4 + 3] = 1;
                for (int k = 0; k < 4; k++)
                {
                    int xx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), yy = y + (k == 2 ? 1 : k == 3 ? -1 : 0); if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                    int j = yy * w + xx; if (seen[j]) continue; float[] n = Col(j);
                    float d = 0; for (int e = 0; e < 4; e++) d += (n[e] - c[e]) * (n[e] - c[e]);
                    if (Math.Sqrt(d / 1.6) <= lim) { seen[j] = true; st.Push(j); }
                }
            }
            Img softHit = hit.Blur(1); bool back = Restoring;
            for (int i = 0; i < mask.Length; i++) { float f = Math.Max(hit.D[i * 4 + 3], Mathf.Clamp01(softHit.D[i * 4 + 3] * 1.6f)); if (f > .02f) Dab(i, f, back); }
        }
        float[] Col(int i) { float a = Math.Max(.02f, whole.D[i * 4 + 3]); return new float[] { whole.D[i * 4] / a, whole.D[i * 4 + 1] / a, whole.D[i * 4 + 2] / a, whole.D[i * 4 + 3] }; }

        void Draw()
        {
            if (mask == null) return;
            Img m = Logo.Painted(whole, kept, MaskPic()); float g = ghost.IsChecked == true ? .24f : 0;
            if (g > 0) for (int i = 0; i < m.D.Length; i += 4) { float k = 1 - m.D[i + 3]; for (int c = 0; c < 4; c++) m.D[i + c] += whole.D[i + c] * g * k; }
            pic.Source = Imaging.ToBitmap(m);
        }

        void Soon() { if (!later.IsEnabled) later.Start(); }
        void Preview() { if (mask == null) return; try { after.Source = Imaging.ToBitmap(preview(MaskPic(), cut)); } catch (Exception) { } }
    }
}
