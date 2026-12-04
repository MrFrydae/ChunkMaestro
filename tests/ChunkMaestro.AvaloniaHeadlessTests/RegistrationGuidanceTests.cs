using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using ChunkMaestro.Application;
using ChunkMaestro.Desktop;
using ChunkMaestro.Domain;
using ChunkMaestro.Presentation;
using System.ComponentModel;
using Xunit;

namespace ChunkMaestro.AvaloniaHeadlessTests;

public sealed class RegistrationGuidanceTests
{
    [AvaloniaFact]
    public async Task ClosedAndEmptyFormsExplainPrerequisitesAndFleetInputReactsWithoutSubmitting()
    {
        await using RegistrationFixture fixture = new(new MemoryInventory());
        fixture.AssertAllDisabled("Open local storage");
        await fixture.Model.OpenAsync();
        fixture.AssertDisabled("Fleet", "fleet name");
        fixture.AssertDisabled("Host", "parent fleet");
        fixture.AssertDisabled("Instance", "parent host");
        TextBox name = fixture.Input("FleetName");
        name.Text = " \t";
        fixture.AssertDisabled("Fleet", "fleet name");
        name.Text = "";
        Assert.True(name.Focus());
        fixture.Window.KeyTextInput("New fleet");
        Assert.Equal("New fleet", fixture.Model.FleetName);
        fixture.AssertReady("Fleet");
        Assert.Empty(fixture.Store.Memory.Fleets);
        ShellDriver.Press(fixture.Window, Key.Tab);
        Assert.True(fixture.Window.FindControl<Button>("CloseFleetRegistration")!.IsFocused);
        ShellDriver.Press(fixture.Window, Key.Tab);
        Assert.True(fixture.Button("Fleet").IsFocused);
        await ClickAsync(fixture.Model, fixture.Button("Fleet"));
        Assert.Equal("New fleet", Assert.Single(fixture.Store.Memory.Fleets).Name);
        // Success closes the dialog and returns focus to the sidebar entry that opened it.
        Assert.False(fixture.Model.IsRegistrationOpen);
        ShellDriver.Drain();
        Assert.True(fixture.Window.FindControl<Button>("OpenFleetRegistration")!.IsFocused);
        // Registering a fleet does not select it or invent a host/enrollment.
        fixture.AssertDisabled("Host", "parent fleet");
        Assert.Empty(fixture.Store.Memory.Hosts);
        Assert.False(fixture.Model.CanOperate);
    }

