using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using ChunkMaestro.Application;
using ChunkMaestro.Desktop;
using ChunkMaestro.Domain;
using ChunkMaestro.Presentation;
using Xunit;

namespace ChunkMaestro.AvaloniaHeadlessTests;

public sealed class InventorySearchTests
{
    [AvaloniaTheory]
    [InlineData("sUrViVaL", "alpha.invalid", "Showing 3 of 7 registered items.")]
    [InlineData("minecraft.service", "alpha.invalid", "Showing 3 of 7 registered items.")]
    [InlineData("  HOME\tudp  19132 ", "alpha.invalid", "Showing 3 of 7 registered items.")]
    [InlineData("beta.invalid", "beta.invalid", "Showing 3 of 7 registered items.")]
    public async Task SearchKeepsMatchingTargetsAndTheirOwnParents(string query, string expectedAddress, string summary)
    {
        MemoryInventory store = CreateInventory();
        await using FleetViewModel model = new(_ => Task.FromResult<IFleetInventory>(store))
        {
            LocalStorageConfirmed = true
        };
        await model.OpenAsync();
        string[] allRows = model.Rows.ToArray();
        model.SearchQuery = query;

        Assert.Equal(summary, model.SearchSummary);
        Assert.Equal(allRows, model.Rows);
        Assert.Single(model.VisibleRows, row => row.Contains("Fleet ·", StringComparison.Ordinal));
        Assert.Single(model.VisibleRows, row => row.Contains("Host ·", StringComparison.Ordinal));
        Assert.Single(model.VisibleRows, row => row.Contains("Instance ·", StringComparison.Ordinal));
        Assert.Contains(expectedAddress, model.VisibleRows[1], StringComparison.Ordinal);
        Assert.StartsWith("Fleet ·", model.VisibleRows[0], StringComparison.Ordinal);
        Assert.Contains("Not enrolled / unknown", model.VisibleRows[2], StringComparison.Ordinal);
        Assert.False(model.CanOperate);
    }

    [AvaloniaFact]
    public async Task SearchDistinguishesNoMatchesFromEmptyStorageAndPreservesEndpointContext()
    {
        await using FleetViewModel model = new(_ => Task.FromResult<IFleetInventory>(CreateInventory()))
        {
            LocalStorageConfirmed = true
        };
        await model.OpenAsync();
        model.SearchQuery = "19132";
        Assert.Contains(model.VisibleRows, row => row.Contains("Java TCP", StringComparison.Ordinal));
        Assert.Contains(model.VisibleRows, row => row.Contains("Bedrock UDP", StringComparison.Ordinal));
        model.SearchQuery = "25565 25566";
        Assert.Empty(model.VisibleRows);
        Assert.True(model.HasNoSearchResults);
        Assert.False(model.IsEmpty);
        Assert.Equal("Showing 0 of 7 registered items.", model.SearchSummary);
        model.SearchQuery = "Empty";
        Assert.Equal(["Fleet · Empty"], model.VisibleRows);
        model.SearchQuery = " \t ";
        Assert.Equal(model.Rows, model.VisibleRows);

        await using FleetViewModel empty = new(_ => Task.FromResult<IFleetInventory>(new MemoryInventory()))
        {
            LocalStorageConfirmed = true,
            SearchQuery = "missing"
        };
        await empty.OpenAsync();
        Assert.True(empty.IsEmpty);
        Assert.False(empty.HasNoSearchResults);
    }

    [AvaloniaFact]
    public async Task SearchRetainsCachedSnapshotOnFailureAndReappliesAfterReload()
    {
        MemoryInventory store = CreateInventory();
        await using FleetViewModel model = new(_ => Task.FromResult<IFleetInventory>(store))
        {
            LocalStorageConfirmed = true
        };
        await model.OpenAsync();
        model.SelectedFleet = model.Fleets[0];
        model.SelectedHost = model.Hosts[0];
        model.SearchQuery = "Survival";
        string[] cached = model.VisibleRows.ToArray();
        store.FailRead = true;
        await model.ReloadAsync();
        Assert.Equal(cached, model.VisibleRows);
        Assert.False(model.CanRegister);
        model.SearchQuery = "beta.invalid";
        Assert.Contains(model.VisibleRows, row => row.Contains("Creative", StringComparison.Ordinal));
        Assert.Equal(store.Fleets[0], model.SelectedFleet);
        Assert.Equal(store.Hosts[0], model.SelectedHost);
        Assert.Contains("stale", model.Status, StringComparison.Ordinal);

        store.FailRead = false;
        store.Instances[1] = store.Instances[1] with
        {
            Name = "Renamed"
        };
        await model.ReloadAsync();
        Assert.Equal("beta.invalid", model.SearchQuery);
        Assert.Contains(model.VisibleRows, row => row.Contains("Renamed", StringComparison.Ordinal));
        Assert.DoesNotContain(model.VisibleRows, row => row.Contains("Creative", StringComparison.Ordinal));
        Assert.True(model.CanRegister);
    }

