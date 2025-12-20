using System.Windows;
using WControls = System.Windows.Controls;

namespace DayflowSharp.Views
{
    public partial class DashboardView : WControls.UserControl
    {
        public DashboardView()
        {
            InitializeComponent();

            // Resolve ViewModel from DI if present
            if (System.Windows.Application.Current is App app)
            {
                var vm = app.Services.GetService(typeof(ViewModels.DashboardViewModel)) as ViewModels.DashboardViewModel;
                if (vm != null) this.DataContext = vm;
            }
        }
    }
}
