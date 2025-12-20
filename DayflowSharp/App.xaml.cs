using System;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using DayflowSharp.Services;

namespace DayflowSharp
{
    public partial class App : System.Windows.Application
    {
        public IServiceProvider Services { get; private set; } = null!;
        private System.Threading.Mutex? _mutex;

        private RecordingHostService? _recording;
        private BackupService? _backup;
        private AnalysisSchedulerService? _analysis;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Ensure we read the same persistent DB/config regardless of build output folder.
            AppPaths.MigrateIfNeeded();

            const string appName = "DayflowSharp_SingleInstance_Mutex";
            bool createdNew;
            _mutex = new System.Threading.Mutex(true, appName, out createdNew);

            if (!createdNew)
            {
                System.Windows.MessageBox.Show("Dayflow is already running.", "Dayflow", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                Shutdown();
                return;
            }

            var services = new ServiceCollection();
            ConfigureServices(services);
            Services = services.BuildServiceProvider();

            // Start background services
            _recording = Services.GetRequiredService<RecordingHostService>();
            _backup = Services.GetRequiredService<BackupService>();
            _analysis = Services.GetRequiredService<AnalysisSchedulerService>();

            _recording.Start();
            _backup.Start();
            _analysis.Start();

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { _analysis?.Dispose(); } catch { }
            try { _recording?.Dispose(); } catch { }
            base.OnExit(e);
        }

        private void ConfigureServices(IServiceCollection services)
        {
            // Register Mapperly Mapper
            services.AddSingleton<Mappers.ActivityMapper>();

            // Register config and services
            services.AddSingleton<Config>(_ => Config.Load());
            services.AddSingleton<Services.StorageService>(sp => new Services.StorageService(Config.ConfigDir, sp.GetRequiredService<Mappers.ActivityMapper>()));

            // Register IMessenger (CommunityToolkit) so ViewModels and Views can communicate
            services.AddSingleton<IMessenger>(_ => WeakReferenceMessenger.Default);

            // UI services (used by ViewModels)
            services.AddSingleton<Services.IDialogService, Services.WpfDialogService>();
            services.AddSingleton<Services.IFileDialogService, Services.WpfFileDialogService>();
            services.AddSingleton<Services.IAppLifetimeService, Services.AppLifetimeService>();

            // Register PlaybackService that uses IMessenger
            services.AddSingleton<Services.PlaybackService>();
            services.AddSingleton<Services.IPlaybackService>(sp => sp.GetRequiredService<Services.PlaybackService>());

            // Background services
            services.AddSingleton<RecordingHostService>();
            services.AddSingleton<BackupService>();
            services.AddSingleton<AnalysisSchedulerService>();

            // Register view models
            services.AddSingleton<ViewModels.SettingsViewModel>();
            services.AddSingleton<ViewModels.DashboardViewModel>();
            services.AddSingleton<ViewModels.TimelineViewModel>();
            services.AddSingleton<ViewModels.JournalViewModel>();
            services.AddSingleton<ViewModels.LogsViewModel>();
        }
    }
}
