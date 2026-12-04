using ChunkMaestro.Application;
using ChunkMaestro.Domain;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace ChunkMaestro.Presentation;

public sealed class FleetViewModel(Func<bool, Task<IFleetInventory>> open, string? storagePath = null) : INotifyPropertyChanged, IAsyncDisposable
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
    private IReadOnlyList<InstanceInspectorEntry> visibleInstances = [];
    private int totalInstances;
    private int totalItems;
    private int visibleItems;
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
    public InstanceInspectorEntry? SelectedInstance
    {
        get => selectedInstance;
        set
        {
            // Resolve identity against this view's current snapshot, never caller-supplied details.
            selectedInstance = value is null ? null : VisibleInstances.FirstOrDefault(instance => instance.Id == value.Id);
            Changed();
            Changed(nameof(HasInspectedInstance));
            Changed(nameof(InspectorPrompt));
        }
    }
    public bool HasInspectedInstance => SelectedInstance is not null;
    public string InspectorPrompt => HasInspectedInstance ? "" :
        searchIndex is null ? "Open local storage, then select a registered instance to inspect its cached metadata." :
        totalInstances == 0 ? "No instances are registered. Register a fleet and host, then an instance below." :
        VisibleInstances.Count == 0 ? "No instances match this search. Clear search to select an instance." :
        "Select a registered instance above to inspect its cached metadata.";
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
        get => confirmed; set
        {
            confirmed = value;
            Changed();
            Changed(nameof(CanOpen));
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
        get; private set;
    }

    public string Status
    {
        get => status; private set
        {
            status = value;
            Changed();
        }

    }

    public string Error
    {
        get => error; private set
        {
            error = value;
            Changed();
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
    public Fleet? SelectedFleet
    {
        get => selectedFleet;
        set => SetRegistrationValue(ref selectedFleet, value);
    }

    public Host? SelectedHost
    {
        get => selectedHost;
        set => SetRegistrationValue(ref selectedHost, value);
    }


    public Task OpenAsync() => RunAsync(async () =>
    {
        if (!confirmed || inventory is not null)
        {
            return;
        }

        inventory = await open(confirmed);
        if (!closing)
        {
            await ReadAsync();
        }
    });
    public Task ReloadAsync() => RunAsync(ReadAsync);
    public Task RegisterFleetAsync() => RegisterAsync(store => store.RegisterFleetAsync(new FleetId(Guid.NewGuid()), FleetName));
    public Task RegisterHostAsync() => RegisterAsync(store => store.RegisterHostAsync(new HostId(Guid.NewGuid()),
        SelectedFleet?.Id ?? throw Invalid(), HostName, HostAddress));
    public Task RegisterInstanceAsync() => RegisterAsync(store =>
    {
        Host host = SelectedHost ?? throw Invalid();
        List<Endpoint> endpoints = [];
        AddEndpoint(endpoints, EndpointEdition.Java, JavaPort, host.Address);
        AddEndpoint(endpoints, EndpointEdition.Bedrock, BedrockPort, host.Address);
        if (endpoints.Count == 0)
        {
            throw Invalid();
        }

        return store.RegisterInstanceAsync(new InstanceId(Guid.NewGuid()), host.Id, InstanceName, ServiceName, endpoints);
    });
    private Task RegisterAsync(Func<IFleetInventory, Task> write)
    {
        if (!CanRegister)
        {
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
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

    if (!closing)
    {
        await ReadAsync();
    }
});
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

            searchIndex = new InventorySearchIndex(snapshot);
            InventorySearchResult all = searchIndex.Filter("");
            totalItems = all.ItemCount;
            totalInstances = all.Instances.Count;
            foreach (string row in all.Rows)
            {
                Rows.Add(row);
            }
            RefreshSearch();
            HasReadFailure = false;
            writeNeedsReload = false;
            Status = $"Local cached metadata · Read {snapshot.RetrievedAt:O} · This is not a host contact.";
            Changed(nameof(IsEmpty));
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
        Changed(nameof(VisibleInstances));
        // A native selector may clear its binding during item replacement. Rebind by the saved ID.
        SelectedInstance = visibleInstances.FirstOrDefault(instance => instance.Id == selectedId);
        Changed(nameof(HasSearchQuery));
        Changed(nameof(HasNoSearchResults));
        Changed(nameof(SearchSummary));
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
