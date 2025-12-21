using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Diagnostics;
using System.Collections.ObjectModel;

// ViewModels
using DayflowSharp.ViewModels;
using DayflowSharp.Models;

// WPF-specific aliases
using WpfBrushes = System.Windows.Media.Brushes;
using CommunityToolkit.Mvvm.Messaging;
using DayflowSharp.Services;

namespace DayflowSharp.Views
{
    public partial class TimelineView : System.Windows.Controls.UserControl
    {
        private DispatcherTimer _previewTimer;
        private bool _suppressPreviewSliderUpdate;

        public TimelineView()
        {
            InitializeComponent();

            _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _previewTimer.Tick += (s, e) => UpdatePreviewSliderFromPlayer();

            // DataContext is auto-wired via ViewModelLocator.AutoWireViewModel in XAML.
            // Keep messenger registration independent from how the ViewModel is created.
            if (System.Windows.Application.Current is App app)
            {
                var messenger = app.Services.GetService(typeof(IMessenger)) as IMessenger;
                if (messenger != null)
                {
                    messenger.Register<PlaybackMessage>(this, (r, msg) => OnPlayRequested(msg.Path));
                }
            }
        }

        private void OnPlayRequested(string? path)
        {
            // marshal to UI thread
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (string.IsNullOrEmpty(path))
                {
                    try { PreviewPlayer.Stop(); _previewTimer.Stop(); } catch { }
                    return;
                }

                if (path.StartsWith("memimg://", StringComparison.OrdinalIgnoreCase))
                {
                    // memimg:// is image-only; no video playback.
                    try { PreviewPlayer.Stop(); _previewTimer.Stop(); } catch { }
                    return;
                }

                try
                {
                    PreviewPlayer.Source = new Uri(path);
                    PreviewPlayer.Play();
                    _previewTimer.Start();
                }
                catch { }
            }));
        }

        private void PreviewPlay_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                PreviewPlayer.Play();
                _previewTimer.Start();
            }
            catch { }
        }

        private void PreviewStop_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                PreviewPlayer.Stop();
                _previewTimer.Stop();
                _suppressPreviewSliderUpdate = true;
                if (PreviewSlider != null) PreviewSlider.Value = 0;
                _suppressPreviewSliderUpdate = false;
            }
            catch { }
        }

        private void PreviewPlayer_MediaOpened(object sender, RoutedEventArgs e)
        {
            try
            {
                var dur = PreviewPlayer.NaturalDuration;
                if (dur.HasTimeSpan)
                {
                    PreviewSlider.Minimum = 0;
                    PreviewSlider.Maximum = dur.TimeSpan.TotalSeconds;
                }
            }
            catch { }
        }

        private void UpdatePreviewSliderFromPlayer()
        {
            if (_suppressPreviewSliderUpdate) return;
            try
            {
                var pos = PreviewPlayer.Position.TotalSeconds;
                _suppressPreviewSliderUpdate = true;
                PreviewSlider.Value = pos;
                _suppressPreviewSliderUpdate = false;
            }
            catch { }
        }

        private void PreviewSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressPreviewSliderUpdate) return;
            try
            {
                PreviewPlayer.Position = TimeSpan.FromSeconds(PreviewSlider.Value);
            }
            catch { }
        }
    }
}
