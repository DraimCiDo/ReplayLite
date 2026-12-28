using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;

namespace ReplayLite
{
    sealed class AppSound
    {
        internal static readonly AppSound[] All = { new AppSound("discord", "Discord", "Discord.exe", "DiscordPTB.exe", "DiscordCanary.exe"), new AppSound("spotify", "Spotify", "Spotify.exe") };
        internal static readonly string[] Modes = { "mix", "track", "off" };
        public readonly string Key, Title; public readonly string[] Files;
        AppSound(string key, string title, params string[] files) { Key = key; Title = title; Files = files; }
        internal static bool Supported { get { return Environment.OSVersion.Version.Major > 10 || Environment.OSVersion.Version.Major == 10 && Environment.OSVersion.Version.Build >= 19041; } }
        internal static string Mode(string text, string key)
        { string found = (text ?? "").Split(';').FirstOrDefault(item => item.StartsWith(key + ":", StringComparison.Ordinal)); string mode = found == null ? "" : found.Substring(key.Length + 1); return Array.IndexOf(Modes, mode) > 0 ? mode : "mix"; }
        internal static string Format(Func<string, string> mode) { return string.Join(";", All.Where(app => Mode(app.Key + ":" + mode(app.Key), app.Key) != "mix").Select(app => app.Key + ":" + mode(app.Key))); }
        internal static AppSound[] With(string text, params string[] modes) { return Supported ? All.Where(app => modes.Contains(Mode(text, app.Key))).ToArray() : new AppSound[0]; }
        internal static AudioPipe Pipe(AppSound[] apps, bool except, string device, int volume)
        { var files = apps.SelectMany(app => app.Files).ToArray(); return new AudioPipe(true, s => new AppAudioSource(files, except, device), AudioDeviceChanges.TryCreate(true), 5000, volume); }
    }
    struct ProcessNode
    {
        public int Id, Parent; public string Name; public long Started;
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Entry { public uint Size, Usage, Id; public UIntPtr Heap; public uint Module, Threads, Parent; public int Priority; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint process);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW", SetLastError = true)] static extern bool Process32First(IntPtr snapshot, ref Entry entry);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW", SetLastError = true)] static extern bool Process32Next(IntPtr snapshot, ref Entry entry);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint process);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr process, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        internal static List<ProcessNode> Snapshot()
        {
            var result = new List<ProcessNode>(); IntPtr snapshot = CreateToolhelp32Snapshot(2, 0); if (snapshot == new IntPtr(-1)) throw new System.ComponentModel.Win32Exception();
            try
            {
                var entry = new Entry { Size = (uint)Marshal.SizeOf(typeof(Entry)) };
                for (bool found = Process32First(snapshot, ref entry); found; found = Process32Next(snapshot, ref entry))
                {
                    long created = 0, other; IntPtr process = OpenProcess(0x1000, false, entry.Id); if (process != IntPtr.Zero) { if (!GetProcessTimes(process, out created, out other, out other, out other)) created = 0; CloseHandle(process); }
                    result.Add(new ProcessNode { Id = (int)entry.Id, Parent = (int)entry.Parent, Name = entry.File, Started = created });
                }
            }
            finally { CloseHandle(snapshot); }
            return result;
        }
        internal static int[] Plan(IEnumerable<ProcessNode> all, Func<IEnumerable<int>> sounding, string[] files, bool except)
        {
            var nodes = new Dictionary<int, ProcessNode>(); foreach (var node in all) if (node.Id != 0) nodes[node.Id] = node;
            Func<int, IEnumerable<int>> line = id =>
            {
                var chain = new List<int>(); ProcessNode node, parent;
                while (chain.Count < 64 && nodes.TryGetValue(id, out node)) { chain.Add(id); if (!nodes.TryGetValue(node.Parent, out parent) || chain.Contains(node.Parent) || node.Started != 0 && parent.Started > node.Started) break; id = node.Parent; }
                return chain;
            };
            Func<int, bool> named = id => files.Contains(nodes[id].Name, StringComparer.OrdinalIgnoreCase);
            var roots = nodes.Keys.Where(named).Where(id => !line(id).Skip(1).Any(named)).OrderBy(id => id).ToArray();
            if (!except) return roots; if (roots.Length == 0) return new[] { 0 }; if (roots.Length == 1) return new[] { -roots[0] };
            var above = new HashSet<int>(roots.SelectMany(line)); var chosen = new HashSet<int>(sounding().Where(id => nodes.ContainsKey(id) && !above.Contains(id) && !line(id).Any(roots.Contains)));
            return chosen.Where(id => !line(id).Skip(1).Any(chosen.Contains)).OrderBy(id => id).ToArray();
        }
    }
    sealed class AppAudioSource : IAudioSource
    {
        readonly string[] files; readonly bool except; readonly string device;
        readonly Dictionary<int, IAudioSource> parts = new Dictionary<int, IAudioSource>(); readonly List<MMDevice> outputs = new List<MMDevice>();
        float[] part = new float[0]; int changed; long finished;
        public string Failure { get { return parts.Values.Select(item => item.Failure).FirstOrDefault(text => text != null); } }
        public long CapturedBytes { get { return Interlocked.Read(ref finished); } }
        internal int[] Parts { get { return parts.Keys.ToArray(); } }
        internal AppAudioSource(string[] files, bool except, string device) { this.files = files; this.except = except; this.device = device; }
        public void Start()
        {
            using (var devices = new MMDeviceEnumerator())
                foreach (var output in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)) { outputs.Add(output); output.AudioSessionManager.OnSessionCreated += delegate { Interlocked.Exchange(ref changed, 1); }; output.AudioSessionManager.RefreshSessions(); }
            Refresh();
        }
        IEnumerable<int> Sounding()
        {
            var result = new HashSet<int>();
            foreach (var output in outputs)
            {
                output.AudioSessionManager.RefreshSessions(); var sessions = output.AudioSessionManager.Sessions; if (sessions == null) continue;
                for (int i = 0; i < sessions.Count; i++) using (var session = sessions[i]) if (session.State != NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired) result.Add((int)session.GetProcessID);
            }
            return result;
        }
        static bool Alive(int id) { try { using (System.Diagnostics.Process.GetProcessById(id)) return true; } catch (ArgumentException) { return false; } }
        void Refresh()
        {
            Interlocked.Exchange(ref changed, 0); var plan = ProcessNode.Plan(ProcessNode.Snapshot(), Sounding, files, except);
            foreach (int id in parts.Keys.Except(plan).ToArray()) { parts[id].Dispose(); parts.Remove(id); }
            foreach (int id in plan.Except(parts.Keys).ToArray())
            {
                IAudioSource source = id == 0 ? new WasapiAudioSource(true, device) : (IAudioSource)new ProcessAudioSource(Math.Abs(id), id > 0);
                try { source.Start(); } catch { source.Dispose(); if (id == 0 || Alive(Math.Abs(id))) throw; Interlocked.Exchange(ref changed, 1); continue; } parts.Add(id, source);
            }
        }
        public int Read(float[] values)
        {
            if (Interlocked.CompareExchange(ref changed, 0, 0) != 0) Refresh();
            if (part.Length != values.Length) part = new float[values.Length]; Array.Clear(values, 0, values.Length);
            foreach (var source in parts.Values) { int read = source.Read(part); for (int i = 0; i < read; i++) values[i] += part[i]; }
            if (parts.Count > 1) for (int i = 0; i < values.Length; i++) values[i] = Math.Max(-1f, Math.Min(1f, values[i]));
            Interlocked.Add(ref finished, values.Length * 4); return values.Length;
        }
        public void Dispose()
        {
            foreach (var source in parts.Values) try { source.Dispose(); } catch (Exception) { } parts.Clear();
            foreach (var output in outputs) try { output.AudioSessionManager.Dispose(); output.Dispose(); } catch (Exception) { } outputs.Clear();
        }
    }
    sealed class ProcessAudioSource : IAudioSource
    {
        const int Capacity = 48000, Ready = 3840;
        [ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IAgile { }
        [ComImport, Guid("72a22d78-cde4-431d-b8cc-843a71199b6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IOperation { [PreserveSig] int GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object activated); }
        [ComImport, Guid("41d949ab-9862-444a-80f6-c261334da5eb"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICompletion { [PreserveSig] int ActivateCompleted(IOperation operation); }
        [ComImport, Guid("1cb9ad4c-dbfa-4c32-b178-c2f568a703b2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IClient
        {
            [PreserveSig] int Initialize(int mode, uint flags, long duration, long period, ref Format format, IntPtr session);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint frames);
            [PreserveSig] int IsFormatSupported(int mode, IntPtr format, IntPtr closest);
            [PreserveSig] int GetMixFormat(out IntPtr format);
            [PreserveSig] int GetDevicePeriod(out long normal, out long minimum);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr handle);
            [PreserveSig] int GetService(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object service);
        }
        [ComImport, Guid("c8adbd64-e71e-48a0-a4de-185c395cd317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICapture
        {
            [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, IntPtr devicePosition, IntPtr counterPosition);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Format { public ushort Tag, Channels; public uint Rate, Bytes; public ushort Block, Bits, Extra; }
        [StructLayout(LayoutKind.Sequential)] struct Activation { public int Type, Process, Mode; }
        [StructLayout(LayoutKind.Sequential)] struct Variant { public ushort Type, A, B, C; public int Size; public IntPtr Data; }
        [ClassInterface(ClassInterfaceType.None)]
        sealed class Completion : ICompletion, IAgile { public readonly ManualResetEvent Done = new ManualResetEvent(false); public int ActivateCompleted(IOperation operation) { Done.Set(); return 0; } }
        [DllImport("mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int ActivateAudioInterfaceAsync(string path, ref Guid id, ref Variant options, ICompletion completion, out IOperation operation);

        readonly int process; readonly bool include; readonly float[] ring = new float[Capacity]; float[] packet = new float[0];
        IClient client; ICapture capture; AutoResetEvent signal; int first, count; bool flowing; volatile string failure; long capturedBytes;
        public string Failure { get { return failure; } }
        public long CapturedBytes { get { return Interlocked.Read(ref capturedBytes); } }
        internal ProcessAudioSource(int process, bool include) { this.process = process; this.include = include; }
        public void Start()
        {
            object activated = Activate(); client = (IClient)activated; var format = new Format { Tag = 3, Channels = 2, Rate = 48000, Bytes = 384000, Block = 8, Bits = 32 };
            Need("Initialize", client.Initialize(0, 0x00060000, 5000000, 0, ref format, IntPtr.Zero)); signal = new AutoResetEvent(false); Need("SetEventHandle", client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle()));
            var id = typeof(ICapture).GUID; object service; Need("GetService", client.GetService(ref id, out service)); capture = (ICapture)service; Need("Start", client.Start());
        }
        static void Need(string step, int result) { if (result < 0) throw new COMException("Process loopback " + step + ": 0x" + result.ToString("X8"), result); }
        object Activate()
        {
            var options = new Activation { Type = 1, Process = process, Mode = include ? 0 : 1 }; int size = Marshal.SizeOf(typeof(Activation)); IntPtr memory = Marshal.AllocHGlobal(size); bool done = false; IOperation operation = null; var completion = new Completion();
            try
            {
                Marshal.StructureToPtr(options, memory, false); var variant = new Variant { Type = 65, Size = size, Data = memory }; var id = typeof(IClient).GUID;
                int started = ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref id, ref variant, completion, out operation); done = started < 0; Need("Activate", started);
                done = completion.Done.WaitOne(3000); if (!done) throw new TimeoutException(L.T("Windows не ответила на запрос звука программы.")); int result; object activated; Need("GetActivateResult", operation.GetActivateResult(out result, out activated)); Need("Activation", result); return activated;
            }
            finally { if (done) { Marshal.FreeHGlobal(memory); completion.Done.Dispose(); } if (operation != null) Marshal.ReleaseComObject(operation); }
        }
        void Drain()
        {
            uint frames;
            while (true)
            {
                int state = capture.GetNextPacketSize(out frames); if (state >= 0 && frames == 0) return; IntPtr data; uint flags;
                if (state >= 0) state = capture.GetBuffer(out data, out frames, out flags, IntPtr.Zero, IntPtr.Zero); else { data = IntPtr.Zero; flags = 0; }
                if (state < 0) { failure = Marshal.GetExceptionForHR(state).Message; return; }
                int length = (int)frames * 2; if (packet.Length < length) packet = new float[length]; if ((flags & 2) != 0) Array.Clear(packet, 0, length); else Marshal.Copy(data, packet, 0, length); capture.ReleaseBuffer(frames);
                for (int i = Math.Max(0, length - Capacity); i < length; i++) { ring[(first + count) % Capacity] = packet[i]; if (count < Capacity) count++; else first = (first + 1) % Capacity; } Interlocked.Add(ref capturedBytes, length * 4);
            }
        }
        public int Read(float[] values)
        {
            Drain(); if (!flowing && count < Ready) return 0; flowing = count >= values.Length; int read = Math.Min(count, values.Length);
            for (int i = 0; i < read; i++) values[i] = ring[(first + i) % Capacity]; first = (first + read) % Capacity; count -= read; return read;
        }
        public void Dispose()
        {
            if (client != null) client.Stop(); if (capture != null) Marshal.ReleaseComObject(capture); if (client != null) Marshal.ReleaseComObject(client); capture = null; client = null; if (signal != null) signal.Dispose(); signal = null;
        }
    }
}
