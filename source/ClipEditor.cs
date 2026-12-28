using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    static class ClipTools
    {
        static string Number(double value) { return value.ToString("0.000000", CultureInfo.InvariantCulture); }
        internal static async Task<double> KeyframeBefore(ClipEntry clip, double time, CancellationToken token)
        {
            if (time <= 0) return 0;
            string text = Encoding.ASCII.GetString(await ClipProcess.Read("ffprobe.exe", new[] { "-v", "error", "-select_streams", "v:0", "-show_entries", "packet=pts_time", "-read_intervals", Number(time) + "%+#1", "-of", "csv=p=0", clip.Path }, 4096, token));
            double found; if (!double.TryParse(text.Split('\n')[0].Trim().TrimEnd(','), NumberStyles.Float, CultureInfo.InvariantCulture, out found)) throw new IOException(L.T("Не удалось найти ключевой кадр."));
            return found > time + .05 || found < .05 ? 0 : found;
        }
        internal static async Task<float[]> Waveform(ClipEntry clip, double duration, int buckets, CancellationToken token)
        {
            const int rate = 8000; var peaks = new float[buckets]; if (duration <= 0) return peaks;
            await ClipProcess.Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                using (var process = ClipProcess.Start("ffmpeg.exe", new[] { "-v", "quiet", "-nostdin", "-threads", "1", "-i", clip.Path, "-map", "0:a:0", "-vn", "-ac", "1", "-ar", rate.ToString(CultureInfo.InvariantCulture), "-f", "s16le", "pipe:1" }))
                {
                    timeout.CancelAfter(30000);
                    try
                    {
                        using (timeout.Token.Register(() => ClipProcess.Kill(process)))
                        {
                            var block = new byte[16384]; int held = 0, read; long sample = 0; double scale = buckets / (duration * rate);
                            while ((read = await process.StandardOutput.BaseStream.ReadAsync(block, held, block.Length - held, timeout.Token).ConfigureAwait(false)) > 0)
                            {
                                int count = held + read;
                                for (int i = 0; i + 1 < count; i += 2) { int bucket = Math.Min(buckets - 1, (int)(sample++ * scale)); float level = Math.Abs((int)BitConverter.ToInt16(block, i)) / 32768f; if (level > peaks[bucket]) peaks[bucket] = level; }
                                held = count & 1; if (held == 1) block[0] = block[count - 1];
                            }
                            token.ThrowIfCancellationRequested(); if (timeout.IsCancellationRequested) throw new IOException(L.T("Видео не ответило вовремя."));
                            await Task.Run(() => process.WaitForExit()).ConfigureAwait(false); if (process.ExitCode != 0) throw new IOException(L.T("Не удалось прочитать видео."));
                            return peaks;
                        }
                    }
                    catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); throw new IOException(L.T("Видео не ответило вовремя.")); }
                    finally { ClipProcess.Kill(process); Interlocked.Decrement(ref ClipProcess.Active); }
                }
            }
            finally { ClipProcess.Gate.Release(); }
        }
        internal static string CutPath(string source, string suffix)
        {
            string stem = Path.Combine(Path.GetDirectoryName(source), Path.GetFileNameWithoutExtension(source) + suffix), extension = Path.GetExtension(source), path = stem + extension;
            for (int i = 2; File.Exists(path); i++) path = stem + "-" + i.ToString(CultureInfo.InvariantCulture) + extension;
            return path;
        }
        internal static Task<string> Cut(ClipEntry clip, double start, double end, CancellationToken token)
        {
            if (end - start < .5) throw new ArgumentException(L.T("Выберите фрагмент длиннее половины секунды."));
            var args = new List<string>(); if (start > 0) args.AddRange(new[] { "-ss", Number(start + .002) });
            args.AddRange(new[] { "-i", clip.Path, "-t", Number(end - start) }); return Export(clip, "-cut", args, token);
        }
        internal static List<double[]> HighlightRanges(IEnumerable<ClipMark> marks, double duration)
        {
            var ranges = new List<double[]>();
            foreach (var mark in marks.Where(item => item.Kind == ClipMark.Kill).OrderBy(item => item.Time)) Append(ranges, Math.Max(0, mark.Time - 8), Math.Min(duration, mark.Time + 3), 2);
            return ranges;
        }
        static void Append(List<double[]> ranges, double start, double end, double gap)
        { var last = ranges.LastOrDefault(); if (last != null && start <= last[1] + gap) last[1] = Math.Max(last[1], end); else ranges.Add(new[] { start, end }); }
        internal static async Task<string> Highlights(ClipEntry clip, ClipPreview preview, CancellationToken token)
        {
            var ranges = new List<double[]>(); foreach (var range in HighlightRanges(preview.Marks, preview.Duration)) Append(ranges, await KeyframeBefore(clip, range[0], token), range[1], .1);
            if (ranges.Count == 0) throw new ArgumentException(L.T("В этом повторе нет отмеченных убийств."));
            string work = clip.Path + ".partial." + Guid.NewGuid().ToString("N"), list = work + ".ffconcat", chapters = work + ".txt"; var lines = new List<string> { "ffconcat version 1.0" }; var marks = new List<ClipMark>(); double offset = 0;
            foreach (var range in ranges)
            {
                lines.Add("file '" + clip.Path.Replace("'", "'\\''") + "'"); if (range[0] > 0) lines.Add("inpoint " + Number(range[0] + .002)); lines.Add("outpoint " + Number(range[1]));
                foreach (var mark in preview.Marks) if (mark.Time >= range[0] && mark.Time <= range[1]) marks.Add(new ClipMark { Time = mark.Time - range[0] + offset, Kind = mark.Kind }); offset += range[1] - range[0];
            }
            try
            {
                File.WriteAllLines(list, lines, new UTF8Encoding(false)); File.WriteAllLines(chapters, Recorder.ChapterLines(marks.ToArray(), offset), new UTF8Encoding(false));
                return await Export(clip, "-highlights", new[] { "-f", "concat", "-safe", "0", "-i", list, "-i", chapters, "-map_chapters", "1" }, token);
            }
            finally { foreach (string path in new[] { list, chapters }) try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        internal static async Task<string> Frame(ClipEntry clip, double position, CancellationToken token)
        {
            if (!ClipLibrary.SameFile(clip)) throw new IOException(L.T("Клип изменён или удалён. Обновите список."));
            string stem = Path.Combine(Path.GetDirectoryName(clip.Path), Path.GetFileNameWithoutExtension(clip.Path) + "-" + TimeSpan.FromSeconds(position).ToString(@"hh\-mm\-ss\-fff", CultureInfo.InvariantCulture)), output = stem + ".png", partial = stem + "." + Guid.NewGuid().ToString("N") + ".partial.png";
            for (int i = 2; File.Exists(output); i++) output = stem + "-" + i.ToString(CultureInfo.InvariantCulture) + ".png";
            try { await ClipProcess.Read("ffmpeg.exe", new[] { "-v", "error", "-nostdin", "-n", "-ss", Number(position), "-i", clip.Path, "-map", "0:v:0", "-frames:v", "1", "-update", "1", partial }, 65536, token, 20000); if (!File.Exists(partial)) throw new IOException(L.T("Не удалось сохранить кадр.")); File.Move(partial, output); return output; }
            finally { try { if (File.Exists(partial)) File.Delete(partial); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static async Task<string> Export(ClipEntry clip, string suffix, IEnumerable<string> input, CancellationToken token)
        {
            if (!ClipLibrary.SameFile(clip)) throw new IOException(L.T("Клип изменён или удалён. Обновите список."));
            string root = Path.GetPathRoot(clip.Path);
            if (!root.StartsWith(@"\\", StringComparison.Ordinal) && new DriveInfo(root).AvailableFreeSpace < clip.Length + 64L * 1048576) throw new IOException(L.T("Недостаточно места для сохранения фрагмента."));
            string output = CutPath(clip.Path, suffix), partial = output + ".partial." + Guid.NewGuid().ToString("N") + Path.GetExtension(clip.Path);
            try
            {
                var args = new List<string> { "-v", "error", "-nostdin", "-n" };
                args.AddRange(input); args.AddRange(new[] { "-map", "0:v:0", "-map", "0:a?", "-c", "copy", "-avoid_negative_ts", "make_zero" });
                if (Path.GetExtension(clip.Path).Equals(".mp4", StringComparison.OrdinalIgnoreCase)) args.AddRange(new[] { "-movflags", "+faststart" });
                args.Add(partial); await ClipProcess.Read("ffmpeg.exe", args, 65536, token, 120000);
                if (!File.Exists(partial) || new FileInfo(partial).Length == 0) throw new IOException(L.T("Не удалось сохранить фрагмент."));
                token.ThrowIfCancellationRequested(); File.Move(partial, output); return output;
            }
            finally { try { if (File.Exists(partial)) File.Delete(partial); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }
    sealed class ClipTimeline : Control
    {
        double duration = 1, position, start, end = 1; bool editing; int drag; float[] peaks; List<ClipMark> marks = new List<ClipMark>();
        internal event Action<double> SeekCommitted; internal event Action<bool> RangeCommitted;
        internal bool Dragging { get { return drag != 0; } }
        internal double Duration { get { return duration; } set { duration = Math.Max(.001, value); start = 0; end = duration; Invalidate(); } }
        internal double Position { get { return position; } set { double next = Clamp(value); if (X(next) == X(position)) { position = next; return; } position = next; Invalidate(); } }
        internal double Start { get { return start; } }
        internal double End { get { return end; } }
        internal bool Editing { get { return editing; } set { editing = value; Invalidate(); } }
        internal float[] Peaks { get { return peaks; } set { peaks = value; Invalidate(); } }
        internal List<ClipMark> Marks { get { return marks; } set { marks = value ?? new List<ClipMark>(); Invalidate(); } }
        public ClipTimeline() { Theme.Canvas(this); BackColor = Theme.Background; AccessibleRole = AccessibleRole.Slider; TabStop = true; Cursor = Cursors.Hand; SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        double Clamp(double value) { return Math.Max(0, Math.Min(duration, value)); }
        int Pad { get { return Math.Max(8, Height / 6); } }
        int X(double time) { return Pad + (int)Math.Round((Width - 2 * Pad) * time / duration); }
        double Time(int x) { return Clamp((x - Pad) * duration / Math.Max(1, Width - 2 * Pad)); }
        internal void SetRange(double from, double to) { start = Clamp(from); end = Math.Max(start, Clamp(to)); Invalidate(); }
        internal double? NextMark(double from, bool forward)
        { var found = forward ? marks.Where(m => m.Time > from + .3) : marks.Where(m => m.Time < from - .8).Reverse(); foreach (var mark in found) return mark.Time; return null; }
        void Drag(int x)
        {
            double time = Time(x), gap = Math.Min(.5, duration);
            if (drag == 1) position = time; else if (drag == 2) start = Math.Max(0, Math.Min(time, end - gap)); else if (drag == 3) end = Math.Min(duration, Math.Max(time, start + gap));
            Invalidate();
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e); if (e.Button != MouseButtons.Left || !Enabled) return; Focus(); Capture = true; int reach = Pad;
            drag = editing && Math.Abs(e.X - X(start)) <= reach && (Math.Abs(e.X - X(end)) > reach || e.X <= X(start)) ? 2 : editing && Math.Abs(e.X - X(end)) <= reach ? 3 : 1; Drag(e.X);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (drag != 0) Drag(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Release(); }
        protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture) Release(); }
        void Release()
        {
            int kind = drag; if (kind == 0) return; drag = 0; Capture = false; Invalidate();
            if (kind == 1) { if (SeekCommitted != null) SeekCommitted(position); } else if (RangeCommitted != null) RangeCommitted(kind == 2);
        }
        protected override bool IsInputKey(Keys key) { return key == Keys.Left || key == Keys.Right || key == Keys.Home || key == Keys.End || base.IsInputKey(key); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e); if (e.KeyCode == Keys.Left) Position = position - 1; else if (e.KeyCode == Keys.Right) Position = position + 1; else if (e.KeyCode == Keys.Home) Position = 0; else if (e.KeyCode == Keys.End) Position = duration; else return;
            e.Handled = true; if (SeekCommitted != null) SeekCommitted(position);
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        int Badge { get { return Math.Max(12, Height * 18 / 48); } }
        internal List<double[]> Groups(char kind)
        {
            var groups = new List<double[]>(); foreach (var mark in marks) if (mark.Kind == kind)
            { var last = groups.LastOrDefault(); if (last != null && X(mark.Time) - X(last[0]) < Badge + 4) last[1]++; else groups.Add(new[] { mark.Time, 1 }); }
            return groups;
        }
        void DrawMark(Graphics graphics, char kind, double[] group)
        {
            int size = Badge, glyph = size * 2 / 3, center = X(group[0]); string count = group[1] > 1 ? ((int)group[1]).ToString(CultureInfo.InvariantCulture) : ""; string icon = kind == ClipMark.Kill ? "mark-kill" : kind == ClipMark.Death ? "mark-death" : kind == ClipMark.Assist ? "mark-assist" : "mark-manual";
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            using (var font = new Font("Segoe UI", size * .62f, FontStyle.Bold, GraphicsUnit.Pixel)) using (var fill = new SolidBrush(kind == ClipMark.Kill ? Theme.Accent : kind == ClipMark.Death ? Theme.Red : kind == ClipMark.Assist ? Theme.Gold : Theme.Blue)) using (var ring = new Pen(BackColor, 2))
            {
                int text = count.Length == 0 ? 0 : TextRenderer.MeasureText(graphics, count, font, Size, flags).Width + size / 5, width = size + text, x = Math.Max(1, Math.Min(Width - width - 1, center - size / 2));
                if (editing) graphics.FillRectangle(fill, center - .5f, size, 1, Height - size - 2);
                using (var path = Theme.Round(new RectangleF(x, 1, width, size), size / 2f)) { graphics.DrawPath(ring, path); graphics.FillPath(fill, path); }
                LucideAssets.Draw(graphics, icon, new Rectangle(x + (size - glyph) / 2, 1 + (size - glyph) / 2, glyph, glyph), Theme.AccentText); if (text > 0) TextRenderer.DrawText(graphics, count, font, new Rectangle(x + size - size / 8, 1, text + size / 8, size), Theme.AccentText, flags);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; int left = Pad, width = Width - 2 * Pad, middle = Height / 2, head = X(position);
            var track = new RectangleF(left, editing ? 2 : middle - 4, width, editing ? Height - 4 : 8);
            using (var path = Theme.Round(track, editing ? 8 : 4)) using (var fill = new SolidBrush(Theme.Input)) e.Graphics.FillPath(fill, path);
            if (!editing && head > left) using (var path = Theme.Round(new RectangleF(left, middle - 4, Math.Max(8, head - left), 8), 4)) using (var fill = new SolidBrush(Theme.Accent)) e.Graphics.FillPath(fill, path);
            if (editing)
            {
                int from = X(start), to = X(end);
                if (peaks != null) using (var inside = new Pen(Theme.Accent, 2)) using (var outside = new Pen(Theme.Border, 2))
                    for (int x = left + 3; x < left + width - 2; x += 4) { int bucket = Math.Min(peaks.Length - 1, (x - left) * peaks.Length / Math.Max(1, width)); float half = Math.Max(1, peaks[bucket] * (Height - 16) / 2); e.Graphics.DrawLine(x >= from && x <= to ? inside : outside, x, middle - half, x, middle + half); }
                using (var veil = new SolidBrush(Color.FromArgb(38, Theme.Accent))) e.Graphics.FillRectangle(veil, from, 2, Math.Max(1, to - from), Height - 4);
                using (var handle = new SolidBrush(Theme.Accent)) foreach (int x in new[] { from, to }) using (var path = Theme.Round(new RectangleF(x - 4, 1, 8, Height - 2), 3)) e.Graphics.FillPath(handle, path);
            }
            foreach (char kind in "amdk") foreach (var group in Groups(kind)) DrawMark(e.Graphics, kind, group);
            using (var line = new SolidBrush(Theme.Text)) if (editing) e.Graphics.FillRectangle(line, head - 1, 0, 2, Height); else e.Graphics.FillEllipse(line, head - 7, middle - 7, 14, 14);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle, Theme.Text, BackColor);
        }
    }
}
