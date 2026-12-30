using System;
using System.Collections.Generic;

namespace Sayorcons
{
    /// <summary>
    /// pulls the subject out of full-picture icons (game covers) where there's no plain plate to remove.
    /// first tries flat backgrounds with 1-3 colours, then a grabcut-style split for real artwork.
    /// </summary>
    public static class Subject
    {
        /// <summary>sure = 0..1, how clean the split looks. under .5 means don't trust it.</summary>
        public static Img Cut(Img m, out float sure)
        {
            Img f = Flat(m);
            if (f != null) { sure = 1; return f; }
            return Split(m, out sure);
        }

        // ------------------------------------------------------------ flat colour backgrounds

        static Img Flat(Img m)
        {
            int w = m.W, h = m.H, band = Math.Max(3, (int)(Math.Min(w, h) * .05f));
            List<int> ring = new List<int>();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    if (Math.Min(Math.Min(x, y), Math.Min(w - 1 - x, h - 1 - y)) < band && m.D[(y * w + x) * 4 + 3] > .9f) ring.Add(y * w + x);
            if (ring.Count < 100) return null;

            // biggest colour groups along the edge
            List<float[]> cols = new List<float[]>();
            List<int> left = new List<int>(ring); int covered = 0;
            while (cols.Count < 3 && left.Count > ring.Count * .1)
            {
                int best = -1, bestN = 0;
                for (int k = 0; k < left.Count; k += Math.Max(1, left.Count / 60))
                {
                    int n = 0; for (int j = 0; j < left.Count; j += 3) if (D(m, left[k], m, left[j]) < .09f) n++;
                    if (n > bestN) { bestN = n; best = left[k]; }
                }
                if (bestN * 3 < ring.Count * .1) break;
                float[] c = new float[3]; int cnt = 0; List<int> rest = new List<int>();
                foreach (int i in left) if (D(m, best, m, i) < .11f) { for (int q = 0; q < 3; q++) c[q] += m.D[i * 4 + q]; cnt++; } else rest.Add(i);
                for (int q = 0; q < 3; q++) c[q] /= cnt;
                cols.Add(c); covered += cnt; left = rest;
            }
            if (cols.Count == 0 || covered < ring.Count * .8) return null;

            Img r = new Img(w, h); double kept = 0, area = 0, edgeKept = 0;
            for (int i = 0; i < w * h; i++)
            {
                float a = m.D[i * 4 + 3]; if (a <= 0) continue; area += a;
                float bestD = 9; float[] bg = null;
                for (int p = 0; p < cols.Count; p++) for (int q = p; q < cols.Count; q++)
                    {
                        float[] near; float d = Seg(m.D, i * 4, a, cols[p], cols[q], out near);   // also matches blends where two backgrounds meet
                        if (d < bestD) { bestD = d; bg = near; }
                    }
                float k = Mathf.Smooth(.07f, .24f, bestD); if (k <= 0) continue;
                for (int c = 0; c < 3; c++) r.D[i * 4 + c] = Mathf.Clamp01((m.D[i * 4 + c] / a - (1 - k) * bg[c]) / Math.Max(k, .2f)) * a * k;
                r.D[i * 4 + 3] = a * k; kept += a * k;
            }
            foreach (int i in ring) edgeKept += r.D[i * 4 + 3];
            double f = kept / area;
            if (f < .06 || f > .7 || edgeKept > ring.Count * .3) return null;
            // a bright background colour that also fills a big closed-in area is probably part of the subject
            // (geometry dash: orange frame, orange cube). let the smarter split decide those.
            return Enclosed(r, m) > .06 || Crisp(r) < .62 ? null : r;
        }

