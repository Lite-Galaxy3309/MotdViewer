using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using MotdViewer.Services;

namespace MotdViewer.Pages;

public sealed partial class HistoryPage : Page
{
    public HistoryPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        Refresh();
    }

    private void Refresh()
    {
        var history = AppServices.Settings.Current.History
            .OrderByDescending(static entry => entry.IsFavorite)
            .ThenByDescending(static entry => entry.LastQueried)
            .ToList();

        HistoryList.ItemsSource = history;
        EmptyText.Visibility = history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToggleFavorite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HistoryEntry entry })
        {
            entry.IsFavorite = !entry.IsFavorite;
            AppServices.Settings.Save();
            Refresh();
        }
    }

    private void QueryAgain_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HistoryEntry entry })
        {
            Frame.Navigate(typeof(QueryPage), entry.TargetDisplay);
        }
    }

    private void RemoveEntry_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HistoryEntry entry })
        {
            AppServices.Settings.Current.History.Remove(entry);
            AppServices.Settings.Save();
            Refresh();
        }
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        AppServices.Settings.Current.History.Clear();
        AppServices.Settings.Save();
        Refresh();
    }
}
