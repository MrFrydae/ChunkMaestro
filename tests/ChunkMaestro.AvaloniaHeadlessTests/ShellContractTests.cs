using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ChunkMaestro.Application;
using ChunkMaestro.Desktop;
using ChunkMaestro.Domain;
using ChunkMaestro.Presentation;
using System.ComponentModel;
using Xunit;

namespace ChunkMaestro.AvaloniaHeadlessTests;

// Headless contract tests for the renovated shell. They execute the real XAML handlers and bindings,
// but raised clicks and synthetic keys are not native input, OS focus or screen-reader proof.
public sealed class ShellContractTests
{
    [AvaloniaTheory]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    public async Task SingleReadRecoveryBannerRetainsSanitizedFailureGuidanceOnBothPages(bool firstRead, bool rawIo, bool afterUncertainWrite)
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        Exception failure = rawIo
            ? new IOException("POISON private SQL path")
            : new FleetStorageException(StorageFailure.StorageUnavailable, "POISON private SQL path");
        if (firstRead)
        {
            store.ReadFailure = failure;
        }

        await using FleetViewModel model = Create(store);
        MainWindow window = Show(model);
        try
        {
            await model.OpenAsync();
            int writes = 0;
            if (!firstRead)
            {
                if (afterUncertainWrite)
                {
                    ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
                    model.FleetName = "Saved before response loss";
                    store.FailAfterWrite = true;
                    await ClickAndWaitAsync(model, window.FindControl<Button>("RegisterFleet")!);
                    writes = 1;
                }

                store.ReadFailure = failure;
                await model.ReloadAsync();
            }

            ShellDriver.Drain();
            Assert.True(model.HasReadFailure);
            Assert.Equal(!firstRead, model.HasSnapshot);
            Assert.Equal(afterUncertainWrite, model.IsWriteRecoveryRequired);
            Assert.False(model.CanRegister);
            TextBlock detail = window.FindControl<TextBlock>("InventoryBannerText")!;
            string guidance = rawIo
                ? "Preserve existing storage for recovery."
                : "Preserve the database, sidecars and recovery backups; use reviewed recovery with a compatible application.";
            ShellSection[] sections = [ShellSection.Inventory, ShellSection.LocalStorage];
            foreach (ShellSection section in sections)
            {
                model.ActiveSection = section;
                ShellDriver.Drain();
                Assert.True(detail.IsEffectivelyVisible);
                Assert.Contains(guidance, detail.Text, StringComparison.Ordinal);
                Assert.Contains(model.Error, detail.Text, StringComparison.Ordinal);
                Assert.DoesNotContain("POISON", detail.Text, StringComparison.Ordinal);
                Assert.False(window.FindControl<Border>("ErrorBanner")!.IsEffectivelyVisible);
                Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(detail));
                if (afterUncertainWrite)
                {
                    Assert.Contains("may or may not have been saved", detail.Text, StringComparison.Ordinal);
                }
            }

