using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ReplayLite
{
    sealed class ClipMark
    {
        internal const char Manual = 'm', Kill = 'k', Death = 'd', Assist = 'a';
        static readonly string[] Titles = { "Убийство", "Kill", "Смерть", "Death", "Помощь", "Assist" };
        public double Time; public char Kind = Manual;
        internal static string Title(char kind) { int index = "kda".IndexOf(kind); return index < 0 ? null : L.T(Titles[index * 2]); }
        internal static char FromTitle(string title) { int index = Array.IndexOf(Titles, title); return index < 0 ? Manual : "kda"[index / 2]; }
        internal static int Kills(IEnumerable<ClipMark> marks, double from, double to) { return marks.Count(mark => mark.Kind == Kill && mark.Time >= from && mark.Time <= to); }
    }
    sealed class ScoreTracker
    {
        const int Largest = 5; int[] last;
        internal void Reset() { last = null; }
        internal string Update(int kills, int deaths, int assists)
        {
            var next = new[] { kills, deaths, assists }; var previous = last; last = next; if (previous == null) return "";
            var result = new StringBuilder(); for (int i = 0; i < 3; i++) { int gained = next[i] - previous[i]; if (gained > 0 && gained <= Largest) result.Append("kda"[i], gained); }
            return result.ToString();
        }
    }
    sealed class KillSeries
    {
        readonly Queue<DateTime> recent = new Queue<DateTime>(); DateTime limit;
        internal DateTime SaveAt = DateTime.MaxValue;
        internal void Add(DateTime now)
        {
            recent.Enqueue(now); while (recent.Peek() < now.AddSeconds(-15)) recent.Dequeue();
            if (SaveAt == DateTime.MaxValue) { if (recent.Count < 3) return; limit = now.AddSeconds(45); }
            SaveAt = now.AddSeconds(5) < limit ? now.AddSeconds(5) : limit;
        }
        internal void Clear() { recent.Clear(); SaveAt = DateTime.MaxValue; }
    }
    static class GameState
    {
        internal static object Get(object value, params string[] path)
        { foreach (string name in path) { var map = value as Dictionary<string, object>; if (map == null || !map.TryGetValue(name, out value)) return null; } return value; }
        internal static bool Score(object source, out int kills, out int deaths, out int assists)
        { kills = deaths = assists = 0; return Number(Get(source, "kills"), out kills) && Number(Get(source, "deaths"), out deaths) && Number(Get(source, "assists"), out assists); }
        static bool Number(object value, out int number) { number = value is int ? (int)value : value is decimal ? (int)(decimal)value : -1; return number >= 0; }
        internal static string Read(string json, string token, bool dota, ScoreTracker score)
        {
            object state = new JavaScriptSerializer().DeserializeObject(json); if (!string.Equals(Get(state, "auth", "token") as string, token, StringComparison.Ordinal)) return null;
            string phase = Get(state, "map", dota ? "game_state" : "phase") as string; int kills, deaths, assists;
            if (phase == null || phase == "warmup") { score.Reset(); return ""; }
            if (dota) return (phase == "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS" || phase == "DOTA_GAMERULES_STATE_POST_GAME") && Score(Get(state, "player"), out kills, out deaths, out assists) ? score.Update(kills, deaths, assists) : "";
            string player = Get(state, "player", "steamid") as string; if (player == null || player != Get(state, "provider", "steamid") as string) return "";
            return Score(Get(state, "player", "match_stats"), out kills, out deaths, out assists) ? score.Update(kills, deaths, assists) : "";
        }
    }
    sealed class HighlightSource : IDisposable
    {
        const int MaximumBody = 262144;
        readonly CancellationTokenSource cancel = new CancellationTokenSource(); readonly Action<string> found; readonly ScoreTracker score = new ScoreTracker(); readonly TcpListener listener; bool connected;
        internal int Port { get { return ((IPEndPoint)listener.LocalEndpoint).Port; } }
        internal Task Completion { get; private set; }
        HighlightSource(Action<string> found) { this.found = found; }
        HighlightSource(Action<string> found, int port) : this(found) { listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true }; listener.Start(4); }
        internal static HighlightSource Listen(string token, bool dota, Action<string> found, int port = HighlightConfig.Port)
        { var source = new HighlightSource(found, port); source.Completion = Task.Run(() => source.Accept(token, dota)); return source; }
        internal static HighlightSource League(Action<string> found, string address = "https://127.0.0.1:2999/liveclientdata/")
        { var source = new HighlightSource(found); source.Completion = Task.Run(() => source.Poll(address)); return source; }
        void Report(string events) { if (cancel.IsCancellationRequested || (connected && events.Length == 0)) return; connected = true; found(events); }
        async Task Accept(string token, bool dota)
        {
            while (!cancel.IsCancellationRequested)
            {
                try { using (var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false)) using (new Timer(state => client.Close(), null, 2000, Timeout.Infinite)) await Serve(client.GetStream(), token, dota).ConfigureAwait(false); }
                catch (Exception error) { if (!(error is IOException || error is SocketException || error is ObjectDisposedException || error is InvalidOperationException || error is ArgumentException)) throw; }
            }
        }
        async Task Serve(NetworkStream stream, string token, bool dota)
        {
            var buffer = new byte[8192]; int held = 0, end = -1, length;
            while (end < 0)
            {
                if (held == buffer.Length) return; int read = await stream.ReadAsync(buffer, held, buffer.Length - held).ConfigureAwait(false); if (read == 0) return; held += read;
                end = Encoding.ASCII.GetString(buffer, 0, held).IndexOf("\r\n\r\n", StringComparison.Ordinal);
            }
            var lines = Encoding.ASCII.GetString(buffer, 0, end).Split(new[] { "\r\n" }, StringSplitOptions.None); Func<string, string> header = name => lines.Skip(1).Where(line => line.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase)).Select(line => line.Substring(name.Length + 1).Trim()).FirstOrDefault();
            if (!lines[0].StartsWith("POST ", StringComparison.Ordinal) || !int.TryParse(header("Content-Length"), NumberStyles.None, CultureInfo.InvariantCulture, out length) || length > MaximumBody) { await Reply(stream, "400 Bad Request").ConfigureAwait(false); return; }
            if (string.Equals(header("Expect"), "100-continue", StringComparison.OrdinalIgnoreCase)) { var go = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n"); await stream.WriteAsync(go, 0, go.Length).ConfigureAwait(false); }
            var body = new byte[length]; int count = Math.Min(length, held - end - 4); Buffer.BlockCopy(buffer, end + 4, body, 0, count);
            while (count < length) { int read = await stream.ReadAsync(body, count, length - count).ConfigureAwait(false); if (read == 0) return; count += read; }
            string events; try { events = GameState.Read(Encoding.UTF8.GetString(body), token, dota, score); } catch (ArgumentException) { events = null; } catch (InvalidOperationException) { events = null; }
            if (events != null) Report(events); await Reply(stream, events == null ? "403 Forbidden" : "200 OK").ConfigureAwait(false);
        }
        static Task Reply(NetworkStream stream, string status) { var bytes = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); return stream.WriteAsync(bytes, 0, bytes.Length); }
        async Task Poll(string address)
        {
            var parser = new JavaScriptSerializer(); string name = null;
            while (!cancel.IsCancellationRequested)
            {
                int wait = 1000;
                try
                {
                    if (name == null) name = parser.DeserializeObject(await Fetch(address + "activeplayername").ConfigureAwait(false)) as string;
                    if (string.IsNullOrEmpty(name)) { name = null; wait = 5000; }
                    else { int kills, deaths, assists; if (GameState.Score(parser.DeserializeObject(await Fetch(address + "playerscores?riotId=" + Uri.EscapeDataString(name)).ConfigureAwait(false)), out kills, out deaths, out assists)) Report(score.Update(kills, deaths, assists)); }
                }
                catch (Exception error) { if (!(error is WebException || error is IOException || error is ArgumentException || error is InvalidOperationException)) throw; name = null; wait = 5000; }
                try { await Task.Delay(wait, cancel.Token).ConfigureAwait(false); } catch (OperationCanceledException) { }
            }
        }
        async Task<string> Fetch(string address)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; var request = (HttpWebRequest)WebRequest.Create(address); request.Proxy = null; request.ServerCertificateValidationCallback = (sender, certificate, chain, errors) => true;
            using (cancel.Token.Register(request.Abort)) using (new Timer(state => request.Abort(), null, 3000, Timeout.Infinite))
            using (var response = await request.GetResponseAsync().ConfigureAwait(false)) using (var stream = response.GetResponseStream()) using (var memory = new MemoryStream())
            {
                var block = new byte[4096]; int read; while ((read = await stream.ReadAsync(block, 0, block.Length).ConfigureAwait(false)) > 0) { if (memory.Length + read > MaximumBody) throw new IOException(); memory.Write(block, 0, read); }
                return Encoding.UTF8.GetString(memory.ToArray());
            }
        }
        public void Dispose() { if (cancel.IsCancellationRequested) return; cancel.Cancel(); if (listener != null) listener.Stop(); }
    }
}