    [AvaloniaTheory]
    [InlineData(RawInputModifiers.Control)]
    [InlineData(RawInputModifiers.Meta)]
    public async Task KeyboardSearchAndClearUseTheActualBoundControls(RawInputModifiers modifiers)
    {
        await using FleetViewModel model = new(_ => Task.FromResult<IFleetInventory>(CreateInventory()))
        {
            LocalStorageConfirmed = true
        };
        await model.OpenAsync();
        MainWindow window = new()
        {
            DataContext = model
        };
        window.Show();
        try
        {
            TextBox search = window.FindControl<TextBox>("InventorySearchInput")!;
            Button clear = window.FindControl<Button>("ClearInventorySearch")!;
            Assert.False(clear.IsEnabled);
            // Find works from another section: it navigates to the inventory and focuses the search field.
            RadioButton storageNavigation = window.FindControl<RadioButton>("NavStorage")!;
            storageNavigation.IsChecked = true;
            Assert.True(model.IsStorageSection);
            Assert.True(storageNavigation.Focus());
            window.KeyPress(Key.F, modifiers, PhysicalKey.F, "f");
            window.KeyRelease(Key.F, modifiers, PhysicalKey.F, "f");
            Assert.True(model.IsInventorySection);
            Assert.True(search.IsFocused);
            window.KeyTextInput("Survival");
            Assert.Equal("Survival", model.SearchQuery);
            Assert.True(clear.IsEnabled);
            ListBox hierarchy = window.FindControl<ListBox>("InventoryHierarchy")!;
            Assert.Equal(model.VisibleTree, hierarchy.ItemsSource);
            Assert.Equal(["Home", "Node", "Survival"], model.VisibleTree.Select(row => row.Title));
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Assert.Equal("", search.Text);
            Assert.True(search.IsFocused);
            Assert.Equal(model.Rows, model.VisibleRows);

            window.KeyTextInput("absent");
            Assert.True(window.FindControl<TextBlock>("NoSearchResults")!.IsVisible);
            Assert.False(window.FindControl<TextBlock>("EmptyState")!.IsVisible);
            clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("", model.SearchQuery);
            Assert.True(search.IsFocused);
            Assert.False(window.FindControl<TextBlock>("NoSearchResults")!.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    private static MemoryInventory CreateInventory()
    {
        MemoryInventory store = new();
        Fleet home = new(new FleetId(Guid.NewGuid()), "Home");
        Fleet remote = new(new FleetId(Guid.NewGuid()), "Remote");
        store.Fleets.AddRange([home, remote, new Fleet(new FleetId(Guid.NewGuid()), "Empty")]);
        Host alpha = new(new HostId(Guid.NewGuid()), home.Id, "Node", "alpha.invalid", DateTimeOffset.UtcNow, Observation.Unknown);
        Host beta = new(new HostId(Guid.NewGuid()), remote.Id, "Node", "beta.invalid", DateTimeOffset.UtcNow, Observation.Unknown);
        store.Hosts.AddRange([alpha, beta]);
        store.Instances.Add(new Instance(new InstanceId(Guid.NewGuid()), alpha.Id, "Survival", "minecraft.service", DateTimeOffset.UtcNow,
            Observation.Unknown, [new Endpoint(EndpointEdition.Java, alpha.Address, 25565), new Endpoint(EndpointEdition.Bedrock, alpha.Address, 19132)]));
        store.Instances.Add(new Instance(new InstanceId(Guid.NewGuid()), beta.Id, "Creative", "creative.service", DateTimeOffset.UtcNow,
            Observation.Unknown, [new Endpoint(EndpointEdition.Java, beta.Address, 25566)]));
        return store;
    }
}
