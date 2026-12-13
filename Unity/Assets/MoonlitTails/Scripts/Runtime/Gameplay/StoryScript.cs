using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MoonlitTails.Drinks;
using UnityEngine;

namespace MoonlitTails.Gameplay
{
    /// <summary>One drink a customer asks for on a visit, and what they say after it.</summary>
    public sealed class StoryOption
    {
        /// <summary>The answer it stands for on a choice visit (Bitter, Sweet, Sour…), or null on a plain visit.</summary>
        public string Label;
        public DrinkRecipe Recipe;
        public string After;
    }

    /// <summary>One visit in a character's script.</summary>
    public sealed class StoryVisit
    {
        public int Number;
        public string Before;
        /// <summary>The drinks they ask for. One = a plain order; two or more = a choice; none = their usual drink.</summary>
        public readonly List<StoryOption> Options = new List<StoryOption>();
        public string Gift;
        public int GiftPrice;
        public string GiftBought;
        public string GiftDeclined;
        /// <summary>Which gift model to show (a key from <see cref="GiftModels.Keys"/>), or null to pick it from the gift's name.</summary>
        public string GiftModel;
        /// <summary>Said after their drink on the gift visit, if they got the gift (and, with <see cref="ClosingIf"/>, gave that answer earlier).</summary>
        public string Closing;
        public string ClosingIf;
        /// <summary>Characters who come in with them on this visit and stand at the bar without ordering ("Comes in with").</summary>
        public readonly List<string> Companions = new List<string>();
        public bool HasGift => !string.IsNullOrEmpty(Gift);
        public bool IsChoice => Options.Count > 1;
    }

    /// <summary>
    /// A character's story, read from a Markdown file in <c>Resources/Story/</c> (one file per character, see
    /// Docs/Characters/STORY_FORMAT.md). Each "appearance" line in the Character section says on which day and in which
    /// place in that day's queue they come in; the Nth appearance plays "## Visit N". Lines can hold mood tags
    /// ("[shy]", "[sad]"…) anywhere, and "(player)" is replaced by what the bar calls the player.
    /// </summary>
    public sealed class StoryScript
    {
        public string Name;
        public string Source;
        public string Premise;
        public DrinkRecipe Usual;
        /// <summary>(day, place in that day's queue, turn among those who share the place: 1 = served first, 0 = not said), in the order the file lists them.</summary>
        public readonly List<(int day, int place, int turn)> Appearances = new List<(int, int, int)>();
        public readonly List<StoryVisit> Visits = new List<StoryVisit>();
        /// <summary>What they say about a drink with 1 mistake, 2 mistakes, and one they won't take. Null where not written.</summary>
        public readonly string[] Mistakes = new string[3];
        /// <summary>What they say when handed a gift that isn't theirs ("Wrong gift", in a visit or Others), or null.</summary>
        public string WrongGift;

        /// <summary>The visit with the gift in it, or null.</summary>
        public StoryVisit GiftVisit => Visits.FirstOrDefault(v => v.HasGift);

        static readonly Regex Bullet = new Regex(@"^\s*[-*]\s*\*\*(.+?):?\*\*:?\s*(.*)$");
        static readonly Regex Appearance = new Regex(@"Day\s*(\d+)\s*-\s*(\d+)", RegexOptions.IgnoreCase);
        static readonly Regex VisitHeading = new Regex(@"^##\s*Visit\s*(\d+)", RegexOptions.IgnoreCase);
        static readonly Regex Request = new Regex(@"^drink request\s*(\d*)\s*(?:\((.+)\))?$", RegexOptions.IgnoreCase);
        static readonly Regex After = new Regex(@"^dialogue after the drink\s*(\d*)$", RegexOptions.IgnoreCase);
        static readonly Regex Closing = new Regex(@"^closing dialogue\s*(?:\((.+)\))?$", RegexOptions.IgnoreCase);
        static readonly Regex Brackets = new Regex(@"\([^)]*\)");
        static readonly Regex FirstNumber = new Regex(@"\d+");
        static readonly Regex Turn = new Regex(@"served\s+(first|second|third|fourth|1st|2nd|3rd|4th)", RegexOptions.IgnoreCase);
        static readonly Regex NameList = new Regex(@"\s*(?:,|\band\b|&)\s*", RegexOptions.IgnoreCase);

        /// <summary>Every story file in Resources/Story, read and checked. Problems found go to <paramref name="problems"/>.</summary>
        public static List<StoryScript> LoadAll(List<string> problems)
        {
            var list = new List<StoryScript>();
            foreach (var file in Resources.LoadAll<TextAsset>("Story").OrderBy(t => t.name))
            {
                var s = Parse(file.text, file.name, problems);
                if (s != null) list.Add(s);
            }
            return list;
        }

