using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Reminders.Windows.Services;
using Reminders.Core;
using Windows.ApplicationModel.DataTransfer;

namespace Reminders.Windows;

public sealed partial class MainWindow
{
    private bool _setupFirstRun;
    private int _setupStep;
    private int _furthestSetupStep;
    private SignInFailure? _lastSignInFailure;
    private Control? _setupReturnFocus;
    private ICloudRegion SelectedICloudRegion => SignInRegionPicker.SelectedIndex == 1
        ? ICloudRegion.MainlandChina : ICloudRegion.Worldwide;

    private void InitializeICloudRegionChoices()
    {
        var labels = new[] { L10n.Get("ICloudRegionWorldwide"), L10n.Get("ICloudRegionMainlandChina") };
        foreach (var picker in new[] { SignInRegionPicker, SetupRegionPicker })
        {
            picker.Header = L10n.Get("ICloudAccountRegion");
            picker.ItemsSource = labels;
            picker.SelectedIndex = 0;
        }
        SetupRegionPicker.SelectionChanged += (_, _) =>
        {
            SignInRegionPicker.SelectedIndex = SetupRegionPicker.SelectedIndex;
            if (SetupGuide.Visibility == Visibility.Visible)
                RenderSetupRegionText(ICloudSetupGuide.Steps[_setupStep]);
        };
    }

    private void ShowSetupGuide(bool firstRun = false)
    {
        if (_verificationBusy || _dialogOpen || AppTourActive) return;
        _setupFirstRun = firstRun;
        _setupStep = firstRun ? 0 : _lastSignInFailure?.GuideStep ?? 0;
        _furthestSetupStep = _setupStep;
        if (SetupSteps.Children.Count == 0) InitializeSetupSteps();
        SetupRegionPicker.SelectedIndex = SignInRegionPicker.SelectedIndex;
        _setupReturnFocus = Root.XamlRoot is { } root
            ? Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(root) as Control : null;
        // The hidden views must not be reachable by keyboard shortcuts or Tab.
        Navigation.IsEnabled = false;
        AuthGate.IsEnabled = false;
        SetupGuide.Visibility = Visibility.Visible;
        SetupGuideHeading.Text = firstRun ? L10n.Get("ICloudSetup") : L10n.Get("SetupAndHelp");
        SetupReturn.Visibility = firstRun ? Visibility.Collapsed : Visibility.Visible;
        SetupSignIn.Content = L10n.Get("SignInToICloud");
        var returnLabel = AuthGate.Visibility == Visibility.Visible ? L10n.Get("ReturnToSignIn") : L10n.Get("ReturnToReminders");
        AutomationProperties.SetName(SetupReturn, returnLabel);
        ToolTipService.SetToolTip(SetupReturn, returnLabel);
        SetupFailure.IsOpen = _lastSignInFailure is not null;
        SetupFailure.Visibility = _lastSignInFailure is null ? Visibility.Collapsed : Visibility.Visible;
        SetupFailure.Title = _lastSignInFailure?.Title ?? "";
        SetupFailure.Message = _lastSignInFailure is { } failure ? L10n.Format("SignInFailureDetails", failure.Reason, failure.NextStep) : "";
        SetupSupportActions.Visibility = _lastSignInFailure is null ? Visibility.Collapsed : Visibility.Visible;
        SetupSupportActions.IsExpanded = false;
        SetupGuideNotice.IsOpen = false;
        SetupGuideNotice.Visibility = Visibility.Collapsed;
        RenderSetupStep();
    }

