using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ReplayLite
{
    static class HighlightConfig
    {
        internal const int Port = 27931; internal const string FileName = "gamestate_integration_replaylite.cfg";
        internal static string Kind(string executable)
        {
            if (string.IsNullOrEmpty(executable)) return null; string file = executable.Substring(executable.LastIndexOfAny(new[] { '\\', '/' }) + 1).ToLowerInvariant();
            return file == "cs2.exe" ? "cs2" : file == "dota2.exe" ? "dota" : file == "league of legends.exe" ? "lol" : null;
        }
        static string Target(string game, bool dota)
        {
            string root = Path.Combine(game, dota ? "dota" : "csgo", "cfg"); if (!Directory.Exists(root)) return null;
            return Path.Combine(dota ? Path.Combine(root, "gamestate_integration") : root, FileName);
        }
        internal static string FileFor(string executable)
        { string game = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(executable))); return string.IsNullOrEmpty(game) ? null : Target(game, Kind(executable) == "dota"); }
        internal static List<string> Libraries()
        {
            string steam; using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")) steam = key == null ? null : key.GetValue("SteamPath") as string;
            return string.IsNullOrEmpty(steam) ? new List<string>() : Libraries(steam.Replace('/', Path.DirectorySeparatorChar));
        }
        internal static List<string> Libraries(string steam)
        {
            var found = new List<string> { steam }; string list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (File.Exists(list)) foreach (Match match in Regex.Matches(File.ReadAllText(list), "\"path\"\\s+\"([^\"]+)\"")) found.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
            return found.Where(path => path.IndexOfAny(Path.GetInvalidPathChars()) < 0).Select(path => path.TrimEnd('\\', '/')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        static IEnumerable<KeyValuePair<string, bool>> Files(IEnumerable<string> libraries)
        {
            foreach (string library in libraries) foreach (bool dota in new[] { false, true })
            { string file = Target(Path.Combine(library, "steamapps", "common", dota ? "dota 2 beta" : "Counter-Strike Global Offensive", "game"), dota); if (file != null) yield return new KeyValuePair<string, bool>(file, dota); }
        }
        static string Content(bool dota, string token)
        {
            var data = dota ? new[] { "provider", "map", "player" } : new[] { "provider", "map", "player_id", "player_match_stats" };
            return "\"ReplayLite\"\n{\n    \"uri\" \"http://127.0.0.1:" + Port + "/\"\n    \"timeout\" \"2.0\"\n    \"buffer\" \"0.1\"\n    \"throttle\" \"0.2\"\n    \"heartbeat\" \"10.0\"\n    \"auth\"\n    {\n        \"token\" \"" + token + "\"\n    }\n    \"data\"\n    {\n" + string.Concat(data.Select(name => "        \"" + name + "\" \"1\"\n")) + "    }\n}\n";
        }
        internal static string Ensure(string file, bool dota)
        {
            if (File.Exists(file)) { string text = File.ReadAllText(file); var match = Regex.Match(text, "\"token\" \"([0-9a-f]{32})\""); if (match.Success && text == Content(dota, match.Groups[1].Value)) return match.Groups[1].Value; }
            string token = Guid.NewGuid().ToString("N"); Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, Content(dota, token), new UTF8Encoding(false)); return token;
        }
        internal static int Install(IEnumerable<string> libraries) { int count = 0; foreach (var file in Files(libraries)) { Ensure(file.Key, file.Value); count++; } return count; }
        internal static void Remove(IEnumerable<string> libraries) { foreach (var file in Files(libraries)) if (File.Exists(file.Key)) File.Delete(file.Key); }
    }
}
