using System.Windows;
using System.Windows.Controls;

namespace Backtext.Views;

public partial class HistoryWindow : Window
{
    public HistoryWindow()
    {
        InitializeComponent();
        if (App.History != null)
            List.ItemsSource = App.History.Entries;
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string text)
        {
            try { Clipboard.SetText(text); } catch { }
        }
    }
}
