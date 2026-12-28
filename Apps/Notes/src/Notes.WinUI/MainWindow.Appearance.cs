using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Notes.Core;

namespace Notes.Windows;

public sealed partial class MainWindow
{
    private DataTemplate? appleRows;
    private bool? pinnedPane;
    private bool AppleStyle => preferences.AppleStyle;
    private static Style AppStyle(string name) => (Style)Application.Current.Resources[name];

    private void ApplyInterfaceStyle()
    {
        var apple = AppleStyle;
        var prefix = apple ? "Apple" : "Windows";
        drawer = false;
        pinnedPane = null;
        Workspace.IsPaneVisible = Workspace.IsPaneToggleButtonVisible = !apple;
        appleRows ??= Rows.ItemTemplate;
        Rows.ItemTemplate = apple ? appleRows : (DataTemplate)Root.Resources["WindowsRowTemplate"];
        Rows.ItemContainerStyle = AppStyle(prefix + "RowStyle");
        ListPane.Style = AppStyle(prefix + "ListPane");
        FolderTitle.Style = AppStyle(prefix + "FolderTitle");
        Search.Style = AppStyle(prefix + "Search");
        Add.Style = AppStyle(prefix + "Add");
        NewLabel.Visibility = Show(!apple);
        ListHeader.Margin = apple ? new(12, 12, 12, 10) : new(18, 14, 18, 12);
        Grid.SetColumnSpan(FolderTitle, apple ? 1 : 2);
        Grid.SetRow(Sort, apple ? 0 : 1);
        Grid.SetColumn(Sort, apple ? 2 : 3);
        Sort.Style = apple ? AppStyle("Tool") : null;
        Sort.CornerRadius = new(apple ? 18 : 4);
        Sort.Width = Sort.Height = 36;
        Sort.Padding = new(0);
        Sort.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumnSpan(Search, 4);
        Search.Margin = apple ? new(0) : new(0, 0, 44, 0);
        var tool = AppStyle(apple ? "Tool" : "WindowsTool");
        Back.Style = More.Style = tool;
        foreach (var button in Tools.Children.OfType<Button>()) button.Style = tool;
        Save.CornerRadius = new(apple ? 9 : 4);
        Save.Height = 36;
        LayoutPanes();
        if (InApp) RenderList(false);
    }

    private void NavigationInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (running || !InApp || AppleStyle) return;
        if (args.IsSettingsInvoked)
        {
            SelectWindowsFolder();
            SettingsClick(sender, new RoutedEventArgs());
        }
        else if (args.InvokedItemContainer == SyncItem) Refresh();
        else if (args.InvokedItemContainer?.Tag is string id) ChooseFolder(id);
        if (Narrow) Workspace.IsPaneOpen = false;
    }

    private void SelectWindowsFolder()
    {
        Workspace.SelectedItem = Workspace.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(item => item.Tag as string == folder);
    }

    private void UpdatePaneDetails()
    {
        SyncLabels.Visibility = Show(Workspace.IsPaneOpen);
        foreach (var item in Workspace.MenuItems.OfType<NavigationViewItem>())
            if (item.InfoBadge != null) item.InfoBadge.Visibility = Show(Workspace.IsPaneOpen);
    }

    private void RenderWindowsFolders()
    {
        var counts = library.Counts();
        var entries = new List<(string Id, string Icon)>
        {
            (Library.All, "\uE8A5"), (Library.Pinned, "\uE718"), (Library.Unsent, "\uE70F"), (Folder.Trash, "\uE74D")
        };
        entries.AddRange(library.Folders.Select(f => (f.Id, "\uE8B7")));
        var items = Workspace.MenuItems.OfType<NavigationViewItem>().ToList();
        if (!items.Select(item => item.Tag as string).SequenceEqual(entries.Select(entry => entry.Id)))
        {
            Workspace.MenuItems.Clear();
            items.Clear();
            foreach (var (id, icon) in entries)
            {
                if (items.Count == 4)
                {
                    Workspace.MenuItems.Add(new NavigationViewItemSeparator());
                    Workspace.MenuItems.Add(new NavigationViewItemHeader { Content = "Folders" });
                }
                var item = new NavigationViewItem { Tag = id, Icon = new FontIcon { Glyph = icon } };
                items.Add(item);
                Workspace.MenuItems.Add(item);
            }
        }
        foreach (var item in items)
        {
            var id = (string)item.Tag;
            var name = FolderLabel(id);
            var count = counts.GetValueOrDefault(id);
            item.Content = name;
            item.InfoBadge = count == 0 ? null : new InfoBadge { Value = count };
            AutomationProperties.SetName(item, $"{name}, {count}");
        }
        UpdatePaneDetails();
        SelectWindowsFolder();
    }
}
