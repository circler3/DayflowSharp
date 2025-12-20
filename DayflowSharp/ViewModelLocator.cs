using System;
using System.Windows;
using System.Reflection;

namespace DayflowSharp
{
    public static class ViewModelLocator
    {
        public static readonly DependencyProperty AutoWireViewModelProperty = DependencyProperty.RegisterAttached(
            "AutoWireViewModel",
            typeof(bool),
            typeof(ViewModelLocator),
            new PropertyMetadata(false, AutoWireViewModelChanged));

        public static bool GetAutoWireViewModel(DependencyObject obj) => (bool)obj.GetValue(AutoWireViewModelProperty);
        public static void SetAutoWireViewModel(DependencyObject obj, bool value) => obj.SetValue(AutoWireViewModelProperty, value);

        private static void AutoWireViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement view) return;
            if ((bool)e.NewValue == false) return;

            var viewType = view.GetType();
            var viewName = viewType.Name; // e.g., TimelineView

            var candidates = new[] {
                $"DayflowSharp.ViewModels.{viewName}Model",
                $"DayflowSharp.ViewModels.{viewName}ViewModel",
                $"DayflowSharp.ViewModels.{viewName}"
            };

            Type? vmType = null;
            foreach (var name in candidates)
            {
                vmType = Type.GetType(name);
                if (vmType != null) break;
            }

            if (vmType == null)
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    try
                    {
                        foreach (var name in candidates)
                        {
                            vmType = asm.GetType(name, throwOnError: false, ignoreCase: false);
                            if (vmType != null) break;
                        }

                        if (vmType != null) break;

                        vmType = Array.Find(asm.GetTypes(), t => t.Name.Equals(viewName + "ViewModel", StringComparison.Ordinal));
                        if (vmType != null) break;
                    }
                    catch { }
                }
            }

            if (vmType == null) return;

            object? vm = null;

            if (System.Windows.Application.Current is App app && app.Services != null)
            {
                try { vm = app.Services.GetService(vmType); } catch { }
            }

            if (vm == null)
            {
                try { vm = Activator.CreateInstance(vmType); } catch { }
            }

            if (vm != null) view.DataContext = vm;
        }
    }
}
