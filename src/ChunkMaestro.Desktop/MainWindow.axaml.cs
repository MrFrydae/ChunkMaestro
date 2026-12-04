using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ChunkMaestro.Presentation;
using System.ComponentModel;

namespace ChunkMaestro.Desktop;

/// <summary>Responsive arrangement of the shell for the current window width.</summary>
internal enum ShellLayout
{
    /// <summary>Expanded sidebar with the inspector beside the inventory.</summary>
    Wide,
    /// <summary>Expanded sidebar with the inspector below the inventory.</summary>
    Medium,
    /// <summary>Icon rail with the inspector below the inventory.</summary>
    Narrow
}

public sealed partial class MainWindow : Window
{
    internal const double WideMinimumWidth = 1180;
    internal const double MediumMinimumWidth = 960;
    private FleetViewModel? observed;
    private IInputElement? returnFocus;

    public MainWindow()
    {
        InitializeComponent();
        SizeChanged += OnShellSizeChanged;
        ApplyLayout(Width);
    }

    internal ShellLayout Layout
    {
        get;
        private set;
    } = ShellLayout.Wide;

    private FleetViewModel Model => (FleetViewModel) DataContext!;

    protected override void OnDataContextChanged(EventArgs e)
    {
        if (observed is not null)
        {
            observed.PropertyChanged -= OnModelPropertyChanged;
        }

        observed = DataContext as FleetViewModel;
        if (observed is not null)
        {
            observed.PropertyChanged += OnModelPropertyChanged;
        }

        base.OnDataContextChanged(e);
        ApplyLayout(Bounds.Width > 0 ? Bounds.Width : Width);
    }

    private async void OpenClick(object? sender, RoutedEventArgs args) => await Model.OpenAsync();
    private async void ReloadClick(object? sender, RoutedEventArgs args) => await Model.ReloadAsync();
    private async void FleetClick(object? sender, RoutedEventArgs args) => await SubmitAsync(RegistrationKind.Fleet);
    private async void HostClick(object? sender, RoutedEventArgs args) => await SubmitAsync(RegistrationKind.Host);
    private async void InstanceClick(object? sender, RoutedEventArgs args) => await SubmitAsync(RegistrationKind.Instance);
    private void OpenFleetRegistrationClick(object? sender, RoutedEventArgs args) => OpenRegistration(RegistrationKind.Fleet, sender);
    private void OpenHostRegistrationClick(object? sender, RoutedEventArgs args) => OpenRegistration(RegistrationKind.Host, sender);
    private void OpenInstanceRegistrationClick(object? sender, RoutedEventArgs args) => OpenRegistration(RegistrationKind.Instance, sender);

    private void CancelRegistrationClick(object? sender, RoutedEventArgs args)
    {
        Model.CloseRegistration();
    }

    private void ShowStorageClick(object? sender, RoutedEventArgs args)
    {
        Model.ActiveSection = ShellSection.LocalStorage;
    }

    private void ShowInventoryClick(object? sender, RoutedEventArgs args)
    {
        Model.ActiveSection = ShellSection.Inventory;
    }

    private void ShowHierarchyClick(object? sender, RoutedEventArgs args)
    {
        Model.InventoryView = InventoryView.Hierarchy;
    }

    private void ClearSearchClick(object? sender, RoutedEventArgs args)
    {
        Model.SearchQuery = "";
        Find<TextBox>("InventorySearchInput").Focus();
    }

    /// <summary>Submits only the visible registration surface; a hidden or gated form cannot write.</summary>
    private async Task SubmitAsync(RegistrationKind kind)
    {
        if (Model.ActiveRegistration != kind)
        {
            return;
        }

        Task registration = kind switch
        {
            RegistrationKind.Fleet => Model.CanSubmitFleetRegistration ? Model.RegisterFleetAsync() : Task.CompletedTask,
            RegistrationKind.Host => Model.CanSubmitHostRegistration ? Model.RegisterHostAsync() : Task.CompletedTask,
            RegistrationKind.Instance => Model.CanSubmitInstanceRegistration ? Model.RegisterInstanceAsync() : Task.CompletedTask,
            _ => Task.CompletedTask
        };
        await registration;
    }

    private async void SubmitFromKeyboard(RegistrationKind kind) => await SubmitAsync(kind);

    private void OpenRegistration(RegistrationKind kind, object? source)
    {
        IInputElement? previous = source as IInputElement ?? FocusManager?.GetFocusedElement();
        if (!Model.OpenRegistration(kind))
        {
            return;
        }

        returnFocus = previous;
        // The panel was collapsed; focus is refused until it has been measured and arranged.
        UpdateLayout();
        Control first = kind switch
        {
            RegistrationKind.Fleet => Find<Control>("FleetNameInput"),
            RegistrationKind.Host => Find<Control>("FleetSelector"),
            _ => Find<Control>("HostSelector")
        };
        first.Focus(NavigationMethod.Tab);
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(FleetViewModel.ActiveSection))
        {
            ApplyLayout(Bounds.Width > 0 ? Bounds.Width : Width);
        }

