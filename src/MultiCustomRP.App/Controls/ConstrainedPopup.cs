using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using MultiCustomRP.App.ViewModels;

namespace MultiCustomRP.App.Controls;

/// <summary>
/// Popup that stays inside its owner window, flips above or below the target
/// depending on free space, and fades/slides in over 150 ms.
/// </summary>
public sealed class ConstrainedPopup : Popup
{
    // The popup child keeps an 8 px margin around its card for the drop shadow.
    private const double Shadow = 8;
    private const double Gap = 4;
    private const double Edge = 4;

    public ConstrainedPopup()
    {
        Placement = PlacementMode.Custom;
        CustomPopupPlacementCallback = Place;
        Opened += OnOpened;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (Child is not FrameworkElement child)
            return;

        bool reduceMotion = false;
        if (PlacementTarget is FrameworkElement target &&
            Window.GetWindow(target)?.DataContext is MainViewModel vm)
        {
            reduceMotion = vm.ReduceMotion;
        }

        child.BeginAnimation(OpacityProperty, null);
        if (child.RenderTransform is TranslateTransform translate)
            translate.BeginAnimation(TranslateTransform.YProperty, null);

        if (reduceMotion)
        {
            child.Opacity = 1;
            if (child.RenderTransform is TranslateTransform reset)
                reset.Y = 0;
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        child.Opacity = 0;
        child.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });

        translate = child.RenderTransform as TranslateTransform ?? new TranslateTransform();
        if (!ReferenceEquals(child.RenderTransform, translate))
            child.RenderTransform = translate;
        translate.Y = 4;
        translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
    }

    private CustomPopupPlacement[] Place(Size popupSize, Size targetSize, Point offset)
    {
        var fallback = new CustomPopupPlacement(
            new Point(-Shadow, targetSize.Height + Gap - Shadow), PopupPrimaryAxis.Vertical);

        if (PlacementTarget is not FrameworkElement target)
            return [fallback];

        Window? window = Window.GetWindow(target);
        if (window?.Content is not FrameworkElement root || !root.IsLoaded)
            return [fallback];

        Point targetPos;
        try
        {
            targetPos = target.TransformToAncestor(root).Transform(new Point(0, 0));
        }
        catch (InvalidOperationException)
        {
            return [fallback];
        }

        double rootWidth = root.ActualWidth;
        double rootHeight = root.ActualHeight;
        double tLeft = targetPos.X;
        double tTop = targetPos.Y;
        double tRight = tLeft + targetSize.Width;
        double tBottom = tTop + targetSize.Height;

        bool rtl = target.FlowDirection == FlowDirection.RightToLeft;
        double desiredX = rtl ? tRight - popupSize.Width + Shadow : tLeft - Shadow;

        double visibleHeight = popupSize.Height - (2 * Shadow);
        double availableBelow = rootHeight - (tBottom + Gap) - Edge;
        double availableAbove = tTop - Gap - Edge;
        bool below = availableBelow >= visibleHeight || availableBelow >= availableAbove;
        double desiredY = below
            ? tBottom + Gap - Shadow
            : tTop - Gap - popupSize.Height + Shadow;

        double minX = Edge;
        double maxX = rootWidth - Edge - popupSize.Width;
        double x = maxX >= minX ? Math.Clamp(desiredX, minX, maxX) : minX;

        double minY = Edge;
        double maxY = rootHeight - Edge - popupSize.Height;
        double y = maxY >= minY ? Math.Clamp(desiredY, minY, maxY) : minY;

        return
        [
            new CustomPopupPlacement(new Point(x - tLeft, y - tTop), PopupPrimaryAxis.Vertical),
        ];
    }
}
