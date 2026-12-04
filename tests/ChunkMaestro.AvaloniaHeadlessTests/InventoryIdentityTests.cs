using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;
using ChunkMaestro.Application;
using ChunkMaestro.Desktop;
using ChunkMaestro.Domain;
using ChunkMaestro.Presentation;
using Xunit;

namespace ChunkMaestro.AvaloniaHeadlessTests;

/// <summary>
/// Read-only identity workflow: canonical IDs, duplicate fleet labels and ID search. Fixtures are fabricated
/// in-memory metadata; no storage, credential store or host is opened.
/// </summary>
public sealed class InventoryIdentityTests
{
    private static readonly DateTimeOffset RegisteredAt = new(2026, 12, 1, 8, 30, 0, TimeSpan.Zero);

    [AvaloniaFact]
    public async Task SameNamedEmptyFleetsAreDistinguishableInRowsParentContextsAndInspector()
    {
        IdentityInventory store = IdentityInventory.WithDuplicateFleets();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            Fleet first = store.Memory.Fleets[0];
            Fleet second = store.Memory.Fleets[1];
            Fleet populated = store.Memory.Fleets[2];
            InventoryTreeRow firstRow = FleetRow(model, first.Id);
            InventoryTreeRow secondRow = FleetRow(model, second.Id);
            InventoryTreeRow populatedRow = FleetRow(model, populated.Id);
            InventoryTreeRow soloRow = FleetRow(model, store.Memory.Fleets[3].Id);

            // Raw metadata names are preserved; the visible context and accessible name add the ID.
            Assert.Equal("Ops", firstRow.Title);
            Assert.Equal("Ops", secondRow.Title);
            Assert.Equal("OPS", populatedRow.Title);
            Assert.NotEqual(firstRow.AccessibleText, secondRow.AccessibleText);
            Assert.NotEqual(firstRow.Context, secondRow.Context);
            Assert.Contains($"Fleet ID: {first.Id.Value:D}", firstRow.Context, StringComparison.Ordinal);
            Assert.Contains($"Fleet ID: {second.Id.Value:D}", secondRow.AccessibleText, StringComparison.Ordinal);
            Assert.Contains($"Fleet ID: {populated.Id.Value:D}", populatedRow.Context, StringComparison.Ordinal);
            // Unique names stay uncluttered.
            Assert.DoesNotContain("Fleet ID", soloRow.Context, StringComparison.Ordinal);
            Assert.DoesNotContain("Fleet ID", soloRow.AccessibleText, StringComparison.Ordinal);

            ListBox hierarchy = window.FindControl<ListBox>("InventoryHierarchy")!;
            ListBoxItem firstContainer = Assert.IsType<ListBoxItem>(hierarchy.ContainerFromItem(firstRow));
            ListBoxItem secondContainer = Assert.IsType<ListBoxItem>(hierarchy.ContainerFromItem(secondRow));
            Assert.NotEqual(AutomationProperties.GetName(firstContainer), AutomationProperties.GetName(secondContainer));

            // Host and instance parent contexts carry the same label.
            InventoryTreeRow hostRow = model.VisibleTree.Single(row => row.IsHost);
            InventoryTreeRow instanceRow = model.VisibleTree.Single(row => row.IsInstance);
            string populatedLabel = $"OPS · Fleet ID: {populated.Id.Value:D}";
            Assert.Contains($"Fleet: {populatedLabel}", hostRow.AccessibleText, StringComparison.Ordinal);
            Assert.Contains($"Fleet: {populatedLabel}", instanceRow.AccessibleText, StringComparison.Ordinal);
            Assert.EndsWith(populatedLabel, instanceRow.Instance!.ContextLabel, StringComparison.Ordinal);
            Assert.Contains(populatedLabel, instanceRow.Instance.DisplayName, StringComparison.Ordinal);

            // Both empty parents stay inspectable and show different canonical IDs.
            hierarchy.SelectedItem = firstRow;
            ShellDriver.Drain();
            Assert.True(window.FindControl<StackPanel>("ParentInspectorDetails")!.IsVisible);
            Assert.Equal("Ops", Text(window, "InspectedParentName"));
            Assert.Equal(first.Id.Value.ToString("D"), Field(window, "InspectedParentFleetId").Text);
            Assert.True(window.FindControl<TextBlock>("InspectedParentSharedFleetName")!.IsVisible);
            string firstContext = Text(window, "InspectedParentContext");
            hierarchy.SelectedItem = secondRow;
            ShellDriver.Drain();
            Assert.Equal(second.Id.Value.ToString("D"), Field(window, "InspectedParentFleetId").Text);
            Assert.NotEqual(firstContext, Text(window, "InspectedParentContext"));
            hierarchy.SelectedItem = soloRow;
            ShellDriver.Drain();
            Assert.False(window.FindControl<TextBlock>("InspectedParentSharedFleetName")!.IsVisible);

            // The registration selector uses the same case-insensitive rule and label text.
            ShellDriver.OpenRegistration(window, RegistrationKind.Host);
            MetadataSelector fleets = window.FindControl<MetadataSelector>("FleetSelector")!;
            Assert.Equal(firstRow.Parent!.FleetLabel, fleets.Describe(first));
            Assert.Equal(populatedRow.Parent!.FleetLabel, fleets.Describe(populated));
            Assert.Equal("Solo", fleets.Describe(store.Memory.Fleets[3]));
            ShellDriver.CloseRegistration(window);

            Assert.Null(model.SelectedFleet);
            Assert.Null(model.SelectedHost);
            Assert.Equal(1, store.Reads);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task CanonicalIdSearchFindsOneTypedPathWithoutCrossingSiblingsOrChangingDrafts()
    {
        IdentityInventory store = IdentityInventory.WithSiblings();
        store.Memory.Fleets.Add(new Fleet(new FleetId(Guid.NewGuid()), "Away"));
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        Fleet home = store.Memory.Fleets[0];
        Host alpha = store.Memory.Hosts[0];
        Host beta = store.Memory.Hosts[1];
        Instance survival = store.Memory.Instances[0];
        Instance creative = store.Memory.Instances[1];
        model.SelectedFleet = model.Fleets[0];
        model.SelectedHost = model.Hosts[1];
        model.InstanceName = "Draft";
        model.JavaPort = "25570";
        Assert.Equal("Showing 6 of 6 registered items.", model.SearchSummary);

        // A fleet ID (any case) shows its subtree.
        model.SearchQuery = home.Id.Value.ToString("D").ToUpperInvariant();
        Assert.Equal(["Home", "Alpha", "Survival", "Beta", "Creative"], model.VisibleTree.Select(row => row.Title));
        Assert.Equal("Showing 5 of 6 registered items.", model.SearchSummary);
        Assert.Equal(2, model.VisibleInstances.Count);

        // A host ID shows that host's subtree and retains its fleet.
        model.SearchQuery = beta.Id.Value.ToString("D");
        Assert.Equal(["Home", "Beta", "Creative"], model.VisibleTree.Select(row => row.Title));
        Assert.Equal("Showing 3 of 6 registered items.", model.SearchSummary);

        // An instance ID shows only that instance and its ancestors; a leading group is enough.
        model.SearchQuery = survival.Id.Value.ToString("D")[..8];
        Assert.Equal(["Home", "Alpha", "Survival"], model.VisibleTree.Select(row => row.Title));
        Assert.Same(model.VisibleInstances.Single(), model.VisibleTree[2].Instance);
        Assert.Equal(survival.Id, model.VisibleInstances.Single().Id);

        // All terms must match one target path; sibling IDs, names and services never combine.
        model.SearchQuery = $"{alpha.Id.Value:D} Beta";
        Assert.Empty(model.VisibleTree);
        Assert.True(model.HasNoSearchResults);
        Assert.Equal("Showing 0 of 6 registered items.", model.SearchSummary);
        model.SearchQuery = $"{survival.Id.Value:D} creative.service";
        Assert.Empty(model.VisibleTree);
        model.SearchQuery = $"{alpha.Id.Value:D} {beta.Id.Value:D}";
        Assert.Empty(model.VisibleTree);
        model.SearchQuery = $"{creative.Id.Value:D} Beta Home";
        Assert.Equal(["Home", "Beta", "Creative"], model.VisibleTree.Select(row => row.Title));

        // Short fragments do not match through random hexadecimal IDs; names and ports still match.
        model.SearchQuery = survival.Id.Value.ToString("N")[..7];
        Assert.Empty(model.VisibleTree);
        model.SearchQuery = "2556";
        Assert.Equal(["Home", "Alpha", "Survival", "Beta", "Creative"], model.VisibleTree.Select(row => row.Title));
        // Search has no query syntax: the undashed form is not a canonical ID.
        model.SearchQuery = alpha.Id.Value.ToString("N");
        Assert.Empty(model.VisibleTree);

        Assert.Equal(1, store.Reads);
        Assert.Equal(0, store.Writes);
        Assert.Same(model.Fleets[0], model.SelectedFleet);
        Assert.Same(model.Hosts[1], model.SelectedHost);
        Assert.Equal("Draft", model.InstanceName);
        Assert.Equal("25570", model.JavaPort);
        Assert.False(model.CanOperate);
    }

    [AvaloniaFact]
    public async Task SameGuidAcrossEntityKindsRemainsDistinctForSelectionWhileTextSearchMatchesEach()
    {
        Guid shared = Guid.NewGuid();
        IdentityInventory store = new();
        Fleet sameAsHost = new(new FleetId(shared), "Collision");
        Fleet other = new(new FleetId(Guid.NewGuid()), "Other");
        Host host = new(new HostId(shared), other.Id, "Node", "node.invalid", RegisteredAt, Observation.Unknown);
        Instance instance = new(new InstanceId(shared), host.Id, "Survival", "minecraft.service", RegisteredAt, Observation.Unknown,
            [new Endpoint(EndpointEdition.Java, host.Address, 25565)]);
        store.Memory.Fleets.AddRange([sameAsHost, other]);
        store.Memory.Hosts.Add(host);
        store.Memory.Instances.Add(instance);
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            // Literal text matches every target whose own path contains the text.
            model.SearchQuery = shared.ToString("D");
            Assert.Equal(["Collision", "Other", "Node", "Survival"], model.VisibleTree.Select(row => row.Title));

            InventoryTreeRow hostRow = model.VisibleTree.Single(row => row.IsHost);
            model.SelectedHierarchyRow = hostRow;
            Assert.Equal(InventoryTargetKind.Host, model.SelectedParent!.Kind);
            Assert.Same(hostRow, model.SelectedHierarchyRow);
            Assert.Equal(shared.ToString("D"), Field(window, "InspectedParentHostId").Text);
            Assert.Equal(other.Id.Value.ToString("D"), Field(window, "InspectedParentFleetId").Text);
            await model.ReloadAsync();
            Assert.Equal(InventoryTargetKind.Host, model.SelectedParent!.Kind);
            Assert.True(model.SelectedHierarchyRow!.IsHost);

            InventoryTreeRow fleetRow = model.VisibleTree.Single(row => row.IsFleet && row.Title == "Collision");
            model.SelectedHierarchyRow = fleetRow;
            Assert.Equal(InventoryTargetKind.Fleet, model.SelectedParent!.Kind);
            Assert.Equal(sameAsHost.Id, model.SelectedParent.FleetId);
            Assert.Null(model.SelectedParent.HostId);
            Assert.False(Field(window, "InspectedParentHostId").IsVisible);
            Assert.False(hostRow.IsSameTarget(fleetRow));
            Assert.False(fleetRow.IsSameTarget(hostRow));

            model.SelectedHierarchyRow = model.VisibleTree.Single(row => row.IsInstance);
            Assert.Null(model.SelectedParent);
            Assert.Equal(instance.Id, model.SelectedInstance!.Id);
            Assert.Equal(shared.ToString("D"), Field(window, "InspectedInstanceId").Text);
            Assert.Equal(shared.ToString("D"), Field(window, "InspectedInstanceHostId").Text);
            Assert.Equal(other.Id.Value.ToString("D"), Field(window, "InspectedInstanceFleetId").Text);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task SelectionAndDuplicateLabelsFollowTheFullSnapshotThroughReloadReparentAndRemoval()
    {
        IdentityInventory store = IdentityInventory.WithSiblings();
        Fleet home = store.Memory.Fleets[0];
        Fleet remote = new(new FleetId(Guid.NewGuid()), "Remote");
        store.Memory.Fleets.Add(remote);
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            Host alpha = store.Memory.Hosts[0];
            Host beta = store.Memory.Hosts[1];
            Instance survival = store.Memory.Instances[0];
            model.SelectedInstance = model.VisibleInstances.Single(entry => entry.Id == survival.Id);

            // Reparent the selected instance to another host: still the same typed target.
            store.Memory.Instances[0] = survival with
            {
                HostId = beta.Id
            };
            await model.ReloadAsync();
            Assert.Equal(survival.Id, model.SelectedInstance!.Id);
            Assert.Equal(beta.Id, model.SelectedInstance.HostId);
            Assert.Equal(beta.Id.Value.ToString("D"), Field(window, "InspectedInstanceHostId").Text);

            // Reparent a selected host to another fleet: still the same host, with fresh ancestry.
            model.SelectedHierarchyRow = model.VisibleTree.Single(row => row.IsHost && row.Title == "Alpha");
            store.Memory.Hosts[0] = alpha with
            {
                FleetId = remote.Id
            };
            await model.ReloadAsync();
            Assert.Equal(alpha.Id, model.SelectedParent!.HostId);
            Assert.Equal(remote.Id, model.SelectedParent.FleetId);
            Assert.Equal(remote.Id.Value.ToString("D"), Field(window, "InspectedParentFleetId").Text);
            Assert.Equal("Remote", Text(window, "InspectedParentFleet"));

            // A rename creates a duplicate. A search showing only one of the pair still labels it from the full snapshot.
            store.Memory.Fleets[1] = remote with
            {
                Name = "home"
            };
            model.SearchQuery = alpha.Id.Value.ToString("D");
            await model.ReloadAsync();
            Assert.Equal(["home", "Alpha"], model.VisibleTree.Select(row => row.Title));
            Assert.Contains($"Fleet ID: {remote.Id.Value:D}", model.VisibleTree[0].Context, StringComparison.Ordinal);
            Assert.True(model.SelectedParent!.HasSharedFleetName);
            Assert.Contains(remote.Id.Value.ToString("D"), Text(window, "InspectedParentContext"), StringComparison.Ordinal);

            // Removing the other fleet removes the disambiguator on the next successful read.
            store.Memory.Hosts.RemoveAll(host => host.FleetId == home.Id);
            store.Memory.Instances.Clear();
            store.Memory.Fleets.RemoveAll(fleet => fleet.Id == home.Id);
            await model.ReloadAsync();
            Assert.Equal("home", model.VisibleTree[0].Title);
            Assert.DoesNotContain("Fleet ID", model.VisibleTree[0].Context, StringComparison.Ordinal);
            Assert.False(model.SelectedParent!.HasSharedFleetName);

            // Removing the selected host clears its inspection.
            store.Memory.Hosts.RemoveAll(host => host.Id == alpha.Id);
            await model.ReloadAsync();
            Assert.Null(model.SelectedParent);
            Assert.False(window.FindControl<StackPanel>("ParentInspectorDetails")!.IsVisible);
            Assert.Equal(6, store.Reads);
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
    public async Task InspectorIdsAreLabeledReadOnlyTextThatKeyboardSelectsAndCopies(bool fleet)
    {
        IdentityInventory store = IdentityInventory.WithSiblings();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            string name;
            string expected;
            if (fleet)
            {
                model.SelectedHierarchyRow = model.VisibleTree.Single(row => row.IsFleet);
                name = "InspectedParentFleetId";
                expected = store.Memory.Fleets[0].Id.Value.ToString("D");
                Assert.False(Field(window, "InspectedParentHostId").IsVisible);
            }
            else
            {
                model.SelectedHierarchyRow = model.VisibleTree.Single(row => row.IsInstance && row.Title == "Survival");
                name = "InspectedInstanceId";
                expected = store.Memory.Instances[0].Id.Value.ToString("D");
                Assert.Equal(store.Memory.Hosts[0].Id.Value.ToString("D"), Field(window, "InspectedInstanceHostId").Text);
                Assert.Equal(store.Memory.Fleets[0].Id.Value.ToString("D"), Field(window, "InspectedInstanceFleetId").Text);
            }

            ShellDriver.Drain();
            TextBox id = Field(window, name);
            Assert.True(id.IsEffectivelyVisible);
            Assert.True(id.IsReadOnly);
            Assert.Equal(expected, id.Text);
            Assert.Matches("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$", id.Text);
            Label label = window.FindControl<Label>($"{name}Label")!;
            Assert.Same(id, label.Target);
            Assert.Equal(fleet ? "Fleet ID" : "Instance ID", label.Content);
            Assert.Equal(label.Content, AutomationProperties.GetName(id));
            Assert.Equal(expected, ControlAutomationPeer.CreatePeerForElement(id)!.GetProvider<Avalonia.Automation.Provider.IValueProvider>()!.Value);

            id.BringIntoView();
            Assert.True(id.Focus(NavigationMethod.Tab));
            ShellDriver.Drain();
            PlatformHotkeyConfiguration hotkeys = Avalonia.Application.Current!.PlatformSettings!.HotkeyConfiguration;
            PressGesture(window, hotkeys.SelectAll[0]);
            Assert.Equal(expected, id.SelectedText);
            PressGesture(window, hotkeys.Copy[0]);
            ShellDriver.Drain();
            IClipboard clipboard = window.Clipboard!;
            Assert.Equal(expected, await clipboard.TryGetTextAsync());

            // Typing, paste and cut cannot change local metadata or the view model.
            window.KeyTextInput("x");
            PressGesture(window, hotkeys.Cut[0]);
            PressGesture(window, hotkeys.Paste[0]);
            ShellDriver.Drain();
            Assert.Equal(expected, id.Text);
            Assert.Equal(expected, fleet ? model.SelectedParent!.FleetIdText : model.SelectedInstance!.InstanceIdText);
            TextBlock note = window.FindControl<TextBlock>(fleet ? "ParentIdentityNote" : "InstanceIdentityNote")!;
            Assert.True(note.IsEffectivelyVisible);
            Assert.Contains("Not proof of agent enrollment or host identity", note.Text, StringComparison.Ordinal);
            Assert.Equal(1, store.Reads);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaTheory]
    [InlineData(720, 520, false)]
    [InlineData(720, 520, true)]
    [InlineData(1024, 768, false)]
    [InlineData(1024, 768, true)]
    [InlineData(1280, 800, false)]
    [InlineData(1280, 800, true)]
    [InlineData(1440, 900, false)]
    [InlineData(1440, 900, true)]
    public async Task IdsDuplicateLabelsAndLongNamesWrapWithoutClippingRecoveryActions(int width, int height, bool dark)
    {
        IdentityInventory store = IdentityInventory.WithDuplicateFleets();
        string longName = new('W', 160);
        Host node = store.Memory.Hosts[0];
        store.Memory.Hosts[0] = node with
        {
            Name = longName
        };
        store.Memory.Instances[0] = store.Memory.Instances[0] with
        {
            Name = longName
        };
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = new()
        {
            DataContext = model,
            Width = width,
            Height = height,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        window.Show();
        try
        {
            ListBox hierarchy = window.FindControl<ListBox>("InventoryHierarchy")!;
            foreach (InventoryTreeRow row in model.VisibleTree)
            {
                hierarchy.ScrollIntoView(row);
                window.UpdateLayout();
                ListBoxItem container = Assert.IsType<ListBoxItem>(hierarchy.ContainerFromItem(row));
                AssertWithin(container, hierarchy);
                foreach (TextBlock text in container.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible))
                {
                    AssertWithin(text, container);
                }
            }

            model.SelectedHierarchyRow = model.VisibleTree.Single(row => row.IsInstance);
            window.UpdateLayout();
            Border inspector = window.FindControl<Border>("InspectorCard")!;
            foreach (string name in new string[]
            {
                "InspectedInstanceName", "InspectedContext", "InspectedInstanceId", "InspectedInstanceHostId", "InspectedInstanceFleetId"
            })
            {
                Control control = window.FindControl<Control>(name)!;
                Assert.True(control.IsEffectivelyVisible, name);
                AssertWithin(control, inspector);
            }

            Assert.True(window.FindControl<TextBlock>("InspectedInstanceName")!.Bounds.Height > 40);

            model.SelectedHierarchyRow = model.VisibleTree.First(row => row.IsFleet);
            window.UpdateLayout();
            foreach (string name in new string[]
            {
                "InspectedParentName", "InspectedParentContext", "InspectedParentFleetId", "InspectedParentSharedFleetName"
            })
            {
                Control control = window.FindControl<Control>(name)!;
                Assert.True(control.IsEffectivelyVisible, name);
                AssertWithin(control, inspector);
            }

            AssertWithin(inspector, window);
            foreach (string name in new string[]
            {
                "Reload", "InventorySearchInput", "ClearInventorySearch", "OpenInstanceRegistrationPrimary"
            })
            {
                Control control = window.FindControl<Control>(name)!;
                Assert.True(control.IsEffectivelyVisible, name);
                AssertWithin(control, window);
            }
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task PortPlaceholdersAreCompactExamplesWhilePersistentLabelsKeepOptionalityAndValidation()
    {
        IdentityInventory store = IdentityInventory.WithSiblings();
        await using FleetViewModel model = Create(store);
        await model.OpenAsync();
        MainWindow window = Show(model);
        try
        {
            ShellDriver.OpenRegistration(window, RegistrationKind.Instance);
            TextBox java = window.FindControl<TextBox>("JavaPortInput")!;
            TextBox bedrock = window.FindControl<TextBox>("BedrockPortInput")!;
            Assert.Equal("e.g. 25565", java.PlaceholderText);
            Assert.Equal("e.g. 19132", bedrock.PlaceholderText);
            Label javaLabel = window.FindControl<Label>("JavaPortLabel")!;
            Label bedrockLabel = window.FindControl<Label>("BedrockPortLabel")!;
            Assert.Equal("_Java TCP port (blank to omit)", javaLabel.Content);
            Assert.Equal("_Bedrock UDP port (blank to omit)", bedrockLabel.Content);
            Assert.Same(java, javaLabel.Target);
            Assert.Same(bedrock, bedrockLabel.Target);
            Assert.Equal("Java TCP port", AutomationProperties.GetName(java));
            Assert.Equal("Bedrock UDP port", AutomationProperties.GetName(bedrock));
            Assert.Equal(model.InstanceRegistrationHint, AutomationProperties.GetHelpText(java));

            model.SelectedHost = model.Hosts[0];
            model.InstanceName = "Lobby";
            model.ServiceName = "lobby.service";
            java.Text = "25565";
            Assert.True(model.CanSubmitInstanceRegistration);
            java.Text = "+25565";
            Assert.False(model.CanSubmitInstanceRegistration);
            java.Text = "";
            bedrock.Text = "65536";
            Assert.False(model.CanSubmitInstanceRegistration);
            bedrock.Text = "19132";
            Assert.True(model.CanSubmitInstanceRegistration);
            Assert.Equal(0, store.Writes);
        }
        finally
        {
            window.Close();
        }
    }

    private static InventoryTreeRow FleetRow(FleetViewModel model, FleetId id)
    {
        return model.VisibleTree.Single(row => row.IsFleet && row.Parent!.FleetId == id);
    }

    private static void PressGesture(Window window, KeyGesture gesture)
    {
        RawInputModifiers modifiers = (RawInputModifiers) gesture.KeyModifiers;
        window.KeyPress(gesture.Key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(gesture.Key, modifiers, PhysicalKey.None, null);
    }

    private static void AssertWithin(Control control, Visual container)
    {
        Point origin = control.TranslatePoint(new Point(0, 0), container) ?? throw new InvalidOperationException(control.Name);
        Assert.True(origin.X >= -0.5, $"{control.Name} starts at {origin.X}");
        Assert.True(origin.X + control.Bounds.Width <= container.Bounds.Width + 0.5,
            $"{control.Name ?? control.GetType().Name} ends at {origin.X + control.Bounds.Width} of {container.Bounds.Width}");
    }

    private static FleetViewModel Create(IdentityInventory store)
    {
        return new FleetViewModel(_ => Task.FromResult<IFleetInventory>(store))
        {
            LocalStorageConfirmed = true
        };
    }

    private static MainWindow Show(FleetViewModel model)
    {
        MainWindow window = new()
        {
            DataContext = model
        };
        window.Show();
        return window;
    }

    private static string Text(MainWindow window, string name)
    {
        return window.FindControl<TextBlock>(name)!.Text!;
    }

    private static TextBox Field(MainWindow window, string name)
    {
        return window.FindControl<TextBox>(name)!;
    }

    /// <summary>In-memory local service that counts reads and writes; it never opens storage or contacts hosts.</summary>
    private sealed class IdentityInventory : IFleetInventory, IAsyncDisposable
    {
        public MemoryInventory Memory
        {
            get;
        } = new();

        public int Reads
        {
            get; private set;
        }

        public int Writes
        {
            get; private set;
        }

        /// <summary>Two empty "Ops" fleets, a populated "OPS" fleet (same name ignoring case) and a unique fleet.</summary>
        public static IdentityInventory WithDuplicateFleets()
        {
            IdentityInventory store = new();
            Fleet populated = new(new FleetId(Guid.NewGuid()), "OPS");
            store.Memory.Fleets.AddRange([new Fleet(new FleetId(Guid.NewGuid()), "Ops"), new Fleet(new FleetId(Guid.NewGuid()), "Ops"),
                populated, new Fleet(new FleetId(Guid.NewGuid()), "Solo")]);
            Host node = new(new HostId(Guid.NewGuid()), populated.Id, "Node", "node.invalid", RegisteredAt, Observation.Unknown);
            store.Memory.Hosts.Add(node);
            store.Memory.Instances.Add(new Instance(new InstanceId(Guid.NewGuid()), node.Id, "Survival", "minecraft.service", RegisteredAt,
                Observation.Unknown, [new Endpoint(EndpointEdition.Java, node.Address, 25565)]));
            return store;
        }

        /// <summary>One fleet with two sibling hosts, each with one instance.</summary>
        public static IdentityInventory WithSiblings()
        {
            IdentityInventory store = new();
            Fleet home = new(new FleetId(Guid.NewGuid()), "Home");
            Host alpha = new(new HostId(Guid.NewGuid()), home.Id, "Alpha", "alpha.invalid", RegisteredAt, Observation.Unknown);
            Host beta = new(new HostId(Guid.NewGuid()), home.Id, "Beta", "beta.invalid", RegisteredAt, Observation.Unknown);
            store.Memory.Fleets.Add(home);
            store.Memory.Hosts.AddRange([alpha, beta]);
            store.Memory.Instances.Add(new Instance(new InstanceId(Guid.NewGuid()), alpha.Id, "Survival", "survival.service", RegisteredAt,
                Observation.Unknown, [new Endpoint(EndpointEdition.Java, alpha.Address, 25565)]));
            store.Memory.Instances.Add(new Instance(new InstanceId(Guid.NewGuid()), beta.Id, "Creative", "creative.service", RegisteredAt,
                Observation.Unknown, [new Endpoint(EndpointEdition.Java, beta.Address, 25566)]));
            return store;
        }

        public Task<FleetInventory> ReadAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return Memory.ReadAsync(cancellationToken);
        }

        public Task RegisterFleetAsync(FleetId id, string name, CancellationToken cancellationToken = default)
        {
            Writes++;
            return Memory.RegisterFleetAsync(id, name, cancellationToken);
        }

        public Task RegisterHostAsync(HostId id, FleetId fleetId, string name, string address, CancellationToken cancellationToken = default)
        {
            Writes++;
            return Memory.RegisterHostAsync(id, fleetId, name, address, cancellationToken);
        }

        public Task RegisterInstanceAsync(InstanceId id, HostId hostId, string name, string serviceName,
            IReadOnlyList<Endpoint> endpoints, CancellationToken cancellationToken = default)
        {
            Writes++;
            return Memory.RegisterInstanceAsync(id, hostId, name, serviceName, endpoints, cancellationToken);
        }

        public ValueTask DisposeAsync()
        {
            return ValueTask.CompletedTask;
        }
    }
}