        if (args.PropertyName == nameof(FleetViewModel.ActiveRegistration) && sender is FleetViewModel model && !model.IsRegistrationOpen)
        {
            // Bindings re-enable the shell in the same notification; restore once they have run.
            Dispatcher.UIThread.Post(RestoreFocusAfterRegistration, DispatcherPriority.Input);
        }
    }

    private void RestoreFocusAfterRegistration()
    {
        IInputElement? target = returnFocus;
        returnFocus = null;
        if (IsFocusable(target))
        {
            target!.Focus(NavigationMethod.Tab);
            return;
        }

        // A recovery gate disables the opener; the actionable next step is a manual reload.
        Button reload = Find<Button>(Model.IsStorageSection ? "StorageReload" : "Reload");
        if (reload.IsEffectivelyVisible && reload.IsEffectivelyEnabled)
        {
            reload.Focus(NavigationMethod.Tab);
            return;
        }

        TextBox search = Find<TextBox>("InventorySearchInput");
        if (search.IsEffectivelyVisible)
        {
            search.Focus(NavigationMethod.Tab);
        }
    }

    private static bool IsFocusable(IInputElement? element)
    {
        return element is InputElement input && input.IsEffectivelyVisible && input.IsEffectivelyEnabled && input.Focusable;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (DataContext is FleetViewModel model)
        {
            HandleShellKey(model, e);
        }

        base.OnKeyDown(e);
    }

    private void HandleShellKey(FleetViewModel model, KeyEventArgs e)
    {
        bool find = e.Key == Key.F && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta;
        if (model.IsRegistrationOpen)
        {
            // Modal scope: Escape only dismisses (never clears search or submits); search is unavailable.
            if (e.Key == Key.Escape)
            {
                model.CloseRegistration();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && e.Source is TextBox)
            {
                SubmitFromKeyboard(model.ActiveRegistration);
                e.Handled = true;
            }
            else if (find)
            {
                e.Handled = true;
            }

            return;
        }

        TextBox search = Find<TextBox>("InventorySearchInput");
        if (find)
        {
            model.ActiveSection = ShellSection.Inventory;
            search.BringIntoView();
            search.Focus();
            search.SelectAll();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && search.IsKeyboardFocusWithin)
        {
            model.SearchQuery = "";
            e.Handled = true;
        }
    }

    internal void ShowCloseFailure()
    {
        // The failure is pinned in the shell; a registration dialog (already gated by closing) must not cover it.
        if (DataContext is FleetViewModel model)
        {
            model.CloseRegistration();
        }

        Find<Border>("CloseFailureBanner").IsVisible = true;
        Find<TextBlock>("CloseFailure").IsVisible = true;
    }

    private void OnShellSizeChanged(object? sender, SizeChangedEventArgs args)
    {
        ApplyLayout(args.NewSize.Width);
    }

    /// <summary>Reflows panes instead of clipping: rail navigation and a stacked inspector at narrow widths.</summary>
    internal void ApplyLayout(double width)
    {
        if (double.IsNaN(width) || width <= 0)
        {
            return;
        }

        Layout = width >= WideMinimumWidth ? ShellLayout.Wide : width >= MediumMinimumWidth ? ShellLayout.Medium : ShellLayout.Narrow;
        bool rail = Layout == ShellLayout.Narrow;
        double height = Bounds.Height > 0 ? Bounds.Height : Height;
        bool beside = Layout == ShellLayout.Wide && height >= 640;
        bool large = width >= 1400;

        Border sidebar = Find<Border>("Sidebar");
        sidebar.Width = rail ? 60 : large ? 232 : 216;
        sidebar.Classes.Set("rail", rail);
        Find<Panel>("RailRegistrationGateSlot").IsVisible = rail;

        Grid inventory = Find<Grid>("InventoryLayout");
        inventory.ColumnDefinitions[1].Width = new GridLength(beside ? 16 : 0);
        inventory.ColumnDefinitions[2].Width = new GridLength(beside ? (large ? 340 : 300) : 0);
        ScrollViewer inspector = Find<ScrollViewer>("InspectorScroll");
        Grid.SetColumn(inspector, beside ? 2 : 0);
        Grid.SetRow(inspector, beside ? 0 : 2);

        // Only the wide, height-bounded workspace docks panes. Short/narrow windows keep one
        // page scroll so the inspector and all actions remain reachable without clipping.
        inventory.RowDefinitions[0].Height = beside ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        Find<ScrollViewer>("WorkspaceScroll").VerticalScrollBarVisibility = beside && observed?.IsInventorySection == true ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        Find<ScrollViewer>("InventoryScroll").VerticalScrollBarVisibility = beside ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        inspector.VerticalScrollBarVisibility = beside ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        bool compactSummary = Layout == ShellLayout.Narrow || height < 640;
        Find<Grid>("SummaryCards").IsVisible = !compactSummary;
        Find<Border>("SummaryCompact").IsVisible = compactSummary;

        bool storageSideBySide = width >= 1100;
        Grid storage = Find<Grid>("StorageColumns");
        storage.ColumnDefinitions[1].Width = new GridLength(storageSideBySide ? 16 : 0);
        storage.ColumnDefinitions[2].Width = storageSideBySide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Border guide = Find<Border>("StorageGuideCard");
        Grid.SetColumn(guide, storageSideBySide ? 2 : 0);
        Grid.SetRow(guide, storageSideBySide ? 0 : 2);
        guide.Margin = storageSideBySide ? new Thickness(0) : new Thickness(0, 16, 0, 0);

        if (!double.IsNaN(height) && height > 0)
        {
            Find<Border>("RegistrationDialog").MaxHeight = Math.Max(240, height - 32);
        }
    }

    private T Find<T>(string name)
        where T : Control
    {
        return this.FindControl<T>(name) ?? throw new InvalidOperationException($"Missing shell control {name}.");
    }
}
