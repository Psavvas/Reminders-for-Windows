using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Reminders.Windows.Services;

namespace Reminders.Windows;

public sealed partial class MainWindow
{
    private const int WhatsNewRevision = 1;
    private bool _whatsNewPending;

    private void PrepareWhatsNew()
    {
        _whatsNewPending = _uiPreferences.ShouldOfferWhatsNew(WhatsNewRevision);
        // A fresh profile starts with these features, so establish its baseline before onboarding.
        if (!_whatsNewPending && _uiPreferences.LastSeenWhatsNewRevision < WhatsNewRevision)
            RememberWhatsNew();
    }

    private void RememberWhatsNew()
    {
        _uiPreferences.LastSeenWhatsNewRevision = WhatsNewRevision;
        SaveUiPreferences();
    }

    private bool CanChooseSignInRegion => LoginFields.Visibility == Visibility.Visible && !_accountBusy && !_verificationBusy;

    private async Task ShowWhatsNewAsync()
    {
        if (!_whatsNewPending) return;
        _whatsNewPending = false;
        if (_windowClosed || _dialogOpen || AppTourActive || _accountBusy || _verificationBusy || Root.XamlRoot is null) return;

        _dialogOpen = true;
        var openAccount = false;
        try
        {
            var savedLanguage = UiPreferences.LoadLanguage();
            var language = CreateAppLanguagePicker(savedLanguage);
            language.Header = L10n.Get("AppLanguage");
            var languageOptions = new StackPanel { Spacing = 8 };
            languageOptions.Children.Add(SettingsDescription(L10n.Get("WhatsNewLanguages")));
            languageOptions.Children.Add(language);
            languageOptions.Children.Add(SettingsDescription(L10n.Get("AppLanguageRestartDescription")));

            var canOpenAccount = _sync.IsRunning && !_sync.IsLocalDemo && AuthGate.Visibility == Visibility.Collapsed;
            var regionOptions = new StackPanel { Spacing = 8 };
            regionOptions.Children.Add(SettingsDescription(L10n.Get("WhatsNewChina")));
            var originalRegion = SignInRegionPicker.SelectedIndex;
            ComboBox? region = null;
            if (CanChooseSignInRegion)
            {
                region = new ComboBox
                {
                    Style = (Style)Application.Current.Resources["SettingsChoiceStyle"],
                    Header = L10n.Get("ICloudAccountRegion"),
                    ItemsSource = SignInRegionPicker.ItemsSource,
                    SelectedIndex = originalRegion
                };
                regionOptions.Children.Add(region);
            }
            else if (canOpenAccount)
                regionOptions.Children.Add(SettingsDescription(L10n.Get("WhatsNewChangeRegion")));

            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(SettingsCard(L10n.Get("WhatsNewLanguageTitle"), languageOptions));
            content.Children.Add(SettingsCard(L10n.Get("WhatsNewChinaTitle"), regionOptions));
            var dialog = new ContentDialog
            {
                XamlRoot = Root.XamlRoot,
                RequestedTheme = Root.RequestedTheme,
                FlowDirection = Root.FlowDirection,
                Title = L10n.Get("WhatsNewTitle"),
                Content = new ScrollViewer { Content = content, MaxHeight = 440 },
                PrimaryButtonText = L10n.Get("SaveChanges"),
                IsPrimaryButtonEnabled = false,
                SecondaryButtonText = canOpenAccount ? L10n.Get("WhatsNewAccountSettings") : "",
                CloseButtonText = L10n.Get("Done"),
                DefaultButton = ContentDialogButton.Close
            };
            void UpdateSave() => dialog.IsPrimaryButtonEnabled =
                language.SelectedValue is string selectedLanguage && selectedLanguage != savedLanguage
                || region is not null && region.SelectedIndex != originalRegion;
            language.SelectionChanged += (_, _) => UpdateSave();
            if (region is not null) region.SelectionChanged += (_, _) => UpdateSave();

            var result = await dialog.ShowAsync();
            if (_windowClosed) return;
            RememberWhatsNew();
            if (result == ContentDialogResult.Primary)
            {
                if (language.SelectedValue is string selectedLanguage && selectedLanguage != savedLanguage)
                    UiPreferences.SaveLanguage(selectedLanguage);
                if (region is not null && CanChooseSignInRegion)
                    SignInRegionPicker.SelectedIndex = region.SelectedIndex;
            }
            openAccount = result == ContentDialogResult.Secondary;
        }
        catch (Exception error)
        {
            AppLog.Error("Could not show or save What's new", error);
            if (!_windowClosed)
            {
                if (AuthGate.Visibility == Visibility.Visible)
                {
                    GateError.Message = L10n.Error(error);
                    GateError.IsOpen = true;
                }
                else ShowInfo(L10n.Get("WhatsNewTitle"), L10n.Error(error), InfoBarSeverity.Error);
            }
        }
        finally { _dialogOpen = false; }

        if (openAccount) await ShowSettingsAsync(AccountSettingsCategory);
    }
}
