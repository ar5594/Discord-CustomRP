using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace MultiCustomRP.App.Controls;

/// <summary>
/// Winking cat outline loader. Each shape draws itself, holds for a moment,
/// then erases, in a 3 second ease-in-out loop. Change the size with Size.
/// </summary>
public partial class CatLoader : UserControl
{
    private const double CycleSeconds = 3.0;
    private const double DrawEnd = 0.6;
    private const double EraseStart = 0.8;
    private const double StrokeWidth = 12.0;

    public static readonly DependencyProperty SizeProperty =
        DependencyProperty.Register(nameof(Size), typeof(double), typeof(CatLoader),
            new PropertyMetadata(64.0, OnSizeChanged));

    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    private bool _started;

    public CatLoader()
    {
        InitializeComponent();
        Loaded += (_, _) => Start();
        Unloaded += (_, _) => Stop();
    }

    private static void OnSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CatLoader loader)
            loader.ApplySize();
    }

    private void ApplySize()
    {
        double size = Math.Max(0, Size);
        Width = size;
        Height = size;
    }

    private void Start()
    {
        ApplySize();

        if (_started)
            return;

        _started = true;
        Animate(HeadPath);
        Animate(EyePath);
        Animate(WinkPath);
    }

    private void Stop()
    {
        _started = false;
        HeadPath.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        EyePath.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
        WinkPath.BeginAnimation(Shape.StrokeDashOffsetProperty, null);
    }

    private static void Animate(Path path)
    {
        double length = MeasureLength(path.Data);
        if (length <= 0)
            return;

        // Dash units are multiples of the stroke thickness, so the animation
        // looks the same at every Size. One dash plus one equal gap behaves
        // like stroke-dasharray: 100 with pathLength: 100.
        double dash = length / StrokeWidth;
        path.StrokeDashArray = new DoubleCollection { dash, dash };
        path.StrokeDashOffset = dash;

        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromSeconds(CycleSeconds),
            RepeatBehavior = RepeatBehavior.Forever,
        };
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(dash, KeyTime.FromPercent(0)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(DrawEnd),
            new SineEase { EasingMode = EasingMode.EaseInOut }));
        animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(EraseStart)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(-dash, KeyTime.FromPercent(1),
            new SineEase { EasingMode = EasingMode.EaseInOut }));

        path.BeginAnimation(Shape.StrokeDashOffsetProperty, animation);
    }

    private static double MeasureLength(Geometry? geometry)
    {
        if (geometry is null)
            return 0;

        PathGeometry flattened = geometry.GetFlattenedPathGeometry();
        double length = 0;

        foreach (PathFigure figure in flattened.Figures)
        {
            Point current = figure.StartPoint;
            foreach (PathSegment segment in figure.Segments)
            {
                if (segment is not PolyLineSegment poly)
                    continue;

                foreach (Point point in poly.Points)
                {
                    length += (point - current).Length;
                    current = point;
                }
            }

            if (figure.IsClosed && (figure.StartPoint - current).Length > 0.01)
                length += (figure.StartPoint - current).Length;
        }

        return length;
    }
}