    private void InitializeSetupSteps()
    {
        foreach (var step in ICloudSetupGuide.Steps)
        {
            var index = SetupSteps.Children.Count;
            var button = new Button
            {
                Content = new FontIcon { Glyph = step.Glyph, FontSize = 16 },
                MinHeight = 36,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(button, step.Title);
            ToolTipService.SetToolTip(button, step.Title);
            button.Click += (_, _) =>
            {
                if (index == _setupStep) return;
                _setupStep = index;
                RenderSetupStep();
            };
            SetupSteps.ColumnDefinitions.Add(new());
            Grid.SetColumn(button, index);
            SetupSteps.Children.Add(button);
        }
    }

    private void RenderSetupStep()
    {
        UpdateSetupCardHeight();
        var step = ICloudSetupGuide.Steps[_setupStep];
        SetupStepCount.Text = L10n.Format("SetupStepCount", _setupStep + 1, ICloudSetupGuide.Steps.Count);
        _furthestSetupStep = Math.Max(_furthestSetupStep, _setupStep);
        for (var i = 0; i < SetupSteps.Children.Count; i++)
        {
            var button = (Button)SetupSteps.Children[i];
            button.IsEnabled = i <= _furthestSetupStep;
            if (i == _setupStep) button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            else button.ClearValue(FrameworkElement.StyleProperty);
            AutomationProperties.SetItemStatus(button, i == _setupStep ? SetupStepCount.Text : "");
        }
        SetupStepIcon.Glyph = step.Glyph;
        SetupStepTitle.Text = step.Title;
        SetupRegionPicker.Visibility = _setupStep == 0 && (_setupFirstRun || LoginFields.Visibility == Visibility.Visible)
            ? Visibility.Visible : Visibility.Collapsed;
        RenderSetupRegionText(step);
        SetupStepNote.Visibility = step.ImportantNote ? Visibility.Collapsed : Visibility.Visible;
        SetupImportantNote.IsOpen = step.ImportantNote;
        SetupImportantNote.Visibility = step.ImportantNote ? Visibility.Visible : Visibility.Collapsed;
        SetupDetailsHeading.Text = step.DetailsTitle;
        AutomationProperties.SetName(SetupDetails, step.DetailsTitle);
        SetupDetails.IsExpanded = false;
        SetupStepLink.Content = step.LinkLabel;
        SetupBack.IsEnabled = _setupStep > 0;
        SetupBack.Visibility = _setupStep > 0 ? Visibility.Visible : Visibility.Collapsed;
        SetupDemo.Visibility = _setupFirstRun && _setupStep == 0 ? Visibility.Visible : Visibility.Collapsed;
        SetupSignIn.Visibility = _setupFirstRun && _setupStep == 0 ? Visibility.Visible : Visibility.Collapsed;
        SetupNext.Content = _setupStep < ICloudSetupGuide.Steps.Count - 1 ? L10n.Get("Next") : _setupFirstRun ? L10n.Get("SignIn") : L10n.Get("Done");
        SetupGuideScroll.ChangeView(null, 0, null, true);
        SetupStepTitle.Focus(FocusState.Programmatic);
    }

    private void RenderSetupRegionText(ICloudSetupStep step)
    {
        var region = SelectedICloudRegion;
        SetupStepSummary.Text = L10n.ForRegion(step.Summary, region);
        SetupStepInstructions.Text = L10n.ForRegion(step.QuickInstructions, region);
        SetupStepDetails.Text = L10n.ForRegion(step.Instructions, region);
        SetupStepNote.Text = L10n.ForRegion(step.Note, region);
        SetupImportantNote.Message = SetupStepNote.Text;
    }

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (AuthCard is not null)
            AuthCard.Width = Math.Clamp(e.NewSize.Width - AuthCard.Margin.Left - AuthCard.Margin.Right, 0, AuthCard.MaxWidth);
        UpdateSetupCardHeight();
        UpdateAppleSidebarLayout();
        UpdateWelcomeLayout();
    }
    private void UpdateSetupCardHeight()
    {
        if (SetupCard is null || Root.ActualHeight <= 0) return;
        var narrow = Root.ActualWidth < 600;
        var margin = Root.ActualWidth < 480 ? 12 : 24;
        SetupCard.Margin = new Thickness(margin);
        SetupCard.Padding = new Thickness(narrow ? 20 : 28);
        SetupCard.Width = Math.Max(0, Math.Min(560, Root.ActualWidth - 2 * margin));
        SetupCard.MaxHeight = Math.Max(160, Root.ActualHeight - 2 * margin);
        if (SetupStepTitle is not null) SetupStepTitle.FontSize = narrow ? 22 : 26;
    }

    private void CloseSetupGuide()
    {
        SetupGuide.Visibility = Visibility.Collapsed;
        Navigation.IsEnabled = true;
        AuthGate.IsEnabled = true;
        if (_setupReturnFocus?.Focus(FocusState.Programmatic) != true)
        {
            if (AuthGate.Visibility == Visibility.Collapsed) SearchBox.Focus(FocusState.Programmatic);
            else if (CodeFields.Visibility == Visibility.Visible) CodeBox.Focus(FocusState.Programmatic);
            else if (LoginFields.Visibility == Visibility.Visible)
            {
                if (TextVerificationOptions.IsExpanded) AppleIdBox.Focus(FocusState.Programmatic);
                else AppleDeviceSignIn.Focus(FocusState.Programmatic);
            }
        }
        _setupReturnFocus = null;
        TryShowFirstAppTour();
    }

