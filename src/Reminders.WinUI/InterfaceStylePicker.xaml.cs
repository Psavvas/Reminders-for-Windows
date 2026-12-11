using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Reminders.Windows.Services;

namespace Reminders.Windows;

public sealed partial class InterfaceStylePicker : UserControl
{
    public InterfaceStylePicker()
    {
        InitializeComponent();
        Heading.Text = L10n.Get("InterfaceStyle");
        WindowsLabel.Text = L10n.Get("WindowsInterfaceStyle");
        AppleLabel.Text = L10n.Get("AppleInterfaceStyle");
        AutomationProperties.SetLabeledBy(WindowsOption, WindowsLabel);
        AutomationProperties.SetLabeledBy(AppleOption, AppleLabel);
    }

    public string SelectedStyle
    {
        get => AppleOption.IsChecked == true ? "apple" : "windows";
        set => (value == "apple" ? AppleOption : WindowsOption).IsChecked = true;
    }
}
