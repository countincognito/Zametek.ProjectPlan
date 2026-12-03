using Shouldly;
using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;

namespace Zametek.ProjectPlan.CommandLine.Tests
{
    /// <summary>
    /// The roadmap (docs/ROADMAP.md) gives the order of the work, and each of its lines names one open entry of a TODO list by
    /// its number: docs/TODO.md (T001...) or src/Zametek.Graphs.Avalonia/TODO.md (G001...). The maintainer asked that a line of
    /// the roadmap leads to its entry, with no doubt. These tests fail when the three files do not agree.
    /// </summary>
    public class RoadmapTests
    {
        [Fact]
        public void Check_Given_TheFilesOfTheRepository_Then_TheyAgree()
        {
            IReadOnlyList<string> problems = RoadmapCheck.Check(
                [
                    new TodoList(@"docs/TODO.md", 'T', @"TODO.md", Read(@"docs/TODO.md")),
                    new TodoList(@"src/Zametek.Graphs.Avalonia/TODO.md", 'G', RoadmapCheck.GraphsLink, Read(@"src/Zametek.Graphs.Avalonia/TODO.md")),
                ],
                Read(@"docs/ROADMAP.md"));

            problems.ShouldBeEmpty(string.Join(Environment.NewLine, problems));
        }

        [Fact]
        public void Check_Given_SmallFilesThatAgree_Then_NoProblem()
        {
            Problems(s_Todo, s_Graphs, s_Roadmap).ShouldBeEmpty();
        }

        // Each case changes one of the three small files, and the check must find the fault.
        [Theory]
        [InlineData(@"todo", @"<a id=""t002""></a>**T002. Do the second thing**", @"**Do the second thing**", @"has no number")]
        [InlineData(@"todo", @"<a id=""t002""></a>**T002.", @"<a id=""g002""></a>**G002.", @"has no number")]
        [InlineData(@"todo", @"<a id=""t002""></a>**T002.", @"<a id=""t02""></a>**T02.", @"has no number")]
        [InlineData(@"todo", @"<a id=""t002""></a>**T002.", @"<a id=""t003""></a>**T003.", @"T003 is the number of more than one entry")]
        [InlineData(@"todo", @"<a id=""t002""></a>**T002.", @"<a id=""t001""></a>**T001.", @"T001 is the number of more than one entry")]
        [InlineData(@"todo", @"<a id=""t002""></a>", @"<a id=""t020""></a>", @"the anchor of T002")]
        [InlineData(@"todo", @"The next free number is T004.", @"The next free number is T003.", @"T003 is not below the next free number T003")]
        [InlineData(@"todo", @"The next free number is T004.", @"", @"no line ""The next free number is T000.""")]
        [InlineData(@"graphs", @"<a id=""g001""></a>", @"<a id=""g1""></a>", @"the anchor of G001")]
        [InlineData(@"roadmap", "- [T002](TODO.md#t002) Do the second thing.\n", @"", @"T002 is in no line of the roadmap")]
        [InlineData(@"roadmap", "- [T002](TODO.md#t002) Do the second thing.\n", "- [T002](TODO.md#t002) Do the second thing.\n- [T001](TODO.md#t001) Do the first thing.\n", @"T001 is not an open entry")]
        [InlineData(@"roadmap", @"(TODO.md#t002)", @"(../TODO.md#t002)", @"the link of T002")]
        [InlineData(@"roadmap", @"(TODO.md#t002)", @"(TODO.md#t020)", @"the link of T002")]
        [InlineData(@"roadmap", @"(../src/Zametek.Graphs.Avalonia/TODO.md#g001)", @"(TODO.md#g001)", @"the link of G001")]
        [InlineData(@"roadmap", @"Do the second thing.", @"Do the 2nd thing.", @"the title of T002")]
        [InlineData(@"roadmap", @"Do the second thing.", @"Do the second thing", @"the title of T002")]
        [InlineData(@"roadmap", @"Do the third thing (part b).", @"Do the third thing.", @"T003 is in 2 lines")]
        [InlineData(@"roadmap", @"Do the third thing (part b).", @"Do the third thing (part a).", @"T003 is in 2 lines")]
        [InlineData(@"roadmap", @"[T002](TODO.md#t002)", @"[T002] (TODO.md#t002)", @"cannot read the line")]
        public void Check_Given_AFault_Then_AProblem(string file, string oldText, string newText, string expected)
        {
            string todo = file == @"todo" ? Change(s_Todo, oldText, newText) : s_Todo;
            string graphs = file == @"graphs" ? Change(s_Graphs, oldText, newText) : s_Graphs;
            string roadmap = file == @"roadmap" ? Change(s_Roadmap, oldText, newText) : s_Roadmap;

            IReadOnlyList<string> problems = Problems(todo, graphs, roadmap);

            problems.ShouldContain(x => x.Contains(expected, StringComparison.Ordinal), string.Join(Environment.NewLine, problems));
        }

