using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    static class ExtraTests
    {
        static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        static async Task<string> Tool(string name, params string[] args) { return Encoding.UTF8.GetString(await ClipProcess.Read(name, args, 262144, CancellationToken.None, 30000)); }
        internal static void Preferences(StringBuilder report, string file)
        {
            var saved = new Settings { Encoder = "x264", Codec = "av1", ExtraAudio = "in:{a}.{b};out:{c}.{d}", Hdr = true, Whole = true, NoiseReduction = true, Remote = false, SidebarCollapsed = true, Transparency = 25 }; saved.SaveToFile(file); var loaded = Settings.LoadFromFile(file);
            Check(loaded.Encoder == "x264" && loaded.ActualCodec == "h264" && loaded.Codec == "av1" && loaded.ExtraAudio == saved.ExtraAudio && loaded.Hdr && loaded.Whole && loaded.NoiseReduction && !loaded.Remote && loaded.SidebarCollapsed && loaded.Transparency == 25, "0.6 preferences failed round-trip.");
            File.WriteAllText(file, "Encoder=cpu\nExtraAudio=bad;in:;in:a;in:a;in:b;out:c;out:d;in:e\nTransparency=900\nHdr=1\n"); loaded = Settings.LoadFromFile(file);
            Check(loaded.Encoder == "auto" && loaded.ExtraAudio == "in:a;in:b;out:c;out:d" && loaded.Transparency == 50 && !loaded.Hdr && !loaded.Whole && loaded.Remote && !loaded.SidebarCollapsed, "Damaged 0.6 preferences were trusted.");
            report.AppendLine("EXTRA_PREFERENCES_ROUNDTRIP_DEFAULTS_AND_DAMAGE: PASS");
        }
        internal static async Task Encoders(StringBuilder report, string root)
        {
            Directory.CreateDirectory(root);
            Check(VideoEncoder.ForVendor(0x10de) == "nvenc" && VideoEncoder.ForVendor(0x1002) == "amf" && VideoEncoder.ForVendor(0x8086) == "qsv" && VideoEncoder.ForVendor(0x1414) == null, "GPU vendor maps to a wrong encoder.");
            var amd = new MonitorChoice { Vendor = 0x1002, CanCapture = true }; var other = new MonitorChoice { Vendor = 0x1414 }; Check(amd.CanEncode("auto") && !other.CanEncode("auto") && other.CanEncode("x264") && !new MonitorChoice().CanEncode("x264"), "Monitor support is wrong.");
            foreach (string encoder in new[] { "nvenc", "amf", "qsv" })
                foreach (string codec in new[] { "h264", "hevc", "av1" })
                {
                    string help = await Tool("ffmpeg.exe", "-hide_banner", "-h", "encoder=" + codec + "_" + encoder); var args = VideoEncoder.Arguments(encoder, codec, "cbr", false).Concat(VideoEncoder.Rate(encoder, "cbr", 8)).ToArray();
                    foreach (string option in args.Where((item, i) => i % 2 == 0 && i > 0 && item != "-bsf:v" && item != "-b:v" && item != "-maxrate" && item != "-bufsize")) Check(help.Contains(option + " "), codec + "_" + encoder + " has no option " + option);
                    for (int i = 0; i + 1 < args.Length; i++) if (new[] { "-usage", "-quality", "-rc", "-preset", "-tune" }.Contains(args[i])) Check(System.Text.RegularExpressions.Regex.IsMatch(help, @"(?m)^\s+" + args[i + 1] + @"\s"), codec + "_" + encoder + " has no value " + args[i + 1]);
                }
            string sample = Path.Combine(root, "x264.ts"); var software = new List<string> { "-v", "error", "-f", "lavfi", "-i", "testsrc2=size=320x180:rate=30:duration=3" }; software.AddRange(VideoEncoder.Arguments("x264", "h264", "cbr", false)); software.AddRange(VideoEncoder.Rate("x264", "cbr", 2)); software.AddRange(new[] { "-g", "60", "-bf", "0", "-pix_fmt", "yuv420p", sample });
            await ClipProcess.Read("ffmpeg.exe", software, 4096, CancellationToken.None, 30000); Check((await Tool("ffprobe.exe", "-v", "error", "-show_entries", "stream=codec_name", "-of", "csv=p=0", sample)).Contains("h264"), "Software encoder produced no H.264.");
            report.AppendLine("ENCODER_VENDOR_CHOICE_PINNED_FFMPEG_OPTIONS_AND_X264: PASS");
            string[] maps; Check(AudioMix.Graph(new bool[0], true, true, out maps) == "" && maps.Length == 0 && AudioMix.Graph(new[] { false }, true, false, out maps) == "" && maps.Single() == "0:a", "Single source graph is wrong.");
            string graph = AudioMix.Graph(new[] { false, true, true, false }, true, true, out maps).Substring(1); string mixed = Path.Combine(root, "mix.mp4"); Check(maps.Length == 5, "Extra sources lost their tracks.");
            var mix = new List<string> { "-v", "error" }; foreach (string input in new[] { "sine=440", "anoisesrc=a=0.01:r=48000:c=white", "sine=880", "anoisesrc=a=0.01:r=48000:c=white" }) mix.AddRange(new[] { "-f", "lavfi", "-i", input + (input[0] == 's' ? ":r=48000:d=4" : ":d=4") + ",aformat=channel_layouts=stereo" });
            mix.AddRange(new[] { "-filter_complex", graph }); foreach (string map in maps) mix.AddRange(new[] { "-map", map }); mix.AddRange(new[] { "-c:a", "aac", mixed }); await ClipProcess.Read("ffmpeg.exe", mix, 4096, CancellationToken.None, 30000);
            Func<int, Task<double>> level = async track => { var data = await ClipProcess.Read("ffmpeg.exe", new[] { "-v", "error", "-ss", "2", "-i", mixed, "-map", "0:a:" + track, "-ac", "1", "-ar", "8000", "-f", "s16le", "pipe:1" }, 65536, CancellationToken.None, 30000); double sum = 0; for (int i = 0; i + 1 < data.Length; i += 2) { double value = BitConverter.ToInt16(data, i); sum += value * value; } return Math.Sqrt(sum / (data.Length / 2)); };
            double cleaned = await level(2), untouched = await level(4), voice = await level(3); Check(cleaned * 4 < untouched && voice > 1000, "Noise reduction is wrong: " + cleaned + " / " + untouched + " / " + voice); report.AppendLine("FOUR_AUDIO_SOURCES_TRACKS_AND_MICROPHONE_NOISE_REDUCTION: PASS");
        }
        internal static async Task Pipe(StringBuilder report)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); var data = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(RemoteServer.Json(new Dictionary<string, object> { { "path", "C:\\Игра \"1\"\n😀" }, { "kills", 3 }, { "buffered", 1.5 }, { "whole", true }, { "game", null } })); report.AppendLine("FIRST_JSON_LIBRARY_USE_MS=" + clock.ElapsedMilliseconds);
            Check((string)data["path"] == "C:\\Игра \"1\"\n😀" && (int)data["kills"] == 3 && (decimal)data["buffered"] == 1.5m && (bool)data["whole"] && (string)data["game"] == "", "Remote events are not valid JSON.");
            string name = "ReplayLite-test-" + Guid.NewGuid().ToString("N"); var commands = new List<string>();
            using (var server = new RemoteServer(name, () => "hello", line => { lock (commands) commands.Add(line); }))
            {
                using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
                {
                    client.Connect(5000); var reader = new StreamReader(client, new UTF8Encoding(false)); Check(await Line(reader) == "hello", "No greeting."); var bytes = Encoding.UTF8.GetBytes("{\"do\":\"save\"}\nвторая\n"); client.Write(bytes, 0, bytes.Length); client.Flush();
                    for (int i = 0; i < 50; i++) { lock (commands) if (commands.Count == 2) break; await Task.Delay(50); } lock (commands) Check(commands.Count == 2 && commands[1] == "вторая", "Commands were lost.");
                    server.Publish("событие"); Check(await Line(reader) == "событие", "Event was lost."); var flood = new byte[4096]; for (int i = 0; i < flood.Length; i++) flood[i] = (byte)'x'; try { client.Write(flood, 0, flood.Length); } catch (IOException) { } Check(await Line(reader) == null, "Endless command was not cut off.");
                }
                for (int i = 0; i < 50 && server.Count > 0; i++) await Task.Delay(50); Check(server.Count == 0, "Closed client is retained.");
                for (int round = 0; round < 6; round++) using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous)) { client.Connect(5000); Check(await Line(new StreamReader(client)) == "hello", "Reconnect failed."); }
            }
            bool closed = false; using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut)) try { client.Connect(300); } catch (TimeoutException) { closed = true; } catch (IOException) { closed = true; } Check(closed, "Pipe survived the server.");
            clock.Restart(); await Task.WhenAll(Enumerable.Range(0, 16).Select(item => Task.Run(() => Thread.Sleep(20)))); Check(clock.ElapsedMilliseconds < 1000, "Control pipe holds worker threads: " + clock.ElapsedMilliseconds); report.AppendLine("WORKER_THREADS_FREE_AFTER_PIPE_MS=" + clock.ElapsedMilliseconds);
            report.AppendLine("LOCAL_CONTROL_PIPE_GREETING_COMMANDS_LIMITS_RECONNECT_AND_CLOSE: PASS");
        }
        internal static async Task<string> Line(StreamReader reader)
        { var read = reader.ReadLineAsync(); if (await Task.WhenAny(read, Task.Delay(5000)) != read) throw new Exception("Pipe did not answer."); try { return await read; } catch (IOException) { return null; } }
    }
    public sealed partial class MainForm
    {
        async Task VerifyExtrasForTest(StringBuilder report)
        {
            ShowSettings(true); int width = ClientSize.Width, shown = recordButton.Width; collapse.PerformClick(); if (!settings.SidebarCollapsed || ClientSize.Width >= width || appName.Visible || recordButton.Width >= shown || string.IsNullOrEmpty(tips.GetToolTip(libraryButton))) throw new Exception("Side menu did not collapse.");
            VerifyControlBoundsForTest(this); for (int tab = 0; tab < 7; tab++) { SelectSettingsTab(tab); VerifyControlBoundsForTest(settingsPage); } libraryButton.PerformClick(); await libraryLoading; if (!libraryOpen) throw new Exception("Collapsed menu does not navigate.");
            collapse.PerformClick(); if (ClientSize.Width != width || recordButton.Width != shown || !appName.Visible || !string.IsNullOrEmpty(tips.GetToolTip(libraryButton))) throw new Exception("Side menu did not expand."); VerifyControlBoundsForTest(this); report.AppendLine("SIDEBAR_COLLAPSE_LAYOUT_NAVIGATION_TOOLTIPS_AND_EXPAND: PASS");
            ShowSettings(true); transparency.EditForTest(30); if (Math.Abs(Opacity - .7) > .01 || settings.Transparency != 30) throw new Exception("Transparency was not applied."); transparency.EditForTest(0); if (Opacity < 1) throw new Exception("Transparency was not removed.");
            encoderChoice.SelectedIndex = 1; if (settings.Encoder != "x264" || codecChoice.Enabled || hdrVideo.Enabled) throw new Exception("Software encoder keeps GPU codecs."); encoderChoice.SelectedIndex = 0; codecChoice.SelectedIndex = 1; if (!codecChoice.Enabled || !hdrVideo.Enabled) throw new Exception("HDR is unavailable for HEVC."); codecChoice.SelectedIndex = 0;
            wholeRecording.Checked = noiseReduction.Checked = true; if (!settings.Whole || !settings.NoiseReduction) throw new Exception("Recording switches did not apply."); wholeRecording.Checked = noiseReduction.Checked = false;
            ToggleExtraDevice(false, "{test}"); if (settings.ExtraAudio != "in:{test}" || extraAudio.Text != "Выбрано: 1") throw new Exception("Extra device was not chosen."); ToggleExtraDevice(false, "{test}"); if (settings.ExtraAudio != "") throw new Exception("Extra device was not removed.");
            report.AppendLine("ENCODER_HDR_WHOLE_NOISE_TRANSPARENCY_AND_EXTRA_DEVICES_UI: PASS");
            string name = "ReplayLite-test-" + Guid.NewGuid().ToString("N"); using (var policy = new MainForm(true, true))
            {
                var handle = policy.Handle; policy.StartRemote(name);
                using (var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
                {
                    client.Connect(5000); var reader = new StreamReader(client, new UTF8Encoding(false)); string first = await ExtraTests.Line(reader); if (first == null || !first.Contains("\"event\":\"state\"") || !first.Contains("\"recording\":false") || !first.Contains("\"protocol\":1")) throw new Exception("Remote state is wrong: " + first);
                    policy.waitGame = true;
                    policy.PublishState(); string next = await ExtraTests.Line(reader); if (next == null || !next.Contains("\"waiting\":true")) throw new Exception("Remote state was not updated: " + next); var bytes = Encoding.UTF8.GetBytes("garbage\n{\"do\":\"format\"}\n{\"do\":\"save\"}\n{\"do\":\"stop\"}\n"); client.Write(bytes, 0, bytes.Length); client.Flush(); await Until(() => !policy.waitGame, 5000, "Remote stop was ignored.");
                }
                policy.remote.Dispose(); policy.remote = null; policy.quitting = true;
            }
            report.AppendLine("CORPAIS_CONTROL_STATE_STOP_AND_GARBAGE: PASS"); ShowSettings(false);
        }
    }
}
