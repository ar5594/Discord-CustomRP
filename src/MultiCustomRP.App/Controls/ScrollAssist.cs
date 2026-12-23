using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MultiCustomRP.App.Controls;

/// <summary>
/// Keeps mouse-wheel scrolling inside a scroll region when it reaches an edge
/// (the WPF equivalent of CSS overscroll-behavior: contain). It never changes
/// the scroll distance or speed.
/// </summary>
public static class ScrollAssist
{
    public static readonly DependencyProperty ContainWheelProperty =
        DependencyProperty.RegisterAttached(
            "ContainWheel",
            typeof(bool),
            typeof(ScrollAssist),
            new PropertyMetadata(false, OnContainWheelChanged));

    public static bool GetContainWheel(DependencyObject element) =>
        (bool)element.GetValue(ContainWheelProperty);

    public static void SetContainWheel(DependencyObject element, bool value) =>
        element.SetValue(ContainWheelProperty, value);

    private static void OnContainWheelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
            return;

        element.PreviewMouseWheel -= OnPreviewMouseWheel;
        if (e.NewValue is true)
            element.PreviewMouseWheel += OnPreviewMouseWheel;
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not DependencyObject source)
            return;

        ScrollViewer? viewer = source as ScrollViewer ?? FindDescendant<ScrollViewer>(source);
        if (viewer is null)
            return;

        if (viewer.ScrollableHeight <= 0.01)
        {
            e.Handled = true;
            return;
        }

        if (e.Delta > 0 && viewer.VerticalOffset <= 0.01)
            e.Handled = true;
        else if (e.Delta < 0 && viewer.VerticalOffset >= viewer.ScrollableHeight - 0.01)
            e.Handled = true;
    }

    private static T? FindDescendant<T>(DependencyObject parent) where T : DependencyObject
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                return match;
            T? nested = FindDescendant<T>(child);
            if (nested is not null)
                return nested;
        }
        return null;
    }
}
