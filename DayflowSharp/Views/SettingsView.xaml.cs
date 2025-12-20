using System;
using System.Windows;
using WControls = System.Windows.Controls;
using DayflowSharp.ViewModels;

namespace DayflowSharp.Views
{
    public partial class SettingsView : WControls.UserControl
    {
        public SettingsView()
        {
            InitializeComponent();

            // Attempt to obtain SettingsViewModel from DI container if available
            if (System.Windows.Application.Current is App app && app.Services != null)
            {
                try
                {
                    var svm = app.Services.GetService(typeof(ViewModels.SettingsViewModel)) as ViewModels.SettingsViewModel;
                    if (svm != null)
                    {
                        this.DataContext = svm;
                    }
                }
                catch { }
            }

            // If DataContext wasn't set by DI or the ViewModelLocator, fall back to creating one
            if (this.DataContext == null)
            {
                // Try ViewModelLocator to auto-wire (handles more cases), otherwise create directly
                try
                {
                    // ViewModelLocator is invoked by the attached property in XAML during InitializeComponent,
                    // but if it didn't set DataContext for some reason, create an instance to ensure bindings work.
                    this.DataContext = new SettingsViewModel();
                }
                catch
                {
                    // swallow - nothing we can do here
                }
            }
        }
    }
}
