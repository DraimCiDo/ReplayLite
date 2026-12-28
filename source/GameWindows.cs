using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace ReplayLite
{
    static class GameWindows
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        delegate bool EnumProc(IntPtr window, IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc, IntPtr state);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window, uint command);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect rect);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        internal static bool Exists(IntPtr window) { return IsWindow(window); }
        internal static bool Foreground(IntPtr window) { return GetForegroundWindow() == window; }
        internal static Size ClientSize(IntPtr window)
        { Rect r; return !IsWindow(window) || IsIconic(window) || !GetClientRect(window, out r) || r.Right < 320 || r.Bottom < 200 ? Size.Empty : new Size(r.Right, r.Bottom); }
        internal static IntPtr Find(int pid)
        {
            IntPtr best = IntPtr.Zero; long area = 0;
            EnumWindows((window, state) =>
            {
                uint owner; GetWindowThreadProcessId(window, out owner); if (owner != pid || !IsWindowVisible(window) || GetWindow(window, 4) != IntPtr.Zero) return true;
                var size = ClientSize(window); long value = (long)size.Width * size.Height; if (value > area) { area = value; best = window; } return true;
            }, IntPtr.Zero);
            return best;
        }
        internal static Size Fit(Size source, string resolution)
        {
            double scale = 1; if (resolution != "native") scale = Math.Min(1, Math.Min((resolution == "720" ? 1280.0 : 1920.0) / source.Width, (resolution == "720" ? 720.0 : 1080.0) / source.Height));
            return new Size(Math.Max(2, (int)Math.Round(source.Width * scale) & ~1), Math.Max(2, (int)Math.Round(source.Height * scale) & ~1));
        }
    }
    sealed class GameProfile
    {
        public string File, Name, Audio = "both", Resolution = "native"; public bool Enabled, WindowOnly, Hdr, Whole; public int SystemVolume = 100, MicrophoneVolume = 100, Seconds = 120, Fps = 30, Mbps = 8;
        public override string ToString() { return Name; }
        internal string Line { get { return string.Join("|", new[] { File, Enabled ? "1" : "0", Seconds.ToString(CultureInfo.InvariantCulture), Fps.ToString(CultureInfo.InvariantCulture), Mbps.ToString(CultureInfo.InvariantCulture), Audio, Resolution, WindowOnly ? "1" : "0", SystemVolume.ToString(CultureInfo.InvariantCulture), MicrophoneVolume.ToString(CultureInfo.InvariantCulture), Hdr ? "1" : "0", Whole ? "1" : "0", Name }); } }
        internal static GameProfile Parse(string line)
        {
            var p = line.Split(new[] { '|' }, 13); int seconds, fps, mbps, system, microphone;
            if (p.Length != 13 || !GameCatalog.ValidExtra(p[0]) || p[0].Length == 0 || p[0].Length > 260 || !int.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out seconds) || !int.TryParse(p[3], NumberStyles.None, CultureInfo.InvariantCulture, out fps) || !int.TryParse(p[4], NumberStyles.None, CultureInfo.InvariantCulture, out mbps) || !int.TryParse(p[8], NumberStyles.None, CultureInfo.InvariantCulture, out system) || !int.TryParse(p[9], NumberStyles.None, CultureInfo.InvariantCulture, out microphone) || !new[] { "both", "system", "microphone", "none" }.Contains(p[5]) || !new[] { "native", "1080", "720" }.Contains(p[6])) return null;
            string name = GameCatalog.CleanName(p[12]); return new GameProfile { File = p[0].ToLowerInvariant(), Name = name.Length == 0 ? p[0] : name, Enabled = p[1] == "1", Seconds = Math.Max(10, Math.Min(600, seconds)), Fps = fps == 60 ? 60 : 30, Mbps = Math.Max(2, Math.Min(30, mbps)), Audio = p[5], Resolution = p[6], WindowOnly = p[7] == "1", SystemVolume = Math.Min(100, system), MicrophoneVolume = Math.Min(100, microphone), Hdr = p[10] == "1", Whole = p[11] == "1" };
        }
    }
    public sealed partial class Settings
    {
        const int ProfileLimit = 100;
        public bool WindowOnly; internal readonly List<GameProfile> Profiles = new List<GameProfile>();
        static string FileKey(string path) { return string.IsNullOrEmpty(path) ? "" : path.Substring(path.LastIndexOfAny(new[] { '\\', '/' }) + 1).ToLowerInvariant(); }
        internal GameProfile Profile(string path) { string key = FileKey(path); return key.Length == 0 ? null : Profiles.Find(p => p.File == key); }
        internal void AddProfile(GameProfile profile) { if (profile != null && Profiles.Count < ProfileLimit && Profile(profile.File) == null) Profiles.Add(profile); }
        internal bool Remember(string path, string name)
        {
            string key = FileKey(path); if (key.Length == 0 || Profile(key) != null) return false;
            if (Profiles.Count >= ProfileLimit) { int old = Profiles.FindIndex(p => !p.Enabled); if (old < 0) return false; Profiles.RemoveAt(old); }
            var profile = new GameProfile { File = key, Name = name }; CopyTo(profile); Profiles.Add(profile); return true;
        }
        internal void CopyTo(GameProfile p) { p.Seconds = Seconds; p.Fps = Fps; p.Mbps = Mbps; p.Audio = Audio; p.Resolution = Resolution; p.WindowOnly = WindowOnly; p.SystemVolume = SystemVolume; p.MicrophoneVolume = MicrophoneVolume; p.Hdr = Hdr; p.Whole = Whole; }
        internal Settings For(string path)
        {
            var p = Profile(path); if (p == null || !p.Enabled) return this;
            var copy = (Settings)MemberwiseClone(); copy.Seconds = p.Seconds; copy.Fps = p.Fps; copy.Mbps = p.Mbps; copy.Audio = p.Audio; copy.Resolution = p.Resolution; copy.WindowOnly = p.WindowOnly; copy.SystemVolume = p.SystemVolume; copy.MicrophoneVolume = p.MicrophoneVolume; copy.Hdr = p.Hdr; copy.Whole = p.Whole; return copy;
        }
        internal string CaptureKey { get { return Seconds + "|" + Fps + "|" + Mbps + "|" + Audio + "|" + Resolution + "|" + SystemVolume + "|" + MicrophoneVolume + "|" + Hdr + "|" + Whole; } }
    }
}
