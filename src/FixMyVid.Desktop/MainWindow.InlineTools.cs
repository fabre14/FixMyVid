using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace FixMyVid.Next;

public partial class MainWindow
{
    private bool HasInlineTool => InlineToolPane?.Visibility == Visibility.Visible;

    private async Task<bool> ShowInlineToolAsync(StudioToolPanel panel)
    {
        if (HasInlineTool || _busy) return false;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Complete(bool accepted) => completion.TrySetResult(accepted);
        void ClosePanel(object? sender, EventArgs e) => Complete(false);
        void Dismiss(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || e.Handled) return;
            e.Handled = true;
            Complete(false);
        }

        void Report(string message) => ActivityText.Text = message;

        panel.Completed += Complete;
        panel.StatusReported += Report;
        Closed += ClosePanel;
        KeyDown += Dismiss;
        InlineToolHost.Content = panel;
        InlineToolPane.Visibility = Visibility.Visible;
        WorkspaceNavigation.IsEnabled = ChooseFolderButton.IsEnabled = BrandCombo.IsEnabled =
            ProfileCombo.IsEnabled = AnalyzeButton.IsEnabled = SettingsButton.IsEnabled = false;
        RenderWorkspace();
        panel.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        try { return await completion.Task; }
        finally
        {
            panel.Completed -= Complete;
            panel.StatusReported -= Report;
            Closed -= ClosePanel;
            KeyDown -= Dismiss;
            InlineToolHost.Content = null;
            InlineToolPane.Visibility = Visibility.Collapsed;
            WorkspaceNavigation.IsEnabled = ChooseFolderButton.IsEnabled = BrandCombo.IsEnabled =
                ProfileCombo.IsEnabled = AnalyzeButton.IsEnabled = SettingsButton.IsEnabled = !_busy;
            if (_workspaceReady) RenderWorkspace();
        }
    }

    private async Task<MessageBoxResult> ChooseInlineAsync(string title, string message,
        string accept, string? alternate = null)
    {
        var panel = new StudioToolPanel();
        var result = MessageBoxResult.Cancel;
        var body = new StackPanel { Margin = new Thickness(18), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        var heading = new TextBlock { Text = title, FontSize = (double)FindResource("HeadingSize"), FontWeight = FontWeights.SemiBold };
        body.Children.Add(heading);
        body.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 16) });
        var buttons = new WrapPanel();
        body.Children.Add(buttons);
        panel.Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        AddOption("Cancel", MessageBoxResult.Cancel);
        if (alternate is not null) AddOption(alternate, MessageBoxResult.No);
        AddOption(accept, MessageBoxResult.Yes);
        await ShowInlineToolAsync(panel);
        return result;

        void AddOption(string label, MessageBoxResult choice)
        {
            var button = new Button { Content = label, Margin = new Thickness(0, 0, 8, 6),
                Style = (Style)FindResource(choice == MessageBoxResult.Yes ? "PrimaryButton" : "SecondaryButton") };
            button.Click += (_, _) => { result = choice; panel.Complete(choice != MessageBoxResult.Cancel); };
            buttons.Children.Add(button);
        }
    }
}
