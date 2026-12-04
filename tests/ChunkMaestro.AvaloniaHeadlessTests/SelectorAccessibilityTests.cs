using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Headless.XUnit;
using ChunkMaestro.Desktop;
using ChunkMaestro.Domain;
using Xunit;

namespace ChunkMaestro.AvaloniaHeadlessTests;

public sealed class SelectorAccessibilityTests
{
    [AvaloniaFact]
    public void DuplicateFleetNamesHaveDistinctDisplayAndAccessibleIdentityLabels()
    {
        Fleet first = new(new FleetId(Guid.Parse("11111111-0000-0000-0000-000000000001")), "Home");
        Fleet second = new(new FleetId(Guid.Parse("11111111-0000-0000-0000-000000000002")), "Home");
        MetadataSelector selector = new()
        {
            ItemsSource = new[]
            {
                first,
                second
            },
            FleetContext = [first, second],
            SelectedItem = first
        };
        string firstLabel = selector.Describe(first);
        string secondLabel = selector.Describe(second);
        Assert.NotEqual(firstLabel, secondLabel);
        Assert.Contains(first.Id.Value.ToString("D"), firstLabel, StringComparison.Ordinal);
        Assert.Contains(second.Id.Value.ToString("D"), secondLabel, StringComparison.Ordinal);
        IValueProvider value = Assert.IsAssignableFrom<IValueProvider>(ControlAutomationPeer.CreatePeerForElement(selector));
        Assert.Equal(firstLabel, value.Value);
        selector.SelectedItem = second;
        Assert.Equal(secondLabel, value.Value);
        Assert.Same(second, selector.SelectedItem);
        Host host = new(new HostId(Guid.NewGuid()), second.Id, "Node", "same.invalid", DateTimeOffset.UtcNow, Observation.Unknown);
        Assert.Contains(secondLabel, selector.Describe(host), StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void CollapsedMetadataSelectionExposesLabelsInsteadOfRecordInternals()
    {
        Fleet fleet = new(new FleetId(Guid.NewGuid()), "Accessible fleet");
        Host host = new(new HostId(Guid.NewGuid()), fleet.Id, "Accessible host", "example.invalid",
            DateTimeOffset.UtcNow, Observation.Unknown);
        MetadataSelector selector = new()
        {
            ItemsSource = new object[]
            {
                fleet,
                host
            },
            SelectedItem = fleet
        };
        IValueProvider value = Assert.IsAssignableFrom<IValueProvider>(ControlAutomationPeer.CreatePeerForElement(selector));
        Assert.Equal(fleet.Name, value.Value);
        selector.SelectedItem = host;
        Assert.Equal("Accessible host (example.invalid)", value.Value);
        selector.FleetContext = [fleet];
        Assert.Equal("Accessible host (example.invalid) · Fleet: Accessible fleet", value.Value);
        selector.SelectedItem = null;
        Assert.Null(value.Value);
    }

    [AvaloniaFact]
    public void DuplicateHostNamesAreDistinguishedByAddressAndParentFleet()
    {
        Fleet home = new(new FleetId(Guid.NewGuid()), "Home");
        Fleet remote = new(new FleetId(Guid.NewGuid()), "Remote");
        Host alpha = new(new HostId(Guid.NewGuid()), home.Id, "Node", "alpha.invalid", DateTimeOffset.UtcNow, Observation.Unknown);
        Host beta = new(new HostId(Guid.NewGuid()), remote.Id, "Node", "alpha.invalid", DateTimeOffset.UtcNow, Observation.Unknown);
        MetadataSelector selector = new()
        {
            ItemsSource = new object[]
            {
                alpha,
                beta
            },
            FleetContext = [home, remote]
        };
        Assert.Equal("Node (alpha.invalid) · Fleet: Home", selector.Describe(alpha));
        Assert.Equal("Node (alpha.invalid) · Fleet: Remote", selector.Describe(beta));
        IValueProvider value = Assert.IsAssignableFrom<IValueProvider>(ControlAutomationPeer.CreatePeerForElement(selector));
        selector.SelectedItem = beta;
        Assert.Equal("Node (alpha.invalid) · Fleet: Remote", value.Value);
        Assert.Same(beta, selector.SelectedItem);
    }
}
