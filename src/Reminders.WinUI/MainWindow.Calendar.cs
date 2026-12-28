using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Reminders.Windows.Services;

namespace Reminders.Windows;

public sealed partial class MainWindow
{
    private bool IsCalendar => _view is { Kind: NavKind.Smart, Key: "calendar" };
    private DateTimeOffset _calendarDay = DateTimeOffset.Now;
    private ILookup<DateTime, (ReminderItem Item, DateTime Due)> _calendarDays = ReminderGrouping.CalendarDays<ReminderItem>([]);
    private bool _settingCalendarDate;

    private void InitializeCalendar()
    {
        CalendarTitle.Text = L10n.Get("CalendarView");
        CalendarToday.Content = L10n.Get("Today");
        AgendaEmptyLabel.Text = L10n.Get("NoRemindersHere");
        AutomationProperties.SetName(AgendaList, L10n.Get("Reminders"));
        AutomationProperties.SetName(AgendaAdd, L10n.Get("AddReminder"));
        ToolTipService.SetToolTip(AgendaAdd, L10n.Get("AddReminder"));
    }

    private Style MonthStyle => (Style)Root.Resources[IsAppleStyle ? "AppleCalendarMonthStyle" : "CalendarMonthStyle"];

    private void ApplyCalendarStyle(bool apple)
    {
        CalendarMonth.Style = (Style)Root.Resources[apple ? "AppleCalendarPaneStyle" : "WindowsCalendarPaneStyle"];
        CalendarToday.Style = apple ? (Style)Root.Resources["AppleCalendarTodayStyle"] : null;
        CalendarAgenda.Style = apple ? (Style)Root.Resources["AppleAgendaPaneStyle"] : null;
        AgendaAdd.Style = apple ? (Style)Root.Resources["AppleAgendaAddStyle"] : (Style)Application.Current.Resources["AccentButtonStyle"];
        AgendaList.ItemContainerStyle = (Style)Root.Resources[apple ? "AppleRowStyle" : "AgendaRowStyle"];
        AgendaList.ItemTemplate = (DataTemplate)Root.Resources[apple ? "AppleAgendaTemplate" : "AgendaTemplate"];
        if (MonthFrame.Child is CalendarView month)
        {
            month.Style = MonthStyle;
            QueueCalendarDotRefresh(month);
        }
    }

    private void OpenCalendar()
    {
        var month = new CalendarView
        {
            Style = MonthStyle,
            SelectionMode = CalendarViewSelectionMode.Single,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            MaxWidth = double.PositiveInfinity, MaxHeight = double.PositiveInfinity,
            CalendarViewDayItemStyle = (Style)Root.Resources["AgendaDayStyle"],
            DayItemMargin = new Thickness(0, 0, 0, 5),
            DayItemFontSize = 16
        };
        month.SelectedDates.Add(_calendarDay);
        month.SelectedDatesChanged += CalendarDateChanged;
        month.CalendarViewDayItemChanging += CalendarDayChanging;
        month.ActualThemeChanged += CalendarThemeChanged;
        month.SizeChanged += CalendarSizeChanged;
        month.SetDisplayDate(_calendarDay.AddDays(1 - _calendarDay.Day));
        MonthFrame.Child = month;
        AgendaDate.Text = _calendarDay.ToString("D");
        AgendaCount.Text = "";
        AgendaEmpty.Visibility = Visibility.Collapsed;
    }

    private void ClearCalendar()
    {
        if (MonthFrame.Child is not CalendarView month) return;
        month.SelectedDatesChanged -= CalendarDateChanged;
        month.CalendarViewDayItemChanging -= CalendarDayChanging;
        month.ActualThemeChanged -= CalendarThemeChanged;
        month.SizeChanged -= CalendarSizeChanged;
        MonthFrame.Child = null;
        _calendarDays = ReminderGrouping.CalendarDays<ReminderItem>([]);
        AgendaList.ItemsSource = null;
    }

    private void CalendarDayChanging(CalendarView view, CalendarViewDayItemChangingEventArgs args) =>
        MarkCalendarDay(view, args.Item, args.InRecycleQueue ? 0 : _calendarDays[args.Item.Date.Date].Count());

