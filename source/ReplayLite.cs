using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    public sealed partial class Settings
    {
        public int Seconds = 120, Fps = 30, Mbps = 8, Display = 0;
        public int DisplayAdapter, Rotation;
        public string MonitorId = "";
        public KeyBinding Hotkey = KeyBinding.Default;
        public string Audio = "both";
        public string SystemDevice = "", MicrophoneDevice = "", BufferFolder = "";
        public int SystemVolume = 100, MicrophoneVolume = 100, FreeSpaceMb = 128;
        public bool StopWhenLowSpace = true, Animations = true, SaveNotification = true, SaveSound = false, CaptureCursor = true;
        public string BufferHome { get { return string.IsNullOrEmpty(BufferFolder) ? Home : BufferFolder; } }
        public string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "ReplayLite");
        public static readonly bool Portable = File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portable.flag"));
        public static readonly string Home = Portable ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReplayLite");
        public static Settings Load()
        { return LoadFromFile(Path.Combine(Home, "settings.txt")); }
        internal static Settings LoadFromFile(string file)
        {
            var s = new Settings();
            if (Portable) s.Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Replays");
            try
            {
                foreach (var line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    var p = line.Split(new[] { '=' }, 2); if (p.Length != 2) continue;
                    int v;
                    bool flag;
                    switch (p[0])
                    {
                        case "Seconds": if (int.TryParse(p[1], out v)) s.Seconds = Math.Max(10, Math.Min(600, v)); break;
                        case "Fps": if (int.TryParse(p[1], out v)) s.Fps = v == 60 ? 60 : 30; break;
                        case "Mbps": if (int.TryParse(p[1], out v)) s.Mbps = Math.Max(2, Math.Min(30, v)); break;
                        case "Display": if (int.TryParse(p[1], out v)) s.Display = Math.Max(0, Math.Min(63, v)); break;
                        case "DisplayAdapter": if (int.TryParse(p[1], out v)) s.DisplayAdapter = Math.Max(0, Math.Min(31, v)); break;
                        case "MonitorId": s.MonitorId = p[1]; break;
                        case "HotkeyModifiers": if (int.TryParse(p[1], out v)) s.Hotkey.Modifiers = (uint)v; break;
                        case "HotkeyKey": if (int.TryParse(p[1], out v)) s.Hotkey.Key = (Keys)v; break;
                        case "Audio": if (new[] { "both", "system", "microphone", "none" }.Contains(p[1])) s.Audio = p[1]; break;
                        case "SystemDevice": s.SystemDevice = p[1]; break;
                        case "MicrophoneDevice": s.MicrophoneDevice = p[1]; break;
                        case "SystemVolume": if (int.TryParse(p[1], out v)) s.SystemVolume = Math.Max(0, Math.Min(100, v)); break;
                        case "MicrophoneVolume": if (int.TryParse(p[1], out v)) s.MicrophoneVolume = Math.Max(0, Math.Min(100, v)); break;
                        case "FreeSpaceMb": if (int.TryParse(p[1], out v)) s.FreeSpaceMb = Math.Max(128, Math.Min(10240, v)); break;
                        case "StopWhenLowSpace": if (bool.TryParse(p[1], out flag)) s.StopWhenLowSpace = flag; break;
                        case "Animations": if (bool.TryParse(p[1], out flag)) s.Animations = flag; break;
                        case "SaveNotification": if (bool.TryParse(p[1], out flag)) s.SaveNotification = flag; break;
                        case "SaveSound": if (bool.TryParse(p[1], out flag)) s.SaveSound = flag; break;
                        case "CaptureCursor": if (bool.TryParse(p[1], out flag)) s.CaptureCursor = flag; break;
                        default: s.LoadPreference(p[0], p[1]); break;
                        case "BufferFolder": if (p[1].Length == 0) s.BufferFolder = ""; else if (ValidAbsolutePath(p[1])) s.BufferFolder = p[1]; break;
                        case "Folder": if (Path.IsPathRooted(p[1])) s.Folder = p[1]; else if (Portable) s.Folder = Deployment.Child(AppDomain.CurrentDomain.BaseDirectory, p[1]); break;
                    }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            if (!s.Hotkey.Valid) s.Hotkey = KeyBinding.Default;
            if (!s.MarkHotkey.Valid) s.MarkHotkey = KeyBinding.DefaultMark;
            return s;
        }
        public void Save()
        { SaveToFile(Path.Combine(Home, "settings.txt")); }
        internal static bool ValidAbsolutePath(string path)
        { try { string root = Path.GetPathRoot(path); return Path.IsPathRooted(path) && root.Length >= 3 && (root.StartsWith(@"\\") || root.EndsWith(@"\")) && Path.GetFullPath(path).Length > 0 && path.IndexOfAny(new[] { '\r', '\n' }) < 0; } catch (ArgumentException) { return false; } catch (NotSupportedException) { return false; } catch (PathTooLongException) { return false; } }
        internal void SaveToFile(string file)
        {
            if (!string.IsNullOrEmpty(BufferFolder) && !ValidAbsolutePath(BufferFolder)) throw new ArgumentException(L.T("Укажите абсолютный путь папки буфера."));
            ValidatePreferences(); Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file)));
            string target = file, pending = target + ".new";
            string storedFolder = Folder, appPrefix = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory).TrimEnd('\\') + "\\";
            if (Portable && Path.GetFullPath(Folder).StartsWith(appPrefix, StringComparison.OrdinalIgnoreCase)) storedFolder = Path.GetFullPath(Folder).Substring(appPrefix.Length);
            File.WriteAllLines(pending, new[] { "Seconds=" + Seconds, "Fps=" + Fps, "Mbps=" + Mbps, "Display=" + Display, "DisplayAdapter=" + DisplayAdapter, "MonitorId=" + MonitorId, "HotkeyModifiers=" + Hotkey.Modifiers, "HotkeyKey=" + (int)Hotkey.Key, "Audio=" + Audio, "Folder=" + storedFolder,
                "SystemDevice=" + SystemDevice, "MicrophoneDevice=" + MicrophoneDevice, "SystemVolume=" + SystemVolume, "MicrophoneVolume=" + MicrophoneVolume, "BufferFolder=" + BufferFolder, "FreeSpaceMb=" + FreeSpaceMb, "StopWhenLowSpace=" + StopWhenLowSpace, "Animations=" + Animations, "SaveNotification=" + SaveNotification, "SaveSound=" + SaveSound, "CaptureCursor=" + CaptureCursor }, Encoding.UTF8);
            File.AppendAllLines(pending, PreferenceLines(), Encoding.UTF8);
            if (File.Exists(target)) File.Replace(pending, target, null); else File.Move(pending, target);
        }
    }

    // Raw audio alone is transported through small pipes. Video never passes through managed RAM.
    public sealed class AudioPipe : IDisposable
    {
        public readonly string Name = "ReplayLite-" + Guid.NewGuid().ToString("N");
        public string InputPath { get { return @"\\.\pipe\" + Name; } }
        readonly NamedPipeServerStream pipe;
        readonly ManualResetEvent stop = new ManualResetEvent(false);
        readonly Func<bool, IAudioSource> openSource;
        readonly AudioDeviceChanges changes;
        readonly int retryMilliseconds;
        readonly float gain;
        volatile IAudioSource source;
        Task pump;
        volatile bool disposed;
        long capturedBytes;
        public readonly bool SystemAudio; internal string Title;
        public volatile bool Available;
        public volatile string Warning, Failure;
        public long CapturedBytes { get { var current = source; return Interlocked.Read(ref capturedBytes) + (current == null ? 0 : current.CapturedBytes); } }

        public AudioPipe(bool system) : this(system, s => new WasapiAudioSource(s), AudioDeviceChanges.TryCreate(system), 5000) { }
        public AudioPipe(bool system, string device, int volume) : this(system, s => new WasapiAudioSource(s, device), AudioDeviceChanges.TryCreate(system, device), 5000, volume) { }
        internal AudioPipe(bool system, Func<bool, IAudioSource> factory, AudioDeviceChanges notifications = null, int retryMs = 5000, int volume = 100)
        {
            SystemAudio = system; openSource = factory; changes = notifications; retryMilliseconds = retryMs; gain = Math.Max(0, Math.Min(100, volume)) / 100f;
            try { pipe = new NamedPipeServerStream(Name, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 16384, 16384); }
            catch { if (changes != null) changes.Dispose(); stop.Dispose(); throw; }
        }
        void DropSource()
        {
            Available = false; var previous = source; source = null;
            if (previous == null) return;
            Interlocked.Add(ref capturedBytes, previous.CapturedBytes);
            try { previous.Dispose(); } catch (Exception) { }
        }
        public void Start()
        {
            // Capture starts only after FFmpeg opens this input, avoiding stale startup audio.
            pump = Task.Run(delegate
            {
                try
                {
                    pipe.WaitForConnection();
                    if (stop.WaitOne(0)) return;
                    var values = new float[1920]; var bytes = new byte[values.Length * 4];
                    var clock = Stopwatch.StartNew(); long blocks = 0, retryAt = 0; int deviceVersion = changes == null ? 0 : changes.Version;
                    while (!stop.WaitOne(0))
                    {
                        long now = clock.ElapsedMilliseconds;
                        if (changes != null && deviceVersion != changes.Version)
                        { deviceVersion = changes.Version; DropSource(); retryAt = now; }
                        if (source != null && source.Failure != null)
                        { Warning = source.Failure; DropSource(); retryAt = now; }
                        if (source == null && now >= retryAt)
                        {
                            retryAt = now + retryMilliseconds;
                            try { source = openSource(SystemAudio); source.Start(); Warning = null; Available = true; }
                            catch (Exception error) { Warning = error.Message; DropSource(); }
                        }
                        Array.Clear(values, 0, values.Length);
                        if (source != null)
                        {
                            try { int read = source.Read(values); if (read < values.Length) Array.Clear(values, read, values.Length - read); }
                            catch (Exception error) { Warning = error.Message; DropSource(); Array.Clear(values, 0, values.Length); retryAt = now + retryMilliseconds; }
                        }
                        ApplyGain(values, gain);
                        Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
                        pipe.Write(bytes, 0, bytes.Length);
                        blocks++;
                        int delay = (int)(blocks * 20 - clock.ElapsedMilliseconds);
                        if (delay > 0) stop.WaitOne(delay);
                        // FFmpeg queue stays bounded; a blocked pipe applies backpressure.
                    }
                }
                catch (Exception e) { if (!disposed) Failure = e.Message; }
                finally { DropSource(); }
            });
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; stop.Set();
            try { pipe.Dispose(); } catch { }
            if (pump != null) try { pump.Wait(2000); } catch { }
            if (changes != null) changes.Dispose();
            if (pump == null || pump.IsCompleted) stop.Dispose();
            else pump.ContinueWith(delegate { stop.Dispose(); }, TaskScheduler.Default);
        }
        internal static void ApplyGain(float[] values, float gain)
        { if (gain == 1f) return; for (int i = 0; i < values.Length; i++) values[i] *= gain; }
    }

    public sealed class Segment
    {
        public string Name; public double Start, End;
    }
    public sealed partial class Recorder : IDisposable
    {
        public readonly Settings Config;
        readonly string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "ffmpeg.exe");
        readonly object gate = new object(), logGate = new object();
        readonly Queue<string> errors = new Queue<string>();
        readonly List<AudioPipe> audio = new List<AudioPipe>();
        readonly SemaphoreSlim saver = new SemaphoreSlim(1, 1);
        Process process;
        System.Threading.Timer cleaner;
        string session;
        string savedLastSegment;
        readonly List<Segment> retainedSegments = new List<Segment>();
        readonly Func<List<string>, string, Action<string>, Process> captureLauncher;
        readonly Func<string, long> availableSpace;
        readonly List<ClipMark> marks = new List<ClipMark>(); internal int SavedKills { get; private set; }
        double savedEnd;
        int nextSegmentNumber;
        double timestampOffset;
        volatile bool recovering;
        string retainedVideoFormat;
        int retainedRotation;
        bool graphicsCapture;
        IntPtr captureMonitor; internal IntPtr Window; internal System.Drawing.Size Source; System.Drawing.Size canvas, pendingCanvas; bool sourceChosen, endRequested; long lastGraphicsRetry;
        string captureFault, lastCompletedSegment;
        long lastProgressTick;
        long lastImageCheck;
        string lastBlackSegment;
        bool resetBlackBuffer;
        readonly Func<CancellationToken, Task<byte[]>> alternateImageProbe;
        public bool UsingGraphicsCapture { get { return graphicsCapture; } }
        bool UseGraphics { get { return Window != IntPtr.Zero || graphicsCapture; } }
        bool Shrinks { get { return Config.Resolution != "native" && (Source.IsEmpty || GameWindows.Fit(Source, Config.Resolution) != GameWindows.Fit(Source, "native")); } }
        internal bool WindowLost { get { return Window != IntPtr.Zero && !GameWindows.Exists(Window); } }
        internal bool WindowBlack { get; private set; }
        internal bool CanSave { get { return Running || (WindowLost && process != null && !stopping && session != null && Failure == null); } }
        internal string CaptureNote { get { return softwareFrames ? L.T("Видеокарта не приняла кадры напрямую: их передаёт процессор.\nНагрузка выше обычной.") : Window != IntPtr.Zero || graphicsCapture == Shrinks ? null : Shrinks ? L.T("Видеокарта не смогла уменьшить картинку: работает процессор.\nНагрузка выше обычной.") : L.T("Используется резервный захват Windows Graphics Capture.\nКадры кодируются на видеокарте."); } }
        internal bool WindowChanged()
        {
            var size = GameWindows.ClientSize(Window); var next = size.IsEmpty ? canvas : GameWindows.Fit(size, Config.Resolution);
            bool settled = next != canvas && next == pendingCanvas; pendingCanvas = next == canvas ? System.Drawing.Size.Empty : next; return settled;
        }
        internal int OutputRotation { get { return UseGraphics ? 0 : Config.Rotation; } }
        public bool NeedsRecovery { get { lock (gate) { return !stopping && session != null && Failure == null && !WindowLost && (captureFault != null || (process != null && process.HasExited)); } } }
        public bool BufferResetOnRecovery { get; private set; }
        volatile bool stopping;
        public string Failure;
        public int ProcessId { get { return process == null ? 0 : process.Id; } }
        public bool Running { get { return process != null && !process.HasExited && !stopping; } }
        public double CpuSeconds { get { try { return process.TotalProcessorTime.TotalSeconds; } catch { return 0; } } }
        public long Memory { get { try { process.Refresh(); return process.WorkingSet64; } catch { return 0; } } }
        public long DiskBytes { get { lock (gate) { return session == null || !Directory.Exists(session) ? 0 : Directory.GetFiles(session, "*" + SegmentExtension).Sum(p => { try { return new FileInfo(p).Length; } catch (FileNotFoundException) { return 0; } }) + wholeStored; } } }
        string SegmentExtension { get { return Config.ActualCodec == "av1" ? ".mkv" : ".ts"; } }
        public int SegmentCount { get { lock (gate) { return session == null || !Directory.Exists(session) ? 0 : Directory.GetFiles(session, "s*" + SegmentExtension).Length; } } }
        public long[] AudioBytes { get { return audio.Select(a => a.CapturedBytes).ToArray(); } }
        public bool AudioDegraded { get { return audio.Any(a => !a.Available); } }
        public string AudioSummary
        {
            get
            {
                bool system = audio.Any(a => a.SystemAudio && a.Available), mic = audio.Any(a => !a.SystemAudio && a.Available);
                return system && mic ? L.T("Компьютер и микрофон") : system ? L.T("Только звук компьютера") : mic ? L.T("Только микрофон") : L.T("Без звука");
            }
        }
        public double BufferedSeconds { get { lock (gate) { var a = ReadSegments(); return a.Count == 0 ? 0 : Math.Min(Config.Seconds, a.Last().End - a.First().Start); } } }
        public Recorder(Settings settings) { Config = settings; }
        internal Recorder(Settings settings, Func<List<string>, string, Action<string>, Process> launcher, Func<string, long> space = null, Func<CancellationToken, Task<byte[]>> imageProbe = null) { Config = settings; captureLauncher = launcher; availableSpace = space; alternateImageProbe = imageProbe; }

        string CaptureSource(bool graphics)
        {
            return graphics
                ? "gfxcapture=" + (Window != IntPtr.Zero ? "hwnd=" + Window.ToInt64() : "hmonitor=" + captureMonitor.ToInt64()).ToString(CultureInfo.InvariantCulture) + ":max_framerate=" + Config.Fps + ":capture_cursor=" + (Config.CaptureCursor ? "1" : "0") + ":display_border=0"
                : "ddagrab=output_idx=" + Config.Display + ":framerate=" + Config.Fps + ":draw_mouse=" + (Config.CaptureCursor ? "1" : "0") + (Hdr ? ":output_fmt=10bit" : "");
        }
        string VideoGraph()
        {
            string source = CaptureSource(UseGraphics); if (!UseGraphics) return source + (Shrinks ? Config.ScaleFilter : "") + VideoEncoder.Input(Encoder, softwareFrames, Shrinks);
            return (Window == IntPtr.Zero && !Shrinks || canvas.IsEmpty ? source : source + ":width=" + canvas.Width + ":height=" + canvas.Height + ":resize_mode=scale_aspect:scale_mode=bicubic") + VideoEncoder.Input(Encoder, softwareFrames, false);
        }
        internal static bool ImageHasContent(byte[] pixels)
        {
            if (pixels == null || pixels.Length != 64 * 36) throw new IOException("Incomplete capture health image.");
            // Ignore compression noise and a small cursor on an otherwise black surface.
            return pixels.Count(p => p > 32) > pixels.Length / 100;
        }
        internal Task<byte[]> ReadAlternateImageAsync(CancellationToken token)
        {
            return alternateImageProbe != null ? alternateImageProbe(token) : ClipProcess.Read("ffmpeg.exe", new[] {
                "-v", "error", "-nostdin", "-filter_threads", "1", "-filter_complex_threads", "1", "-init_hw_device", "d3d11va=capture:" + Config.DisplayAdapter, "-filter_hw_device", "capture",
                "-filter_complex", CaptureSource(!UseGraphics) + ",hwdownload,format=bgra,scale=64:36,format=gray[v]", "-map", "[v]", "-an", "-frames:v", "1", "-threads", "1", "-f", "rawvideo", "pipe:1" }, 64 * 36, token);
        }
        internal async Task CheckImageHealthAsync(CancellationToken token)
        {
            if (captureLauncher != null && alternateImageProbe == null) return;
            if (!await saver.WaitAsync(0, token)) return;
            try
            {
                if (!Running || recovering || NeedsRecovery || Failure != null) return;
                long now = Stopwatch.GetTimestamp();
                if (lastImageCheck != 0 && (now - lastImageCheck) / (double)Stopwatch.Frequency < 30) return;
                lastImageCheck = now;
                string segment;
                lock (gate) { var completed = ReadCurrentSegments(); if (completed.Count == 0) return; segment = completed.Last().Name; }
                var pixels = await ClipProcess.Read("ffmpeg.exe", new[] { "-v", "error", "-nostdin", "-threads", "1", "-i", Path.Combine(session, segment), "-map", "0:v:0", "-an", "-sn", "-dn", "-frames:v", "1", "-vf", "scale=64:36,format=gray", "-threads", "1", "-f", "rawvideo", "pipe:1" }, 64 * 36, token);
                if (ImageHasContent(pixels)) { lastBlackSegment = null; WindowBlack = false; return; }
                // Require two different completed segments; a dark scene transition is not a failed source.
                if (lastBlackSegment == null || lastBlackSegment == segment) { lastBlackSegment = segment; return; }
                if (alternateImageProbe == null && captureMonitor == IntPtr.Zero) return;
                if (Window != IntPtr.Zero) { if (GameWindows.Foreground(Window)) WindowBlack = ImageHasContent(await ReadAlternateImageAsync(token)); return; }
                var alternative = await ReadAlternateImageAsync(token);
                if (ImageHasContent(alternative))
                {
                    lock (gate) { captureFault = "Capture returned black frames while the alternate source has an image."; resetBlackBuffer = true; }
                }
            }
            catch (IOException error) { Log("Capture image check: " + error.Message); }
            finally { saver.Release(); }
        }

        public static string Quote(string value)
        {
            // CommandLineToArgvW quoting, including trailing backslashes and embedded quotes.
            var result = new StringBuilder("\""); int slashes = 0;
            foreach (char ch in value)
            {
                if (ch == '\\') { slashes++; continue; }
                if (ch == '"') result.Append('\\', slashes * 2 + 1).Append('"');
                else result.Append('\\', slashes).Append(ch);
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }
        public static Process Launch(string file, IEnumerable<string> args, string cwd, Action<string> log)
        {
            var p = new Process { StartInfo = new ProcessStartInfo(file, string.Join(" ", args.Select(Quote))) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = cwd } };
            p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null && log != null) log(e.Data); };
            p.OutputDataReceived += delegate { };
            Native.ThrowIfSessionEnding(); p.Start();
            try { Native.ProtectChild(p); }
            catch { try { p.Kill(); } catch { } p.Dispose(); throw; }
            p.BeginErrorReadLine(); p.BeginOutputReadLine();
            return p;
        }
        void Log(string line) { lock (logGate) { errors.Enqueue(line); while (errors.Count > 25) errors.Dequeue(); } }
        public string ErrorLog { get { lock (logGate) return string.Join(Environment.NewLine, errors.ToArray()); } }
        public async Task StartAsync()
        {
            if (!File.Exists(ffmpeg)) throw new FileNotFoundException(L.T("Не найден bin\\ffmpeg.exe. Распакуй всю папку приложения."));
            Directory.CreateDirectory(Config.Folder);
            if (!Settings.ValidAbsolutePath(Config.BufferHome)) throw new ArgumentException(L.T("Укажите абсолютный путь папки буфера."));
            Directory.CreateDirectory(Config.BufferHome);
            session = Path.Combine(Config.BufferHome, "buffer-" + Guid.NewGuid().ToString("N"));
            savedLastSegment = null;
            Directory.CreateDirectory(session);
            recovering = true;
            Exception startupError = null;
            try { await StartPipelineAsync(CancellationToken.None); recovering = false; }
            catch (Exception error) { startupError = error; }
            if (startupError == null) return;
            if (!(startupError is OperationCanceledException) && !CaptureRecovery.ShouldRetry(startupError)) await StopAsync();
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(startupError).Throw();
        }
        async Task StartPipelineAsync(CancellationToken token)
        {
            Exception startupError = null; bool launched = false;
            try
            {
                token.ThrowIfCancellationRequested(); Native.ThrowIfSessionEnding();
                Failure = null; captureFault = null; endRequested = false; lock (logGate) errors.Clear(); CheckSpace();
                if (captureLauncher == null)
                {
                    var monitor = MonitorCatalog.Enumerate().FirstOrDefault(m => m.CanEncode(Config.Encoder) && (!string.IsNullOrEmpty(Config.MonitorId) ? string.Equals(m.Id, Config.MonitorId, StringComparison.OrdinalIgnoreCase) : m.Adapter == Config.DisplayAdapter && m.Output == Config.Display));
                    if (monitor == null) throw new CaptureUnavailableException(L.T("Выбранный монитор временно недоступен."));
                    Config.DisplayAdapter = monitor.Adapter; Config.Display = monitor.Output; Config.Rotation = monitor.Rotation; captureMonitor = monitor.Handle; HdrScreen = monitor.Hdr; Encoder = Config.Encoder == "x264" ? VideoEncoder.Processor : VideoEncoder.ForVendor(monitor.Vendor); Source = new System.Drawing.Size(monitor.Width, monitor.Height);
                    if (graphicsCapture && captureMonitor == IntPtr.Zero) throw new CaptureUnavailableException(L.T("Windows не вернула дескриптор выбранного монитора."));
                }
                if (Window != IntPtr.Zero && (Source = GameWindows.ClientSize(Window)).IsEmpty) throw new CaptureUnavailableException(L.T("Окно игры закрыто или свёрнуто."));
                if (!sourceChosen) { sourceChosen = true; if (Shrinks && Window == IntPtr.Zero) graphicsCapture = true; }
                canvas = Source.IsEmpty ? Source : GameWindows.Fit(Source, Config.Resolution); pendingCanvas = System.Drawing.Size.Empty; WindowBlack = false;
                Config.ValidatePreferences();
                if (Config.Audio == "both" || Config.Audio == "system") { var apart = AppSound.With(Config.AppAudio, "track", "off"); audio.Add(apart.Length == 0 ? new AudioPipe(true, Config.SystemDevice, Config.SystemVolume) : AppSound.Pipe(apart, true, Config.SystemDevice, Config.SystemVolume)); }
                if (Config.Audio == "both" || Config.Audio == "microphone") audio.Add(new AudioPipe(false, Config.MicrophoneDevice, Config.MicrophoneVolume));
                if (Config.Audio != "none") foreach (var device in ExtraDevice.Parse(Config.ExtraAudio)) if (!(device.System ? Config.SystemDevice : Config.MicrophoneDevice).Equals(device.Id)) audio.Add(new AudioPipe(device.System, device.Id, device.System ? Config.SystemVolume : Config.MicrophoneVolume) { Title = AudioChoice.NameOf(device.Id) });
                var own = Config.Audio == "none" ? new AppSound[0] : AppSound.With(Config.AppAudio, "track"); foreach (var app in own) { var pipe = AppSound.Pipe(new[] { app }, false, "", Config.SystemVolume); pipe.Title = app.Title; audio.Add(pipe); }
                foreach (var a in audio) a.Start();
                var args = new List<string> { "-hide_banner", "-loglevel", "warning", "-y", "-filter_threads", "1", "-filter_complex_threads", "1", "-init_hw_device", "d3d11va=capture:" + Config.DisplayAdapter, "-filter_hw_device", "capture" };
                foreach (var a in audio) args.AddRange(new[] { "-thread_queue_size", "32", "-probesize", "32", "-analyzeduration", "0", "-f", "f32le", "-ar", "48000", "-ac", "2", "-i", a.InputPath });
                string graph = VideoGraph() + "[v]";
                bool tracks = audio.Count > 1 && (Config.SeparateTracks || own.Length > 0); string[] maps; graph += AudioMix.Graph(audio.Select(a => !a.SystemAudio).ToArray(), Config.NoiseReduction, tracks, out maps); NameTracks(tracks);
                args.AddRange(new[] { "-filter_complex", graph, "-map", "[v]" }); args.AddRange(VideoEncoder.Arguments(Encoder, Config.ActualCodec, Config.RateControl, Hdr)); args.AddRange(VideoEncoder.Rate(Encoder, Config.RateControl, Config.Mbps));
                args.AddRange(new[] { "-g", (Config.Fps * 2).ToString(), "-force_key_frames", "expr:gte(t,n_forced*2)", "-bf", "0", "-enc_time_base:v", "1:" + Config.Fps.ToString(CultureInfo.InvariantCulture), "-fps_mode", "vfr" });
                foreach (string map in maps) args.AddRange(new[] { "-map", map });
                if (audio.Count > 0) args.AddRange(new[] { "-c:a", "aac", "-b:a", "160k", "-threads:a", "1" });
                args.AddRange(new[] { "-f", "segment", "-segment_format", Config.ActualCodec == "av1" ? "matroska" : "mpegts", "-segment_time", "2", "-segment_start_number", nextSegmentNumber.ToString(CultureInfo.InvariantCulture), "-segment_list", "segments.csv", "-segment_list_type", "csv", "-segment_list_size", ((Config.Seconds / 2) + 4).ToString(), "-segment_list_flags", "+live", "-reset_timestamps", "1", "s%09d" + SegmentExtension });
                token.ThrowIfCancellationRequested(); Native.ThrowIfSessionEnding();
                process = captureLauncher == null ? Launch(ffmpeg, args, session, Log) : captureLauncher(args, session, Log);
                launched = true;
                try { process.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                if (cleaner == null) cleaner = new System.Threading.Timer(delegate { Maintain(); }, null, 1000, 1000);
                for (int i = 0; i < 160; i++)
                {
                    await Task.Delay(100, token);
                    Native.ThrowIfSessionEnding();
                    if (Failure != null) throw new Exception(Failure);
                    if (process.HasExited) throw new Exception(L.T("Захват не запущен. Проверьте экран и драйвер видеокарты."));
                    lock (gate) { var completed = ReadCurrentSegments(); if (completed.Count > 0) { lastCompletedSegment = completed.Last().Name; lastProgressTick = Stopwatch.GetTimestamp(); encoderFailures = 0; NextWholeGroup(); return; } }
                }
                if (UseGraphics && (Window != IntPtr.Zero || Shrinks)) { lastProgressTick = Stopwatch.GetTimestamp(); NextWholeGroup(); return; }
                throw new TimeoutException(L.T("За 16 секунд не появился видеобуфер."));
            }
            catch (Exception e) { startupError = e; }
            await StopPipelineAsync();
            if (launched && Encoder == VideoEncoder.Intel && !(startupError is OperationCanceledException) && ++encoderFailures >= 2) softwareFrames = true;
            if (!(startupError is OperationCanceledException))
            {
                string diagnostic = startupError.Message + "\n" + ErrorLog;
                if ((Encoder != VideoEncoder.Intel || softwareFrames) && CaptureRecovery.UnsupportedEncoder(diagnostic)) throw new IOException(L.T("Видеокарта или драйвер не поддерживает выбранный кодек ") + Config.ActualCodec.ToUpperInvariant() + " (" + VideoEncoder.Title(Encoder) + ")" + L.T(". Выберите другой кодек в настройках видео.\n") + diagnostic, startupError);
                if (startupError is TimeoutException) throw new TimeoutException(diagnostic, startupError);
                if (launched || startupError is CaptureUnavailableException) throw new CaptureUnavailableException(diagnostic, startupError);
                throw new IOException(diagnostic, startupError);
            }
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(startupError).Throw();
        }
        List<Segment> ReadSegments()
        {
            var result = retainedSegments.Where(s => (savedLastSegment == null || string.CompareOrdinal(s.Name, savedLastSegment) > 0) && session != null && File.Exists(Path.Combine(session, s.Name))).ToList();
            result.AddRange(ReadCurrentSegments()); return result;
        }
        List<Segment> ReadCurrentSegments()
        {
            var result = new List<Segment>();
            if (session == null) return result;
            try
            {
                using (var stream = new FileStream(Path.Combine(session, "segments.csv"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var p = line.Split(','); double start, end;
                        if (p.Length != 3 || !double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out start) || !double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out end)) continue;
                        var name = p[0].Trim('"');
                        if (end > start && (savedLastSegment == null || string.CompareOrdinal(name, savedLastSegment) > 0) && Path.GetFileName(name) == name && name.StartsWith("s") && name.EndsWith(SegmentExtension) && File.Exists(Path.Combine(session, name))) result.Add(new Segment { Name = name, Start = start + timestampOffset, End = end + timestampOffset });
                    }
                }
            }
            catch (IOException) { }
            return result;
        }
        void CheckSpace()
        {
            long required = (long)((Config.Mbps * 1000000.0 / 8 + 24000) * (Config.Seconds + 12) * 1.2) + 128 * 1024 * 1024;
            required = Math.Max(required, MinimumFreeBytes);
            if (ReadFreeSpace() < required) throw new IOException(L.T("Недостаточно места для буфера: нужно примерно ") + (required / 1048576) + L.T(" МБ."));
        }
        long ReadFreeSpace() { return availableSpace == null ? new DriveInfo(Path.GetPathRoot(session)).AvailableFreeSpace : availableSpace(session); }
        internal long MinimumFreeBytes { get { return (long)(Config.StopWhenLowSpace ? Math.Max(128, Math.Min(10240, Config.FreeSpaceMb)) : 128) * 1048576; } }
        void Maintain()
        {
            if (stopping || recovering) return;
            try
            {
                lock (gate)
                {
                    if (stopping || recovering || process == null) return;
                    if (WindowLost)
                    {
                        if (!process.HasExited && !endRequested) { endRequested = true; try { process.StandardInput.WriteLine("q"); } catch (IOException) { } catch (InvalidOperationException) { } }
                        return;
                    }
                    if (process.HasExited) { captureFault = L.T("Процесс захвата завершился."); return; }
                    foreach (var a in audio) if (a.Failure != null) { Failure = L.T("Ошибка аудиоустройства: ") + a.Failure; return; }
                    var completed = ReadCurrentSegments(); Track(completed);
                    if (completed.Count > 0 && completed.Last().Name != lastCompletedSegment)
                    { lastCompletedSegment = completed.Last().Name; lastProgressTick = Stopwatch.GetTimestamp(); }
                    // WGC may legitimately wait on a static desktop; DDA is configured to produce regular frames.
                    if (!UseGraphics && lastProgressTick != 0 && (Stopwatch.GetTimestamp() - lastProgressTick) / (double)Stopwatch.Frequency >= 15)
                        captureFault = L.T("Захват не выдаёт новые видеосегменты более 15 секунд.");
                    var all = Directory.GetFiles(session, "s*" + SegmentExtension).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                    int keep = Config.Seconds / 2 + 5;
                    retainedSegments.RemoveAll(s => (savedLastSegment != null && string.CompareOrdinal(s.Name, savedLastSegment) <= 0) || !File.Exists(Path.Combine(session, s.Name)));
                    for (int i = 0; i < all.Length; i++)
                    {
                        bool consumed = savedLastSegment != null && string.CompareOrdinal(Path.GetFileName(all[i]), savedLastSegment) <= 0;
                        if (consumed) TryDeleteConsumed(all[i]);
                        else if (i < all.Length - keep) Drop(all[i]);
                    }
                    string wholeRoot; long reserve = WholeReserve(out wholeRoot); if (reserve > 0 && !wholeRoot.StartsWith(@"\\") && !string.Equals(wholeRoot, Path.GetPathRoot(session), StringComparison.OrdinalIgnoreCase)) { if (new DriveInfo(wholeRoot).AvailableFreeSpace < reserve + MinimumFreeBytes) { Failure = L.T("Заканчивается место для полной записи; запись остановлена."); return; } reserve = 0; }
                    if (reserve > 0 && ReadFreeSpace() < reserve + MinimumFreeBytes) { Failure = L.T("Заканчивается место для полной записи; запись остановлена."); return; }
                    if (ReadFreeSpace() < MinimumFreeBytes) Failure = L.T("На диске осталось менее ") + (MinimumFreeBytes / 1048576) + L.T(" МБ; запись остановлена.");
                }
            }
            catch (Exception e) { if (!stopping && !recovering) Failure = L.T("Ошибка буфера: ") + e.Message; }
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string newFile, string existingFile, IntPtr security);
        void TryDeleteConsumed(string path)
        {
            // A successfully exported clip must stay successful even if another process locks an old segment.
            // Maintain retries these files; the open segment and newer footage are never deleted.
            try { Drop(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        internal static string[] ChapterLines(ClipMark[] marks, double length)
        {
            var lines = new List<string> { ";FFMETADATA1" }; Func<double, string> ms = value => ((long)Math.Round(value * 1000)).ToString(CultureInfo.InvariantCulture);
            int manual = 0;
            for (int i = -1; i < marks.Length; i++)
                lines.AddRange(new[] { "[CHAPTER]", "TIMEBASE=1/1000", "START=" + (i < 0 ? "0" : ms(marks[i].Time)), "END=" + ms(i + 1 < marks.Length ? marks[i + 1].Time : length), "title=" + (i < 0 ? L.T("Начало") : ClipMark.Title(marks[i].Kind) ?? L.T("Метка ") + (++manual).ToString(CultureInfo.InvariantCulture)) });
            return lines.ToArray();
        }
        internal int MarkCount { get { lock (gate) { if (marks.Count == 0) return 0; var segments = ReadSegments(); double begin = segments.Count == 0 ? savedEnd : segments[0].Start; return marks.Count(m => m.Time >= begin); } } }
        internal bool AddMark(char kind = ClipMark.Manual)
        {
            lock (gate)
            {
                if (!Running || recovering || NeedsRecovery || Failure != null) return false;
                var segments = ReadSegments(); double end = segments.Count == 0 ? Math.Max(savedEnd, timestampOffset) : segments.Last().End, begin = segments.Count == 0 ? end : segments[0].Start;
                marks.RemoveAll(m => m.Time < begin); if (marks.Count >= 100) marks.RemoveAt(0);
                string completed = segments.Count == 0 ? savedLastSegment : segments.Last().Name;
                string open = Directory.GetFiles(session, "s*" + SegmentExtension).Select(Path.GetFileName).Where(name => completed == null || string.CompareOrdinal(name, completed) > 0).OrderBy(name => name, StringComparer.Ordinal).LastOrDefault();
                double elapsed = open == null ? 0 : (DateTime.UtcNow - File.GetCreationTimeUtc(Path.Combine(session, open))).TotalSeconds;
                double time = end + Math.Max(0, Math.Min(4, elapsed)); if (marks.Count > 0) time = Math.Max(time, marks[marks.Count - 1].Time + .05); marks.Add(new ClipMark { Time = time, Kind = kind }); if (Config.Whole && wholeMarks.Count < 1000) wholeMarks.Add(new ClipMark { Time = time, Kind = kind }); return true;
            }
        }
        public async Task<string> SaveAsync()
        {
            if (!await saver.WaitAsync(0)) throw new InvalidOperationException(L.T("Предыдущий повтор ещё сохраняется."));
            string snapshot = null, output = null, partial = null, game = Game;
            string exportedLast = null; double exportedEnd = 0; int kills; bool chapters;
            try
            {
                if (!CanSave) throw new InvalidOperationException(L.T("Сначала включи буфер."));
                double previous;
                lock (gate) { var a = ReadSegments(); previous = a.Count == 0 ? -1 : a.Last().End; }
                // Include the moment the hotkey was pressed by waiting for the current GOP to close.
                for (int i = 0; i < 40 && Running; i++)
                {
                    await Task.Delay(100);
                    lock (gate) { var a = ReadSegments(); if (a.Count > 0 && a.Last().End > previous) break; }
                }
                lock (gate)
                {
                    var a = ReadSegments();
                    if (a.Count == 0) throw new InvalidOperationException(L.T("Буфер пока пуст."));
                    Track(a); double end = a.Last().End;
                    var selected = a.Where(s => s.End > end - Config.Seconds + 0.05).ToArray();
                    exportedLast = selected.Last().Name; exportedEnd = end;
                    snapshot = Path.Combine(session, "save-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(snapshot);
                    var list = new List<string> { "ffconcat version 1.0" };
                    foreach (var segment in selected)
                    {
                        string target = Path.Combine(snapshot, segment.Name), source = Path.Combine(session, segment.Name);
                        if (!CreateHardLink(target, source, IntPtr.Zero)) File.Copy(source, target);
                        list.Add("file '" + segment.Name + "'");
                        list.Add("duration " + (segment.End - segment.Start).ToString("0.000000", CultureInfo.InvariantCulture));
                    }
                    File.WriteAllLines(Path.Combine(snapshot, "list.ffconcat"), list, new UTF8Encoding(false));
                    double begin = selected[0].Start; var times = marks.Where(m => m.Time > begin + .05 && m.Time < end).Select(m => new ClipMark { Time = m.Time - begin, Kind = m.Kind }).OrderBy(m => m.Time).ToArray(); chapters = times.Length > 0; kills = ClipMark.Kills(times, 0, end - begin);
                    if (chapters) File.WriteAllLines(Path.Combine(snapshot, "chapters.txt"), ChapterLines(times, end - begin), new UTF8Encoding(false));
                }
                output = Config.ClipPath(DateTime.Now, game);
                partial = output + ".partial." + Config.Container;
                await RemuxAsync(snapshot, chapters, partial, true, 60000);
                File.Move(partial, output);
                lock (gate)
                {
                    savedLastSegment = exportedLast; savedEnd = exportedEnd; SavedKills = kills; marks.RemoveAll(m => m.Time < exportedEnd);
                    // Commit the boundary only after the MP4 has its final name. Keep anything captured during export.
                    try
                    {
                        if (session != null) foreach (var path in Directory.GetFiles(session, "s*" + SegmentExtension))
                            if (string.CompareOrdinal(Path.GetFileName(path), savedLastSegment) <= 0) TryDeleteConsumed(path);
                    }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                return output;
            }
            finally
            {
                if (partial != null && File.Exists(partial)) try { File.Delete(partial); } catch { }
                if (snapshot != null && Directory.Exists(snapshot)) try { Directory.Delete(snapshot, true); } catch { }
                saver.Release();
            }
        }
        internal async Task RecoverAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Native.ThrowIfSessionEnding();
            if (stopping || session == null) throw new InvalidOperationException(L.T("Буфер остановлен."));
            await saver.WaitAsync(token);
            try
            {
                bool switchSource = process == null || process.HasExited || captureFault != null;
                lock (gate) { if (!recovering) BufferResetOnRecovery = false; recovering = true; }
                await StopPipelineAsync(); token.ThrowIfCancellationRequested(); Native.ThrowIfSessionEnding();
                lock (gate)
                {
                    var completed = ReadSegments(); Track(completed);
                    retainedSegments.Clear(); retainedSegments.AddRange(completed);
                    timestampOffset = completed.Count == 0 ? 0 : completed.Last().End;
                    foreach (var path in Directory.GetFiles(session, "s*" + SegmentExtension))
                    {
                        string name = Path.GetFileNameWithoutExtension(path); int number;
                        if (int.TryParse(name.Substring(1), out number)) nextSegmentNumber = Math.Max(nextSegmentNumber, number + 1);
                        if (!completed.Any(s => s.Name == Path.GetFileName(path))) TryDeleteConsumed(path);
                    }
                    string csv = Path.Combine(session, "segments.csv"); if (File.Exists(csv)) File.Delete(csv);
                }
                if (retainedSegments.Count > 0 && retainedVideoFormat == null)
                {
                    retainedRotation = OutputRotation;
                    try { retainedVideoFormat = await ProbeVideoFormatAsync(Path.Combine(session, retainedSegments[0].Name), token); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { DiscardRetainedSegments(); }
                }
                if (switchSource && Window == IntPtr.Zero)
                {
                    long now = Stopwatch.GetTimestamp();
                    if (graphicsCapture && Shrinks && !resetBlackBuffer && (lastGraphicsRetry == 0 || (now - lastGraphicsRetry) / (double)Stopwatch.Frequency > 60)) lastGraphicsRetry = now;
                    else graphicsCapture = !graphicsCapture;
                }
                await StartPipelineAsync(token);
                if (resetBlackBuffer) { DiscardRetainedSegments(); resetBlackBuffer = false; }
                else if (retainedSegments.Count > 0)
                {
                    string currentFormat = null;
                    try { string first; lock (gate) first = ReadCurrentSegments()[0].Name; currentFormat = await ProbeVideoFormatAsync(Path.Combine(session, first), token); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception) { }
                    if (currentFormat != retainedVideoFormat || retainedRotation != OutputRotation) DiscardRetainedSegments();
                }
                retainedVideoFormat = null; Failure = null; lastBlackSegment = null; lastImageCheck = 0; recovering = false;
            }
            finally { saver.Release(); }
        }
        void DiscardRetainedSegments()
        {
            lock (gate)
            {
                foreach (var segment in retainedSegments) TryDeleteConsumed(Path.Combine(session, segment.Name));
                retainedSegments.Clear(); marks.RemoveAll(m => m.Time < timestampOffset); retainedVideoFormat = null; BufferResetOnRecovery = true;
            }
        }
        async Task<string> ProbeVideoFormatAsync(string path, CancellationToken token)
        {
            using (var probe = new Process { StartInfo = new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "ffprobe.exe"), "-v error -select_streams v:0 -show_entries stream=codec_name,width,height,pix_fmt -of csv=p=0 " + Quote(path)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } })
            {
                token.ThrowIfCancellationRequested(); Native.ThrowIfSessionEnding(); probe.Start();
                try
                {
                    Native.ProtectChild(probe); var output = probe.StandardOutput.ReadToEndAsync(); var error = probe.StandardError.ReadToEndAsync();
                    var deadline = Stopwatch.StartNew();
                    while (!probe.HasExited && deadline.ElapsedMilliseconds < 5000)
                    { await Task.Delay(100, token); Native.ThrowIfSessionEnding(); }
                    token.ThrowIfCancellationRequested(); Native.ThrowIfSessionEnding();
                    if (!probe.HasExited) throw new TimeoutException(L.T("Не удалось проверить формат видеобуфера."));
                    probe.WaitForExit(); string result = (await output).Trim(); string diagnostic = await error;
                    if (probe.ExitCode != 0 || result.Length == 0) throw new IOException(L.T("Не удалось прочитать видеобуфер. ") + diagnostic);
                    return result;
                }
                finally { try { if (!probe.HasExited) { probe.Kill(); probe.WaitForExit(1000); } } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
            }
        }
        async Task StopPipelineAsync()
        {
            if (process != null && !process.HasExited)
            {
                try { await process.StandardInput.WriteLineAsync("q"); } catch { }
                bool exited = await Task.Run(() => process.WaitForExit(2500));
                if (!exited) { try { process.Kill(); } catch { } await Task.Run(() => process.WaitForExit(2500)); }
            }
            foreach (var a in audio) a.Dispose(); audio.Clear();
            if (process != null) { if (process.HasExited) await Task.Run(() => process.WaitForExit()); process.Dispose(); process = null; }
        }
        public async Task StopAsync()
        {
            stopping = true;
            if (cleaner != null) { cleaner.Dispose(); cleaner = null; }
            await StopPipelineAsync();
            // Await snapshots before deleting this session. Other instances' sessions are never touched.
            await saver.WaitAsync();
            try
            {
                if (Config.Whole && session != null && !Native.SessionEnding)
                    try { await SaveWholeAsync(); }
                    catch (Exception error) { string kept = session; session = null; throw new IOException(L.T("Не удалось собрать полную запись. Её части остались в папке: ") + kept + "\n" + error.Message, error); }
                try { lock (gate) { if (session != null && Directory.Exists(session)) Directory.Delete(session, true); session = null; } } catch (IOException) { }
                lock (gate) { retainedSegments.Clear(); marks.Clear(); whole.Clear(); wholeMarks.Clear(); wholeBytes = wholeStored = 0; }
            }
            finally { saver.Release(); }
        }
        public void Dispose() { if (process != null) process.Dispose(); }
    }

    static class Native
    {
        static volatile bool sessionEnding;
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        internal static bool SessionEnding { get { return sessionEnding || GetSystemMetrics(0x2000) != 0; } }
        internal static void SetSessionEnding(bool ending) { sessionEnding = ending; }
        internal static void ThrowIfSessionEnding()
        { if (SessionEnding) throw new OperationCanceledException(L.T("Windows завершает сеанс.")); }
        internal static void StopChildrenForShutdown()
        { lock (jobGate) { if (job != IntPtr.Zero) { CloseHandle(job); job = IntPtr.Zero; } } }
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateJobObject(IntPtr security, string name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JobLimits info, uint size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [StructLayout(LayoutKind.Sequential)] struct BasicLimits
        {
            public long ProcessTime, JobTime; public uint Flags;
            public UIntPtr MinWorkingSet, MaxWorkingSet; public uint ActiveProcesses;
            public UIntPtr Affinity; public uint Priority, Scheduling;
        }
        [StructLayout(LayoutKind.Sequential)] struct IoCounters
        { public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes; }
        [StructLayout(LayoutKind.Sequential)] struct JobLimits
        { public BasicLimits Basic; public IoCounters Io; public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory; }
        static readonly object jobGate = new object();
        static IntPtr job;
        public static void ProtectChild(Process child)
        {
            // Windows closes this handle even if ReplayLite crashes. No orphan recorder can fill the disk.
            lock (jobGate)
            {
                if (job == IntPtr.Zero)
                {
                    var created = CreateJobObject(IntPtr.Zero, null);
                    if (created == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                    var limits = new JobLimits(); limits.Basic.Flags = 0x2000;
                    if (!SetInformationJobObject(created, 9, ref limits, (uint)Marshal.SizeOf(typeof(JobLimits))))
                    { int error = Marshal.GetLastWin32Error(); CloseHandle(created); throw new System.ComponentModel.Win32Exception(error); }
                    job = created;
                }
                if (!AssignProcessToJobObject(job, child.Handle)) throw new System.ComponentModel.Win32Exception();
            }
        }
    }
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            L.InitializeFromSettings(AppDomain.CurrentDomain.BaseDirectory); Native.SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 2 && args[0] == "--preferences-hardware-test") return PreferencesTests.Hardware(args[1]).GetAwaiter().GetResult();
            if (args.Length > 0 && args[0] == "--self-test") return SelfTest.Run(args).GetAwaiter().GetResult();
            if (args.Length == 2 && args[0] == "--buffer-test") return SelfTest.BufferResetTest(args[1]).GetAwaiter().GetResult();
            if (args.Length == 2 && args[0] == "--audio-test") return AudioRecoveryTests.Run(args[1]).GetAwaiter().GetResult();
            if (args.Length == 2 && args[0] == "--capture-recovery-test") return CaptureRecoveryTests.Run(args[1]).GetAwaiter().GetResult();
            if (args.Length == 2 && args[0] == "--capture-window-test") return CaptureRecoveryTests.WindowTest(args[1]).GetAwaiter().GetResult();
            if (args.Length == 2 && args[0] == "--capture-image-test") return CaptureRecoveryTests.ImageTest(args[1]).GetAwaiter().GetResult();
            if (args.Length == 2 && args[0] == "--capture-image-live-test") return SelfTest.ImageLiveTest(args[1]);
            if (args.Length == 2 && args[0] == "--job-test") { SelfTest.JobExitTest(args[1]); return 0; }
            if (args.Length == 2 && args[0] == "--capture-screens")
                using (var form = new MainForm(false, true))
                {
                    int exitCode = 1; Directory.CreateDirectory(args[1]); Cursor.Position = Point.Empty;
                    form.Shown += async delegate { try { await form.CaptureScreensAsync(args[1]); exitCode = 0; } catch (Exception error) { File.WriteAllText(Path.Combine(args[1], "error.txt"), error.ToString()); } finally { Application.ExitThread(); } };
                    Application.Run(form); return exitCode;
                }
            if (args.Length == 2 && args[0] == "--library-test")
            {
                Directory.CreateDirectory(args[1]); string report = Path.Combine(args[1], "library-test.txt");
                Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs error) { File.AppendAllText(report, error.Exception.ToString()); Application.ExitThread(); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs error) { File.AppendAllText(report, Convert.ToString(error.ExceptionObject)); };
                using (var form = new MainForm(false, true))
                {
                    int exitCode = 1; form.Shown += async delegate { try { await form.VerifyLibraryAsync(args[1]); exitCode = 0; } catch (Exception error) { if (!File.Exists(report)) File.WriteAllText(report, error.ToString()); } finally { Application.ExitThread(); } };
                    Application.Run(form); return exitCode;
                }
            }
            if (args.Length == 2 && (args[0] == "--startup-test" || args[0] == "--capture-recovery-live-test"))
            {
                Directory.CreateDirectory(args[1]);
                using (var form = new MainForm(true, true))
                {
                    int exitCode = 1; var handle = form.Handle;
                    form.BeginInvoke(new Action(async delegate
                    {
                        try { await form.VerifyBackgroundStartupAsync(args[1], args[0] == "--capture-recovery-live-test"); exitCode = 0; }
                        catch (Exception error) { File.WriteAllText(Path.Combine(args[1], "startup-test.txt"), error.ToString()); }
                        finally { Application.ExitThread(); }
                    }));
                    Application.Run(); return exitCode;
                }
            }
            if (args.Length == 2 && (args[0] == "--ui-test" || args[0] == "--ui-live-test" || args[0] == "--advanced-live-test"))
            {
                using (var form = new MainForm(false, true))
                {
                    int exitCode = 1;
                    bool live = args[0] != "--ui-test";
                    if (live) Directory.CreateDirectory(args[1]);
                    form.Shown += async delegate { try { if (live) await form.VerifyLiveUiAsync(args[1], args[0] == "--advanced-live-test"); else await form.VerifyUiAsync(args[1]); exitCode = 0; } catch (Exception error) { File.WriteAllText(live ? Path.Combine(args[1], "ui-live-test.txt") : args[1], error.ToString()); } finally { Application.ExitThread(); } };
                    Application.Run(form); return exitCode;
                }
            }
            if (args.Length >= 2 && (args[0] == "--screenshot" || args[0] == "--settings-screenshot" || args[0] == "--advanced-screenshot"))
            {
                using (var form = new MainForm(false, true))
                {
                    if (args[0] == "--advanced-screenshot") { int category; if (args.Length < 3 || !int.TryParse(args[2], out category)) category = 0; form.PreviewAdvancedForDocs(category); }
                    else if (args[0] == "--settings-screenshot") form.PreviewSettingsForDocs(); else form.PreviewForDocs(); form.Show(); form.Hide(); form.Show(); form.Activate(); Application.DoEvents(); form.VerifyControls(); Thread.Sleep(200);
                    if (args[0] == "--advanced-screenshot") { form.PositionAdvancedPreview(); Application.DoEvents(); }
                    using (var image = new Bitmap(form.Width, form.Height))
                    { form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(args[1]); }
                }
                return 0;
            }
            using (var singleton = new Mutex(true, "Local\\ReplayLite.Main", out SingletonCreated))
            {
                bool automaticCapture = Array.IndexOf(args, "--startup") >= 0;
                bool launchInTray = automaticCapture || Settings.Load().StartMinimized;
                if (!SingletonCreated) { if (!launchInTray) MessageBox.Show(L.T("ReplayLite уже запущен. Открой его из трея.")); return 0; }
                using (var form = new MainForm(launchInTray))
                {
                    if (!launchInTray) Application.Run(form);
                    else
                    {
                        form.FormClosed += delegate { Application.ExitThread(); };
                        var handle = form.Handle;
                        form.BeginInvoke(new Action(async delegate { await form.StartInBackgroundAsync(automaticCapture); }));
                        Application.Run();
                    }
                }
                return 0;
            }
        }
        static bool SingletonCreated;
    }
}