    private void ReviewICloudSetup_Click(object sender, RoutedEventArgs e) => ShowSetupGuide();
    private void RestartSignIn_Click(object sender, RoutedEventArgs e)
    {
        if (_verificationBusy) return;
        CodeBox.Text = "";
        PasswordBox.Password = "";
        GateError.IsOpen = false;
        ShowLogin();
    }
    private void SetupBack_Click(object sender, RoutedEventArgs e) { if (_setupStep > 0) { _setupStep--; RenderSetupStep(); } }
    private void SetupReturn_Click(object sender, RoutedEventArgs e) => CloseSetupGuide();

    private async void SetupNext_Click(object sender, RoutedEventArgs e)
    {
        if (_setupStep < ICloudSetupGuide.Steps.Count - 1) { _setupStep++; RenderSetupStep(); return; }
        if (_setupFirstRun) await CompleteFirstRunSetupAsync();
        else CloseSetupGuide();
    }

    private async void SetupSignIn_Click(object sender, RoutedEventArgs e) => await CompleteFirstRunSetupAsync();

    private async Task CompleteFirstRunSetupAsync()
    {
        CloseSetupGuide();
        _uiPreferences.ICloudSetupCompleted = true;
        SaveUiPreferences();
        await StartAccountAsync();
    }

    private void SetupDemo_Click(object sender, RoutedEventArgs e) { CloseSetupGuide(); LoadDemo(); ShowAppTour(); }

    private async void SetupStepLink_Click(object sender, RoutedEventArgs e)
    {
        var link = ICloudSetupGuide.Steps[_setupStep].Link ?? SelectedICloudRegion.RemindersUrl;
        try
        {
            if (!await global::Windows.System.Launcher.LaunchUriAsync(new Uri(link)))
                ShowSetupNotice(L10n.Get("OpenYourBrowser"), link);
        }
        catch { ShowSetupNotice(L10n.Get("CouldntOpenTheBrowser"), L10n.Format("OpenAddressInBrowser", link)); }
    }

    private void ShowSignInError(Exception error, SignInStage stage)
    {
        if (stage == SignInStage.Password && Reminders.Core.DemoAccount.IsDemoUsername(AppleIdBox.Text))
        {
            _lastSignInFailure = null;
            GateError.Title = L10n.Get("CouldntSignIn");
            GateError.Message = L10n.Error(error);
            GateError.IsOpen = true;
            return;
        }
        var syncError = error as SyncException;
        var code = error is OperationCanceledException ? "NETWORK" : syncError?.Code;
        var message = error is OperationCanceledException ? L10n.Get("SignInRequestTimedOut") : L10n.Error(error);
        var region = SelectedICloudRegion;
        _lastSignInFailure = SignInTroubleshooting.Explain(code, L10n.ForRegion(message, region), syncError?.Detail, stage,
            presentation => L10n.ForRegion(L10n.Message(presentation), region), error.GetPresentation()?.Key);
        GateError.Title = _lastSignInFailure.Title;
        GateError.Message = L10n.Format("SignInFailureDetails", _lastSignInFailure.Reason, _lastSignInFailure.NextStep);
        GateError.IsOpen = true;
    }

    private void CopySignInError_Click(object sender, RoutedEventArgs e)
    {
        if (_lastSignInFailure is not { } failure) return;
        try
        {
            var data = new DataPackage();
            data.SetText(L10n.Format("CopiedSignInError", AppUpdater.CurrentVersion.ToString(3), failure.Title, failure.Reason, failure.NextStep));
            Clipboard.SetContent(data);
            ShowSetupNotice(L10n.Get("SignInErrorCopied"), L10n.Get("SignInErrorCopiedDescription"));
        }
        catch { ShowSetupNotice(L10n.Get("CouldntCopyTheError"), L10n.Get("SignInErrorCopyFailedDescription")); }
    }

    private async void OpenAuthLogs_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppLog.FolderPath);
            if (!await global::Windows.System.Launcher.LaunchFolderPathAsync(AppLog.FolderPath))
                ShowSetupNotice(L10n.Get("LogFolder"), AppLog.FolderPath);
        }
        catch { ShowSetupNotice(L10n.Get("LogFolder"), L10n.Format("OpenFolderInExplorer", AppLog.FolderPath)); }
    }

    private void ShowSetupNotice(string title, string message)
    {
        SetupGuideNotice.Title = title;
        SetupGuideNotice.Message = message;
        SetupGuideNotice.IsOpen = true;
        SetupGuideNotice.Visibility = Visibility.Visible;
    }

    private void SetupGuideNotice_Closed(InfoBar sender, InfoBarClosedEventArgs args) => SetupGuideNotice.Visibility = Visibility.Collapsed;
}
