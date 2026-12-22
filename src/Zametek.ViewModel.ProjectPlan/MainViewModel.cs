using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.ReactiveUI.Controls;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System.Diagnostics;
using System.Reactive;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Text;
using System.Windows.Input;
using Zametek.Common.ProjectPlan;
using Zametek.Contract.ProjectPlan;
using RxVoid = ReactiveUI.Primitives.RxVoid;

namespace Zametek.ViewModel.ProjectPlan
{
    public class MainViewModel
        : ViewModelBase, IMainViewModel
    {
        #region Fields

        private readonly Lock m_Lock;

        // True when no file command runs. The file commands can start only then.
        private readonly BehaviorSubject<bool> m_CanRunFileCommand;
        private readonly IDisposable m_FileCommandsSub;

        private static readonly IList<IFileFilter> s_ProjectFileFilters =
            [
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ProjectFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_ProjectFilePattern
                    ]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_AllFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_AllFilePattern
                    ]
                }
            ];

        private static readonly IList<IFileFilter> s_ImportFileFilters =
            [
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ProjectXlsxFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_ProjectXlsxFilePattern
                    ]
                },
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_MicrosoftProjectFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_MicrosoftProjectMppFilePattern,
                        Resource.ProjectPlan.Filters.Filter_MicrosoftProjectXmlFilePattern
                    ]
                }
            ];

        private static readonly IList<IFileFilter> s_ExportFileFilters =
            [
                new FileFilter
                {
                    Name = Resource.ProjectPlan.Filters.Filter_ExcelFileType,
                    Patterns =
                    [
                        Resource.ProjectPlan.Filters.Filter_ExcelXlsxFilePattern
                    ]
                }
            ];

        private readonly IFactory m_DockFactory;
        private readonly IDockSerializer m_DockSerializer;
        private readonly IDataGridLayoutManager m_DataGridLayoutManager;
        private readonly IProjectScenarioManagerViewModel m_ProjectScenarioManagerViewModel;
        private readonly ICoreViewModel m_CoreViewModel;
        private readonly IProjectFileOpen m_ProjectFileOpen;
        private readonly ReactiveCommand<RecoveryCopyModel, bool> m_OpenRecoveryCopyCommand;
        private readonly IProjectFileSave m_ProjectFileSave;
        private readonly ISettingService m_SettingService;
        private readonly IDialogService m_DialogService;
        private readonly IServiceProvider m_ServiceProvider;
        private readonly ILogger<MainViewModel> m_Logger;

        // The reactive pipelines, made by StartSubscriptions and not by the constructor: see IStartSubscriptions.
        private readonly SubscriptionLifetime m_SubscriptionLifetime = new();
        private IDisposable? m_ProjectTitleUpdateSub;

        #endregion

        #region Ctors

        public MainViewModel(
            IFactory dockFactory,
            IDockSerializer dockSerializer,
            IDataGridLayoutManager dataGridLayoutManager,
            IProjectScenarioManagerViewModel projectScenarioManagerViewModel,
            ICoreViewModel coreViewModel,
            IProjectFileOpen projectFileOpen,
            IProjectFileSave projectFileSave,
            ISettingService settingService,
            IDialogService dialogService,
            IServiceProvider serviceProvider,
            ILogger<MainViewModel> logger)
        {
            ArgumentNullException.ThrowIfNull(dockFactory);
            ArgumentNullException.ThrowIfNull(dockSerializer);
            ArgumentNullException.ThrowIfNull(dataGridLayoutManager);
            ArgumentNullException.ThrowIfNull(projectScenarioManagerViewModel);
            ArgumentNullException.ThrowIfNull(coreViewModel);
            ArgumentNullException.ThrowIfNull(projectFileOpen);
            ArgumentNullException.ThrowIfNull(projectFileSave);
            ArgumentNullException.ThrowIfNull(settingService);
            ArgumentNullException.ThrowIfNull(dialogService);
            ArgumentNullException.ThrowIfNull(serviceProvider);
            ArgumentNullException.ThrowIfNull(logger);
            m_Lock = new();
            m_Logger = logger;
            m_DockFactory = dockFactory;
            m_DockSerializer = dockSerializer;
            m_DataGridLayoutManager = dataGridLayoutManager;
            m_ProjectScenarioManagerViewModel = projectScenarioManagerViewModel;
            m_CoreViewModel = coreViewModel;
            m_ProjectFileOpen = projectFileOpen;
            m_ProjectFileSave = projectFileSave;
            m_SettingService = settingService;
            m_DialogService = dialogService;
            m_ServiceProvider = serviceProvider;
            m_ProjectTitle = string.Empty;
            m_IsMainBusy = false;
            m_RecentProjectFileMenuItems = [];
            m_HasRecentProjectFilePaths = false;

            // One file command runs at a time. While one of them runs - also while its dialog is open - none of them can
            // start: an open must not start while a save writes the file, and a save must not start while an import loads.
            // A command stops only a second run of itself, and so the commands share this one condition.
            m_CanRunFileCommand = new BehaviorSubject<bool>(true);

            ReactiveCommand<RxVoid, RxVoid> openProjectFileCommand = ReactiveCommand.CreateFromTask(OpenProjectFileAsync, m_CanRunFileCommand);
            openProjectFileCommand.IsExecuting.ToProperty(this, main => main.IsOpening, out m_IsOpening);
            OpenProjectFileCommand = openProjectFileCommand;

            ReactiveCommand<RxVoid, RxVoid> saveProjectFileCommand = ReactiveCommand.CreateFromTask(SaveProjectFileAsync, m_CanRunFileCommand);
            saveProjectFileCommand.IsExecuting.ToProperty(this, main => main.IsSaving, out m_IsSaving);
            SaveProjectFileCommand = saveProjectFileCommand;

            ReactiveCommand<RxVoid, RxVoid> saveAsProjectFileCommand = ReactiveCommand.CreateFromTask(SaveAsProjectFileAsync, m_CanRunFileCommand);
            saveAsProjectFileCommand.IsExecuting.ToProperty(this, main => main.IsSavingAs, out m_IsSavingAs);
            SaveAsProjectFileCommand = saveAsProjectFileCommand;

            ReactiveCommand<RxVoid, RxVoid> importProjectScenarioFileCommand = ReactiveCommand.CreateFromTask(ImportProjectScenarioFileAsync, m_CanRunFileCommand);
            importProjectScenarioFileCommand.IsExecuting.ToProperty(this, main => main.IsImporting, out m_IsImporting);
            ImportProjectScenarioFileCommand = importProjectScenarioFileCommand;

            ReactiveCommand<RxVoid, RxVoid> exportProjectScenarioFileCommand = ReactiveCommand.CreateFromTask(ExportProjectScenarioFileAsync, m_CanRunFileCommand);
            exportProjectScenarioFileCommand.IsExecuting.ToProperty(this, main => main.IsExporting, out m_IsExporting);
            ExportProjectScenarioFileCommand = exportProjectScenarioFileCommand;

            ReactiveCommand<RxVoid, RxVoid> closeProjectCommand = ReactiveCommand.CreateFromTask(CloseProjectAsync, m_CanRunFileCommand);
            closeProjectCommand.IsExecuting.ToProperty(this, main => main.IsClosing, out m_IsClosing);
            CloseProjectCommand = closeProjectCommand;

            ReactiveCommand<string, RxVoid> openRecentProjectFileCommand = ReactiveCommand.CreateFromTask<string>(OpenRecentProjectFileAsync, m_CanRunFileCommand);
            OpenRecentProjectFileCommand = openRecentProjectFileCommand;

            // The open of a recovery copy is a file command too: no other one starts while it loads. No menu has it.
            m_OpenRecoveryCopyCommand = ReactiveCommand.CreateFromTask<RecoveryCopyModel, bool>(OpenRecoveryCopyInternalAsync, m_CanRunFileCommand);

            m_FileCommandsSub = Observable
                .CombineLatest(
                    openProjectFileCommand.IsExecuting,
                    openRecentProjectFileCommand.IsExecuting,
                    m_OpenRecoveryCopyCommand.IsExecuting,
                    saveProjectFileCommand.IsExecuting,
                    saveAsProjectFileCommand.IsExecuting,
                    importProjectScenarioFileCommand.IsExecuting,
                    exportProjectScenarioFileCommand.IsExecuting,
                    closeProjectCommand.IsExecuting)
                .Select(running => !running.Any(isRunning => isRunning))
                .DistinctUntilChanged()
                .Subscribe(m_CanRunFileCommand.OnNext);

            ClearRecentProjectFilePathsCommand = ReactiveCommand.CreateFromTask(ClearRecentProjectFilePathsAsync);
            RefreshRecentProjectFileMenuItems();

            ToggleShowDatesCommand = ReactiveCommand.Create(ToggleShowDates);
            ToggleUseClassicDatesCommand = ReactiveCommand.Create(ToggleUseClassicDates);

            ChangeNonWorkingDayModeCommand = ReactiveCommand.CreateFromTask<NonWorkingDayMode>(ChangeNonWorkingDayModeAsync);

            ToggleHideCostCommand = ReactiveCommand.Create(ToggleHideCost);
            ToggleHideBillingCommand = ReactiveCommand.Create(ToggleHideBilling);

            ToggleDefaultShowDatesCommand = ReactiveCommand.Create(ToggleDefaultShowDates);
            ToggleDefaultUseClassicDatesCommand = ReactiveCommand.Create(ToggleDefaultUseClassicDates);

            ChangeDefaultNonWorkingDayModeCommand = ReactiveCommand.CreateFromTask<NonWorkingDayMode>(ChangeDefaultNonWorkingDayModeAsync);

            ToggleDefaultHideCostCommand = ReactiveCommand.Create(ToggleDefaultHideCost);
            ToggleDefaultHideBillingCommand = ReactiveCommand.Create(ToggleDefaultHideBilling);

            ChangeThemeCommand = ReactiveCommand.CreateFromTask<string>(ChangeThemeAsync);
            SaveLayoutCommand = ReactiveCommand.CreateFromTask(SaveLayoutAsync);
            ResetLayoutCommand = ReactiveCommand.CreateFromTask(ResetLayoutAsync);

            CompileCommand = ReactiveCommand.CreateFromTask(ForceCompileAsync);
            ToggleAutoCompileCommand = ReactiveCommand.Create(ToggleAutoCompile);
            ToggleKeepRecoveryCopyCommand = ReactiveCommand.Create(ToggleKeepRecoveryCopy);
            TransitiveReductionCommand = ReactiveCommand.CreateFromTask(RunTransitiveReductionAsync);
            SyncTodayCommand = ReactiveCommand.Create(SyncToday);

            OpenDocumentationCommand = ReactiveCommand.CreateFromTask(OpenDocumentationAsync);
            OpenDonateCommand = ReactiveCommand.CreateFromTask(OpenDonateAsync);
            OpenMainPageCommand = ReactiveCommand.CreateFromTask(OpenMainPageAsync);
            OpenReportIssueCommand = ReactiveCommand.CreateFromTask(OpenReportIssueAsync);
            OpenViewLicenseCommand = ReactiveCommand.CreateFromTask(OpenViewLicenseAsync);
            OpenAboutCommand = ReactiveCommand.CreateFromTask(OpenAboutAsync);

            // The busy chrome (the loading overlay) is immediate for long-form
            // operations (project loads, scenario processing, layout work) but
            // delayed for the compile signal: quick auto-compiles finish well
            // inside the delay, so they never flip the overlay on and off -
            // which would otherwise restyle and re-lay-out large parts of the
            // window on every edit. Clearing is immediate, and rapid busy/idle
            // compile flips inside the delay window collapse to no visible
            // change at all.
            IObservable<bool> delayedCoreBusy = this
                .WhenAnyValue(main => main.m_CoreViewModel.IsBusy)
                .Select(isBusy => isBusy
                    ? Observable.Timer(TimeSpan.FromMilliseconds(250)).Select(_ => true)
                    : Observable.Return(false))
                .Switch();

            m_IsBusy = this
                .WhenAnyValue(
                    main => main.IsMainBusy,
                    main => main.m_ProjectScenarioManagerViewModel.IsBusy,
                    (isMainBusy, isProjectBusy) => isMainBusy || isProjectBusy)
                .CombineLatest(delayedCoreBusy, (isImmediateBusy, isDelayedCoreBusy) => isImmediateBusy || isDelayedCoreBusy)
                .DistinctUntilChanged()
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .ToProperty(this, main => main.IsBusy);

            m_IsProjectUpdated = this
                .WhenAnyValue(pm => pm.m_ProjectScenarioManagerViewModel.IsProjectUpdated)
                .ToProperty(this, pm => pm.IsProjectUpdated);

            m_IsProjectScenarioUpdated = this
                .WhenAnyValue(pm => pm.m_CoreViewModel.IsProjectScenarioUpdated)
                .ToProperty(this, pm => pm.IsProjectScenarioUpdated);

            m_ProjectHasChanges = this
                .WhenAnyValue(
                    pm => pm.IsProjectUpdated,
                    pm => pm.IsProjectScenarioUpdated,
                    (isProjectUpdated, isProjectScenarioUpdated) => isProjectUpdated || isProjectScenarioUpdated)
                .ToProperty(this, pm => pm.ProjectHasChanges);

            m_ProjectStart = this
                .WhenAnyValue(main => main.m_CoreViewModel.RequestedProjectStart)
                .ToProperty(this, main => main.ProjectStart);

            m_WorkStart = this
                .WhenAnyValue(
                    main => main.m_CoreViewModel.RequestedProjectStart,
                    main => main.m_CoreViewModel.ProjectStart,
                    (DateTimeOffset requestedStart, DateTimeOffset start) => requestedStart.Date == start.Date
                        ? string.Empty
                        : string.Format(System.Globalization.CultureInfo.CurrentCulture, Resource.ProjectPlan.Labels.Label_WorkStartsOn, start.DateTime))
                .ToProperty(this, main => main.WorkStart);

            m_Today = this
                .WhenAnyValue(main => main.m_CoreViewModel.Today)
                .ToProperty(this, main => main.Today);

            m_HasStaleOutputs = this
                .WhenAnyValue(main => main.m_CoreViewModel.HasStaleOutputs)
                .ToProperty(this, main => main.HasStaleOutputs);

            m_HasCompilationErrors = this
                .WhenAnyValue(main => main.m_CoreViewModel.HasCompilationErrors)
                .ToProperty(this, main => main.HasCompilationErrors);

            m_ShowDates = this
                .WhenAnyValue(main => main.m_CoreViewModel.DisplaySettingsViewModel.ShowDates)
                .ToProperty(this, main => main.ShowDates);

            m_UseClassicDates = this
                .WhenAnyValue(main => main.m_CoreViewModel.DisplaySettingsViewModel.UseClassicDates)
                .ToProperty(this, main => main.UseClassicDates);

            m_NonWorkingDayMode = this
                .WhenAnyValue(main => main.m_CoreViewModel.DisplaySettingsViewModel.NonWorkingDayMode)
                .ToProperty(this, main => main.NonWorkingDayMode);

            m_HideCost = this
                .WhenAnyValue(main => main.m_CoreViewModel.DisplaySettingsViewModel.HideCost)
                .ToProperty(this, main => main.HideCost);

            m_HideBilling = this
                .WhenAnyValue(main => main.m_CoreViewModel.DisplaySettingsViewModel.HideBilling)
                .ToProperty(this, main => main.HideBilling);

            m_DefaultShowDates = this
                .WhenAnyValue(main => main.m_CoreViewModel.DefaultShowDates)
                .ToProperty(this, main => main.DefaultShowDates);

            m_DefaultUseClassicDates = this
                .WhenAnyValue(main => main.m_CoreViewModel.DefaultUseClassicDates)
                .ToProperty(this, main => main.DefaultUseClassicDates);

            m_DefaultNonWorkingDayMode = this
                .WhenAnyValue(main => main.m_CoreViewModel.DefaultNonWorkingDayMode)
                .ToProperty(this, main => main.DefaultNonWorkingDayMode);

            m_DefaultHideCost = this
                .WhenAnyValue(main => main.m_CoreViewModel.DefaultHideCost)
                .ToProperty(this, main => main.DefaultHideCost);

            m_DefaultHideBilling = this
                .WhenAnyValue(main => main.m_CoreViewModel.DefaultHideBilling)
                .ToProperty(this, main => main.DefaultHideBilling);

            m_AutoCompile = this
                .WhenAnyValue(main => main.m_CoreViewModel.AutoCompile)
                .ToProperty(this, main => main.AutoCompile);

            m_SelectedTheme = this
                .WhenAnyValue(main => main.m_CoreViewModel.SelectedTheme)
                .ToProperty(this, main => main.SelectedTheme);

            m_BaseTheme = this
                .WhenAnyValue(main => main.m_CoreViewModel.BaseTheme)
                .ToProperty(this, main => main.BaseTheme);

            m_CoreViewModel.AutoCompile = true;

            ResetProject();
#if DEBUG
            DebugFactoryEvents(m_DockFactory);
#endif
            // The constructor does not restore the dock layout. The head calls RestoreLayout on the UI thread, after the
            // build of the view models, because a floating tab of the saved layout has a window.
        }

        #endregion

        #region Properties

        private IRootDock? m_Layout;
        public IRootDock? Layout
        {
            get => m_Layout;
            set => this.RaiseAndSetIfChanged(ref m_Layout, value);
        }

        private bool m_IsMainBusy;
        private bool IsMainBusy
        {
            get => m_IsMainBusy;
            set => this.RaiseAndSetIfChanged(ref m_IsMainBusy, value);
        }

        #endregion

        #region Private Methods

        private static void DebugFactoryEvents(IFactory factory)
        {
            factory.ActiveDockableChanged += (_, args) =>
            {
                Debug.WriteLine($"[ActiveDockableChanged] Title='{args.Dockable?.Title}'");
            };

            factory.FocusedDockableChanged += (_, args) =>
            {
                Debug.WriteLine($"[FocusedDockableChanged] Title='{args.Dockable?.Title}'");
            };

            factory.DockableAdded += (_, args) =>
            {
                Debug.WriteLine($"[DockableAdded] Title='{args.Dockable?.Title}'");
            };

            factory.DockableRemoved += (_, args) =>
            {
                Debug.WriteLine($"[DockableRemoved] Title='{args.Dockable?.Title}'");
            };

            factory.DockableClosed += (_, args) =>
            {
                Debug.WriteLine($"[DockableClosed] Title='{args.Dockable?.Title}'");
            };

            factory.DockableMoved += (_, args) =>
            {
                Debug.WriteLine($"[DockableMoved] Title='{args.Dockable?.Title}'");
            };

            factory.DockableSwapped += (_, args) =>
            {
                Debug.WriteLine($"[DockableSwapped] Title='{args.Dockable?.Title}'");
            };

            factory.DockablePinned += (_, args) =>
            {
                Debug.WriteLine($"[DockablePinned] Title='{args.Dockable?.Title}'");
            };

            factory.DockableUnpinned += (_, args) =>
            {
                Debug.WriteLine($"[DockableUnpinned] Title='{args.Dockable?.Title}'");
            };

            factory.WindowOpened += (_, args) =>
            {
                Debug.WriteLine($"[WindowOpened] Title='{args.Window?.Title}'");
            };

            factory.WindowClosed += (_, args) =>
            {
                Debug.WriteLine($"[WindowClosed] Title='{args.Window?.Title}'");
            };

            factory.WindowClosing += (_, args) =>
            {
                // NOTE: Set to True to cancel window closing.
#if false
                args.Cancel = true;
#endif
                Debug.WriteLine($"[WindowClosing] Title='{args.Window?.Title}', Cancel={args.Cancel}");
            };

            factory.WindowAdded += (_, args) =>
            {
                Debug.WriteLine($"[WindowAdded] Title='{args.Window?.Title}'");
            };

            factory.WindowRemoved += (_, args) =>
            {
                Debug.WriteLine($"[WindowRemoved] Title='{args.Window?.Title}'");
            };

            factory.WindowMoveDragBegin += (_, args) =>
            {
                // NOTE: Set to True to cancel window dragging.
#if false
                args.Cancel = true;
#endif
                Debug.WriteLine($"[WindowMoveDragBegin] Title='{args.Window?.Title}', Cancel={args.Cancel}, X='{args.Window?.X}', Y='{args.Window?.Y}'");
            };

            factory.WindowMoveDrag += (_, args) =>
            {
                Debug.WriteLine($"[WindowMoveDrag] Title='{args.Window?.Title}', X='{args.Window?.X}', Y='{args.Window?.Y}");
            };

            factory.WindowMoveDragEnd += (_, args) =>
            {
                Debug.WriteLine($"[WindowMoveDragEnd] Title='{args.Window?.Title}', X='{args.Window?.X}', Y='{args.Window?.Y}");
            };
        }

        private void ToggleShowDates() => ShowDates = !ShowDates;

        private void ToggleUseClassicDates() => UseClassicDates = !UseClassicDates;

        private async Task ChangeNonWorkingDayModeAsync(NonWorkingDayMode mode)
        {
            try
            {
                NonWorkingDayMode = mode;
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private void ToggleHideCost() => HideCost = !HideCost;

        private void ToggleHideBilling() => HideBilling = !HideBilling;

        private void ToggleDefaultShowDates() => DefaultShowDates = !DefaultShowDates;

        private void ToggleDefaultUseClassicDates() => DefaultUseClassicDates = !DefaultUseClassicDates;

        private async Task ChangeDefaultNonWorkingDayModeAsync(NonWorkingDayMode mode)
        {
            try
            {
                DefaultNonWorkingDayMode = mode;
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private void ToggleDefaultHideCost() => DefaultHideCost = !DefaultHideCost;

        private void ToggleDefaultHideBilling() => DefaultHideBilling = !DefaultHideBilling;

        private void ToggleAutoCompile() => AutoCompile = !AutoCompile;

        private void ToggleKeepRecoveryCopy() => KeepRecoveryCopy = !KeepRecoveryCopy;

        private void SyncToday() => Today = new DateTimeOffset(DateTime.Today);

        private async Task ProjectScenarioImportAsync(string filename) =>
            await Task.Run(() => ProjectScenarioImport(filename));

        private void ProjectScenarioImport(string filename)
        {
            m_Logger.LogInformation("Importing scenario from {ImportFile}", filename);
            long startTimestamp = Stopwatch.GetTimestamp();

            ProjectScenarioImportFormat format = FileFormatHelper.GetProjectScenarioImportFormat(filename);

            lock (m_Lock)
            {
                ProjectScenarioImportModel importModel;

                using (FileStream stream = FileStreamHelper.OpenImportFile(filename, format))
                {
                    importModel = m_CoreViewModel.ImportProjectScenarioFile(stream, format);
                }

                // The dock of the holidays reads each rule with a reader that knows less of RFC 5545 than the calendar, and a
                // rule that it cannot read ended the application (HolidayRuleCheck.FindReadProblem). The import then fails
                // before it changes anything.
                if (HolidayRuleCheck.FindImportProblem(importModel.Holidays) is string problem)
                {
                    throw new InvalidDataException(problem);
                }

                m_ProjectScenarioManagerViewModel.ProcessProjectScenarioImport(importModel);
            }

            m_Logger.LogInformation(
                "Imported scenario from {ImportFile} in {ElapsedMilliseconds}ms",
                filename,
                (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
        }

        private async Task ProjectScenarioExportAsync(string filename) =>
            await Task.Run(() => ProjectScenarioExport(filename));

        private void ProjectScenarioExport(string filename)
        {
            m_Logger.LogInformation("Exporting scenario to {ExportFile}", filename);
            long startTimestamp = Stopwatch.GetTimestamp();

            ProjectScenarioExportFormat format = FileFormatHelper.GetProjectScenarioExportFormat(filename);

            lock (m_Lock)
            {
                ProjectScenarioModel projectScenarioModel = m_CoreViewModel.BuildProjectScenario();
                FileStreamHelper.Save(
                    filename,
                    stream => m_CoreViewModel.ExportProjectScenarioFile(
                        projectScenarioModel,
                        m_CoreViewModel.ResourceSeriesSet,
                        m_CoreViewModel.TrackingSeriesSet,
                        ShowDates,
                        stream,
                        format));
            }

            m_Logger.LogInformation(
                "Exported scenario to {ExportFile} in {ElapsedMilliseconds}ms",
                filename,
                (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
        }

        // The project as a save writes it, built off the UI thread.
        public async Task<ProjectModel> BuildProjectAsync() => await Task.Run(BuildProject);

        private ProjectModel BuildProject()
        {
            lock (m_Lock)
            {
                return m_ProjectScenarioManagerViewModel.BuildProject();
            }
        }

        // The same project, built with no change to the project, for a recovery copy (ProjectRecovery). It gives the task
        // of the build as it is: no part of it comes back to the thread of the caller, which can be the UI thread at the
        // end of the application.
        public Task<ProjectModel> BuildProjectCopyAsync() => Task.Run(BuildProjectCopy);

        private ProjectModel BuildProjectCopy()
        {
            lock (m_Lock)
            {
                return m_ProjectScenarioManagerViewModel.BuildProjectCopy();
            }
        }

        // The two command entry points below report their own failures, because
        // nothing else will: a compilation that runs past its time budget is
        // abandoned and raises a GraphCompilationTimeoutException, and these are the
        // only compile paths not already wrapped by a caller that shows a dialog.
        private async Task ForceCompileAsync()
        {
            try
            {
                await Task.Run(async () =>
                {
                    // We force a revision of the trackers in case changes to
                    // activities or resources have occurred since the last compile.
                    m_CoreViewModel.ReviseTrackers();

                    await RunCompileAsync(); // Need to force a compilation here.
                });
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to compile");
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private async Task RunCompileAsync() => await Task.Run(m_CoreViewModel.RunCompile);

        private async Task RunAutoCompileAsync() => await Task.Run(m_CoreViewModel.RunAutoCompile);

        private async Task RunTransitiveReductionAsync()
        {
            try
            {
                await Task.Run(m_CoreViewModel.RunTransitiveReduction);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to run transitive reduction");
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        private void ResetProject()
        {
            lock (m_Lock)
            {
                m_ProjectScenarioManagerViewModel.ResetProject();
            }
        }

        private void RefreshRecentProjectFileMenuItems()
        {
            IReadOnlyList<string> recentPaths = m_SettingService.RecentProjectFilePaths;
            List<IRecentProjectFileMenuItemViewModel> menuItems = [];

            foreach (string recentPath in recentPaths)
            {
                // Menu headers treat a single underscore as an access key marker, so
                // underscores in the displayed path must be escaped by doubling them.
                // The command parameter and the full path carry the unescaped path.
                string header = recentPath.Replace(@"_", @"__");
                menuItems.Add(new RecentProjectFileMenuItemViewModel(header, OpenRecentProjectFileCommand, recentPath, recentPath));
            }

            if (menuItems.Count > 0)
            {
                // A "-" header is Avalonia's convention for a menu separator.
                menuItems.Add(new RecentProjectFileMenuItemViewModel(@"-", null, null, null));
                menuItems.Add(new RecentProjectFileMenuItemViewModel(
                    Resource.ProjectPlan.Menus.Menu_ClearRecentlyOpened,
                    ClearRecentProjectFilePathsCommand,
                    null,
                    null));
            }

            RecentProjectFileMenuItems = menuItems;
            HasRecentProjectFilePaths = recentPaths.Count > 0;
        }

        private async Task OpenProjectFileInternalAsync(string? filename)
        {
            if (!string.IsNullOrWhiteSpace(filename))
            {
                // The single funnel for all three open entry points (menu, recent list and
                // command-line argument), so one open produces one pair of log lines. The
                // opening line is what survives if the load then crashes or hangs.
                m_Logger.LogInformation("Opening project {ProjectFile}", filename);
                long startTimestamp = Stopwatch.GetTimestamp();

                ProjectModel projectModel;

                await using (FileStream stream = File.OpenRead(filename))
                {
                    projectModel = await m_ProjectFileOpen.OpenProjectFileAsync(stream);
                }

                ThrowIfHolidaysNotAllowed(projectModel);

                // First process the project. The load cascade (reset, scenario
                // processing, compile, output builds) must not run on the UI
                // thread, which the await above would otherwise resume on.
                await Task.Run(() => m_ProjectScenarioManagerViewModel.ProcessProject(projectModel));

                // Now bind the project title to the filename.
                m_SettingService.SetProjectFilePath(filename, bindTitleToFilename: true);
                m_SettingService.RecordRecentProjectFilePath(filename);
                RefreshRecentProjectFileMenuItems();
                m_ProjectScenarioManagerViewModel.IsReadyToReviseTitle = ReadyToRevise.Yes;

                m_Logger.LogInformation(
                    "Opened project {ProjectFile} in {ElapsedMilliseconds}ms",
                    filename,
                    (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
            }
        }

        // The desktop does no check before the load, as zpp does (PlanCheck). A holiday rule that repeats more often than each
        // day, or too many holidays, held the open for minutes, on a pool thread that nothing can stop (from the review of
        // src, test and pkg). A rule that the dock of the holidays cannot read ended the application. The open then fails with
        // the message, as for a file that cannot be read.
        private static void ThrowIfHolidaysNotAllowed(ProjectModel projectModel)
        {
            if (HolidayRuleCheck.FindProblem(projectModel) is string problem)
            {
                throw new InvalidDataException(problem);
            }
        }

        private async Task SaveProjectFileInternalAsync(string? filename)
        {
            if (string.IsNullOrWhiteSpace(filename))
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    Resource.ProjectPlan.Messages.Message_EmptyFilename);
            }
            else
            {
                m_Logger.LogInformation("Saving project {ProjectFile}", filename);
                long startTimestamp = Stopwatch.GetTimestamp();

                // The save sets no busy state, and so the user can change the plan while it writes the file. A change
                // that comes after the save took its copy of the project is not in the file. The two counters are read
                // before the copy (ARCHITECTURE section 9): if one of them moved, the marks of a change stay, so that
                // the title shows the change and the next save writes it.
                int scenarioUpdateRevision = m_CoreViewModel.ProjectScenarioUpdateRevision;
                int projectUpdateRevision = m_ProjectScenarioManagerViewModel.ProjectUpdateRevision;

                ProjectModel projectModel = await BuildProjectAsync();
                await FileStreamHelper.SaveAsync(filename, stream => m_ProjectFileSave.SaveProjectFileAsync(projectModel, stream));

                if (scenarioUpdateRevision == m_CoreViewModel.ProjectScenarioUpdateRevision
                    && projectUpdateRevision == m_ProjectScenarioManagerViewModel.ProjectUpdateRevision)
                {
                    // Clear the node markers BEFORE the scenario flag: the nodes'
                    // IsUpdated latch subscriptions observe the flag, so clearing
                    // the flag first would interleave their (async) delivery with
                    // the reset - the ordering half of the stale-asterisk race the
                    // latch-only stream in ManagedNodeViewModel closes.
                    CascadeDiagnostics.RecordMarker(@"Save: file written; ResetManagedNodes begin");
                    m_ProjectScenarioManagerViewModel.ResetManagedNodes();
                    CascadeDiagnostics.RecordMarker(@"Save: ResetManagedNodes end; clearing IsProjectScenarioUpdated");
                    m_CoreViewModel.IsProjectScenarioUpdated = false;
                    CascadeDiagnostics.RecordMarker(@"Save: clearing IsProjectUpdated");
                    m_ProjectScenarioManagerViewModel.IsProjectUpdated = false;
                }
                else
                {
                    CascadeDiagnostics.RecordMarker(@"Save: file written; the plan changed during the save, and the marks stay");
                    m_Logger.LogInformation("The project changed while {ProjectFile} was saved, and so it keeps its marks of a change", filename);
                }

                m_SettingService.SetProjectFilePath(filename, bindTitleToFilename: true);
                m_SettingService.RecordRecentProjectFilePath(filename);
                RefreshRecentProjectFileMenuItems();
                m_ProjectScenarioManagerViewModel.IsReadyToReviseTitle = ReadyToRevise.Yes;

                m_Logger.LogInformation(
                    "Saved project {ProjectFile} in {ElapsedMilliseconds}ms",
                    filename,
                    (long)Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
            }
        }

        private async Task ChangeThemeAsync(string theme)
        {
            try
            {
                SelectedTheme = theme ?? Resource.ProjectPlan.Themes.Theme_Default;
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        #endregion

        #region IMainViewModel Members

        private string m_ProjectTitle;
        public string ProjectTitle
        {
            get => m_ProjectTitle;
            private set
            {
                m_ProjectTitle = value;
                this.RaisePropertyChanged();
            }
        }

        private bool m_HasRecentProjectFilePaths;
        public bool HasRecentProjectFilePaths
        {
            get => m_HasRecentProjectFilePaths;
            private set
            {
                m_HasRecentProjectFilePaths = value;
                this.RaisePropertyChanged();
            }
        }

        private IReadOnlyList<IRecentProjectFileMenuItemViewModel> m_RecentProjectFileMenuItems;
        public IReadOnlyList<IRecentProjectFileMenuItemViewModel> RecentProjectFileMenuItems
        {
            get => m_RecentProjectFileMenuItems;
            private set
            {
                m_RecentProjectFileMenuItems = value;
                this.RaisePropertyChanged();
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_IsBusy;
        public bool IsBusy => m_IsBusy.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsOpening;
        public bool IsOpening => m_IsOpening.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsSaving;
        public bool IsSaving => m_IsSaving.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsSavingAs;
        public bool IsSavingAs => m_IsSavingAs.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsImporting;
        public bool IsImporting => m_IsImporting.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsExporting;
        public bool IsExporting => m_IsExporting.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsClosing;
        public bool IsClosing => m_IsClosing.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsProjectUpdated;
        public bool IsProjectUpdated => m_IsProjectUpdated.Value;

        private readonly ObservableAsPropertyHelper<bool> m_IsProjectScenarioUpdated;
        public bool IsProjectScenarioUpdated => m_IsProjectScenarioUpdated.Value;

        private readonly ObservableAsPropertyHelper<bool> m_ProjectHasChanges;
        public bool ProjectHasChanges => m_ProjectHasChanges.Value;

        private readonly ObservableAsPropertyHelper<DateTimeOffset> m_ProjectStart;
        public DateTimeOffset ProjectStart
        {
            get => m_ProjectStart.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.RequestedProjectStart = value;
            }
        }

        // The day on which the work starts, as the note after the picker of the start shows it: the first working day on the
        // start or after it. Empty when it is the start itself.
        private readonly ObservableAsPropertyHelper<string> m_WorkStart;
        public string WorkStart => m_WorkStart.Value;

        private readonly ObservableAsPropertyHelper<DateTimeOffset> m_Today;
        public DateTimeOffset Today
        {
            get => m_Today.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.Today = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_HasStaleOutputs;
        public bool HasStaleOutputs => m_HasStaleOutputs.Value;

        private readonly ObservableAsPropertyHelper<bool> m_HasCompilationErrors;
        public bool HasCompilationErrors => m_HasCompilationErrors.Value;

        private readonly ObservableAsPropertyHelper<bool> m_ShowDates;
        public bool ShowDates
        {
            get => m_ShowDates.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.ShowDates = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_UseClassicDates;
        public bool UseClassicDates
        {
            get => m_UseClassicDates.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.UseClassicDates = value;
            }
        }

        private readonly ObservableAsPropertyHelper<NonWorkingDayMode> m_NonWorkingDayMode;
        public NonWorkingDayMode NonWorkingDayMode
        {
            get => m_NonWorkingDayMode.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.NonWorkingDayMode = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_HideCost;
        public bool HideCost
        {
            get => m_HideCost.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.HideCost = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_HideBilling;
        public bool HideBilling
        {
            get => m_HideBilling.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DisplaySettingsViewModel.HideBilling = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_DefaultShowDates;
        public bool DefaultShowDates
        {
            get => m_DefaultShowDates.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DefaultShowDates = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_DefaultUseClassicDates;
        public bool DefaultUseClassicDates
        {
            get => m_DefaultUseClassicDates.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DefaultUseClassicDates = value;
            }
        }

        private readonly ObservableAsPropertyHelper<NonWorkingDayMode> m_DefaultNonWorkingDayMode;
        public NonWorkingDayMode DefaultNonWorkingDayMode
        {
            get => m_DefaultNonWorkingDayMode.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DefaultNonWorkingDayMode = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_DefaultHideCost;
        public bool DefaultHideCost
        {
            get => m_DefaultHideCost.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DefaultHideCost = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_DefaultHideBilling;
        public bool DefaultHideBilling
        {
            get => m_DefaultHideBilling.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.DefaultHideBilling = value;
            }
        }

        private readonly ObservableAsPropertyHelper<bool> m_AutoCompile;
        public bool AutoCompile
        {
            get => m_AutoCompile.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.AutoCompile = value;
            }
        }

        private readonly ObservableAsPropertyHelper<string> m_SelectedTheme;
        // The setting is the value. The settings service writes it to the settings file.
        public bool KeepRecoveryCopy
        {
            get => m_SettingService.KeepRecoveryCopy;
            set
            {
                if (m_SettingService.KeepRecoveryCopy != value)
                {
                    m_SettingService.KeepRecoveryCopy = value;
                    this.RaisePropertyChanged();
                }
            }
        }

        public string SelectedTheme
        {
            get => m_SelectedTheme.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.SelectedTheme = value;
            }
        }

        private readonly ObservableAsPropertyHelper<BaseTheme> m_BaseTheme;
        public BaseTheme BaseTheme
        {
            get => m_BaseTheme.Value;
            set
            {
                lock (m_Lock) m_CoreViewModel.BaseTheme = value;
            }
        }

        public ICommand OpenProjectFileCommand { get; }

        public ICommand OpenRecentProjectFileCommand { get; }

        public ICommand ClearRecentProjectFilePathsCommand { get; }

        public ICommand SaveProjectFileCommand { get; }

        public ICommand SaveAsProjectFileCommand { get; }

        public ICommand ImportProjectScenarioFileCommand { get; }

        public ICommand ExportProjectScenarioFileCommand { get; }

        public ICommand CloseProjectCommand { get; }

        public ICommand ToggleShowDatesCommand { get; }

        public ICommand ToggleUseClassicDatesCommand { get; }

        public ICommand ChangeNonWorkingDayModeCommand { get; }

        public ICommand ToggleHideCostCommand { get; }

        public ICommand ToggleHideBillingCommand { get; }

        public ICommand ToggleDefaultShowDatesCommand { get; }

        public ICommand ToggleDefaultUseClassicDatesCommand { get; }

        public ICommand ChangeDefaultNonWorkingDayModeCommand { get; }

        public ICommand ToggleDefaultHideCostCommand { get; }

        public ICommand ToggleDefaultHideBillingCommand { get; }

        public ICommand ChangeThemeCommand { get; }

        public ICommand SaveLayoutCommand { get; }

        public ICommand ResetLayoutCommand { get; }

        public ICommand CompileCommand { get; }

        public ICommand ToggleAutoCompileCommand { get; }

        public ICommand ToggleKeepRecoveryCopyCommand { get; }

        public ICommand TransitiveReductionCommand { get; }

        public ICommand SyncTodayCommand { get; }

        public ICommand OpenDocumentationCommand { get; }

        public ICommand OpenDonateCommand { get; }

        public ICommand OpenMainPageCommand { get; }

        public ICommand OpenReportIssueCommand { get; }

        public ICommand OpenViewLicenseCommand { get; }

        public ICommand OpenAboutCommand { get; }

        public void SaveLayout()
        {
            // The command calls this method on the UI thread, because the Dock objects belong to that thread. The other
            // holders of m_Lock do not read the layout, and thus this method does not take the lock.

            // Docks.
            //DockSerializer serializer = new(m_ServiceProvider);
            string layoutContent = m_DockSerializer.Serialize(Layout);
            m_SettingService.DockLayout = layoutContent;

            // DataGrids.
            m_DataGridLayoutManager.SaveDataGridModels();
        }

        public async Task SaveLayoutAsync()
        {
            try
            {
                IsMainBusy = true;
                SaveLayout();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
            finally
            {
                IsMainBusy = false;
            }
        }

        public void RestoreLayout()
        {
            // The head calls this method on the UI thread, after the build of the view models. The start of a layout makes
            // the window of each floating tab, and a window belongs to the UI thread. The other holders of m_Lock do not
            // read the layout, and thus this method does not take the lock.

            // Docks.
            IRootDock? layout = null;
            string layoutContent = m_SettingService.DockLayout;

            if (!string.IsNullOrWhiteSpace(layoutContent))
            {
                //DockSerializer serializer = new(m_ServiceProvider);
                try
                {
                    layout = m_DockSerializer.Deserialize<RootDock>(layoutContent);
                }
                catch (Exception ex)
                {
                    // The persisted dock layout is corrupt or incompatible - reset to default.
                    m_Logger.LogWarning(ex, "Could not read the saved dock layout, and so the default layout is in use");
                    layout = null;
                }
            }

            if (layout is not null)
            {
                // A layout persisted by an earlier app version may lack tools
                // that the current version adds. Discard it in that case so the
                // default layout is used and the new tools actually appear.
                IRootDock? defaultLayout = m_DockFactory.CreateLayout();

                if (defaultLayout is not null
                    && !DockLayoutHelper.CollectToolIds(defaultLayout).IsSubsetOf(DockLayoutHelper.CollectToolIds(layout)))
                {
                    m_Logger.LogWarning("The saved dock layout does not have each tool of this version, and so the default layout is in use");
                    layout = defaultLayout;
                }
                else if (InitSavedLayout(layout))
                {
                    Layout = layout;
                    return;
                }
                else
                {
                    layout = null;
                }
            }

            // The default layout. An exception from it goes to the caller: the application cannot start without a layout.
            layout ??= m_DockFactory.CreateLayout();

            if (layout is not null)
            {
                m_DockFactory.InitLayout(layout);
            }

            Layout = layout;

            // DataGrids.
            // DataGrids are restored automatically during initialization.
        }

        // Starts a saved layout. A saved layout that cannot start does not stop the start of the application: the windows
        // that it showed before the exception close, and the caller uses the default layout.
        private bool InitSavedLayout(IRootDock layout)
        {
            try
            {
                m_DockFactory.InitLayout(layout);
                return true;
            }
            catch (Exception ex)
            {
                m_Logger.LogWarning(ex, "Could not start the saved dock layout, and so the default layout is in use");
                ExitWindows(layout);
                return false;
            }
        }

        private void ExitWindows(IRootDock layout)
        {
            foreach (IDockWindow window in layout.Windows?.ToList() ?? [])
            {
                try
                {
                    // The exit keeps the place and the size of the window in the layout, and then it closes the window.
                    window.Exit();
                }
                catch (Exception ex)
                {
                    m_Logger.LogWarning(ex, "Could not close a window of the saved dock layout");
                }
            }
        }

        public void CloseLayout()
        {
            lock (m_Lock)
            {
                if (Layout is IDock dock)
                {
                    if (dock.Close.CanExecute(null))
                    {
                        dock.Close.Execute(null);
                    }
                }
            }
        }

        public void ResetLayout()
        {
            // The command calls this method on the UI thread, because the Dock objects belong to that thread. The close of
            // the layout reads the size of each floating window, and the new layout makes the views of the tabs. The other
            // holders of m_Lock do not read the layout, and thus this method does not take the lock.

            // Docks.
            if (Layout is not null)
            {
                if (Layout.Close.CanExecute(null))
                {
                    Layout.Close.Execute(null);
                }
            }

            IRootDock? layout = m_DockFactory.CreateLayout();
            if (layout is not null)
            {
                Layout = layout;
                m_DockFactory.InitLayout(layout);
            }

            // DataGrids.
            m_DataGridLayoutManager.ResetDataGridModels();
        }

        public async Task ResetLayoutAsync()
        {
            try
            {
                IsMainBusy = true;
                ResetLayout();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
            finally
            {
                IsMainBusy = false;
            }
        }

        public async Task OpenProjectFileAsync()
        {
            try
            {
                if (ProjectHasChanges)
                {
                    bool confirmation = await m_DialogService.ShowConfirmationAsync(
                        Resource.ProjectPlan.Titles.Title_ProjectUnsavedChanges,
                        string.Empty,
                        Resource.ProjectPlan.Messages.Message_ProjectUnsavedChanges);

                    if (!confirmation)
                    {
                        return;
                    }
                }
                string directory = m_SettingService.ProjectDirectory;
                string? filename = await m_DialogService.ShowOpenFileDialogAsync(directory, s_ProjectFileFilters);
                await OpenProjectFileInternalAsync(filename);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to open project");
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
                ResetProject();
            }
        }

        public async Task<bool> OpenRecoveryCopyAsync(RecoveryCopyModel copy)
        {
            ArgumentNullException.ThrowIfNull(copy);
            return await m_OpenRecoveryCopyCommand.Execute(copy);
        }

        private async Task<bool> OpenRecoveryCopyInternalAsync(RecoveryCopyModel copy)
        {
            try
            {
                m_Logger.LogInformation("Opening the recovery copy {RecoveryFile} of {ProjectFile}", copy.Filename, copy.ProjectFile);
                ProjectModel projectModel;

                await using (FileStream stream = File.OpenRead(copy.Filename))
                {
                    projectModel = await m_ProjectFileOpen.OpenProjectFileAsync(stream);
                }

                ThrowIfHolidaysNotAllowed(projectModel);

                // Off the UI thread, as each load is.
                await Task.Run(() => m_ProjectScenarioManagerViewModel.ProcessProject(projectModel));

                // The project has the name and the folder of the file that it is a copy of, and its title is not bound to
                // that file. Thus, a save asks where to write, and the file of the user changes only when the user says
                // so. A copy of a project with a title and no file has that title: the service takes a title as the name
                // of a file without its extension, and a title can hold a full stop, so the title gets the extension.
                if (!string.IsNullOrWhiteSpace(copy.ProjectFile))
                {
                    m_SettingService.SetProjectFilePath(copy.ProjectFile, bindTitleToFilename: false);
                }
                else if (!string.IsNullOrWhiteSpace(copy.Title))
                {
                    m_SettingService.SetProjectTitle($@"{copy.Title}.{Resource.ProjectPlan.Filters.Filter_ProjectFileExtension}");
                    m_SettingService.IsTitleBoundToFilename = false;
                }

                // The copy holds changes that no file of the user holds: the title shows it, and the close asks.
                m_ProjectScenarioManagerViewModel.IsProjectUpdated = true;
                m_ProjectScenarioManagerViewModel.IsReadyToReviseTitle = ReadyToRevise.Yes;
                m_Logger.LogInformation("Opened the recovery copy {RecoveryFile}", copy.Filename);
                return true;
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to open the recovery copy {RecoveryFile}", copy.Filename);
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
                ResetProject();
                return false;
            }
        }

        public async Task OpenProjectFileAsync(string? filename)
        {
            try
            {
                if (ProjectHasChanges)
                {
                    bool confirmation = await m_DialogService.ShowConfirmationAsync(
                        Resource.ProjectPlan.Titles.Title_ProjectUnsavedChanges,
                        string.Empty,
                        Resource.ProjectPlan.Messages.Message_ProjectUnsavedChanges);

                    if (!confirmation)
                    {
                        return;
                    }
                }

                await OpenProjectFileInternalAsync(filename);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to open project {ProjectFile}", filename);
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
                ResetProject();
            }
        }

        public async Task OpenRecentProjectFileAsync(string? filename)
        {
            try
            {
                if (ProjectHasChanges)
                {
                    bool confirmation = await m_DialogService.ShowConfirmationAsync(
                        Resource.ProjectPlan.Titles.Title_ProjectUnsavedChanges,
                        string.Empty,
                        Resource.ProjectPlan.Messages.Message_ProjectUnsavedChanges);

                    if (!confirmation)
                    {
                        return;
                    }
                }

                await OpenProjectFileInternalAsync(filename);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to open recent project {ProjectFile}", filename);
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);

                // The file could not be opened (e.g. deleted, renamed or on a
                // disconnected drive), so drop it from the recently opened list.
                if (!string.IsNullOrWhiteSpace(filename))
                {
                    m_SettingService.RemoveRecentProjectFilePath(filename);
                    RefreshRecentProjectFileMenuItems();
                }

                ResetProject();
            }
        }

        public async Task ClearRecentProjectFilePathsAsync()
        {
            try
            {
                bool confirmation = await m_DialogService.ShowConfirmationAsync(
                    Resource.ProjectPlan.Titles.Title_ClearRecentlyOpened,
                    string.Empty,
                    Resource.ProjectPlan.Messages.Message_ClearRecentlyOpened);

                if (!confirmation)
                {
                    return;
                }

                m_SettingService.ClearRecentProjectFilePaths();
                RefreshRecentProjectFileMenuItems();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task SaveProjectFileAsync()
        {
            try
            {
                string projectTitle = m_SettingService.ProjectTitle;

                if (string.IsNullOrWhiteSpace(projectTitle)
                    || !m_SettingService.IsTitleBoundToFilename)
                {
                    await SaveAsProjectFileAsync();
                    return;
                }

                string directory = m_SettingService.ProjectDirectory;
                string filename = Path.Combine(directory, projectTitle);
                filename = $@"{filename}.{Resource.ProjectPlan.Filters.Filter_ProjectFileExtension}";
                await SaveProjectFileInternalAsync(filename);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to save project");
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task SaveAsProjectFileAsync()
        {
            try
            {
                string directory = m_SettingService.ProjectDirectory;
                string projectTitle = m_SettingService.ProjectTitle;
                string? filename = await m_DialogService.ShowSaveFileDialogAsync(projectTitle, directory, s_ProjectFileFilters);

                if (string.IsNullOrWhiteSpace(filename))
                {
                    return;
                }

                await SaveProjectFileInternalAsync(filename);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to save project under a new name");
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task ImportProjectScenarioFileAsync()
        {
            try
            {
                if (IsProjectScenarioUpdated)
                {
                    bool confirmation = await m_DialogService.ShowConfirmationAsync(
                        Resource.ProjectPlan.Titles.Title_ScenarioUnsavedChanges,
                        string.Empty,
                        Resource.ProjectPlan.Messages.Message_ScenarioUnsavedChanges);

                    if (!confirmation)
                    {
                        return;
                    }
                }
                string directory = m_SettingService.ProjectDirectory;
                string? filename = await m_DialogService.ShowOpenFileDialogAsync(directory, s_ImportFileFilters);

                if (!string.IsNullOrWhiteSpace(filename))
                {
                    try
                    {
                        await ProjectScenarioImportAsync(filename);
                    }
                    catch (ScenarioImportException ex)
                    {
                        // The file was read in full and found to have problems, and nothing of it was imported.
                        m_Logger.LogError(ex, "Failed to import scenario: {ProblemCount} problems in {ImportFile}", ex.TotalCount, filename);
                        await ImportProblemsPresenter.ShowAsync(m_DialogService, ex, filename, directory);
                        return;
                    }

                    await RunAutoCompileAsync();
                }
            }
            catch (Exception ex)
            {
                // An import takes the place of the scenario on show only, and so the project stays open whatever the
                // failure. An import that fails part way goes back to the scenario that it replaced, and an import whose
                // compilation runs past its budget stays whole (ARCHITECTURE section 7 rule 16).
                m_Logger.LogError(ex, "Failed to import scenario");
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task ExportProjectScenarioFileAsync()
        {
            try
            {
                string title = m_SettingService.ProjectTitle;
                title = string.IsNullOrWhiteSpace(title) ? Resource.ProjectPlan.Titles.Title_UntitledProject : title;

                Guid projectScenarioId = m_SettingService.ScenarioId;
                IManagedNodeViewModel? managedNode = m_ProjectScenarioManagerViewModel.GetNode(projectScenarioId);

                if (managedNode is not null)
                {
                    title = $@"{title}-{managedNode.Name}";
                }

                string directory = m_SettingService.ProjectDirectory;
                string? filename = await m_DialogService.ShowSaveFileDialogAsync(title, directory, s_ExportFileFilters);

                if (!string.IsNullOrWhiteSpace(filename))
                {
                    await ProjectScenarioExportAsync(filename);
                }
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to export scenario");
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task CloseProjectAsync()
        {
            try
            {
                if (ProjectHasChanges)
                {
                    bool confirmation = await m_DialogService.ShowConfirmationAsync(
                        Resource.ProjectPlan.Titles.Title_ProjectUnsavedChanges,
                        string.Empty,
                        Resource.ProjectPlan.Messages.Message_ProjectUnsavedChanges);

                    if (!confirmation)
                    {
                        return;
                    }
                }
                m_Logger.LogInformation("Closing project");
                await Task.Run(ResetProject);
            }
            catch (Exception ex)
            {
                m_Logger.LogError(ex, "Failed to close project");
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
                await Task.Run(ResetProject);
            }
        }

        public async Task OpenDocumentationAsync()
        {
            try
            {
                UriHelper.OpenDocumentation();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task OpenDonateAsync()
        {
            try
            {
                UriHelper.OpenDonate();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task OpenMainPageAsync()
        {
            try
            {
                UriHelper.OpenMainPage();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task OpenReportIssueAsync()
        {
            try
            {
                UriHelper.OpenReportIssue();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task OpenViewLicenseAsync()
        {
            try
            {
                UriHelper.OpenViewLicense();
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        public async Task OpenAboutAsync()
        {
            try
            {
                var about = new StringBuilder();
                about.AppendLine($"{Resource.ProjectPlan.Labels.Label_Version} {AppVersion.Text}");
                about.AppendLine();
                about.AppendLine($"{Resource.ProjectPlan.Labels.Label_Copyright}, {Resource.ProjectPlan.Labels.Label_Author}");
                about.AppendLine();
                about.AppendLine(Resource.ProjectPlan.Messages.Message_ThirdPartyNotices);

                await m_DialogService.ShowInfoAsync(
                    title: Resource.ProjectPlan.Titles.Title_ProjectPlan,
                    header: Resource.ProjectPlan.Titles.Title_ProjectPlan,
                    height: double.NaN,
                    width: 350,
                    message: about.ToString(),
                    showMainPageLink: true);
            }
            catch (Exception ex)
            {
                await m_DialogService.ShowErrorAsync(
                    Resource.ProjectPlan.Titles.Title_Error,
                    string.Empty,
                    ex.Message);
            }
        }

        #endregion

        #region IStartSubscriptions Members

        public void StartSubscriptions()
        {
            if (!m_SubscriptionLifetime.TryStart())
            {
                return;
            }

            // Arming the title is an edge, not a level, and the chain follows a counter,
            // TitleRevision, that every arm increments. IsReadyToReviseTitle cannot be the
            // input: a WhenAnyValue chain drops a value that has not changed, and the flag
            // is never cleared, so once it was Yes every later arm was lost, and a project
            // that was closed or loaded without an edit kept its old title until an edit
            // changed ProjectHasChanges. (The flag used to be cleared from inside the
            // selector, which made a projection mutate one of its own inputs and so
            // re-enter the chain it belongs to. A counter has no such write.) The title is
            // recomputed from live setting-service state every time either input is
            // raised, and can never go stale.
            m_ProjectTitleUpdateSub = this
                .WhenAnyValue(
                    main => main.ProjectHasChanges,
                    main => main.m_ProjectScenarioManagerViewModel.TitleRevision,
                    (projectHasChanges, titleRevision) =>
                    {
                        string newTitle = ProjectTitle;

                        if (titleRevision != 0
                            || projectHasChanges)
                        {
                            string projectTitle = m_SettingService.ProjectTitle;
                            string scenarioTitle = m_SettingService.ScenarioTitle;
                            Guid projectScenarioId = m_SettingService.ScenarioId;

                            string scenario = projectScenarioId.ToShortString();
                            if (!string.IsNullOrWhiteSpace(scenarioTitle))
                            {
                                scenario = scenarioTitle;
                            }

                            newTitle = $@"{(projectHasChanges ? "*" : string.Empty)}{(string.IsNullOrWhiteSpace(projectTitle) ? Resource.ProjectPlan.Titles.Title_UntitledProject : projectTitle)} - {scenario} - {Resource.ProjectPlan.Titles.Title_ProjectPlan} {AppVersion.Text}";
                        }

                        return newTitle;
                    })
                // The title is a bound window property, so the assignment belongs on the
                // UI thread. This used to run on the taskpool, which raised
                // PropertyChanged for a binding to Window.Title from a background
                // thread; it survived on Win32 because SetWindowText posts rather than
                // blocks, but nothing guaranteed it, and the browser head has no
                // taskpool thread to run it on. The title itself is still computed at
                // emission time by the selector above, so nothing moved onto the UI
                // thread except the assignment.
                .ObserveOn(RxSchedulers.MainThreadScheduler)
                .Subscribe(projectTitle =>
                {
                    ProjectTitle = projectTitle;
                });
        }

        #endregion

        #region IKillSubscriptions Members

        public void KillSubscriptions()
        {
            m_SubscriptionLifetime.Kill();
            m_ProjectTitleUpdateSub?.Dispose();
        }

        #endregion

        #region IDisposable Members

        private bool m_Disposed = false;

        protected virtual void Dispose(bool disposing)
        {
            if (m_Disposed)
            {
                return;
            }

            if (disposing)
            {
                KillSubscriptions();
                m_IsBusy?.Dispose();
                m_IsOpening?.Dispose();
                m_IsSaving?.Dispose();
                m_IsSavingAs?.Dispose();
                m_IsImporting?.Dispose();
                m_IsExporting?.Dispose();
                m_IsClosing?.Dispose();
                m_FileCommandsSub?.Dispose();
                m_CanRunFileCommand?.Dispose();
                m_IsProjectUpdated?.Dispose();
                m_IsProjectScenarioUpdated?.Dispose();
                m_ProjectHasChanges?.Dispose();
                m_ProjectStart?.Dispose();
                m_WorkStart?.Dispose();
                m_Today?.Dispose();
                m_HasStaleOutputs?.Dispose();
                m_HasCompilationErrors?.Dispose();
                m_ShowDates?.Dispose();
                m_UseClassicDates?.Dispose();
                m_NonWorkingDayMode?.Dispose();
                m_HideCost?.Dispose();
                m_HideBilling?.Dispose();
                m_DefaultShowDates?.Dispose();
                m_DefaultUseClassicDates?.Dispose();
                m_DefaultNonWorkingDayMode?.Dispose();
                m_DefaultHideCost?.Dispose();
                m_DefaultHideBilling?.Dispose();
                m_AutoCompile?.Dispose();
                m_OpenRecoveryCopyCommand?.Dispose();
                m_SelectedTheme?.Dispose();
                m_BaseTheme?.Dispose();
                m_DataGridLayoutManager?.Dispose();
            }

            m_Disposed = true;
        }

        public void Dispose()
        {
            // Dispose of unmanaged resources.
            Dispose(true);
            // Suppress finalization.
            GC.SuppressFinalize(this);
        }

        #endregion
    }
}
