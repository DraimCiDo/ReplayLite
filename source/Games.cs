using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace ReplayLite
{
    sealed class GameInfo { public int Pid; public string Name, Path; }
    static class GameCatalog
    {
        static readonly string[] Roots = { @"\steamapps\common\", @"\Epic Games\", @"\Riot Games\", @"\GOG Galaxy\Games\", @"\GOG Games\", @"\XboxGames\", @"\EA Games\", @"\Origin Games\", @"\Ubisoft Game Launcher\games\", @"\Rockstar Games\" };
        static readonly string[] SkippedFolders = { "Launcher", "Riot Client", "Social Club", "Epic Online Services", "DirectXRedist", "wallpaper_engine", "SteamVR", "Steamworks Shared", "Blender", "Aseprite", "OBS Studio", "Soundpad", "Lossless Scaling", "Borderless Gaming", "ShareX", "Krita" };
        static readonly string[] SkippedPrograms = { "crash", "unins", "setup", "install", "launcher", "redist", "helper", "anticheat", "easyanticheat", "beservice", "leagueclient", "webhelper", "overlay" };
        internal static string[] Extra(string list)
        { return (list ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries).Select(item => item.Trim().Trim('"')).Where(item => item.Length > 0).ToArray(); }
        internal static bool ValidExtra(string list)
        { return list != null && list.Length <= 2000 && list.IndexOfAny(new[] { '\r', '\n', '<', '>', '|', '*', '?' }) < 0; }
        internal static string Detect(string executable, string extra)
        {
            if (string.IsNullOrEmpty(executable)) return null;
            string path = executable.Replace('/', '\\'), file = path.Substring(path.LastIndexOf('\\') + 1);
            string stem = file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file.Substring(0, file.Length - 4) : file;
            foreach (string item in Extra(extra))
                if (item.Equals(file, StringComparison.OrdinalIgnoreCase) || item.Equals(stem, StringComparison.OrdinalIgnoreCase) || item.Replace('/', '\\').Equals(path, StringComparison.OrdinalIgnoreCase)) return CleanName(stem);
            foreach (string root in Roots)
            {
                int start = path.IndexOf(root, StringComparison.OrdinalIgnoreCase); if (start < 0) continue;
                string rest = path.Substring(start + root.Length); int slash = rest.IndexOf('\\'); if (slash <= 0) continue;
                string folder = rest.Substring(0, slash);
                if (folder.StartsWith("UE_", StringComparison.OrdinalIgnoreCase) || SkippedFolders.Any(item => item.Equals(folder, StringComparison.OrdinalIgnoreCase))) return null;
                if (SkippedPrograms.Any(item => stem.IndexOf(item, StringComparison.OrdinalIgnoreCase) >= 0)) return null;
                return CleanName(folder);
            }
            return null;
        }
        internal static string CleanName(string name)
        {
            var result = new StringBuilder(); foreach (char ch in name ?? "") if (!char.IsControl(ch) && Array.IndexOf(Path.GetInvalidFileNameChars(), ch) < 0 && "\\/:*?\"<>|{}".IndexOf(ch) < 0) result.Append(ch);
            string clean = result.ToString().Trim(' ', '.'); if (clean.Length > 60) clean = clean.Substring(0, 60).Trim(' ', '.');
            return Settings.ReservedName(clean) ? "_" + clean : clean;
        }
    }
    sealed class GameWatcher : IDisposable
    {
        delegate void WinEventProc(IntPtr hook, uint type, IntPtr window, int item, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint process);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);
        sealed class ProcessWait : WaitHandle { public ProcessWait(IntPtr handle) { SafeWaitHandle = new SafeWaitHandle(handle, true); } }
        readonly Control owner; readonly Func<string> extra; readonly Action<GameInfo> started; readonly Action<int> exited; readonly WinEventProc proc;
        IntPtr hook; ProcessWait process; RegisteredWaitHandle wait; int watched, lastPid; string lastExtra; bool disposed;
        internal bool HookActive { get { return hook != IntPtr.Zero; } }
        internal int WatchedPid { get { return watched; } }
        public GameWatcher(Control owner, Func<string> extra, Action<GameInfo> started, Action<int> exited)
        {
            this.owner = owner; this.extra = extra; this.started = started; this.exited = exited; proc = Foreground;
            hook = SetWinEventHook(3, 3, IntPtr.Zero, proc, 0, 0, 2);
        }
        void Foreground(IntPtr source, uint type, IntPtr window, int item, int child, uint thread, uint time) { Inspect(window); }
        internal void CheckNow() { lastPid = 0; Inspect(GetForegroundWindow()); }
        void Inspect(IntPtr window)
        {
            if (disposed || window == IntPtr.Zero) return;
            uint pid; GetWindowThreadProcessId(window, out pid); string list = extra();
            if (pid == 0 || (pid == lastPid && list == lastExtra)) return; lastPid = (int)pid; lastExtra = list;
            string path = PathOf(pid), name = GameCatalog.Detect(path, list);
            if (!string.IsNullOrEmpty(name) && Watch((int)pid)) started(new GameInfo { Pid = (int)pid, Name = name, Path = path });
        }
        static string PathOf(uint pid)
        {
            IntPtr handle = OpenProcess(0x1000, false, pid); if (handle == IntPtr.Zero) return null;
            using (var owned = new SafeWaitHandle(handle, true)) { var text = new StringBuilder(2048); uint size = 2048; return QueryFullProcessImageName(handle, 0, text, ref size) ? text.ToString() : null; }
        }
        internal bool Watch(int pid)
        {
            if (pid == watched) return true;
            IntPtr handle = OpenProcess(0x100000, false, (uint)pid); if (handle == IntPtr.Zero) return false;
            Release(); process = new ProcessWait(handle); watched = pid;
            wait = ThreadPool.RegisterWaitForSingleObject(process, delegate { Exited(pid); }, null, Timeout.Infinite, true); return true;
        }
        void Exited(int pid)
        {
            try { if (!disposed && owner.IsHandleCreated) owner.BeginInvoke(new Action(delegate { if (disposed || pid != watched) return; Release(); lastPid = 0; exited(pid); })); }
            catch (InvalidOperationException) { }
        }
        void Release() { if (wait != null) { wait.Unregister(null); wait = null; } if (process != null) { process.Dispose(); process = null; } watched = 0; }
        public void Dispose() { if (disposed) return; disposed = true; if (hook != IntPtr.Zero) { UnhookWinEvent(hook); hook = IntPtr.Zero; } Release(); }
    }
}