        /// <summary>biggest removed colourful area that doesn't touch the edge, as a share of the picture.</summary>
        static double Enclosed(Img r, Img m)
        {
            int w = r.W, h = r.H, max = 0; bool[] seen = new bool[w * h]; Stack<int> st = new Stack<int>();
            for (int s = 0; s < w * h; s++)
            {
                if (seen[s] || r.D[s * 4 + 3] > .3f) continue;
                int n = 0; bool edge = false; double vivid = 0; st.Push(s); seen[s] = true;
                while (st.Count > 0)
                {
                    int i = st.Pop(), x = i % w, y = i / w, o = i * 4; n++;
                    vivid += Math.Max(m.D[o], Math.Max(m.D[o + 1], m.D[o + 2])) - Math.Min(m.D[o], Math.Min(m.D[o + 1], m.D[o + 2]));
                    if (x == 0 || y == 0 || x == w - 1 || y == h - 1) edge = true;
                    if (x > 0) Try(i - 1, r, seen, st); if (x < w - 1) Try(i + 1, r, seen, st); if (y > 0) Try(i - w, r, seen, st); if (y < h - 1) Try(i + w, r, seen, st);
                }
                if (!edge && vivid > n * .25) max = Math.Max(max, n);
            }
            return (double)max / (w * h);
        }
        static void Try(int i, Img r, bool[] seen, Stack<int> st) { if (!seen[i] && r.D[i * 4 + 3] <= .3f) { seen[i] = true; st.Push(i); } }

        /// <summary>share of the cut-out that's solid instead of half see-through mush.</summary>
        static double Crisp(Img r)
        {
            int any = 0, full = 0;
            for (int i = 3; i < r.D.Length; i += 4) { if (r.D[i] > .05f) any++; if (r.D[i] > .9f) full++; }
            return any == 0 ? 0 : (double)full / any;
        }

        static float D(Img a, int i, Img b, int j)
        {
            float s = 0; for (int c = 0; c < 3; c++) { float d = a.D[i * 4 + c] - b.D[j * 4 + c]; s += d * d; }
            return (float)Math.Sqrt(s / 1.6f);
        }

        static float Seg(float[] d, int o, float a, float[] p, float[] q, out float[] near)
        {
            float dot = 0, len = 0;
            for (int c = 0; c < 3; c++) { float e = q[c] - p[c]; dot += (d[o + c] / a - p[c]) * e; len += e * e; }
            float t = len < 1e-6f ? 0 : Mathf.Clamp01(dot / len), s = 0; near = new float[3];
            for (int c = 0; c < 3; c++) { near[c] = p[c] + (q[c] - p[c]) * t; float e = d[o + c] / a - near[c]; s += e * e; }
            return (float)Math.Sqrt(s / 1.6f);
        }

        // ------------------------------------------------------------ grabcut-style split

        const int K = 6;
        sealed class Mix { public double[] W = new double[K]; public double[,] M = new double[K, 3], V = new double[K, 3]; }

        static Img Split(Img m, out float sure)
        {
            float sc = 100f / Math.Max(m.W, m.H);
            int w = Math.Max(8, (int)(m.W * sc)), h = Math.Max(8, (int)(m.H * sc)), n = w * h;
            Img s = m.Resize(w, h);
            float[] f = new float[n * 3];
            for (int i = 0; i < n; i++)
            {
                float a = Math.Max(.01f, s.D[i * 4 + 3]), r = s.D[i * 4] / a, g = s.D[i * 4 + 1] / a, b = s.D[i * 4 + 2] / a, l = Mathf.Luma(r, g, b);
                f[i * 3] = l; f[i * 3 + 1] = (r - l) * 1.3f; f[i * 3 + 2] = (b - l) * 1.1f;
            }
            float[] rad = new float[n]; bool[] hard = new bool[n], fg = new bool[n];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                {
                    int i = y * w + x; float dx = (x + .5f) / w * 2 - 1, dy = (y + .5f) / h * 2 - 1;
                    if (dy > 0) dy *= .82f;                                   // people and things usually stand on the bottom edge
                    rad[i] = (float)Math.Pow(Math.Pow(Math.Abs(dx), 2.6) + Math.Pow(Math.Abs(dy), 2.6), 1 / 2.6);
                    int bd = Math.Min(Math.Min(x, y), w - 1 - x);
                    hard[i] = bd < 3 || (y > h - 4 && Math.Abs(dx) > .7f) || s.D[i * 4 + 3] < .5f;
                    fg[i] = !hard[i] && rad[i] < .72f;
                }

            // edge strengths
            int[] ox = { 1, 0, 1, -1 }, oy = { 0, 1, 1, 1 };
            double sum = 0; int cnt = 0;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int e = 0; e < 4; e++)
                    { int xx = x + ox[e], yy = y + oy[e]; if (xx < 0 || xx >= w || yy >= h) continue; sum += Q(f, y * w + x, yy * w + xx); cnt++; }
            double beta = 1 / (2 * Math.Max(1e-6, sum / cnt));

