using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.ReactiveUI;
using Dock.Model.ReactiveUI.Controls;
using Dock.Model.ReactiveUI.Core;
using Microsoft.Extensions.Logging;
using Shouldly;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;
using Zametek.Contract.ProjectPlan;

namespace Zametek.ViewModel.ProjectPlan.Tests
{
    /// <summary>
    /// The restore of the saved dock layout. A saved layout that the application cannot use goes to the log, and the
    /// application then starts with the default layout. Before, only Debug.WriteLine said why, and a Release build has none:
    /// a user whose layout reset at each start had nothing in the log file. A tab that floats has a window of its own, and a
    /// window belongs to the UI thread: the restore makes the window on the thread that calls it, and the constructor of the
    /// main view model, which runs on a thread of the pool, makes none.
    /// </summary>
    /// <remarks>
    /// The head calls RestoreLayout on the UI thread after the build of the view models, and so each test calls it after the
    /// constructor.
    /// </remarks>
    public class MainViewModelLayoutLogTests
    {
        private static readonly Factory s_Factory = new();

        [Fact]
        public void RestoreLayout_Given_ASavedLayoutThatCannotBeRead_Then_TheLogHasAWarningWithTheException()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            var failure = new InvalidOperationException(@"The layout is not one of this version.");
            var logger = new WarningLogger();
            using Harness harness = Harness.Make(
                logger,
                dockLayout: @"{ not a layout",
                deserialize: () => throw failure,
                createLayout: () => LayoutWith(@"Alpha"));

            harness.Main.RestoreLayout();

            logger.Warnings.ShouldHaveSingleItem().Exception.ShouldBe(failure);
            DockLayoutHelper.CollectToolIds(harness.Main.Layout).ShouldBe([@"Alpha"]);
        }

        [Fact]
        public void RestoreLayout_Given_ASavedLayoutWithAToolMissing_Then_TheLogHasAWarning()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            var logger = new WarningLogger();
            using Harness harness = Harness.Make(
                logger,
                dockLayout: @"{ }",
                deserialize: () => LayoutWith(@"Alpha"),
                createLayout: () => LayoutWith(@"Alpha", @"Beta"));

            harness.Main.RestoreLayout();

