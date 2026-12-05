using System.Windows;
using System.Windows.Input;

namespace ToddlerLock;

public partial class UpdateDialog : Window
{
    public bool ShouldUpdate { get; private set; }

    public UpdateDialog(string latestVersion)
    {
        InitializeComponent();
        MessageText.Text = $"Version {latestVersion} is available. Would you like to open the download page?";
    }

    private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    protected override void OnKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
        {
            ShouldUpdate = false;
            Close();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    private void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        ShouldUpdate = true;
        Close();
    }

    private void SkipButton_Click(object sender, RoutedEventArgs e)
    {
        ShouldUpdate = false;
        Close();
    }
}
