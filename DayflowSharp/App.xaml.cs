using System;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;

namespace DayflowSharp
{
    public partial class App : System.Windows.Application
    {
        public IServiceProvider Services { get; private set; } = null!;

        protected override void OnStartup(StartupEventArgs e)
        {
            var services = new ServiceCollection();
            ConfigureServices(services);
            Services = services.BuildServiceProvider();
            base.OnStartup(e);
        }

        private void ConfigureServices(IServiceCollection services)
        {
            // Register config and services
            services.AddSingleton<Config>(_ => Config.Load());
            services.AddSingleton<Services.StorageService>(_ => new Services.StorageService(Config.ConfigDir));

            // Register IMessenger (CommunityToolkit) so ViewModels and Views can communicate
            services.AddSingleton<IMessenger>(_ => WeakReferenceMessenger.Default);

            // Register PlaybackService that uses IMessenger
            services.AddSingleton<Services.PlaybackService>();
            services.AddSingleton<Services.IPlaybackService>(sp => sp.GetRequiredService<Services.PlaybackService>());

            // Register view models
            services.AddSingleton<ViewModels.SettingsViewModel>();
            services.AddSingleton<ViewModels.DashboardViewModel>();
            services.AddSingleton<ViewModels.TimelineViewModel>();
            services.AddSingleton<ViewModels.JournalViewModel>();
        }
    }
}
