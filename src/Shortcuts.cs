using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Sayorcons
{
    /// <summary>reads and changes the icon of .lnk and .url files. nothing else in the shortcut is touched.</summary>
    public static class ShortcutFile
    {
        public struct IconRef
        {
            public string File; public int Index;
            public IconRef(string f, int i) { File = f; Index = i; }
        }

        static bool IsUrl(string p) { return string.Equals(Path.GetExtension(p), ".url", StringComparison.OrdinalIgnoreCase); }

        public static IconRef GetIcon(string path)
        {
            if (IsUrl(path))
            {
                int i; int.TryParse(Ini(path, "IconIndex"), out i);
                return new IconRef(Ini(path, "IconFile"), i);
            }
            object o = new ShellLink();
            try
            {
                ((IPersistFile)o).Load(path, 0);
                StringBuilder b = new StringBuilder(1024); int i;
                ((IShellLinkW)o).GetIconLocation(b, b.Capacity, out i);
                return new IconRef(b.ToString(), i);
            }
            finally { Marshal.FinalReleaseComObject(o); }
        }

        public static string GetTarget(string path)
        {
            if (IsUrl(path)) return Ini(path, "URL");
            object o = new ShellLink();
            try
            {
                ((IPersistFile)o).Load(path, 0);
                StringBuilder b = new StringBuilder(1024);
                ((IShellLinkW)o).GetPath(b, b.Capacity, IntPtr.Zero, 0);
                return b.ToString();
            }
            finally { Marshal.FinalReleaseComObject(o); }
        }

        public static void SetIcon(string path, IconRef icon)
        {
            if (IsUrl(path))
            {
                bool none = string.IsNullOrEmpty(icon.File);
                // open it for writing first so a locked/protected file says "no" loudly
                using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)) { }
                if (!WritePrivateProfileString("InternetShortcut", "IconFile", none ? null : icon.File, path) ||
                    !WritePrivateProfileString("InternetShortcut", "IconIndex", none ? null : icon.Index.ToString(), path))
                    throw new IOException("windows wouldn't save it (error " + Marshal.GetLastWin32Error() + ")");
                return;
            }
            object o = new ShellLink();
            try
            {
                ((IPersistFile)o).Load(path, 2);
                ((IShellLinkW)o).SetIconLocation(icon.File ?? "", icon.Index);
                ((IPersistFile)o).Save(path, true);
            }
            finally { Marshal.FinalReleaseComObject(o); }
        }

        /// <summary>the picture this shortcut shows right now, biggest version there is.</summary>
        public static Img LoadIcon(string path)
        {
            IconRef r = GetIcon(path);
            string file = Environment.ExpandEnvironmentVariables(r.File ?? "").Trim('"');
            Img m = null;
            if (file.Length > 0) m = IconReader.Extract(file, r.Index);
            else if (!IsUrl(path))
            {
                string t = Environment.ExpandEnvironmentVariables(GetTarget(path) ?? "");
                if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) m = IconReader.Extract(t, 0);
            }
            return m ?? IconReader.FromShell(path);
        }

        static string Ini(string path, string key)
        {
            StringBuilder b = new StringBuilder(2048);
            GetPrivateProfileString("InternetShortcut", key, "", b, b.Capacity, path);
            return b.ToString();
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool WritePrivateProfileString(string s, string k, string v, string f);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetPrivateProfileString(string s, string k, string d, StringBuilder b, int n, string f);

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int n, IntPtr fd, uint flags);
            void GetIDList(out IntPtr p);
            void SetIDList(IntPtr p);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetHotkey(out short k);
            void SetHotkey(short k);
            void GetShowCmd(out int c);
            void SetShowCmd(int c);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int n, out int i);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
        }
    }

    public sealed class Shortcut
    {
        public bool Stuck;             // the taskbar ignores this one's icon (file explorer)
        public string Path, Name, Group, Key;
        public bool Themed;
        public Img Source;      // the original icon, never the themed one
    }

    /// <summary>where a shortcut's icon pointed before we changed it.</summary>
    public sealed class Backup
    {
        public string Path { get; set; }
        public string OldIcon { get; set; }
        public int OldIndex { get; set; }
        public string OurIcon { get; set; }
    }

    public sealed class SaveData
    {
        public Dictionary<string, Backup> Backups { get; set; }
        public List<string> Unticked { get; set; }
        public List<string> Ticked { get; set; }
        public List<string> Added { get; set; }
        public SaveData() { Backups = new Dictionary<string, Backup>(); Added = new List<string>(); }
    }

    public sealed class Result
    {
        public List<string> Done = new List<string>();                                   // keys
        public Dictionary<string, string> Failed = new Dictionary<string, string>();     // name -> why
        public bool AdminRefused;
    }

    /// <summary>finds shortcuts, swaps icons, remembers the originals.</summary>
    public sealed class Library
    {
        public const string Taskbar = "taskbar", Desktop = "desktop", Start = "start menu", Added = "added";
        public readonly string Root, Icons, Originals;
        public SaveData Data = new SaveData();
        readonly string stateFile;

        /// <summary>folders to scan, swappable so tests never touch the real desktop.</summary>
        public List<KeyValuePair<string, string>> Places = new List<KeyValuePair<string, string>>();
        /// <summary>false in tests: never pops the admin prompt.</summary>
        public bool AllowAdmin = true;

        public static string DefaultRoot { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sayorcons"); } }

        /// <summary>apps pinned while they were running (like steam) get their shortcut in here, one folder each.</summary>
        public const string HiddenPins = "ImplicitAppShortcuts";
        /// <summary>places where the shortcuts sit in folders inside the folder.</summary>
        public static bool Deep(KeyValuePair<string, string> place) { return place.Key == Start || System.IO.Path.GetFileName(place.Value).Equals(HiddenPins, StringComparison.OrdinalIgnoreCase); }

        public static List<KeyValuePair<string, string>> RealPlaces()
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            string pins = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned");
            l.Add(new KeyValuePair<string, string>(Taskbar, System.IO.Path.Combine(pins, "TaskBar")));
            l.Add(new KeyValuePair<string, string>(Taskbar, System.IO.Path.Combine(pins, HiddenPins)));
            l.Add(new KeyValuePair<string, string>(Desktop, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)));
            l.Add(new KeyValuePair<string, string>(Desktop, Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)));
            l.Add(new KeyValuePair<string, string>(Start, Environment.GetFolderPath(Environment.SpecialFolder.Programs)));
            l.Add(new KeyValuePair<string, string>(Start, Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)));
            return l;
        }

        public Library(string root)
        {
            Root = root;
            Icons = System.IO.Path.Combine(root, "icons");
            Originals = System.IO.Path.Combine(root, "originals");
            stateFile = System.IO.Path.Combine(root, "sayorcons.json");
            Directory.CreateDirectory(Icons);
            Directory.CreateDirectory(Originals);
            if (File.Exists(stateFile))
            {
                try
                {
                    JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 64 * 1024 * 1024;
                    Data = js.Deserialize<SaveData>(File.ReadAllText(stateFile)) ?? new SaveData();
                    if (Data.Backups == null) Data.Backups = new Dictionary<string, Backup>();
                    if (Data.Added == null) Data.Added = new List<string>();
                }
                catch (Exception)
                {
                    // never throw the backup list away: keep the unreadable file next to the new one
                    File.Copy(stateFile, stateFile + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
                }
            }
        }

        public void Save()
        {
            JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 64 * 1024 * 1024;
            string tmp = stateFile + ".tmp";
            File.WriteAllText(tmp, js.Serialize(Data));
            if (File.Exists(stateFile)) File.Replace(tmp, stateFile, null); else File.Move(tmp, stateFile);
        }

        public static string KeyOf(string path)
        {
            using (SHA1 h = SHA1.Create())
                return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(path.ToLowerInvariant()))).Replace("-", "").Substring(0, 16).ToLowerInvariant();
        }

        static bool Same(string a, string b) { return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase); }

        public bool IsOurs(string iconFile)
        {
            return !string.IsNullOrEmpty(iconFile) && iconFile.StartsWith(Icons + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // ------------------------------------------------------------ finding them

        public List<Shortcut> Scan()
        {
            List<Shortcut> l = new List<Shortcut>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> pl in Places) Walk(pl.Value, pl.Key, Deep(pl), l, seen);
            foreach (string p in Data.Added) if (File.Exists(p)) Add(p, Added, l, seen);
            return l;
        }

        // windows draws its own folder for this one on the taskbar, whatever the shortcut says
        const string ExplorerId = "Microsoft.Windows.Explorer";

        void Walk(string dir, string group, bool deep, List<Shortcut> l, HashSet<string> seen)
        {
            string[] files, dirs;
            try { files = Directory.GetFiles(dir); dirs = deep ? Directory.GetDirectories(dir) : new string[0]; }
            catch (Exception) { return; }
            Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);
            foreach (string f in files) if (IsShortcut(f)) Add(f, group, l, seen);
            foreach (string d in dirs) Walk(d, group, true, l, seen);
        }

        public static bool IsShortcut(string f)
        {
            string e = System.IO.Path.GetExtension(f).ToLowerInvariant();
            return e == ".lnk" || e == ".url";
        }

        void Add(string f, string group, List<Shortcut> l, HashSet<string> seen)
        {
            if (!seen.Add(f)) return;
            Shortcut s = new Shortcut();
            s.Path = f; s.Group = group; s.Name = System.IO.Path.GetFileNameWithoutExtension(f); s.Key = KeyOf(f);
            if (group == Taskbar) try { byte[] raw = File.ReadAllBytes(f); s.Stuck = Encoding.Unicode.GetString(raw).Contains(ExplorerId) || Encoding.Unicode.GetString(raw, 1, raw.Length - 1).Contains(ExplorerId); } catch (Exception) { }
            l.Add(s);
        }

        public void LoadSource(Shortcut s)
        {
            string saved = System.IO.Path.Combine(Originals, s.Key + ".png");
            bool ours = false;
            try { ours = IsOurs(ShortcutFile.GetIcon(s.Path).File); } catch (Exception) { }
            s.Themed = ours && Data.Backups.ContainsKey(s.Key);
            if (ours && File.Exists(saved)) { try { s.Source = Imaging.Decode(File.ReadAllBytes(saved), 512); return; } catch (Exception) { } }
            try { s.Source = ShortcutFile.LoadIcon(s.Path); } catch (Exception) { s.Source = null; }
        }

        // ------------------------------------------------------------ swapping

        sealed class Job { public Shortcut S; public ShortcutFile.IconRef Icon; public bool Restore; }

        /// <summary>
        /// puts a new icon on every shortcut given. the original is written down before anything changes.
        /// step gets called per icon with its key and whether it worked.
        /// </summary>
        public Result Apply(IList<KeyValuePair<Shortcut, byte[]>> items, Action<string, bool> step)
        {
            Result res = new Result();
            List<Job> admin = new List<Job>();
            foreach (KeyValuePair<Shortcut, byte[]> kv in items)
            {
                Shortcut s = kv.Key;
                try
                {
                    string ico = System.IO.Path.Combine(Icons, s.Key + "-" + Hash(kv.Value) + ".ico");
                    if (!File.Exists(ico)) File.WriteAllBytes(ico, kv.Value);
                    Remember(s, ico);
                    Job j = new Job(); j.S = s; j.Icon = new ShortcutFile.IconRef(ico, 0);
                    if (!TrySet(j)) { admin.Add(j); continue; }
                    s.Themed = true; res.Done.Add(s.Key);
                    if (step != null) step(s.Key, true);
                }
                catch (Exception e) { res.Failed[s.Name] = e.Message; if (step != null) step(s.Key, false); }
            }
            Elevate(admin, res, step);
            foreach (Job j in admin) if (res.Done.Contains(j.S.Key)) j.S.Themed = true;
            Save();
            Notify(items.Select(k => k.Key.Path));
            return res;
        }

        void Remember(Shortcut s, string newIcon)
        {
            ShortcutFile.IconRef cur = ShortcutFile.GetIcon(s.Path);
            Backup b;
            if (!Data.Backups.TryGetValue(s.Key, out b) || !IsOurs(cur.File))
            {
                if (IsOurs(cur.File)) { cur.File = ""; cur.Index = 0; }   // our icon but no record: fall back to the app's own
                b = new Backup(); b.Path = s.Path; b.OldIcon = cur.File; b.OldIndex = cur.Index;
                File.Copy(s.Path, Copy(s), true);
                if (s.Source != null) File.WriteAllBytes(System.IO.Path.Combine(Originals, s.Key + ".png"), Imaging.Png(s.Source));
                Data.Backups[s.Key] = b;
            }
            b.OurIcon = newIcon;
            Save();
        }

        string Copy(Shortcut s) { return System.IO.Path.Combine(Originals, s.Key + System.IO.Path.GetExtension(s.Path).ToLowerInvariant()); }

        public Result Restore(IList<Shortcut> items, Action<string, bool> step)
        {
            Result res = new Result();
            List<Job> admin = new List<Job>();
            List<string> touched = new List<string>();
            foreach (Shortcut s in items)
            {
                Backup b;
                if (!Data.Backups.TryGetValue(s.Key, out b)) continue;
                try
                {
                    touched.Add(s.Path);
                    // the app may have rebuilt its own shortcut since. then there's nothing to undo
                    if (!File.Exists(s.Path) || !IsOurs(ShortcutFile.GetIcon(s.Path).File)) { Forget(s, res); if (step != null) step(s.Key, true); continue; }
                    Job j = new Job(); j.S = s; j.Restore = true; j.Icon = new ShortcutFile.IconRef(b.OldIcon, b.OldIndex);
                    if (!TrySet(j)) { admin.Add(j); continue; }
                    Forget(s, res);
                    if (step != null) step(s.Key, true);
                }
                catch (Exception e) { res.Failed[s.Name] = e.Message; if (step != null) step(s.Key, false); }
            }
            Elevate(admin, res, step);
            foreach (Job j in admin) if (res.Done.Contains(j.S.Key)) Forget(j.S, null);
            Save();
            Notify(touched);
            return res;
        }

        void Forget(Shortcut s, Result res)
        {
            s.Themed = false;
            Data.Backups.Remove(s.Key);
            if (res != null) res.Done.Add(s.Key);
        }

        /// <summary>false = windows wants admin rights for this one.</summary>
        bool TrySet(Job j)
        {
            try
            {
                string copy = Copy(j.S);
                // same target as when we saved it? then the exact original file goes back, byte for byte
                if (j.Restore && File.Exists(copy) && Same(ShortcutFile.GetTarget(copy), ShortcutFile.GetTarget(j.S.Path)))
                    File.WriteAllBytes(j.S.Path, File.ReadAllBytes(copy));
                else ShortcutFile.SetIcon(j.S.Path, j.Icon);
                if (!Same(ShortcutFile.GetIcon(j.S.Path).File, j.Icon.File)) throw new IOException("the new icon didn't stick");
                return true;
            }
            catch (UnauthorizedAccessException) { return false; }
        }

        static string Hash(byte[] b)
        {
            using (SHA1 h = SHA1.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").Substring(0, 8).ToLowerInvariant();
        }

        // ------------------------------------------------------------ shortcuts shared by all users need admin

        void Elevate(List<Job> jobs, Result res, Action<string, bool> step)
        {
            if (jobs.Count == 0) return;
            if (AllowAdmin)
            {
                List<Dictionary<string, object>> list = new List<Dictionary<string, object>>();
                foreach (Job j in jobs)
                {
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["path"] = j.S.Path; d["icon"] = j.Icon.File ?? ""; d["index"] = j.Icon.Index;
                    list.Add(d);
                }
                string file = System.IO.Path.Combine(Root, "admin-" + Guid.NewGuid().ToString("N") + ".json");
                File.WriteAllText(file, new JavaScriptSerializer().Serialize(list));
                try
                {
                    ProcessStartInfo si = new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--set-icons \"" + file + "\"");
                    si.UseShellExecute = true; si.Verb = "runas";
                    using (Process p = Process.Start(si)) p.WaitForExit();
                }
                catch (System.ComponentModel.Win32Exception) { res.AdminRefused = true; }
                finally { try { File.Delete(file); } catch (Exception) { } }
            }
            else res.AdminRefused = true;
            foreach (Job j in jobs)
            {
                bool ok = false;
                try { ok = Same(ShortcutFile.GetIcon(j.S.Path).File, j.Icon.File); } catch (Exception) { }
                if (ok) res.Done.Add(j.S.Key);
                else res.Failed[j.S.Name] = "needs admin permission";
                if (step != null) step(j.S.Key, ok);
            }
        }

        /// <summary>runs in the elevated copy. only changes icons, and only on shortcuts in the shared desktop / start menu.</summary>
        public static int RunElevated(string file)
        {
            string[] ok = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory) + "\\",
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) + "\\"
            };
            int bad = 0;
            object[] list = (object[])new JavaScriptSerializer().DeserializeObject(File.ReadAllText(file));
            foreach (Dictionary<string, object> d in list)
            {
                try
                {
                    string p = System.IO.Path.GetFullPath((string)d["path"]);
                    if (!IsShortcut(p) || !File.Exists(p) || !ok.Any(r => p.StartsWith(r, StringComparison.OrdinalIgnoreCase))) { bad++; continue; }
                    ShortcutFile.SetIcon(p, new ShortcutFile.IconRef((string)d["icon"], (int)d["index"]));
                }
                catch (Exception) { bad++; }
            }
            return bad;
        }

        // ------------------------------------------------------------ telling windows

        void Notify(IEnumerable<string> paths)
        {
            foreach (string p in paths) SHChangeNotify(0x2000, 0x5, p, IntPtr.Zero);
            SHChangeNotifyPtr(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        /// <summary>deletes our .ico files that no shortcut uses any more.</summary>
        public void CleanUp()
        {
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Backup b in Data.Backups.Values)
            {
                if (b.OurIcon != null) used.Add(b.OurIcon);
                try { used.Add(ShortcutFile.GetIcon(b.Path).File); } catch (Exception) { }
            }
            // things that were pinned or copied from a themed shortcut also point here
            foreach (Shortcut s in Scan()) { try { used.Add(ShortcutFile.GetIcon(s.Path).File); } catch (Exception) { } }
            foreach (string f in Directory.GetFiles(Icons, "*.ico"))
                if (!used.Contains(f)) { try { File.Delete(f); } catch (Exception) { } }
        }

        /// <summary>the taskbar only re-reads pinned icons when explorer starts.</summary>
        public static void RestartExplorer()
        {
            int me = Process.GetCurrentProcess().SessionId;
            foreach (Process p in Process.GetProcessesByName("explorer"))
            {
                try { if (p.SessionId == me) { p.Kill(); p.WaitForExit(4000); } } catch (Exception) { }
            }
            for (int i = 0; i < 12; i++)
            {
                Thread.Sleep(250);
                if (Process.GetProcessesByName("explorer").Any(p => p.SessionId == me)) return;
            }
            Process.Start(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref int len, StringBuilder b);
        /// <summary>true when a store-style app launched us. windows then hides our changes from explorer.</summary>
        public static bool Boxed { get { int n = 0; return GetCurrentPackageFullName(ref n, null) != 15700; } }

        [DllImport("shell32", CharSet = CharSet.Unicode)] static extern void SHChangeNotify(int ev, uint flags, [MarshalAs(UnmanagedType.LPWStr)] string a, IntPtr b);
        [DllImport("shell32", EntryPoint = "SHChangeNotify")] static extern void SHChangeNotifyPtr(int ev, uint flags, IntPtr a, IntPtr b);
    }
}
