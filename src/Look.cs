using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

namespace Sayorcons
{
    /// <summary>per-icon tweaks: own picture and how the logo gets cut out.</summary>
    public sealed class IconTweak
    {
        public string Cut = "auto";     // auto | cut | keep
        public byte[] Image;            // png, optional
        public byte[] Mask;             // png, what the brush kept (alpha)
        public Look Own;                // this icon's own style, null = same as the rest
        public bool IsEmpty { get { return Cut == "auto" && Image == null && Mask == null && Own == null; } }
        public IconTweak Clone() { IconTweak t = (IconTweak)MemberwiseClone(); if (Own != null) t.Own = Own.Clone(); return t; }
    }

    /// <summary>every knob of an icon style. saved as a .rope file.</summary>
    public sealed class Look
    {
        public string Name = "midnight";
        public string Author = "";
        public string About = "";
        public byte[] Preview;                // lil picture shown in the collection

        // layers, bottom to top: background/glass, logo, tint + effects
        public bool BgOn = true;
        public double LayerBg = 100;
        public bool LogoOn = true;
        public double LayerLogo = 100;
        public bool FxOn = true;
        public double LayerFx = 100;

        // plate
        public string Shape = "rounded";      // see Choices
        public double Corner = 45;
        public double PlateSize = 100;
        public string Color1 = "#34343B";
        public string Color2 = "#151518";
        public double Angle = 90;
        public double PlateOpacity = 100;
        public double AppColor = 0;

        // material
        public string Material = "flat";      // flat frosted liquid
        public double Glass = 60;
        public double GlassBlur = 50;
        public double GlassShine = 50;
        public double GlassBend = 50;

        // pattern
        public string Pattern = "none";       // see Choices
        public string PatternColor = "#FFFFFF";
        public double PatternOpacity = 20;
        public double PatternSize = 18;

        // logo
        public string LogoMode = "original";  // original tint flat
        public string LogoColor1 = "#FFFFFF";
        public string LogoColor2 = "#8A8A99";
        public double LogoSize = 62;
        public double LogoMix = 100;          // how strong the recolor is
        public double LogoRotate = 0;
        public double LogoX = 0;
        public double LogoY = 0;
        public bool LogoFlip = false;
        public bool LogoAbove = false;        // logo on top of the glass shine
        public double LogoOutline = 0;
        public string LogoOutlineColor = "#FFFFFF";
        public double LogoGlow = 0;
        public string LogoGlowColor = "#FF8FC4";
        public double LogoShadow = 50;
        public double Saturation = 100;
        public double Brightness = 100;
        public double CutOut = 50;
        public bool AutoContrast = true;
        public bool CutPictures = true;        // pull the subject out of full-picture icons
        public double ArtDim = 0;

        // edge + shadow
        public double BorderWidth = 1.5;
        public string BorderColor = "#FFFFFF";
        public double BorderOpacity = 14;
        public double ShadowSize = 30;
        public double ShadowOpacity = 35;
        public string ShadowColor = "#000000";

        // tint + effects
        public string TintMode = "wash";      // wash multiply screen recolor
        public string TintColor = "#FF8FC4";
        public double TintStrength = 0;
        public double Hue = 0;
        public double FxSaturation = 100;
        public double Contrast = 100;
        public double Vignette = 0;
        public double Grain = 0;
        public double Scanlines = 0;
        public double Sparkles = 0;

        // own background picture
        public byte[] BackImage;
        public double BackImageOpacity = 100;

        public Dictionary<string, IconTweak> Icons = new Dictionary<string, IconTweak>(StringComparer.OrdinalIgnoreCase);

        public Look Clone()
        {
            Look s = (Look)MemberwiseClone();
            s.Icons = new Dictionary<string, IconTweak>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, IconTweak> kv in Icons) s.Icons[kv.Key] = kv.Value.Clone();
            return s;
        }

        public IconTweak TweakFor(string iconName)
        {
            IconTweak t;
            return Icons.TryGetValue(iconName, out t) ? t : null;
        }

