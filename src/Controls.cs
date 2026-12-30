using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Sayorcons
{
    public static class Ui
    {
        public static Brush B(string hex) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
        public static bool Motion { get { return SystemParameters.ClientAreaAnimation; } }
        static readonly FontFamily roundBackup = new FontFamily("Arial Rounded MT Bold, Segoe UI Black, Segoe UI"), textBackup = new FontFamily("Segoe UI Variable Text, Segoe UI");
        /// <summary>Round = titles + big buttons (riffic in ddlc), Text = everything else (aller in ddlc).</summary>
        public static FontFamily Round = roundBackup, Text = textBackup;
        public static bool HasRiffic, HasAller;

        /// <summary>uses the ddlc fonts if they're installed or in one of these folders, else what windows has.</summary>
        public static void FindFonts(params string[] folders)
        {
            FontFamily r = Look4(folders, "riffic"), t = Look4(folders, "aller");
            HasRiffic = r != null; HasAller = t != null; Round = r ?? roundBackup; Text = t ?? textBackup;
        }

        static FontFamily Look4(string[] folders, string word)
        {
            List<FontFamily> all = new List<FontFamily>();
            foreach (string d in folders) try { if (System.IO.Directory.Exists(d)) all.AddRange(Fonts.GetFontFamilies(d.TrimEnd('\\') + "\\")); } catch (Exception) { }
            try { all.AddRange(Fonts.SystemFontFamilies); } catch (Exception) { }
            FontFamily best = null; int len = int.MaxValue;   // shortest name wins: "aller" over "aller light" and "aller display"
            foreach (FontFamily f in all)
            {
                string n = f.Source.Substring(f.Source.LastIndexOf('#') + 1);
                if (n.StartsWith(word, StringComparison.OrdinalIgnoreCase) && n.Length < len) { best = f; len = n.Length; }
            }
            return best;
        }

        public static DoubleAnimation To(double to, int ms, int delay, IEasingFunction ease)
        {
            DoubleAnimation a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms));
            a.BeginTime = TimeSpan.FromMilliseconds(delay); a.EasingFunction = ease;
            return a;
        }

        public static Path Shape(string data, string fill, string stroke, double w)
        {
            Path p = new Path(); p.Data = Geometry.Parse(data);
            if (fill != null) p.Fill = B(fill);
            if (stroke != null) { p.Stroke = B(stroke); p.StrokeThickness = w; p.StrokeLineJoin = PenLineJoin.Round; p.StrokeStartLineCap = p.StrokeEndLineCap = PenLineCap.Round; }
            return p;
        }
    }

    /// <summary>white letters with a fat pink outline, like the ddlc menu.</summary>
    public sealed class OutlinedText : FrameworkElement
    {
        public static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(OutlinedText),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public string Text { get { return (string)GetValue(TextProperty); } set { SetValue(TextProperty, value); } }
        public double Size { get; set; }
        public double Thickness { get; set; }
        static readonly Brush line = Ui.B("#BB5599");
        public OutlinedText() { Size = 16; Thickness = 3; }

        FormattedText Make()
        {
            return new FormattedText(Text ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Round, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), Size, Brushes.White, 1.0);
        }
        protected override Size MeasureOverride(Size a) { FormattedText t = Make(); return new Size(Math.Ceiling(t.WidthIncludingTrailingWhitespace + Thickness * 2), Math.Ceiling(t.Height + Thickness)); }
        protected override void OnRender(DrawingContext dc)
        {
            Geometry g = Make().BuildGeometry(new Point(Thickness, Thickness / 2));
            Pen p = new Pen(line, Thickness * 2); p.LineJoin = PenLineJoin.Round;
            dc.DrawGeometry(null, p, g);
            dc.DrawGeometry(Brushes.White, null, g);
        }
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() { return new TextPeer(this); }
        sealed class TextPeer : System.Windows.Automation.Peers.FrameworkElementAutomationPeer
        {
            public TextPeer(OutlinedText o) : base(o) { }
            protected override string GetNameCore() { return ((OutlinedText)Owner).Text; }
            protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() { return System.Windows.Automation.Peers.AutomationControlType.Text; }
        }
    }

    /// <summary>sayori's red bow. 60 x 44.</summary>
    public sealed class Bow : Canvas
    {
        public Bow()
        {
            Width = 60; Height = 44; IsHitTestVisible = false;
            Children.Add(Ui.Shape("M27,24 C20,30 15,37 13,42 L21,39 L24,43 C27,37 29,31 30,26 Z M33,24 C40,30 45,37 47,42 L39,39 L36,43 C33,37 31,31 30,26 Z", "#B9253A", "#8C1B30", 1.6));
            Children.Add(Ui.Shape("M28,20 C20,8 9,3 4,6 C1,12 1,25 5,31 C12,33 22,28 28,24 Z M32,20 C40,8 51,3 56,6 C59,12 59,25 55,31 C48,33 38,28 32,24 Z", "#E2465A", "#8C1B30", 1.6));
            Children.Add(Ui.Shape("M8,10 C12,10 17,13 20,17 M52,10 C48,10 43,13 40,17", null, "#FF9AA6", 2.2));
            Children.Add(Ui.Shape("M8,27 C13,26 19,24 24,22 M52,27 C47,26 41,24 36,22", null, "#B9253A", 1.8));
            Children.Add(Ui.Shape("M25,17 C25,14 35,14 35,17 L35,26 C35,29 25,29 25,26 Z", "#CF3449", "#8C1B30", 1.6));
        }
    }

    /// <summary>the lil sayori on the text box: happy one normally, grumpy one when something went wrong.</summary>
    public sealed class Chibi : Grid
    {
        readonly Image good = new Image(), bad = new Image();
        readonly TranslateTransform move = new TranslateTransform();

        public Chibi()
        {
            RenderTransform = move; IsHitTestVisible = false;
            foreach (Image i in new Image[] { good, bad })
            {
                i.VerticalAlignment = VerticalAlignment.Bottom; i.Stretch = Stretch.Uniform; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); Children.Add(i);
            }
            good.Source = MainWindow.Picture("sayori.png"); bad.Source = MainWindow.Picture("sayori-error.png");
            System.Windows.Automation.AutomationProperties.SetName(good, "sayori"); System.Windows.Automation.AutomationProperties.SetName(bad, "grumpy sayori");
            Mood("open");
        }

        public bool Grumpy { get { return bad.Visibility == Visibility.Visible; } }

        public void Mood(string m)
        {
            bool worry = m == "worry"; bool was = Grumpy;
            good.Visibility = worry ? Visibility.Hidden : Visibility.Visible; bad.Visibility = worry ? Visibility.Visible : Visibility.Hidden;
            if (worry && !was) Shake();
        }

        /// <summary>the poem-game hop.</summary>
        public void Hop(int times)
        {
            if (!Ui.Motion) return;
            DoubleAnimation a = new DoubleAnimation(0, -13, TimeSpan.FromMilliseconds(130));
            a.AutoReverse = true; a.RepeatBehavior = new RepeatBehavior(times); a.EasingFunction = new QuadraticEase(); a.FillBehavior = FillBehavior.Stop;
            move.BeginAnimation(TranslateTransform.YProperty, a);
        }

        void Shake()
        {
            if (!Ui.Motion) return;
            DoubleAnimationUsingKeyFrames a = new DoubleAnimationUsingKeyFrames(); a.FillBehavior = FillBehavior.Stop; int t = 0;
            foreach (double x in new double[] { 0, -7, 7, -5, 5, -2, 0 }) { a.KeyFrames.Add(new LinearDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(t)))); t += 55; }
            move.BeginAnimation(TranslateTransform.XProperty, a);
        }
    }

    /// <summary>wrap panel whose columns always fill the whole width.</summary>
    public sealed class FillWrap : WrapPanel
    {
        public double Least { get; set; }
        public FillWrap() { Least = 112; }
        protected override Size MeasureOverride(Size a)
        {
            if (!double.IsInfinity(a.Width) && a.Width > 0) { double w = Math.Floor(a.Width / Math.Max(1, Math.Floor(a.Width / Least))); if (ItemWidth != w) ItemWidth = w; }
            return base.MeasureOverride(a);
        }
    }

    /// <summary>one shortcut on screen.</summary>
    public sealed class TileVm : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        void Say(string n) { PropertyChangedEventHandler h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }

        public Shortcut S;
        public Logo Logo; public string LogoKey;
        public int PaintedFor = -1;             // which edit the preview belongs to
        BitmapSource original, current, preview; bool ticked;

        public string Name { get { return S.Name; } }
        public bool Ticked { get { return ticked; } set { if (ticked == value) return; ticked = value; real = false; Say("Ticked"); Say("Shown"); } }
        public BitmapSource Original { get { return original; } set { original = value; Say("Shown"); } }
        /// <summary>what's really on the shortcut right now.</summary>
        public BitmapSource Current { get { return current; } set { current = value; Say("Shown"); } }
        public BitmapSource Preview { get { return preview; } set { preview = value; Say("Shown"); } }
        public BitmapSource Shown { get { return ticked && !real ? (preview ?? current ?? original) : (current ?? original); } }
        bool real; string note = "";
        /// <summary>show what's really on the shortcut even though it's ticked (while applying, or right after a restore).</summary>
        public bool ShowReal { get { return real; } set { if (real == value) return; real = value; Say("Shown"); } }
        public string Note { get { return note; } set { if (note == value) return; note = value; Say("Note"); Say("Flag"); } }
        public Visibility Flag { get { return note.Length > 0 ? Visibility.Visible : Visibility.Hidden; } }
        public Visibility Heart { get { return S.Themed ? Visibility.Visible : Visibility.Hidden; } }
        public void ThemedChanged() { Say("Heart"); }
    }

    public sealed class IconTile : Grid
    {
        const double S = 64;
        readonly Image now = new Image(), a = new Image(), b = new Image();
        readonly Line slash = new Line();

        public IconTile()
        {
            Width = 104; Height = 116; Background = Brushes.Transparent;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(82) }); RowDefinitions.Add(new RowDefinition());
            Grid pic = new Grid(); pic.Width = S; pic.Height = S; pic.VerticalAlignment = VerticalAlignment.Bottom; Children.Add(pic);
            now.SetBinding(Image.SourceProperty, new Binding("Shown"));
            now.RenderTransformOrigin = new Point(.5, .5); now.RenderTransform = new ScaleTransform();
            pic.Children.Add(now);
            a.Clip = Geometry.Parse("M-40,-40 L104,-40 L104,8 L-40,56 Z"); b.Clip = Geometry.Parse("M-40,56 L104,8 L104,110 L-40,110 Z");
            foreach (Image i in new Image[] { a, b })
            {
                i.Visibility = Visibility.Hidden; i.RenderTransformOrigin = new Point(.5, .5);
                i.RenderTransform = new TransformGroup { Children = { new RotateTransform(), new TranslateTransform() } };
                pic.Children.Add(i);
            }
            slash.X1 = -12; slash.Y1 = 47; slash.X2 = 76; slash.Y2 = 17; slash.Stroke = Brushes.White; slash.StrokeThickness = 3; slash.StrokeStartLineCap = slash.StrokeEndLineCap = PenLineCap.Round;
            slash.StrokeDashArray = new DoubleCollection(new double[] { 31, 31 }); slash.StrokeDashOffset = 31; slash.Visibility = Visibility.Hidden;
            pic.Children.Add(slash);
            foreach (UIElement e in pic.Children) RenderOptions.SetBitmapScalingMode(e, BitmapScalingMode.HighQuality);

            CheckBox tick = new CheckBox(); tick.HorizontalAlignment = HorizontalAlignment.Left; tick.VerticalAlignment = VerticalAlignment.Top; tick.Margin = new Thickness(5, 5, 0, 0); tick.Focusable = false;
            tick.SetBinding(ToggleButton.IsCheckedProperty, new Binding("Ticked") { Mode = BindingMode.TwoWay });
            Children.Add(tick);

            Path heart = Ui.Shape("M10,18 C4,13 1,9.5 1,6 C1,3 3.2,1 5.7,1 C7.6,1 9.1,2 10,3.6 C10.9,2 12.4,1 14.3,1 C16.8,1 19,3 19,6 C19,9.5 16,13 10,18 Z", "#E2465A", "#FFFFFF", 1.5);
            heart.Width = 15; heart.Height = 14; heart.Stretch = Stretch.Uniform; heart.HorizontalAlignment = HorizontalAlignment.Right; heart.VerticalAlignment = VerticalAlignment.Top; heart.Margin = new Thickness(0, 7, 7, 0);
            heart.ToolTip = "this one's wearing a sayorcons icon rn";
            heart.SetBinding(VisibilityProperty, new Binding("Heart")); Children.Add(heart);

            Border flag = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Ui.B("#FFD66B"), BorderBrush = Brushes.White, BorderThickness = new Thickness(1.5), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 13, -3) };
            flag.Child = new TextBlock { Text = "!", FontWeight = FontWeights.Bold, FontSize = 12, Foreground = Ui.B("#5A3E08"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -1.5, 0, 0) };
            flag.SetBinding(VisibilityProperty, new Binding("Flag")); flag.SetBinding(ToolTipProperty, new Binding("Note")); Children.Add(flag);

            TextBlock t = new TextBlock(); t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.FontSize = 12; t.LineHeight = 14.5; t.MaxHeight = 30; t.Margin = new Thickness(4, 4, 4, 0);
            t.SetBinding(TextBlock.TextProperty, new Binding("Name")); t.SetResourceReference(TextBlock.ForegroundProperty, "TileText"); SetRow(t, 1); Children.Add(t);
            SetBinding(ToolTipProperty, new Binding("Name"));
        }

        /// <summary>slice! the old icon falls apart in two and the new one pops in.</summary>
        public void PlayCut(ImageSource old)
        {
            if (!Ui.Motion || old == null) return;
            IEasingFunction fall = new CubicEase { EasingMode = EasingMode.EaseIn }, pop = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .5 };
            const int cut = 150;
            Half(a, old, -13, -9, -16, cut, fall); Half(b, old, 12, 24, 14, cut, fall);
            slash.Visibility = Visibility.Visible; slash.Opacity = 1;
            slash.BeginAnimation(OpacityProperty, null); slash.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
            slash.BeginAnimation(Shape.StrokeDashOffsetProperty, new DoubleAnimation(31, 0, TimeSpan.FromMilliseconds(cut)));
            DoubleAnimation gone = Ui.To(0, 200, cut, null); slash.BeginAnimation(OpacityProperty, gone);
            ScaleTransform st = (ScaleTransform)now.RenderTransform;
            DoubleAnimationUsingKeyFrames grow = new DoubleAnimationUsingKeyFrames();
            grow.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            grow.KeyFrames.Add(new DiscreteDoubleKeyFrame(.55, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(cut + 60))));
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(cut + 380)), pop));
            grow.FillBehavior = FillBehavior.Stop;
            st.BeginAnimation(ScaleTransform.ScaleXProperty, grow); st.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }

        static void Half(Image i, ImageSource old, double dx, double dy, double rot, int delay, IEasingFunction ease)
        {
            i.Source = old; i.Visibility = Visibility.Visible;
            TransformGroup g = (TransformGroup)i.RenderTransform; RotateTransform r = (RotateTransform)g.Children[0]; TranslateTransform t = (TranslateTransform)g.Children[1];
            i.BeginAnimation(OpacityProperty, null); r.BeginAnimation(RotateTransform.AngleProperty, null); t.BeginAnimation(TranslateTransform.XProperty, null); t.BeginAnimation(TranslateTransform.YProperty, null);
            i.Opacity = 1;
            t.BeginAnimation(TranslateTransform.XProperty, Ui.To(dx, 420, delay, new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            t.BeginAnimation(TranslateTransform.YProperty, Ui.To(dy, 420, delay, ease));
            r.BeginAnimation(RotateTransform.AngleProperty, Ui.To(rot, 420, delay, ease));
            DoubleAnimation fade = Ui.To(0, 300, delay + 120, null);
            fade.Completed += delegate { i.Visibility = Visibility.Hidden; };
            i.BeginAnimation(OpacityProperty, fade);
        }
    }

    /// <summary>tilted photo with a bit of tape.</summary>
    public sealed class Polaroid : Grid
    {
        public double PicWidth { get; set; }
        public double PicHeight { get; set; }
        public double Tilt { get; set; }
        readonly Image pic = new Image { Stretch = Stretch.UniformToFill };
        readonly RotateTransform turn = new RotateTransform();
        public ImageSource Source { get { return pic.Source; } set { pic.Source = value; } }

        public Polaroid() { Cursor = Cursors.Hand; RenderTransformOrigin = new Point(.5, .5); RenderTransform = turn; Loaded += delegate { Make(); }; }

        void Make()
        {
            if (Children.Count > 0) return;
            turn.Angle = Tilt; Width = PicWidth + 12; Height = PicHeight + 22;
            Children.Add(new Border { Background = Ui.B("#40BB5599"), CornerRadius = new CornerRadius(4), Margin = new Thickness(3, 4, -3, -4) });
            Border b = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(3), Padding = new Thickness(6, 6, 6, 16) };
            b.Child = new Border { ClipToBounds = true, Child = pic }; Children.Add(b);
            Children.Add(new Rectangle { Width = 44, Height = 14, Fill = Ui.B("#B3FFBDE1"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -7, 0, 0), RenderTransformOrigin = new Point(.5, .5), RenderTransform = new RotateTransform(-4) });
            RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            MouseEnter += delegate { if (Ui.Motion) turn.BeginAnimation(RotateTransform.AngleProperty, Ui.To(0, 160, 0, new QuadraticEase())); };
            MouseLeave += delegate { if (Ui.Motion) turn.BeginAnimation(RotateTransform.AngleProperty, Ui.To(Tilt, 220, 0, new QuadraticEase())); };
        }
    }

    /// <summary>color swatch that opens a picker.</summary>
    public sealed class ColorButton : Button
    {
        public event Action<string> Picked;
        string hex = "#FFFFFF"; double h, s, v = 1; bool busy;
        readonly Border chip = new Border(); readonly TextBlock label = new TextBlock();
        Popup pop; Border square; Ellipse dot; Slider hue; TextBox box;

        public ColorButton()
        {
            SetResourceReference(StyleProperty, typeof(Button));
            StackPanel p = new StackPanel(); p.Orientation = Orientation.Horizontal;
            chip.Width = 22; chip.Height = 18; chip.CornerRadius = new CornerRadius(5); chip.BorderBrush = Ui.B("#8CBB5599"); chip.BorderThickness = new Thickness(1); p.Children.Add(chip);
            label.Margin = new Thickness(7, 0, 0, 0); label.VerticalAlignment = VerticalAlignment.Center; label.FontFamily = new FontFamily("Consolas"); label.FontSize = 12.5; p.Children.Add(label);
            Content = p; Padding = new Thickness(6, 4, 8, 4);
            Click += delegate { Open(); };
        }

        public string Hex { get { return hex; } set { hex = value; chip.Background = Ui.B(value); label.Text = value.ToLowerInvariant(); } }

        void Open()
        {
            if (pop == null) Build();
            FromHex(hex); Sync(true);
            pop.IsOpen = true;
        }

        void Build()
        {
            StackPanel p = new StackPanel(); p.Width = 210;
            square = new Border(); square.Height = 140; square.CornerRadius = new CornerRadius(8); square.ClipToBounds = true; square.Cursor = Cursors.Cross;
            Grid g = new Grid();
            g.Children.Add(new Rectangle { RadiusX = 8, RadiusY = 8, Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) });
            g.Children.Add(new Rectangle { RadiusX = 8, RadiusY = 8, Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) });
            Canvas c = new Canvas(); dot = new Ellipse { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2.5, IsHitTestVisible = false }; c.Children.Add(dot); g.Children.Add(c);
            square.Child = g;
            square.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { square.CaptureMouse(); Drag(e); };
            square.MouseMove += delegate(object o, MouseEventArgs e) { if (square.IsMouseCaptured) Drag(e); };
            square.MouseLeftButtonUp += delegate { square.ReleaseMouseCapture(); };
            p.Children.Add(square);

            LinearGradientBrush rainbow = new LinearGradientBrush(); rainbow.EndPoint = new Point(1, 0);
            for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(Rgb(i * 60, 1, 1), i / 6.0));
            Border strip = new Border { Height = 10, CornerRadius = new CornerRadius(5), Background = rainbow, Margin = new Thickness(0, 10, 0, -16) }; p.Children.Add(strip);
            hue = new Slider { Maximum = 360, Margin = new Thickness(0, 0, 0, 8) }; hue.SetResourceReference(StyleProperty, "HueSlider");
            hue.ValueChanged += delegate { if (busy) return; h = hue.Value; Sync(false); Fire(); };
            p.Children.Add(hue);

            box = new TextBox { FontFamily = new FontFamily("Consolas"), MaxLength = 7 };
            box.TextChanged += delegate
            {
                if (busy) return;
                string t = box.Text.Trim(); if (!t.StartsWith("#")) t = "#" + t;
                if (!Look.IsHex(t)) return;
                FromHex(t); busy = true; hue.Value = h; busy = false; Place(); Fire();
            };
            p.Children.Add(box);

            WrapPanel w = new WrapPanel { Margin = new Thickness(-2, 8, -2, -2) };
            foreach (string q in new string[] { "#FFFFFF", "#FFBDE1", "#FF8FC4", "#BB5599", "#E2465A", "#F7A992", "#9BDCFF", "#4E9BE0", "#7CE8B0", "#C9A2F2", "#FFD66B", "#8A8A99", "#34343B", "#151518" })
            {
                string qq = q;
                Border sw = new Border { Width = 26, Height = 22, CornerRadius = new CornerRadius(6), Background = Ui.B(q), BorderBrush = Ui.B("#59BB5599"), BorderThickness = new Thickness(1), Margin = new Thickness(2), Cursor = Cursors.Hand, ToolTip = q.ToLowerInvariant() };
                sw.MouseLeftButtonUp += delegate { FromHex(qq); Sync(true); Fire(); };
                w.Children.Add(sw);
            }
            p.Children.Add(w);
            Border shell = new Border { Background = Ui.B("#FFF7FB"), BorderBrush = Ui.B("#FFBDE1"), BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(14), Padding = new Thickness(12), Child = p };
            shell.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, Ui.B("#5C2A45"));
            pop = new Popup { Child = shell, PlacementTarget = this, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade, VerticalOffset = 4 };
            AddLogicalChild(pop);   // so the popup can see the window's styles
        }

        void Drag(MouseEventArgs e)
        {
            Point q = e.GetPosition(square);
            s = Math.Max(0, Math.Min(1, q.X / square.ActualWidth)); v = 1 - Math.Max(0, Math.Min(1, q.Y / square.ActualHeight));
            Sync(false); Fire();
        }

        void Sync(bool slider)
        {
            busy = true;
            if (slider) hue.Value = h;
            box.Text = ToHex().ToLowerInvariant();
            busy = false;
            Place();
        }

        void Place()
        {
            square.Background = new SolidColorBrush(Rgb(h, 1, 1)); dot.Fill = new SolidColorBrush(Rgb(h, s, v));
            Canvas.SetLeft(dot, s * 210 - 7); Canvas.SetTop(dot, (1 - v) * 140 - 7);
        }

        void Fire() { Hex = ToHex(); Action<string> p = Picked; if (p != null) p(hex); }
        string ToHex() { Color c = Rgb(h, s, v); return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        void FromHex(string t)
        {
            Color c = (Color)ColorConverter.ConvertFromString(t);
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), d = mx - Math.Min(r, Math.Min(g, b));
            v = mx; s = mx == 0 ? 0 : d / mx;
            if (d > 0) { h = mx == r ? 60 * (((g - b) / d) % 6) : mx == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4); if (h < 0) h += 360; }
        }

        static Color Rgb(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c, r = 0, g = 0, b = 0; int i = (int)(h / 60) % 6;
            if (i == 0) { r = c; g = x; } else if (i == 1) { r = x; g = c; } else if (i == 2) { g = c; b = x; } else if (i == 3) { g = x; b = c; } else if (i == 4) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }
    }
}
