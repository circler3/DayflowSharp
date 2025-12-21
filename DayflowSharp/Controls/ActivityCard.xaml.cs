using System;

namespace DayflowSharp
{
    // NOTE: This control previously relied on a missing ActivityCard.xaml.
    // Keep a minimal stub so the project compiles.
    public sealed class ActivityCard : System.Windows.Controls.UserControl
    {
        public ActivityCard() { }

        public void Bind(string title, DateTime start, DateTime end, string filePath, string summary = "", string category = "other")
        {
            // Intentionally no-op.
        }
    }
}
