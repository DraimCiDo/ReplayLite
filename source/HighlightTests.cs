using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ReplayLite
{
    static class HighlightTests
    {
        static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        static async Task Until(Func<bool> done, string message) { for (int i = 0; i < 400 && !done(); i++) await Task.Delay(25).ConfigureAwait(false); Check(done(), message); }
        internal static ClipMark[] Marks(string kinds, params double[] times) { return times.Select((time, index) => new ClipMark { Time = time, Kind = kinds[index] }).ToArray(); }
        internal static string Cs(string token, string phase, int kills, int deaths, int assists, string player = "7")
        { return "{\"provider\":{\"name\":\"Counter-Strike: Global Offensive\",\"appid\":730,\"steamid\":\"7\"},\"map\":{\"mode\":\"competitive\",\"name\":\"de_dust2\",\"phase\":\"" + phase + "\"},\"player\":{\"steamid\":\"" + player + "\",\"name\":\"Игрок\",\"match_stats\":{\"kills\":" + kills + ",\"assists\":" + assists + ",\"deaths\":" + deaths + ",\"mvps\":0,\"score\":1}},\"auth\":{\"token\":\"" + token + "\"}}"; }
        static string Dota(string phase, int kills, int deaths, int assists)
        { return "{\"map\":{\"matchid\":\"1\",\"game_state\":\"DOTA_GAMERULES_STATE_" + phase + "\"},\"player\":{\"kills\":" + kills + ",\"deaths\":" + deaths + ",\"assists\":" + assists + ",\"team_name\":\"radiant\"},\"auth\":{\"token\":\"t\"}}"; }
        internal static async Task<string> Send(int port, string body, string head = null, bool split = false)
        {
            using (var client = new TcpClient())
            {
                await client.ConnectAsync(IPAddress.Loopback, port).ConfigureAwait(false); var stream = client.GetStream(); var bytes = Encoding.UTF8.GetBytes(body);
                var headers = Encoding.ASCII.GetBytes(head ?? "POST / HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Type: application/json\r\ncontent-length: " + bytes.Length + "\r\n\r\n"); await stream.WriteAsync(headers, 0, headers.Length).ConfigureAwait(false);
                if (split) { await stream.WriteAsync(bytes, 0, 10).ConfigureAwait(false); await Task.Delay(80).ConfigureAwait(false); await stream.WriteAsync(bytes, 10, bytes.Length - 10).ConfigureAwait(false); } else if (bytes.Length > 0) await stream.WriteAsync(bytes, 0, bytes.Length).ConfigureAwait(false);
                var reply = new byte[256]; int read; try { read = await stream.ReadAsync(reply, 0, reply.Length).ConfigureAwait(false); } catch (IOException) { read = 0; } return Encoding.ASCII.GetString(reply, 0, read).Split('\r')[0];
            }
        }
        internal static async Task Sources(StringBuilder report)
        {
            var events = new List<string>(); Action<string> found = item => { lock (events) events.Add(item); }; Func<string> all = () => { lock (events) return string.Join(",", events); };
            using (var source = HighlightSource.Listen("secret", false, found, 0))
            {
                int port = source.Port; Func<string, Task> send = async body => Check(await Send(port, body) == "HTTP/1.1 200 OK", "Game data was rejected.");
                var clock = System.Diagnostics.Stopwatch.StartNew(); var refused = new List<string>(); foreach (var request in new[] { new[] { Cs("wrong", "live", 9, 9, 9), null }, new[] { "{broken", null }, new[] { "", "GET / HTTP/1.1\r\n\r\n" }, new[] { "", "POST / HTTP/1.1\r\nContent-Length: 99999999\r\n\r\n" } }) refused.Add(await Send(port, request[0], request[1]) + " @" + clock.ElapsedMilliseconds);
                Check(refused[0].Contains("403 ") && refused[1].Contains("403 ") && refused[2].Contains("400 ") && refused[3].Contains("400 ") && all() == "" && events.Count == 0, "Untrusted request was accepted: " + string.Join("; ", refused) + "; events " + events.Count);
                await send(Cs("secret", "live", 10, 4, 2)); Check(events.Count == 1 && events[0] == "", "Existing score became a highlight."); events.Clear();
                Check(await Send(port, Cs("secret", "live", 12, 4, 2), null, true) == "HTTP/1.1 200 OK" && all() == "kk", "Two kills were not reported: " + all()); events.Clear();
                await send(Cs("secret", "live", 30, 30, 30, "8")); await send(Cs("secret", "live", 12, 4, 2)); Check(events.Count == 0, "Spectated player was reported.");
                await send(Cs("secret", "live", 12, 5, 3)); await send(Cs("secret", "live", 11, 5, 3)); await send(Cs("secret", "gameover", 12, 5, 3)); Check(all() == "da,k", "Death, assist or final kill is wrong: " + all()); events.Clear();
                await send(Cs("secret", "warmup", 40, 1, 1)); await send(Cs("secret", "live", 0, 0, 0)); await send(Cs("secret", "live", 1, 0, 0)); Check(all() == "k", "New match is wrong: " + all()); events.Clear();
                await send(Cs("secret", "live", 0, 0, 0)); await send(Cs("secret", "live", 15, 9, 8)); Check(events.Count == 0, "Reconnected score became highlights.");
                using (var idle = new TcpClient()) { await idle.ConnectAsync(IPAddress.Loopback, port); await send(Cs("secret", "live", 16, 9, 8)); } Check(all() == "k", "Stalled connection blocked game data."); events.Clear();
                source.Dispose(); Check(await Task.WhenAny(source.Completion, Task.Delay(4000)) == source.Completion && source.Completion.Status == TaskStatus.RanToCompletion, "Listener did not stop: " + source.Completion.Exception); bool closed = false; try { using (var client = new TcpClient()) await client.ConnectAsync(IPAddress.Loopback, port); } catch (SocketException) { closed = true; } Check(closed, "Listener port stayed open.");
            }
            using (var source = HighlightSource.Listen("t", true, found, 0))
            {
                foreach (string body in new[] { Dota("PRE_GAME", 3, 3, 3), Dota("GAME_IN_PROGRESS", 0, 0, 0), Dota("GAME_IN_PROGRESS", 5, 0, 1), Dota("POST_GAME", 5, 1, 1), "{\"map\":{\"game_state\":\"DOTA_GAMERULES_STATE_GAME_IN_PROGRESS\"},\"player\":{\"team2\":{}},\"auth\":{\"token\":\"t\"}}" }) Check((await Send(source.Port, body)).Contains("200"), "Dota data was rejected.");
                Check(all() == ",kkkkka,d", "Dota events are wrong: " + all());
            }
            report.AppendLine("CS2_DOTA2_HTTP_TOKEN_BASELINE_SPECTATOR_RECONNECT_AND_CLOSED_PORT: PASS");
        }
        internal static async Task League(StringBuilder report)
        {
            X509Certificate2 certificate; using (var key = RSA.Create()) { key.KeySize = 2048; var request = new CertificateRequest("CN=rclient", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1); using (var signed = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1))) certificate = new X509Certificate2(signed.Export(X509ContentType.Pfx, "x"), "x"); }
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); int served = 0, handshakes = 0; bool stop = false; var paths = new List<string>(); var scores = new[] { "3,1,2", "4,1,2", "fail", "4,2,3", "4,2,3" };
            var server = Task.Run(async () =>
            {
                while (!stop) try
                {
                    using (var client = await listener.AcceptTcpClientAsync()) using (var stream = new SslStream(client.GetStream()))
                    {
                        await stream.AuthenticateAsServerAsync(certificate, false, System.Security.Authentication.SslProtocols.Tls12, false); handshakes++;
                        while (true)
                        {
                            var text = new StringBuilder(); var block = new byte[4096]; while (!text.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal)) { int read = await stream.ReadAsync(block, 0, block.Length); if (read == 0) throw new IOException(); text.Append(Encoding.ASCII.GetString(block, 0, read)); }
                            string path = text.ToString().Split(' ')[1]; lock (paths) paths.Add(path); string body = "\"Игрок One#RU1\"", status = "200 OK";
                            if (path.Contains("playerscores")) { string score = scores[Math.Min(served++, scores.Length - 1)]; if (score == "fail") { status = "404 Not Found"; body = "{}"; } else { var p = score.Split(','); body = "{\"assists\": " + p[2] + ", \"creepScore\": 10, \"deaths\": " + p[1] + ", \"kills\": " + p[0] + ", \"wardScore\": 1.5}"; } }
                            var data = Encoding.UTF8.GetBytes(body); var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Type: application/json\r\nContent-Length: " + data.Length + "\r\n\r\n"); await stream.WriteAsync(head, 0, head.Length); await stream.WriteAsync(data, 0, data.Length); await stream.FlushAsync();
                        }
                    }
                }
                catch (Exception) { }
            });
            var events = new List<string>();
            try
            {
                using (var source = HighlightSource.League(item => { lock (events) events.Add(item); }, "https://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/liveclientdata/"))
                {
                    await Until(() => { lock (events) return events.Count == 3; }, "League data was not received over TLS."); Check(string.Join(",", events) == ",k,da", "League events are wrong: " + string.Join(",", events));
                    source.Dispose(); Check(await Task.WhenAny(source.Completion, Task.Delay(4000)) == source.Completion && source.Completion.Status == TaskStatus.RanToCompletion, "League polling did not stop.");
                }
                Check(paths[0] == "/liveclientdata/activeplayername" && paths[1] == "/liveclientdata/playerscores?riotId=" + Uri.EscapeDataString("Игрок One#RU1") && paths.Count(path => path.Contains("activeplayername")) == 2, "League requests are wrong: " + string.Join(" ", paths));
                Check(handshakes <= 2, "League connection is not reused: " + handshakes);
            }
            finally { stop = true; listener.Stop(); certificate.Dispose(); }
            report.AppendLine("LEAGUE_REAL_TLS_BASELINE_ERROR_RECONNECT_REUSE_AND_STOP: PASS");
        }
        internal static void Config(StringBuilder report, string root)
        {
            string steam = Path.Combine(root, "Steam"), second = Path.Combine(root, "Вторая библиотека"), csgo = Path.Combine(second, "steamapps", "common", "Counter-Strike Global Offensive", "game"), dota = Path.Combine(steam, "steamapps", "common", "dota 2 beta", "game");
            Directory.CreateDirectory(Path.Combine(csgo, "csgo", "cfg")); Directory.CreateDirectory(Path.Combine(dota, "dota", "cfg")); string foreign = Path.Combine(csgo, "csgo", "cfg", "gamestate_integration_other.cfg"); File.WriteAllText(foreign, "other");
            File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam.Replace(@"\", @"\\") + "\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + second.Replace(@"\", @"\\") + "\"\n\t}\n}\n");
            var libraries = HighlightConfig.Libraries(steam); Check(libraries.Count == 2 && HighlightConfig.Install(libraries) == 2, "Steam libraries were not found: " + string.Join("|", libraries));
            string executable = Path.Combine(csgo, "bin", "win64", "cs2.exe"), file = HighlightConfig.FileFor(executable), text = File.ReadAllText(file); string token = HighlightConfig.Ensure(file, false);
            Check(file == Path.Combine(csgo, "csgo", "cfg", HighlightConfig.FileName) && token.Length == 32 && text.Contains(token) && File.ReadAllText(file) == text, "Game file is not stable."); File.AppendAllText(file, "x"); Check(HighlightConfig.Ensure(file, false) != token && !File.ReadAllText(file).EndsWith("x", StringComparison.Ordinal), "Damaged game file was kept.");
            string dotaFile = HighlightConfig.FileFor(Path.Combine(dota, "bin", "win64", "dota2.exe")); Check(File.Exists(dotaFile) && Path.GetFileName(Path.GetDirectoryName(dotaFile)) == "gamestate_integration", "Dota file is missing.");
            Check(HighlightConfig.Kind(@"C:\Riot Games\League of Legends\Game\League of Legends.exe") == "lol" && HighlightConfig.Kind(@"C:\x\LeagueClientUx.exe") == null && HighlightConfig.Kind(null) == null, "Highlight game detection failed.");
            HighlightConfig.Remove(libraries); Check(!File.Exists(file) && !File.Exists(dotaFile) && File.ReadAllText(foreign) == "other", "Game files were not removed safely.");
            var series = new KillSeries(); var now = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc); series.Add(now); series.Add(now.AddSeconds(10)); series.Add(now.AddSeconds(16)); Check(series.SaveAt == DateTime.MaxValue, "Slow kills became a streak.");
            series.Add(now.AddSeconds(20)); Check(series.SaveAt == now.AddSeconds(25), "Kill streak was not saved."); for (int i = 21; i < 90; i++) series.Add(now.AddSeconds(i)); Check(series.SaveAt == now.AddSeconds(65), "Endless streak is not limited."); series.Clear(); series.Add(now.AddSeconds(91)); Check(series.SaveAt == DateTime.MaxValue, "Saved streak was kept.");
            report.AppendLine("GAME_FILES_STEAM_LIBRARIES_REMOVE_FOREIGN_SAFE_AND_KILL_STREAK: PASS");
        }
    }
    public sealed partial class MainForm
    {
        async Task VerifyHighlightsForTest(StringBuilder report, string home)
        {
            string game = Path.Combine(home, "cs", "game"); Directory.CreateDirectory(Path.Combine(game, "csgo", "cfg")); string executable = Path.Combine(game, "bin", "win64", "cs2.exe");
            using (var policy = new MainForm(true, true))
            {
                var handle = policy.Handle; var info = new GameInfo { Pid = int.MaxValue, Name = "CS2", Path = executable }; await policy.GameStarted(info); if (policy.highlightSource != null || policy.settings.Highlights || policy.settings.SaveSeries) throw new Exception("Highlights are on by default.");
                policy.settings.Highlights = policy.settings.SaveSeries = true; policy.RefreshGamePanel(); if (policy.highlightSource != null || policy.highlightState.Length == 0) throw new Exception("Highlights run without recording.");
                policy.recorder = new Recorder(new Settings()); policy.RefreshGamePanel(); if (policy.highlightSource == null) throw new Exception("Highlights did not start: " + policy.highlightState);
                string token = HighlightConfig.Ensure(HighlightConfig.FileFor(executable), false), waiting = policy.highlightState; if (!(await HighlightTests.Send(HighlightConfig.Port, HighlightTests.Cs(token, "live", 1, 0, 0))).Contains("200")) throw new Exception("Game data was rejected.");
                await Until(() => policy.highlightState != waiting, 3000, "Game connection is not shown.");
                using (var second = new MainForm(true, true)) { handle = second.Handle; second.settings.Highlights = true; second.recorder = new Recorder(new Settings()); await second.GameStarted(info); if (second.highlightSource != null || !second.highlightState.Contains("27931")) throw new Exception("Busy port was not reported."); second.recorder = null; }
                var source = policy.highlightSource; policy.GameExited(info.Pid); await source.Completion; if (policy.highlightSource != null) throw new Exception("Highlights survived the game."); await policy.GameStarted(info); if (policy.highlightSource == null) throw new Exception("Highlights did not restart.");
                policy.series.Add(DateTime.UtcNow); policy.series.Add(DateTime.UtcNow); policy.series.Add(DateTime.UtcNow); source = policy.highlightSource; await policy.StopRecorder(); policy.RefreshGamePanel(); await source.Completion; if (policy.highlightSource != null || policy.series.SaveAt != DateTime.MaxValue) throw new Exception("Highlights survived recording.");
            }
            report.AppendLine("HIGHLIGHTS_DEFAULT_OFF_ONLY_WITH_GAME_AND_RECORDING_PORT_CONFLICT_AND_STOP: PASS");
        }
    }
}
