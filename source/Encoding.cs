using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ReplayLite
{
    static class VideoEncoder
    {
        internal const string Nvidia = "nvenc", Amd = "amf", Intel = "qsv", Processor = "x264";
        internal static string ForVendor(uint vendor) { return vendor == 0x10de ? Nvidia : vendor == 0x1002 || vendor == 0x1022 ? Amd : vendor == 0x8086 ? Intel : null; }
        internal static string Title(string encoder) { return encoder == Nvidia ? "NVENC" : encoder == Amd ? "AMD AMF" : encoder == Intel ? "Intel Quick Sync" : "x264"; }
        internal static string Input(string encoder, bool software, bool downloaded)
        {
            if (downloaded) return "";
            return encoder == Processor || software ? ",hwdownload,format=bgra,format=nv12" : encoder == Intel ? ",hwmap=derive_device=qsv,vpp_qsv=format=nv12" : "";
        }
        internal static string[] Arguments(string encoder, string codec, string control, bool hdr)
        {
            var args = new List<string> { "-c:v", encoder == Processor ? "libx264" : codec + "_" + encoder }; bool constant = control == "cbr";
            if (encoder == Amd) args.AddRange(new[] { "-usage", "lowlatency", "-quality", "speed", "-rc", constant ? "cbr" : "vbr_peak", "-forced_idr", "1" });
            else if (encoder == Intel) args.AddRange(new[] { "-preset", "veryfast", "-async_depth", "4", "-forced_idr", "1" });
            else if (encoder == Processor) args.AddRange(new[] { "-preset", "superfast", "-forced-idr", "1" });
            else args.AddRange(new[] { "-preset", "p1", "-tune", "ll", "-rc", control, "-rc-lookahead", "0", "-surfaces", "4" });
            if ((encoder == Amd || encoder == Intel) && codec != "av1") args.AddRange(new[] { "-bsf:v", "dump_extra=freq=keyframe" });
            if (hdr) { if (codec == "hevc") args.AddRange(new[] { "-profile:v", "main10" }); args.AddRange(new[] { "-color_primaries", "bt2020", "-color_trc", "smpte2084", "-colorspace", "bt2020nc" }); }
            return args.ToArray();
        }
        internal static string[] Rate(string encoder, string control, int mbps)
        {
            string target = mbps.ToString(CultureInfo.InvariantCulture) + "M", peak = control == "vbr" && encoder != Nvidia ? (mbps * 3 / 2).ToString(CultureInfo.InvariantCulture) + "M" : target;
            return new[] { "-b:v", target, "-maxrate", peak, "-bufsize", (mbps * 2).ToString(CultureInfo.InvariantCulture) + "M" };
        }
    }
    static class AudioMix
    {
        internal const string Denoise = "highpass=f=80,afftdn=nr=20:nf=-40";
        internal static string Graph(bool[] microphones, bool denoise, bool tracks, out string[] maps)
        {
            int count = microphones.Length; maps = new string[0]; if (count == 0) return "";
            if (count == 1) { bool clean = denoise && microphones[0]; maps = new[] { clean ? "[a]" : "0:a" }; return clean ? ";[0:a]" + Denoise + "[a]" : ""; }
            var graph = new StringBuilder(); var inputs = new StringBuilder(); var found = new List<string> { "[a]" };
            for (int i = 0; i < count; i++)
            {
                string source = "[" + i + ":a]"; if (denoise && microphones[i]) { graph.Append(";").Append(source).Append(Denoise).Append("[c" + i + "]"); source = "[c" + i + "]"; }
                if (tracks) { graph.Append(";").Append(source).Append("asplit=2[s" + i + "][t" + i + "]"); source = "[s" + i + "]"; found.Add("[t" + i + "]"); }
                inputs.Append(source);
            }
            maps = found.ToArray(); return graph.Append(";").Append(inputs).Append("amix=inputs=" + count + ":duration=longest:dropout_transition=0:normalize=0,alimiter=limit=0.95:latency=1[a]").ToString();
        }
    }
    sealed class ExtraDevice
    {
        internal const int Limit = 4;
        public bool System; public string Id;
        internal static List<ExtraDevice> Parse(string text)
        {
            var result = new List<ExtraDevice>();
            foreach (string item in (text ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                bool system = item.StartsWith("out:", StringComparison.Ordinal); if (!system && !item.StartsWith("in:", StringComparison.Ordinal)) continue; string id = item.Substring(system ? 4 : 3);
                if (id.Length > 0 && id.Length <= 200 && result.Count < Limit && !result.Exists(device => device.Id == id)) result.Add(new ExtraDevice { System = system, Id = id });
            }
            return result;
        }
        internal static string Format(IEnumerable<ExtraDevice> devices) { return string.Join(";", devices.Select(device => (device.System ? "out:" : "in:") + device.Id)); }
    }
    public sealed partial class Settings
    {
        public string Encoder = "auto", ExtraAudio = "", AppAudio = ""; public bool Hdr, Whole, NoiseReduction, Remote = true, SidebarCollapsed; public int Transparency;
        internal string ActualCodec { get { return Encoder == "x264" ? "h264" : Codec; } }
        bool LoadExtra(string key, string value)
        {
            bool flag; int number;
            switch (key)
            {
                case "Encoder": if (value == "auto" || value == "x264") Encoder = value; return true;
                case "ExtraAudio": ExtraAudio = ExtraDevice.Format(ExtraDevice.Parse(value)); return true;
                case "AppAudio": AppAudio = AppSound.Format(app => AppSound.Mode(value, app)); return true;
                case "Hdr": if (bool.TryParse(value, out flag)) Hdr = flag; return true;
                case "Whole": if (bool.TryParse(value, out flag)) Whole = flag; return true;
                case "NoiseReduction": if (bool.TryParse(value, out flag)) NoiseReduction = flag; return true;
                case "Remote": if (bool.TryParse(value, out flag)) Remote = flag; return true;
                case "SidebarCollapsed": if (bool.TryParse(value, out flag)) SidebarCollapsed = flag; return true;
                case "Transparency": if (int.TryParse(value, out number)) Transparency = Math.Max(0, Math.Min(50, number)); return true;
            }
            return false;
        }
        string[] ExtraLines() { return new[] { "Encoder=" + Encoder, "ExtraAudio=" + ExtraAudio, "AppAudio=" + AppAudio, "Hdr=" + Hdr, "Whole=" + Whole, "NoiseReduction=" + NoiseReduction, "Remote=" + Remote, "SidebarCollapsed=" + SidebarCollapsed, "Transparency=" + Transparency }; }
    }
    public sealed partial class Recorder
    {
        sealed class WholePart { public Segment Segment; public int Group; public long Length; }
        readonly SortedDictionary<string, WholePart> whole = new SortedDictionary<string, WholePart>(StringComparer.Ordinal); readonly List<ClipMark> wholeMarks = new List<ClipMark>();
        int wholeGroup; long wholeBytes, wholeStored; string wholeKey; string[] trackNames = new string[0];
        internal string Encoder = VideoEncoder.Nvidia; internal bool HdrScreen; bool softwareFrames; int encoderFailures;
        internal bool Hdr { get { return Config.Hdr && HdrScreen && !UseGraphics && !Shrinks && Config.ActualCodec != "h264" && (Encoder == VideoEncoder.Nvidia || Encoder == VideoEncoder.Amd); } }
        volatile string game = "", wholeGame = ""; public string Game { get { return game; } set { game = value ?? ""; if (game.Length > 0) wholeGame = game; } } internal string WholeGame { get { return wholeGame; } } internal int WholeKills { get; private set; }
        internal List<string> WholeFiles { get; private set; }
        internal bool HasWhole { get { return whole.Count > 0; } }
        void Track(IEnumerable<Segment> segments)
        {
            if (!Config.Whole) return;
            foreach (var segment in segments)
            {
                if (whole.ContainsKey(segment.Name)) continue; var file = new FileInfo(Path.Combine(session, segment.Name)); if (!file.Exists) continue;
                whole.Add(segment.Name, new WholePart { Segment = segment, Group = wholeGroup, Length = file.Length }); wholeBytes += file.Length;
            }
        }
        void Drop(string path)
        {
            string name = Path.GetFileName(path); WholePart part; if (!whole.TryGetValue(name, out part)) { File.Delete(path); return; }
            string folder = Path.Combine(session, "whole"); Directory.CreateDirectory(folder); File.Move(path, Path.Combine(folder, name)); wholeStored += part.Length;
        }
        void NextWholeGroup()
        {
            if (!Config.Whole) return; string key = OutputRotation + "|" + canvas + "|" + Source + "|" + Hdr;
            if (wholeKey != null && wholeKey != key) wholeGroup++; wholeKey = key;
        }
        long WholeReserve(out string folder) { folder = Path.GetPathRoot(Path.GetFullPath(Config.Folder)); return Config.Whole ? wholeBytes : 0; }
        async Task SaveWholeAsync()
        {
            WholeFiles = new List<string>(); List<IGrouping<int, WholePart>> groups;
            lock (gate) { Track(ReadCurrentSegments()); groups = whole.Values.GroupBy(part => part.Group).ToList(); }
            WholeKills = wholeMarks.Count(mark => mark.Kind == ClipMark.Kill);
            foreach (var group in groups)
            {
                var list = new List<string> { "ffconcat version 1.0" }; var marked = new List<ClipMark>(); double length = 0;
                foreach (var part in group)
                {
                    string stored = "whole/" + part.Segment.Name; if (!File.Exists(Path.Combine(session, stored))) stored = part.Segment.Name; if (!File.Exists(Path.Combine(session, stored))) continue;
                    double duration = part.Segment.End - part.Segment.Start; list.Add("file '" + stored + "'"); list.Add("duration " + duration.ToString("0.000000", CultureInfo.InvariantCulture));
                    foreach (var mark in wholeMarks) if (mark.Time >= part.Segment.Start && mark.Time < part.Segment.End) marked.Add(new ClipMark { Time = Math.Max(.05, mark.Time - part.Segment.Start + length), Kind = mark.Kind });
                    length += duration;
                }
                if (list.Count == 1) continue;
                File.WriteAllLines(Path.Combine(session, "list.ffconcat"), list, new UTF8Encoding(false));
                if (marked.Count > 0) File.WriteAllLines(Path.Combine(session, "chapters.txt"), ChapterLines(marked.OrderBy(mark => mark.Time).ToArray(), length), new UTF8Encoding(false));
                string output = Config.ClipPath(DateTime.Now, wholeGame, "-full"), partial = output + ".partial." + Config.Container;
                try { await RemuxAsync(session, marked.Count > 0, partial, false, 3600000); File.Move(partial, output); WholeFiles.Add(output); }
                finally { if (File.Exists(partial)) try { File.Delete(partial); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            }
        }
        async Task RemuxAsync(string folder, bool chapters, string partial, bool fastStart, int timeout)
        {
            var log = new StringBuilder(); var args = new List<string> { "-hide_banner", "-loglevel", "warning", "-y", "-f", "concat", "-safe", "1", "-display_rotation:v:0", OutputRotation.ToString(CultureInfo.InvariantCulture), "-i", "list.ffconcat" };
            if (chapters) args.AddRange(new[] { "-i", "chapters.txt" }); args.AddRange(new[] { "-map", "0", "-c", "copy", "-bsf:a", "aac_adtstoasc" }); if (chapters) args.AddRange(new[] { "-map_chapters", "1" });
            args.AddRange(TrackTitles()); if (fastStart && Config.Container == "mp4") args.AddRange(new[] { "-movflags", "+faststart" }); args.Add(partial);
            using (var remux = Launch(ffmpeg, args, folder, line => { lock (log) { if (log.Length < 12000) log.AppendLine(line); } }))
            {
                try { remux.PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal; } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                await Task.Run(delegate { if (!remux.WaitForExit(timeout)) { remux.Kill(); remux.WaitForExit(); throw new TimeoutException(L.T("Сохранение заняло слишком много времени.")); } remux.WaitForExit(); });
                if (remux.ExitCode != 0) throw new IOException(L.T("Не удалось сохранить повтор.\n") + log);
            }
        }
        string[] TrackTitles() { return trackNames.SelectMany((name, i) => new[] { "-metadata:s:a:" + i, "title=" + name, "-metadata:s:a:" + i, "handler_name=" + name }).ToArray(); }
        void NameTracks(bool tracks)
        {
            trackNames = new string[0]; if (!tracks) return; var names = new List<string> { "Mix" };
            foreach (var pipe in audio) { string name = pipe.Title ?? (pipe.SystemAudio ? "System" : "Microphone"); string unique = name; for (int i = 2; names.Contains(unique); i++) unique = name + " " + i; names.Add(unique); }
            trackNames = names.ToArray();
        }
    }
}