        public static readonly Dictionary<string, double[]> Ranges = new Dictionary<string, double[]>
        {
            { "Corner", new double[] { 0, 100 } },      { "PlateSize", new double[] { 50, 150 } },
            { "Angle", new double[] { 0, 360 } },       { "PlateOpacity", new double[] { 0, 100 } },
            { "AppColor", new double[] { 0, 100 } },    { "Glass", new double[] { 0, 100 } },
            { "PatternOpacity", new double[] { 0, 100 } }, { "PatternSize", new double[] { 8, 50 } },
            { "LogoSize", new double[] { 25, 150 } },   { "LayerLogo", new double[] { 0, 100 } },
            { "Saturation", new double[] { 0, 200 } },  { "Brightness", new double[] { 20, 200 } },
            { "CutOut", new double[] { 0, 100 } }, { "ArtDim", new double[] { 0, 100 } },      { "BorderWidth", new double[] { 0, 10 } },
            { "BorderOpacity", new double[] { 0, 100 } }, { "ShadowSize", new double[] { 0, 100 } },
            { "ShadowOpacity", new double[] { 0, 100 } }, { "BackImageOpacity", new double[] { 0, 100 } },
            { "LayerBg", new double[] { 0, 100 } },     { "LayerFx", new double[] { 0, 100 } },
            { "GlassBlur", new double[] { 0, 100 } },   { "GlassShine", new double[] { 0, 100 } }, { "GlassBend", new double[] { 0, 100 } },
            { "LogoMix", new double[] { 0, 100 } },     { "LogoRotate", new double[] { -180, 180 } },
            { "LogoX", new double[] { -50, 50 } },      { "LogoY", new double[] { -50, 50 } },
            { "LogoOutline", new double[] { 0, 10 } },  { "LogoGlow", new double[] { 0, 100 } }, { "LogoShadow", new double[] { 0, 100 } },
            { "TintStrength", new double[] { 0, 100 } }, { "Hue", new double[] { -180, 180 } }, { "FxSaturation", new double[] { 0, 200 } },
            { "Contrast", new double[] { 50, 200 } },   { "Vignette", new double[] { 0, 100 } }, { "Grain", new double[] { 0, 100 } },
            { "Scanlines", new double[] { 0, 100 } },   { "Sparkles", new double[] { 0, 100 } },
        };

        static readonly Dictionary<string, string[]> Choices = new Dictionary<string, string[]>
        {
            { "Shape", new string[] { "rounded", "squircle", "circle", "heart", "hexagon", "diamond", "star", "flower", "cookie", "none" } },
            { "Material", new string[] { "flat", "frosted", "liquid" } },
            { "Pattern", new string[] { "none", "dots", "hearts", "stripes", "checks", "stars", "waves" } },
            { "LogoMode", new string[] { "original", "tint", "flat" } },
            { "TintMode", new string[] { "wash", "multiply", "screen", "recolor" } },
        };

        static readonly string[] CutChoices = new string[] { "auto", "cut", "keep" };

        // ---------------------------------------------------------------- .rope

        public const int MaxRopeBytes = 64 * 1024 * 1024;

