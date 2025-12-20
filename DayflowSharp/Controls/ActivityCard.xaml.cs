using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Diagnostics;

namespace DayflowSharp
{
    public partial class ActivityCard : System.Windows.Controls.UserControl
    {
        private string? _videoPath;
        public ActivityCard()
        {
            InitializeComponent();
        }

        public void Bind(string title, DateTime start, DateTime end, string filePath, string summary = "", string category = "other")
        {
            TitleText.Text = title;
            TimeText.Text = $"{start:yyyy-MM-dd} / {start:HH:mm} - {end:HH:mm}";
            DurationText.Text = $"{Math.Round((end - start).TotalMinutes)} 分钟";
            SummaryText.Text = summary.Length > 150 ? summary.Substring(0, 147) + "..." : summary;
            FullSummary.Text = summary;
            _videoPath = filePath;
            if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            {
                InnerPlayer.Source = new Uri(filePath);
                InnerPlayer.Visibility = Visibility.Collapsed; // initially hidden until expanded
                InnerControls.Visibility = Visibility.Collapsed;
            }

            // set accent color based on category
            System.Windows.Media.Color color = System.Windows.Media.Colors.LightGray;
            try
            {
                if (!string.IsNullOrEmpty(category))
                {
                    switch (category.ToLowerInvariant())
                    {
                        case "communication": color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#5DADE2"); break;
                        case "coding": color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#58D68D"); break;
                        case "meeting": color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F5B041"); break;
                        default: color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#CCCCCC"); break;
                    }
                }
            }
            catch { color = System.Windows.Media.Colors.LightGray; }
            AccentRect.Fill = new SolidColorBrush(color);
        }

        private void ExpandBtn_Click(object sender, RoutedEventArgs e)
        {
            if (ExpandedPanel.Visibility == Visibility.Collapsed)
            {
                ExpandedPanel.Visibility = Visibility.Visible;
                FullSummary.Visibility = Visibility.Visible;
                InnerPlayer.Visibility = Visibility.Visible;
                InnerControls.Visibility = Visibility.Visible;
                ExpandBtn.Content = "收起";
                if (!string.IsNullOrEmpty(_videoPath) && File.Exists(_videoPath))
                {
                    InnerPlayer.Source = new Uri(_videoPath);
                }
            }
            else
            {
                ExpandedPanel.Visibility = Visibility.Collapsed;
                FullSummary.Visibility = Visibility.Collapsed;
                InnerPlayer.Visibility = Visibility.Collapsed;
                InnerControls.Visibility = Visibility.Collapsed;
                ExpandBtn.Content = "展开";
            }
        }

        private void InnerPlay_Click(object sender, RoutedEventArgs e)
        {
            try { InnerPlayer.Play(); } catch { }
        }

        private void InnerStop_Click(object sender, RoutedEventArgs e)
        {
            try { InnerPlayer.Stop(); } catch { }
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_videoPath) && File.Exists(_videoPath))
            {
                var dir = Path.GetDirectoryName(_videoPath) ?? Config.ConfigDir;
                try { Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true }); } catch { }
            }
        }
    }
}
