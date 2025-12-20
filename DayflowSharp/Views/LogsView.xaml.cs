using System;
using System.Collections.Specialized;

namespace DayflowSharp.Views
{
    public partial class LogsView : System.Windows.Controls.UserControl
    {
        private INotifyCollectionChanged? _collection;

        public LogsView()
        {
            InitializeComponent();
            DataContextChanged += (_, __) => HookCollection();
            Loaded += (_, __) => HookCollection();
            Unloaded += (_, __) => UnhookCollection();
        }

        private void HookCollection()
        {
            UnhookCollection();

            if (DataContext is ViewModels.LogsViewModel vm)
            {
                _collection = vm.LogLines;
                _collection.CollectionChanged += OnLogLinesChanged;
                ScrollToEnd();
            }
        }

        private void UnhookCollection()
        {
            if (_collection != null)
            {
                _collection.CollectionChanged -= OnLogLinesChanged;
                _collection = null;
            }
        }

        private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
        {
            ScrollToEnd();
        }

        private void ScrollToEnd()
        {
            if (LogList == null) return;
            if (LogList.Items.Count <= 0) return;
            LogList.ScrollIntoView(LogList.Items[LogList.Items.Count - 1]);
        }
    }
}
