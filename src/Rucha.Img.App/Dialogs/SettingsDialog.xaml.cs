using System.Windows;
using System.Windows.Controls;
using Rucha.Img.Core;

namespace Rucha.Img.App.Dialogs;

public partial class SettingsDialog : Window
{
    public AppSettings Settings { get; }

    public SettingsDialog(AppSettings settings)
    {
        InitializeComponent();
        Settings = settings;
        SelectSort(settings.Sort);
        CanvasColorBox.Text = settings.CanvasColor;
        SlideSecBox.Text = settings.SlideshowSeconds.ToString("0.#");
        RecentMaxBox.Text = settings.RecentMax.ToString();
        ThumbMbBox.Text = settings.ThumbCacheMb.ToString();
        ConfirmDeleteBox.IsChecked = settings.ConfirmDelete;
        AutoReloadBox.IsChecked = settings.AutoReloadExternal;
        WrapBox.IsChecked = settings.WrapAround;
        AssocBox.IsChecked = settings.AssociationsEnabled;
    }

    private void SelectSort(FolderSort sort)
    {
        foreach (ComboBoxItem item in SortBox.Items)
        {
            if (item.Tag as string == sort.ToString())
            {
                SortBox.SelectedItem = item;
                return;
            }
        }
        SortBox.SelectedIndex = 0;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (SortBox.SelectedItem is ComboBoxItem si && si.Tag is string tag
            && Enum.TryParse<FolderSort>(tag, out var sort))
            Settings.Sort = sort;

        Settings.CanvasColor = string.IsNullOrWhiteSpace(CanvasColorBox.Text) ? "#121417" : CanvasColorBox.Text.Trim();
        if (double.TryParse(SlideSecBox.Text, out var sec) && sec >= 0.5)
            Settings.SlideshowSeconds = sec;
        if (int.TryParse(RecentMaxBox.Text, out var recent) && recent > 0)
            Settings.RecentMax = recent;
        if (int.TryParse(ThumbMbBox.Text, out var mb) && mb >= 20)
            Settings.ThumbCacheMb = mb;

        Settings.ConfirmDelete = ConfirmDeleteBox.IsChecked == true;
        Settings.AutoReloadExternal = AutoReloadBox.IsChecked == true;
        Settings.WrapAround = WrapBox.IsChecked == true;
        Settings.AssociationsEnabled = AssocBox.IsChecked == true;
        DialogResult = true;
    }
}
