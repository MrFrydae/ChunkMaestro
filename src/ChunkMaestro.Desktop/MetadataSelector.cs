using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ChunkMaestro.Domain;

namespace ChunkMaestro.Desktop;

/// <summary>
/// Registration parent selector. Items are the snapshot's records; their labels add the address and
/// parent fleet so duplicate host names stay distinguishable visually and to assistive technology.
/// </summary>
public sealed class MetadataSelector : ComboBox
{
    public static readonly StyledProperty<IEnumerable<Fleet>?> FleetContextProperty =
        AvaloniaProperty.Register<MetadataSelector, IEnumerable<Fleet>?>(nameof(FleetContext));

    public MetadataSelector()
    {
        // Labels are computed per item; recycling would keep a previous item's text.
        ItemTemplate = new FuncDataTemplate<object>((item, _) => new TextBlock
        {
            Text = Describe(item),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        }, false);
    }

    protected override Type StyleKeyOverride => typeof(ComboBox);

    /// <summary>Fleets used only to label hosts with their parent fleet. Never used to select a parent.</summary>
    public IEnumerable<Fleet>? FleetContext
    {
        get => GetValue(FleetContextProperty);
        set => SetValue(FleetContextProperty, value);
    }

    /// <summary>Display and accessible label for one selector item.</summary>
    public string Describe(object? item)
    {
        return item switch
        {
            Fleet fleet => DescribeFleet(fleet),
            Host host => DescribeHost(host),
            _ => string.Empty
        };
    }

    private string DescribeFleet(Fleet fleet)
    {
        bool duplicate = FleetContext?.Any(other => other.Id != fleet.Id &&
            string.Equals(other.Name, fleet.Name, StringComparison.OrdinalIgnoreCase)) == true;
        return duplicate ? $"{fleet.Name} · Fleet ID: {fleet.Id.Value:D}" : fleet.Name;
    }

    private string DescribeHost(Host host)
    {
        Fleet? parent = FleetContext?.FirstOrDefault(fleet => fleet.Id == host.FleetId);
        return parent is null
            ? $"{host.Name} ({host.Address})"
            : $"{host.Name} ({host.Address}) · Fleet: {DescribeFleet(parent)}";
    }

    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new MetadataSelectorPeer(this);
    }

    private sealed class MetadataSelectorPeer : ComboBoxAutomationPeer
    {
        private readonly SelectedMetadataPeer selection;

        public MetadataSelectorPeer(MetadataSelector owner) : base(owner)
        {
            selection = new SelectedMetadataPeer(this);
        }

        protected override IReadOnlyList<AutomationPeer>? GetSelectionCore()
        {
            if (Owner.IsDropDownOpen)
            {
                return base.GetSelectionCore();
            }

            return Owner.SelectedItem is null ? null : [selection];
        }
    }

    private sealed class SelectedMetadataPeer(MetadataSelectorPeer parent) : UnrealizedElementAutomationPeer
    {
        protected override string? GetAcceleratorKeyCore() => null;
        protected override string? GetAccessKeyCore() => null;
        protected override string? GetAutomationIdCore() => null;
        protected override string GetClassNameCore() => nameof(ComboBoxItem);
        protected override AutomationPeer? GetLabeledByCore() => null;
        protected override AutomationPeer GetParentCore() => parent;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

        protected override string GetNameCore()
        {
            return ((MetadataSelector) parent.Owner).Describe(parent.Owner.SelectedItem);
        }
    }
}
