using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace DayflowSharp.ViewModels
{
    public class ActivityViewModel : INotifyPropertyChanged
    {
        private bool _isExpanded;
        public string Title { get; }
        public DateTime Start { get; }
        public DateTime End { get; }
        public string FilePath { get; }
        public string Summary { get; }

        public string CategoryName { get; }
        public string CategoryColor { get; }

        public double DurationMinutes => (End - Start).TotalMinutes;
        public string TimeRange => $"{Start:HH:mm} - {End:HH:mm}";

        public System.Windows.Media.Brush CategoryBrush { get; private set; }

        public bool IsExpanded
        {
            get => _isExpanded;
            set { _isExpanded = value; OnPropertyChanged(); }
        }

        public ICommand PlayCommand { get; }
        public ICommand OpenFolderCommand { get; }
        public ICommand ToggleExpandCommand { get; }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ActivityViewModel(string title, DateTime start, DateTime end, string filePath, string summary, string categoryName, string categoryColor,
            Action<ActivityViewModel>? playAction, Action<ActivityViewModel>? openAction, Action<ActivityViewModel>? toggleAction)
        {
            Title = title;
            Start = start;
            End = end;
            FilePath = filePath;
            Summary = summary;

            CategoryName = categoryName ?? string.Empty;
            CategoryColor = categoryColor ?? string.Empty;

            CategoryBrush = GetBrushForCategoryString(CategoryColor, CategoryName);

            PlayCommand = new RelayCommand(_ => playAction?.Invoke(this));
            OpenFolderCommand = new RelayCommand(_ => openAction?.Invoke(this));
            ToggleExpandCommand = new RelayCommand(_ => {
                IsExpanded = !IsExpanded;
                toggleAction?.Invoke(this);
            });
        }

        private static System.Windows.Media.Brush GetBrushForCategoryString(string colorString, string categoryName)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(colorString))
                {
                    // accept formats like #RRGGBB or #AARRGGBB
                    var col = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(colorString);
                    return new System.Windows.Media.SolidColorBrush(col);
                }

                // fallback to a color by category name
                switch ((categoryName ?? "").ToLowerInvariant())
                {
                    case "communication": return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#5DADE2"));
                    case "coding": return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#58D68D"));
                    case "meeting": return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F5B041"));
                    default: return new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#CCCCCC"));
                }
            }
            catch
            {
                return System.Windows.Media.Brushes.LightGray;
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
