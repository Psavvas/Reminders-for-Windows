using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Reminders.Windows.Services;
using System.Numerics;

namespace Reminders.Windows;

public sealed partial class MainWindow
{
    private async void Calendar_Click(object sender, RoutedEventArgs args)
    {
        if (_dialogOpen || _savingDetail || !await ConfirmLeaveDetailAsync()) return;
        _dialogOpen = true;
        try
        {
            var rows = _demo ? _demoRows : await _sync.CallAsync<List<ReminderItem>>("reminders", new { scope = "upcoming", limit = 10000, sort = "due" });
            var selected = await PickCalendarReminderAsync(rows);
            if (selected is null) return;
            _dialogOpen = false;
            _searchTimer.Stop();
            var filtered = !string.IsNullOrEmpty(SearchBox.Text);
            SearchBox.Text = "";
            if (_view.Kind == NavKind.Smart && _view.Key == "upcoming")
            {
                if (filtered) await LoadRemindersAsync();
            }
            else await SelectViewAsync(new(L10n.Get("UpcomingNavigationViewItem/Content"), "", NavKind.Smart, "upcoming"));
            ShowDetail(_reminders.FirstOrDefault(row => row.Id == selected.Id) ?? selected);
            RestoreReminderSelection();
            if (ReminderList.SelectedItem is { } item) ReminderList.ScrollIntoView(item);
        }
        catch (Exception error) { ShowInfo(L10n.Get("CouldntLoadReminders"), L10n.Error(error), InfoBarSeverity.Error); }
        finally { _dialogOpen = false; }
    }

    private async Task<ReminderItem?> PickCalendarReminderAsync(IEnumerable<ReminderItem> rows)
    {
        var days = ReminderGrouping.CalendarDays(rows);
        var lists = _lists.ToDictionary(list => list.Id);
        var calendar = new CalendarView
        {
            SelectionMode = CalendarViewSelectionMode.Single,
            HorizontalAlignment = HorizontalAlignment.Stretch, MaxWidth = double.PositiveInfinity,
            CalendarItemCornerRadius = new CornerRadius(8), DayItemMargin = new Thickness(0, 0, 0, 5)
        };
        calendar.CalendarViewDayItemChanging += (view, args) =>
        {
            var count = args.InRecycleQueue ? 0 : days[args.Item.Date.Date].Count();
            MarkCalendarDay(view, args.Item, count);
        };

        var heading = new TextBlock { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLiveSetting(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Polite);
        var empty = SettingsDescription(L10n.Get("NoRemindersHere"));
        var agenda = new ListView
        {
            SelectionMode = ListViewSelectionMode.None, IsItemClickEnabled = true,
            ItemTemplate = (DataTemplate)Root.Resources["AgendaTemplate"],
            ItemContainerStyle = _windowsReminderRowStyle
        };
        AutomationProperties.SetName(agenda, L10n.Get("Reminders"));
        var panel = new Grid { RowSpacing = 10 };
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(heading, 1);
        Grid.SetRow(empty, 2);
        Grid.SetRow(agenda, 2);
        panel.Children.Add(calendar);
        panel.Children.Add(heading);
        panel.Children.Add(empty);
        panel.Children.Add(agenda);

        // Keep the month in place while the agenda scrolls, even on busy days.
        void Resize(object sender, SizeChangedEventArgs? args)
        {
            panel.Width = Math.Clamp(Root.ActualWidth - 96, 296, 408);
            // Six rows of native 40px day cells plus the month and weekday headers.
            panel.Height = Math.Clamp(Root.ActualHeight - 208, 466, 560);
            calendar.Height = 352;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Root.FlowDirection,
            Title = L10n.Get("CalendarView"), Content = panel, CloseButtonText = L10n.Get("Close"),
            PrimaryButtonText = L10n.Get("Today")
        };
        ReminderItem? selected = null;
        agenda.ItemClick += (_, args) =>
        {
            selected = ((AgendaItem)args.ClickedItem).Reminder;
            dialog.Hide();
        };
        void Render(DateTime day)
        {
            var entries = days[day].Select(entry =>
            {
                var list = lists.GetValueOrDefault(entry.Item.ListId);
                var time = entry.Item.AllDay ? L10n.Get("AllDay") : entry.Due.ToString("t");
                var subtitle = list is null ? time : time + L10n.Get("ReminderMetadataSeparator") + list.Title;
                return new AgendaItem(entry.Item, entry.Item.RowTitle, subtitle, ColorBrush(ListColor(list)));
            }).ToArray();
            heading.Text = day.ToString("D");
            agenda.ItemsSource = entries;
            agenda.Visibility = entries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            empty.Visibility = entries.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (entries.Length > 0) agenda.ScrollIntoView(entries[0]);
        }
        void Today()
        {
            var now = DateTimeOffset.Now;
            calendar.DisplayMode = CalendarViewDisplayMode.Month;
            calendar.SetDisplayDate(now.AddDays(1 - now.Day));
            calendar.SelectedDates.Clear();
            calendar.SelectedDates.Add(now);
        }
        calendar.SelectedDatesChanged += (_, args) =>
        {
            if (args.AddedDates.Count > 0) Render(args.AddedDates[0].Date);
            else
            {
                heading.Text = "";
                agenda.ItemsSource = null;
                empty.Visibility = Visibility.Collapsed;
            }
        };
        calendar.Loaded += (_, _) => Today();
        dialog.PrimaryButtonClick += (_, args) => { args.Cancel = true; Today(); };
        Resize(Root, null);
        Root.SizeChanged += Resize;
        try { await dialog.ShowAsync(); }
        finally { Root.SizeChanged -= Resize; }
        return selected;
    }

    private static void MarkCalendarDay(CalendarView view, CalendarViewDayItem item, int count)
    {
        // Native day containers are recycled when scrolling or switching months.
        if (count == 0)
        {
            ElementCompositionPreview.SetElementChildVisual(item, null);
            AutomationProperties.SetHelpText(item, "");
            ToolTipService.SetToolTip(item, null);
            return;
        }
        var description = L10n.Format(count == 1 ? "ReminderCountOne" : "ReminderCountMany", count);
        AutomationProperties.SetHelpText(item, description);
        ToolTipService.SetToolTip(item, description);
        var compositor = ElementCompositionPreview.GetElementVisual(item).Compositor;
        var circle = compositor.CreateEllipseGeometry();
        circle.Center = circle.Radius = new Vector2(2.5f);
        var dot = compositor.CreateSpriteShape(circle);
        var brush = item.Date.Date == DateTime.Today ? view.TodayForeground : view.SelectedBorderBrush;
        var color = (brush as SolidColorBrush ?? (SolidColorBrush)view.Foreground).Color;
        dot.FillBrush = compositor.CreateColorBrush(color);
        var marker = compositor.CreateShapeVisual();
        marker.Size = new Vector2(5);
        marker.RelativeOffsetAdjustment = new Vector3(.5f, 1, 0);
        marker.Offset = new Vector3(-2.5f, -9, 0);
        marker.Shapes.Add(dot);
        ElementCompositionPreview.SetElementChildVisual(item, marker);
    }
}
