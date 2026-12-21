using System.Windows;

namespace MultiCustomRP.App.Controls;

public enum InsertPosition
{
    None,
    Before,
    After,
}

/// <summary>Attached property used by the activity list item template to show the insert line.</summary>
public static class DragDropHelper
{
    public static readonly DependencyProperty InsertProperty =
        DependencyProperty.RegisterAttached("Insert", typeof(InsertPosition), typeof(DragDropHelper),
            new PropertyMetadata(InsertPosition.None));

    public static InsertPosition GetInsert(DependencyObject element) => (InsertPosition)element.GetValue(InsertProperty);

    public static void SetInsert(DependencyObject element, InsertPosition value) => element.SetValue(InsertProperty, value);
}
