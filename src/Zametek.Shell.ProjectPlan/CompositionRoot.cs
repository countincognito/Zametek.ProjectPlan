using Autofac;
using Autofac.Extensions.DependencyInjection;
using Dock.Model.Core;
using Dock.Serializer;
using Microsoft.Extensions.Logging;
using Serilog.Extensions.Logging;
using Splat;
using Splat.Autofac;
using System;
using Zametek.Contract.ProjectPlan;
using Zametek.Graphs.Avalonia;
using Zametek.View.ProjectPlan;
using Zametek.ViewModel.ProjectPlan;

namespace Zametek.Shell.ProjectPlan
{
    public static class CompositionRoot
    {
        private static ContainerBuilder? s_Builder;
        private static AutofacDependencyResolver? s_Resolver;

        public static IContainer Container { get; private set; } = null!;

        // Configure() must run before BuildAvaloniaApp().UseReactiveUI(...) so that
        // AutofacDependencyResolver is the active AppLocator when ReactiveUI registers
        // its plugins (ICreatesObservableForProperty, binders, etc.) - otherwise those
        // registrations land in the default ModernDependencyResolver and are lost when
        // we later swap in the Autofac one.
        //
        // Everything registered below is common to every head. The three services that
        // cannot be - because they either touch a file system, own a window, or need a
        // JVM - arrive through platformModule instead, which each head supplies:
        //
        //   ISettingService                 where settings, dock layout and grid layouts persist
        //   IDialogService                  how message boxes and file pickers are presented
        //   IMicrosoftProjectFileImporter   MPXJ on desktop; unavailable in the browser, where
        //                                   IKVM has no WebAssembly runtime image to load
        //
        // A head that forgets one of them does not fail here: Autofac reports the missing
        // service on first resolve, naming the interface and the type that wanted it.
        public static void Configure(Module platformModule)
        {
            ArgumentNullException.ThrowIfNull(platformModule);

            s_Builder = new ContainerBuilder();

            // The view models start their reactive pipelines when the container has built them, not when they are
            // built: see IStartSubscriptions.
            s_Builder.RegisterModule<StartSubscriptionsModule>();

            s_Resolver = s_Builder.UseAutofacDependencyResolver();
            s_Resolver.InitializeSplat();

            s_Builder.RegisterModule(platformModule);

            s_Builder.Register(c => new AutofacServiceProvider(c.Resolve<ILifetimeScope>()))
                .As<IServiceProvider>()
                .InstancePerLifetimeScope();

            // Logging. View-models take an ILogger<T> and so depend only on the
            // Microsoft.Extensions.Logging abstraction, never on Serilog itself - which is
            // what lets the headless CLI satisfy the same constructors from its generic
            // host without any extra registration. This bridges that abstraction to the
            // Serilog logger the app configures in App.OnFrameworkInitializationCompleted.
            // SerilogLoggerFactory with no logger reads the static Log.Logger afresh on
            // each write, so this registration neither depends on Serilog having been
            // configured by the time the container is built nor keeps the logger alive
            // past Log.CloseAndFlush() at shutdown.
            s_Builder.Register(c => new SerilogLoggerFactory())
                .As<ILoggerFactory>()
                .SingleInstance();
            s_Builder.RegisterGeneric(typeof(Logger<>))
                .As(typeof(ILogger<>))
                .SingleInstance();

            // Services and ViewModels.
            s_Builder.RegisterInstance(TimeProvider.System);
            // Where the view models put work that only the UI thread may do. This head has one, so
            // both of these are Avalonia's dispatcher; a headless host runs the same work inline.
            s_Builder.RegisterType<AvaloniaUIDispatcher>()
                .As<IUIDispatcher>()
                .As<AvaloniaUIDispatcher>()
                .SingleInstance();
            s_Builder.RegisterType<AvaloniaGraphDispatcher>()
                .As<IGraphDispatcher>()
                .As<AvaloniaGraphDispatcher>()
                .SingleInstance();
            s_Builder.RegisterType<DateTimeCalculator>()
                .As<IDateTimeCalculator>()
                .As<DateTimeCalculator>()
                .SingleInstance();
            s_Builder.RegisterType<MsaglGraphLayoutEngine>()
                .As<IGraphLayoutEngine>()
                .As<MsaglGraphLayoutEngine>()
                .SingleInstance();
            s_Builder.RegisterType<XlsxScenarioFileImporter>()
                .As<IXlsxScenarioFileImporter>()
                .As<XlsxScenarioFileImporter>()
                .SingleInstance();
            s_Builder.RegisterType<ProjectScenarioFileImport>()
                .As<IProjectScenarioFileImport>()
                .As<ProjectScenarioFileImport>()
                .SingleInstance();
            s_Builder.RegisterType<ScottPlotImageExporter>()
                .As<IScottPlotImageExporter>()
                .As<ScottPlotImageExporter>()
                .SingleInstance();
            s_Builder.RegisterType<XlsxScenarioFileExporter>()
                .As<IXlsxScenarioFileExporter>()
                .As<XlsxScenarioFileExporter>()
                .SingleInstance();
            s_Builder.RegisterType<ProjectScenarioFileExport>()
                .As<IProjectScenarioFileExport>()
                .As<ProjectScenarioFileExport>()
                .SingleInstance();
            s_Builder.RegisterType<ProjectFileOpen>()
                .As<IProjectFileOpen>()
                .As<ProjectFileOpen>()
                .SingleInstance();
            s_Builder.RegisterType<ProjectFileSave>()
                .As<IProjectFileSave>()
                .As<ProjectFileSave>()
                .SingleInstance();
            s_Builder.RegisterType<GraphCompilationService>()
                .As<IGraphCompilationService>()
                .As<GraphCompilationService>()
                .SingleInstance();
            s_Builder.RegisterType<ResourceSchedulingService>()
                .As<IResourceSchedulingService>()
                .As<ResourceSchedulingService>()
                .SingleInstance();
            s_Builder.RegisterType<MetricCalculationService>()
                .As<IMetricCalculationService>()
                .As<MetricCalculationService>()
                .SingleInstance();
            s_Builder.RegisterType<CoreViewModel>()
                .As<ICoreViewModel>()
                .As<CoreViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<ActivitiesManagerViewModel>()
                .As<IActivitiesManagerViewModel>()
                .As<ActivitiesManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<EffortTrackingManagerViewModel>()
                .As<IEffortTrackingManagerViewModel>()
                .As<EffortTrackingManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<ProgressTrackingManagerViewModel>()
                .As<IProgressTrackingManagerViewModel>()
                .As<ProgressTrackingManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<ArrowGraphManagerViewModel>()
                .As<IArrowGraphManagerViewModel>()
                .As<ArrowGraphManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<VertexGraphManagerViewModel>()
                .As<IVertexGraphManagerViewModel>()
                .As<VertexGraphManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<ResourceChartManagerViewModel>()
                .As<IResourceChartManagerViewModel>()
                .As<ResourceChartManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<GanttChartManagerViewModel>()
                .As<IGanttChartManagerViewModel>()
                .As<GanttChartManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<EarnedValueChartManagerViewModel>()
                .As<IEarnedValueChartManagerViewModel>()
                .As<EarnedValueChartManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<MetricManagerViewModel>()
                .As<IMetricManagerViewModel>()
                .As<MetricManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<ResourceMetricManagerViewModel>()
                .As<IResourceMetricManagerViewModel>()
                .As<ResourceMetricManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<OutputManagerViewModel>()
                .As<IOutputManagerViewModel>()
                .As<OutputManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<GraphSettingsManagerViewModel>()
                .As<IGraphSettingsManagerViewModel>()
                .As<GraphSettingsManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<ResourceSettingsManagerViewModel>()
                .As<IResourceSettingsManagerViewModel>()
                .As<ResourceSettingsManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<WorkStreamSettingsManagerViewModel>()
                .As<IWorkStreamSettingsManagerViewModel>()
                .As<WorkStreamSettingsManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<HolidaySettingsManagerViewModel>()
                .As<IHolidaySettingsManagerViewModel>()
                .As<HolidaySettingsManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<ProjectScenarioManagerViewModel>()
                .As<IProjectScenarioManagerViewModel>()
                .As<ProjectScenarioManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<ScenarioChartManagerViewModel>()
                .As<IScenarioChartManagerViewModel>()
                .As<ScenarioChartManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<SimulationChartManagerViewModel>()
                .As<ISimulationChartManagerViewModel>()
                .As<SimulationChartManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<SimulationManagerViewModel>()
                .As<ISimulationManagerViewModel>()
                .As<SimulationManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<SimulationMetricManagerViewModel>()
                .As<ISimulationMetricManagerViewModel>()
                .As<SimulationMetricManagerViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<MainViewModel>()
                .As<IMainViewModel>()
                .As<MainViewModel>()
                .SingleInstance();
            s_Builder.RegisterType<DockFactory>()
                .As<IFactory>()
                .As<DockFactory>()
                .SingleInstance();
            s_Builder.RegisterType<DockSerializer>()
                .As<IDockSerializer>()
                .As<DockSerializer>()
                .SingleInstance();

            // Views.
            // Docked views must be transient: the ViewLocator resolves them from this
            // container, and Dock re-materialises a dockable's content whenever it is
            // floated, redocked, or the layout is reset. A singleton Control cannot live
            // in two visual trees, so reparenting a shared instance leaves the previous
            // location blank. InstancePerDependency hands out a fresh Control per resolve.
            s_Builder.RegisterType<ActivitiesManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<EffortTrackingManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<ProgressTrackingManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<ArrowGraphManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<VertexGraphManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<ResourceChartManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<GanttChartManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<EarnedValueChartManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<MetricManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<ResourceMetricManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<OutputManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<GraphSettingsManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<ResourceSettingsManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<WorkStreamSettingsManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<HolidaySettingsManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<ProjectScenarioManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<ScenarioChartManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<SimulationChartManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<SimulationManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<SimulationMetricManagerView>()
                .AsSelf()
                .InstancePerDependency();
            s_Builder.RegisterType<MainView>()
                .AsSelf()
                .SingleInstance();

            s_Builder.RegisterInstance(new Data.ProjectPlan.VersionMapper());
            s_Builder.RegisterInstance(new ViewModel.ProjectPlan.ProjectPlanMapper());
            s_Builder.RegisterInstance(new View.ProjectPlan.ProjectPlanMapper());

            s_Builder.RegisterType<CommitEditHandler>()
                .As<ICommitEditHandler>()
                .As<CommitEditHandler>()
                .SingleInstance();

            s_Builder.RegisterType<DataGridLayoutManager>()
                .As<IDataGridLayoutManager>()
                .As<DataGridLayoutManager>()
                .SingleInstance();

            s_Builder.RegisterType<DataGridScrollManager>()
                .As<IDataGridScrollManager>()
                .As<DataGridScrollManager>()
                .SingleInstance();
        }

        public static void Build()
        {
            // Before any view-model exists: the chart view-models build their plots as they are
            // constructed below, and each plot takes its font as it is built.
            ChartFonts.Register();

            Container = s_Builder!.Build();
            s_Resolver!.SetLifetimeScope(Container);

            // Construct the main view-model graph here, on the splash screen's
            // background thread: the first resolution runs every view-model
            // constructor plus the initial empty-scenario reset and compile,
            // which must not land on the UI thread when the app resolves the
            // singleton later. The dock layout is not part of the build: the
            // head calls RestoreLayout on the UI thread after it, because a
            // floating tab of the saved layout has a window.
            Container.Resolve<IMainViewModel>();
        }
    }
}