    private void CalendarSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (args.PreviousSize.Height == 0 || args.PreviousSize.Height == args.NewSize.Height) return;
        // CalendarView retains a partial week of scroll offset when its cell height changes.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (MonthFrame.Child is CalendarView { DisplayMode: CalendarViewDisplayMode.Month } month && ReferenceEquals(sender, month))
                month.SetDisplayDate(_calendarDay.AddDays(1 - _calendarDay.Day));
        });
    }

    private void CalendarThemeChanged(FrameworkElement sender, object args) => QueueCalendarDotRefresh((CalendarView)sender);

    private void QueueCalendarDotRefresh(CalendarView month)
    {
        // Read the calendar's accent brushes after it has applied the new theme.
        DispatcherQueue.TryEnqueue(() =>
        {
            if (MonthFrame.Child == month) RefreshCalendarDots(month, month);
        });
    }

    // The native calendar only raises DayItemChanging as cells are realized or recycled.
    // Repaint the visible dates in place after a sync without resetting the month.
    private void RefreshCalendarDots(CalendarView view, DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is CalendarViewDayItem day) MarkCalendarDay(view, day, _calendarDays[day.Date.Date].Count());
            else RefreshCalendarDots(view, child);
        }
    }

    private void RefreshCalendar()
    {
        _calendarDays = ReminderGrouping.CalendarDays(_reminders);
        if (MonthFrame.Child is CalendarView month) RefreshCalendarDots(month, month);
        RenderAgenda();
    }

    private void RenderAgenda(bool resetScroll = false)
    {
        var lists = _lists.ToDictionary(list => list.Id);
        var entries = _calendarDays[_calendarDay.Date].Select(entry =>
        {
            var list = lists.GetValueOrDefault(entry.Item.ListId);
            var time = entry.Item.AllDay ? L10n.Get("AllDay") : entry.Due.ToString("t");
            var subtitle = list is null ? time : time + L10n.Get("ReminderMetadataSeparator") + list.Title;
            return new AgendaItem(entry.Item, entry.Item.RowTitle, subtitle, ColorBrush(ListColor(list)));
        }).ToArray();
        AgendaDate.Text = _calendarDay.ToString("D");
        AgendaCount.Text = L10n.Format(entries.Length == 1 ? "ReminderCountOne" : "ReminderCountMany", entries.Length);
        AgendaList.ItemsSource = entries;
        AgendaList.Visibility = entries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        AgendaEmpty.Visibility = entries.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (resetScroll && entries.Length > 0) AgendaList.ScrollIntoView(entries[0]);
    }

    private async void CalendarToday_Click(object sender, RoutedEventArgs args)
    {
        if (MonthFrame.Child is CalendarView month)
            await SelectCalendarDayAsync(month, DateTimeOffset.Now, showMonth: true);
    }

    private async void CalendarDateChanged(CalendarView month, CalendarViewSelectedDatesChangedEventArgs args)
    {
        if (_settingCalendarDate) return;
        // Re-selecting the active day returns from its editor and keeps the day highlighted.
        var day = args.AddedDates.Count > 0 ? args.AddedDates[0] : _calendarDay;
        await SelectCalendarDayAsync(month, day, showMonth: false);
    }

    private async Task SelectCalendarDayAsync(CalendarView month, DateTimeOffset day, bool showMonth)
    {
        var change = !_dialogOpen && !_savingDetail && !_accountBusy && await ConfirmLeaveDetailAsync();
        if (MonthFrame.Child != month) return;
        if (change)
        {
            _calendarDay = day;
            if (_selected is not null) ShowDetail(null);
            if (showMonth)
            {
                month.DisplayMode = CalendarViewDisplayMode.Month;
                month.SetDisplayDate(day.AddDays(1 - day.Day));
            }
            RenderAgenda(resetScroll: true);
        }
        // Defer a canceled change or a re-selection until the native selection event has finished.
        if (month.SelectedDates.Count == 1 && month.SelectedDates[0].Date == _calendarDay.Date) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (MonthFrame.Child != month) return;
            _settingCalendarDate = true;
            try
            {
                month.SelectedDates.Clear();
                month.SelectedDates.Add(_calendarDay);
            }
            finally { _settingCalendarDate = false; }
        });
    }

    private void AgendaList_ItemClick(object sender, ItemClickEventArgs args)
    {
        if (IsCalendar && !_savingDetail && !_accountBusy && !_dialogOpen && args.ClickedItem is AgendaItem entry
            && !_completing.Contains(entry.Reminder.Id)) ShowDetail(entry.Reminder);
    }

    private static void MarkCalendarDay(CalendarView view, CalendarViewDayItem item, int count)
    {
        // Native day containers are recycled when scrolling or switching months.
        item.Tag = count == 0 ? null : item.Date.Date == DateTime.Today ? view.TodayForeground : view.SelectedBorderBrush;
        var description = count == 0 ? "" : L10n.Format(count == 1 ? "ReminderCountOne" : "ReminderCountMany", count);
        AutomationProperties.SetHelpText(item, description);
        ToolTipService.SetToolTip(item, count == 0 ? null : description);
    }
}