        public string ToRope()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = MaxRopeBytes;
            StringBuilder b = new StringBuilder();
            b.Append("{\r\n  \"format\": \"rope\",\r\n  \"version\": 2,\r\n  \"style\": {");
            WriteStyle(b, js, inv, "    ");
            b.Append("\r\n  },\r\n  \"icons\": {");
            bool first = true;
            foreach (KeyValuePair<string, IconTweak> kv in Icons)
            {
                if (kv.Value.IsEmpty) continue;
                b.Append(first ? "\r\n" : ",\r\n").Append("    ").Append(js.Serialize(kv.Key)).Append(": { \"cut\": \"").Append(kv.Value.Cut).Append("\"");
                if (kv.Value.Image != null) b.Append(", \"image\": \"").Append(Convert.ToBase64String(kv.Value.Image)).Append("\"");
                if (kv.Value.Mask != null) b.Append(", \"mask\": \"").Append(Convert.ToBase64String(kv.Value.Mask)).Append("\"");
                if (kv.Value.Own != null) { b.Append(", \"style\": {"); kv.Value.Own.WriteStyle(b, js, inv, "      "); b.Append("\r\n    }"); }
                b.Append(" }");
                first = false;
            }
            b.Append("\r\n  }\r\n}\r\n");
            return b.ToString();
        }

        void WriteStyle(StringBuilder b, JavaScriptSerializer js, CultureInfo inv, string pad)
        {
            bool first = true;
            foreach (FieldInfo f in typeof(Look).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object v = f.GetValue(this);
                string text;
                if (f.FieldType == typeof(double)) text = ((double)v).ToString("0.###", inv);
                else if (f.FieldType == typeof(bool)) text = (bool)v ? "true" : "false";
                else if (f.FieldType == typeof(string)) text = js.Serialize(v);
                else if (f.FieldType == typeof(byte[])) { if (v == null) continue; text = "\"" + Convert.ToBase64String((byte[])v) + "\""; }
                else continue;
                b.Append(first ? "\r\n" : ",\r\n").Append(pad + "\"").Append(Camel(f.Name)).Append("\": ").Append(text);
                first = false;
            }
        }

        /// <summary>reads a .rope. unknown keys are skipped and every value is clamped, so a weird file can't break anything.</summary>
        public static Look FromRope(string json)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = MaxRopeBytes;
            Dictionary<string, object> root;
            try { root = js.DeserializeObject(json) as Dictionary<string, object>; }
            catch (Exception) { throw new InvalidDataException("that .rope isn't valid, i can't read it."); }
            object o;
            if (root == null || !root.TryGetValue("style", out o) || !(o is Dictionary<string, object>))
                throw new InvalidDataException("that .rope isn't valid, there's no style in it.");

            // version 1 styles left a gap around the icon, so they came out smaller than the original
            object ver; bool small = !(root.TryGetValue("version", out ver) && ver is int && (int)ver >= 2);
            Look s = ReadStyle((Dictionary<string, object>)o, small);
            if (root.TryGetValue("icons", out o) && o is Dictionary<string, object>)
            {
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)o)
                {
                    Dictionary<string, object> d = kv.Value as Dictionary<string, object>;
                    if (d == null || s.Icons.Count >= 500) continue;
                    IconTweak t = new IconTweak();
                    object v;
                    if (d.TryGetValue("cut", out v) && Array.IndexOf(CutChoices, v as string) >= 0) t.Cut = (string)v;
                    if (d.TryGetValue("image", out v)) t.Image = SafeImage(v as string);
                    if (d.TryGetValue("mask", out v)) t.Mask = SafeImage(v as string);
                    if (d.TryGetValue("style", out v) && v is Dictionary<string, object>) t.Own = ReadStyle((Dictionary<string, object>)v, small);
                    if (!t.IsEmpty) s.Icons[kv.Key] = t;
                }
            }
            return s;
        }

        static Look ReadStyle(Dictionary<string, object> st, bool small)
        {
            Look s = new Look();
            foreach (FieldInfo f in typeof(Look).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object v;
                if (!st.TryGetValue(Camel(f.Name), out v) || v == null) continue;
                if (f.FieldType == typeof(double))
                {
                    double d;
                    try { d = Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch (Exception) { continue; }
                    if (double.IsNaN(d) || double.IsInfinity(d)) continue;
                    if (small && f.Name == "PlateSize") d = Math.Min(100, d / .9);
                    double[] r = Ranges[f.Name];
                    f.SetValue(s, Math.Max(r[0], Math.Min(r[1], d)));
                }
                else if (f.FieldType == typeof(bool)) { if (v is bool) f.SetValue(s, v); }
                else if (f.FieldType == typeof(byte[])) f.SetValue(s, SafeImage(v as string));
                else if (f.FieldType == typeof(string))
                {
                    string t = v as string;
                    if (t == null) continue;
                    string[] allowed;
                    if (Choices.TryGetValue(f.Name, out allowed)) { if (Array.IndexOf(allowed, t) >= 0) f.SetValue(s, t); }
                    else if (f.Name.IndexOf("Color", StringComparison.Ordinal) >= 0) { if (IsHex(t)) f.SetValue(s, t.ToUpperInvariant()); }
                    else
                    {
                        int max = f.Name == "About" ? 200 : 40;
                        t = t.Replace("\r", " ").Replace("\n", " ").Trim();
                        f.SetValue(s, t.Length > max ? t.Substring(0, max) : t);
                    }
                }
            }
            return s;
        }

        static byte[] SafeImage(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return null;
            try { return Imaging.NormalizePicture(Convert.FromBase64String(b64)); }
            catch (Exception) { return null; }
        }

        public static bool IsHex(string t)
        {
            if (t == null || t.Length != 7 || t[0] != '#') return false;
            for (int i = 1; i < 7; i++) if (!Uri.IsHexDigit(t[i])) return false;
            return true;
        }

        static string Camel(string n) { return char.ToLowerInvariant(n[0]) + n.Substring(1); }

        // ---------------------------------------------------------------- presets

        public static List<Look> Presets()
        {
            List<Look> l = new List<Look>();
            l.Add(new Look { ArtDim = 22 });

            l.Add(new Look
            {
                Name = "sayori", Color1 = "#FFD9EC", Color2 = "#FF9FC6", Pattern = "dots", PatternOpacity = 55, PatternSize = 20,
                BorderWidth = 3, BorderColor = "#FFFFFF", BorderOpacity = 95, ShadowColor = "#BB5599", ShadowOpacity = 45, Corner = 55, LogoSize = 60
            });
            l.Add(new Look
            {
                Name = "red bow", Shape = "heart", Color1 = "#F2606A", Color2 = "#B9253A", LogoMode = "flat", LogoColor1 = "#FFFFFF",
                LogoSize = 60, BorderWidth = 2.5, BorderOpacity = 85, ShadowColor = "#7A1226", ShadowOpacity = 40
            });
            l.Add(new Look
            {
                Name = "blue eyes", Color1 = "#A9DBFF", Color2 = "#4E9BE0", LogoMode = "tint", LogoColor1 = "#FFFFFF", LogoColor2 = "#1F4F86",
                Shape = "squircle", BorderWidth = 2, BorderOpacity = 70, ShadowColor = "#1F4F86", ShadowOpacity = 40, Pattern = "hearts", PatternOpacity = 16, PatternSize = 24
            });
            l.Add(new Look
            {
                Name = "frosted", Material = "frosted", Glass = 70, Color1 = "#4A4A55", Color2 = "#1C1C22", PlateOpacity = 58, BorderWidth = 1.2, BorderOpacity = 30
            });
            l.Add(new Look
            {
                Name = "liquid glass", Material = "liquid", Glass = 85, Color1 = "#8C93A8", Color2 = "#30333E", PlateOpacity = 34, Corner = 58,
                BorderWidth = 0, LogoSize = 60, ShadowOpacity = 30
            });
            l.Add(new Look
            {
                Name = "pink glass", Material = "liquid", Glass = 85, Color1 = "#FFB3D6", Color2 = "#FF6FAE", PlateOpacity = 42, Corner = 58,
                BorderWidth = 0, LogoMode = "tint", LogoColor1 = "#FFFFFF", LogoColor2 = "#FFC4DE", ShadowColor = "#BB5599", ShadowOpacity = 35
            });
            l.Add(new Look
            {
                Name = "monika", ArtDim = 15, Color1 = "#2F4A3C", Color2 = "#101A15", LogoMode = "tint", LogoColor1 = "#B8FFD6", LogoColor2 = "#2E8F62",
                BorderColor = "#7CE8B0", BorderOpacity = 35, BorderWidth = 1.5, ShadowColor = "#0E3B27", ShadowOpacity = 50
            });
            l.Add(new Look
            {
                Name = "yuri", ArtDim = 15, Color1 = "#5A3F78", Color2 = "#1D1229", LogoMode = "tint", LogoColor1 = "#EBD8FF", LogoColor2 = "#8E62C4",
                BorderColor = "#C9A2F2", BorderOpacity = 35, BorderWidth = 1.5, Shape = "squircle"
            });
            l.Add(new Look
            {
                Name = "natsuki", Color1 = "#FFF4F9", Color2 = "#FFC2DC", LogoMode = "flat", LogoColor1 = "#E0447F", Shape = "circle", LogoSize = 64,
                BorderColor = "#E0447F", BorderOpacity = 60, BorderWidth = 2.5, ShadowColor = "#E0447F", ShadowOpacity = 30, Pattern = "stripes", PatternOpacity = 45
            });
            l.Add(new Look
            {
                Name = "vaporwave", Shape = "squircle", Color1 = "#FF5FD2", Color2 = "#4B2BC4", LogoMode = "tint", LogoColor1 = "#FFFFFF", LogoColor2 = "#FFB3F0", LogoGlow = 55, LogoGlowColor = "#FF9BEA",
                Scanlines = 45, BorderColor = "#FFD6F7", BorderOpacity = 55, BorderWidth = 1.6, ShadowColor = "#4B2BC4", ShadowOpacity = 50
            });
            l.Add(new Look
            {
                Name = "blossom", Shape = "flower", Color1 = "#FFFFFF", Color2 = "#FFB8D4", LogoMode = "flat", LogoColor1 = "#C2417C", LogoSize = 54,
                BorderColor = "#F58FB8", BorderOpacity = 70, BorderWidth = 2, ShadowColor = "#BB5599", ShadowOpacity = 35, Sparkles = 40
            });
            l.Add(new Look
            {
                Name = "sticker", Shape = "none", LogoSize = 84, LogoOutline = 5, ShadowSize = 25, ShadowOpacity = 45
            });
            l.Add(new Look
            {
                Name = "just the logo", Shape = "none", LogoSize = 96, LogoMode = "original", ShadowOpacity = 40
            });
            return l;
        }
    }
}
