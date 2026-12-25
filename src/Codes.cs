// Finding codes: downloads the public community lists, merges them, and remembers what was already entered.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ShiftKey
{
    public class Named
    {
        public readonly string Id, Name;
        public Named(string id, string name) { Id = id; Name = name; }
        public override string ToString() { return Name; }
    }

    public static class Catalog
    {
        public static readonly Named[] Games =
        {
            new Named("oak2", "Borderlands 4"),
            new Named("oak", "Borderlands 3"),
            new Named("willow2", "Borderlands 2"),
            new Named("cork", "Borderlands: The Pre-Sequel"),
            new Named("mopane", "Borderlands: Game of the Year"),
            new Named("daffodil", "Tiny Tina's Wonderlands"),
            new Named("cypress2", "New Tales from the Borderlands"),
            new Named("swan", "Godfall")
        };

        public static readonly Named[] Platforms =
        {
            new Named("steam", "Steam"),
            new Named("epic", "Epic Games"),
            new Named("psn", "PlayStation"),
            new Named("xboxlive", "Xbox"),
            new Named("nintendo", "Nintendo Switch")
        };

        // Where each PC game keeps its code box. New Tales has none, so its codes only work on the website.
        public static string MenuOf(string game)
        {
            switch (game)
            {
                case "oak2": return "SHiFT > Rewards, from the main or pause menu";
                case "oak": return "Social menu > SHiFT tab";
                case "willow2": return "main menu > Extras > SHiFT Codes > SHiFT Code";
                case "cork": return "main menu > Extras > SHiFT > SHiFT Codes";
                case "mopane": return "main menu > Extras > SHiFT";
                case "daffodil": return "load a character, then Social menu > SHiFT tab";
                case "swan": return "pause menu > Redeem SHiFT Code";
                default: return null;
            }
        }

        public static string NameOf(Named[] list, string id)
        {
            var hit = list.FirstOrDefault(n => n.Id == id);
            return hit == null ? id : hit.Name;
        }

        public static IEnumerable<string> GameIds(string text)
        {
            var t = (text ?? "").ToLowerInvariant();
            if (t.Contains("wonderlands")) { yield return "daffodil"; yield break; }
            if (t.Contains("pre-sequel")) { yield return "cork"; yield break; }
            if (t.Contains("new tales")) { yield return "cypress2"; yield break; }
            if (t.Contains("godfall")) { yield return "swan"; yield break; }
            if (!t.Contains("borderlands")) yield break;
            var numbered = false;
            if (t.Contains("4")) { numbered = true; yield return "oak2"; }
            if (t.Contains("3")) { numbered = true; yield return "oak"; }
            if (t.Contains("2")) { numbered = true; yield return "willow2"; }
            if (!numbered) yield return "mopane";
        }

        // Returns null when a code works on every platform.
        public static string PlatformId(string text)
        {
            var t = (text ?? "").ToLowerInvariant();
            if (t.Contains("playstation") || t.Contains("psn")) return "psn";
            if (t.Contains("xbox")) return "xboxlive";
            if (t.Contains("steam")) return "steam";
            if (t.Contains("epic")) return "epic";
            if (t.Contains("nintendo") || t.Contains("switch")) return "nintendo";
            return null;
        }
    }

    public class CodeEntry
    {
        public string Code;
        public string Reward = "";
        public DateTime? Added, Expires;
        public bool AnyPlatform, OnCurrentList;
        public readonly HashSet<string> Games = new HashSet<string>();
        public readonly HashSet<string> Platforms = new HashSet<string>();
        public readonly HashSet<string> Sources = new HashSet<string>();

        // A day of slack, because the lists give a date without a time zone.
        public bool IsExpired(DateTime now) { return Expires.HasValue && Expires.Value.AddDays(2) <= now; }

        // Old codes that only an archive mentions are nearly always dead.
        public bool IsStale(DateTime now)
        {
            return !OnCurrentList && !(Added.HasValue && Added.Value.AddDays(60) > now);
        }

        // Only codes from my-codes.txt can have no game. They are offered to every game.
        public bool IsFor(string game)
        {
            return Games.Count == 0 || (game == Settings.AllGames ? Games.Any(g => g != "other") : Games.Contains(game));
        }

        public bool Fits(string game, string platform) { return IsFor(game) && (AnyPlatform || Platforms.Contains(platform)); }
    }

    public class CodeList
    {
        public List<CodeEntry> Codes = new List<CodeEntry>();
        public List<string> Problems = new List<string>();
    }

    public static class CodeSource
    {
        class Source
        {
            public string Name, Url, Cache, DefaultGame;
            public bool Current;
        }

        static readonly Source[] Sources =
        {
            // Rebuilt several times a day from MentalMars' tables.
            new Source { Name = "MentalMars", Cache = "mentalmars.json", Current = true,
                Url = "https://raw.githubusercontent.com/ugoogalizer/autoshift-codes/main/shiftcodes.json" },
            // Orcicorn's archive, not updated since 2023.
            new Source { Name = "Orcicorn archive", Cache = "orcicorn.json",
                Url = "https://raw.githubusercontent.com/jauderho/shift-codes/main/orcicorn/shift-code/index.json" },
            // Borderlands 4 only. Carries no expiry dates. Kept last, see DefaultGame in Merge.
            new Source { Name = "Code Vault", Cache = "codevault.json", DefaultGame = "oak2",
                Url = "https://code-vault.celo.workers.dev/api/codes" }
        };

        static readonly Regex CodeShape = new Regex(@"\b(?:[A-Z0-9]{5}-){4}[A-Z0-9]{5}\b", RegexOptions.IgnoreCase);

        static string CachePath(Source source) { return Path.Combine(App.DataDir, source.Cache); }

        // When the main list was last downloaded, or null when it never was.
        public static DateTime? Updated
        {
            get { return File.Exists(CachePath(Sources[0])) ? File.GetLastWriteTime(CachePath(Sources[0])) : (DateTime?)null; }
        }

        // Reads the saved lists, or downloads them when asked to or when there is nothing saved yet.
        public static async Task<CodeList> Load(bool download, CancellationToken stop)
        {
            download |= Updated == null;
            var result = new CodeList();
            var merged = new Dictionary<string, CodeEntry>();
            using (var http = new HttpClient())
            {
                http.Timeout = TimeSpan.FromSeconds(20);
                http.DefaultRequestHeaders.UserAgent.ParseAdd(App.UserAgent);
                foreach (var source in Sources)
                {
                    var cache = CachePath(source);
                    if (!download)
                    {
                        try { if (File.Exists(cache)) Merge(merged, File.ReadAllText(cache), source); }
                        catch (Exception e) { App.Log(source.Name + ", saved copy: " + e.Message); }
                        continue;
                    }
                    try
                    {
                        string json;
                        using (var reply = await http.GetAsync(App.SourceUrl(source.Url, source.Cache), stop))
                        {
                            reply.EnsureSuccessStatusCode();
                            json = await reply.Content.ReadAsStringAsync();
                        }
                        Merge(merged, json, source);
                        App.WriteText(cache, json);
                    }
                    catch (Exception e)
                    {
                        if (stop.IsCancellationRequested) throw;
                        var saved = false;
                        if (File.Exists(cache))
                        {
                            try { Merge(merged, File.ReadAllText(cache), source); saved = true; }
                            catch (Exception) { }
                        }
                        result.Problems.Add(source.Name + (saved ? " unreachable, using the saved copy" : " unreachable"));
                        App.Log(source.Name + ": " + e.Message);
                    }
                }
            }
            AddOwn(merged);
            result.Codes = merged.Values.OrderByDescending(c => c.Added ?? DateTime.MinValue).ToList();
            return result;
        }

        static void Merge(Dictionary<string, CodeEntry> merged, string json, Source source)
        {
            var parser = new JavaScriptSerializer { MaxJsonLength = 50 * 1024 * 1024 };
            var root = parser.DeserializeObject(json);
            var list = root as object[];
            var holder = (list != null && list.Length > 0 ? list[0] : root) as Dictionary<string, object>;
            if (holder == null) throw new FormatException("unexpected list format");
            object rows;
            if (!holder.TryGetValue("codes", out rows) && !holder.TryGetValue("data", out rows))
                throw new FormatException("no codes in the list");

            foreach (var item in (object[])rows)
            {
                var row = item as Dictionary<string, object>;
                if (row == null) continue;
                var match = CodeShape.Match(Text(row, "code"));
                if (!match.Success) continue;

                var entry = Entry(merged, match.Value);
                foreach (var g in Catalog.GameIds(Text(row, "game"))) entry.Games.Add(g);
                // This source names no game, so believe the others where they know the code.
                if (source.DefaultGame != null && entry.Games.Count == 0) entry.Games.Add(source.DefaultGame);
                // An unsupported game: keep it on the list, but never submit it as if it were for any game.
                if (Text(row, "game") != "" && entry.Games.Count == 0) entry.Games.Add("other");
                var platform = Catalog.PlatformId(Text(row, "platform"));
                if (platform == null) entry.AnyPlatform = true; else entry.Platforms.Add(platform);
                // The list drops line breaks, which leaves "Weapon SkinElectric Etch".
                if (entry.Reward == "") entry.Reward = Regex.Replace(Text(row, "reward"), "([a-z]{2})([A-Z])", "$1 $2");
                var added = ParseDate(Text(row, "archived") + Text(row, "created_at"));
                if (added.HasValue && !(entry.Added < added)) entry.Added = added;
                var expires = ParseDate(Text(row, "expires"));
                if (expires.HasValue && !(entry.Expires > expires)) entry.Expires = expires;
                if (source.Current) entry.OnCurrentList = true;
                entry.Sources.Add(source.Name);
            }
        }

        static void AddOwn(Dictionary<string, CodeEntry> merged)
        {
            var file = Path.Combine(App.AppDir, "my-codes.txt");
            if (!File.Exists(file)) return;
            foreach (Match match in CodeShape.Matches(File.ReadAllText(file)))
            {
                var known = merged.ContainsKey(match.Value.ToUpperInvariant());
                var entry = Entry(merged, match.Value);
                entry.OnCurrentList = true;
                entry.Sources.Add("my-codes.txt");
                if (known) continue;
                entry.AnyPlatform = true;
                entry.Added = DateTime.UtcNow.Date;
            }
        }

        static CodeEntry Entry(Dictionary<string, CodeEntry> merged, string code)
        {
            code = code.ToUpperInvariant();
            CodeEntry entry;
            if (!merged.TryGetValue(code, out entry)) merged[code] = entry = new CodeEntry { Code = code };
            return entry;
        }

        static string Text(Dictionary<string, object> row, string key)
        {
            object value;
            return row.TryGetValue(key, out value) && value != null ? value.ToString().Trim() : "";
        }

        // Understands "2026-12-24 ...", "Dec 29, 2026" and "28 Apr 2023 ...". Anything else is unknown.
        public static DateTime? ParseDate(string text)
        {
            var m = Regex.Match(text, @"^(\d{4}-\d\d-\d\d)|^([A-Z][a-z]{2})[a-z]* (\d{1,2}), (\d{4})|^(\d{1,2}) ([A-Z][a-z]{2})[a-z]* (\d{4})");
            if (!m.Success) return null;
            string normal;
            if (m.Groups[1].Success) normal = m.Groups[1].Value;
            else if (m.Groups[2].Success) normal = m.Groups[4].Value + "-" + m.Groups[2].Value + "-" + m.Groups[3].Value;
            else normal = m.Groups[7].Value + "-" + m.Groups[6].Value + "-" + m.Groups[5].Value;
            DateTime date;
            var ok = DateTime.TryParseExact(normal, new[] { "yyyy-MM-dd", "yyyy-MMM-d" }, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out date);
            return ok ? date : (DateTime?)null;
        }

        public static void WriteCsv(CodeList list, History history)
        {
            var now = DateTime.UtcNow;
            var text = new StringBuilder("Code,Games,Platforms,Reward,First seen,Expires,State,Entered,Source\r\n");
            foreach (var c in list.Codes)
            {
                var state = c.IsExpired(now) ? "Expired" : c.IsStale(now) ? "Old, probably expired" : "Current";
                var cells = new[]
                {
                    c.Code,
                    string.Join("; ", c.Games.Select(g => Catalog.NameOf(Catalog.Games, g))),
                    c.AnyPlatform ? "Any" : string.Join("; ", c.Platforms.Select(p => Catalog.NameOf(Catalog.Platforms, p))),
                    c.Reward,
                    c.Added.HasValue ? c.Added.Value.ToString("yyyy-MM-dd") : "",
                    c.Expires.HasValue ? c.Expires.Value.ToString("yyyy-MM-dd") : "Unknown",
                    state,
                    history.Describe(c.Code),
                    string.Join("; ", c.Sources)
                };
                text.Append(string.Join(",", cells.Select(Cell))).Append("\r\n");
            }
            File.WriteAllText(App.CsvPath, text.ToString(), new UTF8Encoding(true));
        }

        static string Cell(string value)
        {
            // The lists are other people's text, so stop Excel from reading a cell as a formula.
            if (value.Length > 0 && "=+-@".IndexOf(value[0]) >= 0) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }

    public class UsedCode
    {
        public string Code, Game, Platform, Day, Reward, Result = "";
        public override string ToString()
        {
            return Code + "   " + Catalog.NameOf(Catalog.Games, Game) + ", " + Catalog.NameOf(Catalog.Platforms, Platform)
                + "   " + Day + (Result == "" ? "" : "   " + Result) + (Reward == "" ? "" : "   " + Reward);
        }
    }

    // The codes already entered, one per line: code|game|platform|day|reward|result. Older versions left out the result.
    // SHiFT accepts a code once for each game it covers, so every game and platform is remembered separately.
    public class History
    {
        static string FilePath { get { return Path.Combine(App.DataDir, "used.txt"); } }
        readonly List<UsedCode> used = new List<UsedCode>();

        public History()
        {
            if (!File.Exists(FilePath)) return;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var p = line.Split(new[] { '|' }, 5);
                if (p.Length != 5) continue;
                var result = ShiftKey.Result.All.FirstOrDefault(r => p[4].EndsWith("|" + r)) ?? "";
                var reward = result == "" ? p[4].TrimEnd('|') : p[4].Substring(0, p[4].Length - result.Length - 1);
                used.Add(new UsedCode { Code = p[0], Game = p[1], Platform = p[2], Day = p[3], Reward = reward, Result = result });
            }
        }

        // Newest first.
        public List<UsedCode> All { get { return Enumerable.Reverse(used).ToList(); } }

        public bool Has(string code, string game, string platform)
        {
            return used.Any(u => u.Code == code && u.Game == game && u.Platform == platform);
        }

        public void Add(string code, string game, string platform, string reward, string result)
        {
            if (Has(code, game, platform)) return;
            used.Add(new UsedCode { Code = code, Game = game, Platform = platform, Day = DateTime.Now.ToString("yyyy-MM-dd"),
                Reward = Regex.Replace(reward, @"\s+", " "), Result = result });
            Save();
        }

        public void Mark(string code, string game, string platform, string result)
        {
            foreach (var u in used.Where(u => u.Code == code && u.Game == game && u.Platform == platform)) u.Result = result;
            Save();
        }

        public void Remove(Func<UsedCode, bool> which) { used.RemoveAll(u => which(u)); Save(); }

        public string Describe(string code)
        {
            return string.Join("; ", used.Where(u => u.Code == code).Select(u => Catalog.NameOf(Catalog.Games, u.Game) + ", "
                + Catalog.NameOf(Catalog.Platforms, u.Platform) + " " + u.Day
                + (u.Result == "" ? "" : " " + u.Result)));
        }

        void Save()
        {
            App.WriteText(FilePath, string.Concat(used.Select(u => string.Join("|", u.Code, u.Game, u.Platform, u.Day, u.Reward, u.Result) + "\n")));
        }
    }
}
