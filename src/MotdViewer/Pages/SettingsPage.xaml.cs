using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using MotdViewer.Services;
using Windows.System;

namespace MotdViewer.Pages;

public sealed partial class SettingsPage : Page
{
    private bool _isLoading = true;

    public SettingsPage()
    {
        InitializeComponent();
        Load();
        _isLoading = false;
    }

    private void Load()
    {
        var settings = AppServices.Settings.Current;
        TimeoutBox.Value = settings.TimeoutSeconds;
        SrvToggle.IsOn = settings.UseSrv;
        LegacyToggle.IsOn = settings.UseLegacyFallback;
        FontSizeSlider.Value = settings.MotdFontSize;
        ObfuscationToggle.IsOn = settings.AnimateObfuscated;
        SettingsPathText.Text = $"设置文件：{AppServices.Settings.SettingsPath}";
    }

    private void Persist()
    {
        if (!_isLoading)
        {
            AppServices.Settings.Save();
        }
    }

    private void TimeoutBox_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (double.IsNaN(args.NewValue))
        {
            return;
        }

        AppServices.Settings.Current.TimeoutSeconds = (int)Math.Clamp(args.NewValue, 1, 60);
        Persist();
    }

    private void SrvToggle_Toggled(object sender, RoutedEventArgs e)
    {
        AppServices.Settings.Current.UseSrv = SrvToggle.IsOn;
        Persist();
    }

    private void LegacyToggle_Toggled(object sender, RoutedEventArgs e)
    {
        AppServices.Settings.Current.UseLegacyFallback = LegacyToggle.IsOn;
        Persist();
    }

    private void FontSizeSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        AppServices.Settings.Current.MotdFontSize = e.NewValue;
        Persist();
    }

    private void ObfuscationToggle_Toggled(object sender, RoutedEventArgs e)
    {
        AppServices.Settings.Current.AnimateObfuscated = ObfuscationToggle.IsOn;
        Persist();
    }

    private async void OpenSettingsFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = Path.GetDirectoryName(AppServices.Settings.SettingsPath);
        if (folder is not null)
        {
            await Launcher.LaunchFolderPathAsync(folder);
        }
    }

    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        var settings = AppServices.Settings.Current;
        settings.TimeoutSeconds = 6;
        settings.UseSrv = true;
        settings.UseLegacyFallback = true;
        settings.AnimateObfuscated = true;
        settings.MotdFontSize = 22;
        AppServices.Settings.Save();
        Load();
    }
}
