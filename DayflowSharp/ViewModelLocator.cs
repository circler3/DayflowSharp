using System;
using System.Windows;
using System.Reflection;
using System.Collections.Concurrent;

namespace DayflowSharp
{
    public static class ViewModelLocator
    {
        private static readonly ConcurrentDictionary<Type, Type?> _viewModelTypeCache = new();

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

            if (_viewModelTypeCache.TryGetValue(viewType, out var cachedVmType))
            {
                if (cachedVmType == null) return;
                TrySetDataContext(view, cachedVmType);
                return;
            }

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
                        vmType = Array.Find(asm.GetTypes(), t => t.Name.Equals(viewName + "ViewModel", StringComparison.Ordinal));
                        if (vmType != null) break;
                    }
                    catch { }
                }
            }

            _viewModelTypeCache[viewType] = vmType;

            if (vmType == null) return;

            TrySetDataContext(view, vmType);
        }

        private static void TrySetDataContext(FrameworkElement view, Type vmType)
        {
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
