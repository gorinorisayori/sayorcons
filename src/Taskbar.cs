using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Sayorcons
{
    /// <summary>what's really on the taskbar: store apps pinned there have no file, and open apps don't have to be pinned at all.</summary>
    public static class Taskbar
    {
        const string StoreId = @"[\w.\-]+_[a-z0-9]{13}![\w.\-]+";

        /// <summary>apps on the taskbar that no shortcut we know leads to. only reads. slow, call it on its own STA thread.</summary>
        public static List<AppVm> Missing(IList<string> links, string desktop)
        {
            byte[] pins = null;
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband")) if (k != null) pins = k.GetValue("Favorites") as byte[];
            List<AppVm> l = new List<AppVm>(); HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); List<string> known = new List<string>();
            foreach (string f in links)
            {
                string opens = Opens(f); if (opens != null) { seen.Add(opens); continue; }
                try { string t = Environment.ExpandEnvironmentVariables(ShortcutFile.GetTarget(f) ?? "").Trim('"'); if (t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) known.Add(t); } catch (Exception) { }
            }
            foreach (string id in StorePins(pins)) { if (seen.Add(id)) Store(l, id, "on ur taskbar", desktop); else { AppVm a = StoreApps.One(id, desktop); if (a != null) { a.Old = true; l.Add(a); } } }
            foreach (string w in OpenApps())
            {
                if (!seen.Add(w)) continue;
                if (Regex.IsMatch(w, "^" + StoreId + "$")) Store(l, w, "open now", desktop);
                else if (!HasShortcut(w, known)) { AppVm a = new AppVm(); a.Name = StoreApps.NameOf(w); a.Exe = w; a.Where = "open now"; Img m = IconReader.Extract(w, 0) ?? IconReader.FromShell(w); if (m == null) continue; a.Show(m); l.Add(a); }
            }
            return l.Where(a => a.Old || !a.Got).ToList();
        }

        static void Store(List<AppVm> l, string id, string where, string desktop) { AppVm a = StoreApps.One(id, desktop); if (a != null) { a.Where = where; l.Add(a); } }

        /// <summary>ids of store apps in the taskbar's saved list of pins.</summary>
        public static List<string> StorePins(byte[] saved)
        {
            List<string> l = new List<string>(); if (saved == null) return l;
            for (int from = 0; from < 2 && saved.Length > from; from++)
                foreach (Match m in Regex.Matches(Encoding.Unicode.GetString(saved, from, (saved.Length - from) / 2 * 2), @"(?<![\w.\-])" + StoreId)) if (!l.Contains(m.Value)) l.Add(m.Value);
            return l;
        }

        /// <summary>true if a shortcut starts this program, or starts it through a helper in a folder above it (discord and steam do that).</summary>
        public static bool HasShortcut(string exe, IList<string> targets)
        {
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (string t in targets)
            {
                if (string.Equals(t, exe, StringComparison.OrdinalIgnoreCase)) return true;
                string dir = Path.GetDirectoryName(t); if (dir == null || dir.Length < 4 || dir.StartsWith(win, StringComparison.OrdinalIgnoreCase)) continue;
                if (exe.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(exe).Length > dir.Length && exe.IndexOf("\\steamapps\\", StringComparison.OrdinalIgnoreCase) < 0) return true;
            }
            return false;
        }

        /// <summary>our own taskbar id for a store app. with the app's real one windows throws the shortcut away and pins the app itself, orange icon and all.</summary>
        public static string IdFor(string storeId) { return "sayorcons." + storeId.Replace('!', '.'); }

        /// <summary>the store app a shortcut of ours opens, null if it's some other shortcut.</summary>
        public static string Opens(string link)
        {
            Match m; try { m = Regex.Match(ShortcutFile.GetArgs(link), "^--open (" + StoreId + ")$"); } catch (Exception) { return null; } return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>opens a store app and moves its windows under its restyled pin. runs from the shortcut, stays a few seconds, then it's gone.</summary>
        public static int Open(string storeId)
        {
            if (!Regex.IsMatch(storeId, "^" + StoreId + "$")) return 1;
            AllowSetForegroundWindow(-1); Move(storeId); if (Front(storeId)) return 0;
            try { uint pid; ((IActivator)new Activator2()).ActivateApplication(storeId, null, 0, out pid); }
            catch (Exception) { System.Diagnostics.Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "shell:AppsFolder\\" + storeId); }
            // big apps take a while, and some show a small loading window first
            System.Diagnostics.Stopwatch all = System.Diagnostics.Stopwatch.StartNew(), quiet = new System.Diagnostics.Stopwatch();
            while (all.Elapsed.TotalSeconds < 30 && (!quiet.IsRunning || quiet.Elapsed.TotalSeconds < 5)) { if (Move(storeId) > 0 || (!quiet.IsRunning && Has(storeId))) quiet.Restart(); System.Threading.Thread.Sleep(all.Elapsed.TotalSeconds < 5 ? 60 : 200); }
            return 0;
        }

        /// <summary>already open? then just bring it up. starting it again would open a second window in some apps.</summary>
        static bool Front(string storeId)
        {
            IntPtr top = IntPtr.Zero; Windows(storeId, delegate(IntPtr h, string now) { if (top == IntPtr.Zero) top = h; }); if (top == IntPtr.Zero) return false;
            if (IsIconic(top)) ShowWindow(top, 9); SetForegroundWindow(top); return true;
        }

        /// <summary>puts store apps that are open right now under their restyled shortcuts, no pinning needed. returns how many windows moved.</summary>
        public static int MoveOpen(IList<string> links) { int n = 0; foreach (string f in links) { string id = Opens(f); if (id != null) n += Move(id); } return n; }

        [DllImport("user32")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int how);
        [DllImport("user32")] static extern bool SetForegroundWindow(IntPtr h);

        static bool Has(string storeId) { bool any = false; Windows(storeId, delegate { any = true; }); return any; }

        static int Move(string storeId)
        {
            int n = 0; string to = IdFor(storeId);
            Windows(storeId, delegate(IntPtr h, string now) { if (now == to) return; try { ShortcutFile.SetWindowAppId(h, to); n++; } catch (Exception) { } }); return n;
        }

        static void Windows(string storeId, Action<IntPtr, string> each)
        {
            string own = IdFor(storeId);
            EnumWindows(delegate(IntPtr h, IntPtr x)
            {
                try { if (!IsWindowVisible(h) || GetWindowTextLength(h) == 0 || GetWindow(h, 4) != IntPtr.Zero) return true; string now = ShortcutFile.WindowAppId(h); if (now == own || (StoreIdOf(h) ?? "").Equals(storeId, StringComparison.OrdinalIgnoreCase)) each(h, now); } catch (Exception) { }
                return true;
            }, IntPtr.Zero);
        }

        [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")] class Activator2 { }
        [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IActivator { void ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string args, int options, out uint pid); }
        [DllImport("user32")] static extern bool AllowSetForegroundWindow(int pid);

        /// <summary>every app with a button on the taskbar: a store id, or the path of its .exe.</summary>
        public static List<string> OpenApps()
        {
            List<string> l = new List<string>(); string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            EnumWindows(delegate(IntPtr h, IntPtr x)
            {
                try
                {
                    long ex = GetWindowLongPtr(h, -20).ToInt64(); bool forced = (ex & 0x40000) != 0; int hidden;
                    if (!IsWindowVisible(h) || GetWindowTextLength(h) == 0 || (!forced && ((ex & 0x80) != 0 || GetWindow(h, 4) != IntPtr.Zero))) return true;
                    if (DwmGetWindowAttribute(h, 14, out hidden, 4) == 0 && hidden != 0) return true;
                    string app = StoreIdOf(h) ?? ExeOf(h);
                    if (app != null && !app.Equals(own, StringComparison.OrdinalIgnoreCase) && app.IndexOf("\\WindowsApps\\", StringComparison.OrdinalIgnoreCase) < 0 && !app.EndsWith("\\ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) && !l.Contains(app, StringComparer.OrdinalIgnoreCase)) l.Add(app);
                }
                catch (Exception) { }
                return true;
            }, IntPtr.Zero);
            return l;
        }

        static string StoreIdOf(IntPtr h)
        {
            string id = ShortcutFile.WindowAppId(h); if (id != null && Regex.IsMatch(id, "^" + StoreId + "$")) return id;
            return WithProcess(h, delegate(IntPtr p) { int n = 512; StringBuilder b = new StringBuilder(n); return GetApplicationUserModelId(p, ref n, b) == 0 ? b.ToString() : null; });
        }

        static string ExeOf(IntPtr h) { return WithProcess(h, delegate(IntPtr p) { int n = 1024; StringBuilder b = new StringBuilder(n); return QueryFullProcessImageName(p, 0, b, ref n) ? b.ToString() : null; }); }

        static string WithProcess(IntPtr h, Func<IntPtr, string> ask)
        {
            uint pid; GetWindowThreadProcessId(h, out pid); IntPtr p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
            try { return ask(p); } finally { CloseHandle(p); }
        }

        delegate bool Each(IntPtr h, IntPtr x);
        [DllImport("user32")] static extern bool EnumWindows(Each e, IntPtr x);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
        [DllImport("user32")] static extern IntPtr GetWindow(IntPtr h, uint what);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, uint f, StringBuilder b, ref int n);
        [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref int n, StringBuilder b);
    }
}
