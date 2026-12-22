using Avalonia.Controls;
using Avalonia.VisualTree;
using Shouldly;
using Ursa.Controls;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.ViewModel.ProjectPlan;

namespace Zametek.View.ProjectPlan.Tests
{
    /// <summary>
    /// The view of the dialog "Edit Activities". After a wrong text the dialog opens again: a new message box makes a new view
    /// for the same view model, and all that the user entered is still there.
    /// </summary>
    [Collection(ApplicationCollection.Name)]
    public class ActivityEditViewTests
    {
        private readonly ApplicationFixture m_Fixture;

        public ActivityEditViewTests(ApplicationFixture fixture)
        {
            m_Fixture = fixture;
        }

        // The message box shows the view model through the data templates of the application, as this window does.
        private static async Task InADialogAsync(ApplicationDriver app, ActivityEditViewModel edit, Func<ActivityEditView, Task> test)
        {
            var window = new Window { SizeToContent = SizeToContent.WidthAndHeight, Content = edit };
            window.Show();

            try
            {
                await app.SettleAsync();
                await test(window.GetVisualDescendants().OfType<ActivityEditView>().Single());
            }
            finally
            {
                window.Close();
                await app.SettleAsync();
            }
        }

        private static List<string> Selected(ActivityEditView view) =>
            [.. view.GetVisualDescendants().OfType<MultiComboBox>()
                .SelectMany(x => x.SelectedItems.ShouldNotBeNull().Cast<object>())
                .Select(x => x switch
                {
                    SelectableWorkStreamViewModel workStream => $@"work stream {workStream.Id}",
                    SelectableResourceViewModel resource => $@"resource {resource.Id}",
                    _ => throw new InvalidOperationException(@"This is not an item of the dialog."),
                })];

        [Fact]
        public Task View_Given_ASecondDialogForTheSameEdit_Then_ItShowsAllThatTheUserEntered() =>
            m_Fixture.RunAsync(async app =>
            {
                using var edit = new ActivityEditViewModel(
                    [new ResourceModel { Id = 1, Name = @"One" }, new ResourceModel { Id = 2, Name = @"Two" }],
                    [new WorkStreamModel { Id = 1, Name = @"One" }, new WorkStreamModel { Id = 2, Name = @"Two" }]);

                await InADialogAsync(app, edit, async view =>
                {
                    edit.IsDependenciesActive = true;
                    edit.IsPlanningDependenciesActive = true;
                    edit.IsResourceSelectorActive = true;
                    edit.IsWorkStreamSelectorActive = true;
                    await app.SettleAsync();

                    // As the user does it, through the controls.
                    List<TextBox> texts = TextsOf(view);
                    texts[0].Text = @"1,2";
                    texts[1].Text = @"3;4";
                    ModesOf(view)[1].SelectedItem = DependenciesEditMode.Replace;
                    foreach (MultiComboBox box in view.GetVisualDescendants().OfType<MultiComboBox>())
                    {
                        box.SelectedItems.ShouldNotBeNull().Add(box.Items[1]);
                    }
                    await app.SettleAsync();

                    Selected(view).ShouldBe([@"work stream 2", @"resource 2"]);
                });

                edit.FindError().ShouldNotBeNull().ShouldContain(Resource.ProjectPlan.Labels.Label_PlanningDependencies);

                await InADialogAsync(app, edit, view =>
                {
                    TextsOf(view).Select(x => x.Text).ShouldBe([@"1,2", @"3;4"]);
                    ModesOf(view).Select(x => x.SelectedItem).ShouldBe([DependenciesEditMode.Add, DependenciesEditMode.Replace]);
                    Selected(view).ShouldBe([@"work stream 2", @"resource 2"]);
                    return Task.CompletedTask;
                });

                edit.WorkStreamSelector.SelectedWorkStreamIds.ShouldBe([2]);
                edit.ResourceSelector.SelectedResourceIds.ShouldBe([2]);
            });

        private static List<TextBox> TextsOf(ActivityEditView view) =>
            [.. view.GetVisualDescendants().OfType<TextBox>().Where(x => x.FindAncestorOfType<MultiComboBox>() is null && x.FindAncestorOfType<ComboBox>() is null).Take(2)];

        private static List<ComboBox> ModesOf(ActivityEditView view) =>
            [.. view.GetVisualDescendants().OfType<ComboBox>().Where(x => x.SelectedItem is DependenciesEditMode)];
    }
}
