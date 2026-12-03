using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ChunkMaestro.Presentation;

namespace ChunkMaestro.Desktop;

public sealed partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();
    private FleetViewModel Model => (FleetViewModel) DataContext!;
    private async void OpenClick(object? sender, RoutedEventArgs args) => await Model.OpenAsync();
    private async void ReloadClick(object? sender, RoutedEventArgs args) => await Model.ReloadAsync();
    private async void FleetClick(object? sender, RoutedEventArgs args) => await Model.RegisterFleetAsync();
    private async void HostClick(object? sender, RoutedEventArgs args) => await Model.RegisterHostAsync();
    private async void InstanceClick(object? sender, RoutedEventArgs args) => await Model.RegisterInstanceAsync();

    private void ClearSearchClick(object? sender, RoutedEventArgs args)
    {
        Model.SearchQuery = "";
        this.FindControl<TextBox>("InventorySearchInput")!.Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        TextBox search = this.FindControl<TextBox>("InventorySearchInput")!;
        if (e.Key == Key.F && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)
        {
            search.BringIntoView();
            search.Focus();
            search.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && search.IsKeyboardFocusWithin)
        {
            Model.SearchQuery = "";
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    internal void ShowCloseFailure()
    {
        this.FindControl<TextBlock>("CloseFailure")!.IsVisible = true;
    }
}