        /// <summary>Reads one story file. Null if it has no name.</summary>
        public static StoryScript Parse(string text, string source, List<string> problems)
        {
            var s = new StoryScript { Source = source };
            string section = "";
            StoryVisit visit = null;
            var requests = new Dictionary<int, StoryOption>();
            void Problem(string what) => problems?.Add($"{source}: {what}");

            foreach (var raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("#"))
                {
                    var vm = VisitHeading.Match(line);
                    if (vm.Success)
                    {
                        section = "visit";
                        visit = new StoryVisit { Number = int.Parse(vm.Groups[1].Value) };
                        s.Visits.Add(visit);
                        requests.Clear();
                    }
                    else if (line.IndexOf("character", StringComparison.OrdinalIgnoreCase) >= 0) section = "character";
                    else if (line.IndexOf("others", StringComparison.OrdinalIgnoreCase) >= 0) section = "others";
                    else section = "";
                    continue;
                }
                var m = Bullet.Match(line);
                if (!m.Success) continue;
                string keyRaw = Regex.Replace(m.Groups[1].Value.Trim(), @"\s+", " ");   // keeps the case of "(Sweet)"
                string key = keyRaw.ToLowerInvariant();
                string value = Clean(m.Groups[2].Value);

                if (section == "character")
                {
                    if (key == "name") s.Name = value;
                    else if (key.Contains("premise")) s.Premise = value;
                    else if (key.Contains("usual")) { s.Usual = FindRecipe(value); if (s.Usual == null) Problem($"no drink called \"{value}\" (usual drink)"); }
                    else if (key.Contains("appearance"))
                    {
                        var am = Appearance.Match(value);
                        if (am.Success)
                        {
                            var tm = Turn.Match(value);
                            int turn = !tm.Success ? 0 : tm.Groups[1].Value.ToLowerInvariant() switch
                            {
                                "first" or "1st" => 1, "second" or "2nd" => 2, "third" or "3rd" => 3, _ => 4,
                            };
                            s.Appearances.Add((int.Parse(am.Groups[1].Value), int.Parse(am.Groups[2].Value), turn));
                        }
                        else Problem($"can't read the day in \"{value}\" (write it like Day 2 - 3rd)");
                    }
                }
                else if (section == "visit" && visit != null)
                {
                    Match r;
                    if (key.StartsWith("dialogue before")) visit.Before = value;
                    else if (key.StartsWith("wrong gift")) s.WrongGift = value;
                    else if (key.StartsWith("gift model")) visit.GiftModel = value.Trim().ToLowerInvariant();
                    else if ((r = Request.Match(keyRaw)).Success)
                    {
                        string name = Brackets.Replace(value, "").Trim();
                        var recipe = FindRecipe(name);
                        if (recipe == null) { Problem($"Visit {visit.Number}: no drink called \"{name}\""); continue; }
                        var o = Option(visit, requests, r.Groups[1].Value);
                        o.Recipe = recipe;
                        if (r.Groups[2].Success) o.Label = r.Groups[2].Value.Trim();
                    }
                    else if ((r = After.Match(keyRaw)).Success) Option(visit, requests, r.Groups[1].Value).After = value;
                    else if (key.StartsWith("gift they would like") || key == "gift") visit.Gift = GiftName(value);
                    else if (key.StartsWith("gift price"))
                    {
                        var n = FirstNumber.Match(value);
                        if (n.Success) visit.GiftPrice = int.Parse(n.Value); else Problem($"Visit {visit.Number}: no number in the gift price");
                    }
                    else if (key.StartsWith("comes in with"))
                        visit.Companions.AddRange(NameList.Split(Brackets.Replace(value, "")).Select(n => n.Trim()).Where(n => n.Length > 0));
                    else if (key.Contains("buys")) visit.GiftBought = value;
                    else if (key.Contains("declines") || key.Contains("cannot afford")) visit.GiftDeclined = value;
                    else if ((r = Closing.Match(keyRaw)).Success)
                    {
                        visit.Closing = value;
                        if (r.Groups[1].Success) visit.ClosingIf = r.Groups[1].Value.Trim();
                    }
                }
                else if (section == "others")
                {
                    if (key.Contains("1 mistake")) s.Mistakes[0] = value;
                    else if (key.Contains("2 mistake")) s.Mistakes[1] = value;
                    else if (key.Contains("too many")) s.Mistakes[2] = value;
                    else if (key.StartsWith("wrong gift")) s.WrongGift = value;
                }
            }

