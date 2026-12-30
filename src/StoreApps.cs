using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace Sayorcons
{
    /// <summary>one app from the microsoft store in the "add an app" list.</summary>
    public sealed class AppVm : INotifyPropertyChanged
    {
        public string Name { get; set; }
        public string Id, Exe;
        /// <summary>it has a restyled shortcut, but the taskbar still has the app pinned the normal way.</summary>
        public bool Old;
        public string Where { get; set; }
        public System.Windows.Visibility WhereShown { get { return Where == null ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible; } }
        public void Show(Img m) { ImageSource s = Imaging.ToBitmap(m.Resize(72, 72)); if (s.CanFreeze) s.Freeze(); Pic = s; }
        public ImageSource Pic { get; set; }
        public bool Got;
        bool ticked;
        public bool Ticked { get { return ticked; } set { if (ticked == value) return; ticked = value; Tell("Ticked"); } }
        public System.Windows.Visibility TickShown { get { return Got ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible; } }
        public System.Windows.Visibility GotShown { get { return Got ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed; } }
        public event PropertyChangedEventHandler PropertyChanged;
        public void Added() { Got = true; Ticked = false; Tell("TickShown"); Tell("GotShown"); }
        void Tell(string what) { if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs(what)); }
    }

    /// <summary>store type apps (claude, calculator...) don't come with a shortcut file, so there's nothing to restyle till we make one.</summary>
    public static class StoreApps
    {
        /// <summary>every store app on this pc with its icon. slow, call it on its own STA thread.</summary>
        public static List<AppVm> List(string desktop)
        {
            List<AppVm> l = new List<AppVm>(); Type t = Type.GetTypeFromProgID("Shell.Application"); object shell = Activator.CreateInstance(t);
            object folder = t.InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, shell, new object[] { "shell:AppsFolder" }); if (folder == null) return l;
            foreach (object it in (IEnumerable)Ask(folder, "Items", BindingFlags.InvokeMethod))
            {
                string id = Ask(it, "Path", BindingFlags.GetProperty) as string, name = Ask(it, "Name", BindingFlags.GetProperty) as string;
                if (id == null || string.IsNullOrWhiteSpace(name) || !Regex.IsMatch(id, @"^[\w.\-]+_[a-z0-9]{13}![\w.\-]+$")) continue;
                Img m = IconReader.FromShell("shell:AppsFolder\\" + id); if (m == null) continue;
                AppVm a = new AppVm(); a.Name = name; a.Id = id; a.Show(m); a.Got = File.Exists(FileFor(desktop, name)); l.Add(a);
            }
            return l.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>one store app by its id, null if it isn't installed.</summary>
        public static AppVm One(string id, string desktop)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application"); object shell = Activator.CreateInstance(t), folder = t.InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, shell, new object[] { "shell:AppsFolder" });
                object it = folder.GetType().InvokeMember("ParseName", BindingFlags.InvokeMethod, null, folder, new object[] { id }); if (it == null) return null;
                Img m = IconReader.FromShell("shell:AppsFolder\\" + id); if (m == null) return null;
                AppVm a = new AppVm(); a.Name = (string)Ask(it, "Name", BindingFlags.GetProperty); a.Id = id; a.Show(m); a.Got = File.Exists(FileFor(desktop, a.Name)); return a;
            }
            catch (Exception) { return null; }
        }

        public static string NameOf(string exe)
        {
            string name = null; try { name = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch (Exception) { }
            return string.IsNullOrWhiteSpace(name) || name.Length > 60 ? Path.GetFileNameWithoutExtension(exe) : name.Trim();
        }

        static object Ask(object o, string what, BindingFlags how) { return o.GetType().InvokeMember(what, how, null, o, null); }

        static string FileFor(string desktop, string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
            return Path.Combine(desktop, name.Trim().TrimEnd('.') + ".lnk");
        }

        /// <summary>puts a shortcut to a store app on the desktop. it keeps the app's own picture in root so there's an original to go back to. never overwrites anything.</summary>
        public static string Make(AppVm a, string desktop, string root)
        {
            if (a.Exe != null) return MakeExe(a.Exe, desktop);
            string file = FileFor(desktop, a.Name); if (File.Exists(file)) return file;
            Img m = IconReader.FromShell("shell:AppsFolder\\" + a.Id); if (m == null) throw new IOException("couldn't get " + a.Name + "'s icon");
            string dir = Path.Combine(root, "apps"), ico = Path.Combine(dir, a.Id.Replace('!', '-') + ".ico"); Directory.CreateDirectory(dir);
            File.WriteAllBytes(ico, Imaging.Ico(Imaging.IcoSizes.Select(n => m.Resize(n, n)).ToList()));
            ShortcutFile.Make(file, Opener(root), "--open " + a.Id, new ShortcutFile.IconRef(ico, 0), Taskbar.IdFor(a.Id));
            return file;
        }

        /// <summary>store shortcuts open their app through a copy of sayorcons that stays put, so they don't break when sayorcons.exe gets moved.</summary>
        static string Opener(string root)
        {
            string to = Path.Combine(root, "apps", "sayorcons.exe"), me = typeof(StoreApps).Assembly.Location; Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (!string.Equals(to, me, StringComparison.OrdinalIgnoreCase)) { try { File.Copy(me, to, true); } catch (IOException) { if (!File.Exists(to)) throw; } }
            return to;
        }

        /// <summary>keeps that copy up to date and moves shortcuts from the first try (they opened the app through explorer) over to it.</summary>
        public static void KeepUp(Library lib, IList<Shortcut> all)
        {
            bool copied = false;
            foreach (Shortcut s in all)
            {
                try
                {
                    if (!s.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) continue; bool ours = Taskbar.Opens(s.Path) != null; Match m = Regex.Match(ShortcutFile.GetArgs(s.Path), @"^shell:AppsFolder\\([\w.\-]+_[a-z0-9]{13}![\w.\-]+)$");
                    bool first = !ours && m.Success && File.Exists(Path.Combine(lib.Root, "apps", m.Groups[1].Value.Replace('!', '-') + ".ico")); if (!ours && !first) continue;
                    if (!copied) { Opener(lib.Root); copied = true; } if (!first) continue;
                    string id = m.Groups[1].Value, saved = lib.Copy(s); foreach (string f in new string[] { s.Path, saved }) if (File.Exists(f)) ShortcutFile.Retarget(f, Opener(lib.Root), "--open " + id, Taskbar.IdFor(id));
                }
                catch (Exception) { }
            }
        }

        /// <summary>same for a plain .exe that has no shortcut.</summary>
        public static string MakeExe(string exe, string desktop)
        {
            string name = NameOf(exe);
            for (int i = 1; ; i++)
            {
                string file = FileFor(desktop, i == 1 ? name : name + " " + i);
                if (!File.Exists(file)) { ShortcutFile.Make(file, exe, null, new ShortcutFile.IconRef(), null); return file; }
                if (string.Equals(ShortcutFile.GetTarget(file), exe, StringComparison.OrdinalIgnoreCase)) return file;
            }
        }
    }
}
