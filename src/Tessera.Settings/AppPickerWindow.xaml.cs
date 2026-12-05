using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

namespace Tessera.Settings;

public partial class AppPickerWindow : Window
{
    public sealed record Entry(string Name, string Title);

    public string? SelectedProcess { get; private set; }

    public AppPickerWindow()
    {
        InitializeComponent();
        var entries = new List<Entry>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle != 0 && !string.IsNullOrWhiteSpace(p.MainWindowTitle) &&
                    !p.ProcessName.StartsWith("Tessera.", StringComparison.OrdinalIgnoreCase))
                    entries.Add(new Entry(p.ProcessName, p.MainWindowTitle));
            }
            catch { /* process exited or access denied */ }
            finally { p.Dispose(); }
        }
        AppList.ItemsSource = entries.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (AppList.SelectedItem is Entry en) { SelectedProcess = en.Name; DialogResult = true; }
    }

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e) => Ok_Click(sender, e);
}
