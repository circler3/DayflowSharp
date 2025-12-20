using System;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using DayflowSharp.Services.UI;

namespace DayflowSharp
{
    public partial class App : System.Windows.Application
    {
        public IServiceProvider Services { get; private set; } = null!;
        private System.Threading.Mutex? _mutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            const string appName = "DayflowSharp_SingleInstance_Mutex";
            bool createdNew;
            _mutex = new System.Threading.Mutex(true, appName, out createdNew);

            if (!createdNew)
            {
                System.Windows.MessageBox.Show("DayflowSharp is already running.", "DayflowSharp", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                Shutdown();
                return;
            }

            var services = new ServiceCollection();
            ConfigureServices(services);
            Services = services.BuildServiceProvider();
            base.OnStartup(e);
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

            // Register PlaybackService that uses IMessenger
            services.AddSingleton<Services.PlaybackService>();
            services.AddSingleton<Services.IPlaybackService>(sp => sp.GetRequiredService<Services.PlaybackService>());

            // Cross-UI abstractions (WPF implementations)
            services.AddSingleton<IUserDialogService, Services.WpfUserDialogService>();
            services.AddSingleton<IFileDialogService, Services.WpfFileDialogService>();
            services.AddSingleton<IAppLifetimeService, Services.WpfAppLifetimeService>();

            // Register view models
            services.AddSingleton<ViewModels.SettingsViewModel>();
            services.AddSingleton<ViewModels.DashboardViewModel>();
            services.AddSingleton<ViewModels.TimelineViewModel>();
            services.AddSingleton<ViewModels.JournalViewModel>();
        }
    }
}
