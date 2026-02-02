using System;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using DayflowSharp.Services;
using Microsoft.Win32;
using System.Threading;

namespace DayflowSharp
{
    public partial class App : System.Windows.Application
    {
        public IServiceProvider Services { get; private set; } = null!;
        private System.Threading.Mutex? _mutex;

        private int _shutdownFlushOnce;

        private RecordingHostService? _recording;
        private BackupService? _backup;
        private AnalysisSchedulerService? _analysis;
        private AppDatabase? _database;
        private DatabaseCheckpointService? _dbCheckpoint;
        private StorageService? _storage;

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
            _storage = Services.GetRequiredService<StorageService>();
            _database = Services.GetRequiredService<AppDatabase>();
            _database.Initialize();
            _dbCheckpoint = Services.GetRequiredService<DatabaseCheckpointService>();
            _dbCheckpoint.Start();

            _recording = Services.GetRequiredService<RecordingHostService>();
            _backup = Services.GetRequiredService<BackupService>();
            _analysis = Services.GetRequiredService<AnalysisSchedulerService>();

            _recording.Start();
            _backup.Start();
            _analysis.Start();

            // Best-effort: handle Windows logoff/reboot/shutdown.
            try { SystemEvents.SessionEnding += OnSystemSessionEnding; } catch { }

            base.OnStartup(e);
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            TryFlushForSystemShutdown("WPF SessionEnding");
            base.OnSessionEnding(e);
        }

        private void OnSystemSessionEnding(object? sender, SessionEndingEventArgs e)
        {
            TryFlushForSystemShutdown("SystemEvents.SessionEnding");
        }

        private void TryFlushForSystemShutdown(string reason)
        {
            // Ensure we only run once even if multiple events fire.
            if (Interlocked.Exchange(ref _shutdownFlushOnce, 1) == 1) return;

            try
            {
                Logger.Info($"Shutdown flush started ({reason}).");
            }
            catch { }

            // Minimal requirement: ensure DB state is persisted.
            try { _analysis?.Dispose(); } catch { }
            try { _recording?.Dispose(); } catch { }
            try { _dbCheckpoint?.Dispose(); } catch { }
            try { _storage?.FlushPendingWrites(); } catch { }

            try
            {
                Logger.Info("Shutdown flush finished.");
            }
            catch { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Ensure buffered writes flush even on normal exit.
            TryFlushForSystemShutdown("App Exit");

            try { _analysis?.Dispose(); } catch { }
            try { _recording?.Dispose(); } catch { }
            try { _dbCheckpoint?.Dispose(); } catch { }
            try { _database?.Dispose(); } catch { }

            try { SystemEvents.SessionEnding -= OnSystemSessionEnding; } catch { }
            base.OnExit(e);
        }

        private void ConfigureServices(IServiceCollection services)
        {
            // Register Mapperly Mapper
            services.AddSingleton<Mappers.ActivityMapper>();

            // Register config and services
            services.AddSingleton<Config>(_ => Config.Load());
            services.AddSingleton<Services.AppDatabase>();
            services.AddSingleton<Services.DatabaseCheckpointService>();
            services.AddSingleton<Services.IMemoryMediaStore, Services.MemoryMediaStore>();
            services.AddSingleton<Services.StorageService>(sp => new Services.StorageService(
                Config.ConfigDir,
                sp.GetRequiredService<Mappers.ActivityMapper>(),
                sp.GetRequiredService<Services.IMemoryMediaStore>(),
                sp.GetRequiredService<Services.AppDatabase>()));

            // Register IMessenger (CommunityToolkit) so ViewModels and Views can communicate
            services.AddSingleton<IMessenger>(_ => WeakReferenceMessenger.Default);

            // UI services (used by ViewModels)
            services.AddSingleton<Services.IDialogService, Services.WpfDialogService>();
            services.AddSingleton<Services.IFileDialogService, Services.WpfFileDialogService>();
            services.AddSingleton<Services.IAppLifetimeService, Services.AppLifetimeService>();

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
