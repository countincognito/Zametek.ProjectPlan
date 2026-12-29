using ReactiveUI;
using Shouldly;
using System;
using System.Linq;
using System.Reactive.Threading.Tasks;
using System.Threading.Tasks;
using System.Windows.Input;
using Xunit;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The commands of the activities grid that add an activity. Each of them is an edit of the scenario, and so each marks the
    /// scenario as updated. The mark puts an asterisk on the node of the scenario and on the title of the window, and a close
    /// asks before it drops the edit. With automatic compilation on, the compilation after the command also marks the scenario.
    /// With it off, the add command and the duplicate command did not mark it, and so a close lost the new activity.
    /// The last tests are for the dialog that edits the selected activities, with the lists of their dependencies.
    /// </summary>
    public class ActivitiesManagerEditTests
    {
        private const int c_ActivityCount = 3;

        // The insert, duplicate and milestone commands work on the selected activity.
        private const int c_SelectedId = 2;

        [Theory]
        [InlineData(nameof(IActivitiesManagerViewModel.AddManagedActivityCommand), false)]
        [InlineData(nameof(IActivitiesManagerViewModel.AddManagedActivityCommand), true)]
        [InlineData(nameof(IActivitiesManagerViewModel.InsertManagedActivityCommand), false)]
        [InlineData(nameof(IActivitiesManagerViewModel.InsertManagedActivityCommand), true)]
        [InlineData(nameof(IActivitiesManagerViewModel.DuplicateManagedActivityCommand), false)]
        [InlineData(nameof(IActivitiesManagerViewModel.DuplicateManagedActivityCommand), true)]
        [InlineData(nameof(IActivitiesManagerViewModel.AddMilestoneCommand), false)]
        [InlineData(nameof(IActivitiesManagerViewModel.AddMilestoneCommand), true)]
        public async Task Command_Given_ALoadedScenario_Then_TheNewActivityMarksTheScenarioAsUpdated(string commandName, bool autoCompile)
        {
            using CoreViewModel core = CoreViewModelFixture.Create();
            core.ProcessProjectScenario(CoreViewModelFixture.CreateProjectScenario(c_ActivityCount), Guid.NewGuid(), @"Test");
            core.AutoCompile = autoCompile;
            using var manager = new ActivitiesManagerViewModel(core, CoreViewModelFixture.CreateDialogService());
            Select(manager, core, c_SelectedId);
            core.IsProjectScenarioUpdated.ShouldBeFalse("precondition: a load is not an edit");

            await ExecuteAsync(CommandOf(manager, commandName));

            core.RawActivities.Count.ShouldBe(c_ActivityCount + 1);
            core.IsProjectScenarioUpdated.ShouldBeTrue();
        }

        // The dialog "Edit Activities" for the activities 2 and 3 of the chain 1 <- 2 <- 3. It gives the core, and the number of
        // the compilations that the edit made.
        private static async Task<(CoreViewModel Core, int Compilations)> EditAsync(ScriptedDialogService dialogs, bool autoCompile)
        {
            CoreViewModel core = CoreViewModelFixture.Create();
            core.ProcessProjectScenario(CoreViewModelFixture.CreateProjectScenario(c_ActivityCount), Guid.NewGuid(), @"Test");
            core.RunCompile();
            core.IsProjectScenarioUpdated = false;
            core.AutoCompile = autoCompile;
            using var manager = new ActivitiesManagerViewModel(core, dialogs);
            Select(manager, core, 2);
            Select(manager, core, 3);

            int compilations = 0;
            core.PropertyChanged += (_, e) => compilations += e.PropertyName == nameof(core.GraphCompilation) ? 1 : 0;

            await ExecuteAsync(manager.EditManagedActivitiesCommand);

            return (core, compilations);
        }

        private static string DependenciesOf(CoreViewModel core) =>
            string.Join(@" | ", core.RawActivities.OrderBy(x => x.Id).Select(x => $@"{x.DependenciesString} / {x.PlanningDependenciesString}"));

        // The user turns the two fields on, and types the two texts.
        private static bool TypeDependencies(object context, string dependencies, string planningDependencies)
        {
            var edit = (IActivityEditViewModel)context;
            edit.IsDependenciesActive = true;
            edit.DependenciesString = dependencies;
            edit.IsPlanningDependenciesActive = true;
            edit.PlanningDependenciesString = planningDependencies;
            return true;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task EditManagedActivitiesCommand_Given_Dependencies_Then_TheSelectedActivitiesChangeInOneEdit(bool autoCompile)
        {
            var dialogs = new ScriptedDialogService();
            dialogs.ContextAnswers.Enqueue(x => TypeDependencies(x, @" 1 ", @"1,99"));

            (CoreViewModel editedCore, int compilations) = await EditAsync(dialogs, autoCompile);
            using CoreViewModel core = editedCore;

            compilations.ShouldBe(autoCompile ? 1 : 0, @"one compilation for the two activities and the two lists");
            dialogs.Errors.ShouldBeEmpty();
            DependenciesOf(core).ShouldBe(@" /  | 1 / 1,99 | 1,2 / 1,99");
            core.IsProjectScenarioUpdated.ShouldBeTrue();
            core.HasStaleOutputs.ShouldBe(!autoCompile);
        }

        [Fact]
        public async Task EditManagedActivitiesCommand_Given_AWrongText_Then_TheDialogOpensAgainWithAllThatTheUserEntered()
        {
            var dialogs = new ScriptedDialogService();
            object? first = null;
            dialogs.ContextAnswers.Enqueue(x =>
            {
                first = x;
                ((IActivityEditViewModel)x).IsHasNoCostActive = true;
                ((IActivityEditViewModel)x).HasNoCost = true;
                ((IActivityEditViewModel)x).PlanningDependenciesEditMode = DependenciesEditMode.Replace;
                return TypeDependencies(x, @"1", @"1;2");
            });
            dialogs.ContextAnswers.Enqueue(x =>
            {
                var edit = (IActivityEditViewModel)x;
                edit.ShouldBeSameAs(first);
                edit.PlanningDependenciesString.ShouldBe(@"1;2");
                edit.PlanningDependenciesEditMode.ShouldBe(DependenciesEditMode.Replace);
                edit.PlanningDependenciesString = @"1";
                return true;
            });

            (CoreViewModel editedCore, _) = await EditAsync(dialogs, autoCompile: false);
            using CoreViewModel core = editedCore;

            dialogs.Errors.ShouldHaveSingleItem().Message.ShouldContain($@"""{Resource.ProjectPlan.Labels.Label_PlanningDependencies}""");
            dialogs.ContextAnswers.ShouldBeEmpty();
            DependenciesOf(core).ShouldBe(@" /  | 1 / 1 | 1,2 / 1");
            core.RawActivities.OrderBy(x => x.Id).Select(x => x.HasNoCost).ShouldBe([false, true, true]);
        }

        [Fact]
        public async Task EditManagedActivitiesCommand_Given_ACancelOfTheSecondDialog_Then_NothingChanges()
        {
            var dialogs = new ScriptedDialogService();
            dialogs.ContextAnswers.Enqueue(x => TypeDependencies(x, @"99999999999", @"1"));
            dialogs.ContextAnswers.Enqueue(x => !TypeDependencies(x, @"1", @"1"));

            (CoreViewModel editedCore, int compilations) = await EditAsync(dialogs, autoCompile: true);
            using CoreViewModel core = editedCore;

            compilations.ShouldBe(0);

            dialogs.Errors.ShouldHaveSingleItem().Message.ShouldContain($@"""{Resource.ProjectPlan.Labels.Label_Dependencies}""");
            dialogs.ContextAnswers.ShouldBeEmpty();
            DependenciesOf(core).ShouldBe(@" /  | 1 /  | 2 / ");
            core.IsProjectScenarioUpdated.ShouldBeFalse();
            core.HasStaleOutputs.ShouldBeFalse();
        }

        [Fact]
        public void BuildUpdateModel_Given_AWrongTextInAFieldThatIsOff_Then_NoErrorAndNoIds()
        {
            using var edit = new ActivityEditViewModel([], []);
            edit.DependenciesString = @"1;2";
            edit.PlanningDependenciesString = @"3";

            edit.FindError().ShouldBeNull();
            UpdateDependentActivityModel update = edit.BuildUpdateModel();
            update.IsDependenciesEdited.ShouldBeFalse();
            update.IsPlanningDependenciesEdited.ShouldBeFalse();
            update.PlanningDependencies.ShouldBeEmpty();

            edit.IsDependenciesActive = true;
            Should.Throw<InvalidOperationException>(edit.BuildUpdateModel).Message.ShouldBe(edit.FindError());
        }

        private static ICommand CommandOf(ActivitiesManagerViewModel manager, string commandName) => commandName switch
        {
            nameof(IActivitiesManagerViewModel.AddManagedActivityCommand) => manager.AddManagedActivityCommand,
            nameof(IActivitiesManagerViewModel.InsertManagedActivityCommand) => manager.InsertManagedActivityCommand,
            nameof(IActivitiesManagerViewModel.DuplicateManagedActivityCommand) => manager.DuplicateManagedActivityCommand,
            nameof(IActivitiesManagerViewModel.AddMilestoneCommand) => manager.AddMilestoneCommand,
            _ => throw new ArgumentOutOfRangeException(nameof(commandName), commandName, null),
        };

        // As a click on the row of the activity in the grid does.
        private static void Select(ActivitiesManagerViewModel manager, CoreViewModel core, int activityId)
        {
            manager.SelectedActivities[activityId] = core.RawActivities.Single(x => x.Id == activityId);
            manager.HasSelectedActivities = true;
            manager.HasSelectedActivity = true;
        }

        // The command does its work on the task pool. This ends when the work has ended, and a command that does not end fails
        // the test.
        private static Task ExecuteAsync(ICommand command) =>
            ((ReactiveCommand<RxVoid, RxVoid>)command).Execute().ToTask().WaitAsync(TimeSpan.FromSeconds(30));
    }
}
