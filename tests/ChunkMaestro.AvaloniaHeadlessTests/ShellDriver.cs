using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ChunkMaestro.Desktop;
using ChunkMaestro.Presentation;
using Xunit;

namespace ChunkMaestro.AvaloniaHeadlessTests;

/// <summary>Drives the real shell controls. Raised clicks execute XAML handlers; they are not native pointer input.</summary>
internal static class ShellDriver
{
    public static void Drain()
    {
        Dispatcher.UIThread.RunJobs();
    }

    public static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        PhysicalKey physical = key switch
        {
            Key.Tab => PhysicalKey.Tab,
            Key.Space => PhysicalKey.Space,
            Key.Escape => PhysicalKey.Escape,
            Key.Enter => PhysicalKey.Enter,
            Key.Down => PhysicalKey.ArrowDown,
            Key.Up => PhysicalKey.ArrowUp,
            Key.F => PhysicalKey.F,
            _ => PhysicalKey.None
        };
        string? symbol = key == Key.F ? "f" : null;
        window.KeyPress(key, modifiers, physical, symbol);
        window.KeyRelease(key, modifiers, physical, symbol);
    }

    public static void Click(Button button)
    {
        Assert.True(button.IsEffectivelyEnabled, button.Name);
        Assert.True(button.IsEffectivelyVisible, button.Name);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    /// <summary>Opens a registration surface through its sidebar entry, closing any other surface first.</summary>
    public static void OpenRegistration(MainWindow window, RegistrationKind kind)
    {
        FleetViewModel model = (FleetViewModel) window.DataContext!;
        if (model.ActiveRegistration == kind)
        {
            return;
        }

        if (model.IsRegistrationOpen)
        {
            CloseRegistration(window);
        }

        Click(window.FindControl<Button>($"Open{kind}Registration")!);
        Drain();
        Assert.Equal(kind, model.ActiveRegistration);
    }

    public static void CloseRegistration(MainWindow window)
    {
        FleetViewModel model = (FleetViewModel) window.DataContext!;
        Click(window.FindControl<Button>($"Close{model.ActiveRegistration}Registration")!);
        Drain();
        Assert.False(model.IsRegistrationOpen);
    }

    public static void UseInstanceView(MainWindow window)
    {
        window.FindControl<RadioButton>("ShowInstanceView")!.IsChecked = true;
        Assert.True(((FleetViewModel) window.DataContext!).IsInstanceView);
    }
}
