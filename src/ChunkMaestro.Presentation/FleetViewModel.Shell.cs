using System.Globalization;

namespace ChunkMaestro.Presentation;

/// <summary>Session-only shell navigation, registration surface and summary state. Nothing here is persisted.</summary>
public sealed partial class FleetViewModel
{
    private ShellSection activeSection = ShellSection.LocalStorage;
    private InventoryView inventoryView = InventoryView.Hierarchy;
    private RegistrationKind activeRegistration = RegistrationKind.None;
    private RegistrationKind errorRegistration = RegistrationKind.None;

    public ShellSection ActiveSection
    {
        get => activeSection;
        set
        {
            if (activeSection == value)
            {
                return;
            }

            activeSection = value;
            Changed();
            Changed(nameof(IsInventorySection));
            Changed(nameof(IsStorageSection));
            Changed(nameof(SectionTitle));
            Changed(nameof(ShowInventoryBanner));
        }
    }

    /// <summary>Two-way navigation binding. Clearing one destination never selects nothing.</summary>
    public bool IsInventorySection
    {
        get => ActiveSection == ShellSection.Inventory;
        set
        {
            if (value)
            {
                ActiveSection = ShellSection.Inventory;
            }
        }
    }

    public bool IsStorageSection
    {
        get => ActiveSection == ShellSection.LocalStorage;
        set
        {
            if (value)
            {
                ActiveSection = ShellSection.LocalStorage;
            }
        }
    }

    public string SectionTitle => ActiveSection == ShellSection.Inventory ? "Inventory" : "Local storage";

    public InventoryView InventoryView
    {
        get => inventoryView;
        set
        {
            if (inventoryView == value)
            {
                return;
            }

            inventoryView = value;
            Changed();
            Changed(nameof(IsHierarchyView));
            Changed(nameof(IsInstanceView));
            Changed(nameof(InstanceListNotice));
            Changed(nameof(HasInstanceListNotice));
            Changed(nameof(ShowHierarchyList));
            Changed(nameof(ShowInstanceList));
        }
    }

    public bool IsHierarchyView
    {
        get => InventoryView == InventoryView.Hierarchy;
        set
        {
            if (value)
            {
                InventoryView = InventoryView.Hierarchy;
            }
        }
    }

    public bool IsInstanceView
    {
        get => InventoryView == InventoryView.Instances;
        set
        {
            if (value)
            {
                InventoryView = InventoryView.Instances;
            }
        }
    }

    /// <summary>Open registration surface. Opening performs no I/O and never changes registration parents.</summary>
    public RegistrationKind ActiveRegistration
    {
        get => activeRegistration;
        private set
        {
            if (activeRegistration == value)
            {
                return;
            }

            activeRegistration = value;
            Changed();
            Changed(nameof(IsRegistrationOpen));
            Changed(nameof(IsFleetRegistrationOpen));
            Changed(nameof(IsHostRegistrationOpen));
            Changed(nameof(IsInstanceRegistrationOpen));
            NotifyErrorPresentation();
        }
    }

    public bool IsRegistrationOpen => ActiveRegistration != RegistrationKind.None;
    public bool IsFleetRegistrationOpen => ActiveRegistration == RegistrationKind.Fleet;
    public bool IsHostRegistrationOpen => ActiveRegistration == RegistrationKind.Host;
    public bool IsInstanceRegistrationOpen => ActiveRegistration == RegistrationKind.Instance;

    /// <summary>A registration surface may be dismissed unless its local action is still running.</summary>
    public bool CanDismissRegistration => !busy;

    /// <summary>Opens a registration surface only while registration is allowed. Draft values are retained.</summary>
    public bool OpenRegistration(RegistrationKind kind)
    {
        if (kind == RegistrationKind.None || !CanRegister)
        {
            return false;
        }

        ActiveRegistration = kind;
        return true;
    }

    /// <summary>Closes the surface without clearing drafts. Refused while the local action is pending.</summary>
    public bool CloseRegistration()
    {
        if (!IsRegistrationOpen || busy)
        {
            return false;
        }

        ActiveRegistration = RegistrationKind.None;
        return true;
    }