    [AvaloniaFact]
    public async Task TextAndParentBindingsReactInBothDirectionsAndSearchKeepsRegistrationParents()
    {
        await using RegistrationFixture fixture = new();
        await fixture.Model.OpenAsync();
        FleetViewModel model = fixture.Model;
        model.FleetName = "Draft fleet";
        Assert.Equal("Draft fleet", fixture.Input("FleetName").Text);
        fixture.AssertReady("Fleet");
        model.FleetName = "\n";
        fixture.AssertDisabled("Fleet", "fleet name");

        model.SelectedFleet = model.Fleets.Single();
        Assert.Same(model.SelectedFleet, fixture.Selector("Fleet").SelectedItem);
        fixture.AssertDisabled("Host", "host name");
        fixture.Input("HostName").Text = "Draft host";
        Assert.Equal("Draft host", model.HostName);
        fixture.AssertDisabled("Host", "IP address or DNS name");
        model.HostAddress = "storage must check this address";
        Assert.Equal(model.HostAddress, fixture.Input("HostAddress").Text);
        fixture.AssertReady("Host");
        fixture.Selector("Fleet").SelectedItem = null;
        Assert.Null(model.SelectedFleet);
        fixture.AssertDisabled("Host", "parent fleet");
        fixture.Selector("Fleet").SelectedItem = model.Fleets.Single();
        fixture.AssertReady("Host");
        model.HostName = " ";
        fixture.AssertDisabled("Host", "host name");
        model.HostName = "Corrected host";
        model.HostAddress = " ";
        fixture.AssertDisabled("Host", "IP address or DNS name");
        fixture.Input("HostAddress").Text = "example.invalid";
        fixture.AssertReady("Host");

        fixture.Selector("Host").SelectedItem = model.Hosts.Single();
        Assert.Same(model.Hosts.Single(), model.SelectedHost);
        fixture.AssertDisabled("Instance", "instance name");
        model.InstanceName = "Draft instance";
        Assert.Equal(model.InstanceName, fixture.Input("InstanceName").Text);
        fixture.AssertReady("Instance");
        fixture.Input("ServiceName").Text = " \t";
        fixture.AssertDisabled("Instance", "service metadata name");
        model.ServiceName = "storage/checks/format";
        Assert.Equal(model.ServiceName, fixture.Input("ServiceName").Text);
        fixture.AssertReady("Instance");
        model.InstanceName = " ";
        fixture.AssertDisabled("Instance", "instance name");
        fixture.Input("InstanceName").Text = "Corrected instance";
        fixture.AssertReady("Instance");
        model.SelectedHost = null;
        Assert.Null(fixture.Selector("Host").SelectedItem);
        fixture.AssertDisabled("Instance", "parent host");
        model.SelectedHost = model.Hosts.Single();
        fixture.AssertReady("Instance");

        Fleet? selectedFleet = model.SelectedFleet;
        Host? selectedHost = model.SelectedHost;
        int reads = fixture.Store.Reads;
        model.SearchQuery = "no matching inventory";
        Assert.True(model.HasNoSearchResults);
        Assert.Same(selectedFleet, fixture.Selector("Fleet").SelectedItem);
        Assert.Same(selectedHost, fixture.Selector("Host").SelectedItem);
        Assert.Single(fixture.Selector("Fleet").Items);
        Assert.Single(fixture.Selector("Host").Items);
        fixture.AssertReady("Host");
        fixture.AssertReady("Instance");
        model.SearchQuery = "";
        Assert.Same(selectedFleet, model.SelectedFleet);
        Assert.Same(selectedHost, model.SelectedHost);
        Assert.Equal(reads, fixture.Store.Reads);
        Assert.Equal(0, fixture.Store.Writes);
    }