        private static readonly string s_Todo = string.Join("\n",
            @"# TODO",
            @"",
            @"The next free number is T004.",
            @"",
            @"- [ ] <a id=""t003""></a>**T003. Do the third thing** *(2026-12-03)*",
            @"",
            @"  Text of the entry.",
            @"",
            @"- [ ] <a id=""t002""></a>**T002. Do the second thing** *(2026-12-03)*",
            @"",
            @"## Declined entries",
            @"",
            @"- **T001. Do the first thing** *(declined on 2026-12-03)* A reason.",
            @"- **An entry from before the numbers** *(declined on 2026-11-12)* A reason.",
            @"");

        private static readonly string s_Graphs = string.Join("\n",
            @"# TODO - Zametek.Graphs.Avalonia",
            @"",
            @"The next free number is G002.",
            @"",
            @"- [ ] <a id=""g001""></a>**G001. Do a thing of the library** *(2026-12-03)* - Text of the entry.",
            @"");

        private static readonly string s_Roadmap = string.Join("\n",
            @"# Roadmap",
            @"",
            @"- **Planned**: the maintainer agreed to the entry.",
            @"",
            @"- [T003](TODO.md#t003) Do the third thing (part a). *A note.*",
            @"- [T003](TODO.md#t003) Do the third thing (part b).",
            @"- [T002](TODO.md#t002) Do the second thing.",
            @"- [G001](../src/Zametek.Graphs.Avalonia/TODO.md#g001) Do a thing of the library.",
            @"");

        private static IReadOnlyList<string> Problems(string todo, string graphs, string roadmap)
        {
            return RoadmapCheck.Check(
                [
                    new TodoList(@"docs/TODO.md", 'T', @"TODO.md", todo),
                    new TodoList(@"src/Zametek.Graphs.Avalonia/TODO.md", 'G', RoadmapCheck.GraphsLink, graphs),
                ],
                roadmap);
        }

        private static string Change(string text, string oldText, string newText)
        {
            text.ShouldContain(oldText);
            return text.Replace(oldText, newText, StringComparison.Ordinal);
        }

        private static string Read(string path)
        {
            return File.ReadAllText(Path.Combine(AppVersionTests.Root(), path));
        }
    }

    /// <summary>
    /// One TODO list: its path in the repository, the letter of its numbers, the link to it from docs/ROADMAP.md and its text.
    /// </summary>
    internal sealed record TodoList(string Name, char Letter, string Link, string Text);

    /// <summary>
    /// The rules of the numbers of the TODO lists and of the lines of the roadmap (docs/TODO.md and docs/ROADMAP.md give them).
    /// </summary>
    internal static class RoadmapCheck
    {
        internal const string GraphsLink = @"../src/Zametek.Graphs.Avalonia/TODO.md";

        private const string c_Declined = @"## Declined entries";

        private static readonly Regex s_NextFree = new(@"^The next free number is (?<number>[A-Z]\d{3})\.$");
        private static readonly Regex s_RoadmapLine = new(@"^- \[(?<number>[A-Z]\d{3})\]\((?<path>[^)#]*)#(?<anchor>[^)]*)\) (?<rest>.+)$");
        private static readonly Regex s_AfterTitle = new(@"^(?: \((?<part>[^)]+)\))?\.(?: \*.+\*)?$");

        public static IReadOnlyList<string> Check(IReadOnlyList<TodoList> lists, string roadmap)
        {
            List<string> problems = [];

            // The open entries of all the lists, by number: the list and the title.
            Dictionary<string, (TodoList List, string Title)> open = new(StringComparer.Ordinal);

            foreach (TodoList list in lists)
            {
                ReadList(list, open, problems);
            }

            Dictionary<string, List<string>> parts = new(StringComparer.Ordinal);
            string[] lines = SplitLines(roadmap);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];

                if (!line.StartsWith(@"- [", StringComparison.Ordinal))
                {
                    continue;
                }

                string where = string.Create(CultureInfo.InvariantCulture, $@"ROADMAP.md line {i + 1}");
                Match match = s_RoadmapLine.Match(line);

                if (!match.Success)
                {
                    problems.Add($@"{where}: cannot read the line: {line}");
                    continue;
                }