            Flow flow = null;
            for (int round = 0; round < 6; round++)
            {
                Mix F = Fit(f, fg, true), B = Fit(f, fg, false);
                flow = new Flow(w, h);
                for (int i = 0; i < n; i++)
                {
                    double cf = -Math.Log(P(F, f, i) + 1e-4), cb = -Math.Log(P(B, f, i) + 1e-4);
                    cf += Math.Max(0, rad[i] - .62) * 7; cb += Math.Max(0, .5 - rad[i]) * 5;
                    flow.T[i] = hard[i] ? -1e6 : Math.Max(-12, Math.Min(12, cb - cf));
                }
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int e = 0; e < 4; e++)
                        {
                            int xx = x + ox[e], yy = y + oy[e]; if (xx < 0 || xx >= w || yy >= h) continue;
                            int i = y * w + x, j = yy * w + xx;
                            flow.Link(i, e, 14 * Math.Exp(-beta * Q(f, i, j)) / (e < 2 ? 1 : 1.414) + .35);
                        }
                bool[] next = flow.Solve(); int diff = 0, on = 0;
                for (int i = 0; i < n; i++) { if (next[i] != fg[i]) diff++; if (next[i]) on++; }
                if (on < n * .02) break;
                fg = next;
                if (diff < n * .002) break;
            }
            Tidy(fg, w, h);

