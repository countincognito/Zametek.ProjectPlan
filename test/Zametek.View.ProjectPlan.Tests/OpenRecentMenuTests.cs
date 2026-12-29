using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Shouldly;
using Xunit;
using Zametek.Contract.ProjectPlan;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// The menu "Open Recent" cut the end of a path that is wider than the menu, and thus the name of the file did not show.
    /// These tests open plans from long paths in the real application, and they read what the menu shows.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class OpenRecentMenuTests
    {
        private const string c_Ellipsis = "\u2026";

        // Two folders with this name make a path that is wider than the menu.
        private const string c_Folder = @"a folder with a name that is long, and that says what is in it";

        private readonly ApplicationFixture m_Fixture;

        public OpenRecentMenuTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        private Task RunAsync(string filename, Func<ApplicationDriver, string, Task> test) =>
            m_Fixture.RunAsync(async app =>
            {
                string root = Directory.CreateTempSubdirectory(@"zpp-open-recent-").FullName;

                try
                {
                    string path = Path.Combine(root, c_Folder, c_Folder, filename);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.Copy(Path.Combine(AppContext.BaseDirectory, @"TestFiles", @"sample_v0_6_1.zpp"), path);
                    await app.Main.OpenProjectFileAsync(path);
                    await app.SettleAsync();
                    await test(app, path);
                }
                finally
                {
                    // The application stays for the next test.
                    await app.Main.ClearRecentProjectFilePathsAsync();
                    Directory.Delete(root, recursive: true);
                }
            });

        /// <summary>
        /// Opens the two menus, gives the entries of "Open Recent", and closes the menus.
        /// </summary>
        private static async Task WithTheMenuOpenAsync(ApplicationDriver app, Action<List<MenuItem>> test)
        {
            Menu menu = app.Window.GetVisualDescendants().OfType<Menu>().First();
            MenuItem file = menu.Items.OfType<MenuItem>().First();
            MenuItem recent = file.Items.OfType<MenuItem>().Single(x => x.Name == @"OpenRecentMenuItem");

            try
            {
                file.Open();
                await app.SettleAsync();
                recent.Open();
                await app.SettleAsync();
                test([.. recent.GetRealizedContainers().OfType<MenuItem>()]);
            }
            finally
            {
                file.Close();
                await app.SettleAsync();
            }
        }

        // The text that the entry draws. A text that is too wide has another text here than the header of the entry.
        private static string TextOnShow(MenuItem entry) =>
            string.Concat(entry.GetVisualDescendants().OfType<AccessText>().ShouldHaveSingleItem()
                .TextLayout.TextLines.SelectMany(x => x.TextRuns).Select(x => x.Text.ToString()));

        [Fact]
        public Task RecentProjectFileMenuItems_Then_OnlyAnEntryOfAFileHasItsFullPath() =>
            RunAsync(@"plan_a.zpp", (app, path) =>
            {
                IReadOnlyList<IRecentProjectFileMenuItemViewModel> items = app.Main.RecentProjectFileMenuItems;

                items[0].FullPath.ShouldBe(path, @"the path as it is, with its one underscore");
                items[^2].Header.ShouldBe(@"-", @"precondition: the separator");
                items[^2].FullPath.ShouldBeNull();
                items[^1].CommandParameter.ShouldBeNull(@"precondition: the entry that clears the list");
                items[^1].FullPath.ShouldBeNull();
                return Task.CompletedTask;
            });

        [Theory]
        [InlineData(@"plan.zpp")]
        [InlineData(@"the_plan_of_2026.zpp")]
        public Task OpenRecent_Given_APathThatIsTooWide_Then_TheEntryShowsTheWholeFileName(string filename) =>
            RunAsync(filename, (app, path) =>
                WithTheMenuOpenAsync(app, entries =>
                {
                    string text = TextOnShow(entries[0]);

                    text.ShouldContain(c_Ellipsis, customMessage: @"precondition: the path is wider than the menu");
                    text.ShouldEndWith(Path.DirectorySeparatorChar + filename);
                    ToolTip.GetTip(entries[0]).ShouldBe(path, @"the tooltip shows the full path");
                }));

        [Fact]
        public Task OpenRecent_Then_TheSeparatorAndTheClearEntryStayAsTheyWere() =>
            RunAsync(@"plan.zpp", (app, _) =>
                WithTheMenuOpenAsync(app, entries =>
                {
                    entries[^2].Classes.ShouldContain(@":separator");
                    ToolTip.GetTip(entries[^2]).ShouldBeNull();
                    entries[^1].GetVisualDescendants().OfType<AccessText>().ShouldHaveSingleItem().AccessKey.ShouldBe(@"C");
                    TextOnShow(entries[^1]).ShouldBe(@"Clear Recently Opened...");
                    ToolTip.GetTip(entries[^1]).ShouldBeNull();
                }));
    }
}