    public bool IsBusy => busy;
    public bool IsClosing => closing;
    public bool IsStorageOpen => inventory is not null;
    public bool HasSnapshot => searchIndex is not null;
    public bool HasError => Error.Length > 0;
    public bool HasRegistrationError => HasError && IsRegistrationOpen && errorRegistration == ActiveRegistration;
    public bool ShowGlobalError => HasError && !IsRegistrationOpen && errorRegistration == RegistrationKind.None && !HasReadFailure && !writeNeedsReload;
    public bool ShowInventoryBanner => IsInventorySection || HasReadFailure || writeNeedsReload;
    public bool CanChangeConsent => inventory is null && !busy && !closing;

    /// <summary>True when the uncertain-write gate requires a manual reload and inspection.</summary>
    public bool IsWriteRecoveryRequired => writeNeedsReload;

    /// <summary>True when the last read failed and only an uncertain write is not also pending.</summary>
    public bool IsReadRecoveryRequired => HasReadFailure && !writeNeedsReload;

    /// <summary>Visible reason the registration entry points are unavailable, or empty when available.</summary>
    public string RegistrationGateText => RegistrationUnavailableHint ?? "";
    public bool HasRegistrationGate => RegistrationUnavailableHint is not null;

    public bool ShowEmptyInventory => HasSnapshot && IsEmpty;
    public bool ShowStorageClosedInventory => !HasSnapshot;
    public bool ShowInventoryContent => HasSnapshot && !IsEmpty;
    public bool ShowHierarchyList => ShowInventoryContent && IsHierarchyView && !HasNoSearchResults;
    public bool ShowInstanceList => ShowInventoryContent && IsInstanceView && VisibleInstances.Count > 0;

    /// <summary>Explains Instances view gaps so empty parents are never silently hidden.</summary>
    public string InstanceListNotice
    {
        get
        {
            if (!IsInstanceView || !HasSnapshot || IsEmpty || HasNoSearchResults)
            {
                return "";
            }

            int parents = visibleTree.Count(row => row.Instance is null);
            int emptyParents = visibleTree.Count(row => row.Parent is not null && (row.Parent.IsHost ? row.Parent.InstanceCount == 0 : row.Parent.HostCount == 0));
            if (VisibleInstances.Count == 0)
            {
                return totalInstances == 0
                    ? "No instances are registered yet. Registered fleets and hosts appear in All items."
                    : $"No instances match this search. {Plural(parents, "matching fleet or host", "matching fleets or hosts")} appear in All items.";
            }

            return emptyParents == 0 ? "" : $"{Plural(emptyParents, "fleet or host has", "fleets or hosts have")} no instances and appear only in All items.";
        }
    }

    public bool HasInstanceListNotice => InstanceListNotice.Length > 0;

    public string FleetCountText => HasSnapshot ? fleetCount.ToString(CultureInfo.InvariantCulture) : "—";
    public string HostCountText => HasSnapshot ? hostCount.ToString(CultureInfo.InvariantCulture) : "—";
    public string InstanceCountText => HasSnapshot ? totalInstances.ToString(CultureInfo.InvariantCulture) : "—";
    public string EndpointCountText => HasSnapshot ? Plural(endpointCount, "endpoint record", "endpoint records") : "No snapshot";

    /// <summary>Compact metadata summary used at narrow widths; never an operational gauge.</summary>
    public string InventorySummaryText => HasSnapshot
        ? $"{Plural(fleetCount, "fleet", "fleets")} · {Plural(hostCount, "host", "hosts")} · {Plural(totalInstances, "instance", "instances")} · {EndpointCountText} · Host observations: unavailable"
        : "No local snapshot · Host observations: unavailable";

    /// <summary>Short storage state for the sidebar status card.</summary>
    public string StorageStateTitle => closing ? "Closing local store" :
        busy ? "Working…" :
        inventory is null ? "Store closed" :
        writeNeedsReload ? "Outcome unknown" :
        HasReadFailure ? "Reload required" : "Local store open";

    public string StorageStateDetail => closing ? "Waiting for local work, then releasing the store." :
        busy ? "A local storage action is running." :
        inventory is null ? (confirmed ? "Ready to open for this session." : "Confirmation required this session.") :
        writeNeedsReload ? "Reload and check saved metadata." :
        HasReadFailure ? "Showing retained snapshot." : "Session confirmation recorded.";