    [AvaloniaTheory]
    [InlineData("1", "65535", "")]
    [InlineData("65535", "1", "")]
    [InlineData("00001", "0019132", "")]
    [InlineData("25565", "", "")]
    [InlineData("", "19132", "")]
    [InlineData(" \t", "65535", "")]
    [InlineData("1", "\r\n ", "")]
    [InlineData("", "", "at least one endpoint")]
    [InlineData(" \t", "\r\n", "at least one endpoint")]
    [InlineData("0", "19132", "Java TCP")]
    [InlineData("65536", "19132", "Java TCP")]
    [InlineData("2147483648", "19132", "Java TCP")]
    [InlineData("+1", "19132", "Java TCP")]
    [InlineData("-1", "19132", "Java TCP")]
    [InlineData(" 1", "19132", "Java TCP")]
    [InlineData("1 ", "19132", "Java TCP")]
    [InlineData("1.0", "19132", "Java TCP")]
    [InlineData("1e2", "19132", "Java TCP")]
    [InlineData("abc", "19132", "Java TCP")]
    [InlineData("１", "19132", "Java TCP")]
    [InlineData("25565", "0", "Bedrock UDP")]
    [InlineData("25565", "65536", "Bedrock UDP")]
    [InlineData("25565", "2147483648", "Bedrock UDP")]
    [InlineData("25565", "+1", "Bedrock UDP")]
    [InlineData("25565", "-1", "Bedrock UDP")]
    [InlineData("25565", " 1", "Bedrock UDP")]
    [InlineData("25565", "1\t", "Bedrock UDP")]
    [InlineData("25565", "1.0", "Bedrock UDP")]
    [InlineData("25565", "1e2", "Bedrock UDP")]
    [InlineData("25565", "abc", "Bedrock UDP")]
    [InlineData("25565", "١", "Bedrock UDP")]
    public async Task PortGuidanceMatchesExecutionForBothEditions(string java, string bedrock, string missing)
    {
        await using RegistrationFixture fixture = new();
        await fixture.Model.OpenAsync();
        fixture.FillReadyFields();
        fixture.Input("JavaPort").Text = java;
        fixture.Input("BedrockPort").Text = bedrock;
        Assert.Equal(java, fixture.Model.JavaPort);
        Assert.Equal(bedrock, fixture.Model.BedrockPort);
        if (missing.Length == 0)
        {
            fixture.AssertReady("Instance");
            await ClickAsync(fixture.Model, fixture.Button("Instance"));
            Instance instance = Assert.Single(fixture.Store.Memory.Instances);
            int expectedEndpoints = (string.IsNullOrWhiteSpace(java) ? 0 : 1) + (string.IsNullOrWhiteSpace(bedrock) ? 0 : 1);
            Assert.Equal(expectedEndpoints, instance.Endpoints.Count);
            Assert.Equal(!string.IsNullOrWhiteSpace(java), instance.Endpoints.Any(endpoint => endpoint.Edition == EndpointEdition.Java));
            Assert.Equal(!string.IsNullOrWhiteSpace(bedrock), instance.Endpoints.Any(endpoint => endpoint.Edition == EndpointEdition.Bedrock));
            foreach (Endpoint endpoint in instance.Endpoints)
            {
                Assert.Equal(endpoint.Edition == EndpointEdition.Java ? EndpointTransport.Tcp : EndpointTransport.Udp, endpoint.Transport);
                Assert.Equal(int.Parse(endpoint.Edition == EndpointEdition.Java ? java : bedrock, System.Globalization.CultureInfo.InvariantCulture), endpoint.Port);
            }
            Assert.Equal("", fixture.Model.Error);
        }
        else
        {
            fixture.AssertDisabled("Instance", missing);
            // The public entry point retains its existing validation behavior for direct callers.
            await fixture.Model.RegisterInstanceAsync();
            Assert.Equal(0, fixture.Store.Writes);
            Assert.Empty(fixture.Store.Memory.Instances);
            Assert.Contains("Check names", fixture.Model.Error, StringComparison.Ordinal);
            Assert.True(fixture.Model.CanRegister);
            fixture.Input("JavaPort").Text = "25565";
            fixture.Input("BedrockPort").Text = "19132";
            fixture.AssertReady("Instance");
            Assert.Equal(1, fixture.Store.Reads);
        }
    }

