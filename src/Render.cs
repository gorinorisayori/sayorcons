using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Sayorcons
{
    /// <summary>
    /// an app's icon after the smart cut: just the logo, plus a few facts about it.
    /// </summary>
    public sealed class Logo
    {
        public Img Glyph;               // trimmed
        public bool IsArt;              // full square picture with no plate to remove (game covers and stuff)
        public bool Photo;              // came out of real artwork, so never invert it
        public bool WasCut;             // a background got removed
        public string Note = "";        // "" = all good, "unsure" = couldn't split the picture, "tiny" = the app only has a small icon
        public float LumaLow, LumaHigh, LumaMean;
        public float DomR, DomG, DomB;  // the app's own main colour
        readonly ConcurrentDictionary<int, Img> sized = new ConcurrentDictionary<int, Img>();

        public Img Sized(int w, int h)
        {
            int key = w * 4096 + h;
            Img r;
            if (sized.TryGetValue(key, out r)) return r;
            if (sized.Count > 6) sized.Clear();
            r = Glyph.Resize(w, h);
            sized[key] = r;
            return r;
        }

        // ------------------------------------------------------------ smart cut

        sealed class SubjectBox { public Img Pic; public float Sure; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Img, SubjectBox> subjects = new System.Runtime.CompilerServices.ConditionalWeakTable<Img, SubjectBox>();

        /// <summary>pictures = also pull the subject out of full-picture icons.</summary>
        public static Logo From(Img source, string cutMode, double cutStrength, bool pictures) { return From(source, cutMode, cutStrength, pictures, null); }

        public static Logo From(Img source, string cutMode, double cutStrength, bool pictures, Img mask)
        {
            Logo l = new Logo(); Img whole, kept; float[] plate;
            l.Parts(source, cutMode, cutStrength, pictures, out whole, out kept, out plate);
            if (mask != null)
            {
                l.Glyph = Trim(Painted(whole, kept, mask), .06f);
                l.IsArt = false; l.WasCut = true; l.Note = "";
            }
            else l.Glyph = kept == whole ? whole : Trim(kept, .12f);
            if (l.Note == "" && Math.Max(source.W, source.H) <= 40) l.Note = "tiny";
            l.Measure();
            // colour of the app: the plate if it was colourful, else the logo itself
            if (plate != null && Chroma(plate[0], plate[1], plate[2]) > .15f) { l.DomR = plate[0]; l.DomG = plate[1]; l.DomB = plate[2]; }
            return l;
        }

        /// <summary>whole = the untouched icon (longest side 256), kept = what's left after the automatic cut, same size.</summary>
        public static void Cut(Img source, string cutMode, double cutStrength, bool pictures, out Img whole, out Img kept) { float[] p; new Logo().Parts(source, cutMode, cutStrength, pictures, out whole, out kept, out p); }

        void Parts(Img source, string cutMode, double cutStrength, bool pictures, out Img whole, out Img kept, out float[] plate)
        {
            Img m = Trim(source, .06f); plate = null;
            int big = Math.Max(m.W, m.H);
            if (big != 256) { float k = 256f / big; m = m.Resize((int)Math.Round(m.W * k), (int)Math.Round(m.H * k)); }
            whole = kept = m;
            float pr, pg, pb;
            if (cutMode != "keep" && (cutStrength > 0 || cutMode == "cut") && (cutMode == "cut" || LooksLikePlate(m)))
            {
                Img cut = CutPlate(m, (float)Math.Max(cutStrength, cutMode == "cut" ? 30 : 0), cutMode == "cut", out pr, out pg, out pb);
                if (cut != null) { WasCut = true; kept = cut; plate = new float[] { pr, pg, pb }; return; }
            }
            float asp = (float)m.W / m.H;
            IsArt = asp > .84f && asp < 1.19f && Coverage(m) > .82f && (FillsSquare(m) || Busy(m) > .36f);
            if (cutMode == "cut" || (IsArt && pictures && cutMode != "keep"))
            {
                SubjectBox b = subjects.GetValue(source, delegate { SubjectBox n = new SubjectBox(); n.Pic = Subject.Cut(m, out n.Sure); return n; });
                if (cutMode == "cut" || b.Sure >= .5f) { kept = b.Pic; Photo = b.Pic.Photo; IsArt = false; WasCut = true; }
                else Note = "unsure";
            }
        }

        /// <summary>the brush result: mask alpha says how much of each pixel stays, brought-back parts use the original colours.</summary>
        public static Img Painted(Img whole, Img kept, Img mask)
        {
            if (mask.W != whole.W || mask.H != whole.H) mask = mask.Resize(whole.W, whole.H);
            Img r = new Img(whole.W, whole.H);
            for (int i = 0; i < r.D.Length; i += 4)
            {
                float a = Math.Min(mask.D[i + 3], whole.D[i + 3]), ka = kept.D[i + 3], wa = whole.D[i + 3]; if (a <= .003f || wa <= .003f) continue;
                float w = ka <= .003f ? 1 : Mathf.Clamp01((a - ka) / Math.Max(.02f, wa - ka)); if (a <= ka) w = 0;
                for (int c = 0; c < 3; c++) r.D[i + c] = Mathf.Lerp(ka <= .003f ? 0 : kept.D[i + c] / ka, whole.D[i + c] / wa, w) * a;
                r.D[i + 3] = a;
            }
            return r;
        }

        static float Chroma(float r, float g, float b) { return Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)); }

        static Img Trim(Img m, float th)
        {
            int x0 = m.W, y0 = m.H, x1 = -1, y1 = -1;
            for (int y = 0; y < m.H; y++)
                for (int x = 0; x < m.W; x++)
                    if (m.D[(y * m.W + x) * 4 + 3] > th)
                    {
                        if (x < x0) x0 = x; if (x > x1) x1 = x;
                        if (y < y0) y0 = y; if (y > y1) y1 = y;
                    }
            if (x1 < x0) return m;
            return m.Crop(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        }

        static float Coverage(Img m)
        {
            float s = 0;
            for (int i = 3; i < m.D.Length; i += 4) s += m.D[i];
            return s / (m.W * m.H);
        }

        /// <summary>how much of it is detail and not flat colour, 0-1. photos are high, drawn icons are low.</summary>
        public static float Busy(Img m)
        {
            int n = 0, busy = 0;
            for (int y = 2; y < m.H - 2; y += 2)
                for (int x = 2; x < m.W - 2; x += 2)
                {
                    int i = (y * m.W + x) * 4, r = i + 8, d = i + m.W * 8; if (m.D[i + 3] < .9f || m.D[r + 3] < .9f || m.D[d + 3] < .9f) continue;
                    n++; float e = 0; for (int c = 0; c < 3; c++) e += Math.Abs(m.D[i + c] - m.D[r + c]) + Math.Abs(m.D[i + c] - m.D[d + c]);
                    if (e > .09f) busy++;
                }
            return n == 0 ? 0 : (float)busy / n;
        }

        /// <summary>a full picture reaches all 4 sides. a folder with a tab on top doesn't.</summary>
        static bool FillsSquare(Img m)
        {
            m = Trim(m, .5f); // soft shadows don't count
            int ix = m.W / 20, iy = m.H / 20, l = 0, r = 0, t = 0, b = 0;
            for (int y = 0; y < m.H; y++) { if (m.D[(y * m.W + ix) * 4 + 3] > .5f) l++; if (m.D[(y * m.W + m.W - 1 - ix) * 4 + 3] > .5f) r++; }
            for (int x = 0; x < m.W; x++) { if (m.D[(iy * m.W + x) * 4 + 3] > .5f) t++; if (m.D[((m.H - 1 - iy) * m.W + x) * 4 + 3] > .5f) b++; }
            return Math.Min(l, r) > m.H * .6f && Math.Min(t, b) > m.W * .6f;
        }

        /// <summary>true for squares, rounded squares and circles. folders, letters and blobs say no.</summary>
        static bool LooksLikePlate(Img m)
        {
            float aspect = (float)m.W / m.H;
            if (aspect < .93f || aspect > 1.075f || Coverage(m) < .72f) return false;
            int bad = 0, n = 0;
            for (int y = 0; y < m.H; y += 2)
                for (int x = 0; x < m.W; x += 2)
                {
                    bool a = m.D[(y * m.W + x) * 4 + 3] > .5f;
                    bool b = m.D[(y * m.W + m.W - 1 - x) * 4 + 3] > .5f;
                    bool c = m.D[((m.H - 1 - y) * m.W + x) * 4 + 3] > .5f;
                    n++;
                    if (a != b || a != c) bad++;
                }
            return bad < n * .035f;
        }

        /// <summary>chamfer distance (px) from every pixel to the outside.</summary>
        static float[] Inside(Img m)
        {
            int w = m.W, h = m.H;
            float[] d = new float[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = m.D[i * 4 + 3] > .5f ? 1e6f : 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x; if (d[i] == 0) continue;
                    float v = Math.Min(d[i], Math.Min(x, y) + 1);
                    if (x > 0) v = Math.Min(v, d[i - 1] + 1);
                    if (y > 0) { v = Math.Min(v, d[i - w] + 1); if (x > 0) v = Math.Min(v, d[i - w - 1] + 1.414f); if (x < w - 1) v = Math.Min(v, d[i - w + 1] + 1.414f); }
                    d[i] = v;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x; if (d[i] == 0) continue;
                    float v = Math.Min(d[i], Math.Min(w - 1 - x, h - 1 - y) + 1);
                    if (x < w - 1) v = Math.Min(v, d[i + 1] + 1);
                    if (y < h - 1) { v = Math.Min(v, d[i + w] + 1); if (x < w - 1) v = Math.Min(v, d[i + w + 1] + 1.414f); if (x > 0) v = Math.Min(v, d[i + w - 1] + 1.414f); }
                    d[i] = v;
                }
            return d;
        }

        /// <summary>
        /// works out the plate colour (as a smooth gradient) from a ring just inside the edge, then fades
        /// everything that matches it. returns null when the ring isn't one clean colour.
        /// </summary>
        static Img CutPlate(Img m, float strength, bool force, out float pr, out float pg, out float pb)
        {
            int w = m.W, h = m.H;
            float[] dist = Inside(m);
            float lo = 256 * .045f, hi = 256 * .115f;
            List<int> ring = new List<int>();
            for (int i = 0; i < dist.Length; i++) if (dist[i] > lo && dist[i] < hi && m.D[i * 4 + 3] > .9f) ring.Add(i);
            pr = pg = pb = 0;
            if (ring.Count < 200) return null;

            // robust fit of colour = a + b*x + c*y, dropping outliers each round
            double[,] fit = new double[3, 3];
            float[] med = new float[3];
            for (int c = 0; c < 3; c++)
            {
                float[] v = new float[ring.Count];
                for (int k = 0; k < v.Length; k++) v[k] = m.D[ring[k] * 4 + c] / m.D[ring[k] * 4 + 3];
                Array.Sort(v);
                med[c] = v[v.Length / 2];
                fit[c, 0] = med[c];
            }
            float lim = .38f; int inl = 0;
            for (int round = 0; round < 6; round++)
            {
                double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0, syy = 0;
                double[] s = new double[3], sX = new double[3], sY = new double[3];
                foreach (int i in ring)
                {
                    if (Off(m, i, w, fit) > lim) continue;
                    double x = (i % w) / 256.0 - .5, y = (i / w) / 256.0 - .5;
                    n++; sx += x; sy += y; sxx += x * x; sxy += x * y; syy += y * y;
                    for (int c = 0; c < 3; c++) { double v = m.D[i * 4 + c] / m.D[i * 4 + 3]; s[c] += v; sX[c] += v * x; sY[c] += v * y; }
                }
                if (n < 100) return null;
                double det = n * (sxx * syy - sxy * sxy) - sx * (sx * syy - sxy * sy) + sy * (sx * sxy - sxx * sy);
                if (Math.Abs(det) < 1e-9) return null;
                for (int c = 0; c < 3; c++)
                {
                    fit[c, 0] = (s[c] * (sxx * syy - sxy * sxy) - sx * (sX[c] * syy - sxy * sY[c]) + sy * (sX[c] * sxy - sxx * sY[c])) / det;
                    fit[c, 1] = (n * (sX[c] * syy - sxy * sY[c]) - s[c] * (sx * syy - sxy * sy) + sy * (sx * sY[c] - sX[c] * sy)) / det;
                    fit[c, 2] = (n * (sxx * sY[c] - sX[c] * sxy) - sx * (sx * sY[c] - sX[c] * sy) + s[c] * (sx * sxy - sxx * sy)) / det;
                }
                lim = Math.Max(.085f, lim * .72f);
            }
            foreach (int i in ring) if (Off(m, i, w, fit) < .11f) inl++;
            if (inl < ring.Count * (force ? .3 : .74)) return null;

            pr = Mathf.Clamp01((float)fit[0, 0]); pg = Mathf.Clamp01((float)fit[1, 0]); pb = Mathf.Clamp01((float)fit[2, 0]);

            float t = Mathf.Lerp(.02f, .22f, strength / 100f), t0 = t * .7f, t1 = t * 2.3f;
            Img r = new Img(w, h);
            double kept = 0, area = 0;
            for (int i = 0; i < dist.Length; i++)
            {
                float a = m.D[i * 4 + 3]; if (a <= 0) continue;
                area += a;
                float edge = Mathf.Smooth(lo * .7f, lo * 1.5f, dist[i]);
                float k = Mathf.Smooth(t0, t1, Off(m, i, w, fit)) * edge;
                if (k <= 0) continue;
                double x = (i % w) / 256.0 - .5, y = (i / w) / 256.0 - .5;
                for (int c = 0; c < 3; c++)
                {
                    float bg = (float)(fit[c, 0] + fit[c, 1] * x + fit[c, 2] * y), v = m.D[i * 4 + c] / a;
                    v = Mathf.Clamp01((v - (1 - k) * bg) / Math.Max(k, .15f));   // take the plate colour back out of soft edges
                    r.D[i * 4 + c] = v * a * k;
                }
                r.D[i * 4 + 3] = a * k; kept += a * k;
            }
            double frac = kept / area;
            if (frac < .012 || (!force && frac > .8)) return null;
            return r;
        }

        static float Off(Img m, int i, int w, double[,] fit)
        {
            float a = m.D[i * 4 + 3]; if (a <= .01f) return 0;
            double x = (i % w) / 256.0 - .5, y = (i / w) / 256.0 - .5, s = 0;
            for (int c = 0; c < 3; c++) { double e = m.D[i * 4 + c] / a - (fit[c, 0] + fit[c, 1] * x + fit[c, 2] * y); s += e * e; }
            return (float)Math.Sqrt(s / 1.6);
        }

        void Measure()
        {
            float[] d = Glyph.D;
            int[] hist = new int[256]; int n = 0; double sum = 0, r = 0, g = 0, b = 0, wt = 0;
            for (int i = 0; i < d.Length; i += 4)
            {
                float a = d[i + 3]; if (a < .5f) continue;
                float cr = d[i] / a, cg = d[i + 1] / a, cb = d[i + 2] / a, l = Mathf.Luma(cr, cg, cb);
                hist[(int)(Mathf.Clamp01(l) * 255)]++; n++; sum += l;
                double w = .02 + Chroma(cr, cg, cb);
                r += cr * w; g += cg * w; b += cb * w; wt += w;
            }
            if (n == 0) { LumaHigh = 1; LumaMean = .5f; DomR = DomG = DomB = .5f; return; }
            int acc = 0; bool low = false;
            for (int i = 0; i < 256; i++)
            {
                acc += hist[i];
                if (!low && acc > n * .04) { LumaLow = i / 255f; low = true; }
                if (acc >= n * .95) { LumaHigh = i / 255f; break; }
            }
            LumaMean = (float)(sum / n);
            DomR = (float)(r / wt); DomG = (float)(g / wt); DomB = (float)(b / wt);
        }
    }

    public static class Renderer
    {
        struct Px
        {
            public float R, G, B, A;
            public void Over(float r, float g, float b, float a)   // straight colour on top
            {
                float k = 1 - a;
                R = r * a + R * k; G = g * a + G * k; B = b * a + B * k; A = a + A * k;
            }
            public void OverPre(float r, float g, float b, float a)
            {
                float k = 1 - a;
                R = r + R * k; G = g + G * k; B = b + B * k; A = a + A * k;
            }
            public void Fade(float k) { R *= k; G *= k; B *= k; A *= k; }
        }

        public static float[] Rgb(string hex)
        {
            int v = Convert.ToInt32(hex.Substring(1), 16);
            return new float[] { (v >> 16 & 255) / 255f, (v >> 8 & 255) / 255f, (v & 255) / 255f };
        }

        // ------------------------------------------------------------ shapes (signed distance, shared by every icon)

        static readonly ConcurrentDictionary<string, float[]> sdfCache = new ConcurrentDictionary<string, float[]>();

        static float[] Sdf(string shape, double corner, float R, int N)
        {
            string key = shape + "|" + corner.ToString("0.#") + "|" + R.ToString("0.##") + "|" + N;
            float[] g;
            if (sdfCache.TryGetValue(key, out g)) return g;
            if (sdfCache.Count > 60) sdfCache.Clear();
            g = new float[N * N];
            float c = N / 2f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++) g[y * N + x] = Shape(shape, x + .5f - c, y + .5f - c, R, (float)corner / 100);
            sdfCache[key] = g;
            return g;
        }

        static float Shape(string shape, float dx, float dy, float R, float corner)
        {
            if (shape == "circle") return (float)Math.Sqrt(dx * dx + dy * dy) - R;
            if (shape == "heart") return Heart(dx, dy, R);
            if (shape == "squircle")
            {
                float p = Mathf.Lerp(9f, 2.6f, corner);
                double ax = Math.Abs(dx) / R, ay = Math.Abs(dy) / R, f = Math.Pow(Math.Pow(ax, p) + Math.Pow(ay, p), 1.0 / p);
                if (f < 1e-4) return -R;
                double gx = Math.Pow(ax / f, p - 1), gy = Math.Pow(ay / f, p - 1);
                return (float)((f - 1) * R / Math.Max(.2, Math.Sqrt(gx * gx + gy * gy)));
            }
            if (shape == "hexagon")
            {
                float rd = corner * R * .5f, r = R * .955f - rd, x = Math.Abs(dy), y = Math.Abs(dx);   // point up
                r *= .8660254f;
                float k = Math.Min(-.8660254f * x + .5f * y, 0) * 2;
                x += .8660254f * k; y -= .5f * k;
                x -= Math.Max(-.57735f * r, Math.Min(.57735f * r, x)); y -= r;
                return (float)Math.Sqrt(x * x + y * y) * Math.Sign(y) - rd;
            }
            if (shape == "diamond")
            {
                float u = (dx + dy) * .70711f, v = (dy - dx) * .70711f, rd = (.12f + corner * .5f) * R * .8f, h = R * .70711f + rd * .4142f;
                return Box(u, v, h, rd);
            }
            if (shape == "star")
            {
                float rd = R * (.06f + corner * .22f); float r = (R - rd) * 1.03f, k = .56f;
                dy += R * .05f;
                double an = Math.PI / 5, ac = Math.Atan2(Math.Abs(dx), -dy), l = Math.Sqrt(dx * dx + dy * dy);
                ac = Math.Abs(ac - 2 * an * Math.Round(ac / (2 * an)));
                double px = l * Math.Sin(ac), py = l * Math.Cos(ac), bx = r * k * Math.Sin(an), by = r * k * Math.Cos(an), ex = bx, ey = by - r;
                double t = Math.Max(0, Math.Min(1, (px * ex + (py - r) * ey) / (ex * ex + ey * ey)));
                double qx = px - t * ex, qy = py - r - t * ey, side = px * ey - (py - r) * ex;
                return (float)(Math.Sqrt(qx * qx + qy * qy) * (side < 0 ? 1 : -1)) - rd;
            }
            if (shape == "flower")
            {
                float d = 9e9f, pr = R * .41f, off = R - pr;
                for (int i = 0; i < 5; i++) { double a = i * Math.PI * 2 / 5 - Math.PI / 2; float ex = dx - (float)Math.Cos(a) * off, ey = dy - R * .035f - (float)Math.Sin(a) * off; d = Melt(d, (float)Math.Sqrt(ex * ex + ey * ey) - pr, R * .1f); }
                return Math.Min(d, (float)Math.Sqrt(dx * dx + dy * dy) - R * .55f);
            }
            if (shape == "cookie")
            {
                double l = Math.Sqrt(dx * dx + dy * dy), a = Math.Atan2(dy, dx), wob = .02 + .05 * (1 - corner);
                return (float)((l - R * (1 - wob + wob * Math.Cos(a * 12))) / Math.Sqrt(1 + 144 * wob * wob * .5));
            }
            return Box(dx, dy, R, corner * R);
        }

        static float Box(float x, float y, float h, float r)
        {
            float qx = Math.Abs(x) - h + r, qy = Math.Abs(y) - h + r, ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
            return (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - r;
        }

        static float Melt(float a, float b, float k) { float h = Math.Max(k - Math.Abs(a - b), 0) / k; return Math.Min(a, b) - h * h * k * .25f; }

        /// <summary>heart that fits a box of half-size R, y down.</summary>
        static float Heart(float dx, float dy, float R)
        {
            float soft = .06f, u = 2 * R / (1.207f + 2 * soft);
            float x = Math.Abs(dx / u), y = .552f - dy / u, d;
            if (x + y > 1) { float ax = x - .25f, ay = y - .75f; d = (float)Math.Sqrt(ax * ax + ay * ay) - .35355f; }
            else
            {
                float a = x * x + (y - 1) * (y - 1), m = .5f * Math.Max(x + y, 0);
                float b = (x - m) * (x - m) + (y - m) * (y - m);
                d = (float)Math.Sqrt(Math.Min(a, b)) * Math.Sign(x - y);
            }
            return (d - soft) * u;
        }

        /// <summary>how much room each shape leaves for the logo, and how far to nudge it.</summary>
        static float Room(string shape, out float nudge)
        {
            nudge = 0;
            switch (shape)
            {
                case "circle": return .9f;
                case "heart": nudge = -.07f; return .8f;
                case "hexagon": return .88f;
                case "diamond": return .72f;
                case "star": nudge = .02f; return .66f;
                case "flower": return .84f;
                case "cookie": return .9f;
                default: return 1;
            }
        }

        // ------------------------------------------------------------ the painter

        /// <summary>
        /// paints one icon at N x N in three layers: 1 background/glass, 2 logo, 3 tint + effects.
        /// small = true makes the logo bigger and drops fine texture, for 16-32px.
        /// </summary>
        public static Img Render(Logo logo, Look s, Img back, int N, bool small)
        {
            Img res = new Img(N, N);
            bool shaped = s.Shape != "none", plate = shaped && s.BgOn;
            float R = N / 2f * (float)s.PlateSize / 100f * .985f;
            if (small && shaped) R = Math.Max(R, Math.Min(N / 2f * .985f, R * 1.06f));
            float unit = N / 256f;
            float[] sdf = shaped ? Sdf(s.Shape, s.Corner, R, N) : null;

            float[] c1 = Rgb(s.Color1), c2 = Rgb(s.Color2), pc = Rgb(s.PatternColor), bc = Rgb(s.BorderColor), sc = Rgb(s.ShadowColor);
            float app = (float)s.AppColor / 100;
            if (app > 0) { MixApp(c1, logo, app); MixApp(c2, logo, app); }

            // --- layer 2: the logo, on its own N x N sheet ---
            bool art = logo.IsArt && shaped;
            float plateL = plate ? Mathf.Luma((c1[0] + c2[0]) / 2, (c1[1] + c2[1]) / 2, (c1[2] + c2[2]) / 2) : -1;
            Img ink = s.LogoOn ? Sheet(logo, s, N, R, shaped, art, small, plateL, c1, c2) : null;
            float shO = (float)s.ShadowOpacity / 100, shS = Math.Max(.6f, (float)s.ShadowSize / 100 * 22 * unit), shY = shS * .45f;

            // --- soft copies of the logo, for glass and for the shadow when there's no shape ---
            const int Q = 4; int gn = Math.Max(4, N / Q);
            bool glass = plate && s.Material != "flat", loose = !plate && shO > 0;
            Img glow = null;
            if (ink != null && (glass || loose))
            {
                float bl = (float)s.GlassBlur / 50;
                glow = ink.Resize(gn, gn).Blur(glass ? Math.Max(1, gn * .085f * (.25f + .75f * bl)) : Math.Max(1, gn * (.01f + .05f * (float)s.ShadowSize / 100)));
            }
            Img outline = ink == null || art ? null : Extras(ink, s, N, unit);

            float gl = (float)s.Glass / 100, shine = gl * (float)s.GlassShine / 50, bend = gl * (float)s.GlassBend / 50, bleed = gl * Math.Min(1.4f, .3f + .7f * (float)s.GlassBlur / 50);
            float op = (float)s.PlateOpacity / 100, ang = (float)(s.Angle * Math.PI / 180);
            float ca = (float)Math.Cos(ang), sa = (float)Math.Sin(ang);
            float patA = s.Pattern == "none" ? 0 : (float)s.PatternOpacity / 100, cell = N * (float)s.PatternSize / 100;
            float bw = (float)s.BorderWidth * unit * 1.6f, bo = (float)s.BorderOpacity / 100;
            if (small && bw > 0) bw = Math.Max(bw, .9f);
            float band = R * .34f;
            bool liquid = plate && s.Material == "liquid", frosted = plate && s.Material == "frosted";
            float backO = (float)s.BackImageOpacity / 100, bk = back == null ? 0 : Math.Min(back.W, back.H) / (2 * R);
            float layBg = (float)s.LayerBg / 100, layInk = (float)s.LayerLogo / 100, lsh = (float)s.LogoShadow / 50 * (plateL > .6f ? .13f : .3f);

            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    Px p = new Px(), top = new Px();
                    float fx = x + .5f, fy = y + .5f, cov = 1; int o = (y * N + x) * 4;
                    if (shaped) cov = Mathf.Clamp01(.5f - sdf[y * N + x]);

                    if (plate && cov > 0)
                    {
                        float d = sdf[y * N + x], nx = 0, ny = 0, t = 0, qx = fx, qy = fy;
                        if (glass)
                        {
                            Normal(sdf, N, x, y, out nx, out ny); t = Mathf.Clamp01(1 + d / band);
                            if (liquid) { float push = t * t * t * band * 1.5f * bend; qx -= nx * push; qy -= ny * push; }   // the edge bends what's behind it
                        }
                        float u = Mathf.Clamp01(.5f + ((qx - N / 2f) * ca + (qy - N / 2f) * sa) / (2 * R));
                        float a = liquid ? Mathf.Clamp01(op * (.72f + .75f * t * t)) : op;
                        p.Over(Mathf.Lerp(c1[0], c2[0], u), Mathf.Lerp(c1[1], c2[1], u), Mathf.Lerp(c1[2], c2[2], u), a);
                        if (back != null)
                        {
                            float br, bg, bb, ba;
                            back.Sample((qx - N / 2f) * bk + back.W / 2f, (qy - N / 2f) * bk + back.H / 2f, out br, out bg, out bb, out ba);
                            p.OverPre(br * backO, bg * backO, bb * backO, ba * backO);
                        }
                        if (patA > 0 && !(small && s.Pattern != "stripes" && s.Pattern != "checks"))
                        {
                            float m = Pattern(s.Pattern, qx - N / 2f, qy - N / 2f, cell) * patA;
                            if (m > 0) p.Over(pc[0], pc[1], pc[2], m);
                        }
                        if (glass && !art && glow != null)
                        {
                            float hr, hg, hb, ha;
                            glow.Sample(qx / Q, qy / Q, out hr, out hg, out hb, out ha);
                            float q = Math.Min(1, bleed * (frosted ? .5f : .38f)) * layInk;
                            p.OverPre(hr * q, hg * q, hb * q, ha * q);
                        }
                        if (frosted)
                        {
                            float v = 1 - fy / N;
                            p.Over(1, 1, 1, gl * (.05f + .17f * v * v));
                            if (!small) { float n = (Noise(x, y) - .5f) * .11f * gl; if (n > 0) p.Over(1, 1, 1, n); else p.Over(0, 0, 0, -n); }
                        }
                        Finish(ref top, d, x, y, N, nx, ny, liquid, frosted, shine, band, bw, bo, bc, unit, R);
                        p.Fade(layBg); top.Fade(layBg);
                    }
                    if (s.LogoAbove) { p.OverPre(top.R, top.G, top.B, top.A); top = new Px(); }

                    if (ink != null && layInk > 0 && (cov > 0 || !art))
                    {
                        Px l = new Px();
                        if (!shaped && glow != null && shO > 0)
                        {
                            float hr, hg, hb, ha; glow.Sample(fx / Q, (fy - shY) / Q, out hr, out hg, out hb, out ha);
                            l.Over(sc[0], sc[1], sc[2], ha * shO);
                        }
                        else if (!art && lsh > 0)
                        {
                            float off = 3.2f * unit, sum = 0;
                            for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
                                {
                                    int xx = (int)Math.Round(x + i * off * .8f), yy = (int)Math.Round(y - off + j * off * .8f);
                                    if (xx >= 0 && yy >= 0 && xx < N && yy < N) sum += ink.D[(yy * N + xx) * 4 + 3];
                                }
                            if (sum > 0) l.Over(0, 0, 0, Math.Min(1, sum / 9 * lsh));
                        }
                        if (outline != null) l.OverPre(outline.D[o], outline.D[o + 1], outline.D[o + 2], outline.D[o + 3]);
                        l.OverPre(ink.D[o], ink.D[o + 1], ink.D[o + 2], ink.D[o + 3]);
                        l.Fade(layInk); p.OverPre(l.R, l.G, l.B, l.A);
                    }
                    p.OverPre(top.R, top.G, top.B, top.A);
                    if (shaped && (plate || art)) p.Fade(cov);

                    if (plate && cov < 1 && shO > 0)   // drop shadow, outside the shape only
                    {
                        int sy = (int)(y - shY); float sd = sy < 0 ? R : sdf[sy * N + x], f = Mathf.Clamp01(1 - (sd + shS * .35f) / (shS * 1.35f));
                        float edge = Math.Min(Math.Min(x, y), Math.Min(N - 1 - x, N - 1 - y)) / (4 * unit + 1), sh = f * f * shO * Mathf.Clamp01(edge) * (1 - cov) * layBg, k = sh * (1 - p.A);
                        p.R += sc[0] * k; p.G += sc[1] * k; p.B += sc[2] * k; p.A += k;
                    }
                    res.D[o] = p.R; res.D[o + 1] = p.G; res.D[o + 2] = p.B; res.D[o + 3] = p.A;
                }
            if (s.FxOn && s.LayerFx > 0) Effects(res, s, small, unit);
            return res;
        }

        static void Normal(float[] sdf, int N, int x, int y, out float nx, out float ny)
        {
            int xl = Math.Max(0, x - 1), xr = Math.Min(N - 1, x + 1), yu = Math.Max(0, y - 1), yd = Math.Min(N - 1, y + 1);
            nx = sdf[y * N + xr] - sdf[y * N + xl]; ny = sdf[yd * N + x] - sdf[yu * N + x];
            float len = (float)Math.Sqrt(nx * nx + ny * ny); if (len > 1e-4f) { nx /= len; ny /= len; }
        }

        /// <summary>recoloured, sized, moved and rotated logo.</summary>
        static Img Sheet(Logo logo, Look s, int N, float R, bool shaped, bool art, bool small, float plateL, float[] c1, float[] c2)
        {
            float nudge, box = shaped ? 2 * R * (float)s.LogoSize / 100f * Room(s.Shape, out nudge) : N * .98f * (float)s.LogoSize / 100f;
            if (!shaped) nudge = 0; else Room(s.Shape, out nudge);
            if (small && shaped) box *= 1.12f;
            if (art) { box = 2 * R + 2; nudge = 0; }
            if (!shaped)
            {
                // fits the square up to 110, past that it's meant to spill over
                float extra = N * .98f * Math.Max(0, (float)s.LogoSize - 110) / 100f; box = Math.Min(box - extra, N);
                if (s.LogoOutline > 0) box = Math.Min(box, N * (.97f - (float)s.LogoOutline * .016f)); box += extra;
            }
            float k = box / Math.Max(logo.Glyph.W, logo.Glyph.H); if (art) k = box / Math.Min(logo.Glyph.W, logo.Glyph.H);
            int gw = Math.Max(1, (int)Math.Round(logo.Glyph.W * k)), gh = Math.Max(1, (int)Math.Round(logo.Glyph.H * k));
            Img g = Paint(logo, s, logo.Sized(gw, gh), plateL, art, c1, c2);
            float cx = N / 2f + (art ? 0 : (float)s.LogoX / 100 * N), cy = N / 2f + nudge * R + (art ? 0 : (float)s.LogoY / 100 * N);
            Img sheet = new Img(N, N); double rot = art ? 0 : s.LogoRotate * Math.PI / 180;
            if (Math.Abs(rot) < .001 && !s.LogoFlip) { Blit(sheet, g, (int)Math.Round(cx - gw / 2f), (int)Math.Round(cy - gh / 2f)); return sheet; }
            float ca = (float)Math.Cos(rot), sa = (float)Math.Sin(rot), dir = s.LogoFlip ? -1 : 1;
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    float dx = x + .5f - cx, dy = y + .5f - cy, r, gg, b, a;
                    g.Sample((dx * ca + dy * sa) * dir + gw / 2f, -dx * sa + dy * ca + gh / 2f, out r, out gg, out b, out a);
                    int o = (y * N + x) * 4; sheet.D[o] = r; sheet.D[o + 1] = gg; sheet.D[o + 2] = b; sheet.D[o + 3] = a;
                }
            return sheet;
        }

        /// <summary>sticker outline + glow behind the logo.</summary>
        static Img Extras(Img ink, Look s, int N, float unit)
        {
            if (s.LogoOutline <= 0 && s.LogoGlow <= 0) return null;
            Img r = new Img(N, N);
            if (s.LogoGlow > 0)
            {
                float[] c = Rgb(s.LogoGlowColor); float k = (float)s.LogoGlow / 100;
                Img h = ink.Resize(Math.Max(4, N / 2), Math.Max(4, N / 2)).Blur(Math.Max(1, N * .5f * (.02f + .05f * k)));
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        float a, b, g, q; h.Sample((x + .5f) * h.W / N, (y + .5f) * h.H / N, out q, out g, out b, out a);
                        a = Mathf.Clamp01(a * (1 + 2.2f * k)) * Math.Min(1, k * 1.4f); int o = (y * N + x) * 4;
                        r.D[o] = c[0] * a; r.D[o + 1] = c[1] * a; r.D[o + 2] = c[2] * a; r.D[o + 3] = a;
                    }
            }
            if (s.LogoOutline > 0)
            {
                float[] c = Rgb(s.LogoOutlineColor), d = new float[N * N]; float w = Math.Max(.7f, (float)s.LogoOutline * 1.7f * unit);
                for (int i = 0; i < d.Length; i++) { float a = ink.D[i * 4 + 3]; d[i] = a > .5f ? .5f - a : (a > .02f ? .5f - a + .02f : 1e6f); }
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { int i = y * N + x; if (x > 0) Near(d, i, i - 1, 1); if (y > 0) { Near(d, i, i - N, 1); if (x > 0) Near(d, i, i - N - 1, 1.414f); if (x < N - 1) Near(d, i, i - N + 1, 1.414f); } }
                for (int y = N - 1; y >= 0; y--) for (int x = N - 1; x >= 0; x--) { int i = y * N + x; if (x < N - 1) Near(d, i, i + 1, 1); if (y < N - 1) { Near(d, i, i + N, 1); if (x < N - 1) Near(d, i, i + N + 1, 1.414f); if (x > 0) Near(d, i, i + N - 1, 1.414f); } }
                for (int i = 0; i < d.Length; i++)
                {
                    float a = Mathf.Clamp01(w + .5f - d[i]), k = 1 - a; if (a <= 0) continue; int o = i * 4;
                    r.D[o] = c[0] * a + r.D[o] * k; r.D[o + 1] = c[1] * a + r.D[o + 1] * k; r.D[o + 2] = c[2] * a + r.D[o + 2] * k; r.D[o + 3] = a + r.D[o + 3] * k;
                }
            }
            return r;
        }
        static void Near(float[] d, int i, int j, float s) { if (d[j] + s < d[i]) d[i] = d[j] + s; }

        /// <summary>highlights and border of the background layer.</summary>
        static void Finish(ref Px p, float d, int x, int y, int N, float nx, float ny, bool liquid, bool frosted, float gl, float band, float bw, float bo, float[] bc, float unit, float R)
        {
            if (liquid || frosted)
            {
                float lit = -(nx * .55f + ny * .835f);                 // light from the top-left
                if (liquid)
                {
                    float rimW = Math.Max(1.1f, 4.2f * unit), rim = Mathf.Clamp01(1 - Math.Abs(d + rimW * .55f) / rimW);
                    float both = (float)Math.Pow(Math.Abs(lit), 2.2) * (lit > 0 ? 1 : .62f);
                    float hx = (x - N * .5f) / (R * 1.15f), hy = (y - (N * .5f - R * .98f)) / (R * .8f), h = 1 - hx * hx - hy * hy;   // soft top shine
                    if (h > 0) p.Over(1, 1, 1, Mathf.Clamp01(Mathf.Smooth(0, 1, h) * .2f * gl));
                    float inner = Mathf.Clamp01(1 + d / (band * .85f)); inner = inner * inner * inner;
                    if (lit > 0) p.Over(1, 1, 1, Mathf.Clamp01(inner * lit * .3f * gl)); else p.Over(0, 0, 0, Mathf.Clamp01(inner * -lit * .16f * gl));
                    p.Over(1, 1, 1, Mathf.Clamp01(rim * gl * (.16f + .95f * both)));
                }
                else
                {
                    float rimW = Math.Max(1f, 2.4f * unit), rim = Mathf.Clamp01(1 - Math.Abs(d + rimW * .5f) / rimW);
                    p.Over(1, 1, 1, Mathf.Clamp01(rim * gl * (.14f + .42f * Math.Max(0, lit))));
                }
            }
            if (bw > 0 && bo > 0) { float m = Mathf.Clamp01(d + bw + .5f) * bo; if (m > 0) p.Over(bc[0], bc[1], bc[2], m); }
        }

        // ------------------------------------------------------------ layer 3: tint + effects

        static readonly float[] sparkX = { .8f, .2f, .87f, .13f, .66f, .36f }, sparkY = { .2f, .27f, .62f, .74f, .88f, .1f }, sparkS = { .15f, .1f, .075f, .085f, .065f, .06f };

        static void Effects(Img m, Look s, bool small, float unit)
        {
            float mix = (float)s.LayerFx / 100, tint = (float)s.TintStrength / 100, sat = (float)s.FxSaturation / 100, con = (float)s.Contrast / 100, vig = (float)s.Vignette / 100;
            float grain = small ? 0 : (float)s.Grain / 100, scan = small ? 0 : (float)s.Scanlines / 100, spark = small ? 0 : (float)s.Sparkles / 100;
            double hue = s.Hue * Math.PI / 180;
            if (tint == 0 && sat == 1 && con == 1 && vig == 0 && grain == 0 && scan == 0 && spark == 0 && hue == 0) return;
            float[] tc = Rgb(s.TintColor); float hc = (float)Math.Cos(hue), hs = (float)Math.Sin(hue), step = Math.Max(3, 7 * unit); int N = m.W;
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    int o = (y * N + x) * 4; float a = m.D[o + 3];
                    if (a > .002f)
                    {
                        float r0 = m.D[o] / a, g0 = m.D[o + 1] / a, b0 = m.D[o + 2] / a, r = r0, g = g0, b = b0;
                        if (hue != 0)
                        {
                            float Y = Mathf.Luma(r, g, b), I = .596f * r - .274f * g - .322f * b, Qq = .211f * r - .523f * g + .312f * b, i2 = I * hc - Qq * hs, q2 = I * hs + Qq * hc;
                            r = Y + .956f * i2 + .621f * q2; g = Y - .272f * i2 - .647f * q2; b = Y - 1.106f * i2 + 1.703f * q2;
                        }
                        float l = Mathf.Luma(r, g, b);
                        if (sat != 1) { r = l + (r - l) * sat; g = l + (g - l) * sat; b = l + (b - l) * sat; }
                        if (con != 1) { r = (r - .5f) * con + .5f; g = (g - .5f) * con + .5f; b = (b - .5f) * con + .5f; }
                        r = Mathf.Clamp01(r); g = Mathf.Clamp01(g); b = Mathf.Clamp01(b);
                        if (tint > 0)
                        {
                            l = Mathf.Luma(r, g, b);
                            r = Mathf.Lerp(r, Blend(s.TintMode, r, tc[0], l), tint); g = Mathf.Lerp(g, Blend(s.TintMode, g, tc[1], l), tint); b = Mathf.Lerp(b, Blend(s.TintMode, b, tc[2], l), tint);
                        }
                        if (vig > 0) { float dx = (x + .5f) / N * 2 - 1, dy = (y + .5f) / N * 2 - 1, v = 1 - vig * .75f * Mathf.Smooth(.25f, 1.25f, dx * dx + dy * dy); r *= v; g *= v; b *= v; }
                        if (scan > 0) { float v = (y % step) / step < .45f ? 1 - scan * .5f : 1; r *= v; g *= v; b *= v; }
                        if (grain > 0) { float n = (Noise(x, y) - .5f) * .5f * grain; r += n; g += n; b += n; }
                        m.D[o] = Mathf.Clamp01(Mathf.Lerp(r0, r, mix)) * a; m.D[o + 1] = Mathf.Clamp01(Mathf.Lerp(g0, g, mix)) * a; m.D[o + 2] = Mathf.Clamp01(Mathf.Lerp(b0, b, mix)) * a;
                    }
                    if (spark > 0)
                    {
                        float w = 0;
                        for (int i = 0; i < sparkX.Length; i++)
                        {
                            float size = sparkS[i] * N * Mathf.Clamp01(spark * 7 - i) * (.6f + .5f * spark); if (size < 1) continue;
                            float dx = Math.Abs(x + .5f - sparkX[i] * N), dy = Math.Abs(y + .5f - sparkY[i] * N); if (dx > size || dy > size) continue;
                            float q = (float)(Math.Sqrt(dx / size) + Math.Sqrt(dy / size)); w = Math.Max(w, Mathf.Clamp01((1 - q) * size * .45f));
                        }
                        w *= mix; if (w > 0) { float k = 1 - w; m.D[o] = w + m.D[o] * k; m.D[o + 1] = w + m.D[o + 1] * k; m.D[o + 2] = w + m.D[o + 2] * k; m.D[o + 3] = w + m.D[o + 3] * k; }
                    }
                }
        }

        static float Blend(string mode, float c, float t, float l)
        {
            if (mode == "multiply") return c * t;
            if (mode == "screen") return 1 - (1 - c) * (1 - t);
            if (mode == "recolor") return l < .5f ? t * 2 * l : Mathf.Lerp(t, 1, 2 * l - 1);
            return t;
        }

        static float Noise(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
        }

        static float Pattern(string kind, float x, float y, float cell)
        {
            if (kind == "stripes")
            {
                float v = (x + y) * .7071f / cell; v -= (float)Math.Floor(v);
                return Mathf.Clamp01((.25f - Math.Abs(v - .5f)) * cell + .5f);
            }
            if (kind == "waves")
            {
                float v = (y + (float)Math.Sin(x / cell * Math.PI * 1.2f) * cell * .22f) / cell; v -= (float)Math.Floor(v);
                return Mathf.Clamp01((.2f - Math.Abs(v - .5f)) * cell + .5f);
            }
            if (kind == "checks")
            {
                float a = x / cell, b = y / cell; a -= (float)Math.Floor(a); b -= (float)Math.Floor(b);
                float ea = Mathf.Clamp01((.25f - Math.Abs(a - .5f)) * cell + .5f), eb = Mathf.Clamp01((.25f - Math.Abs(b - .5f)) * cell + .5f);
                return ea * eb + (1 - ea) * (1 - eb);
            }
            // staggered grid, same layout as the ddlc menu background
            float u = (x + y) * .7071f / cell, w = (y - x) * .7071f / cell;
            u -= (float)Math.Round(u); w -= (float)Math.Round(w);
            float px = (u - w) * .7071f * cell, py = (u + w) * .7071f * cell;
            float d = kind == "hearts" ? Heart(px, py, cell * .31f) : kind == "stars" ? Shape("star", px, py, cell * .36f, .2f) : (float)Math.Sqrt(px * px + py * py) - cell * .27f;
            return Mathf.Clamp01(.5f - d);
        }

        static void MixApp(float[] c, Logo l, float amt)
        {
            float k = .3f + .75f * Mathf.Luma(c[0], c[1], c[2]);
            c[0] = Mathf.Lerp(c[0], Mathf.Clamp01(l.DomR * k), amt); c[1] = Mathf.Lerp(c[1], Mathf.Clamp01(l.DomG * k), amt); c[2] = Mathf.Lerp(c[2], Mathf.Clamp01(l.DomB * k), amt);
        }

        static void Blit(Img d, Img s, int ox, int oy)
        {
            for (int y = 0; y < s.H; y++)
            {
                int yy = y + oy; if (yy < 0 || yy >= d.H) continue;
                int x0 = Math.Max(0, -ox), x1 = Math.Min(s.W, d.W - ox); if (x1 > x0) Array.Copy(s.D, (y * s.W + x0) * 4, d.D, (yy * d.W + ox + x0) * 4, (x1 - x0) * 4);
            }
        }

        /// <summary>dark, richer version of a pale plate colour (pink -> deep rose).</summary>
        static float[] Deep(float[] a, float[] b)
        {
            float[] m = new float[3]; float hi = 0, lo = 1;
            for (int c = 0; c < 3; c++) { m[c] = (a[c] + b[c]) / 2; hi = Math.Max(hi, m[c]); lo = Math.Min(lo, m[c]); }
            for (int c = 0; c < 3; c++) m[c] = hi - lo < .04f ? .16f : .16f + .56f * (m[c] - lo) / (hi - lo);
            return m;
        }

        /// <summary>recolours the logo.</summary>
        static Img Paint(Logo logo, Look s, Img src, float plateL, bool art, float[] c1, float[] c2)
        {
            Img g = src.Copy();
            float[] d = g.D, h = Rgb(s.LogoColor1), lo = Rgb(s.LogoColor2);
            float sat = (float)s.Saturation / 100, bri = (float)s.Brightness / 100, rc = (float)s.LogoMix / 100;
            float range = logo.LumaHigh - logo.LumaLow;
            bool plain = range < .14f;    // one-colour logo, no shading to keep
            bool flip = false, light = plateL > .72f;
            float dim = art ? 1 - (float)s.ArtDim / 100 * .8f : 1;
            float[] deep = Deep(c1, c2);
            if (s.AutoContrast && !art && !logo.Photo && plateL >= 0 && s.LogoMode == "original")
                flip = (plateL < .42f && logo.LumaMean < .24f) || (plateL > .72f && logo.LumaMean > .84f);

            for (int i = 0; i < d.Length; i += 4)
            {
                float a = d[i + 3]; if (a <= .0005f) continue;
                float r = d[i] / a, gg = d[i + 1] / a, b = d[i + 2] / a, l = Mathf.Luma(r, gg, b);
                if (s.LogoMode == "original")
                {
                    if (flip && light)   // white logo on a pale plate: use a deep version of the plate's own colour
                    {
                        float v = Mathf.Clamp01((1 - l) * 1.4f);
                        r = Mathf.Lerp(deep[0], 1, v); gg = Mathf.Lerp(deep[1], 1, v); b = Mathf.Lerp(deep[2], 1, v); l = Mathf.Luma(r, gg, b);
                    }
                    else if (flip)   // same hue, opposite lightness: black logos stay readable on dark plates
                    {
                        float mid = (Math.Max(r, Math.Max(gg, b)) + Math.Min(r, Math.Min(gg, b))) / 2, add = (1 - 2 * mid) * .94f;
                        r += add; gg += add; b += add; l = Mathf.Luma(r, gg, b);
                    }
                    r = l + (r - l) * sat; gg = l + (gg - l) * sat; b = l + (b - l) * sat;
                }
                else
                {
                    float t = plain ? 1 : Mathf.Clamp01((l - logo.LumaLow) / range);
                    float tr = h[0], tg = h[1], tb = h[2];
                    if (s.LogoMode == "tint") { tr = Mathf.Lerp(lo[0], h[0], t); tg = Mathf.Lerp(lo[1], h[1], t); tb = Mathf.Lerp(lo[2], h[2], t); }
                    else a *= Mathf.Lerp(1, .4f + .6f * t, rc);
                    r = Mathf.Lerp(r, tr, rc); gg = Mathf.Lerp(gg, tg, rc); b = Mathf.Lerp(b, tb, rc);
                }
                r *= dim; gg *= dim; b *= dim;
                d[i] = Mathf.Clamp01(r * bri) * a; d[i + 1] = Mathf.Clamp01(gg * bri) * a; d[i + 2] = Mathf.Clamp01(b * bri) * a; d[i + 3] = a;
            }
            return g;
        }

        /// <summary>all the sizes windows asks for, drawn separately so the tiny ones stay clear.</summary>
        public static byte[] RenderIco(Logo logo, Look s, Img back)
        {
            Img big = Render(logo, s, back, 256, false), mini = Render(logo, s, back, 128, true);
            List<Img> frames = new List<Img>();
            foreach (int n in Imaging.IcoSizes) frames.Add(n == 256 ? big : (n <= 32 ? mini : big).Resize(n, n));
            return Imaging.Ico(frames);
        }
    }
}
