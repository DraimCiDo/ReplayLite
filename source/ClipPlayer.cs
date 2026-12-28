using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NAudio.Wave;

namespace ReplayLite
{
    sealed class ClipPlayer : UserControl
    {
        readonly PictureBox surface = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        readonly ActionButton play = new ActionButton { IconName = "pause" }, previousMark = new ActionButton { IconName = "chevron-left" }, nextMark = new ActionButton { IconName = "chevron-right" }, edit = new ActionButton { IconName = "scissors", Menu = true };
        readonly ActionButton setStart = new ActionButton(), setEnd = new ActionButton(), saveCut = new ActionButton(), collect = new ActionButton { IconName = "mark-kill", Menu = true };
        readonly ClipTimeline timeline = new ClipTimeline(); readonly ValueSlider volume = new ValueSlider { Value = 70 };
        readonly ThemeLabel time = new ThemeLabel(), range = new ThemeLabel(), status = new ThemeLabel();
        CancellationTokenSource waveCancel; readonly CancellationTokenSource cutCancel = new CancellationTokenSource(); bool cutting; int snapRequest; Task snapping = Task.FromResult(0);
        internal event Action<string, int> Saved; internal event Action<int> Step; readonly ActionButton previousClip = new ActionButton { IconName = "mark-previous" }, nextClip = new ActionButton { IconName = "mark-next" }, saveFrame = new ActionButton { IconName = "mark-frame" };
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
        readonly object frameGate = new object(); readonly Stopwatch clock = new Stopwatch();
        readonly ClipEntry clip; readonly ClipPreview preview;
        CancellationTokenSource cancel; Task work = Task.FromResult(0); Bitmap frame;
        byte[] latest = new byte[640 * 360 * 3], reading = new byte[640 * 360 * 3];
        bool posted, hasFrame, disposed, seeking, starting; int generation; double offset, pendingSeek;
        WaveOutEvent output;
        internal long Frames { get; private set; }
        internal bool IsPlaying { get; private set; }
        internal double Position { get { return Math.Min(preview.Duration > 0 ? preview.Duration : double.MaxValue, offset + (clock.IsRunning ? clock.Elapsed.TotalSeconds : 0)); } }
        internal Task Completion { get { return work; } }
        internal string Filename { get { return clip.Name; } }
        internal bool HasRenderedFrame { get { return frame != null; } }
        internal string Diagnostic { get { return status.Text + " | frames=" + Frames + " playing=" + IsPlaying; } }
        internal Color CenterPixel { get { return frame == null ? Color.Empty : frame.GetPixel(320, 180); } }
        internal void SetVolume(int value) { volume.Value = value; }
        internal void ScaleContent(float factor) { if (Math.Abs(factor - 1) > .01) foreach (Control control in Controls) control.Scale(new SizeF(factor, factor)); }
        internal void RefreshLanguage() { play.AccessibleName = L.T(IsPlaying ? "Пауза" : "Воспроизвести"); ShowRange(); Invalidate(true); }
        internal bool Editing { get { return timeline.Editing; } }
        internal double SelectionStart { get { return timeline.Start; } }
        internal double SelectionEnd { get { return timeline.End; } }
        internal bool HasWaveform { get { return timeline.Peaks != null; } }
        internal List<ClipMark> Marks { get { return timeline.Marks; } }
        internal IEnumerable<ActionButton> IconButtons { get { return new[] { play, previousMark, nextMark, previousClip, nextClip, saveFrame }; } }
        void Place(ActionButton button, string text, int x, int y, int width, bool accent)
        { button.Text = L.T(text); button.AccessibleName = L.T(text); button.SetBounds(x, y, width, 34); button.Font = new Font("Segoe UI", 9, accent ? FontStyle.Bold : FontStyle.Regular); button.BackColor = Theme.Background; button.Fill = accent ? Theme.Accent : Theme.Input; button.ForeColor = accent ? Theme.AccentText : Theme.Text; Controls.Add(button); }
        public ClipPlayer(ClipEntry clip, ClipPreview preview)
        {
            this.clip = clip; this.preview = preview; BackColor = Theme.Background;
            surface.SetBounds(0, 0, 908, 328); surface.BackColor = Theme.Background; Controls.Add(surface);
            timeline.SetBounds(0, 334, 908, 48); timeline.AccessibleName = L.T("Позиция воспроизведения"); timeline.Duration = preview.Duration; timeline.Marks = preview.Marks; Controls.Add(timeline);
            Place(play, "Пауза", 0, 390, 40, false); Place(previousMark, "Предыдущая метка", 172, 390, 34, false); Place(nextMark, "Следующая метка", 210, 390, 34, false);
            Place(previousClip, "Предыдущий повтор", 414, 390, 34, false); Place(nextClip, "Следующий повтор", 452, 390, 34, false); Place(saveFrame, "Сохранить кадр", 498, 390, 34, false);
            previousClip.Click += delegate { if (Step != null && !cutting) Step(-1); }; nextClip.Click += delegate { if (Step != null && !cutting) Step(1); }; saveFrame.Click += async delegate { await SaveFrame(); };
            previousMark.Enabled = nextMark.Enabled = preview.Marks.Count > 0;
            time.SetBounds(48, 390, 118, 34); time.TextAlign = ContentAlignment.MiddleCenter; time.ForeColor = Theme.Muted; Controls.Add(time);
            volume.SetBounds(284, 393, 110, 28); volume.AccessibleName = L.T("Громкость плеера"); volume.BackColor = Theme.Background; Controls.Add(volume);
            Place(edit, "Обрезать", 778, 390, 130, false); edit.Enabled = preview.Duration >= 1; Place(collect, "Собрать хайлайты", 594, 390, 174, false); collect.Visible = ClipMark.Kills(preview.Marks, 0, preview.Duration) > 0;
            Place(setStart, "Начало здесь", 0, 432, 130, false); Place(setEnd, "Конец здесь", 138, 432, 130, false); Place(saveCut, "Сохранить фрагмент", 728, 432, 180, true);
            range.SetBounds(280, 432, 436, 34); range.TextAlign = ContentAlignment.MiddleLeft; range.ForeColor = Theme.Muted; range.Font = new Font("Segoe UI", 9); Controls.Add(range);
            status.SetBounds(0, 466, 908, 18); status.ForeColor = Theme.Muted; status.Font = new Font("Segoe UI", 9); status.AutoEllipsis = true; Controls.Add(status);
            setStart.Visible = setEnd.Visible = saveCut.Visible = range.Visible = false; ShowSummary();
            play.Click += async delegate { if (IsPlaying) Pause(); else await PlayAsync(); };
            timeline.SeekCommitted += async delegate(double target) { await QueueSeek(target); };
            timeline.RangeCommitted += delegate(bool start) { if (start) snapping = SnapStart(); else ShowRange(); };
            previousMark.Click += async delegate { var mark = timeline.NextMark(Position, false); await QueueSeek(mark ?? 0); };
            nextMark.Click += async delegate { var mark = timeline.NextMark(Position, true); if (mark.HasValue) await QueueSeek(mark.Value); };
            edit.Click += async delegate { await SetEditing(!timeline.Editing); };
            setStart.Click += delegate { if (timeline.End - Position < .5) timeline.SetRange(Position, preview.Duration); else timeline.SetRange(Position, timeline.End); snapping = SnapStart(); };
            setEnd.Click += delegate { timeline.SetRange(Position - timeline.Start < .5 ? 0 : timeline.Start, Position); ShowRange(); };
            saveCut.Click += async delegate { await SaveCut(); }; collect.Click += async delegate { await SaveHighlights(); };
            volume.ValueChanged += delegate { if (output != null) output.Volume = volume.Value / 100f; };
            timer.Tick += delegate { ShowPosition(); };
            VisibleChanged += async delegate { if (!Visible) { Pause(); CancelWaveform(); } else if (timeline.Editing) await LoadWaveform(); };
        }
        internal void FocusPlay() { play.Focus(); }
        internal async Task<string> SaveFrame()
        {
            if (cutting || disposed) return null; Pause(); double position = Position; saveFrame.Enabled = false;
            try { await work; string path = await ClipTools.Frame(clip, position, cutCancel.Token); if (!disposed) status.Text = L.T("Сохранено: ") + Path.GetFileName(path); return path; }
            catch (OperationCanceledException) { return null; }
            catch (Exception error) { if (!disposed) status.Text = error.Message; return null; }
            finally { if (!disposed) saveFrame.Enabled = true; }
        }
        protected override bool ProcessCmdKey(ref Message message, Keys key)
        {
            if (key == Keys.Space) play.PerformClick();
            else if (key == Keys.Left || key == Keys.Right) { var pending = QueueSeek(Math.Max(0, Position + (key == Keys.Left ? -5 : 5))); }
            else if (key == Keys.I || key == Keys.O) { if (!timeline.Editing && edit.Enabled) edit.PerformClick(); (key == Keys.I ? setStart : setEnd).PerformClick(); }
            else if (key == Keys.S) saveFrame.PerformClick();
            else if (key == Keys.PageUp) previousClip.PerformClick(); else if (key == Keys.PageDown) nextClip.PerformClick();
            else return base.ProcessCmdKey(ref message, key); return true;
        }
        void ShowPosition() { if (!timeline.Dragging) timeline.Position = Position; time.Text = Stamp(Position) + " / " + Stamp(preview.Duration); }
        void ShowSummary()
        {
            var parts = new List<string>(); foreach (var item in new[] { new { Kind = ClipMark.Kill, Text = "Убийства: " }, new { Kind = ClipMark.Death, Text = "Смерти: " }, new { Kind = ClipMark.Assist, Text = "Помощь: " } })
            { int count = preview.Marks.FindAll(mark => mark.Kind == item.Kind).Count; if (count > 0) parts.Add(L.T(item.Text) + count); }
            status.Text = string.Join(" · ", parts);
        }
        void ShowRange() { range.Text = Stamp(timeline.Start) + " – " + Stamp(timeline.End) + " · " + (timeline.End - timeline.Start).ToString("0.0") + L.T(" с"); }
        async Task QueueSeek(double target)
        {
            pendingSeek = target; if (seeking) return; seeking = true;
            try { do { target = pendingSeek; await SeekAsync(target); } while (target != pendingSeek && !disposed); } finally { seeking = false; }
        }
        internal async Task SetEditing(bool value)
        {
            if (cutting) return; timeline.Editing = value; setStart.Visible = setEnd.Visible = saveCut.Visible = range.Visible = value; edit.Text = L.T(value ? "Закрыть" : "Обрезать"); ShowSummary();
            if (!value) { CancelWaveform(); return; }
            Pause(); ShowRange(); await LoadWaveform();
        }
        void CancelWaveform() { if (waveCancel != null) { waveCancel.Cancel(); waveCancel = null; } }
        async Task LoadWaveform()
        {
            if (timeline.Peaks != null || waveCancel != null || !preview.HasAudio || disposed) return; var cancellation = new CancellationTokenSource(); waveCancel = cancellation;
            try { var peaks = await ClipTools.Waveform(clip, preview.Duration, 360, cancellation.Token); if (!disposed && waveCancel == cancellation) timeline.Peaks = peaks; }
            catch (OperationCanceledException) { } catch (IOException error) { if (!disposed) status.Text = error.Message; }
            finally { if (waveCancel == cancellation) waveCancel = null; cancellation.Dispose(); }
        }
        internal Task SelectRange(double start, double end) { timeline.SetRange(start, end); return snapping = SnapStart(); }
        async Task SnapStart()
        {
            int request = ++snapRequest; ShowRange(); Pause(); await work;
            try
            {
                double key = await ClipTools.KeyframeBefore(clip, timeline.Start, cutCancel.Token); if (disposed || request != snapRequest) return;
                timeline.SetRange(key, timeline.End); ShowRange(); status.Text = L.T("Начало выровнено по ключевому кадру: видео не перекодируется.");
            }
            catch (OperationCanceledException) { } catch (IOException error) { if (!disposed) status.Text = error.Message; }
        }
        internal Task<string> SaveCut()
        { return Export("Сохраняем фрагмент…", async () => { await snapping; return await ClipTools.Cut(clip, timeline.Start, timeline.End, cutCancel.Token); }, () => ClipMark.Kills(preview.Marks, timeline.Start, timeline.End)); }
        internal Task<string> SaveHighlights()
        { return Export("Собираем хайлайты…", () => ClipTools.Highlights(clip, preview, cutCancel.Token), () => ClipMark.Kills(preview.Marks, 0, preview.Duration)); }
        async Task<string> Export(string message, Func<Task<string>> action, Func<int> kills)
        {
            if (cutting || disposed) return null; cutting = true; collect.Enabled = saveCut.Enabled = setStart.Enabled = setEnd.Enabled = timeline.Enabled = edit.Enabled = play.Enabled = false; Pause(); status.Text = L.T(message);
            try
            {
                await work; string path = await action();
                if (Saved != null) Saved(path, kills()); if (!disposed) status.Text = L.T("Сохранено: ") + Path.GetFileName(path); return path;
            }
            catch (OperationCanceledException) { return null; }
            catch (Exception error) { if (!disposed) status.Text = error.Message; return null; }
            finally { cutting = false; if (!disposed) collect.Enabled = saveCut.Enabled = setStart.Enabled = setEnd.Enabled = timeline.Enabled = edit.Enabled = play.Enabled = true; }
        }
        internal static string Stamp(double seconds) { return TimeSpan.FromSeconds(double.IsNaN(seconds) || double.IsInfinity(seconds) ? 0 : Math.Max(0, seconds)).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss", CultureInfo.InvariantCulture); }
        internal void Pause()
        {
            offset = Position; clock.Reset(); IsPlaying = false; timer.Stop(); generation++;
            if (cancel != null) cancel.Cancel(); if (output != null) { try { output.Stop(); } catch (InvalidOperationException) { } }
            play.IconName = "square-play"; play.AccessibleName = L.T("Воспроизвести"); play.Invalidate();
        }
        internal async Task SeekAsync(double position)
        { bool resume = IsPlaying; Pause(); await work; offset = Math.Max(0, Math.Min(preview.Duration, position)); ShowPosition(); if (resume) await PlayAsync(); }
        internal async Task PlayAsync()
        {
            if (disposed || IsPlaying || starting || cutting) return; starting = true; int request = generation;
            try { await work; } finally { starting = false; }
            if (disposed || !Visible || request != generation) return;
            if (!ClipLibrary.SameFile(clip)) { status.Text = L.T("Клип изменён или удалён. Обновите список."); return; }
            if (preview.Duration > 0 && offset >= preview.Duration - .1) offset = 0;
            cancel = new CancellationTokenSource(); int id = ++generation; var token = cancel.Token; Frames = 0;
            IsPlaying = true; play.IconName = "pause"; play.AccessibleName = L.T("Пауза"); play.Invalidate(); status.Text = L.T("Открываем видео…"); timer.Start();
            work = Run(id, token); await Task.Yield();
        }
        async Task Run(int id, CancellationToken token)
        {
            try
            {
                await ClipProcess.Gate.WaitAsync(token);
                try
                {
                    bool fallback = false;
                    try { await Decode(id, token, true); }
                    catch (IOException) { if (Frames != 0 || token.IsCancellationRequested) throw; fallback = true; }
                    if (fallback) { status.Text = L.T("Аппаратный просмотр недоступен, используем CPU."); await Decode(id, token, false); }
                }
                finally { ClipProcess.Gate.Release(); }
                if (!token.IsCancellationRequested && id == generation) { offset = preview.Duration; clock.Reset(); IsPlaying = false; timer.Stop(); play.IconName = "square-play"; play.Invalidate(); status.Text = ""; ShowPosition(); }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { if (!disposed && id == generation) { Pause(); status.Text = L.T("Не удалось воспроизвести видео: ") + error.Message; } }
            finally { if (output != null) { output.Dispose(); output = null; } if (cancel != null && cancel.Token == token) { cancel.Cancel(); cancel.Dispose(); cancel = null; } }
        }
        async Task Decode(int id, CancellationToken token, bool hardware)
        {
            bool audio = preview.HasAudio; string pipeName = "ReplayLite-player-" + Guid.NewGuid().ToString("N");
            BufferedWaveProvider samples = null;
            if (audio) try { samples = new BufferedWaveProvider(new WaveFormat(48000, 16, 2)) { BufferDuration = TimeSpan.FromSeconds(1) }; output = new WaveOutEvent { DesiredLatency = 100, Volume = volume.Value / 100f }; output.Init(samples); }
            catch (Exception error) { if (output != null) { output.Dispose(); output = null; } audio = false; status.Text = L.T("Звук плеера недоступен: ") + error.Message; }
            using (var pipe = audio ? new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous) : null)
            {
                var args = new List<string> { "-v", "error", "-nostdin", "-y", "-threads", "2" };
                if (hardware) args.AddRange(new[] { "-hwaccel", "d3d11va" });
                args.AddRange(new[] { "-ss", offset.ToString("0.000", CultureInfo.InvariantCulture), "-re", "-i", clip.Path, "-map", "0:v:0", "-an", "-sn", "-dn", "-vf", "scale=640:360:force_original_aspect_ratio=decrease,pad=640:360:(ow-iw)/2:(oh-ih)/2", "-pix_fmt", "bgr24", "-threads", "1", "-f", "rawvideo", "pipe:1" });
                if (audio) args.AddRange(new[] { "-map", "0:a:0", "-vn", "-ac", "2", "-ar", "48000", "-c:a", "pcm_s16le", "-f", "s16le", @"\\.\pipe\" + pipeName });
                using (var process = ClipProcess.Start("ffmpeg.exe", args))
                using (token.Register(() => { ClipProcess.Kill(process); if (pipe != null) pipe.Dispose(); }))
                {
                    try
                    {
                        var errors = ReadErrors(process.StandardError);
                        var watchdog = Task.Delay(7000, token).ContinueWith(task => { if (!task.IsCanceled && id == generation && Frames == 0) ClipProcess.Kill(process); }, TaskScheduler.Default);
                        Task audioTask = audio ? ReadAudio(pipe, samples, token) : Task.FromResult(0);
                        var audioFailure = audioTask.ContinueWith(task => { if (task.IsFaulted) ClipProcess.Kill(process); }, TaskScheduler.Default);
                        var videoTask = ReadVideo(process.StandardOutput.BaseStream, id, token);
                        var ended = Task.Run(() => process.WaitForExit());
                        await Task.WhenAll(videoTask, ended); if (pipe != null && process.ExitCode != 0) pipe.Dispose();
                        try { await audioTask; } catch (ObjectDisposedException) { } catch (IOException) { if (token.IsCancellationRequested) token.ThrowIfCancellationRequested(); }
                        if (samples != null && process.ExitCode == 0) { var drain = Stopwatch.StartNew(); while (samples.BufferedBytes > 0 && drain.ElapsedMilliseconds < 1000) await Task.Delay(10, token); }
                        token.ThrowIfCancellationRequested(); string error = await errors;
                        if (process.ExitCode != 0) throw new IOException(string.IsNullOrWhiteSpace(error) ? L.T("Не удалось прочитать видео.") : error.Substring(0, Math.Min(300, error.Length)));
                    }
                    finally { ClipProcess.Kill(process); Interlocked.Decrement(ref ClipProcess.Active); if (output != null) { output.Dispose(); output = null; } }
                }
            }
        }
        async Task ReadAudio(NamedPipeServerStream pipe, BufferedWaveProvider samples, CancellationToken token)
        {
            await pipe.WaitForConnectionAsync(token).ConfigureAwait(false); var bytes = new byte[8192]; bool started = false; int count;
            while ((count = await pipe.ReadAsync(bytes, 0, bytes.Length, token).ConfigureAwait(false)) > 0)
            {
                while (samples.BufferedBytes > 48000) await Task.Delay(10, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested(); samples.AddSamples(bytes, 0, count); if (!started && samples.BufferedBytes >= 9600) { started = true; output.Play(); }
            }
        }
        static async Task<string> ReadErrors(StreamReader reader)
        { var text = new System.Text.StringBuilder(); var block = new char[1024]; int count; while ((count = await reader.ReadAsync(block, 0, block.Length).ConfigureAwait(false)) > 0) if (text.Length < 300) text.Append(block, 0, Math.Min(count, 300 - text.Length)); return text.ToString(); }
        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); float scale = Width / 908f; LucideAssets.Draw(e.Graphics, "headphones", new Rectangle((int)(262 * scale), (int)(399 * scale), Math.Max(12, (int)(16 * scale)), Math.Max(12, (int)(16 * scale))), Theme.Muted); }
        async Task ReadVideo(Stream input, int id, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                int total = 0; while (total < reading.Length) { int read = await input.ReadAsync(reading, total, reading.Length - total, token).ConfigureAwait(false); if (read == 0) return; total += read; }
                lock (frameGate)
                {
                    var swap = latest; latest = reading; reading = swap; hasFrame = true; Frames++;
                    if (!posted && !disposed) { posted = true; try { BeginInvoke(new Action(() => RenderFrame(id))); } catch (InvalidOperationException) { posted = false; } }
                }
            }
        }
        void RenderFrame(int id)
        {
            lock (frameGate)
            {
                posted = false; if (disposed || id != generation || !hasFrame) return; hasFrame = false;
                if (frame == null) { frame = new Bitmap(640, 360, PixelFormat.Format24bppRgb); surface.Image = frame; }
                var pixels = frame.LockBits(new Rectangle(0, 0, 640, 360), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                try { Marshal.Copy(latest, 0, pixels.Scan0, latest.Length); } finally { frame.UnlockBits(pixels); }
            }
            if (!clock.IsRunning && IsPlaying) clock.Restart(); if (status.Text == L.T("Открываем видео…")) status.Text = ""; surface.Invalidate();
        }
        protected override void Dispose(bool disposing)
        { if (disposing && !disposed) { Pause(); disposed = true; CancelWaveform(); cutCancel.Cancel(); timer.Dispose(); surface.Image = null; if (frame != null) frame.Dispose(); } base.Dispose(disposing); }
    }
}
