using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayLite
{
    static class FeatureTests
    {
        static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        static bool Throws<T>(Action action) where T : Exception { try { action(); return false; } catch (T) { return true; } }
        static async Task<bool> ThrowsAsync<T>(Func<Task> action) where T : Exception { try { await action(); return false; } catch (T) { return true; } }
        internal static void Games(StringBuilder report)
        {
            foreach (var pair in new[] {
                new[] { @"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe", "Counter-Strike Global Offensive" },
                new[] { @"C:\Program Files\Epic Games\Fortnite\FortniteGame\Binaries\Win64\Fortnite.exe", "Fortnite" },
                new[] { @"C:\Riot Games\VALORANT\live\VALORANT.exe", "VALORANT" }, new[] { @"C:\XboxGames\Halo\Content\Halo.exe", "Halo" },
                new[] { @"C:\Program Files (x86)\Steam\steam.exe", null }, new[] { @"C:\Program Files (x86)\Epic Games\Launcher\Portal\EpicGamesLauncher.exe", null },
                new[] { @"C:\Riot Games\Riot Client\RiotClientServices.exe", null }, new[] { @"C:\Riot Games\League of Legends\LeagueClientUx.exe", null },
                new[] { @"D:\steamapps\common\wallpaper_engine\wallpaper64.exe", null }, new[] { @"D:\steamapps\common\Some Game\UnityCrashHandler64.exe", null },
                new[] { @"C:\Windows\explorer.exe", null }, new[] { @"D:\steamapps\common\loose.exe", null }, new string[] { null, null } })
                Check(GameCatalog.Detect(pair[0], "") == pair[1], "Game detection failed: " + pair[0]);
            Check(GameCatalog.Detect(@"E:\Games\Indie\MyGame.exe", "other.exe; mygame.exe") == "MyGame" && GameCatalog.Detect(@"E:\Games\Indie\MyGame.exe", "mygame") == "MyGame" && GameCatalog.Detect(@"E:\Games\NotMyGame.exe", "mygame.exe") == null, "Custom game list failed.");
            Check(!GameCatalog.ValidExtra("a\nb") && GameCatalog.CleanName("CON") == "_CON" && GameCatalog.CleanName("A:{b}/c. ") == "Abc", "Unsafe game name accepted.");
            var config = new Settings { FilenameTemplate = "{game}-{date}" }; var now = new DateTime(2026, 12, 28);
            Check(config.ClipStem(now, "Half-Life: 2") == "Half-Life 2-2026-12-28" && config.ClipStem(now, "") == "Desktop-2026-12-28", "Game filename token failed.");
            report.AppendLine("GAME_PATHS_LAUNCHERS_CUSTOM_LIST_AND_FILENAME: PASS");
        }
        internal static void Preferences(StringBuilder report, string file)
        {
            var saved = new Settings { Highlights = true, SaveSeries = true, AutoGame = true, SeparateTracks = true, LimitStorage = true, StorageLimitGb = 75, GameExecutables = "a.exe; b.exe", MarkHotkey = new KeyBinding(2, Keys.F7) }; saved.SaveToFile(file); var loaded = Settings.LoadFromFile(file);
            Check(loaded.Highlights && loaded.SaveSeries && loaded.AutoGame && loaded.SeparateTracks && loaded.LimitStorage && loaded.StorageLimitGb == 75 && loaded.GameExecutables == "a.exe; b.exe" && loaded.MarkHotkey.Same(saved.MarkHotkey), "0.5 preferences failed round-trip.");
            File.WriteAllText(file, "Seconds=120\nStorageLimitGb=-4\nMarkKey=0\n"); loaded = Settings.LoadFromFile(file);
            Check(!loaded.Highlights && !loaded.SaveSeries && !loaded.AutoGame && !loaded.SeparateTracks && !loaded.LimitStorage && loaded.StorageLimitGb == 1 && loaded.GameExecutables == "" && loaded.MarkHotkey.Same(KeyBinding.DefaultMark), "0.4 settings do not migrate to safe defaults.");
            report.AppendLine("NEW_PREFERENCES_ROUNDTRIP_AND_SAFE_MIGRATION: PASS");
            saved = new Settings { WindowOnly = true };
            Check(saved.Remember(@"D:\Игры\Game One.EXE", "Игра | 1") && !saved.Remember(@"E:\Other\game one.exe", "Повтор") && !saved.Remember("", "x") && saved.For(@"D:\Игры\Game One.EXE") == saved, "Game was not remembered once with shared settings.");
            var profile = saved.Profiles[0]; profile.Enabled = true; profile.Seconds = 300; profile.Fps = 60; profile.Mbps = 21; profile.Audio = "system"; profile.Resolution = "720"; profile.WindowOnly = false; saved.SaveToFile(file); loaded = Settings.LoadFromFile(file); var own = loaded.For(@"X:\GAME ONE.exe");
            Check(loaded.WindowOnly && loaded.Profiles.Count == 1 && own != loaded && own.Seconds == 300 && own.Fps == 60 && own.Mbps == 21 && own.Audio == "system" && own.Resolution == "720" && !own.WindowOnly && loaded.Seconds == 120 && loaded.WindowOnly && loaded.For("other.exe") == loaded && loaded.For(null) == loaded, "Game settings failed round-trip or changed shared settings.");
            File.WriteAllText(file, "Seconds=30\nGameProfile=\nGameProfile=a.exe|1|2\nGameProfile=c.exe|1|60|60|8|evil|native|0|100|100|0|0|C\nGameProfile=d.exe|1|99999|45|900|none|1080|1|900|40|1|1|D\nGameProfile=d.exe|0|30|30|8|both|native|0|100|100|0|0|Copy\n"); loaded = Settings.LoadFromFile(file); own = loaded.For("d.exe");
            Check(loaded.Seconds == 30 && loaded.Profiles.Count(item => item.File == "d.exe") == 1 && loaded.Profile("c.exe") == null && own.Seconds == 600 && own.Fps == 30 && own.Mbps == 30 && own.WindowOnly && own.SystemVolume == 100 && own.MicrophoneVolume == 40 && own.Hdr && own.Whole && !loaded.Whole, "Damaged game settings were trusted.");
            for (int i = 0; i < 150; i++) loaded.Remember("game" + i + ".exe", "Game"); Check(loaded.Profiles.Count == 100 && loaded.Profile("d.exe") != null && loaded.Profile("game149.exe") != null, "Game list is not bounded.");
            foreach (var size in new[] { new[] { 2560, 1440, 1920, 1080, 1280, 720 }, new[] { 1920, 1080, 1920, 1080, 1280, 720 }, new[] { 3440, 1440, 1920, 804, 1280, 536 }, new[] { 1081, 1921, 608, 1080, 404, 720 }, new[] { 801, 601, 800, 600, 800, 600 } })
            { var source = new Size(size[0], size[1]); var full = GameWindows.Fit(source, "1080"); var small = GameWindows.Fit(source, "720"); Check(Math.Abs(full.Width - size[2]) <= 2 && Math.Abs(full.Height - size[3]) <= 2 && Math.Abs(small.Width - size[4]) <= 2 && Math.Abs(small.Height - size[5]) <= 2 && (full.Width | full.Height | small.Width | small.Height) % 2 == 0, "Wrong output size: " + source + full + small); }
            report.AppendLine("GAME_SETTINGS_ROUNDTRIP_ISOLATION_DAMAGE_LIMIT_AND_OUTPUT_SIZES: PASS");
        }
        static ClipEntry Entry(string path) { var info = new FileInfo(path); return new ClipEntry { Path = info.FullName, Name = info.Name, Length = info.Length, Modified = info.LastWriteTimeUtc }; }
        internal static void Index(StringBuilder report, string root)
        {
            Directory.CreateDirectory(root); string file = Path.Combine(root, "data", "clips.tsv"); var index = new ClipIndex(file);
            var paths = new[] { "a", "b", "c", "foreign", "changed" }.Select(name => Path.Combine(root, name + ".mp4")).ToArray(); foreach (string path in paths) File.WriteAllBytes(path, new byte[1000]);
            index.Register(paths[4], ""); File.WriteAllBytes(paths[4], new byte[1001]); foreach (string path in paths.Take(3)) { index.Register(path, "Игра\t1", path == paths[1] ? 4 : 0); Thread.Sleep(20); }
            index.SetFavorite(Entry(paths[0]), true); var clips = paths.Select(Entry).ToList(); new ClipIndex(file).Apply(clips);
            Check(clips[0].Favorite && !clips[1].Favorite && clips[1].Game == "Игра 1" && clips[3].Game == "" && clips[4].Game == "", "Clip index did not persist.");
            Check(ClipLibrary.Filter(clips, "игра b", null, false, 0).Single() == clips[1] && ClipLibrary.Filter(clips, "", "Игра 1", true, 0).Single() == clips[0] && ClipLibrary.Filter(clips, "zzz", null, false, 0).Count == 0 && ClipLibrary.Filter(clips, "", null, false, 0, true).Single() == clips[1] && clips[1].Kills == 4 && ClipLibrary.Filter(clips, "", null, false, 3)[0] == clips[0] && ClipLibrary.Filter(clips, "", null, false, 2)[0] == clips[4], "Library filter or sort failed.");
            Check(index.Enforce(3000, paths[2]).Count == 0 && index.Enforce(2000, paths[2]).Single() == paths[1] && !File.Exists(paths[1]), "Storage limit did not remove the oldest owned replay.");
            Check(index.Enforce(1, paths[2]).Count == 0 && new[] { 0, 2, 3, 4 }.All(i => File.Exists(paths[i])), "Storage limit removed a favourite, latest, foreign or changed file.");
            Check(Throws<IOException>(() => index.Rename(Entry(paths[0]), "c")) && Throws<ArgumentException>(() => index.Rename(Entry(paths[0]), "../c")) && Throws<ArgumentException>(() => index.Rename(Entry(paths[0]), "NUL")) && File.Exists(paths[0]) && new FileInfo(paths[2]).Length == 1000, "Unsafe rename changed files.");
            string renamed = index.Rename(Entry(paths[0]), "Новое имя"); var moved = Entry(renamed); new ClipIndex(file).Apply(new[] { moved }); Check(moved.Favorite && moved.Game == "Игра 1" && !File.Exists(paths[0]), "Rename lost clip data.");
            File.WriteAllText(file, "garbage\n\t\t\t\t\t\nx\ty\tz\t1\t1\t\n"); new ClipIndex(file).Apply(new[] { moved }); Check(!moved.Favorite, "Damaged index was trusted.");
            report.AppendLine("CLIP_INDEX_FILTER_SORT_FAVORITE_RENAME_AND_OWNED_ONLY_LIMIT: PASS");
        }
        internal static async Task Editing(StringBuilder report, string root)
        {
            Directory.CreateDirectory(root); string meta = Path.Combine(root, "chapters.txt"); File.WriteAllLines(meta, Recorder.ChapterLines(HighlightTests.Marks("mk", 1.5, 5.5), 8), new UTF8Encoding(false));
            foreach (string extension in new[] { ".mp4", ".mkv" })
            {
                string source = Path.Combine(root, "Монтаж с пробелом" + extension);
                await ClipProcess.Read("ffmpeg.exe", new[] { "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=320x180:r=30", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-i", meta, "-map", "0:v", "-map", "1:a", "-map", "1:a", "-map_chapters", "2", "-t", "8", "-c:v", "libx264", "-threads", "1", "-preset", "ultrafast", "-g", "60", "-c:a", "aac", source }, 1024, CancellationToken.None, 20000);
                var clip = Entry(source); string before = Hash(source); var preview = await ClipLibrary.Preview(clip, CancellationToken.None);
                Check(preview.Marks.Count == 2 && Math.Abs(preview.Marks[0].Time - 1.5) < .05 && Math.Abs(preview.Marks[1].Time - 5.5) < .05 && preview.Marks[0].Kind == ClipMark.Manual && preview.Marks[1].Kind == ClipMark.Kill, "Chapters are not readable marks: " + extension);
                double key = await ClipTools.KeyframeBefore(clip, 5.3, CancellationToken.None); Check(Math.Abs(key - 4) < .1 && await ClipTools.KeyframeBefore(clip, 0, CancellationToken.None) == 0, "Wrong keyframe: " + key);
                var peaks = await ClipTools.Waveform(clip, preview.Duration, 360, CancellationToken.None); Check(peaks.Length == 360 && peaks.Skip(10).Take(330).All(peak => peak > .05f), "Waveform is not real audio.");
                string cut = await ClipTools.Cut(clip, key, 7, CancellationToken.None); var result = await ClipLibrary.Preview(Entry(cut), CancellationToken.None);
                Check(Math.Abs(result.Duration - 3) < .2 && result.HasAudio && result.Marks.Any(mark => Math.Abs(mark.Time - 1.5) < .1 && mark.Kind == ClipMark.Kill), "Fragment is wrong: " + extension + " " + result.Duration + " / " + string.Join(";", result.Marks.Select(mark => mark.Time)));
                await ClipProcess.Read("ffmpeg.exe", new[] { "-v", "error", "-xerror", "-i", cut, "-map", "0:v:0", "-map", "0:a:1", "-f", "null", "-" }, 1024, CancellationToken.None, 20000);
                string again = await ClipTools.Cut(clip, 0, 2, CancellationToken.None); Check(again != cut && File.Exists(cut), "Second fragment overwrote the first.");
                using (var cancel = new CancellationTokenSource()) { cancel.Cancel(); Check(await ThrowsAsync<OperationCanceledException>(() => ClipTools.Cut(clip, 0, 3, cancel.Token)), "Fragment export ignores cancellation."); }
                Check(await ThrowsAsync<ArgumentException>(() => ClipTools.Cut(clip, 1, 1.2, CancellationToken.None)) && Hash(source) == before, "Fragment export changed its source.");
            }
            await Reel(report, Path.Combine(root, "Хайлайты"));
            using (var timeline = new ClipTimeline { Width = 720, Height = 48, Duration = 120, Marks = HighlightTests.Marks("kkkdkma", 20, 21, 22, 22, 60, 90, 119.9).ToList() }) using (var image = new System.Drawing.Bitmap(720, 48))
            {
                Check(timeline.Groups(ClipMark.Kill).Select(group => group[1]).SequenceEqual(new[] { 3.0, 1 }) && timeline.Groups(ClipMark.Death).Count == 1, "Nearby marks were not grouped."); timeline.DrawToBitmap(image, new System.Drawing.Rectangle(0, 0, 720, 48));
                var colors = new HashSet<int>(); for (int x = 0; x < 720; x++) for (int y = 0; y < 20; y++) colors.Add(image.GetPixel(x, y).ToArgb()); Check(new[] { Theme.Accent, Theme.Gold, Theme.Blue }.All(color => colors.Contains(color.ToArgb())), "Mark icons are not drawn.");
            }
            report.AppendLine("MARK_ICONS_COLORS_AND_GROUPING: PASS");
            string broken = Path.Combine(root, "broken.mp4"); File.WriteAllText(broken, "not a video"); Check(await ThrowsAsync<IOException>(() => ClipTools.Cut(Entry(broken), 0, 3, CancellationToken.None)), "Broken video was exported.");
            Check(Directory.GetFiles(root, "*.partial.*").Length == 0 && Directory.GetFiles(root).Length == 8, "Fragment export left temporary files.");
            report.AppendLine("LOSSLESS_CUT_MP4_MKV_KEYFRAME_CHAPTERS_WAVEFORM_CANCEL_ERROR_SOURCE_UNCHANGED: PASS");
        }
        static async Task Reel(StringBuilder report, string root)
        {
            Directory.CreateDirectory(root); string meta = Path.Combine(root, "chapters.txt"); string language = L.Language; L.SetLanguage("en"); try { File.WriteAllLines(meta, Recorder.ChapterLines(HighlightTests.Marks("akdmkk", 3, 12, 13, 25, 40, 42), 60), new UTF8Encoding(false)); } finally { L.SetLanguage(language); }
            Check(ClipTools.HighlightRanges(HighlightTests.Marks("kk", 2, 59), 60).Select(range => range[0] + "-" + range[1]).SequenceEqual(new[] { "0-5", "51-60" }), "Highlight range leaves the clip.");
            foreach (string extension in new[] { ".mp4", ".mkv" })
            {
                string source = Path.Combine(root, "Матч's 'финал'" + extension);
                await ClipProcess.Read("ffmpeg.exe", new[] { "-v", "error", "-f", "lavfi", "-i", "testsrc2=s=160x90:r=30", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000", "-i", meta, "-map", "0:v", "-map", "1:a", "-map", "1:a", "-map_chapters", "2", "-t", "60", "-c:v", "libx264", "-threads", "1", "-preset", "ultrafast", "-g", "60", "-c:a", "aac", source }, 1024, CancellationToken.None, 30000);
                var clip = Entry(source); string before = Hash(source); var preview = await ClipLibrary.Preview(clip, CancellationToken.None); string output = await ClipTools.Highlights(clip, preview, CancellationToken.None); var result = await ClipLibrary.Preview(Entry(output), CancellationToken.None);
                Check(string.Concat(result.Marks.Select(mark => mark.Kind)) == "kdkk" && result.HasAudio && Math.Abs(result.Duration - 24) < .3 && result.Marks.Select(mark => mark.Time).Zip(new[] { 8.0, 9, 19, 21 }, (actual, expected) => Math.Abs(actual - expected)).All(error => error < .15), "Highlight reel is wrong: " + extension + " " + result.Duration + " / " + string.Join(";", result.Marks.Select(mark => mark.Kind + ":" + mark.Time)));
                await ClipProcess.Read("ffmpeg.exe", new[] { "-v", "error", "-xerror", "-i", output, "-map", "0:v:0", "-map", "0:a:1", "-f", "null", "-" }, 1024, CancellationToken.None, 20000);
                using (var cancel = new CancellationTokenSource()) { cancel.Cancel(); Check(await ThrowsAsync<OperationCanceledException>(() => ClipTools.Highlights(clip, preview, cancel.Token)), "Highlight reel ignores cancellation."); }
                Check(Hash(source) == before && await ThrowsAsync<ArgumentException>(() => ClipTools.Highlights(clip, new ClipPreview { Duration = 60 }, CancellationToken.None)), "Highlight reel changed its source.");
            }
            Check(Directory.GetFiles(root).Length == 5, "Highlight reel left temporary files."); report.AppendLine("HIGHLIGHT_REEL_MP4_MKV_RANGES_MARK_KINDS_BOTH_LANGUAGES_AUDIO_CANCEL: PASS");
        }
        static string Hash(string path) { using (var hash = System.Security.Cryptography.SHA256.Create()) using (var input = File.OpenRead(path)) return BitConverter.ToString(hash.ComputeHash(input)); }
        internal static async Task Recording(StringBuilder report, string root)
        {
            Directory.CreateDirectory(root); string ffmpeg = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "ffmpeg.exe");
            Func<List<string>, string, Action<string>, System.Diagnostics.Process> launch = (args, session, log) =>
            {
                int inputs = args.IndexOf("-thread_queue_size"), filter = args.IndexOf("-filter_complex"), maps = args.IndexOf("[a]") - 1; string graph = args[filter + 1];
                var actual = new List<string> { "-v", "error", "-y" }; actual.AddRange(args.GetRange(inputs, filter - inputs));
                actual.AddRange(new[] { "-filter_complex", "testsrc2=size=64x64:rate=10,format=yuv420p,realtime[v]" + graph.Substring(graph.IndexOf("[v];", StringComparison.Ordinal) + 3), "-map", "[v]", "-c:v", "libx264", "-preset", "ultrafast", "-g", "20", "-bf", "0" }); actual.AddRange(args.Skip(maps));
                return Recorder.Launch(ffmpeg, actual, session, log);
            };
            var settings = new Settings { Seconds = 30, Audio = "both", SeparateTracks = true, Whole = true, NoiseReduction = true, Folder = root, BufferFolder = root, FilenameTemplate = "{game}-{date}_{time}" };
            using (var recorder = new Recorder(settings, launch) { Game = "Тестовая игра" })
            {
                try
                {
                    Check(!recorder.AddMark(), "Stopped recorder accepted a mark."); await recorder.StartAsync();
                    double buffered = recorder.BufferedSeconds; Check(recorder.AddMark(), "Mark was rejected."); await Task.Delay(1000); Check(recorder.AddMark(ClipMark.Kill) && recorder.MarkCount == 2, "Second mark was rejected.");
                    string invalid = Path.Combine(root, "blocked"); File.WriteAllText(invalid, "sentinel"); settings.Folder = invalid; Check(await ThrowsAsync<IOException>(() => recorder.SaveAsync()), "Invalid output accepted."); settings.Folder = root;
                    Check(recorder.MarkCount == 2, "Failed export lost marks."); string first = await recorder.SaveAsync(); Check(recorder.MarkCount == 0 && Path.GetFileName(first).StartsWith("Тестовая игра-", StringComparison.Ordinal), "Saved marks were retained or game name lost.");
                    var preview = await ClipLibrary.Preview(Entry(first), CancellationToken.None);
                    Check(preview.Marks.Count == 2 && preview.Marks[1].Kind == ClipMark.Kill && recorder.SavedKills == 1 && preview.Marks[0].Time > buffered - .2 && preview.Marks[0].Time < buffered + 4.2 && Math.Abs(preview.Marks[1].Time - preview.Marks[0].Time - 1) < .7, "Marks have wrong times: " + string.Join(";", preview.Marks.Select(mark => mark.Time)) + " from " + buffered);
                    string tracks = Encoding.UTF8.GetString(await ClipProcess.Read("ffprobe.exe", new[] { "-v", "error", "-select_streams", "a", "-show_entries", "stream_tags=handler_name", "-of", "csv=p=0", first }, 4096, CancellationToken.None));
                    Check(string.Join(",", tracks.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) == "Mix,System,Microphone", "Separate tracks are missing: " + tracks);
                    preview = await ClipLibrary.Preview(Entry(await recorder.SaveAsync()), CancellationToken.None); Check(preview.Marks.Count == 0 && preview.HasAudio, "Old marks leaked into the next clip.");
                }
                finally { report.Append(recorder.ErrorLog); }
                await recorder.StopAsync(); Check(!recorder.AddMark(), "Mark accepted after stop.");
                Check(recorder.WholeFiles.Count == 1 && recorder.WholeKills == 1 && recorder.WholeFiles[0].Contains("-full") && Directory.GetDirectories(root, "buffer-*").Length == 0, "Whole recording is missing or left its buffer."); string full = recorder.WholeFiles[0]; await CaptureRecoveryTests.Decode(full);
                var whole = await ClipLibrary.Preview(Entry(full), CancellationToken.None); double saved = 0; foreach (string path in Directory.GetFiles(root, "*.mp4").Where(path => path != full)) saved += (await ClipLibrary.Preview(Entry(path), CancellationToken.None)).Duration;
                Check(whole.Marks.Count == 2 && whole.Marks[1].Kind == ClipMark.Kill && Math.Abs(whole.Marks[1].Time - whole.Marks[0].Time - 1) < .7 && whole.Duration >= saved - .6, "Whole recording lost frames or marks: " + whole.Duration + " / " + saved);
            }
            report.AppendLine("MARKS_TO_CHAPTERS_FAILED_SAVE_THREE_REAL_AUDIO_TRACKS_AND_GAME_NAME: PASS");
        }
    }
    public sealed partial class MainForm
    {
        async Task VerifyFeaturesForTest(StringBuilder report)
        {
            string home = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".deps-cache", "features-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(home);
            FeatureTests.Games(report); FeatureTests.Preferences(report, Path.Combine(home, "settings.txt")); FeatureTests.Index(report, Path.Combine(home, "clips")); ExtraTests.Preferences(report, Path.Combine(home, "extra.txt")); ExtraTests.AppAudio(report); await ExtraTests.Encoders(report, Path.Combine(home, "encoders")); await ExtraTests.Pipe(report);
            string file = Path.Combine(Settings.Home, "settings.txt"); bool existed = File.Exists(file); byte[] stored = existed ? File.ReadAllBytes(file) : null; var original = settings.MarkHotkey;
            try
            {
                await HighlightTests.Sources(report); await HighlightTests.League(report); HighlightTests.Config(report, Path.Combine(home, "highlights")); await VerifyHighlightsForTest(report, home);
                ShowSettings(true); SelectSettingsTab(4); markHotkey.BeginCapture(); if (!markHotkey.CaptureHookActive || markHotkey.Propose(settings.Hotkey) || !settings.MarkHotkey.Same(original)) throw new Exception("Mark shortcut accepted the save shortcut.");
                CancelHotkeyCapture(); if (markHotkey.CaptureHookActive) throw new Exception("Mark shortcut left a keyboard hook."); markHotkey.BeginCapture();
                if (!markHotkey.Propose(new KeyBinding(6, Keys.F7)) || !Settings.Load().MarkHotkey.Same(new KeyBinding(6, Keys.F7)) || !markStatus.Text.Contains("F7")) throw new Exception("Mark shortcut did not persist.");
                if (TryChangeHotkey(settings.MarkHotkey)) throw new Exception("Save shortcut accepted the mark shortcut.");
                SelectSettingsTab(6); gameList.Text = "bad|name.exe"; SaveGameList(); if (settings.GameExecutables != "") throw new Exception("Invalid game list was applied."); gameList.Text = "MyGame.exe"; SaveGameList(); if (settings.GameExecutables != "MyGame.exe") throw new Exception("Game list was not applied."); gameList.Text = ""; SaveGameList();
                if (Selected == null || Selected.File != "mygame.exe" || profileOwn.Checked || profileFps.Enabled || !profileOwn.Enabled) throw new Exception("Listed game has no settings row."); profileOwn.Checked = true; if (!profileFps.Enabled) throw new Exception("Own settings stay locked.");
                int common = settings.Seconds, commonFps = settings.Fps; profileDuration.SelectedIndex = 2; profileFps.SelectedIndex = 1; profileResolution.SelectedIndex = 2; profileRate.EditForTest(12); profileWindow.Checked = true; var own = settings.For(@"C:\x\MyGame.exe");
                if (own.Seconds != 300 || own.Fps != 60 || own.Resolution != "720" || own.Mbps != 12 || !own.WindowOnly || settings.Seconds != common || settings.Fps != commonFps || settings.WindowOnly) throw new Exception("Game settings did not apply separately."); profileOwn.Checked = false; if (settings.For("mygame.exe") != settings || profileDuration.SelectedIndex == 2 && common != 300) throw new Exception("Shared settings were not restored."); settings.Profiles.Clear(); RefreshProfiles(); if (profileOwn.Enabled || profileChoice.Items.Count != 1) throw new Exception("Empty game list is not explained.");
                systemEnabled.Checked = microphoneEnabled.Checked = separateTracks.Checked = true; limitStorage.Checked = true; storageLimit.EditForTest(75); if (!settings.SeparateTracks || !settings.LimitStorage || settings.StorageLimitGb != 75 || !storageLimit.Enabled) throw new Exception("New switches did not apply.");
                microphoneEnabled.Checked = false; if (separateTracks.Enabled) throw new Exception("Separate tracks offered for one source."); microphoneEnabled.Checked = true; separateTracks.Checked = limitStorage.Checked = false; if (storageLimit.Enabled) throw new Exception("Disabled storage limit stays editable."); storageLimit.EditForTest(50);
                highlightsButton.PerformClick(); await libraryLoading; if (!highlightsView || !highlights.Visible || !saveSeries.Visible || librarySort.Visible || pageHeading.Text != "Хайлайты" || saveSeries.Enabled) throw new Exception("Highlights page is incomplete."); VerifyControlBoundsForTest(libraryPage);
                highlights.Checked = saveSeries.Checked = true; if (!saveSeries.Enabled || !settings.Highlights || !settings.SaveSeries) throw new Exception("Highlight switches did not apply."); highlights.Checked = saveSeries.Checked = false; if (settings.Highlights || settings.SaveSeries) throw new Exception("Highlight switches did not turn off.");
                libraryButton.PerformClick(); await libraryLoading; if (highlightsView || highlights.Visible || !librarySort.Visible || pageHeading.Text != "Повторы") throw new Exception("Replays page kept highlight controls."); ShowSettings(true);
            }
            finally { CancelHotkeyCapture(); settings.MarkHotkey = original; RegisterMarkHotkey(); if (existed) File.WriteAllBytes(file, stored); else if (File.Exists(file)) File.Delete(file); }
            using (var policy = new MainForm(true, true))
            {
                var handle = policy.Handle; var game = new GameInfo { Pid = 7, Name = "Game" }; if (policy.ShouldStartForGame(game)) throw new Exception("Automatic game recording is on by default.");
                policy.settings.AutoGame = true; if (!policy.ShouldStartForGame(game)) throw new Exception("Game does not start recording."); policy.handledGame = 7; if (policy.ShouldStartForGame(game)) throw new Exception("Manual stop is overridden for the same game."); policy.handledGame = 0;
                policy.recorder = new Recorder(new Settings()); if (policy.ShouldStartForGame(game)) throw new Exception("Game restarts a running recorder."); await policy.GameStarted(game); if (policy.recorder.Game != "Game" || policy.gameStarted) throw new Exception("Running recorder did not receive the game name.");
                policy.GameExited(7); double wait = (policy.gameStopAt - DateTime.UtcNow).TotalSeconds; if (wait < 50 || wait > 61) throw new Exception("Game exit has no grace period."); await policy.GameStarted(game); if (policy.gameStopAt != DateTime.MaxValue) throw new Exception("Returning game does not cancel the stop.");
                policy.GameExited(7); await policy.FinishGame(); if (policy.recorder == null || policy.currentGame != "") throw new Exception("Game exit stopped a manual recording.");
                policy.gameStarted = true; await policy.FinishGame(); if (policy.recorder != null || policy.gameStarted) throw new Exception("Automatic recording survived the game.");
            }
            using (var policy = new MainForm(true, true))
            {
                var handle = policy.Handle; policy.settings.WindowOnly = true; policy.waitGame = true; policy.SyncActions(); if (policy.start.Text != L.T("Не ждать игру") || policy.save.Enabled) throw new Exception("Waiting for a game is not shown.");
                if (!policy.ShouldStartForGame(new GameInfo { Pid = 7, Name = "Game" })) throw new Exception("Waiting does not start with the game."); await policy.RefreshState(); if (!policy.waitGame || policy.recorder != null) throw new Exception("Waiting ended without a game.");
                await policy.Toggle(); if (policy.waitGame || policy.recorder != null || policy.busy || policy.start.Text != L.T("Начать запись")) throw new Exception("Waiting cannot be cancelled.");
                policy.game = new GameInfo { Pid = 7, Name = "Game", Path = "game.exe" }; string key = policy.RecordingKey(); policy.settings.Remember("game.exe", "Game"); if (policy.RecordingKey() != key) throw new Exception("Shared settings restart the buffer."); policy.settings.Profiles[0].Enabled = true; policy.settings.Profiles[0].Fps = 60; if (policy.RecordingKey() == key) throw new Exception("Own settings do not restart the buffer.");
                policy.settings.Profiles[0].Enabled = policy.settings.WindowOnly = false; key = policy.RecordingKey(); policy.game = null; if (policy.RecordingKey() != key) throw new Exception("Ordinary recording restarts after a game.");
            }
            foreach (float scale in new[] { 1.25f, 1.5f })
            {
                ForcedScale = scale; try { using (var scaled = new MainForm(false, true)) { scaled.Show(); scaled.ShowSettings(true); VerifyControlBoundsForTest(scaled, 2); for (int tab = 0; tab < 7; tab++) { scaled.SelectSettingsTab(tab); VerifyControlBoundsForTest(scaled.settingsPage, 2); } scaled.ShowSettings(false); VerifyControlBoundsForTest(scaled, 2); if (Math.Abs(scaled.save.Width - save.Width * scale) > 2) throw new Exception("Interface did not scale."); scaled.quitting = true; } } finally { ForcedScale = 0; }
            }
            report.AppendLine("WAIT_FOR_GAME_CANCEL_PROFILE_SWITCH_AND_SCALED_LAYOUT: PASS");
            int exited = 0; using (var watcher = new GameWatcher(this, () => "", info => { }, pid => exited = pid))
            using (var child = Recorder.Launch(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin", "ffmpeg.exe"), new[] { "-v", "error", "-re", "-f", "lavfi", "-i", "color=s=64x64:r=5", "-t", "1", "-f", "null", "-" }, home, null))
            { if (!watcher.HookActive || !watcher.Watch(child.Id) || watcher.WatchedPid != child.Id) throw new Exception("Game watcher is inactive."); int expected = child.Id; await Until(() => exited == expected, 6000, "Game exit was not reported."); if (watcher.WatchedPid != 0) throw new Exception("Finished game is still watched."); }
            report.AppendLine("MARK_HOTKEY_COLLISIONS_GAME_AUTOSTART_MANUAL_PRIORITY_GRACE_AND_EXIT_EVENT: PASS"); await VerifyExtrasForTest(report); ShowSettings(false);
        }
        async Task VerifyLibraryToolsForTest(ClipEntry entry, StringBuilder report)
        {
            int total = clips.Count; librarySearch.Text = "second"; await Until(() => clips.Count == 1, 3000, "Search did not filter clips."); await libraryLoading; if (clipCards.Count != 1) throw new Exception("Search did not refresh cards.");
            librarySearch.Text = "нет такого"; await Until(() => clips.Count == 0, 3000, "Empty search failed."); await libraryLoading; if (clipCards.Count != 0 || libraryNext.Enabled) throw new Exception("Empty search keeps cards."); librarySearch.Text = ""; await Until(() => clips.Count == total, 3000, "Search did not reset."); await libraryLoading;
            var item = clips.Find(clip => clip.Name == "Copy-0.mp4"); clipIndex.Register(item.Path, "CS2", 3); ShowLibrary(true); await libraryLoading; if (clips.Count != 1 || clipCards.Count != 1 || clips[0].Kills != 3 || libraryEmpty.Visible) throw new Exception("Highlights page shows wrong replays.");
            ShowLibrary(); await libraryLoading; if (clips.Count != total) throw new Exception("Replays page kept the highlight filter."); report.AppendLine("HIGHLIGHTS_PAGE_ONLY_REPLAYS_WITH_KILLS: PASS");
            item = clips.Find(clip => clip.Name == "Second.MP4"); RenameClip(item, "Переименован"); await libraryLoading; item = clips.Find(clip => clip.Name == "Переименован.MP4"); if (item == null || File.Exists(Path.Combine(settings.Folder, "Second.MP4"))) throw new Exception("Rename failed.");
            clipIndex.SetFavorite(item, true); libraryFavorites.PerformClick(); await libraryLoading; if (clips.Count != 1 || clipCards.Count != 1) throw new Exception("Favourites filter failed."); libraryFavorites.PerformClick(); await libraryLoading; if (clips.Count != total) throw new Exception("Favourites filter did not reset.");
            report.AppendLine("LIBRARY_UI_SEARCH_EMPTY_RENAME_AND_FAVORITES: PASS");
        }
        async Task VerifyEditorForTest(StringBuilder report)
        {
            await player.SetEditing(true); if (!player.Editing || !player.HasWaveform || player.IsPlaying) throw new Exception("Editor did not load the waveform."); VerifyControlBoundsForTest(player);
            await player.SelectRange(1, 2.5); if (player.SelectionStart != 0 || Math.Abs(player.SelectionEnd - 2.5) > .01) throw new Exception("Selection was not aligned to a keyframe.");
            string frame = await player.SaveFrame(); if (frame == null || !frame.EndsWith(".png") || new FileInfo(frame).Length == 0) throw new Exception("Frame was not saved."); File.Delete(frame); string cut = await player.SaveCut(); if (cut == null || !File.Exists(cut) || ClipProcess.Active != 0) throw new Exception("Editor did not save the fragment."); await player.SetEditing(false); if (player.Editing || await player.SaveHighlights() != null) throw new Exception("Editor did not close or built an empty reel.");
            await Until(() => { string index = Path.Combine(Path.GetDirectoryName(settings.Folder), "index", "clips.tsv"); return File.Exists(index) && File.ReadAllText(index).Contains(Path.GetFullPath(cut)); }, 3000, "Fragment was not added to the index.");
            report.AppendLine("EDITOR_WAVEFORM_KEYFRAME_SELECTION_SAVE_AND_INDEX: PASS");
        }
        void SaveScreen(string path) { Application.DoEvents(); Refresh(); using (var image = new Bitmap(Width, Height)) using (var graphics = Graphics.FromImage(image)) { graphics.CopyFromScreen(Location, Point.Empty, Size); image.Save(path); } }
        async Task PreviewRecording(bool active)
        {
            SetState(L.T(active ? "Идёт фоновая запись" : "Готово к записи"), active ? TrayState.Recording : TrayState.Idle); start.Text = L.T(active ? "Остановить запись" : "Начать запись"); start.Enabled = save.Enabled = markButton.Enabled = active; autoGame.Checked = active;
            currentGame = active ? "Аркада" : ""; gameStarted = active; RefreshGamePanel(); if (active) markStatus.Text = L.T("Сочетание: ") + settings.MarkHotkey + "\n" + L.T("Меток в буфере: ") + 2;
            cpuValue.Text = active ? "0.5%" : "—"; ramValue.Text = active ? "158" + L.T(" МБ") : "—"; bufferValue.Text = (active ? "1:18" : "0:00") + " / 2:00"; diskValue.Text = (active ? 78 : 0) + L.T(" МБ"); progress.Value = active ? .65f : 0; await WaitForAnimationsAsync();
        }
        internal async Task CaptureScreensAsync(string root)
        {
            testing = true; timer.Stop(); Hide(); TopMost = true; Location = new Point(20, 20); Show(); Activate(); previewRecent = true; string videos = Path.Combine(root, "Videos"), original = settings.Folder; Directory.CreateDirectory(videos); clipIndex = new ClipIndex(Path.Combine(root, "clips.tsv"));
            try
            {
                var sources = new[] { "gradients=s=640x360:r=30:type=spiral:speed=.02:c0=0x10243a:c1=0x5bd4b0:c2=0x2a6f97:n=3", "gradients=s=640x360:r=30:c0=0x123a5a:c1=0x5bd4b0:x0=0:y0=0:x1=640:y1=360", "gradients=s=640x360:r=30:type=radial:speed=.02:c0=0xf2b880:c1=0x2b2140:n=2", "gradients=s=640x360:r=30:c0=0x3b1f5e:c1=0xe38b6d:x0=0:y0=360:x1=640:y1=0", "life=s=160x90:r=30:mold=10:life_color=0x5bd4b0:death_color=0x14202b,scale=640:360:flags=neighbor", "gradients=s=640x360:r=30:c0=0x0d2b45:c1=0x8d697a:x0=640:y0=0:x1=0:y1=360" };
                var names = new[] { "Аркада", "Гонки", "Аркада", "Стратегия", "Гонки", "Стратегия" }; string meta = Path.Combine(root, "chapters.txt"); File.WriteAllLines(meta, Recorder.ChapterLines(HighlightTests.Marks("mkkkda", 1.2, 4.2, 4.4, 6.2, 7.6, 9.5), 12), new UTF8Encoding(false));
                for (int i = 0; i < sources.Length; i++)
                {
                    string path = Path.Combine(videos, names[i] + "-2026-12-28_18-0" + i + ".mp4");
                    await ClipProcess.Read("ffmpeg.exe", new[] { "-v", "error", "-f", "lavfi", "-i", sources[i], "-f", "lavfi", "-i", "aevalsrc='0.7*sin(700*t)*abs(sin(1.7*t)*sin(0.6*t))':s=48000", "-i", meta, "-map_chapters", "2", "-t", "12", "-c:v", "libx264", "-preset", "ultrafast", "-g", "60", "-pix_fmt", "yuv420p", "-c:a", "aac", path }, 1024, CancellationToken.None, 60000);
                    clipIndex.Register(path, names[i], i % 3 == 0 ? 3 : 0);
                }
                foreach (string language in new[] { "ru", "en" })
                {
                    L.SetLanguage(language); settings.Folder = videos; ShowSettings(false); await recentLoading; await PreviewRecording(true); SaveScreen(Path.Combine(root, language + "-main.png")); await PreviewRecording(false); if (language == "ru") { SaveScreen(Path.Combine(root, "ru-idle.png")); collapse.PerformClick(); await PreviewRecording(true); SaveScreen(Path.Combine(root, "ru-collapsed.png")); ShowLibrary(); await libraryLoading; SaveScreen(Path.Combine(root, "ru-collapsed-library.png")); ShowSettings(false); await PreviewRecording(false); collapse.PerformClick(); } settings.Folder = original; settings.Remember("arcade.exe", L.T("Аркада")); settings.Profiles[0].Enabled = true; settings.Profiles[0].Fps = 60; settings.Profiles[0].Resolution = "1080"; settings.Profiles[0].WindowOnly = true;
                    await PreviewRecording(true); ShowSettings(true); for (int tab = 0; tab < 7; tab++) { SelectSettingsTab(tab); await WaitForAnimationsAsync(); SaveScreen(Path.Combine(root, language + "-settings-" + tab + ".png")); } advancedScroll.ScrollTo(1000); SaveScreen(Path.Combine(root, language + "-settings-6-end.png"));
                    settings.Folder = folder.Text = videos; ShowLibrary(); await libraryLoading; if (!librarySearch.CueOnTop) throw new Exception("Search hint is hidden."); clipIndex.SetFavorite(clips[1], true); clipCards[1].RefreshStar(); SaveScreen(Path.Combine(root, language + "-library.png")); ShowLibrary(true); await libraryLoading; SaveScreen(Path.Combine(root, language + "-highlights.png")); ShowLibrary(); await libraryLoading;
                    await OpenClip(clips[clips.Count - 1]); player.SetVolume(0); await Until(() => player.Frames >= 20 && player.HasRenderedFrame, 15000, "Preview did not play."); SaveScreen(Path.Combine(root, language + "-player.png"));
                    player.Pause(); await player.Completion; await player.SetEditing(true); await player.SelectRange(2, 8.5); SaveScreen(Path.Combine(root, language + "-editor.png")); ClosePlayer(); await libraryLoading; await PreviewRecording(false); settings.Folder = folder.Text = original;
                }
                foreach (string palette in new[] { "ocean", "violet", "light" }) { L.SetLanguage("ru"); ApplyPalette(palette); settings.Folder = videos; ShowSettings(false); await recentLoading; await PreviewRecording(true); SaveScreen(Path.Combine(root, palette + "-main.png")); await PreviewRecording(false); settings.Folder = videos; ShowLibrary(); await libraryLoading; SaveScreen(Path.Combine(root, palette + "-library.png")); settings.Folder = original; }
            }
            finally { previewRecent = false; settings.Profiles.Clear(); CloseLibrary(); settings.Folder = original; }
        }
    }
}
