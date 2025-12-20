using System.ComponentModel;
using WControls = System.Windows.Controls;
using DayflowSharp.ViewModels;
using LiveChartsCore.SkiaSharpView.WinForms;
using System.Windows.Forms;

namespace DayflowSharp.Views
{
    public partial class DashboardView : WControls.UserControl
    {
        private readonly CartesianChart _trendChart;
        private DashboardViewModel? _vm;

        public DashboardView()
        {
            InitializeComponent();

            _trendChart = new CartesianChart();
            _trendChart.Dock = DockStyle.Fill;
            TrendChartHost.Child = _trendChart;

            DataContextChanged += (_, _) =>
            {
                if (_vm != null)
                {
                    _vm.PropertyChanged -= OnVmPropertyChanged;
                }

                _vm = DataContext as DashboardViewModel;
                if (_vm != null)
                {
                    _vm.PropertyChanged += OnVmPropertyChanged;
                    ApplyChartBindings();
                }
            };
        }

        private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DashboardViewModel.TrendSeries)
                || e.PropertyName == nameof(DashboardViewModel.TrendXAxes)
                || e.PropertyName == nameof(DashboardViewModel.TrendYAxes))
            {
                ApplyChartBindings();
            }
        }

        private void ApplyChartBindings()
        {
            if (_vm == null)
            {
                return;
            }

            var t = _trendChart.GetType();
            t.GetProperty("Series")?.SetValue(_trendChart, _vm.TrendSeries);
            t.GetProperty("XAxes")?.SetValue(_trendChart, _vm.TrendXAxes);
            t.GetProperty("YAxes")?.SetValue(_trendChart, _vm.TrendYAxes);
        }
    }
}
