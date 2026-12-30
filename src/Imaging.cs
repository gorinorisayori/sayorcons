using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sayorcons
{
    /// <summary>float picture, premultiplied rgba, 0..1.</summary>
    public sealed class Img
    {
        public readonly int W, H;
        public readonly float[] D;
        public bool Photo;
        public Img(int w, int h) { W = w; H = h; D = new float[w * h * 4]; }
        Img(int w, int h, float[] d) { W = w; H = h; D = d; }
        public Img Copy() { return new Img(W, H, (float[])D.Clone()); }

        public Img Crop(int x0, int y0, int w, int h)
        {
            Img r = new Img(w, h);
            for (int y = 0; y < h; y++) Array.Copy(D, ((y0 + y) * W + x0) * 4, r.D, y * w * 4, w * 4);
            return r;
        }

        /// <summary>bilinear read in pixel coords (0,0 = top-left corner), clear outside.</summary>
        public void Sample(float x, float y, out float r, out float g, out float b, out float a)
        {
            x -= .5f; y -= .5f;
            int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
            float fx = x - x0, fy = y - y0;
            r = g = b = a = 0;
            for (int j = 0; j < 2; j++)
            {
                int yy = y0 + j; if (yy < 0 || yy >= H) continue;
                float wy = j == 0 ? 1 - fy : fy;
                for (int i = 0; i < 2; i++)
                {
                    int xx = x0 + i; if (xx < 0 || xx >= W) continue;
                    float w = wy * (i == 0 ? 1 - fx : fx);
                    int k = (yy * W + xx) * 4;
                    r += D[k] * w; g += D[k + 1] * w; b += D[k + 2] * w; a += D[k + 3] * w;
                }
            }
        }

        static float Cubic(float x)
        {
            x = Math.Abs(x);
            if (x < 1) return (1.5f * x - 2.5f) * x * x + 1;
            if (x < 2) return ((-.5f * x + 2.5f) * x - 4) * x + 2;
            return 0;
        }

        /// <summary>catmull-rom resize that also area-averages when shrinking.</summary>
        public Img Resize(int w, int h)
        {
            if (w < 1) w = 1; if (h < 1) h = 1;
            if (w == W && h == H) return this;
            Img mid = Pass(this, w, true);
            Img res = Pass(mid, h, false);
            float[] d = res.D;
            for (int i = 0; i < d.Length; i += 4)
            {
                float a = Mathf.Clamp01(d[i + 3]);
                d[i + 3] = a;
                for (int c = 0; c < 3; c++) d[i + c] = d[i + c] < 0 ? 0 : (d[i + c] > a ? a : d[i + c]);
            }
            return res;
        }

        static Img Pass(Img s, int n, bool horiz)
        {
            int srcN = horiz ? s.W : s.H, other = horiz ? s.H : s.W;
            Img r = horiz ? new Img(n, s.H) : new Img(s.W, n);
            float scale = (float)srcN / n, f = Math.Max(1, scale), sup = 2 * f;
            for (int i = 0; i < n; i++)
            {
                float c = (i + .5f) * scale - .5f;
                int lo = (int)Math.Ceiling(c - sup), hi = (int)Math.Floor(c + sup);
                float[] wt = new float[hi - lo + 1]; float sum = 0;
                for (int k = lo; k <= hi; k++) { wt[k - lo] = Cubic((k - c) / f); sum += wt[k - lo]; }
                for (int o = 0; o < other; o++)
                {
                    float r0 = 0, g0 = 0, b0 = 0, a0 = 0;
                    for (int k = lo; k <= hi; k++)
                    {
                        if (k < 0 || k >= srcN) continue;
                        float w = wt[k - lo] / sum;
                        int p = (horiz ? o * s.W + k : k * s.W + o) * 4;
                        r0 += s.D[p] * w; g0 += s.D[p + 1] * w; b0 += s.D[p + 2] * w; a0 += s.D[p + 3] * w;
                    }
                    int q = (horiz ? o * n + i : i * s.W + o) * 4;
                    r.D[q] = r0; r.D[q + 1] = g0; r.D[q + 2] = b0; r.D[q + 3] = a0;
                }
            }
            return r;
        }

        /// <summary>three box passes, close enough to a gaussian.</summary>
        public Img Blur(float sigma)
        {
            int rad = Math.Max(1, (int)Math.Round(sigma));
            Img a = Copy(), b = new Img(W, H);
            for (int pass = 0; pass < 3; pass++)
            {
                Box(a.D, b.D, W, H, rad, 4, W * 4);
                Box(b.D, a.D, H, W, rad, W * 4, 4);
            }
            return a;
        }

        static void Box(float[] s, float[] d, int n, int lines, int rad, int step, int lineStep)
        {
            float inv = 1f / (2 * rad + 1);
            for (int l = 0; l < lines; l++)
                for (int c = 0; c < 4; c++)
                {
                    int o = l * lineStep + c; float sum = 0;
                    for (int i = 0; i <= rad && i < n; i++) sum += s[o + i * step];
                    for (int i = 0; i < n; i++)
                    {
                        d[o + i * step] = sum * inv;
                        int add = i + rad + 1, sub = i - rad;
                        if (add < n) sum += s[o + add * step];
                        if (sub >= 0) sum -= s[o + sub * step];
                    }
                }
        }
    }

    public static class Mathf
    {
        public static float Clamp01(float v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        public static float Smooth(float a, float b, float v) { float t = Clamp01((v - a) / (b - a)); return t * t * (3 - 2 * t); }
        public static float Luma(float r, float g, float b) { return .299f * r + .587f * g + .114f * b; }
    }

    public static class Imaging
    {
        // ------------------------------------------------------------ wpf <-> Img

        public static Img FromBitmap(BitmapSource src)
        {
            FormatConvertedBitmap f = new FormatConvertedBitmap(src, PixelFormats.Pbgra32, null, 0);
            int w = f.PixelWidth, h = f.PixelHeight;
            byte[] px = new byte[w * h * 4];
            f.CopyPixels(px, w * 4, 0);
            Img r = new Img(w, h);
            for (int i = 0; i < px.Length; i += 4)
            {
                r.D[i] = px[i + 2] / 255f; r.D[i + 1] = px[i + 1] / 255f; r.D[i + 2] = px[i] / 255f; r.D[i + 3] = px[i + 3] / 255f;
            }
            return r;
        }

        static byte To8(float v) { return (byte)(Mathf.Clamp01(v) * 255 + .5f); }

        public static BitmapSource ToBitmap(Img m)
        {
            byte[] px = new byte[m.W * m.H * 4];
            for (int i = 0; i < px.Length; i += 4)
            {
                byte a = To8(m.D[i + 3]);
                px[i] = Math.Min(a, To8(m.D[i + 2])); px[i + 1] = Math.Min(a, To8(m.D[i + 1])); px[i + 2] = Math.Min(a, To8(m.D[i])); px[i + 3] = a;
            }
            BitmapSource b = BitmapSource.Create(m.W, m.H, 96, 96, PixelFormats.Pbgra32, null, px, m.W * 4);
            b.Freeze();
            return b;
        }

        /// <summary>straight (not premultiplied) bgra bytes, what .ico and .png want.</summary>
        static byte[] Straight(Img m)
        {
            byte[] px = new byte[m.W * m.H * 4];
            for (int i = 0; i < px.Length; i += 4)
            {
                float a = m.D[i + 3];
                if (a <= .002f) continue;
                px[i] = To8(m.D[i + 2] / a); px[i + 1] = To8(m.D[i + 1] / a); px[i + 2] = To8(m.D[i] / a); px[i + 3] = To8(a);
            }
            return px;
        }

        public static byte[] Png(Img m)
        {
            BitmapSource b = BitmapSource.Create(m.W, m.H, 96, 96, PixelFormats.Bgra32, null, Straight(m), m.W * 4);
            PngBitmapEncoder e = new PngBitmapEncoder();
            e.Frames.Add(BitmapFrame.Create(b));
            using (MemoryStream ms = new MemoryStream()) { e.Save(ms); return ms.ToArray(); }
        }

        public static Img Decode(byte[] data, int maxSide)
        {
            int w, h;
            using (MemoryStream ms = new MemoryStream(data))
            {
                BitmapFrame probe = BitmapFrame.Create(ms, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                w = probe.PixelWidth; h = probe.PixelHeight;
            }
            using (MemoryStream ms = new MemoryStream(data))
            {
                BitmapImage bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (Math.Max(w, h) > maxSide) { if (w >= h) bi.DecodePixelWidth = maxSide; else bi.DecodePixelHeight = maxSide; }
                bi.StreamSource = ms;
                bi.EndInit();
                bi.Freeze();
                return FromBitmap(bi);
            }
        }

        /// <summary>any picture bytes -> png no bigger than 512, so .rope files stay small.</summary>
        public static byte[] NormalizePicture(byte[] data)
        {
            Img m = Decode(data, 512);
            bool png = data.Length > 24 && data[0] == 0x89 && data[1] == 0x50;
            bool small = png && (data[16] << 24 | data[17] << 16 | data[18] << 8 | data[19]) <= 512 && (data[20] << 24 | data[21] << 16 | data[22] << 8 | data[23]) <= 512;
            return small ? data : Png(m);   // already fine: keep it as is, so saving over and over loses nothing
        }

        /// <summary>loads a picture the user picked: png/jpg/bmp/gif/webp, .ico, or the icon inside an .exe/.lnk.</summary>
        public static byte[] LoadPicture(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".ico" || ext == ".exe" || ext == ".dll")
            {
                Img m = IconReader.Extract(path, 0) ?? IconReader.FromShell(path);
                if (m == null) throw new InvalidDataException("couldn't find an icon in there");
                return Png(m);
            }
            if (ext == ".lnk" || ext == ".url")
            {
                Img m = IconReader.FromShell(path);
                if (m == null) throw new InvalidDataException("couldn't read that shortcut's icon");
                return Png(m);
            }
            FileInfo fi = new FileInfo(path);
            if (fi.Length > Look.MaxRopeBytes) throw new InvalidDataException("that picture is way too big (over 64 mb)");
            try { return NormalizePicture(File.ReadAllBytes(path)); }
            catch (NotSupportedException) { throw new InvalidDataException("windows can't open that kind of picture"); }
            catch (FileFormatException) { throw new InvalidDataException("that picture looks broken"); }
        }

        // ------------------------------------------------------------ .ico writing

        public static readonly int[] IcoSizes = new int[] { 256, 128, 96, 64, 48, 40, 32, 24, 20, 16 };

        public static byte[] Ico(IList<Img> frames)
        {
            List<byte[]> blobs = new List<byte[]>();
            foreach (Img m in frames) blobs.Add(m.W >= 128 ? Png(m) : Dib(m));
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)frames.Count);
                int off = 6 + 16 * frames.Count;
                for (int i = 0; i < frames.Count; i++)
                {
                    byte s = (byte)(frames[i].W >= 256 ? 0 : frames[i].W);
                    w.Write(s); w.Write(s); w.Write((byte)0); w.Write((byte)0); w.Write((ushort)1); w.Write((ushort)32);
                    w.Write(blobs[i].Length); w.Write(off);
                    off += blobs[i].Length;
                }
                foreach (byte[] b in blobs) w.Write(b);
                w.Flush();
                return ms.ToArray();
            }
        }

        static byte[] Dib(Img m)
        {
            byte[] px = Straight(m);
            int mask = ((m.W + 31) / 32) * 4 * m.H;
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(ms))
            {
                w.Write(40); w.Write(m.W); w.Write(m.H * 2); w.Write((ushort)1); w.Write((ushort)32);
                w.Write(0); w.Write(px.Length + mask); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                for (int y = m.H - 1; y >= 0; y--) w.Write(px, y * m.W * 4, m.W * 4);
                w.Write(new byte[mask]);
                w.Flush();
                return ms.ToArray();
            }
        }
    }

    /// <summary>digs the biggest version of an icon out of .ico / .exe / .dll files.</summary>
    public static class IconReader
    {
        public static Img Extract(string path, int index)
        {
            try
            {
                if (!File.Exists(path)) return null;
                if (string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase)) return FromIcoFile(File.ReadAllBytes(path));
                return FromModule(path, index) ?? FromPrivateExtract(path, index);
            }
            catch (Exception) { return null; }
        }

        static Img FromIcoFile(byte[] d)
        {
            int n = BitConverter.ToUInt16(d, 4), best = -1; long score = -1;
            for (int i = 0; i < n; i++)
            {
                int o = 6 + i * 16;
                long s = Score(d[o], BitConverter.ToUInt16(d, o + 6));
                if (s > score) { score = s; best = o; }
            }
            if (best < 0) return null;
            int len = BitConverter.ToInt32(d, best + 8), off = BitConverter.ToInt32(d, best + 12);
            byte[] img = new byte[len];
            Buffer.BlockCopy(d, off, img, 0, len);
            return DecodeEntry(img, d[best], d[best + 1], BitConverter.ToUInt16(d, best + 6));
        }

        static long Score(int w, int bpp) { return (w == 0 ? 256 : w) * 1000L + bpp; }

        static Img DecodeEntry(byte[] img, byte w, byte h, ushort bpp)
        {
            if (img.Length > 8 && img[0] == 0x89 && img[1] == 0x50) return Imaging.Decode(img, 512);
            using (MemoryStream ms = new MemoryStream())
            {
                BinaryWriter b = new BinaryWriter(ms);
                b.Write((ushort)0); b.Write((ushort)1); b.Write((ushort)1);
                b.Write(w); b.Write(h); b.Write((byte)0); b.Write((byte)0); b.Write((ushort)1); b.Write(bpp);
                b.Write(img.Length); b.Write(22); b.Write(img); b.Flush();
                ms.Position = 0;
                IconBitmapDecoder dec = new IconBitmapDecoder(ms, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                return Imaging.FromBitmap(dec.Frames[0]);
            }
        }

        static Img FromModule(string path, int index)
        {
            IntPtr mod = LoadLibraryEx(path, IntPtr.Zero, 0x22);
            if (mod == IntPtr.Zero) return null;
            try
            {
                byte[] grp = null;
                if (index < 0) grp = Res(mod, new IntPtr(-index), 14);
                else
                {
                    int i = 0;
                    EnumResNameProc cb = delegate(IntPtr m, IntPtr t, IntPtr name, IntPtr l)
                    {
                        if (i++ < index) return true;
                        grp = Res(m, name, 14);
                        return false;
                    };
                    EnumResourceNames(mod, new IntPtr(14), cb, IntPtr.Zero);
                    GC.KeepAlive(cb);
                }
                if (grp == null) return null;
                int n = BitConverter.ToUInt16(grp, 4), best = -1; long score = -1;
                for (int i = 0; i < n; i++)
                {
                    int o = 6 + i * 14;
                    long s = Score(grp[o], BitConverter.ToUInt16(grp, o + 6));
                    if (s > score) { score = s; best = o; }
                }
                if (best < 0) return null;
                byte[] img = Res(mod, new IntPtr(BitConverter.ToUInt16(grp, best + 12)), 3);
                return img == null ? null : DecodeEntry(img, grp[best], grp[best + 1], BitConverter.ToUInt16(grp, best + 6));
            }
            finally { FreeLibrary(mod); }
        }

        static byte[] Res(IntPtr mod, IntPtr name, int type)
        {
            IntPtr r = FindResource(mod, name, new IntPtr(type));
            if (r == IntPtr.Zero) return null;
            int size = (int)SizeofResource(mod, r);
            IntPtr p = LockResource(LoadResource(mod, r));
            if (p == IntPtr.Zero || size <= 0) return null;
            byte[] b = new byte[size];
            Marshal.Copy(p, b, 0, size);
            return b;
        }

        static Img FromPrivateExtract(string path, int index)
        {
            IntPtr[] h = new IntPtr[1]; uint[] id = new uint[1];
            uint n = PrivateExtractIcons(path, index, 256, 256, h, id, 1, 0);
            if (n == 0 || n == uint.MaxValue || h[0] == IntPtr.Zero) return null;
            try
            {
                return Imaging.FromBitmap(System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(h[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()));
            }
            finally { DestroyIcon(h[0]); }
        }

        /// <summary>whatever explorer itself would show for this file.</summary>
        public static Img FromShell(string path)
        {
            IntPtr hbm = IntPtr.Zero;
            object o = null;
            try
            {
                Guid iid = typeof(IShellItemImageFactory).GUID;
                SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out o);
                SIZE sz = new SIZE(); sz.cx = 256; sz.cy = 256;
                if (((IShellItemImageFactory)o).GetImage(sz, 0x4, out hbm) != 0 || hbm == IntPtr.Zero) return null;
                BITMAPINFOHEADER bi = new BITMAPINFOHEADER();
                bi.biSize = 40; bi.biWidth = 256; bi.biHeight = -256; bi.biPlanes = 1; bi.biBitCount = 32;
                byte[] px = new byte[256 * 256 * 4];
                IntPtr dc = GetDC(IntPtr.Zero);
                int got = GetDIBits(dc, hbm, 0, 256, px, ref bi, 0);
                ReleaseDC(IntPtr.Zero, dc);
                if (got == 0) return null;
                Img r = new Img(256, 256);
                bool any = false;
                for (int i = 0; i < px.Length; i += 4)
                {
                    float a = px[i + 3] / 255f; if (a > 0) any = true;
                    r.D[i] = Math.Min(a, px[i + 2] / 255f); r.D[i + 1] = Math.Min(a, px[i + 1] / 255f); r.D[i + 2] = Math.Min(a, px[i] / 255f); r.D[i + 3] = a;
                }
                return any ? r : null;
            }
            catch (Exception) { return null; }
            finally
            {
                if (hbm != IntPtr.Zero) DeleteObject(hbm);
                if (o != null) Marshal.ReleaseComObject(o);
            }
        }

        delegate bool EnumResNameProc(IntPtr mod, IntPtr type, IntPtr name, IntPtr param);
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string f, IntPtr r, uint flags);
        [DllImport("kernel32")] static extern bool FreeLibrary(IntPtr m);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool EnumResourceNames(IntPtr m, IntPtr type, EnumResNameProc cb, IntPtr p);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr FindResource(IntPtr m, IntPtr name, IntPtr type);
        [DllImport("kernel32")] static extern uint SizeofResource(IntPtr m, IntPtr r);
        [DllImport("kernel32")] static extern IntPtr LoadResource(IntPtr m, IntPtr r);
        [DllImport("kernel32")] static extern IntPtr LockResource(IntPtr r);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern uint PrivateExtractIcons(string f, int i, int cx, int cy, IntPtr[] h, uint[] id, uint n, uint flags);
        [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32")] static extern int GetDIBits(IntPtr dc, IntPtr bm, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER bi, uint usage);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
        [DllImport("shell32", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr bc, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);

        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight; public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm); }
    }
}
