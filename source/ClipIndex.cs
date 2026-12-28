using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace ReplayLite
{
    sealed class ClipRecord { public string Path, Game = ""; public long Length; public int Kills; public bool Owned, Favorite; public DateTime Saved; }
    sealed class ClipIndex
    {
        const int MaximumRecords = 20000;
        readonly string file; readonly object gate = new object();
        Dictionary<string, ClipRecord> records;
        public ClipIndex(string file) { this.file = file; }
        Dictionary<string, ClipRecord> Records
        {
            get
            {
                if (records != null) return records;
                var loaded = new Dictionary<string, ClipRecord>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(file)) foreach (string line in File.ReadAllLines(file, Encoding.UTF8))
                {
                    var p = line.Split('\t'); long length, ticks; int kills = 0; if (p.Length < 6 || p.Length > 7 || (p.Length == 7 && !int.TryParse(p[6], NumberStyles.None, CultureInfo.InvariantCulture, out kills)) || p[0].Length == 0 || !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out length) || !long.TryParse(p[2], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) || ticks > DateTime.MaxValue.Ticks) continue;
                    loaded[p[0]] = new ClipRecord { Path = p[0], Length = length, Saved = new DateTime(ticks, DateTimeKind.Utc), Owned = p[3] == "1", Favorite = p[4] == "1", Game = p[5], Kills = kills };
                }
                return records = loaded;
            }
        }
        void Store()
        {
            foreach (var record in records.Values.Where(Missing).ToArray()) records.Remove(record.Path);
            if (records.Count > MaximumRecords) foreach (var record in records.Values.Where(item => !item.Favorite).OrderBy(item => item.Saved).Take(records.Count - MaximumRecords).ToArray()) records.Remove(record.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)); string pending = file + ".new";
            File.WriteAllLines(pending, records.Values.Select(item => string.Join("\t", new[] { item.Path, item.Length.ToString(CultureInfo.InvariantCulture), item.Saved.Ticks.ToString(CultureInfo.InvariantCulture), item.Owned ? "1" : "0", item.Favorite ? "1" : "0", item.Game, item.Kills.ToString(CultureInfo.InvariantCulture) })), Encoding.UTF8);
            if (File.Exists(file)) File.Replace(pending, file, null); else File.Move(pending, file);
        }
        static bool Missing(ClipRecord record) { return !File.Exists(record.Path) && Directory.Exists(Path.GetDirectoryName(record.Path)); }
        static string Flat(string text) { return (text ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
        public void Register(string path, string game, int kills = 0)
        {
            lock (gate) { path = Path.GetFullPath(path); Records[path] = new ClipRecord { Path = path, Length = new FileInfo(path).Length, Saved = DateTime.UtcNow, Owned = true, Game = Flat(game), Kills = kills }; Store(); }
        }
        public void Apply(IEnumerable<ClipEntry> clips)
        {
            lock (gate) foreach (var clip in clips) { ClipRecord record; bool known = Records.TryGetValue(Path.GetFullPath(clip.Path), out record) && record.Length == clip.Length; clip.Game = known ? record.Game : ""; clip.Kills = known ? record.Kills : 0; clip.Favorite = known && record.Favorite; }
        }
        public void SetFavorite(ClipEntry clip, bool favorite)
        {
            lock (gate)
            {
                string path = Path.GetFullPath(clip.Path); ClipRecord record; if (!Records.TryGetValue(path, out record) || record.Length != clip.Length) Records[path] = record = new ClipRecord { Path = path, Length = clip.Length, Saved = clip.Modified };
                bool previous = record.Favorite; record.Favorite = favorite; try { Store(); } catch { record.Favorite = previous; throw; } clip.Favorite = favorite;
            }
        }
        public string Rename(ClipEntry clip, string name)
        {
            if (!Settings.ValidFileStem(name)) throw new ArgumentException(L.T("Недопустимое имя файла."));
            string target = Path.Combine(Path.GetDirectoryName(clip.Path), name + Path.GetExtension(clip.Path));
            if (string.Equals(target, clip.Path, StringComparison.Ordinal)) return target;
            lock (gate)
            {
                string path = Path.GetFullPath(clip.Path), moved = Path.GetFullPath(target); ClipRecord record; bool known = Records.TryGetValue(path, out record) && record.Length == clip.Length;
                if (File.Exists(target) && !string.Equals(target, clip.Path, StringComparison.OrdinalIgnoreCase)) throw new IOException(L.T("Файл с таким именем уже есть."));
                File.Move(clip.Path, target);
                if (known) { records.Remove(path); record.Path = moved; records[moved] = record; Store(); }
            }
            return target;
        }
        public List<string> Enforce(long limit, string keep)
        {
            var removed = new List<string>();
            lock (gate)
            {
                var owned = Records.Values.Where(item => item.Owned && Matches(item)).OrderBy(item => item.Saved).ToList(); long total = owned.Sum(item => item.Length);
                foreach (var record in owned)
                {
                    if (total <= limit) break;
                    if (record.Favorite || string.Equals(record.Path, keep, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(record.Path); records.Remove(record.Path); total -= record.Length; removed.Add(record.Path); }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
                }
                if (removed.Count > 0) Store();
            }
            return removed;
        }
        static bool Matches(ClipRecord record)
        {
            string extension = Path.GetExtension(record.Path); if (!extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".mkv", StringComparison.OrdinalIgnoreCase)) return false;
            try { var info = new FileInfo(record.Path); return info.Exists && info.Length == record.Length && (info.Attributes & FileAttributes.ReparsePoint) == 0; }
            catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
        }
    }
}
