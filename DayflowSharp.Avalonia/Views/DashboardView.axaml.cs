using System;
using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Avalonia;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using DayflowSharp.ViewModels;

namespace DayflowSharp.Avalonia.Views;

public partial class DashboardView : UserControl
{
    private DashboardPageViewModel? _vm;

    public DashboardView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) =>
        {
            if (_vm != null)
            {
                _vm.PropertyChanged -= OnVmPropertyChanged;
            }

            _vm = DataContext as DashboardPageViewModel;
            if (_vm != null)
            {
                _vm.PropertyChanged += OnVmPropertyChanged;
                UpdateTrendChart();
            }
        };
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DashboardPageViewModel.TrendValues)
            || e.PropertyName == nameof(DashboardPageViewModel.TrendLabels)
            || e.PropertyName == nameof(DashboardPageViewModel.TrendUnitText))
        {
            UpdateTrendChart();
        }
    }

    private void UpdateTrendChart()
    {
        if (_vm == null)
        {
            return;
        }

        var chart = this.FindControl<CartesianChart>("TrendChart");
        if (chart == null)
        {
            return;
        }

        var values = _vm.TrendValues?.ToArray() ?? Array.Empty<double>();
        var labels = _vm.TrendLabels?.ToArray() ?? Array.Empty<string>();

        var stroke = new SolidColorPaint(new SKColor(33, 150, 243)) { StrokeThickness = 3 };
        var fill = new SolidColorPaint(new SKColor(33, 150, 243, 50));

        chart.Series = new ISeries[]
        {
            new LineSeries<double>
            {
                Values = values,
                GeometrySize = 6,
                LineSmoothness = 0.5,
                Stroke = stroke,
                Fill = fill,
                GeometryStroke = stroke,
                GeometryFill = new SolidColorPaint(new SKColor(255, 255, 255))
            }
        };

        chart.XAxes = new Axis[]
        {
            new()
            {
                Labels = labels,
                SeparatorsPaint = new SolidColorPaint(SKColors.Transparent),
                LabelsPaint = new SolidColorPaint(SKColors.Gray),
                TextSize = 11
            }
        };

        Func<double, string> labeler = _vm.TrendUnitText == "分钟"
            ? v => v.ToString("F0")
            : v => v.ToString("F1");

        chart.YAxes = new Axis[]
        {
            new()
            {
                MinLimit = 0,
                Labeler = labeler,
                SeparatorsPaint = new SolidColorPaint(new SKColor(240, 240, 240)),
                LabelsPaint = new SolidColorPaint(SKColors.Gray),
                TextSize = 11
            }
        };
    }
}
