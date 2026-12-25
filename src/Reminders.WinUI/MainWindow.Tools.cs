using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Reminders.Windows.Services;
using Windows.System;

namespace Reminders.Windows;

public sealed partial class MainWindow
{
    private string? _undoToken;
    private List<(ReminderItem Row, bool Completed, bool Deleted)>? _demoUndo;

    private void InitializeTools()
    {
        ToolTipService.SetToolTip(ToolsButton, L10n.Get("MoreOptions"));
        AutomationProperties.SetName(ToolsButton, L10n.Get("MoreOptions"));
        CalendarAction.Text = L10n.Get("CalendarView");
        BulkAction.Text = L10n.Get("BulkEdit");
        UndoAction.Text = L10n.Get("UndoEdit");
        var undo = new KeyboardAccelerator { Key = VirtualKey.Z, Modifiers = VirtualKeyModifiers.Control };
        undo.Invoked += (_, args) =>
        {
            if (!UndoAction.IsEnabled || _dialogOpen || _detailDirty || AuthGate.Visibility != Visibility.Collapsed) return;
            if (FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox or RichEditBox or Microsoft.UI.Xaml.Controls.PasswordBox or NumberBox or AutoSuggestBox) return;
            args.Handled = true;
            Undo_Click(this, new RoutedEventArgs());
        };
        Root.KeyboardAccelerators.Add(undo);
    }

    private void SetUndo(string? token)
    {
        _undoToken = token;
        if (token != "demo") _demoUndo = null;
        UndoAction.IsEnabled = !string.IsNullOrEmpty(token);
    }

    private async void Undo_Click(object sender, RoutedEventArgs args)
    {
        if (_undoToken is not { } token || _dialogOpen || _savingDetail || _accountBusy || !await ConfirmLeaveDetailAsync()) return;
        UndoAction.IsEnabled = false;
        try
        {
            if (_demo && _demoUndo is { } rows)
                foreach (var item in rows) { item.Row.Completed = item.Completed; item.Row.Deleted = item.Deleted; }
            else await _sync.CallAsync("undo_action", new { token });
            if (token == _undoToken) SetUndo(null);
            await RefreshAllAsync();
        }
        catch (Exception error)
        {
            SetUndo(null);
            ShowInfo(L10n.Get("CouldntCompleteAction"), L10n.Error(error), InfoBarSeverity.Warning);
        }
    }

    private async Task ApplyActionsAsync(ReminderItem[] rows, string action, string? listId = null, DateTimeOffset? date = null)
    {
        if (!_demo)
        {
            var epoch = _accountEpoch;
            var result = await _sync.CallAsync("batch_edit", new
            {
                ids = rows.Select(row => row.Id).ToArray(), action, list_id = listId, date = FormatDueDate(date, true, default)
            });
            if (epoch == _accountEpoch) SetUndo(result.Text("undo"));
            return;
        }

        var selectedIds = rows.Select(row => row.Id).ToHashSet();
        if (action == "move") rows = rows.Where(row => row.ParentId is null || !selectedIds.Contains(row.ParentId)).ToArray();
        var family = rows.SelectMany(row => DemoDescendants(row.Id).Prepend(row)).DistinctBy(r => r.Id).ToList();
        var snapshot = family.Select(row => (Row: row, row.Completed, row.Deleted)).ToList();
        try
        {
            foreach (var row in rows)
            {
                switch (action)
                {
                    case "complete": CompleteDemoFamily(row, true); row.Completed = true; break;
                    case "delete": foreach (var item in family) item.Deleted = true; break;
                    case "move": MoveDemoFamily(row, listId!); break;
                    case "flag": case "unflag": row.Flagged = action == "flag"; break;
                    case "schedule":
                        var time = DateTimeOffset.TryParse(row.DueDate, out var due) ? due.LocalDateTime.TimeOfDay : TimeSpan.Zero;
                        row.AllDay |= row.DueDate is null;
                        row.DueDate = FormatDueDate(date, row.AllDay, time);
                        break;
                }
            }
        }
        catch
        {
            foreach (var item in snapshot) item.Row.Completed = item.Completed;
            throw;
        }
        _demoUndo = snapshot;
        SetUndo(action is "complete" or "delete" ? "demo" : null);
    }