    [AvaloniaFact]
    public async Task BusyAndClosingOverrideReadyFormsAndClosingDoesNotReplayOrReload()
    {
        await using RegistrationFixture fixture = new();
        await fixture.Model.OpenAsync();
        fixture.FillReadyFields();
        fixture.Open("Fleet");
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Store.WriteRelease = release;
        Task writing = fixture.Model.RegisterFleetAsync();
        await fixture.Store.WriteEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Task closing;
        try
        {
            fixture.AssertAllDisabled("Wait for the current local storage action");
            // A write in flight cannot be dismissed, re-submitted or escaped from.
            Assert.False(fixture.Window.FindControl<Button>("CloseFleetRegistration")!.IsEffectivelyEnabled);
            ShellDriver.Press(fixture.Window, Key.Escape);
            Assert.Equal(RegistrationKind.Fleet, fixture.Model.ActiveRegistration);
            Assert.False(fixture.Model.CloseRegistration());
            fixture.Model.FleetName = "Changed while busy";
            fixture.Model.HostAddress = "changed.invalid";
            fixture.Model.JavaPort = "1";
            fixture.AssertAllDisabled("Wait for the current local storage action");
            closing = fixture.Model.DisposeAsync().AsTask();
            Assert.False(closing.IsCompleted);
            fixture.AssertAllDisabled("closing");
        }
        finally
        {
            release.TrySetResult();
        }
        await Task.WhenAll(writing, closing).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        fixture.AssertAllDisabled("closing");
        Assert.True(fixture.Store.Memory.Disposed);
        Assert.Equal(1, fixture.Store.Writes);
        Assert.Equal(1, fixture.Store.Reads);
        await fixture.Model.RegisterFleetAsync();
        Assert.Equal(1, fixture.Store.Writes);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReadFailureAndUnknownWriteRequireSuccessfulManualReloadWithoutReplay(bool unknownWrite)
    {
        await using RegistrationFixture fixture = new();
        await fixture.Model.OpenAsync();
        fixture.FillReadyFields();
        string[] cached = fixture.Model.Rows.ToArray();
        if (unknownWrite)
        {
            fixture.Store.WriteFailure = new IOException("RAW registration input SQL private-path");
            await ClickAsync(fixture.Model, fixture.Button("Fleet"));
            fixture.AssertAllDisabled("outcome is unknown");
        }
        else
        {
            // Reload is reached from the inventory page, so the draft dialog is dismissed first.
            fixture.CloseRegistration();
            fixture.Store.Memory.FailRead = true;
            await fixture.Model.ReloadAsync();
            fixture.AssertAllDisabled("stale");
        }
        Assert.False(fixture.Model.IsRegistrationOpen);
        ShellDriver.Drain();
        if (unknownWrite)
        {
            // The disabled opener cannot take focus back; the actionable recovery is a manual reload.
            Assert.True(fixture.Window.FindControl<Button>("Reload")!.IsFocused);
            Assert.Equal("Draft fleet", fixture.Model.FleetName);
        }
        Assert.Equal(cached, fixture.Model.Rows);
        Assert.Equal(unknownWrite ? 1 : 0, fixture.Store.Writes);
        Assert.NotEmpty(fixture.Window.FindControl<TextBlock>("Error")!.Text!);
        fixture.Model.FleetName = "Corrected fields cannot clear a recovery gate";
        fixture.Model.InstanceName = "Corrected instance";
        fixture.AssertAllDisabled(unknownWrite ? "outcome is unknown" : "stale");
        await fixture.Model.RegisterFleetAsync();
        await fixture.Model.RegisterHostAsync();
        await fixture.Model.RegisterInstanceAsync();
        Assert.Equal(unknownWrite ? 1 : 0, fixture.Store.Writes);
        fixture.Store.Memory.FailRead = true;
        await fixture.Model.ReloadAsync();
        fixture.AssertAllDisabled(unknownWrite ? "outcome is unknown" : "stale");
        Assert.True(fixture.Model.HasReadFailure);
        fixture.Store.Memory.FailRead = false;
        fixture.Store.WriteFailure = null;
        await ClickAsync(fixture.Model, fixture.Window.FindControl<Button>("Reload")!);
        Assert.False(fixture.Model.HasReadFailure);
        Assert.Equal("", fixture.Model.Error);
        fixture.FillReadyFields();
        fixture.AssertReady("Fleet");
        fixture.AssertReady("Host");
        fixture.AssertReady("Instance");
        Assert.Equal(unknownWrite ? 1 : 0, fixture.Store.Writes);
        Assert.Equal(unknownWrite ? 2 : 1, fixture.Store.Memory.Fleets.Count);
        await ClickAsync(fixture.Model, fixture.Button("Fleet"));
        fixture.AssertReady("Fleet");
        Assert.Equal(unknownWrite ? 2 : 1, fixture.Store.Writes);
    }

    [AvaloniaFact]
    public async Task StorageValidationRemainsAuthoritativeAndItsErrorPersistsWhileFieldsAreCorrected()
    {
        await using RegistrationFixture fixture = new();
        await fixture.Model.OpenAsync();
        fixture.FillReadyFields();
        fixture.Store.WriteFailure = new FleetStorageException(StorageFailure.InvalidRegistration, "RAW registration input SQL private-path");
        string[] cached = fixture.Model.Rows.ToArray();
        fixture.Input("HostAddress").Text = "RAW registration input";
        fixture.AssertReady("Host");
        await ClickAsync(fixture.Model, fixture.Button("Host"));
        Assert.Equal(1, fixture.Store.Writes);
        Assert.Equal(1, fixture.Store.Reads);
        Assert.Equal(cached, fixture.Model.Rows);
        Assert.Single(fixture.Store.Memory.Hosts);
        string error = fixture.Window.FindControl<TextBlock>("Error")!.Text!;
        Assert.Equal("Check names, selected parents, addresses and ports. The registration may conflict with existing metadata.", error);
        Assert.Equal(RegistrationKind.Host, fixture.Model.ActiveRegistration);
        TextBlock dialogError = fixture.Window.FindControl<TextBlock>("HostRegistrationError")!;
        Assert.True(dialogError.IsEffectivelyVisible);
        Assert.Equal(error, dialogError.Text);
        // Announce in the active modal; its disabled background must not duplicate the error.
        Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(dialogError));
        Assert.False(fixture.Window.FindControl<Border>("ErrorBanner")!.IsEffectivelyVisible);
        fixture.AssertReady("Host");
        fixture.Input("HostAddress").Text = "";
        fixture.AssertDisabled("Host", "IP address or DNS name");
        fixture.Input("HostAddress").Text = "corrected.invalid";
        fixture.AssertReady("Host");
        Assert.Equal(error, fixture.Window.FindControl<TextBlock>("Error")!.Text);
        Assert.Equal(1, fixture.Store.Reads);
        fixture.Store.WriteFailure = null;
        await ClickAsync(fixture.Model, fixture.Button("Host"));
        Assert.Equal("", fixture.Model.Error);
        Assert.False(fixture.Model.IsRegistrationOpen);
        Assert.Equal(2, fixture.Store.Memory.Hosts.Count);
        Assert.Contains("not a host contact", fixture.Model.Status, StringComparison.Ordinal);
        Assert.False(fixture.Model.CanOperate);
    }