            // A different failure while the read gate remains set must update the same live region.
            store.ReadFailure = new FleetStorageException(StorageFailure.ControllerInUse, "POISON controller detail");
            await model.ReloadAsync();
            ShellDriver.Drain();
            Assert.Contains("Another desktop session holds this store. Close it before retrying.", detail.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("POISON", detail.Text, StringComparison.Ordinal);
            Assert.False(window.FindControl<Border>("ErrorBanner")!.IsEffectivelyVisible);
            Assert.False(model.CanRegister);
            Assert.Equal(writes, store.Writes);
            store.ReadFailure = null;
            await model.ReloadAsync();
            ShellDriver.Drain();
            Assert.True(model.CanRegister);
            Assert.False(model.HasReadFailure);
            Assert.Equal("", model.Error);
            Assert.DoesNotContain("Another desktop session", detail.Text, StringComparison.Ordinal);
            Assert.Equal(writes, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(1280, 800)]
    [InlineData(1440, 900)]
    public async Task ScrollingTwentyInstancesKeepsTheDockedInspectorVisible(int width, int height)
    {
        ShellInventory store = new();
        for (int fleetNumber = 0; fleetNumber < 4; fleetNumber++)
        {
            Fleet fleet = new(new FleetId(Guid.NewGuid()), $"Fleet {fleetNumber}");
            store.Memory.Fleets.Add(fleet);
            for (int hostNumber = 0; hostNumber < 2; hostNumber++)
            {
                Host host = new(new HostId(Guid.NewGuid()), fleet.Id, $"Host {hostNumber}", $"node{fleetNumber}{hostNumber}.invalid", DateTimeOffset.UtcNow, Observation.Unknown);
                store.Memory.Hosts.Add(host);
                for (int instanceNumber = 0; instanceNumber < 2 + hostNumber; instanceNumber++)
                {
                    store.Memory.Instances.Add(new Instance(new InstanceId(Guid.NewGuid()), host.Id, $"Instance {instanceNumber}", "minecraft.service", DateTimeOffset.UtcNow,
                        Observation.Unknown, [new Endpoint(EndpointEdition.Java, host.Address, 25565)]));
                }
            }
        }

        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            window.Width = width;
            window.Height = height;
            window.UpdateLayout();
            ShellDriver.Drain();
            Border inventory = window.FindControl<Border>("InventoryCard")!;
            ScrollViewer scroll = inventory.GetVisualAncestors().OfType<ScrollViewer>().First();
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height + 500);
            scroll.Offset = new Vector(0, scroll.ScrollBarMaximum.Y);
            model.SelectedHierarchyRow = model.VisibleTree.Last(row => row.IsInstance);
            ShellDriver.Drain();
            window.UpdateLayout();
            Assert.True(scroll.Offset.Y > 500);
            TextBlock name = window.FindControl<TextBlock>("InspectedInstanceName")!;
            Assert.True(name.IsEffectivelyVisible);
            AssertWithinHeight(window, name);
            Assert.Equal(model.SelectedInstance!.InstanceName, name.Text);
            Assert.Equal(1, store.Reads);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SelectedEditableAndReadOnlyTextHaveReadableContrastInBothThemes(bool dark)
    {
        await using FleetViewModel model = Create(ShellInventory.WithEmptyParents());
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
            TextBox search = window.FindControl<TextBox>("InventorySearchInput")!;
            model.SearchQuery = "Node";
            search.SelectAll();
            ShellDriver.Drain();
            Assert.Equal(4, search.SelectionEnd - search.SelectionStart);
            Assert.True(SelectionContrast(search.SelectionBrush, search.SelectionForegroundBrush) >= 4.5);
            model.IsStorageSection = true;
            SelectableTextBlock path = window.FindControl<SelectableTextBlock>("StoragePathText")!;
            path.SelectAll();
            Assert.True(SelectionContrast(path.SelectionBrush, path.SelectionForegroundBrush) >= 4.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task RecoveryHasOneVisibleBannerOnEitherPage(bool storagePage, bool uncertainWrite)
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            model.IsStorageSection = storagePage;
            ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
            model.FleetName = "Recovery fixture";
            store.FailAfterWrite = uncertainWrite;
            store.FailReadAfterWrite = !uncertainWrite;
            await ClickAndWaitAsync(model, window.FindControl<Button>("RegisterFleet")!);
            ShellDriver.Drain();
            Assert.False(model.IsRegistrationOpen);
            Assert.False(window.FindControl<Border>("ErrorBanner")!.IsEffectivelyVisible);
            Border recovery = window.FindControl<Border>("InventoryBanner")!;
            Assert.True(recovery.IsEffectivelyVisible);
            Assert.Equal(uncertainWrite, recovery.Classes.Contains("error"));
            Assert.Equal(!uncertainWrite, recovery.Classes.Contains("caution"));
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(window.FindControl<TextBlock>("InventoryBannerText")!));
            Assert.False(model.CanRegister);
            Assert.Equal(1, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ValidationIsAnnouncedOnlyInItsActiveDialogAndDoesNotLingerOnThePage()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
            model.FleetName = "Duplicate";
            store.WriteFailure = new FleetStorageException(StorageFailure.InvalidRegistration, "private conflict");
            await ClickAndWaitAsync(model, window.FindControl<Button>("RegisterFleet")!);
            TextBlock error = window.FindControl<TextBlock>("FleetRegistrationError")!;
            Assert.True(model.IsRegistrationOpen);
            Assert.True(error.IsEffectivelyVisible);
            Assert.True(error.IsEffectivelyEnabled);
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(error));
            Assert.False(window.FindControl<Border>("ErrorBanner")!.IsEffectivelyVisible);
            string message = model.Error;
            model.FleetName = "Corrected draft";
            Assert.Equal(message, error.Text);
            ShellDriver.Click(window.FindControl<Button>("CloseFleetRegistration")!);
            ShellDriver.Drain();
            Assert.False(error.IsEffectivelyVisible);
            Assert.False(window.FindControl<Border>("ErrorBanner")!.IsEffectivelyVisible);
            Assert.Equal(message, model.Error);
            Assert.Equal("Corrected draft", model.FleetName);
            Assert.True(model.CanRegister);
            ShellDriver.OpenRegistration(window, RegistrationKind.Host);
            Assert.False(window.FindControl<TextBlock>("HostRegistrationError")!.IsEffectivelyVisible);
            Assert.Equal(1, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ResizingAndSwitchingPagesPreservesScrollableContentAndSelection()
    {
        await using FleetViewModel model = Create(ShellInventory.WithEmptyParents());
        await model.OpenAsync();
        model.SelectedInstance = model.VisibleInstances.Single();
        MainWindow window = Show(model);
        try
        {
            window.Width = 1280;
            window.Height = 800;
            window.UpdateLayout();
            model.IsStorageSection = true;
            ShellDriver.Drain();
            ScrollViewer workspace = window.FindControl<ScrollViewer>("WorkspaceScroll")!;
            Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, workspace.VerticalScrollBarVisibility);
            model.IsInventorySection = true;
            ShellDriver.Drain();
            Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled, workspace.VerticalScrollBarVisibility);
            window.Height = 520;
            window.UpdateLayout();
            ShellDriver.Drain();
            Assert.Equal(0, Grid.GetColumn(window.FindControl<ScrollViewer>("InspectorScroll")!));
            Assert.Equal(2, Grid.GetRow(window.FindControl<ScrollViewer>("InspectorScroll")!));
            Assert.Equal(Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, workspace.VerticalScrollBarVisibility);
            window.FindControl<TextBlock>("InspectedInstanceName")!.BringIntoView();
            window.UpdateLayout();
            ShellDriver.Drain();
            AssertWithinHeight(window, window.FindControl<TextBlock>("InspectedInstanceName")!);
            window.Height = 800;
            window.UpdateLayout();
            ShellDriver.Drain();
            Assert.Equal(2, Grid.GetColumn(window.FindControl<ScrollViewer>("InspectorScroll")!));
            AssertWithinHeight(window, window.FindControl<TextBlock>("InspectedInstanceName")!);
            Assert.NotNull(model.SelectedInstance);
        }
        finally
        {
            window.Close();
        }
    }

    private static double SelectionContrast(IBrush? background, IBrush? foreground)
    {
        Color back = Assert.IsAssignableFrom<ISolidColorBrush>(background).Color;
        Color front = Assert.IsAssignableFrom<ISolidColorBrush>(foreground).Color;
        double first = Luminance(back);
        double second = Luminance(front);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte value)
        {
            double channel = value / 255.0;
            return channel <= 0.04045 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StoragePageRegistrationRecoveryFocusesItsVisibleReloadWithoutReplaying(bool uncertainWrite)
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            window.FindControl<RadioButton>("NavStorage")!.IsChecked = true;
            ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
            model.FleetName = "Saved before recovery";
            store.FailAfterWrite = uncertainWrite;
            store.FailReadAfterWrite = !uncertainWrite;
            await ClickAndWaitAsync(model, window.FindControl<Button>("RegisterFleet")!);
            ShellDriver.Drain();
            Assert.True(model.IsStorageSection);
            Assert.False(model.IsRegistrationOpen);
            Assert.False(model.CanRegister);
            Assert.Equal(uncertainWrite, model.IsWriteRecoveryRequired);
            Assert.Equal(!uncertainWrite, model.IsReadRecoveryRequired);
            Button reload = window.FindControl<Button>("StorageReload")!;
            Assert.True(reload.IsEffectivelyVisible);
            Assert.True(reload.IsEffectivelyEnabled);
            Assert.True(reload.IsFocused);
            Assert.Equal(1, store.Writes);
            Assert.Single(store.Memory.Fleets, fleet => fleet.Name == "Saved before recovery");
            store.Memory.FailRead = false;
            await ClickAndWaitAsync(model, reload);
            ShellDriver.Drain();
            Assert.True(model.CanRegister);
            Assert.Equal(1, store.Writes);
            Assert.Single(store.Memory.Fleets, fleet => fleet.Name == "Saved before recovery");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DockedInspectorConnectionSummaryWrapsInsideTheInspector()
    {
        await using FleetViewModel model = Create(ShellInventory.WithEmptyParents());
        await model.OpenAsync();
        model.SelectedInstance = model.VisibleInstances.Single();
        MainWindow window = Show(model);
        try
        {
            window.Width = 1280;
            window.UpdateLayout();
            ShellDriver.Drain();
            TextBlock summary = window.FindControl<TextBlock>("InspectedConnectionSummary")!;
            Border inspector = window.FindControl<Border>("InspectorCard")!;
            Point relative = summary.TranslatePoint(new Point(0, 0), inspector)!.Value;
            Assert.True(relative.X + summary.Bounds.Width <= inspector.Bounds.Width);
            Assert.True(summary.Bounds.Height > summary.FontSize * 1.5);
            Assert.Contains("Host contact unavailable", summary.Text, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task NarrowRailKeepsRegistrationGateVisibleWithoutHoverAndClearsItWhenReady()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        MainWindow window = Show(model);
        try
        {
            window.Width = 720;
            window.Height = 520;
            window.UpdateLayout();
            ShellDriver.Drain();
            TextBlock reason = window.FindControl<TextBlock>("CompactRegistrationGate")!;
            Assert.True(reason.IsEffectivelyVisible);
            Assert.False(window.FindControl<TextBlock>("RegistrationGateNotice")!.IsEffectivelyVisible);
            Assert.Contains("Open local storage", reason.Text, StringComparison.Ordinal);
            Assert.True(reason.IsEffectivelyEnabled);
            Assert.False(window.FindControl<Button>("OpenHostRegistration")!.IsEffectivelyEnabled);
            await model.OpenAsync();
            ShellDriver.Drain();
            Assert.False(reason.IsEffectivelyVisible);
            Assert.True(window.FindControl<Button>("OpenHostRegistration")!.IsEffectivelyEnabled);
            Assert.Equal(1, store.Reads);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task FirstLaunchShowsActualStoragePathAndOpensIntoInventoryWithSessionOnlyConsent()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        string path = Path.Combine("disposable-root", "ChunkMaestro", "Fleet");
        int opens = 0;
        await using FleetViewModel model = new(confirmed =>
        {
            Assert.True(confirmed);
            opens++;
            return Task.FromResult<IFleetInventory>(store);
        }, path);
        MainWindow window = Show(model);
        try
        {
            Assert.True(model.IsStorageSection);
            Assert.True(window.FindControl<RadioButton>("NavStorage")!.IsChecked);
            Assert.Equal(path, window.FindControl<SelectableTextBlock>("StoragePathText")!.Text);
            CheckBox consent = window.FindControl<CheckBox>("StorageConsent")!;
            Button open = window.FindControl<Button>("OpenStorage")!;
            Assert.False(model.LocalStorageConfirmed);
            Assert.NotEqual(true, consent.IsChecked);
            Assert.False(open.IsEnabled);
            Assert.Equal("—", Text(window, "FleetCount"));
            Assert.Equal("Store closed", model.StorageStateTitle);
            Assert.False(window.FindControl<Button>("OpenFleetRegistration")!.IsEnabled);

            consent.IsChecked = true;
            Assert.True(model.LocalStorageConfirmed);
            Assert.True(open.IsEnabled);
            await ClickAndWaitAsync(model, open);
            Assert.Equal(1, opens);
            Assert.True(model.IsInventorySection);
            Assert.True(window.FindControl<RadioButton>("NavInventory")!.IsChecked);
            Assert.False(consent.IsEffectivelyEnabled);
            Assert.Equal("Local store open", model.StorageStateTitle);
            Assert.Equal("2", Text(window, "FleetCount"));
            Assert.Equal("2", Text(window, "HostCount"));
            Assert.Equal("1", Text(window, "InstanceCount"));
            Assert.Equal(1, store.Reads);

            // Navigation is presentation only: no reads, writes or parent changes.
            window.FindControl<RadioButton>("NavStorage")!.IsChecked = true;
            Assert.True(model.IsStorageSection);
            Assert.True(window.FindControl<Button>("GoToInventory")!.IsVisible);
            ShellDriver.Click(window.FindControl<Button>("GoToInventory")!);
            Assert.True(model.IsInventorySection);
            Assert.Equal(1, store.Reads);
            Assert.Equal(0, store.Writes);
            Assert.Null(model.SelectedFleet);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task AllItemsIsDefaultAndKeepsEmptyParentsSearchableAndInspectableWithoutIo()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            ListBox hierarchy = window.FindControl<ListBox>("InventoryHierarchy")!;
            Assert.True(model.IsHierarchyView);
            Assert.True(hierarchy.IsEffectivelyVisible);
            Assert.False(window.FindControl<ListBox>("InstanceInspectorSelector")!.IsEffectivelyVisible);
            Assert.Contains(model.VisibleTree, row => row.IsFleet && row.Title == "Empty");
            Assert.Contains(model.VisibleTree, row => row.IsHost && row.Title == "Idle");

            TextBox search = window.FindControl<TextBox>("InventorySearchInput")!;
            search.Text = "Empty";
            InventoryTreeRow emptyFleet = Assert.Single(model.VisibleTree);
            Assert.True(emptyFleet.IsFleet);
            Assert.False(model.HasNoSearchResults);
            hierarchy.SelectedIndex = 0;
            InventoryParentEntry fleet = Assert.IsType<InventoryParentEntry>(model.SelectedParent);
            Assert.Equal(InventoryTargetKind.Fleet, fleet.Kind);
            Assert.True(window.FindControl<StackPanel>("ParentInspectorDetails")!.IsVisible);
            Assert.False(window.FindControl<StackPanel>("InstanceInspectorDetails")!.IsVisible);
            Assert.Equal("Empty", Text(window, "InspectedParentName"));
            Assert.Equal("No hosts registered", Text(window, "InspectedParentHosts"));

            search.Text = "idle";
            Assert.Equal(["Home", "Idle"], model.VisibleTree.Select(row => row.Title));
            Assert.Null(model.SelectedParent);
            hierarchy.SelectedIndex = 1;
            InventoryParentEntry host = Assert.IsType<InventoryParentEntry>(model.SelectedParent);
            Assert.Equal(InventoryTargetKind.Host, host.Kind);
            Assert.Equal("idle.invalid", Text(window, "InspectedParentAddress"));
            Assert.Equal("Home", Text(window, "InspectedParentFleet"));
            Assert.Contains("No instances", Text(window, "InspectedParentInstances"), StringComparison.Ordinal);
            Assert.True(window.FindControl<TextBlock>("InspectedParentStatus")!.IsVisible);

            // Inspection never chooses registration parents.
            Assert.Null(model.SelectedFleet);
            Assert.Null(model.SelectedHost);

            ShellDriver.UseInstanceView(window);
            Assert.Contains("appear in All items", model.InstanceListNotice, StringComparison.Ordinal);
            Assert.True(window.FindControl<TextBlock>("InstanceListNotice")!.IsEffectivelyVisible);
            search.Text = "";
            Assert.Contains("2 fleets or hosts have no instances and appear only in All items", model.InstanceListNotice, StringComparison.Ordinal);
            window.FindControl<RadioButton>("ShowHierarchyView")!.IsChecked = true;

            search.Text = "absent";
            Assert.True(window.FindControl<TextBlock>("NoSearchResults")!.IsVisible);
            Assert.False(window.FindControl<TextBlock>("EmptyState")!.IsVisible);
            Assert.False(hierarchy.IsEffectivelyVisible);
            Assert.Equal(1, store.Reads);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task HierarchyRowsAreKeyboardSelectableAndNameTheirFullContext()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            ListBox hierarchy = window.FindControl<ListBox>("InventoryHierarchy")!;
            hierarchy.SelectedIndex = 0;
            ListBoxItem first = Assert.IsType<ListBoxItem>(hierarchy.ContainerFromIndex(0));
            Assert.True(first.Focus());
            ShellDriver.Press(window, Key.Down);
            Assert.Same(model.VisibleTree[1], model.SelectedHierarchyRow);
            ShellDriver.Press(window, Key.Down);
            Assert.Same(model.VisibleTree[2], model.SelectedHierarchyRow);
            InventoryTreeRow instance = model.VisibleTree.Single(row => row.IsInstance);
            Assert.Contains("Home", instance.AccessibleText, StringComparison.Ordinal);
            Assert.Contains("node.invalid", instance.AccessibleText, StringComparison.Ordinal);
            Assert.Contains("unknown", instance.AccessibleText, StringComparison.OrdinalIgnoreCase);
            ListBoxItem container = Assert.IsType<ListBoxItem>(hierarchy.ContainerFromItem(instance));
            Assert.Equal(instance.AccessibleText, Avalonia.Automation.AutomationProperties.GetName(container));
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ParentInspectionRebindsByIdentityAndClearsWhenRemoved()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            model.SearchQuery = "idle";
            window.FindControl<ListBox>("InventoryHierarchy")!.SelectedIndex = 1;
            InventoryParentEntry cached = model.SelectedParent!;
            Host idle = store.Memory.Hosts.Single(host => host.Name == "Idle");
            store.Memory.Hosts[store.Memory.Hosts.IndexOf(idle)] = idle with
            {
                Name = "Idle renamed"
            };
            await model.ReloadAsync();
            InventoryParentEntry fresh = Assert.IsType<InventoryParentEntry>(model.SelectedParent);
            Assert.NotSame(cached, fresh);
            Assert.Equal(cached.HostId, fresh.HostId);
            Assert.Equal("Idle renamed", Text(window, "InspectedParentName"));
            store.Memory.Hosts.RemoveAll(host => host.Id == idle.Id);
            await model.ReloadAsync();
            Assert.Null(model.SelectedParent);
            Assert.False(window.FindControl<StackPanel>("ParentInspectorDetails")!.IsVisible);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task RegistrationParentsRebindByIdentityAndStaleObjectsAreNeverSubmitted()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            ShellDriver.OpenRegistration(window, RegistrationKind.Host);
            ComboBox fleets = window.FindControl<ComboBox>("FleetSelector")!;
            fleets.SelectedItem = model.Fleets.Single(fleet => fleet.Name == "Home");
            Fleet stale = model.SelectedFleet!;
            model.HostName = "Added";
            model.HostAddress = "added.invalid";
            ShellDriver.CloseRegistration(window);

            Fleet home = store.Memory.Fleets.Single(fleet => fleet.Id == stale.Id);
            store.Memory.Fleets[store.Memory.Fleets.IndexOf(home)] = home with
            {
                Name = "Home renamed"
            };
            await ClickAndWaitAsync(model, window.FindControl<Button>("Reload")!);
            Fleet current = Assert.IsType<Fleet>(model.SelectedFleet);
            Assert.NotSame(stale, current);
            Assert.Equal(stale.Id, current.Id);
            Assert.Equal("Home renamed", current.Name);
            model.SelectedFleet = stale;
            Assert.Same(current, model.SelectedFleet);
            ShellDriver.OpenRegistration(window, RegistrationKind.Host);
            Assert.Same(current, fleets.SelectedItem);
            Assert.Equal("Added", model.HostName);

            await ClickAndWaitAsync(model, window.FindControl<Button>("RegisterHost")!);
            Host added = store.Memory.Hosts.Single(host => host.Name == "Added");
            Assert.Equal(stale.Id, added.FleetId);

            // A parent removed by another reload is cleared, not matched by name.
            ShellDriver.OpenRegistration(window, RegistrationKind.Host);
            fleets.SelectedItem = model.Fleets.Single(fleet => fleet.Name == "Empty");
            ShellDriver.CloseRegistration(window);
            store.Memory.Fleets.RemoveAll(fleet => fleet.Name == "Empty");
            store.Memory.Fleets.Add(new Fleet(new FleetId(Guid.NewGuid()), "Empty"));
            await ClickAndWaitAsync(model, window.FindControl<Button>("Reload")!);
            Assert.Null(model.SelectedFleet);
            Assert.False(model.CanSubmitHostRegistration);
            Assert.Contains("parent fleet", model.HostRegistrationHint, StringComparison.Ordinal);
            Assert.Equal(1, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task EscapeInsideDialogDismissesWithoutClearingSearchOrWritingAndRestoresFocus()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            TextBox search = window.FindControl<TextBox>("InventorySearchInput")!;
            search.Text = "Node";
            Button opener = window.FindControl<Button>("OpenFleetRegistration")!;
            ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
            TextBox name = window.FindControl<TextBox>("FleetNameInput")!;
            Assert.True(name.IsFocused);
            Assert.False(window.FindControl<Grid>("ShellRoot")!.IsEffectivelyEnabled);
            window.KeyTextInput("Draft");
            Assert.Equal("Draft", model.FleetName);

            // Find is unavailable inside the modal scope.
            ShellDriver.Press(window, Key.F, RawInputModifiers.Control);
            Assert.True(model.IsFleetRegistrationOpen);
            Assert.True(name.IsFocused);
            Assert.False(search.IsFocused);

            ShellDriver.Press(window, Key.Escape);
            Assert.False(model.IsRegistrationOpen);
            Assert.Equal("Node", model.SearchQuery);
            Assert.Equal("Draft", model.FleetName);
            ShellDriver.Drain();
            Assert.True(opener.IsFocused);
            Assert.True(window.FindControl<Grid>("ShellRoot")!.IsEffectivelyEnabled);

            ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
            Assert.Equal("Draft", name.Text);
            ShellDriver.CloseRegistration(window);
            Assert.Equal(0, store.Writes);
            Assert.Equal(1, store.Reads);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task RepeatedEnterAndRaisedClicksDuringOneWriteCreateOneIdentity()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            store.WriteRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
            window.KeyTextInput("Once");
            ShellDriver.Press(window, Key.Enter);
            await store.WriteEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Task idle = WhenIdleAsync(model);
            ShellDriver.Press(window, Key.Enter);
            ShellDriver.Press(window, Key.Enter);
            window.FindControl<Button>("RegisterFleet")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, store.Writes);
            store.WriteRelease.SetResult();
            await idle.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.Single(store.Memory.Fleets, fleet => fleet.Name == "Once");
            Assert.Equal(1, store.Writes);
            Assert.False(model.IsRegistrationOpen);
            ShellDriver.Press(window, Key.Enter);
            Assert.Equal(1, store.Writes);
        }
        finally
        {
            store.WriteRelease?.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task HiddenFormsAndAccessKeysCannotSubmit()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            model.FleetName = "Hidden draft";
            Assert.True(model.CanSubmitFleetRegistration);
            Button fleet = window.FindControl<Button>("RegisterFleet")!;
            Assert.False(fleet.IsEffectivelyVisible);
            Assert.False(fleet.IsEffectivelyEnabled);
            fleet.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ShellDriver.OpenRegistration(window, RegistrationKind.Host);
            fleet.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            // Synthetic Alt+F: the hidden fleet form's access key. Native access-key routing is not proven here.
            window.KeyPress(Key.F, RawInputModifiers.Alt, PhysicalKey.F, "f");
            window.KeyRelease(Key.F, RawInputModifiers.Alt, PhysicalKey.F, "f");
            ShellDriver.Drain();
            Assert.True(model.IsHostRegistrationOpen);
            Assert.Equal(0, store.Writes);
            Assert.DoesNotContain(store.Memory.Fleets, item => item.Name == "Hidden draft");
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UncertainWriteAndReadFailureKeepDistinctBannersAndRecovery(bool uncertainWrite)
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            Border banner = window.FindControl<Border>("InventoryBanner")!;
            Assert.DoesNotContain("error", banner.Classes);
            Assert.DoesNotContain("caution", banner.Classes);
            if (uncertainWrite)
            {
                store.WriteFailure = new IOException("RAW private path");
                ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
                window.KeyTextInput("Maybe saved");
                await ClickAndWaitAsync(model, window.FindControl<Button>("RegisterFleet")!);
                Assert.False(model.IsRegistrationOpen);
                Assert.Equal("Registration outcome unknown — showing retained snapshot", Text(window, "InventoryBannerTitle"));
                Assert.Contains("may or may not have been saved", Text(window, "InventoryBannerText"), StringComparison.Ordinal);
                Assert.Contains("error", banner.Classes);
                Assert.DoesNotContain("caution", banner.Classes);
                Assert.Equal("Outcome unknown", model.StorageStateTitle);
                Assert.True(model.IsWriteRecoveryRequired);

                // A later read failure does not hide the stronger uncertain-write gate.
                store.Memory.FailRead = true;
                await ClickAndWaitAsync(model, window.FindControl<Button>("Reload")!);
                Assert.Equal("Registration outcome unknown — showing retained snapshot", Text(window, "InventoryBannerTitle"));
                Assert.Contains("error", banner.Classes);
            }
            else
            {
                store.Memory.FailRead = true;
                await ClickAndWaitAsync(model, window.FindControl<Button>("Reload")!);
                Assert.Equal("Reload failed — showing retained snapshot", Text(window, "InventoryBannerTitle"));
                Assert.Contains("caution", banner.Classes);
                Assert.DoesNotContain("error", banner.Classes);
                Assert.Equal("Reload required", model.StorageStateTitle);
                Assert.True(model.IsReadRecoveryRequired);
                Assert.False(model.IsWriteRecoveryRequired);
            }

            Assert.DoesNotContain("RAW", model.Error, StringComparison.Ordinal);
            Assert.False(model.OpenRegistration(RegistrationKind.Fleet));
            store.Memory.FailRead = false;
            store.WriteFailure = null;
            int writes = store.Writes;
            await ClickAndWaitAsync(model, window.FindControl<Button>("Reload")!);
            Assert.Equal("Local inventory only", Text(window, "InventoryBannerTitle"));
            Assert.DoesNotContain("error", banner.Classes);
            Assert.DoesNotContain("caution", banner.Classes);
            Assert.True(model.CanRegister);
            Assert.Equal(writes, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ReturnedWriteFollowedByReadFailureIsNotReportedAsFailedWrite()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            store.FailReadAfterWrite = true;
            ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
            window.KeyTextInput("Saved");
            await ClickAndWaitAsync(model, window.FindControl<Button>("RegisterFleet")!);
            Assert.Single(store.Memory.Fleets, fleet => fleet.Name == "Saved");
            Assert.False(model.IsRegistrationOpen);
            Assert.True(model.HasReadFailure);
            Assert.False(model.IsWriteRecoveryRequired);
            Assert.Equal("Reload failed — showing retained snapshot", Text(window, "InventoryBannerTitle"));
            Assert.Contains("may already be saved", Text(window, "InventoryBannerText"), StringComparison.Ordinal);
            Assert.DoesNotContain("retry", model.Error, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("retry", model.Status, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(model.Rows, row => row.Contains("Saved", StringComparison.Ordinal));
            ShellDriver.Drain();
            Assert.True(window.FindControl<Button>("Reload")!.IsFocused);
            Assert.Equal(1, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task BusyReloadGatesEveryRegistrationEntryPointAndKeepsNavigationLocal()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            store.ReadRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task reload = model.ReloadAsync();
            Assert.True(model.IsBusy);
            foreach (string name in new string[]
            {
                "OpenFleetRegistration", "OpenHostRegistration", "OpenInstanceRegistration", "OpenInstanceRegistrationPrimary"
            })
            {
                Button opener = window.FindControl<Button>(name)!;
                Assert.False(opener.IsEnabled, name);
                opener.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(model.IsRegistrationOpen, name);
            }

            Assert.Contains("Wait for the current local storage action", Text(window, "RegistrationGateNotice"), StringComparison.Ordinal);
            window.FindControl<RadioButton>("NavStorage")!.IsChecked = true;
            Assert.True(model.IsStorageSection);
            Assert.Equal("Working…", model.StorageStateTitle);
            Assert.Equal(2, store.Reads);
            store.ReadRelease.SetResult();
            await reload.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.True(model.CanRegister);
            Assert.Equal(2, store.Reads);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            store.ReadRelease?.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task ClosingDuringDialogWriteDisposesOnceWithoutFollowUpReadOrPublication()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = new()
        {
            DataContext = model
        };
        WindowCloseController close = new(window, model);
        TaskCompletionSource closed = ClosedSignal(window);
        window.Show();
        try
        {
            store.WriteRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
            window.KeyTextInput("Closing write");
            ShellDriver.Click(window.FindControl<Button>("RegisterFleet")!);
            await store.WriteEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            string[] rows = model.Rows.ToArray();
            window.Close();
            window.Close();
            Assert.True(window.IsVisible);
            Assert.False(window.IsEnabled);
            Assert.Equal(0, store.Disposals);
            store.WriteRelease.SetResult();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.False(close.CleanupFailed);
            Assert.Equal(1, store.Disposals);
            Assert.Equal(1, store.Writes);
            Assert.Equal(1, store.Reads);
            Assert.Equal(rows, model.Rows);
            Assert.False(model.CanRegister);
        }
        finally
        {
            store.WriteRelease?.TrySetResult();
        }
    }

    [AvaloniaFact]
    public async Task CleanupFailureWithOpenDialogPinsFailureAndKeepsDraftWithoutRetry()
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        store.FailDispose = true;
        FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = new()
        {
            DataContext = model
        };
        WindowCloseController close = new(window, model);
        TaskCompletionSource closed = ClosedSignal(window);
        window.Show();
        ShellDriver.OpenRegistration(window, RegistrationKind.Fleet);
        window.KeyTextInput("Unsent draft");
        window.Close();
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
        }, DispatcherPriority.Background, TestContext.Current.CancellationToken);
        Assert.True(close.CleanupFailed);
        Assert.True(window.IsVisible);
        Assert.False(model.IsRegistrationOpen);
        Assert.True(window.FindControl<Border>("CloseFailureBanner")!.IsVisible);
        Assert.True(window.FindControl<TextBlock>("CloseFailure")!.IsEffectivelyVisible);
        Assert.Equal("Unsent draft", model.FleetName);
        Assert.False(window.FindControl<Button>("OpenFleetRegistration")!.IsEnabled);
        Assert.Contains("closing", model.RegistrationGateText, StringComparison.Ordinal);
        Assert.Equal(0, store.Writes);
        Assert.Equal(1, store.Disposals);
        window.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(1, store.Disposals);
        Assert.Equal(0, store.Writes);
    }

    [AvaloniaTheory]
    [InlineData(720, 520, "Narrow")]
    [InlineData(1024, 768, "Medium")]
    [InlineData(1280, 800, "Wide")]
    [InlineData(1440, 900, "Wide")]
    public async Task LayoutReflowsWithoutClippingPrimaryActionsOrDialogFooter(int width, int height, string expected)
    {
        ShellInventory store = ShellInventory.WithEmptyParents();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = new()
        {
            DataContext = model,
            Width = width,
            Height = height
        };
        window.Show();
        try
        {
            window.UpdateLayout();
            ShellLayout layout = Enum.Parse<ShellLayout>(expected);
            Assert.Equal(layout, window.Layout);
            Border sidebar = window.FindControl<Border>("Sidebar")!;
            Assert.Equal(layout == ShellLayout.Narrow, sidebar.Classes.Contains("rail"));
            Assert.Equal(layout == ShellLayout.Wide ? 2 : 0, Grid.GetColumn(window.FindControl<ScrollViewer>("InspectorScroll")!));
            Assert.Equal(layout == ShellLayout.Narrow, window.FindControl<Border>("SummaryCompact")!.IsVisible);
            AssertWithinWidth(window, window.FindControl<Button>("Reload")!);
            AssertWithinWidth(window, window.FindControl<Button>("OpenInstanceRegistrationPrimary")!);
            AssertWithinWidth(window, window.FindControl<TextBox>("InventorySearchInput")!);
            Assert.True(window.FindControl<Button>("OpenFleetRegistration")!.IsEffectivelyVisible);

            ShellDriver.OpenRegistration(window, RegistrationKind.Instance);
            window.UpdateLayout();
            foreach (string name in new string[]
            {
                "RegisterInstance", "CloseInstanceRegistration", "JavaPortInput", "BedrockPortInput"
            })
            {
                Control control = window.FindControl<Control>(name)!;
                Assert.True(control.IsEffectivelyVisible, name);
                AssertWithinWidth(window, control);
            }

            // The dialog body scrolls; its footer actions stay inside the window.
            AssertWithinHeight(window, window.FindControl<Button>("RegisterInstance")!);
            AssertWithinHeight(window, window.FindControl<Button>("CloseInstanceRegistration")!);
        }
        finally
        {
            window.Close();
        }
    }

    private static void AssertWithinWidth(Window window, Control control)
    {
        Point origin = control.TranslatePoint(new Point(0, 0), window) ?? throw new InvalidOperationException(control.Name);
        Assert.True(origin.X >= 0, control.Name);
        Assert.True(origin.X + control.Bounds.Width <= window.ClientSize.Width + 0.5, $"{control.Name} ends at {origin.X + control.Bounds.Width} of {window.ClientSize.Width}");
    }

    private static void AssertWithinHeight(Window window, Control control)
    {
        Point origin = control.TranslatePoint(new Point(0, 0), window) ?? throw new InvalidOperationException(control.Name);
        Assert.True(origin.Y >= 0, control.Name);
        Assert.True(origin.Y + control.Bounds.Height <= window.ClientSize.Height + 0.5, $"{control.Name} ends at {origin.Y + control.Bounds.Height} of {window.ClientSize.Height}");
    }

    private static FleetViewModel Create(ShellInventory store) => new(_ => Task.FromResult<IFleetInventory>(store))
    {
        LocalStorageConfirmed = true
    };

    private static MainWindow Show(FleetViewModel model)
    {
        MainWindow window = new()
        {
            DataContext = model
        };
        window.Show();
        return window;
    }

    private static string Text(MainWindow window, string name) => window.FindControl<TextBlock>(name)!.Text!;

    private static TaskCompletionSource ClosedSignal(Window window)
    {
        TaskCompletionSource signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => signal.TrySetResult();
        return signal;
    }

    private static Task WhenIdleAsync(FleetViewModel model)
    {
        TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(FleetViewModel.CanReload) && !model.IsBusy)
            {
                model.PropertyChanged -= Changed;
                completed.TrySetResult();
            }
        }

        model.PropertyChanged += Changed;
        return completed.Task;
    }

    private static async Task ClickAndWaitAsync(FleetViewModel model, Button button)
    {
        Task idle = WhenIdleAsync(model);
        ShellDriver.Click(button);
        await idle.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }

    /// <summary>Disposable in-memory local service with explicit fault and contention injection.</summary>
    private sealed class ShellInventory : IFleetInventory, IAsyncDisposable
    {
        public MemoryInventory Memory
        {
            get;
        } = new();
        public int Reads;
        public int Writes;
        public int Disposals;
        public bool FailDispose;
        public bool FailReadAfterWrite;
        public Exception? ReadFailure;
        public bool FailAfterWrite;
        public Exception? WriteFailure;
        public TaskCompletionSource? WriteRelease;
        public TaskCompletionSource? ReadRelease;
        public TaskCompletionSource WriteEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public static ShellInventory WithEmptyParents()
        {
            ShellInventory store = new();
            Fleet home = new(new FleetId(Guid.NewGuid()), "Home");
            Fleet empty = new(new FleetId(Guid.NewGuid()), "Empty");
            Host node = new(new HostId(Guid.NewGuid()), home.Id, "Node", "node.invalid", DateTimeOffset.UtcNow, Observation.Unknown);
            Host idle = new(new HostId(Guid.NewGuid()), home.Id, "Idle", "idle.invalid", DateTimeOffset.UtcNow, Observation.Unknown);
            store.Memory.Fleets.AddRange([home, empty]);
            store.Memory.Hosts.AddRange([node, idle]);
            store.Memory.Instances.Add(new Instance(new InstanceId(Guid.NewGuid()), node.Id, "Survival", "minecraft.service", DateTimeOffset.UtcNow,
                Observation.Unknown, [new Endpoint(EndpointEdition.Java, node.Address, 25565)]));
            return store;
        }

        public async Task<FleetInventory> ReadAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            if (ReadRelease is not null)
            {
                await ReadRelease.Task;
            }

            if (ReadFailure is not null)
            {
                throw ReadFailure;
            }

            return await Memory.ReadAsync(cancellationToken);
        }

        public Task RegisterFleetAsync(FleetId id, string name, CancellationToken cancellationToken = default) =>
            WriteAsync(() => Memory.RegisterFleetAsync(id, name, cancellationToken));
        public Task RegisterHostAsync(HostId id, FleetId fleetId, string name, string address, CancellationToken cancellationToken = default) =>
            WriteAsync(() => Memory.RegisterHostAsync(id, fleetId, name, address, cancellationToken));
        public Task RegisterInstanceAsync(InstanceId id, HostId hostId, string name, string serviceName,
            IReadOnlyList<Endpoint> endpoints, CancellationToken cancellationToken = default) =>
            WriteAsync(() => Memory.RegisterInstanceAsync(id, hostId, name, serviceName, endpoints, cancellationToken));

        private async Task WriteAsync(Func<Task> write)
        {
            Writes++;
            WriteEntered.TrySetResult();
            if (WriteRelease is not null)
            {
                await WriteRelease.Task;
            }

            if (WriteFailure is not null)
            {
                throw WriteFailure;
            }

            await write();
            if (FailAfterWrite)
            {
                throw new IOException("Injected response failure after committed metadata");
            }

            if (FailReadAfterWrite)
            {
                Memory.FailRead = true;
            }
        }

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return FailDispose ? ValueTask.FromException(new IOException("private SQL path")) : ValueTask.CompletedTask;
        }
    }
}