    private async void Bulk_Click(object sender, RoutedEventArgs args)
    {
        if (_dialogOpen || _savingDetail || !await ConfirmLeaveDetailAsync()) return;
        _dialogOpen = true;
        try
        {
            var rows = ReminderList.Items.OfType<ReminderItem>().Where(row => !row.Deleted && !row.Completed).ToArray();
            if (rows.Length == 0) { ShowInfo(L10n.Get("BulkEdit"), L10n.Get("NoMatchingReminders"), InfoBarSeverity.Informational); return; }
            var selection = new ListView { ItemsSource = rows, DisplayMemberPath = "RowTitle", SelectionMode = ListViewSelectionMode.Multiple,
                Height = Math.Clamp(Root.ActualHeight * .32, 100, 300) };
            AutomationProperties.SetName(selection, L10n.Get("Reminders"));
            var actions = new[] { "complete", "flag", "unflag", "move", "schedule" };
            var operation = new ComboBox { ItemsSource = new[] { L10n.Get("CompleteAction"), L10n.Get("Flagged"), L10n.Get("UnflagAction"),
                L10n.Get("List"), L10n.Get("DueDate") }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(operation, L10n.Get("BulkEdit"));
            var list = new ComboBox { ItemsSource = OrderedLists(), DisplayMemberPath = "Title", SelectedValuePath = "Id",
                HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(list, L10n.Get("List"));
            var date = new CalendarDatePicker { HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(date, L10n.Get("DueDate"));
            var panel = new StackPanel { Spacing = 10 };
            var all = new CheckBox { Content = L10n.Get("SelectAll") };
            all.Click += (_, _) => { if (all.IsChecked == true) selection.SelectAll(); else selection.SelectedItems.Clear(); };
            panel.Children.Add(all); panel.Children.Add(selection); panel.Children.Add(operation);
            panel.Children.Add(list); panel.Children.Add(date);
            var dialog = MakeDialog(L10n.Get("BulkEdit"), panel, L10n.Get("SaveChanges"));
            void Validate()
            {
                list.Visibility = operation.SelectedIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
                date.Visibility = operation.SelectedIndex == 4 ? Visibility.Visible : Visibility.Collapsed;
                dialog.IsPrimaryButtonEnabled = selection.SelectedItems.Count > 0
                    && (operation.SelectedIndex != 3 || list.SelectedValue is string)
                    && (operation.SelectedIndex != 4 || date.Date.HasValue);
            }
            selection.SelectionChanged += (_, _) => { all.IsChecked = selection.SelectedItems.Count == rows.Length; Validate(); };
            operation.SelectionChanged += (_, _) => Validate();
            list.SelectionChanged += (_, _) => Validate();
            date.DateChanged += (_, _) => Validate();
            Validate();
            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            await ApplyActionsAsync(selection.SelectedItems.Cast<ReminderItem>().ToArray(), actions[operation.SelectedIndex], list.SelectedValue as string, date.Date);
            await RefreshAllAsync();
        }
        catch (Exception error) { ShowInfo(L10n.Get("CouldntUpdateReminder"), L10n.Error(error), InfoBarSeverity.Error); }
        finally { _dialogOpen = false; }
    }

    private async void Calendar_Click(object sender, RoutedEventArgs args)
    {
        if (_dialogOpen || _savingDetail || !await ConfirmLeaveDetailAsync()) return;
        _dialogOpen = true;
        try
        {
            var rows = _demo ? _demoRows : await _sync.CallAsync<List<ReminderItem>>("reminders", new { scope = "upcoming", limit = 10000, sort = "due" });
            var dated = rows.Where(row => !row.Deleted && !row.Completed && DateTimeOffset.TryParse(row.DueDate, out _))
                .ToLookup(row => DateTimeOffset.Parse(row.DueDate!).LocalDateTime.Date);
            var calendar = new CalendarView { SelectionMode = CalendarViewSelectionMode.Single, Height = 362 };
            calendar.CalendarViewDayItemChanging += (_, e) =>
            {
                var count = dated[e.Item.Date.Date].Count();
                e.Item.SetDensityColors(Enumerable.Repeat(Microsoft.UI.Colors.DodgerBlue, Math.Min(count, 6)));
            };
            var agenda = new StackPanel { Spacing = 8 };
            var panel = new StackPanel { Spacing = 12 };
            panel.Children.Add(calendar); panel.Children.Add(agenda);
            var dialog = MakeDialog(L10n.Get("CalendarView"), panel, "");
            dialog.DefaultButton = ContentDialogButton.Close;
            dialog.CloseButtonText = L10n.Get("Close");
            ReminderItem? selected = null;
            void Render()
            {
                agenda.Children.Clear();
                if (calendar.SelectedDates.Count == 0) return;
                var day = calendar.SelectedDates[0].Date;
                agenda.Children.Add(new TextBlock { Text = day.ToString("D"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                foreach (var row in dated[day].OrderBy(row => row.DueDate))
                {
                    var button = new Button { Content = new TextBlock { Text = row.RowTitle + "  ·  " + row.DueText, TextWrapping = TextWrapping.Wrap },
                        HorizontalContentAlignment = HorizontalAlignment.Left, HorizontalAlignment = HorizontalAlignment.Stretch };
                    button.Click += (_, _) => { selected = row; dialog.Hide(); };
                    agenda.Children.Add(button);
                }
                if (!dated.Contains(day)) agenda.Children.Add(SettingsDescription(L10n.Get("NoRemindersHere")));
            }
            calendar.SelectedDatesChanged += (_, _) => Render();
            calendar.SelectedDates.Add(DateTimeOffset.Now);
            Render();
            await dialog.ShowAsync();
            if (selected is null) return;
            _dialogOpen = false;
            SearchBox.Text = "";
            await SelectViewAsync(new(L10n.Get("UpcomingNavigationViewItem/Content"), "", NavKind.Smart, "upcoming"));
            ShowDetail(_reminders.FirstOrDefault(row => row.Id == selected.Id) ?? selected);
            RestoreReminderSelection();
        }
        catch (Exception error) { ShowInfo(L10n.Get("CouldntLoadReminders"), L10n.Error(error), InfoBarSeverity.Error); }
        finally { _dialogOpen = false; }
    }
}