                string number = match.Groups[@"number"].Value;

                if (!open.TryGetValue(number, out (TodoList List, string Title) entry))
                {
                    problems.Add($@"{where}: {number} is not an open entry of a TODO list");
                    continue;
                }

                string link = $@"{match.Groups[@"path"].Value}#{match.Groups[@"anchor"].Value}";
                string expectedLink = $@"{entry.List.Link}#{number.ToLowerInvariant()}";

                if (link != expectedLink)
                {
                    problems.Add($@"{where}: the link of {number} is ""{link}"" and not ""{expectedLink}""");
                }

                string rest = match.Groups[@"rest"].Value;
                Match after = rest.StartsWith(entry.Title, StringComparison.Ordinal)
                    ? s_AfterTitle.Match(rest[entry.Title.Length..])
                    : Match.Empty;

                if (!after.Success)
                {
                    problems.Add($@"{where}: the title of {number} is not ""{entry.Title}"", with an optional part in brackets and a full stop");
                    continue;
                }

                if (!parts.TryGetValue(number, out List<string>? named))
                {
                    named = [];
                    parts.Add(number, named);
                }

                named.Add(after.Groups[@"part"].Value);
            }

            foreach (KeyValuePair<string, (TodoList List, string Title)> pair in open)
            {
                if (!parts.ContainsKey(pair.Key))
                {
                    problems.Add($@"{pair.Value.List.Name}: {pair.Key} is in no line of the roadmap");
                }
            }

            foreach ((string number, List<string> named) in parts)
            {
                if (named.Count > 1
                    && (named.Any(string.IsNullOrEmpty) || named.Distinct(StringComparer.Ordinal).Count() != named.Count))
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture, $@"ROADMAP.md: {number} is in {named.Count} lines, and each line must name a different part"));
                }
            }

            return problems;
        }

        private static void ReadList(TodoList list, Dictionary<string, (TodoList List, string Title)> open, List<string> problems)
        {
            Regex entry = new($@"^- \[ \] <a id=""(?<anchor>[^""]*)""></a>\*\*(?<number>{list.Letter}\d{{3}})\. (?<title>.+?)\*\*");
            Regex declined = new($@"^- \*\*(?<number>{list.Letter}\d{{3}})\. ");
            List<string> numbers = [];
            string? nextFree = null;
            bool inDeclined = false;
            string[] lines = SplitLines(list.Text);

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];

                if (line.StartsWith(@"## ", StringComparison.Ordinal))
                {
                    inDeclined = line == c_Declined;
                    continue;
                }

                Match next = s_NextFree.Match(line);

                if (next.Success)
                {
                    nextFree = next.Groups[@"number"].Value;
                    continue;
                }

                if (inDeclined)
                {
                    Match gone = declined.Match(line);

                    if (gone.Success)
                    {
                        numbers.Add(gone.Groups[@"number"].Value);
                    }

                    continue;
                }

                if (!line.StartsWith(@"- [ ] ", StringComparison.Ordinal))
                {
                    continue;
                }

                Match match = entry.Match(line);

                if (!match.Success)
                {
                    problems.Add(string.Create(CultureInfo.InvariantCulture, $@"{list.Name} line {i + 1}: the open entry has no number of the form {list.Letter}000 with its anchor: {line}"));
                    continue;
                }

                string number = match.Groups[@"number"].Value;
                string anchor = match.Groups[@"anchor"].Value;

                if (anchor != number.ToLowerInvariant())
                {
                    problems.Add($@"{list.Name}: the anchor of {number} is ""{anchor}"" and not ""{number.ToLowerInvariant()}""");
                }

                numbers.Add(number);
                open.TryAdd(number, (list, match.Groups[@"title"].Value));
            }

            foreach (string number in numbers.GroupBy(x => x, StringComparer.Ordinal).Where(x => x.Count() > 1).Select(x => x.Key))
            {
                problems.Add($@"{list.Name}: {number} is the number of more than one entry");
            }

            if (nextFree is null || nextFree[0] != list.Letter)
            {
                problems.Add($@"{list.Name}: no line ""The next free number is {list.Letter}000.""");
                return;
            }

            int limit = int.Parse(nextFree[1..], CultureInfo.InvariantCulture);

            foreach (string number in numbers.Distinct(StringComparer.Ordinal))
            {
                if (int.Parse(number[1..], CultureInfo.InvariantCulture) >= limit)
                {
                    problems.Add($@"{list.Name}: {number} is not below the next free number {nextFree}");
                }
            }
        }

        private static string[] SplitLines(string text)
        {
            return text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        }
    }
}
