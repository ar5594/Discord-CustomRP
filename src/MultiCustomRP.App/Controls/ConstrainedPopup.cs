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
        if (PlacementTarget is not FrameworkElement target)
            return [new CustomPopupPlacement(new Point(-Shadow, targetSize.Height + Gap - Shadow), PopupPrimaryAxis.Vertical)];

        bool rtl = target.FlowDirection == FlowDirection.RightToLeft;
        var fallback = new CustomPopupPlacement(
            new Point(rtl ? -(Shadow + targetSize.Width - popupSize.Width) : -Shadow,
                      targetSize.Height + Gap - Shadow),
            PopupPrimaryAxis.Vertical);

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

        // In RTL, WPF mirrors the target's local coordinates: TransformToAncestor
        // returns the physical right edge, and custom placement offsets are added
        // to that right edge.
        double originX = targetPos.X;
        double targetLeft = rtl ? originX - targetSize.Width : originX;
        double targetRight = targetLeft + targetSize.Width;
        double targetTop = targetPos.Y;
        double targetBottom = targetTop + targetSize.Height;

        double cardWidth = popupSize.Width;
        double cardHeight = popupSize.Height;

        double desiredCardLeft = rtl ? targetRight - cardWidth : targetLeft;

        double availableBelow = rootHeight - (targetBottom + Gap) - Edge;
        double availableAbove = targetTop - Gap - Edge;
        bool below = availableBelow >= cardHeight || availableBelow >= availableAbove;
        double desiredCardTop = below
            ? targetBottom + Gap
            : targetTop - Gap - cardHeight;

        double minLeft = Edge;
        double maxLeft = rootWidth - Edge - cardWidth;
        double cardLeft = maxLeft >= minLeft ? Math.Clamp(desiredCardLeft, minLeft, maxLeft) : minLeft;

        double minTop = Edge;
        double maxTop = rootHeight - Edge - cardHeight;
        double cardTop = maxTop >= minTop ? Math.Clamp(desiredCardTop, minTop, maxTop) : minTop;

        // The popup root adds a Shadow margin around the card.
        double rootLeft = cardLeft - Shadow;
        double rootTop = cardTop - Shadow;

        return
        [
            new CustomPopupPlacement(new Point(rootLeft - originX, rootTop - targetTop), PopupPrimaryAxis.Vertical),
        ];
    }
}