            Img res = Matte(m, fg, w, h, out sure); res.Photo = true;
            int area = 0, side = 0;
            for (int i = 0; i < n; i++) if (fg[i]) { area++; int x = i % w; if (x < 5 || x > w - 6 || i / w < 5) side++; }
            float fr = (float)area / n;
            sure *= Mathf.Smooth(.04f, .1f, fr) * (1 - Mathf.Smooth(.6f, .74f, fr)) * (1 - Mathf.Smooth(.1f, .5f, side / (2f * h + w)));
            return res;
        }

        static double Q(float[] f, int i, int j) { double s = 0; for (int c = 0; c < 3; c++) { double d = f[i * 3 + c] - f[j * 3 + c]; s += d * d; } return s; }

        static Mix Fit(float[] f, bool[] mask, bool want)
        {
            List<int> px = new List<int>(); for (int i = 0; i < mask.Length; i++) if (mask[i] == want) px.Add(i);
            Mix g = new Mix(); if (px.Count == 0) return g;
            // spread-out seeds, then k-means
            double[,] c = new double[K, 3]; double[] far = new double[px.Count];
            for (int q = 0; q < 3; q++) c[0, q] = f[px[px.Count / 2] * 3 + q];
            for (int i = 0; i < far.Length; i++) far[i] = 1e9;
            for (int k = 1; k < K; k++)
            {
                int best = 0;
                for (int i = 0; i < px.Count; i++) { far[i] = Math.Min(far[i], DC(f, px[i], c, k - 1)); if (far[i] > far[best]) best = i; }
                for (int q = 0; q < 3; q++) c[k, q] = f[px[best] * 3 + q];
            }
            int[] own = new int[px.Count];
            for (int it = 0; it < 8; it++)
            {
                double[,] s = new double[K, 3]; int[] n = new int[K];
                for (int i = 0; i < px.Count; i++)
                {
                    int b = 0; double bd = 1e9; for (int k = 0; k < K; k++) { double d = DC(f, px[i], c, k); if (d < bd) { bd = d; b = k; } }
                    own[i] = b; n[b]++; for (int q = 0; q < 3; q++) s[b, q] += f[px[i] * 3 + q];
                }
                for (int k = 0; k < K; k++) if (n[k] > 0) for (int q = 0; q < 3; q++) c[k, q] = s[k, q] / n[k];
            }
            for (int i = 0; i < px.Count; i++) { int k = own[i]; g.W[k]++; for (int q = 0; q < 3; q++) { double d = f[px[i] * 3 + q] - c[k, q]; g.V[k, q] += d * d; } }
            for (int k = 0; k < K; k++) { for (int q = 0; q < 3; q++) { g.M[k, q] = c[k, q]; g.V[k, q] = g.V[k, q] / Math.Max(1, g.W[k]) + .0016; } g.W[k] /= px.Count; }
            return g;
        }

        static double DC(float[] f, int i, double[,] c, int k) { double s = 0; for (int q = 0; q < 3; q++) { double d = f[i * 3 + q] - c[k, q]; s += d * d; } return s; }

        static double P(Mix g, float[] f, int i)
        {
            double p = 0;
            for (int k = 0; k < K; k++)
            {
                if (g.W[k] <= 0) continue;
                double e = 0, det = 1; for (int q = 0; q < 3; q++) { double d = f[i * 3 + q] - g.M[k, q]; e += d * d / g.V[k, q]; det *= g.V[k, q]; }
                p += g.W[k] * Math.Exp(-.5 * e) / Math.Sqrt(det) * .001;
            }
            return p;
        }

        /// <summary>keeps the main pieces, drops crumbs, fills pinholes.</summary>
        static void Tidy(bool[] fg, int w, int h)
        {
            foreach (bool val in new bool[] { true, false })
            {
                int[] id = new int[fg.Length]; List<List<int>> parts = new List<List<int>>(); List<bool> edge = new List<bool>();
                for (int s = 0; s < fg.Length; s++)
                {
                    if (fg[s] != val || id[s] != 0) continue;
                    List<int> p = new List<int>(); p.Add(s); id[s] = parts.Count + 1; bool e = false;
                    for (int q = 0; q < p.Count; q++)
                    {
                        int x = p[q] % w, y = p[q] / w; if (x == 0 || y == 0 || x == w - 1 || y == h - 1) e = true;
                        if (x > 0) Go(p[q] - 1, fg, val, id, p, parts.Count + 1); if (x < w - 1) Go(p[q] + 1, fg, val, id, p, parts.Count + 1);
                        if (y > 0) Go(p[q] - w, fg, val, id, p, parts.Count + 1); if (y < h - 1) Go(p[q] + w, fg, val, id, p, parts.Count + 1);
                    }
                    parts.Add(p); edge.Add(e);
                }
                int max = 0; foreach (List<int> p in parts) max = Math.Max(max, p.Count);
                for (int k = 0; k < parts.Count; k++)
                    if (val ? parts[k].Count < max * .1 : (!edge[k] && parts[k].Count < fg.Length * .006)) foreach (int i in parts[k]) fg[i] = !val;
            }
        }
        static void Go(int j, bool[] fg, bool val, int[] id, List<int> p, int me) { if (fg[j] == val && id[j] == 0) { id[j] = me; p.Add(j); } }

        /// <summary>full-size soft edge: each border pixel gets split between the colours just inside and just outside.</summary>
        static Img Matte(Img m, bool[] fg, int w, int h, out float sure)
        {
            Img lo = new Img(w, h); for (int i = 0; i < fg.Length; i++) lo.D[i * 4 + 3] = fg[i] ? 1 : 0;
            Img up = lo.Resize(m.W, m.H).Blur(1);
            Img inn = new Img(m.W, m.H), ou = new Img(m.W, m.H);
            for (int i = 0; i < m.W * m.H; i++)
            {
                float a = up.D[i * 4 + 3], ma = m.D[i * 4 + 3];
                if (ma < .5f) continue;
                Img t = a > .97f ? inn : a < .03f ? ou : null; if (t == null) continue;
                for (int c = 0; c < 3; c++) t.D[i * 4 + c] = m.D[i * 4 + c] / ma; t.D[i * 4 + 3] = 1;
            }
            Img bi = inn.Blur(4), bo = ou.Blur(4), r = new Img(m.W, m.H); double con = 0; int nb = 0;
            for (int i = 0; i < m.W * m.H; i++)
            {
                float a = up.D[i * 4 + 3], ma = m.D[i * 4 + 3]; if (a < .01f || ma <= 0) continue;
                float[] col = { m.D[i * 4] / ma, m.D[i * 4 + 1] / ma, m.D[i * 4 + 2] / ma };
                if (a < .99f && bi.D[i * 4 + 3] > .01f && bo.D[i * 4 + 3] > .01f)
                {
                    float dot = 0, len = 0; float[] B = new float[3];
                    for (int c = 0; c < 3; c++) { float F = bi.D[i * 4 + c] / bi.D[i * 4 + 3]; B[c] = bo.D[i * 4 + c] / bo.D[i * 4 + 3]; dot += (col[c] - B[c]) * (F - B[c]); len += (F - B[c]) * (F - B[c]); }
                    float dist = (float)Math.Sqrt(len / 1.6f), k = Mathf.Smooth(.06f, .22f, dist);
                    float al = Mathf.Lerp(a, Mathf.Clamp01(dot / Math.Max(len, 1e-4f)) * Mathf.Smooth(.0f, .35f, a), k);
                    if (a > .3f && a < .7f) { con += dist; nb++; }
                    a = al;
                    if (a < .01f) continue;
                    for (int c = 0; c < 3; c++) col[c] = Mathf.Clamp01((col[c] - (1 - a) * B[c]) / Math.Max(a, .3f));
                }
                for (int c = 0; c < 3; c++) r.D[i * 4 + c] = col[c] * a * ma; r.D[i * 4 + 3] = a * ma;
            }
            sure = nb == 0 ? 0 : Mathf.Smooth(.05f, .3f, (float)(con / nb));
            return r;
        }

        // ------------------------------------------------------------ max-flow on a pixel grid (dinic)

        sealed class Flow
        {
            readonly int w, n; public readonly double[] T; readonly double[] cap; readonly int[] off;
            public Flow(int w, int h) { this.w = w; n = w * h; T = new double[n]; cap = new double[n * 8]; off = new int[] { 1, w, w + 1, w - 1, -1, -w, -w - 1, -w + 1 }; }
            public void Link(int i, int e, double c) { cap[i * 8 + e] = c; cap[(i + off[e]) * 8 + e + 4] = c; }

            /// <summary>true = on the subject's side.</summary>
            public bool[] Solve()
            {
                int[] lev = new int[n], q = new int[n], it = new int[n], path = new int[n + 1], arc = new int[n + 1];
                const double E = 1e-7;
                while (true)
                {
                    int a = 0, b = 0; bool sink = false;
                    for (int i = 0; i < n; i++) { lev[i] = -1; it[i] = 0; if (T[i] > E) { lev[i] = 0; q[b++] = i; } }
                    while (a < b)
                    {
                        int u = q[a++]; if (T[u] < -E) sink = true;
                        for (int e = 0; e < 8; e++) if (cap[u * 8 + e] > E) { int v = u + off[e]; if (lev[v] < 0) { lev[v] = lev[u] + 1; q[b++] = v; } }
                    }
                    if (!sink) { bool[] r = new bool[n]; for (int i = 0; i < n; i++) r[i] = lev[i] >= 0; return r; }
                    for (int s = 0; s < n; s++)
                    {
                        if (lev[s] != 0) continue;
                        while (T[s] > E)
                        {
                            int d = 0; path[0] = s; bool found = false;
                            while (d >= 0)
                            {
                                int u = path[d];
                                if (T[u] < -E) { found = true; break; }
                                bool step = false;
                                for (; it[u] < 8; it[u]++)
                                {
                                    int e = it[u]; if (cap[u * 8 + e] <= E) continue;
                                    int v = u + off[e]; if (lev[v] != lev[u] + 1) continue;
                                    arc[d] = e; path[++d] = v; step = true; break;
                                }
                                if (!step) { d--; if (d >= 0) it[path[d]]++; }
                            }
                            if (!found) break;
                            double f = Math.Min(T[s], -T[path[d]]);
                            for (int k = 0; k < d; k++) f = Math.Min(f, cap[path[k] * 8 + arc[k]]);
                            for (int k = 0; k < d; k++) { cap[path[k] * 8 + arc[k]] -= f; cap[path[k + 1] * 8 + (arc[k] + 4) % 8] += f; }
                            T[s] -= f; T[path[d]] += f;
                        }
                    }
                }
            }
        }
    }
}
