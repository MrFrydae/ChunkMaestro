using ChunkMaestro.Application;
using ChunkMaestro.Domain;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace ChunkMaestro.Presentation;

public sealed partial class FleetViewModel(Func<bool, Task<IFleetInventory>> open, string? storagePath = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private IFleetInventory? inventory;
    private bool busy;
    private bool closing;
    private bool writeNeedsReload;
    private Task? disposal;
    private TaskCompletionSource? idle;
    private bool confirmed;
    private string status = "Storage closed. Confirm local storage to begin.";
    private string error = "";
    private string searchQuery = "";
    private InventorySearchIndex? searchIndex;
    private InstanceInspectorEntry? selectedInstance;
    private InventoryParentEntry? selectedParent;
    private IReadOnlyList<InstanceInspectorEntry> visibleInstances = [];
    private IReadOnlyList<InventoryTreeRow> visibleTree = [];
    private int totalInstances;
    private int totalItems;
    private int visibleItems;
    private int fleetCount;
    private int hostCount;
    private int endpointCount;
    private string fleetName = "";
    private string hostName = "";
    private string hostAddress = "";
    private string instanceName = "";
    private string serviceName = "minecraft.service";
    private string javaPort = "25565";
    private string bedrockPort = "";
    private Fleet? selectedFleet;
    private Host? selectedHost;
    private const string RegistrationReadyHint = "Required fields are present. Storage checks format and conflicts when you register local metadata.";
    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<Fleet> Fleets
    {
        get;
    } = [];
    public ObservableCollection<Host> Hosts
    {
        get;
    } = [];
    public ObservableCollection<string> Rows
    {
        get;
    } = [];
    public ObservableCollection<string> VisibleRows
    {
        get;
    } = [];
    public IReadOnlyList<InstanceInspectorEntry> VisibleInstances => visibleInstances;

    /// <summary>Search-filtered hierarchy, including fleets and hosts without children.</summary>
    public IReadOnlyList<InventoryTreeRow> VisibleTree => visibleTree;
    public InstanceInspectorEntry? SelectedInstance
    {
        get => selectedInstance;
        set
        {
            // Resolve identity against this view's current snapshot, never caller-supplied details.
            selectedInstance = value is null ? null : VisibleInstances.FirstOrDefault(instance => instance.Id == value.Id);
            if (selectedInstance is not null)
            {
                selectedParent = null;
            }

            NotifySelection();
        }
    }

    /// <summary>Selected fleet or host for read-only inspection. Never changes registration parents.</summary>
    public InventoryParentEntry? SelectedParent
    {
        get => selectedParent;
        set
        {
            selectedParent = value is null ? null : visibleTree.Select(row => row.Parent).FirstOrDefault(parent => parent is not null && parent.IsSameTarget(value));
            if (selectedParent is not null)
            {
                selectedInstance = null;
            }

            NotifySelection();
        }
    }

    /// <summary>Hierarchy selection projected from the single inspected target.</summary>
    public InventoryTreeRow? SelectedHierarchyRow
    {
        get
        {
            if (selectedInstance is not null)
            {
                return visibleTree.FirstOrDefault(row => row.Instance is not null && row.Instance.Id == selectedInstance.Id);
            }

            return selectedParent is null ? null : visibleTree.FirstOrDefault(row => selectedParent.IsSameTarget(row.Parent));
        }
        set
        {
            if (value?.Instance is not null)
            {
                SelectedInstance = value.Instance;
            }
            else if (value?.Parent is not null)
            {
                SelectedParent = value.Parent;
            }
            else
            {
                selectedInstance = null;
                selectedParent = null;
                NotifySelection();
            }
        }
    }

    public bool HasInspectedInstance => SelectedInstance is not null;
    public bool HasInspectedParent => SelectedParent is not null;
    public bool HasInspectedTarget => HasInspectedInstance || HasInspectedParent;
    public string InspectorPrompt => HasInspectedTarget ? "" :
        searchIndex is null ? "Open local storage, then select a registered instance to inspect its cached metadata." :
        totalItems == 0 ? "No instances are registered. Register a fleet and host, then an instance." :
        totalInstances == 0 ? "No instances are registered. Register a fleet and host, then an instance. Select a fleet or host in Hierarchy view to inspect it." :
        visibleItems == 0 ? "No registered targets match this search. Clear search to select a target." :
        VisibleInstances.Count == 0 ? "No instances match this search. Clear search to select an instance, or inspect matching fleets and hosts in Hierarchy view." :
        "Select a registered instance to inspect its cached metadata. Hierarchy view also inspects fleets and hosts.";
    public string InspectorNotice => closing ? "Local storage is closing. Retained cached details only; remote state is unknown." :
        busy ? "Local storage action pending. Displaying the previous cached snapshot; remote state is unknown." :
        writeNeedsReload ? "Cached details may be stale. Registration outcome is unknown. Reload successfully and check saved metadata before registering again." :
        HasReadFailure ? "Cached details may be stale. Local reload failed; previous snapshot retained. Reload successfully before registering. Remote state is unknown." :
        "Read-only local metadata. Snapshot read time is not a host contact. Selection does not enroll or authorize operations.";
    public string SearchQuery
    {
        get => searchQuery;
        set
        {
            searchQuery = value ?? "";
            Changed();
            RefreshSearch();
        }
    }
    public bool HasSearchQuery => SearchQuery.Length > 0;
    public bool HasNoSearchResults => !IsEmpty && VisibleRows.Count == 0;
    public string SearchSummary => $"Showing {visibleItems} of {totalItems} registered items.";
    public string StoragePath
    {
        get;
    } = storagePath ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ChunkMaestro", "Fleet");
    public bool LocalStorageConfirmed
    {
        get => confirmed;
        set
        {
            confirmed = value;
            Changed();
            Changed(nameof(CanOpen));
            Changed(nameof(StorageStateDetail));
            Changed(nameof(OpenStorageHint));
        }
    }

    public bool CanOpen => confirmed && inventory is null && !busy && !closing;
    public bool CanRegister => inventory is not null && !busy && !closing && !HasReadFailure && !writeNeedsReload;
    public bool CanSubmitFleetRegistration => CanRegister && !string.IsNullOrWhiteSpace(FleetName);
    public bool CanSubmitHostRegistration => CanRegister && SelectedFleet is not null &&
        !string.IsNullOrWhiteSpace(HostName) && !string.IsNullOrWhiteSpace(HostAddress);
    public bool CanSubmitInstanceRegistration => CanRegister && SelectedHost is not null &&
        !string.IsNullOrWhiteSpace(InstanceName) && !string.IsNullOrWhiteSpace(ServiceName) &&
        (!string.IsNullOrWhiteSpace(JavaPort) || !string.IsNullOrWhiteSpace(BedrockPort)) &&
        IsPortReady(JavaPort) && IsPortReady(BedrockPort);
    private string? RegistrationUnavailableHint => closing ? "Local storage is closing. Registration is unavailable." :
        busy ? "Wait for the current local storage action to finish." :
        inventory is null ? "Open local storage before registering metadata." :
        writeNeedsReload ? "Registration outcome is unknown. Reload successfully and check saved metadata before another registration." :
        HasReadFailure ? "Cached metadata may be stale. Reload successfully before registering metadata." : null;
    public string FleetRegistrationHint => RegistrationUnavailableHint ??
        (string.IsNullOrWhiteSpace(FleetName) ? "Enter a fleet name." : RegistrationReadyHint);
    public string HostRegistrationHint => RegistrationUnavailableHint ??
        (SelectedFleet is null ? "Select a parent fleet. Register a fleet first if none are available." :
        string.IsNullOrWhiteSpace(HostName) ? "Enter a host name." :
        string.IsNullOrWhiteSpace(HostAddress) ? "Enter a host IP address or DNS name." : RegistrationReadyHint);
    public string InstanceRegistrationHint => RegistrationUnavailableHint ??
        (SelectedHost is null ? "Select a parent host. Register a host first if none are available." :
        string.IsNullOrWhiteSpace(InstanceName) ? "Enter an instance name." :
        string.IsNullOrWhiteSpace(ServiceName) ? "Enter a service metadata name." :
        string.IsNullOrWhiteSpace(JavaPort) && string.IsNullOrWhiteSpace(BedrockPort) ? "Enter at least one endpoint: Java TCP or Bedrock UDP port. Leave the other blank to omit it." :
        !IsPortReady(JavaPort) ? "Java TCP port must contain only decimal digits from 1 to 65535, or be blank to omit. Do not include signs or surrounding spaces." :
        !IsPortReady(BedrockPort) ? "Bedrock UDP port must contain only decimal digits from 1 to 65535, or be blank to omit. Do not include signs or surrounding spaces." : RegistrationReadyHint);
    public bool CanReload => inventory is not null && !busy && !closing;
    public bool CanOperate
    {
        get;
    }

    public bool IsEmpty => Rows.Count == 0;
    public bool HasReadFailure
    {
        get;
        private set;
    }

    public string Status
    {
        get => status;
        private set
        {
            status = value;
            Changed();
        }
    }

    public string Error
    {
        get => error;
        private set
        {
            error = value;
            if (value.Length == 0)
            {
                errorRegistration = RegistrationKind.None;
            }

            NotifyErrorPresentation();
            Changed();
            Changed(nameof(HasError));
            Changed(nameof(InventoryBannerText));
        }
    }

    public string FleetName
    {
        get => fleetName;
        set => SetRegistrationValue(ref fleetName, value);
    }
    public string HostName
    {
        get => hostName;
        set => SetRegistrationValue(ref hostName, value);
    }
    public string HostAddress
    {
        get => hostAddress;
        set => SetRegistrationValue(ref hostAddress, value);
    }
    public string InstanceName
    {
        get => instanceName;
        set => SetRegistrationValue(ref instanceName, value);
    }
    public string ServiceName
    {
        get => serviceName;
        set => SetRegistrationValue(ref serviceName, value);
    }
    public string JavaPort
    {
        get => javaPort;
        set => SetRegistrationValue(ref javaPort, value);
    }
    public string BedrockPort
    {
        get => bedrockPort;
        set => SetRegistrationValue(ref bedrockPort, value);
    }
    /// <summary>Registration parent; resolved by stable ID against the current snapshot, never by name.</summary>
    public Fleet? SelectedFleet
    {
        get => selectedFleet;
        set => SetRegistrationValue(ref selectedFleet, CurrentFleet(value));
    }

    /// <summary>Registration parent; resolved by stable ID against the current snapshot, never by name.</summary>
    public Host? SelectedHost
    {
        get => selectedHost;
        set => SetRegistrationValue(ref selectedHost, CurrentHost(value));
    }

    public Task OpenAsync() => RunAsync(async () =>
    {
        if (!confirmed || inventory is not null)
        {
            return;
        }

        inventory = await open(confirmed);
        if (closing)
        {
            return;
        }

        ActiveSection = ShellSection.Inventory;
        await ReadAsync();
    });
    public Task ReloadAsync() => RunAsync(ReadAsync);
    public Task RegisterFleetAsync() => RegisterAsync(RegistrationKind.Fleet, store => store.RegisterFleetAsync(new FleetId(Guid.NewGuid()), FleetName));
    public Task RegisterHostAsync() => RegisterAsync(RegistrationKind.Host, store => store.RegisterHostAsync(new HostId(Guid.NewGuid()),
        CurrentFleet(SelectedFleet)?.Id ?? throw Invalid(), HostName, HostAddress));
    public Task RegisterInstanceAsync() => RegisterAsync(RegistrationKind.Instance, store =>
    {
        Host host = CurrentHost(SelectedHost) ?? throw Invalid();
        List<Endpoint> endpoints = [];
        AddEndpoint(endpoints, EndpointEdition.Java, JavaPort, host.Address);
        AddEndpoint(endpoints, EndpointEdition.Bedrock, BedrockPort, host.Address);
        if (endpoints.Count == 0)
        {
            throw Invalid();
        }

        return store.RegisterInstanceAsync(new InstanceId(Guid.NewGuid()), host.Id, InstanceName, ServiceName, endpoints);
    });
    private async Task RegisterAsync(RegistrationKind kind, Func<IFleetInventory, Task> write)
    {
        if (!CanRegister)
        {
            return;
        }

        bool completed = false;
        await RunAsync(async () =>
        {
            try
            {
                await write(inventory!);
            }
            catch (Exception exception) when (exception is not FleetStorageException storageException || storageException.Failure != StorageFailure.InvalidRegistration)
            {
                writeNeedsReload = true;
                Status = "Cached metadata may be stale. Local registration outcome is unknown; previous display retained. This is not a host contact.";
                Error = "Local registration outcome is unknown. Reload successfully to check saved metadata before another registration. Do not repeat the previous registration without checking. Preserve existing storage for recovery.";
                return;
            }

            if (closing)
            {
                return;
            }

            await ReadAsync();
            completed = true;
        });
        // Validation stays correctable in the open surface. Success or a recovery gate closes it,
        // so no visible submit control remains for a write whose outcome must be checked first.
        if (!closing && ActiveRegistration == kind && (completed || writeNeedsReload || HasReadFailure))
        {
            ActiveRegistration = RegistrationKind.None;
        }
    }
    private static void AddEndpoint(List<Endpoint> endpoints, EndpointEdition edition, string port, string address)
    {
        if (string.IsNullOrWhiteSpace(port))
        {
            return;
        }

        if (!TryParsePort(port, out int number))
        {
            throw Invalid();
        }

        endpoints.Add(new Endpoint(edition, address, number));
    }
    private Fleet? CurrentFleet(Fleet? candidate)
    {
        return candidate is null ? null : Fleets.FirstOrDefault(fleet => fleet.Id == candidate.Id);
    }

    private Host? CurrentHost(Host? candidate)
    {
        return candidate is null ? null : Hosts.FirstOrDefault(host => host.Id == candidate.Id);
    }

    private static bool TryParsePort(string port, out int number) =>
        int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out number) && number is >= 1 and <= 65535;
    private static bool IsPortReady(string port) => string.IsNullOrWhiteSpace(port) || TryParsePort(port, out _);
    private async Task ReadAsync()
    {
        if (inventory is null)
        {
            return;
        }

        try
        {
            FleetInventory snapshot = await inventory.ReadAsync();
            if (closing)
            {
                return;
            }

            // Native selectors may clear their bindings while items are replaced. Rebind parents by ID.
            FleetId? parentFleet = selectedFleet?.Id;
            HostId? parentHost = selectedHost?.Id;
            Fleets.Clear();
            Hosts.Clear();
            Rows.Clear();
            foreach (Fleet fleet in snapshot.Fleets)
            {
                Fleets.Add(fleet);
            }

            foreach (Host host in snapshot.Hosts)
            {
                Hosts.Add(host);
            }

            selectedFleet = Fleets.FirstOrDefault(fleet => fleet.Id == parentFleet);
            selectedHost = Hosts.FirstOrDefault(host => host.Id == parentHost);
            Changed(nameof(SelectedFleet));
            Changed(nameof(SelectedHost));
            NotifyRegistrationGuidance();

            searchIndex = new InventorySearchIndex(snapshot);
            InventorySearchResult all = searchIndex.Filter("");
            totalItems = all.ItemCount;
            totalInstances = all.Instances.Count;
            fleetCount = snapshot.Fleets.Count;
            hostCount = snapshot.Hosts.Count;
            endpointCount = snapshot.Instances.Sum(instance => instance.Endpoints.Count);
            foreach (string row in all.Rows)
            {
                Rows.Add(row);
            }

            RefreshSearch();
            HasReadFailure = false;
            writeNeedsReload = false;
            Status = $"Local cached metadata · Read {InventoryTime.Format(snapshot.RetrievedAt)} · This is not a host contact.";
            Changed(nameof(IsEmpty));
            NotifySnapshot();
        }
        catch
        {
            HasReadFailure = true;
            Status = "Cached metadata may be stale. Local reload failed; previous display retained. Remote state is unknown.";
            throw;
        }
    }
    private void RefreshSearch()
    {
        InventorySearchResult? result = searchIndex?.Filter(SearchQuery);
        InstanceId? selectedId = SelectedInstance?.Id;
        InventoryParentEntry? parent = SelectedParent;
        VisibleRows.Clear();
        visibleItems = result?.ItemCount ?? 0;
        if (result is not null)
        {
            foreach (string row in result.Rows)
            {
                VisibleRows.Add(row);
            }
        }

        visibleInstances = result?.Instances ?? [];
        visibleTree = result?.Tree ?? [];
        Changed(nameof(VisibleInstances));
        Changed(nameof(VisibleTree));
        // A native selector may clear its binding during item replacement. Rebind by the saved ID.
        selectedInstance = selectedId is InstanceId id ? visibleInstances.FirstOrDefault(instance => instance.Id == id) : null;
        selectedParent = parent is null ? null : visibleTree.Select(row => row.Parent).FirstOrDefault(candidate => candidate is not null && candidate.IsSameTarget(parent));
        NotifySelection();
        Changed(nameof(HasSearchQuery));
        Changed(nameof(HasNoSearchResults));
        Changed(nameof(SearchSummary));
        NotifySnapshot();
    }
    private async Task RunAsync(Func<Task> action)
    {
        if (busy || closing)
        {
            return;
        }

        busy = true;
        idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        NotifyGates();
        Error = "";
        try
        {
            await action();
        }
        catch (FleetStorageException exception)
        {
            // Correctable registration validation belongs to that dialog, including after edits.
            // Retain the diagnostic data on dismissal without leaving an obsolete page banner.
            errorRegistration = exception.Failure == StorageFailure.InvalidRegistration ? ActiveRegistration : RegistrationKind.None;
            Error = exception.Failure switch
            {
                StorageFailure.InvalidRegistration => "Check names, selected parents, addresses and ports. The registration may conflict with existing metadata.",
                StorageFailure.ControllerInUse => "Another desktop session holds this store. Close it before retrying.",
                StorageFailure.InvalidLocation => "Storage must be local, nonsynchronized and restricted to your OS user. Check directory permissions and links.",
                _ => "Storage could not be read or initialized. Preserve the database, sidecars and recovery backups; use reviewed recovery with a compatible application."
            };
        }
        catch (Exception)
        {
            Error = "Local action failed. Reload to check saved metadata before trying again. Preserve existing storage for recovery.";
        }
        finally
        {
            busy = false;
            idle.SetResult();
            NotifyGates();
        }
    }
    private static FleetStorageException Invalid() => new(StorageFailure.InvalidRegistration, "Invalid metadata.");
    private void NotifyGates()
    {
        Changed(nameof(CanOpen));
        Changed(nameof(CanRegister));
        Changed(nameof(CanReload));
        NotifyRegistrationGuidance();
        Changed(nameof(InspectorNotice));
        NotifyShellState();
    }

    private void NotifySelection()
    {
        Changed(nameof(SelectedInstance));
        Changed(nameof(SelectedParent));
        Changed(nameof(SelectedHierarchyRow));
        Changed(nameof(HasInspectedInstance));
        Changed(nameof(HasInspectedParent));
        Changed(nameof(HasInspectedTarget));
        Changed(nameof(InspectorPrompt));
    }

    private void SetRegistrationValue<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        Changed(name);
        NotifyRegistrationGuidance();
    }

    private void NotifyRegistrationGuidance()
    {
        Changed(nameof(CanSubmitFleetRegistration));
        Changed(nameof(CanSubmitHostRegistration));
        Changed(nameof(CanSubmitInstanceRegistration));
        Changed(nameof(FleetRegistrationHint));
        Changed(nameof(HostRegistrationHint));
        Changed(nameof(InstanceRegistrationHint));
    }

    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    public ValueTask DisposeAsync()
    {
        return new ValueTask(disposal ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        closing = true;
        NotifyGates();
        if (busy && idle is not null)
        {
            await idle.Task;
        }

        IFleetInventory? acquired = inventory;
        inventory = null;
        if (acquired is IAsyncDisposable disposable)
        {
            await disposable.DisposeAsync();
        }
    }
}
