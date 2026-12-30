using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Media;

namespace Sayorcons
{
    /// <summary>one community style in the workshop.</summary>
    public sealed class ShopItem { public string File, Sha; public bool Featured; public Look Look; }

    /// <summary>
    /// the workshop is just the "workshop" folder of the github repo: every .rope in there shows up,
    /// and the names listed in workshop/featured.txt get the big spot on top.
    /// everything that comes in is treated as untrusted: size limits, checksum, and the same strict reader as any .rope.
    /// </summary>
    public static class Workshop
    {
        public const string Repo = "gorinorisayori/sayorcons", Branch = "main", Folder = "workshop/";
        public const int MaxRope = 4 * 1024 * 1024, MaxItems = 80;
        public static string UploadPage { get { return "https://github.com/" + Repo + "/upload/" + Branch + "/workshop"; } }

        /// <summary>gets a url, at most max bytes. tests swap this for a fake one.</summary>
        public static Func<string, int, byte[]> Fetch = Web;

        static byte[] Web(string url, int max)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "sayorcons"; q.Timeout = q.ReadWriteTimeout = 15000; q.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (WebResponse r = q.GetResponse()) using (Stream s = r.GetResponseStream()) using (MemoryStream m = new MemoryStream())
            {
                byte[] b = new byte[65536]; int n;
                while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > max) throw new InvalidDataException("too big"); }
                return m.ToArray();
            }
        }

        static string Raw(string path) { return "https://raw.githubusercontent.com/" + Repo + "/" + Branch + "/" + string.Join("/", path.Split('/').Select(Uri.EscapeDataString)); }

        /// <summary>the checksum git itself uses for a file.</summary>
        public static string GitSha(byte[] b)
        {
            byte[] head = Encoding.ASCII.GetBytes("blob " + b.Length + "\0");
            using (SHA1 h = SHA1.Create()) { h.TransformBlock(head, 0, head.Length, null, 0); h.TransformFinalBlock(b, 0, b.Length); return BitConverter.ToString(h.Hash).Replace("-", "").ToLowerInvariant(); }
        }

        /// <summary>loads the whole workshop, calling each() per style as they come in. returns how many files had to be skipped.</summary>
        public static int Load(string cache, Action<ShopItem> each)
        {
            byte[] list;
            try { list = Fetch("https://api.github.com/repos/" + Repo + "/git/trees/" + Branch + "?recursive=1", 8 * 1024 * 1024); }
            catch (WebException e)
            {
                HttpWebResponse r = e.Response as HttpWebResponse; int code = r == null ? 0 : (int)r.StatusCode;
                if (code == 404) throw new InvalidDataException("the workshop isn't open yet, check back later.");
                if (code == 403 || code == 429) throw new InvalidDataException("github says slow down. try the workshop again in a bit.");
                throw new InvalidDataException("couldn't reach the workshop, is ur internet on?");
            }
            JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = js.DeserializeObject(Encoding.UTF8.GetString(list)) as Dictionary<string, object>; object o;
            object[] tree = root != null && root.TryGetValue("tree", out o) ? o as object[] : null; if (tree == null) throw new InvalidDataException("the workshop sent something weird, try again later.");

            List<ShopItem> items = new List<ShopItem>(); bool hasTop = false; int skipped = 0;
            foreach (Dictionary<string, object> d in tree.OfType<Dictionary<string, object>>())
            {
                string p = Text(d, "path"), sha = Text(d, "sha"); if (p == Folder + "featured.txt") hasTop = true;
                if (!p.StartsWith(Folder, StringComparison.Ordinal) || !p.EndsWith(".rope", StringComparison.OrdinalIgnoreCase) || Text(d, "type") != "blob") continue;
                long size; if (!long.TryParse(Text(d, "size"), out size) || size > MaxRope || !Hex(sha) || items.Count >= MaxItems) { skipped++; continue; }
                items.Add(new ShopItem { File = p, Sha = sha });
            }
            List<string> top = new List<string>();
            if (hasTop) try { top = Encoding.UTF8.GetString(Fetch(Raw(Folder + "featured.txt"), 65536)).Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToList(); } catch (Exception) { }
            foreach (ShopItem i in items) i.Featured = top.Contains(i.File.Substring(Folder.Length), StringComparer.OrdinalIgnoreCase);

            Directory.CreateDirectory(cache); object gate = new object();
            System.Threading.Tasks.Parallel.ForEach(items.OrderByDescending(i => i.Featured), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
            {
                try
                {
                    string keep = Path.Combine(cache, i.Sha + ".rope"); byte[] b = File.Exists(keep) ? File.ReadAllBytes(keep) : null;
                    if (b == null || GitSha(b) != i.Sha)
                    {
                        b = Fetch(Raw(i.File), MaxRope); if (GitSha(b) != i.Sha) throw new InvalidDataException("not the file github listed");
                        File.WriteAllBytes(keep, b);
                    }
                    i.Look = Look.FromRope(new UTF8Encoding(false).GetString(b).TrimStart('\uFEFF')); if (i.Look.Name.Length == 0) i.Look.Name = Path.GetFileNameWithoutExtension(i.File);
                    each(i);
                }
                catch (Exception) { lock (gate) skipped++; }
            });
            HashSet<string> used = new HashSet<string>(items.Select(i => i.Sha));
            foreach (string f in Directory.GetFiles(cache, "*.rope")) if (!used.Contains(Path.GetFileNameWithoutExtension(f))) try { File.Delete(f); } catch (Exception) { }
            return skipped;
        }

        static string Text(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) && v != null ? v.ToString() : ""; }
        static bool Hex(string s) { return s.Length == 40 && s.All(Uri.IsHexDigit); }
    }

    /// <summary>a workshop card on screen.</summary>
    public sealed class ShopVm : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public Look Look; public bool Featured; public string Key;
        public string Name { get; set; }
        public string By { get; set; }
        public string About { get; set; }
        public ImageSource Pic { get; set; }
        bool got; public bool Got { get { return got; } set { got = value; if (PropertyChanged != null) { PropertyChanged(this, new PropertyChangedEventArgs("Got")); PropertyChanged(this, new PropertyChangedEventArgs("Do")); } } }
        public string Do { get { return got ? "wear it" : "get it"; } }
    }
}
