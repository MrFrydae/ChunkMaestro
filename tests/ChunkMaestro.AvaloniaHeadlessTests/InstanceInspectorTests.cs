using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ChunkMaestro.Application;
using ChunkMaestro.Desktop;
using ChunkMaestro.Domain;
using ChunkMaestro.Presentation;
using Xunit;

namespace ChunkMaestro.AvaloniaHeadlessTests;

public sealed class InstanceInspectorTests
{
    [AvaloniaFact]
    public async Task ClosedEmptyAndNoInstanceSnapshotsExplainHowToBeginWithoutSampleDetails()
    {
        InspectorInventory store = new()
        {
            Snapshot = new FleetInventory([], [], [], RegisteredAt)
        };
        await using FleetViewModel model = Create(store);
        MainWindow window = Show(model);
        try
        {
            Assert.Contains("Open local storage", Text(window, "InspectorPrompt"), StringComparison.Ordinal);
            Assert.False(window.FindControl<StackPanel>("InstanceInspectorDetails")!.IsVisible);
            Assert.Empty(model.VisibleInstances);
            Assert.Null(model.SelectedInstance);
            Assert.Equal(0, store.Reads);
            await model.OpenAsync();
            Assert.Contains("No instances are registered", Text(window, "InspectorPrompt"), StringComparison.Ordinal);
            Assert.Empty(model.VisibleInstances);
            store.Snapshot = CreateSnapshot() with
            {
                Instances = []
            };
            await model.ReloadAsync();
            Assert.False(model.IsEmpty);
            Assert.Empty(model.VisibleInstances);
            Assert.Contains("Register a fleet and host", Text(window, "InspectorPrompt"), StringComparison.Ordinal);
            Assert.False(window.FindControl<StackPanel>("InstanceInspectorDetails")!.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task KeyboardSelectionDistinguishesDuplicateNamesWithoutIoOrRegistrationChanges()
    {
        InspectorInventory store = new();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        model.SelectedFleet = model.Fleets[0];
        model.SelectedHost = model.Hosts[0];
        model.FleetName = "Registration fleet";
        model.HostName = "Registration host";
        model.HostAddress = "registration.invalid";
        model.InstanceName = "Registration instance";
        model.ServiceName = "registration.service";
        model.JavaPort = "25567";
        model.BedrockPort = "19133";
        MainWindow window = Show(model);
        try
        {
            ListBox selector = Selector(window);
            Assert.Same(selector, window.FindControl<Label>("InstanceInspectorLabel")!.Target);
            Assert.Equal("Inspect registered instance", AutomationProperties.GetName(selector));
            selector.BringIntoView();
            window.FindControl<TextBox>("InventorySearchInput")!.Focus();
            Press(window, Key.Tab);
            Assert.True(selector.IsKeyboardFocusWithin);
            Press(window, Key.Space);
            Assert.Same(model.VisibleInstances[0], model.SelectedInstance);
            ListBoxItem firstItem = selector.GetVisualDescendants().OfType<ListBoxItem>().First();
            Assert.Equal(model.VisibleInstances[0].DisplayName, ControlAutomationPeer.CreatePeerForElement(firstItem)!.GetName());
            Assert.Contains("Fleet: Home", model.SelectedInstance!.DisplayName, StringComparison.Ordinal);
            Press(window, Key.Down);
            Assert.Same(model.VisibleInstances[1], model.SelectedInstance);
            Assert.Equal("Duplicate", model.SelectedInstance!.InstanceName);
            Assert.Contains("Fleet: Remote", model.SelectedInstance.DisplayName, StringComparison.Ordinal);
            Assert.Contains("beta.invalid", model.SelectedInstance.DisplayName, StringComparison.Ordinal);
            Assert.NotEqual(model.VisibleInstances[0].Id, model.VisibleInstances[1].Id);
            Assert.NotEqual(model.VisibleInstances[0].HostId, model.VisibleInstances[1].HostId);
            Assert.NotEqual(model.VisibleInstances[0].FleetId, model.VisibleInstances[1].FleetId);
            Assert.Equal("Duplicate", Text(window, "InspectedInstanceName"));
            Assert.Equal("Node · beta.invalid · Remote", Text(window, "InspectedContext"));
            Assert.Equal("Remote", Text(window, "InspectedFleetName"));
            Assert.Equal("Node", Text(window, "InspectedHostName"));
            Assert.Equal("beta.invalid", Text(window, "InspectedHostAddress"));
            Assert.Equal("second.service", Text(window, "InspectedServiceName"));
            Assert.Same(model.Fleets[0], model.SelectedFleet);
            Assert.Same(model.Hosts[0], model.SelectedHost);
            Assert.Equal("Registration fleet", model.FleetName);
            Assert.Equal("Registration host", model.HostName);
            Assert.Equal("registration.invalid", model.HostAddress);
            Assert.Equal("Registration instance", model.InstanceName);
            Assert.Equal("registration.service", model.ServiceName);
            Assert.Equal("25567", model.JavaPort);
            Assert.Equal("19133", model.BedrockPort);
            Assert.True(model.CanSubmitFleetRegistration);
            Assert.True(model.CanSubmitHostRegistration);
            Assert.True(model.CanSubmitInstanceRegistration);
            Assert.False(model.CanOperate);
            Assert.False(window.FindControl<Button>("RemoteOperations")!.IsEnabled);
            Assert.Equal(1, store.Reads);
            Assert.Equal(0, store.Writes);
            string status = Text(window, "InspectedUnknownStatus");
            Assert.Contains("Enrollment: not enrolled / unknown", status, StringComparison.Ordinal);
            Assert.Contains("Health: unknown (not probed)", status, StringComparison.Ordinal);
            Assert.Contains("Last host contact: unavailable", status, StringComparison.Ordinal);
            Assert.Contains("Players, TPS/MSPT, memory and alerts: unavailable", status, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task DuplicateInstanceNamesOnOneHostRemainDistinctByServiceAndIdentity()
    {
        InspectorInventory store = new();
        Instance first = store.Snapshot.Instances.Single(instance => instance.ServiceName == "first.service");
        Instance sibling = first with
        {
            Id = new InstanceId(Guid.NewGuid()),
            ServiceName = "sibling.service",
            Endpoints = [new Endpoint(EndpointEdition.Java, "java.alpha.invalid", 25568)]
        };
        store.Snapshot = store.Snapshot with
        {
            Instances = [first, sibling]
        };
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            Assert.Equal(2, model.VisibleInstances.Count);
            Assert.NotEqual(model.VisibleInstances[0].DisplayName, model.VisibleInstances[1].DisplayName);
            Selector(window).SelectedIndex = 1;
            Assert.Equal(sibling.Id, model.SelectedInstance!.Id);
            Assert.Equal(first.HostId, model.SelectedInstance.HostId);
            Assert.Equal("sibling.service", Text(window, "InspectedServiceName"));
            Assert.Contains("25568", Assert.Single(model.SelectedInstance.Endpoints), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(" TCP 25565 ")]
    [InlineData("bedrock udp 19132")]
    [InlineData("java.alpha.invalid")]
    [InlineData("bedrock.alpha.invalid")]
    public async Task EndpointSearchUsesOverviewMatchAndRetainsBothProtocols(string query)
    {
        InspectorInventory store = new();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            window.FindControl<TextBox>("InventorySearchInput")!.Text = query;
            InstanceInspectorEntry match = Assert.Single(model.VisibleInstances);
            Assert.Equal(store.Snapshot.Instances.Single(instance => instance.ServiceName == "first.service").Id, match.Id);
            Assert.Single(model.VisibleRows, row => row.Contains("Instance ·", StringComparison.Ordinal));
            Selector(window).SelectedIndex = 0;
            Assert.Same(match, model.SelectedInstance);
            Assert.Equal(match.Endpoints, window.FindControl<ItemsControl>("InspectedEndpoints")!.ItemsSource);
            Assert.Equal(2, match.Endpoints.Count);
            Assert.Contains("Java TCP · java.alpha.invalid:25565", match.Endpoints[0], StringComparison.Ordinal);
            Assert.Contains("Bedrock UDP · bedrock.alpha.invalid:19132", match.Endpoints[1], StringComparison.Ordinal);
            // Invariant, explicit-offset timestamps; the snapshot read time is never presented as host contact.
            Assert.Equal("2026-11-01 10:00:00 UTC+00:00", Text(window, "InspectedRegistrationTime"));
            Assert.Equal("2026-11-03 10:00:00 UTC+00:00 · NOT a host contact", Text(window, "InspectedSnapshotTime"));
            Assert.Equal(1, store.Reads);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SearchHidingSelectionClearsActualDetailsAndRejectsHiddenOrForgedSelection()
    {
        InspectorInventory store = new();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            InstanceInspectorEntry original = model.VisibleInstances[0];
            model.SelectedInstance = original with
            {
                InstanceName = "Forged metadata",
                HostAddress = "forged.invalid"
            };
            Assert.Same(original, model.SelectedInstance);
            Assert.Equal("Duplicate", Text(window, "InspectedInstanceName"));
            model.SearchQuery = "beta.invalid";
            Assert.Null(model.SelectedInstance);
            Assert.Null(Selector(window).SelectedItem);
            Assert.False(window.FindControl<StackPanel>("InstanceInspectorDetails")!.IsVisible);
            Assert.Null(window.FindControl<ItemsControl>("InspectedEndpoints")!.ItemsSource);
            model.SelectedInstance = original;
            Assert.Null(model.SelectedInstance);
            model.SelectedInstance = model.VisibleInstances[0] with
            {
                Id = new InstanceId(Guid.NewGuid())
            };
            Assert.Null(model.SelectedInstance);
            Selector(window).SelectedIndex = 0;
            model.SearchQuery = "missing";
            Assert.Null(model.SelectedInstance);
            Assert.Empty(model.VisibleInstances);
            Assert.Contains("Clear search", Text(window, "InspectorPrompt"), StringComparison.Ordinal);
            model.SearchQuery = "";
            Assert.Null(model.SelectedInstance);
            Assert.False(window.FindControl<StackPanel>("InstanceInspectorDetails")!.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SuccessfulReloadRebindsSelectedIdToFreshNamesParentsEndpointsAndTimestamps()
    {
        InspectorInventory store = new();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            model.SearchQuery = "Duplicate";
            Selector(window).SelectedIndex = 0;
            InstanceInspectorEntry old = model.SelectedInstance!;
            store.Snapshot = ChangedSnapshot(store.Snapshot);
            await model.ReloadAsync();
            InstanceInspectorEntry fresh = Assert.IsType<InstanceInspectorEntry>(model.SelectedInstance);
            Assert.Equal(old.Id, fresh.Id);
            Assert.NotSame(old, fresh);
            Assert.Same(fresh, Selector(window).SelectedItem);
            Assert.Equal("Duplicate", model.SearchQuery);
            Assert.Equal("Duplicate fresh", Text(window, "InspectedInstanceName"));
            Assert.Equal("Fresh fleet", Text(window, "InspectedFleetName"));
            Assert.Equal("Fresh host", Text(window, "InspectedHostName"));
            Assert.Equal("fresh.invalid", Text(window, "InspectedHostAddress"));
            Assert.Equal("fresh.service", Text(window, "InspectedServiceName"));
            Assert.Equal("2026-11-02 10:00:00 UTC+00:00", Text(window, "InspectedRegistrationTime"));
            Assert.Equal("2026-11-04 10:00:00 UTC+00:00 · NOT a host contact", Text(window, "InspectedSnapshotTime"));
            Assert.Contains("Java TCP · fresh.invalid:25570", Assert.Single(fresh.Endpoints), StringComparison.Ordinal);
            model.SelectedInstance = old;
            Assert.Same(fresh, model.SelectedInstance);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReloadClearsSelectionWhenRemovedOrNoLongerMatching(bool removed)
    {
        InspectorInventory store = new();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            model.SearchQuery = "alpha.invalid";
            Selector(window).SelectedIndex = 0;
            store.Snapshot = removed ? store.Snapshot with
            {
                Instances = [store.Snapshot.Instances.Single(instance => instance.ServiceName == "second.service")]
            } : ChangedSnapshot(store.Snapshot);
            await model.ReloadAsync();
            Assert.Null(model.SelectedInstance);
            Assert.Null(Selector(window).SelectedItem);
            Assert.False(window.FindControl<StackPanel>("InstanceInspectorDetails")!.IsVisible);
            Assert.Empty(model.VisibleInstances);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task FailedReloadRetainsSelectionAndShowsStaleUnknownGuidanceInsideInspector()
    {
        InspectorInventory store = new();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            Selector(window).SelectedIndex = 0;
            InstanceInspectorEntry cached = model.SelectedInstance!;
            store.Snapshot = ChangedSnapshot(store.Snapshot);
            store.FailRead = true;
            await model.ReloadAsync();
            Assert.Same(cached, model.SelectedInstance);
            Assert.Same(cached, Selector(window).SelectedItem);
            Assert.Equal("Duplicate", Text(window, "InspectedInstanceName"));
            Assert.Contains("stale", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            Assert.Contains("Remote state is unknown", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            Assert.DoesNotContain("private", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            Assert.False(model.CanRegister);
            model.SearchQuery = "bedrock 19132";
            Assert.Same(cached, model.SelectedInstance);
            store.FailRead = false;
            await model.ReloadAsync();
            Assert.Null(model.SelectedInstance);
            Assert.True(model.CanRegister);
            Assert.DoesNotContain("stale", Text(window, "InspectorNotice"), StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task UncertainWriteRetainsInspectorUntilExplicitRecoveryWithoutReplay()
    {
        InspectorInventory store = new();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            Selector(window).SelectedIndex = 0;
            InstanceInspectorEntry cached = model.SelectedInstance!;
            store.FailWrite = true;
            model.FleetName = "Additional";
            await model.RegisterFleetAsync();
            Assert.Same(cached, model.SelectedInstance);
            Assert.Contains("Registration outcome is unknown", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            Assert.Contains("stale", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            Assert.Equal(1, store.Reads);
            Assert.Equal(1, store.Writes);
            Assert.False(model.CanRegister);
            await model.RegisterFleetAsync();
            Assert.Equal(1, store.Writes);
            store.FailRead = true;
            await model.ReloadAsync();
            Assert.Same(cached, model.SelectedInstance);
            Assert.Contains("Registration outcome is unknown", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            store.FailRead = false;
            store.Snapshot = ChangedSnapshot(store.Snapshot);
            await model.ReloadAsync();
            Assert.Equal(cached.Id, model.SelectedInstance!.Id);
            Assert.Equal("Duplicate fresh", model.SelectedInstance.InstanceName);
            Assert.True(model.CanRegister);
            Assert.DoesNotContain("outcome is unknown", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            Assert.Equal(1, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task PendingReloadKeepsCachedInspectionAndClosePreventsLateSnapshotPublication()
    {
        InspectorInventory store = new();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            Selector(window).SelectedIndex = 0;
            InstanceInspectorEntry cached = model.SelectedInstance!;
            store.ReadRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            store.Snapshot = ChangedSnapshot(store.Snapshot);
            Task reload = model.ReloadAsync();
            Assert.False(reload.IsCompleted);
            Assert.Same(cached, model.SelectedInstance);
            Assert.Contains("pending", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            Assert.Contains("previous cached snapshot", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            Assert.False(model.CanRegister);
            Assert.False(model.CanReload);
            // Cached inspection remains usable while storage is busy.
            Selector(window).SelectedIndex = 1;
            InstanceInspectorEntry otherCached = model.SelectedInstance!;
            Assert.Equal(2, store.Reads);
            Task close = model.DisposeAsync().AsTask();
            Assert.False(close.IsCompleted);
            Assert.Contains("closing", Text(window, "InspectorNotice"), StringComparison.Ordinal);
            store.ReadRelease.SetResult();
            await Task.WhenAll(reload, close).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.Same(otherCached, model.SelectedInstance);
            Assert.Equal("Duplicate", model.VisibleInstances[0].InstanceName);
            Assert.Equal(1, store.Disposals);
            Assert.False(model.CanRegister);
            Assert.False(model.CanReload);
            Assert.False(model.CanOperate);
        }
        finally
        {
            store.ReadRelease?.TrySetResult();
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task InspectorWrapsLongMetadataAtMinimumWindowWidthAndHasAccessibleNotice()
    {
        InspectorInventory store = new();
        string longName = string.Join(' ', Enumerable.Repeat("Long registered metadata", 12));
        store.Snapshot = store.Snapshot with
        {
            Instances = [store.Snapshot.Instances[0] with
            {
                Name = longName,
                ServiceName = new string('s', 200) + ".service"
            }]
        };
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            Selector(window).SelectedIndex = 0;
            Selector(window).BringIntoView();
            window.UpdateLayout();
            Assert.Equal(720, window.Width);
            TextBlock name = window.FindControl<TextBlock>("InspectedInstanceName")!;
            Assert.Equal(longName, name.Text);
            Assert.Equal(TextWrapping.Wrap, name.TextWrapping);
            Assert.True(name.Bounds.Height > name.FontSize * 2);
            Assert.True(name.Bounds.Width <= window.Width - 48);
            Assert.Equal(TextWrapping.Wrap, window.FindControl<TextBlock>("InspectedServiceName")!.TextWrapping);
            Assert.Equal(TextWrapping.Wrap, window.FindControl<TextBlock>("InspectedSnapshotTime")!.TextWrapping);
            TextBlock option = Selector(window).GetVisualDescendants().OfType<TextBlock>()
                .Single(text => text.Classes.Contains("rowName"));
            Assert.Equal(longName, option.Text);
            Assert.Equal(TextWrapping.Wrap, option.TextWrapping);
            Assert.True(option.Bounds.Width <= window.Width - 48);
            ListBoxItem row = Selector(window).GetVisualDescendants().OfType<ListBoxItem>().Single();
            Assert.Equal(model.SelectedInstance!.DisplayName, ControlAutomationPeer.CreatePeerForElement(row)!.GetName());
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(window.FindControl<TextBlock>("InspectorNotice")!));
        }
        finally
        {
            window.Close();
        }
    }

    private static readonly DateTimeOffset RegisteredAt = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ReadAt = RegisteredAt.AddDays(2);

    private static FleetViewModel Create(InspectorInventory store) => new(_ => Task.FromResult<IFleetInventory>(store))
    {
        LocalStorageConfirmed = true
    };

    private static MainWindow Show(FleetViewModel model)
    {
        MainWindow window = new()
        {
            DataContext = model,
            Width = 720
        };
        window.Show();
        // The instance table is the inspector's dense view; "All items" is covered by the shell tests.
        ShellDriver.UseInstanceView(window);
        return window;
    }

    private static ListBox Selector(MainWindow window) => window.FindControl<ListBox>("InstanceInspectorSelector")!;
    private static string Text(MainWindow window, string name) => window.FindControl<TextBlock>(name)!.Text!;

    private static void Press(MainWindow window, Key key)
    {
        PhysicalKey physical = key switch
        {
            Key.Tab => PhysicalKey.Tab,
            Key.Space => PhysicalKey.Space,
            _ => PhysicalKey.ArrowDown
        };
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        window.KeyRelease(key, RawInputModifiers.None, physical, null);
    }

    private static FleetInventory CreateSnapshot()
    {
        Fleet home = new(new FleetId(Guid.NewGuid()), "Home");
        Fleet remote = new(new FleetId(Guid.NewGuid()), "Remote");
        Host alpha = new(new HostId(Guid.NewGuid()), home.Id, "Node", "alpha.invalid", RegisteredAt, Observation.Unknown);
        Host beta = new(new HostId(Guid.NewGuid()), remote.Id, "Node", "beta.invalid", RegisteredAt, Observation.Unknown);
        Instance first = new(new InstanceId(Guid.NewGuid()), alpha.Id, "Duplicate", "first.service", RegisteredAt, Observation.Unknown,
            [new Endpoint(EndpointEdition.Java, "java.alpha.invalid", 25565), new Endpoint(EndpointEdition.Bedrock, "bedrock.alpha.invalid", 19132)]);
        Instance second = new(new InstanceId(Guid.NewGuid()), beta.Id, "Duplicate", "second.service", RegisteredAt, Observation.Unknown,
            [new Endpoint(EndpointEdition.Java, beta.Address, 25566)]);
        // Deliberately unordered parents: joins must use IDs, not list positions or duplicate names.
        return new FleetInventory([home, remote], [beta, alpha], [second, first], ReadAt);
    }

    private static FleetInventory ChangedSnapshot(FleetInventory snapshot)
    {
        Instance first = snapshot.Instances.Single(instance => instance.ServiceName == "first.service");
        Host host = snapshot.Hosts.Single(item => item.Id == first.HostId);
        Fleet fleet = snapshot.Fleets.Single(item => item.Id == host.FleetId);
        return new FleetInventory([fleet with
        {
            Name = "Fresh fleet"
        }], [host with
        {
            Name = "Fresh host",
            Address = "fresh.invalid"
        }], [first with
        {
            Name = "Duplicate fresh",
            ServiceName = "fresh.service",
            RegisteredAt = RegisteredAt.AddDays(1),
            Endpoints = [new Endpoint(EndpointEdition.Java, "fresh.invalid", 25570)]
        }], ReadAt.AddDays(1));
    }

    /// <summary>Deterministic local-service fault fixture; does not contact hosts or user storage.</summary>
    private sealed class InspectorInventory : IFleetInventory, IAsyncDisposable
    {
        public FleetInventory Snapshot = CreateSnapshot();
        public int Reads;
        public int Writes;
        public int Disposals;
        public bool FailRead;
        public bool FailWrite;
        public TaskCompletionSource? ReadRelease;

        public async Task<FleetInventory> ReadAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            if (ReadRelease is not null)
            {
                await ReadRelease.Task;
            }
            if (FailRead)
            {
                throw new IOException("private SQL diagnostic");
            }
            return Snapshot;
        }

        public Task RegisterFleetAsync(FleetId id, string name, CancellationToken cancellationToken = default)
        {
            Writes++;
            if (FailWrite)
            {
                throw new IOException("private SQL diagnostic");
            }
            return Task.CompletedTask;
        }

        public Task RegisterHostAsync(HostId id, FleetId fleetId, string name, string address, CancellationToken cancellationToken = default)
        {
            Writes++;
            throw new InvalidOperationException("Unexpected host registration");
        }

        public Task RegisterInstanceAsync(InstanceId id, HostId hostId, string name, string serviceName,
            IReadOnlyList<Endpoint> endpoints, CancellationToken cancellationToken = default)
        {
            Writes++;
            throw new InvalidOperationException("Unexpected instance registration");
        }

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return ValueTask.CompletedTask;
        }
    }
}
