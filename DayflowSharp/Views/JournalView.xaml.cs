using System.Windows.Controls;

namespace DayflowSharp.Views
{
    public partial class JournalView : System.Windows.Controls.UserControl
    {
        public JournalView()
        {
            InitializeComponent();
            if (System.Windows.Application.Current is App app)
            {
                var vm = app.Services.GetService(typeof(ViewModels.JournalViewModel)) as ViewModels.JournalViewModel;
                if (vm != null) this.DataContext = vm;
            }
        }
    }
}
