using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace ChunkMaestro.Desktop;

/// <summary>
/// Decorative outline icon drawn from a 24-unit geometry with the inherited text foreground.
/// Icons never carry meaning alone; adjacent text or an automation name always does.
/// </summary>
public sealed class ShellIcon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<ShellIcon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<ShellIcon>();

    private const double GeometryUnits = 24;
    private const double StrokeUnits = 2;

    static ShellIcon()
    {
        AffectsRender<ShellIcon>(DataProperty, ForegroundProperty);
        AutomationProperties.AccessibilityViewProperty.OverrideDefaultValue<ShellIcon>(AccessibilityView.Raw);
        FocusableProperty.OverrideDefaultValue<ShellIcon>(false);
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        return new Size(16, 16);
    }

    public override void Render(DrawingContext context)
    {
        Geometry? data = Data;
        IBrush? brush = Foreground;
        if (data is null || brush is null || Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        double scale = Math.Min(Bounds.Width, Bounds.Height) / GeometryUnits;
        Pen pen = new(brush, StrokeUnits, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawGeometry(null, pen, data);
        }
    }
}
