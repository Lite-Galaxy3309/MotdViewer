using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using MotdViewer.Pages;
using MotdViewer.Services;
using Windows.Graphics;

namespace MotdViewer;

public sealed partial class MainWindow : Window
{
    /// <summary>
    /// Maps a NavigationView item tag to the page it opens.
    /// </summary>
    private static readonly Dictionary<string, Type> Routes = new()
    {
        ["query"] = typeof(QueryPage),
        ["history"] = typeof(HistoryPage),
        ["reference"] = typeof(ReferencePage),
        ["settings"] = typeof(SettingsPage),
        ["about"] = typeof(AboutPage),
    };

    private bool _isSyncingSelection;

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico");
            AppWindow.SetIcon(File.Exists(iconPath) ? iconPath : "Assets/app.ico");
        }
        catch
        {
            // The exe icon still acts as a fallback.
        }

        SetInitialWindowSize();

        NavFrame.Navigated += NavFrame_Navigated;

        NavigateTo("query");

        // Handle "motdviewer://play.example.com" style launches from a browser.
        var commandLine = Environment.GetCommandLineArgs();
        if (commandLine.Length > 1 && !string.IsNullOrWhiteSpace(commandLine[1]))
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (NavFrame.Content is QueryPage page)
                {
                    page.QueryAddress(commandLine[1]);
                }
            });
        }
    }

    private void SetInitialWindowSize()
    {
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min(1180, workArea.Width - 64);
        var height = Math.Min(820, workArea.Height - 16);

        AppWindow.MoveAndResize(new RectInt32(
            workArea.X + (workArea.Width - width) / 2,
            workArea.Y + (workArea.Height - height) / 2,
            width,
            height));
    }

    private void TitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        NavView.IsPaneOpen = !NavView.IsPaneOpen;
    }

    private void TitleBar_BackRequested(TitleBar sender, object args)
    {
        if (NavFrame.CanGoBack)
        {
            NavFrame.GoBack();
        }
    }

    private void NavView_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_isSyncingSelection)
        {
            return;
        }

        if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
        {
            NavigateTo(tag);
        }
    }

    private void NavFrame_Navigated(object sender, NavigationEventArgs e)
    {
        AppTitleBar.IsBackButtonVisible = NavFrame.CanGoBack;

        var tag = Routes.FirstOrDefault(route => route.Value == e.SourcePageType).Key;
        if (string.IsNullOrEmpty(tag))
        {
            return;
        }

        var item = NavView.MenuItems
            .OfType<NavigationViewItem>()
            .FirstOrDefault(menuItem => string.Equals(menuItem.Tag as string, tag, StringComparison.Ordinal));

        if (item is null || ReferenceEquals(NavView.SelectedItem, item))
        {
            return;
        }

        _isSyncingSelection = true;
        try
        {
            NavView.SelectedItem = item;
        }
        finally
        {
            _isSyncingSelection = false;
        }
    }

    private void NavigateTo(string tag, object? parameter = null)
    {
        if (!Routes.TryGetValue(tag, out var pageType))
        {
            return;
        }

        if (NavFrame.CurrentSourcePageType == pageType && parameter is null)
        {
            return;
        }

        // Use the frame's NavigationThemeTransition (entrance animation) rather
        // than suppressing it, so switching sections feels like a real navigation.
        NavFrame.Navigate(pageType, parameter);
    }
}