            if (string.IsNullOrEmpty(s.Name)) { Problem("no Name in the Character section"); return null; }
            s.Visits.Sort((a, b) => a.Number.CompareTo(b.Number));
            foreach (var v in s.Visits)
            {
                v.Options.RemoveAll(o => o.Recipe == null);
                if (v.Options.Count == 0 && s.Usual == null) Problem($"Visit {v.Number} has no drink and there's no usual drink");
                if (v.HasGift && v.GiftPrice <= 0) Problem($"Visit {v.Number}: the gift has no price");
            }
            if (s.Appearances.Count != s.Visits.Count)
                Problem($"{s.Appearances.Count} appearances but {s.Visits.Count} visits: only the first {Math.Min(s.Appearances.Count, s.Visits.Count)} play");
            return s;
        }

        static StoryOption Option(StoryVisit visit, Dictionary<int, StoryOption> byNumber, string number)
        {
            int n = string.IsNullOrEmpty(number) ? 1 : int.Parse(number);
            if (!byNumber.TryGetValue(n, out var o))
            {
                byNumber[n] = o = new StoryOption();
                visit.Options.Add(o);
            }
            return o;
        }

        public static DrinkRecipe FindRecipe(string name)
            => string.IsNullOrWhiteSpace(name) ? null
             : Recipes.All.FirstOrDefault(r => string.Equals(r.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>A value without the quote marks writers sometimes put round it.</summary>
        static string Clean(string v) => v.Trim().Trim('"', '“', '”').Trim();

        /// <summary>"A pack of marshmallows" → "Pack of marshmallows".</summary>
        static string GiftName(string v)
        {
            v = Brackets.Replace(v, "").Trim();
            foreach (var a in new[] { "a ", "an ", "the " })
                if (v.StartsWith(a, StringComparison.OrdinalIgnoreCase) && v.Length > a.Length) { v = v.Substring(a.Length); break; }
            return v.Length > 0 ? char.ToUpperInvariant(v[0]) + v.Substring(1) : v;
        }
    }

    /// <summary>
    /// Who comes in on which day, built from every script's appearances. Each day's queue is sorted by place; characters
    /// with the same place come in together and sit side by side (at most <see cref="MaxTogether"/>, counting anyone who
    /// only comes in with them), in the order their "served first / second…" notes say (else by file name).
    /// </summary>
    public sealed class StorySchedule
    {
        public const int MaxTogether = 3;

        public sealed class Entry
        {
            public StoryScript Script;
            /// <summary>Index into the script's <see cref="StoryScript.Visits"/>.</summary>
            public int Visit;
            public StoryVisit Data => Script.Visits[Visit];
        }

        /// <summary>Day (from 0) → the groups that come in, in order → who is in each group.</summary>
        public readonly List<List<List<Entry>>> Days = new List<List<List<Entry>>>();

        public static StorySchedule Build(IEnumerable<StoryScript> scripts, List<string> problems)
        {
            var all = new List<(int day, int place, int turn, Entry e)>();
            foreach (var s in scripts)
                for (int i = 0; i < Math.Min(s.Appearances.Count, s.Visits.Count); i++)
                    all.Add((s.Appearances[i].day, s.Appearances[i].place, s.Appearances[i].turn, new Entry { Script = s, Visit = i }));

            var schedule = new StorySchedule();
            if (all.Count == 0) return schedule;
            int lastDay = all.Max(a => a.day);
            for (int d = 1; d <= lastDay; d++)
            {
                var groups = new List<List<Entry>>();
                foreach (var place in all.Where(a => a.day == d).GroupBy(a => a.place).OrderBy(g => g.Key))
                {
                    var together = place.OrderBy(a => a.turn == 0 ? int.MaxValue : a.turn).Select(a => a.e).ToList();   // stable: file order otherwise
                    if (together.Count > MaxTogether)
                        problems?.Add($"Day {d}, place {place.Key}: {together.Count} characters at once; only {MaxTogether} fit side by side, so the rest come in after");
                    else if (together.Count + together.Sum(e => e.Data.Companions.Count) > MaxTogether)
                        problems?.Add($"Day {d}, place {place.Key}: with the people who only come in with them that's more than {MaxTogether}; the extra ones stay out");
                    for (int i = 0; i < together.Count; i += MaxTogether)
                        groups.Add(together.Skip(i).Take(MaxTogether).ToList());
                }
                schedule.Days.Add(groups);
            }
            return schedule;
        }
    }
}