    [AvaloniaFact]
    public async Task PersistentHintsAreAssociatedWithInputsAndKeyboardCanReachEveryReadyForm()
    {
        await using RegistrationFixture fixture = new();
        await fixture.Model.OpenAsync();
        fixture.FillReadyFields();
        foreach (string prefix in new string[]
        {
            "FleetName", "HostName", "HostAddress", "InstanceName", "ServiceName", "JavaPort", "BedrockPort"
        })
        {
            TextBox input = fixture.Input(prefix);
            Label label = fixture.Window.FindControl<Label>(prefix + "Label")!;
            Assert.Same(input, label.Target);
            Assert.True(label.IsVisible);
            string form = prefix == "FleetName" ? "Fleet" : prefix.StartsWith("Host", StringComparison.Ordinal) ? "Host" : "Instance";
            Assert.Equal(fixture.Hint(form).Text, AutomationProperties.GetHelpText(input));
        }
        foreach (string parent in new string[]
        {
            "Fleet", "Host"
        })
        {
            ComboBox selector = fixture.Selector(parent);
            Assert.Same(selector, fixture.Window.FindControl<Label>(parent + "SelectorLabel")!.Target);
            Assert.Equal(fixture.Hint(parent == "Fleet" ? "Host" : "Instance").Text, AutomationProperties.GetHelpText(selector));
        }
        AssertTabCycle(fixture, "Fleet", "FleetNameInput", "CloseFleetRegistration", "RegisterFleet");
        AssertTabCycle(fixture, "Host", "FleetSelector", "HostNameInput", "HostAddressInput", "CloseHostRegistration", "RegisterHost");
        AssertTabCycle(fixture, "Instance", "HostSelector", "InstanceNameInput", "ServiceNameInput", "JavaPortInput",
            "BedrockPortInput", "CloseInstanceRegistration", "RegisterInstance");
        Assert.Equal(0, fixture.Store.Writes);
        fixture.Model.JavaPort = "RAW registration input";
        fixture.AssertDisabled("Instance", "Java TCP");
        Assert.Equal(fixture.Hint("Instance").Text, AutomationProperties.GetHelpText(fixture.Input("JavaPort")));
        Assert.Equal(fixture.Hint("Instance").Text, AutomationProperties.GetHelpText(fixture.Button("Instance")));
    }

