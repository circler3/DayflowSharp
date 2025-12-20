using DayflowSharp.Services;
using System;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace DayflowSharp
{
    public partial class MainWindow : Window
    {
        private NotifyIcon? _trayIcon;
        private Config _config;

        public MainWindow()
        {
            InitializeComponent();
            _config = Config.Load();
            SetupTray();

            this.Loaded += (s, e) => { 
                InitializeEmbeddedViews();
            };
        }

        private void InitializeEmbeddedViews()
        {
            // Wire up SettingsViewModel save event (MVVM)
            if (SettingsViewControl != null && SettingsViewControl.DataContext is ViewModels.SettingsViewModel svm)
            {
                svm.ConfigSaved += (s, e) => { _config = Config.Load(); UpdateDashboard(); };
            }

            // Refresh dashboard VM via command if present
            if (DashboardViewControl != null && DashboardViewControl.DataContext is ViewModels.DashboardViewModel dvm)
            {
                dvm.RefreshCommand.Execute(null);
            }
        }

        private void UpdateDashboard()
        {
            // trigger refresh on DashboardViewModel if available
            if (this.FindName("DashboardViewControl") is DayflowSharp.Views.DashboardView dv && dv.DataContext is ViewModels.DashboardViewModel dvm)
            {
                dvm.RefreshCommand.Execute(null);
            }
        }

        public Config GetConfig() => _config;

        protected override void OnClosed(EventArgs e)
        {
            try
            {
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                }
            }
            catch
            {
                // ignore
            }
            finally
            {
                _trayIcon = null;
            }

            base.OnClosed(e);
        }

        private void SetupTray()
        {
            Icon appIcon = SystemIcons.Application;
            try
            {
                var iconUri = new Uri("pack://application:,,,/Assets/App.ico");
                var streamInfo = System.Windows.Application.GetResourceStream(iconUri);
                if (streamInfo != null)
                {
                    appIcon = new Icon(streamInfo.Stream);
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Failed to load tray icon: {ex.Message}");
            }

            _trayIcon = new NotifyIcon
            {
                Icon = appIcon,
                Text = "DayflowSharp",
                Visible = true
            };
            var contextMenu = new ContextMenuStrip();
            contextMenu.Items.Add("Show", null, (s, e) => Show());
            contextMenu.Items.Add("Exit", null, (s, e) => {
                if (_trayIcon != null) _trayIcon.Visible = false;
                System.Windows.Application.Current.Shutdown();
            });
            _trayIcon.ContextMenuStrip = contextMenu;
        }
    
    }
}