            logger.Warnings.ShouldHaveSingleItem().Exception.ShouldBeNull();
            DockLayoutHelper.CollectToolIds(harness.Main.Layout).ShouldBe([@"Alpha", @"Beta"], ignoreOrder: true);
        }

        [Fact]
        public void RestoreLayout_Given_ASavedLayoutWithEachTool_Then_TheLogHasNoWarning()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            var logger = new WarningLogger();
            using Harness harness = Harness.Make(
                logger,
                dockLayout: @"{ }",
                deserialize: () => LayoutWith(@"Alpha", @"Beta"),
                createLayout: () => LayoutWith(@"Alpha", @"Beta"));

            harness.Main.RestoreLayout();

            logger.Warnings.ShouldBeEmpty();
        }

        [Fact]
        public async Task Constructor_Given_ASavedLayoutWithAFloatingTab_Then_ItMakesNoWindow()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            var factory = new ScriptedFactory(() => LayoutWith(@"Alpha", @"Beta"));

            // As the head builds the view models: on a thread of the pool, and not on the UI thread.
            using Harness harness = await Task.Run(() => Harness.Make(
                new WarningLogger(),
                dockLayout: @"{ }",
                deserialize: () => FloatingLayoutWith(@"Alpha", @"Beta"),
                factory));

            factory.Hosts.ShouldBeEmpty();
            harness.Main.Layout.ShouldBeNull();
        }

        [Fact]
        public async Task RestoreLayout_Given_ASavedLayoutWithAFloatingTab_Then_TheCallingThreadMakesAndShowsTheWindow()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            var logger = new WarningLogger();
            var factory = new ScriptedFactory(() => LayoutWith(@"Alpha", @"Beta"));
            using Harness harness = await Task.Run(() => Harness.Make(
                logger,
                dockLayout: @"{ }",
                deserialize: () => FloatingLayoutWith(@"Alpha", @"Beta"),
                factory));
            List<string?> changes = [];
            ((INotifyPropertyChanged)harness.Main).PropertyChanged += (_, e) => changes.Add(e.PropertyName);
            int caller = Environment.CurrentManagedThreadId;

            harness.Main.RestoreLayout();

            logger.Warnings.ShouldBeEmpty();
            RecordingHostWindow host = RecordingHostWindow.Of(factory.Hosts.ShouldHaveSingleItem());
            host.MadeOn.ShouldBe(caller);
            host.ThreadsOf(nameof(IHostWindow.Present)).ShouldBe([caller]);
            host.ThreadsOf(nameof(IHostWindow.Exit)).ShouldBeEmpty();

            IRootDock layout = harness.Main.Layout.ShouldNotBeNull();
            IDockWindow window = (layout.Windows ?? []).ShouldHaveSingleItem();
            window.Host.ShouldBeSameAs(factory.Hosts[0]);
            DockLayoutHelper.CollectToolIds(window.Layout).ShouldBe([@"Alpha"]);

            // The view that shows the layout learns of it, also when the head sets the data context first.
            changes.ShouldContain(nameof(MainViewModel.Layout));
        }

        [Fact]
        public void RestoreLayout_Given_ASavedLayoutThatCannotStart_Then_TheLogHasAWarningAndItsWindowCloses()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            var failure = new InvalidOperationException(@"The saved layout cannot start.");
            var logger = new WarningLogger();
            RootDock saved = FloatingLayoutWith(@"Alpha", @"Beta");
            var factory = new ScriptedFactory(() => LayoutWith(@"Alpha", @"Beta"))
            {
                FailAfterInitOf = saved,
                Failure = failure,
            };
            using Harness harness = Harness.Make(
                logger,
                dockLayout: @"{ }",
                deserialize: () => saved,
                factory);

            harness.Main.RestoreLayout();

            logger.Warnings.ShouldHaveSingleItem().Exception.ShouldBe(failure);
            IRootDock layout = harness.Main.Layout.ShouldNotBeNull();
            layout.ShouldNotBeSameAs(saved);
            (layout.Windows ?? []).ShouldBeEmpty();
            DockLayoutHelper.CollectToolIds(layout).ShouldBe([@"Alpha", @"Beta"], ignoreOrder: true);

            // The init of the saved layout showed its window before the exception, and the window does not stay.
            RecordingHostWindow host = RecordingHostWindow.Of(factory.Hosts.ShouldHaveSingleItem());
            host.ThreadsOf(nameof(IHostWindow.Present)).Count.ShouldBe(1);
            host.ThreadsOf(nameof(IHostWindow.Exit)).Count.ShouldBe(1);
        }

        [Fact]
        public void RestoreLayout_Given_ADefaultLayoutThatCannotStart_Then_TheExceptionGoesToTheCaller()
        {
            CoreViewModelFixture.EnsureReactiveUIInitialized();
            var failure = new InvalidOperationException(@"The default layout cannot start.");
            var logger = new WarningLogger();
            RootDock defaultLayout = LayoutWith(@"Alpha");
            var factory = new ScriptedFactory(() => defaultLayout)
            {
                FailAfterInitOf = defaultLayout,
                Failure = failure,
            };
            using Harness harness = Harness.Make(
                logger,
                dockLayout: string.Empty,
                deserialize: () => null,
                factory);

            // The application cannot start without a layout.
            Should.Throw<InvalidOperationException>(harness.Main.RestoreLayout).ShouldBeSameAs(failure);
            logger.Warnings.ShouldBeEmpty();
        }

        private static RootDock LayoutWith(params string[] toolIds)
        {
            List<IDockable> tools = [];

            foreach (string id in toolIds)
            {
                tools.Add(new Tool { Id = id, Title = id });
            }

            return new RootDock
            {
                VisibleDockables = s_Factory.CreateList<IDockable>(new ToolDock { VisibleDockables = s_Factory.CreateList<IDockable>([.. tools]) }),
            };
        }

        // A layout with the first tool in a window of its own, as Float in the menu of a tab makes it.
        private static RootDock FloatingLayoutWith(string floatingToolId, params string[] dockedToolIds)
        {
            RootDock layout = LayoutWith(dockedToolIds.Where(id => id != floatingToolId).ToArray());
            var window = new DockWindow
            {
                Id = nameof(IDockWindow),
                Layout = LayoutWith(floatingToolId),
            };
            layout.Windows = s_Factory.CreateList<IDockWindow>(window);
            return layout;
        }

        // Remembers what the main view model logs as a warning.
        private sealed class WarningLogger
            : ILogger<MainViewModel>
        {
            public List<(string Message, Exception? Exception)> Warnings { get; } = [];

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (logLevel == LogLevel.Warning)
                {
                    Warnings.Add((formatter(state, exception), exception));
                }
            }
        }

        /// <summary>
        /// The Dock factory of the model, with the default layout that the test gives it. As the factory of the application,
        /// it gives each window of a layout a host window when it starts the layout, and the host is a RecordingHostWindow.
        /// It can also throw after the start of one layout.
        /// </summary>
        private sealed class ScriptedFactory
            : Factory
        {
            private readonly Func<IRootDock> m_CreateLayout;

            public ScriptedFactory(Func<IRootDock> createLayout)
            {
                m_CreateLayout = createLayout;
            }

            public List<IHostWindow> Hosts { get; } = [];

            public IDockable? FailAfterInitOf { get; init; }

            public Exception? Failure { get; init; }

            public override IRootDock CreateLayout() => m_CreateLayout();

            public override void InitLayout(IDockable layout)
            {
                HostWindowLocator = new Dictionary<string, Func<IHostWindow?>>
                {
                    [nameof(IDockWindow)] = () =>
                    {
                        IHostWindow host = RecordingHostWindow.Make();
                        Hosts.Add(host);
                        return host;
                    },
                };

                base.InitLayout(layout);

                if (ReferenceEquals(layout, FailAfterInitOf))
                {
                    throw Failure!;
                }
            }
        }

        /// <summary>
        /// Stands in for the window of a floating tab. It keeps the values that Dock sets on it, and it records the thread
        /// that made it and the thread of each call.
        /// </summary>
        public class RecordingHostWindow
            : DispatchProxy
        {
            private readonly Dictionary<string, object?> m_Values = [];
            private readonly List<(string Member, int Thread)> m_Calls = [];

            public int MadeOn { get; private set; }

            public static IHostWindow Make()
            {
                IHostWindow proxy = Create<IHostWindow, RecordingHostWindow>();
                Of(proxy).MadeOn = Environment.CurrentManagedThreadId;
                return proxy;
            }

            public static RecordingHostWindow Of(IHostWindow proxy) => (RecordingHostWindow)(object)proxy;

            public List<int> ThreadsOf(string member) =>
                [.. m_Calls.Where(call => call.Member == member).Select(call => call.Thread)];

            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            {
                string name = targetMethod!.Name;
                m_Calls.Add((name, Environment.CurrentManagedThreadId));

                if (name.StartsWith(@"set_", StringComparison.Ordinal))
                {
                    m_Values[name[4..]] = args![0];
                    return null;
                }

                if (name.StartsWith(@"get_", StringComparison.Ordinal)
                    && m_Values.TryGetValue(name[4..], out object? value))
                {
                    return value;
                }

                // GetPosition and GetSize give their values through out parameters.
                ParameterInfo[] parameters = targetMethod.GetParameters();

                for (int index = 0; index < parameters.Length; index++)
                {
                    if (parameters[index].IsOut)
                    {
                        Type type = parameters[index].ParameterType.GetElementType()!;
                        args![index] = type.IsValueType ? Activator.CreateInstance(type) : null;
                    }
                }

                Type returnType = targetMethod.ReturnType;

                return returnType != typeof(void) && returnType.IsValueType
                    ? Activator.CreateInstance(returnType)
                    : null;
            }
        }

        /// <summary>
        /// Stands in for an interface: one member does what the test gives it, and each other member does nothing, and gives
        /// back the default of its type.
        /// </summary>
        public class OneMemberProxy
            : DispatchProxy
        {
            private string m_Member = string.Empty;
            private Func<object?>? m_Answer;

            public static T Of<T>(string member, Func<object?> answer)
                where T : class
            {
                T proxy = Create<T, OneMemberProxy>();
                var self = (OneMemberProxy)(object)proxy;
                self.m_Member = member;
                self.m_Answer = answer;
                return proxy;
            }

            protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            {
                if (targetMethod!.Name == m_Member)
                {
                    return m_Answer!();
                }

                Type returnType = targetMethod.ReturnType;

                return returnType != typeof(void) && returnType.IsValueType
                    ? Activator.CreateInstance(returnType)
                    : null;
            }
        }

        // A main view model whose settings hold a saved dock layout, over a serializer and a factory that the test scripts.
        private sealed class Harness
            : IDisposable
        {
            private readonly CoreViewModel m_Core;
            private readonly ProjectScenarioManagerViewModel m_Project;

            private Harness(CoreViewModel core, ProjectScenarioManagerViewModel project, MainViewModel main)
            {
                m_Core = core;
                m_Project = project;
                Main = main;
            }

            public MainViewModel Main { get; }

            public static Harness Make(
                ILogger<MainViewModel> logger,
                string dockLayout,
                Func<object?> deserialize,
                Func<object?> createLayout) =>
                Make(logger, dockLayout, deserialize, OneMemberProxy.Of<IFactory>(nameof(IFactory.CreateLayout), createLayout));

            public static Harness Make(
                ILogger<MainViewModel> logger,
                string dockLayout,
                Func<object?> deserialize,
                IFactory factory)
            {
                (CoreViewModel core, ISettingService settings) = CoreViewModelFixture.CreateWithSettingService();
                settings.DockLayout = dockLayout;
                IDialogService dialogs = CoreViewModelFixture.CreateDialogService();
                var project = new ProjectScenarioManagerViewModel(
                    core,
                    settings,
                    dialogs,
                    new DateTimeCalculator(TimeProvider.System),
                    CoreViewModelFixture.CreateUIDispatcher());

                var main = new MainViewModel(
                    factory,
                    OneMemberProxy.Of<IDockSerializer>(nameof(IDockSerializer.Deserialize), deserialize),
                    DoNothingProxy.Of<IDataGridLayoutManager>(),
                    project,
                    core,
                    DoNothingProxy.Of<IProjectFileOpen>(),
                    DoNothingProxy.Of<IProjectFileSave>(),
                    settings,
                    dialogs,
                    DoNothingProxy.Of<IServiceProvider>(),
                    logger);

                return new Harness(core, project, main);
            }

            public void Dispose()
            {
                Main.Dispose();
                m_Project.Dispose();
                m_Core.Dispose();
            }
        }
    }
}