    /// <summary>Opening focuses the first field; Tab walks the dialog and wraps without reaching the disabled shell.</summary>
    private static void AssertTabCycle(RegistrationFixture fixture, string form, params string[] order)
    {
        fixture.Open(form);
        Assert.True(fixture.Window.FindControl<Control>(order[0])!.IsFocused, order[0]);
        foreach (string name in order.Skip(1).Append(order[0]))
        {
            ShellDriver.Press(fixture.Window, Key.Tab);
            Assert.True(fixture.Window.FindControl<Control>(name)!.IsFocused, name);
        }
    }

    private static async Task ClickAsync(FleetViewModel model, Button button)
    {
        Assert.True(button.IsEffectivelyEnabled);
        TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(FleetViewModel.CanReload) && model.CanReload)
            {
                completed.TrySetResult();
            }
        }
        model.PropertyChanged += Changed;
        try
        {
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            model.PropertyChanged -= Changed;
        }
    }

    private sealed class RegistrationFixture : IAsyncDisposable
    {
        public GuidanceInventory Store
        {
            get;
        }
        public FleetViewModel Model
        {
            get;
        }
        public MainWindow Window
        {
            get;
        }

        public RegistrationFixture(MemoryInventory? inventory = null)
        {
            MemoryInventory memory = inventory ?? new MemoryInventory();
            if (inventory is null)
            {
                Fleet fleet = new(new FleetId(Guid.NewGuid()), "Home");
                memory.Fleets.Add(fleet);
                memory.Hosts.Add(new Host(new HostId(Guid.NewGuid()), fleet.Id, "Host", "example.invalid", DateTimeOffset.UtcNow, Observation.Unknown));
            }
            Store = new GuidanceInventory(memory);
            Model = new FleetViewModel(_ => Task.FromResult<IFleetInventory>(Store))
            {
                LocalStorageConfirmed = true
            };
            Window = new MainWindow
            {
                DataContext = Model
            };
            Window.Show();
        }

        /// <summary>Returns a field after opening its dialog through the sidebar when registration is available.</summary>
        public TextBox Input(string prefix)
        {
            OpenIfAvailable(prefix == "FleetName" ? "Fleet" : prefix.StartsWith("Host", StringComparison.Ordinal) ? "Host" : "Instance");
            return Window.FindControl<TextBox>(prefix + "Input")!;
        }

        public ComboBox Selector(string parent)
        {
            OpenIfAvailable(parent == "Fleet" ? "Host" : "Instance");
            return Window.FindControl<ComboBox>(parent + "Selector")!;
        }

        public Button Button(string form)
        {
            OpenIfAvailable(form);
            return Window.FindControl<Button>("Register" + form)!;
        }

        public TextBlock Hint(string form) => Window.FindControl<TextBlock>(form + "RegistrationHint")!;

        public void Open(string form)
        {
            ShellDriver.OpenRegistration(Window, Enum.Parse<RegistrationKind>(form));
        }

        public void CloseRegistration()
        {
            ShellDriver.CloseRegistration(Window);
        }

        private void OpenIfAvailable(string form)
        {
            if (Model.CanRegister && Model.CanDismissRegistration)
            {
                Open(form);
            }
        }

        public void FillReadyFields()
        {
            Input("FleetName").Text = "Draft fleet";
            Selector("Fleet").SelectedItem = Model.Fleets[0];
            Input("HostName").Text = "Draft host";
            Input("HostAddress").Text = "example.invalid";
            Selector("Host").SelectedItem = Model.Hosts[0];
            Input("InstanceName").Text = "Draft instance";
            Input("ServiceName").Text = "minecraft.service";
            Input("JavaPort").Text = "25565";
            Input("BedrockPort").Text = "";
        }

        public void AssertReady(string form)
        {
            Open(form);
            Assert.True(Button(form).IsEnabled);
            Assert.True(Button(form).IsEffectivelyEnabled);
            Assert.Contains("Required fields are present", Hint(form).Text!, StringComparison.Ordinal);
            Assert.Contains("Storage checks format and conflicts", Hint(form).Text!, StringComparison.Ordinal);
            AssertHint(form);
        }

        public void AssertDisabled(string form, string reason)
        {
            Assert.False(Button(form).IsEnabled);
            Assert.False(Button(form).IsEffectivelyEnabled);
            Assert.Contains(reason, Hint(form).Text!, StringComparison.Ordinal);
            AssertHint(form);
        }

        public void AssertAllDisabled(string reason)
        {
            AssertDisabled("Fleet", reason);
            AssertDisabled("Host", reason);
            AssertDisabled("Instance", reason);
            Assert.False(Window.FindControl<Button>("RemoteOperations")!.IsEnabled);
            // Sidebar entry points share the same gate and keep the reason readable outside the disabled buttons.
            foreach (string form in new string[]
            {
                "Fleet", "Host", "Instance"
            })
            {
                Button opener = Window.FindControl<Button>($"Open{form}Registration")!;
                Assert.False(opener.IsEnabled);
                Assert.Contains(reason, AutomationProperties.GetHelpText(opener), StringComparison.Ordinal);
            }

            TextBlock notice = Window.FindControl<TextBlock>("RegistrationGateNotice")!;
            Assert.True(notice.IsVisible);
            Assert.Contains(reason, notice.Text!, StringComparison.Ordinal);
        }

        private void AssertHint(string form)
        {
            TextBlock hint = Hint(form);
            Assert.True(hint.IsVisible);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(hint));
            Assert.DoesNotContain("RAW", hint.Text!, StringComparison.Ordinal);
            Assert.DoesNotContain("registered successfully", hint.Text!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("enrolled", hint.Text!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("RAW", Model.Error, StringComparison.Ordinal);
        }

        public async ValueTask DisposeAsync()
        {
            await Model.DisposeAsync();
            Window.Close();
        }
    }

    // Adds explicit local-service fault/contended-write injection to the shared memory fixture.
    private sealed class GuidanceInventory(MemoryInventory memory) : IFleetInventory, IAsyncDisposable
    {
        public MemoryInventory Memory => memory;
        public int Reads;
        public int Writes;
        public Exception? WriteFailure;
        public TaskCompletionSource? WriteRelease;
        public TaskCompletionSource WriteEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<FleetInventory> ReadAsync(CancellationToken cancellationToken = default)
        {
            Reads++;
            return memory.ReadAsync(cancellationToken);
        }

        public Task RegisterFleetAsync(FleetId id, string name, CancellationToken cancellationToken = default) =>
            WriteAsync(() => memory.RegisterFleetAsync(id, name, cancellationToken));
        public Task RegisterHostAsync(HostId id, FleetId fleetId, string name, string address, CancellationToken cancellationToken = default) =>
            WriteAsync(() => memory.RegisterHostAsync(id, fleetId, name, address, cancellationToken));
        public Task RegisterInstanceAsync(InstanceId id, HostId hostId, string name, string serviceName,
            IReadOnlyList<Endpoint> endpoints, CancellationToken cancellationToken = default) =>
            WriteAsync(() => memory.RegisterInstanceAsync(id, hostId, name, serviceName, endpoints, cancellationToken));

        private async Task WriteAsync(Func<Task> write)
        {
            Writes++;
            WriteEntered.TrySetResult();
            if (WriteRelease is not null)
            {
                await WriteRelease.Task;
            }
            if (WriteFailure is FleetStorageException exception && exception.Failure == StorageFailure.InvalidRegistration)
            {
                throw WriteFailure;
            }
            await write();
            if (WriteFailure is not null)
            {
                throw WriteFailure;
            }
        }

        public ValueTask DisposeAsync() => memory.DisposeAsync();
    }
}