    /// <summary>Explains the Open control's current prerequisite or the open session's lifecycle.</summary>
    public string OpenStorageHint => closing ? "Local storage is closing. Local work finishes before the store is released." :
        inventory is not null ? "Store open for this session. Closing this window releases it; no background controller runs." :
        busy ? "Opening local storage…" :
        !confirmed ? "Confirm the directory attestation above to enable Open local store." :
        "Ready to open. Ownership, locking and schema checks run before any metadata is shown.";

    /// <summary>Highest-priority inventory state. Read failure and uncertain write keep separate guidance.</summary>
    public string InventoryBannerTitle => closing ? "Closing — showing retained snapshot" :
        writeNeedsReload ? "Registration outcome unknown — showing retained snapshot" :
        HasReadFailure ? (HasSnapshot ? "Reload failed — showing retained snapshot" : "Local metadata could not be read") :
        busy ? "Local storage action in progress" :
        inventory is null ? "Local storage closed" : "Local inventory only";

    public string InventoryBannerText
    {
        get
        {
            string guidance = closing ? "Local work finishes before the store is released. Nothing new is started or published." :
                writeNeedsReload ? "The last registration may or may not have been saved. Registration is blocked until a successful manual reload. Check the saved metadata before registering again; nothing is retried automatically." :
                HasReadFailure ? (HasSnapshot
                    ? "The last local read failed, so the displayed snapshot may be stale. Registration is blocked until a successful reload. If you just registered metadata, it may already be saved; reload and check before registering again."
                    : "The store is open but no snapshot was read. Reload to try again; existing storage is preserved.") :
                busy ? "The previous cached snapshot remains visible and inspectable while local work runs." :
                inventory is null ? "Open local storage to read registered metadata. No hosts are discovered automatically." :
                "Registration records local metadata only. It does not contact a host, enroll an agent or authorize remote operations.";
            // Keep the sanitized failure-class recovery instructions in the one visible live
            // region, including a failed reload while an uncertain-write gate has precedence.
            return HasReadFailure && HasError && !closing ? $"{guidance} {Error}" : guidance;
        }
    }

    public bool IsInventoryBannerError => writeNeedsReload && !closing;
    public bool IsInventoryBannerCaution => !IsInventoryBannerError && (closing || HasReadFailure);
    public bool IsInventoryBannerInfo => !IsInventoryBannerError && !IsInventoryBannerCaution;

    private void NotifyShellState()
    {
        Changed(nameof(IsBusy));
        Changed(nameof(IsClosing));
        Changed(nameof(IsStorageOpen));
        Changed(nameof(CanChangeConsent));
        Changed(nameof(CanDismissRegistration));
        Changed(nameof(IsWriteRecoveryRequired));
        Changed(nameof(IsReadRecoveryRequired));
        Changed(nameof(RegistrationGateText));
        Changed(nameof(HasRegistrationGate));
        Changed(nameof(StorageStateTitle));
        Changed(nameof(StorageStateDetail));
        Changed(nameof(OpenStorageHint));
        Changed(nameof(InventoryBannerTitle));
        Changed(nameof(InventoryBannerText));
        Changed(nameof(IsInventoryBannerError));
        Changed(nameof(IsInventoryBannerCaution));
        Changed(nameof(IsInventoryBannerInfo));
        Changed(nameof(ShowInventoryBanner));
        NotifyErrorPresentation();
    }

    private void NotifyErrorPresentation()
    {
        Changed(nameof(HasRegistrationError));
        Changed(nameof(ShowGlobalError));
    }

    private void NotifySnapshot()
    {
        Changed(nameof(HasSnapshot));
        Changed(nameof(ShowEmptyInventory));
        Changed(nameof(ShowStorageClosedInventory));
        Changed(nameof(ShowInventoryContent));
        Changed(nameof(ShowHierarchyList));
        Changed(nameof(ShowInstanceList));
        Changed(nameof(InstanceListNotice));
        Changed(nameof(HasInstanceListNotice));
        Changed(nameof(FleetCountText));
        Changed(nameof(HostCountText));
        Changed(nameof(InstanceCountText));
        Changed(nameof(EndpointCountText));
        Changed(nameof(InventorySummaryText));
        NotifyShellState();
    }

    private static string Plural(int count, string singular, string plural)
    {
        return count == 1
            ? $"1 {singular}"
            : $"{count.ToString(CultureInfo.InvariantCulture)} {plural}";
    }
}
