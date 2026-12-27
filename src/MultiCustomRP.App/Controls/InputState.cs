using System.Windows;

namespace MultiCustomRP.App.Controls;

/// <summary>State names shown by the inputs demo window.</summary>
public enum InputVisualState
{
    None,
    Hover,
    Focus,
    Error,
    ErrorFocus,
}

/// <summary>
/// Lets the demo window show hover and focus looks without real pointer or keyboard input.
/// The input templates read this value in their triggers. Normal app controls leave it as None.
/// </summary>
public static class InputState
{
    public static readonly DependencyProperty VisualStateProperty =
        DependencyProperty.RegisterAttached(
            "VisualState",
            typeof(InputVisualState),
            typeof(InputState),
            new FrameworkPropertyMetadata(InputVisualState.None));

    public static InputVisualState GetVisualState(DependencyObject element) =>
        (InputVisualState)element.GetValue(VisualStateProperty);

    public static void SetVisualState(DependencyObject element, InputVisualState value) =>
        element.SetValue(VisualStateProperty, value);
}
