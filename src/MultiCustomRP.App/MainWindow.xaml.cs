using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MultiCustomRP.App.Controls;
using MultiCustomRP.App.Services;
using MultiCustomRP.App.ViewModels;
using UiToggleSwitch = Wpf.Ui.Controls.ToggleSwitch;
using WinForms = System.Windows.Forms;

namespace MultiCustomRP.App;

public partial class MainWindow : Wpf.Ui.Controls.FluentWindow
{
    private const double PreviewCollapseWidth = 1240;

    private readonly MainViewModel _vm;
    private DispatcherTimer? _tickTimer;
    private bool _initialized;
    private bool _pulsing;
    private WinForms.NotifyIcon? _trayIcon;
    private WinForms.ToolStripMenuItem? _trayOpenItem;
    private WinForms.ToolStripMenuItem? _trayReconnectItem;
    private WinForms.ToolStripMenuItem? _trayDisconnectItem;
    private WinForms.ToolStripMenuItem? _trayExitItem;
    private bool _exitRequested;

    private Point _dragStartPoint;
    private ActivityItemViewModel? _dragCandidate;
    private ListBoxItem? _dropTargetContainer;
    private InsertPosition _dropPosition = InsertPosition.None;

    private bool _dragging;
    private ActivityItemViewModel? _dragItem;
    private ListBoxItem? _dragSourceContainer;
    private Point _dragPointerOffset;
    private double _dragGhostX;
    private double _dragListTop;
    private double _dragListBottom;
    private double _dragGhostHeight;

    public MainWindow()
    {
        InitializeComponent();

        _vm = new MainViewModel();
        DataContext = _vm;
        _vm.PropertyChanged += Vm_PropertyChanged;

        ContentRoot.FlowDirection = _vm.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        // Catch focus loss even when an inner control marks the event as handled.
        ContentRoot.AddHandler(UIElement.LostFocusEvent, new RoutedEventHandler(ContentRoot_LostFocus), true);
    }

    // ------------------------------------------------------------------ lifecycle

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _initialized = true;

        App.CurrentApp?.ApplyTheme(_vm.IsDark);
        App.CurrentApp?.ApplyLanguage(_vm.Language);
        // The view model is built before the saved language is applied, so refresh its texts here.
        _vm.RefreshLocalization();

        UpdateStatusVisual();
        UpdatePulse();
        InitializeTray();

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += (_, _) => _vm.Tick();
        _tickTimer.Start();
        _vm.Tick();
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        // The X button hides the window; the app and the presence keep running in the tray.
        if (_exitRequested) return;
        e.Cancel = true;
        Hide();
    }

    private void Window_Closed(object? sender, EventArgs e)
    {
        _tickTimer?.Stop();
        _vm.PropertyChanged -= Vm_PropertyChanged;
        _vm.Shutdown();

        if (_trayIcon is not null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }
    }

    // ------------------------------------------------------------------ tray icon

    private void InitializeTray()
    {
        var menu = new WinForms.ContextMenuStrip
        {
            Renderer = new WinForms.ToolStripProfessionalRenderer(new TrayMenuColors()),
            ShowImageMargin = false,
            BackColor = TrayMenuColors.Background,
            ForeColor = TrayMenuColors.Text,
            Padding = new WinForms.Padding(4),
        };
        menu.Opening += (_, _) => UpdateTrayMenuState();

        _trayOpenItem = CreateTrayItem(() => ShowFromTray());
        _trayReconnectItem = CreateTrayItem(ReconnectFromTray);
        _trayDisconnectItem = CreateTrayItem(DisconnectFromTray);
        _trayExitItem = CreateTrayItem(ExitFromTray);

        menu.Items.Add(_trayOpenItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_trayReconnectItem);
        menu.Items.Add(_trayDisconnectItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_trayExitItem);

        System.Drawing.Icon icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)
            ?? System.Drawing.SystemIcons.Application;
        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = icon,
            Text = "Multi-CustomRP",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _trayIcon.DoubleClick += (_, _) => ShowFromTray();
        UpdateTrayTexts();
        UpdateTrayMenuState();
    }

    private static WinForms.ToolStripMenuItem CreateTrayItem(Action onClick)
    {
        var item = new WinForms.ToolStripMenuItem
        {
            ForeColor = TrayMenuColors.Text,
            Padding = new WinForms.Padding(0, 4, 0, 4),
        };
        item.Click += (_, _) => onClick();
        return item;
    }

    private void UpdateTrayTexts()
    {
        if (_trayOpenItem is not null) _trayOpenItem.Text = Loc.Get("Tray.Open", "Open");
        if (_trayReconnectItem is not null) _trayReconnectItem.Text = Loc.Get("Tray.Reconnect", "Reconnect");
        if (_trayDisconnectItem is not null) _trayDisconnectItem.Text = Loc.Get("Tray.Disconnect", "Disconnect");
        if (_trayExitItem is not null) _trayExitItem.Text = Loc.Get("Tray.Exit", "Quit");
    }

    private void UpdateTrayMenuState()
    {
        if (_trayReconnectItem is not null) _trayReconnectItem.Enabled = !_vm.IsBusy;
        if (_trayDisconnectItem is not null) _trayDisconnectItem.Enabled = !_vm.IsBusy && _vm.IsAnyConnected;
    }

    private async void ReconnectFromTray()
    {
        if (_vm.IsBusy) return;
        await _vm.DisconnectAllCommand.ExecuteAsync(null);
        await _vm.ConnectAllCommand.ExecuteAsync(null);
        UpdateTrayMenuState();
    }

    private async void DisconnectFromTray()
    {
        if (_vm.IsBusy) return;
        await _vm.DisconnectAllCommand.ExecuteAsync(null);
        UpdateTrayMenuState();
    }

    private void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitFromTray()
    {
        _exitRequested = true;
        Close();
    }

    private void Window_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (PreviewColumn is null) return;

        bool showPreview = ActualWidth >= PreviewCollapseWidth;
        double target = showPreview ? 320 : 0;
        if (Math.Abs(PreviewColumn.Width.Value - target) < 0.5) return;

        PreviewColumn.Width = new GridLength(target);
        PreviewCardHost.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
    }

    // ------------------------------------------------------------------ view model events

    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.CurrentPage):
                ShowPage(_vm.CurrentPage, animate: _initialized && !_vm.ReduceMotion);
                break;

            case nameof(MainViewModel.SelectedActivity):
                AnimatePreviewSwitch();
                break;

            case nameof(MainViewModel.IsConnecting):
                UpdatePulse();
                UpdateStatusVisual();
                break;

            case nameof(MainViewModel.ConnectedCount):
            case nameof(MainViewModel.IsAnyConnected):
            case nameof(MainViewModel.IsDark):
                UpdateStatusVisual();
                UpdateTrayMenuState();
                break;

            case nameof(MainViewModel.IsBusy):
                UpdateTrayMenuState();
                break;

            case nameof(MainViewModel.ReduceMotion):
                UpdatePulse();
                break;

            case nameof(MainViewModel.Language):
                ContentRoot.FlowDirection = _vm.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                UpdateTrayTexts();
                FadeForLanguageChange();
                break;
        }
    }

    // ------------------------------------------------------------------ quick controls

    private void ThemeButton_Click(object sender, RoutedEventArgs e) => _vm.IsDark = !_vm.IsDark;

    private double _languageIconAngle;

    private void LanguageButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.ToggleLanguage();
        AnimateLanguageGlobe();
    }

    private void AnimateLanguageGlobe()
    {
        if (_vm.ReduceMotion)
        {
            LanguageGlobeRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            LanguageGlobeRotate.Angle = 0;
            _languageIconAngle = 0;
            return;
        }

        double from = _languageIconAngle;
        _languageIconAngle += 180;
        var spin = new DoubleAnimation(from, _languageIconAngle, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.HoldEnd,
        };
        LanguageGlobeRotate.BeginAnimation(RotateTransform.AngleProperty, spin);
    }

    private void MotionButton_Click(object sender, RoutedEventArgs e) => _vm.ReduceMotion = !_vm.ReduceMotion;

    private void SettingsButton_Click(object sender, RoutedEventArgs e) =>
        _vm.CurrentPage = _vm.CurrentPage == 0 ? 1 : 0;

    private void ProfileLinkButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string url } || !Uri.TryCreate(url, UriKind.Absolute, out _))
            return;

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url)
            {
                UseShellExecute = true,
            });
        }
        catch
        {
        }
    }

    // ------------------------------------------------------------------ navigation

    private void ShowPage(int page, bool animate)
    {
        FrameworkElement show = page == 0 ? ActivitiesPage : SettingsPage;
        FrameworkElement hide = page == 0 ? SettingsPage : ActivitiesPage;

        hide.Visibility = Visibility.Collapsed;
        show.Visibility = Visibility.Visible;

        var transform = show.RenderTransform as TranslateTransform;
        // WPF mirrors RenderTransform in RTL, so the same local offset slides in from the right in Arabic.
        const double offset = -16;

        if (!animate || _vm.ReduceMotion)
        {
            show.BeginAnimation(OpacityProperty, null);
            transform?.BeginAnimation(TranslateTransform.XProperty, null);
            show.Opacity = 1;
            if (transform is not null) transform.X = 0;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(220);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        show.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
        transform?.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(offset, 0, duration) { EasingFunction = ease });
    }

    private void AnimatePreviewSwitch()
    {
        if (!_initialized || _vm.ReduceMotion)
        {
            PreviewBody.BeginAnimation(OpacityProperty, null);
            PreviewBody.Opacity = 1;
            return;
        }

        PreviewBody.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200)));
    }

    // ------------------------------------------------------------------ status indicator + pulse

    private void UpdateStatusVisual()
    {
        Brush brush = (Application.Current.TryFindResource(
            _vm.IsConnecting ? "WarningBrush" : _vm.IsAnyConnected ? "SuccessBrush" : "TextTertiaryBrush") as Brush) ?? Brushes.Gray;
        StatusDot.Fill = brush;
    }

    private void UpdatePulse()
    {
        bool run = _vm.IsConnecting && !_vm.ReduceMotion;

        if (run && !_pulsing)
        {
            _pulsing = true;
            var duration = TimeSpan.FromMilliseconds(1800);
            var easeOut = new SineEase { EasingMode = EasingMode.EaseOut };
            var easeIn = new SineEase { EasingMode = EasingMode.EaseIn };

            // The ring fades in and out while it grows, so each loop ends at opacity 0
            // and restarts without a visible jump.
            var ringOpacity = new DoubleAnimationUsingKeyFrames
            {
                Duration = duration,
                RepeatBehavior = RepeatBehavior.Forever,
            };
            ringOpacity.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            ringOpacity.KeyFrames.Add(new EasingDoubleKeyFrame(0.85, KeyTime.FromPercent(0.22)) { EasingFunction = easeOut });
            ringOpacity.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1)) { EasingFunction = easeIn });
            StatusRing.BeginAnimation(OpacityProperty, ringOpacity);

            var scaleX = CreateRingScaleAnimation(duration, easeOut);
            var scaleY = CreateRingScaleAnimation(duration, easeOut);
            StatusRingScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
            StatusRingScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);

            // Breathe the dot gently while connecting.
            var breathe = new DoubleAnimation(1, 0.55, TimeSpan.FromMilliseconds(900))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            };
            StatusDot.BeginAnimation(OpacityProperty, breathe);
        }
        else if (!run && _pulsing)
        {
            _pulsing = false;
            StatusRing.BeginAnimation(OpacityProperty, null);
            StatusRingScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            StatusRingScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            StatusDot.BeginAnimation(OpacityProperty, null);
            StatusRing.Opacity = 0;
            StatusDot.Opacity = 1;
        }
    }

    private static DoubleAnimationUsingKeyFrames CreateRingScaleAnimation(TimeSpan duration, IEasingFunction ease)
    {
        var scale = new DoubleAnimationUsingKeyFrames
        {
            Duration = duration,
            RepeatBehavior = RepeatBehavior.Forever,
        };
        scale.KeyFrames.Add(new LinearDoubleKeyFrame(0.45, KeyTime.FromPercent(0)));
        scale.KeyFrames.Add(new EasingDoubleKeyFrame(1.55, KeyTime.FromPercent(1)) { EasingFunction = ease });
        return scale;
    }

    // ------------------------------------------------------------------ list actions

    private void DelayBox_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        foreach (char c in e.Text)
        {
            if (c < '0' || c > '9')
            {
                e.Handled = true;
                return;
            }
        }
    }

    private void DelayBox_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(typeof(string)))
        {
            e.CancelCommand();
            return;
        }

        string text = (string)e.DataObject.GetData(typeof(string)) ?? "";
        if (text.Length == 0)
        {
            e.CancelCommand();
            return;
        }

        foreach (char c in text)
        {
            if (c < '0' || c > '9')
            {
                e.CancelCommand();
                return;
            }
        }
    }

    private void DelayBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox box)
            box.SelectAll();
    }

    private void AddActivity_Click(object sender, RoutedEventArgs e)
    {
        ActivityItemViewModel item = _vm.AddActivity();
        ActivitiesList.ScrollIntoView(item);
        Dispatcher.BeginInvoke(new Action(() => AnimateAppear(item)), DispatcherPriority.Loaded);
    }

    private void DuplicateActivity_Click(object sender, RoutedEventArgs e)
    {
        ActivityItemViewModel? item = _vm.DuplicateActivity(_vm.SelectedActivity);
        if (item is null) return;
        ActivitiesList.ScrollIntoView(item);
        Dispatcher.BeginInvoke(new Action(() => AnimateAppear(item)), DispatcherPriority.Loaded);
    }

    private async void DeleteActivity_Click(object sender, RoutedEventArgs e)
    {
        var selected = ActivitiesList.SelectedItems.Cast<ActivityItemViewModel>().ToList();
        if (selected.Count == 0 && _vm.SelectedActivity is not null)
            selected.Add(_vm.SelectedActivity);
        if (selected.Count == 0) return;

        var animated = new List<FrameworkElement>();

        if (!_vm.ReduceMotion)
        {
            var tasks = new List<Task>();
            foreach (ActivityItemViewModel item in selected)
            {
                if (ActivitiesList.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement fe && fe.IsVisible)
                {
                    var tcs = new TaskCompletionSource();
                    var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180))
                    {
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
                    };
                    fade.Completed += (_, _) => tcs.TrySetResult();
                    fe.BeginAnimation(OpacityProperty, fade);
                    animated.Add(fe);
                    tasks.Add(tcs.Task);
                }
            }

            if (tasks.Count > 0)
                await Task.WhenAny(Task.WhenAll(tasks), Task.Delay(400));
        }

        foreach (FrameworkElement fe in animated)
        {
            fe.BeginAnimation(OpacityProperty, null);
            fe.Opacity = 1;
        }

        _vm.RemoveActivities(selected);
    }

    private void AnimateAppear(ActivityItemViewModel item)
    {
        if (ActivitiesList.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement fe)
            return;

        fe.ApplyTemplate();
        if (_vm.ReduceMotion || !fe.IsVisible)
            return;

        double target = fe.ActualHeight;
        if (target <= 0)
            return;

        var duration = TimeSpan.FromMilliseconds(220);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        fe.ClipToBounds = true;
        fe.Height = 0;
        fe.Opacity = 0;
        // WPF mirrors RenderTransform in RTL, so the same local offset slides in from the right in Arabic.
        var translate = new TranslateTransform(-16, 0);
        fe.RenderTransform = translate;

        var heightAnim = new DoubleAnimation(0, target, duration) { EasingFunction = ease };
        heightAnim.Completed += (_, _) =>
        {
            fe.BeginAnimation(HeightProperty, null);
            fe.Height = double.NaN;
            fe.ClipToBounds = false;
            fe.RenderTransform = Transform.Identity;
        };

        fe.BeginAnimation(HeightProperty, heightAnim);
        fe.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
        translate.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(-16, 0, duration) { EasingFunction = ease });
    }

    private void FadeForLanguageChange()
    {
        if (!_initialized || _vm.ReduceMotion)
        {
            ContentRoot.BeginAnimation(OpacityProperty, null);
            ContentRoot.Opacity = 1;
            return;
        }

        ContentRoot.BeginAnimation(OpacityProperty,
            new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            });
    }

    private void CustomStartNow_Click(object sender, RoutedEventArgs e) =>
        _vm.SelectedActivity?.SetCustomStartNow();

    private void CustomEndNow_Click(object sender, RoutedEventArgs e) =>
        _vm.SelectedActivity?.SetCustomEndNow();

    private void ContentRoot_LostFocus(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not TextBox source)
            return;

        if (source is FrameworkElement { DataContext: ActivityItemViewModel item })
            item.NormalizeCustomDateTexts();

        if (FindAncestor<FieldBox>(source) is { } box && !string.IsNullOrEmpty(box.FieldName))
            _vm.SelectedActivity?.EndFieldEdit(box.FieldName);
    }

    // ------------------------------------------------------------------ drag reorder (pointer follow + lift)

    private void ActivitiesList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragCandidate = null;

        if (_dragging || e.OriginalSource is not DependencyObject source)
            return;

        ListBoxItem? container = FindAncestor<ListBoxItem>(source);
        if (container is null)
            return;

        // Do not start a drag from the enable switch or from buttons.
        if (FindAncestor<UiToggleSwitch>(source, typeof(ListBoxItem)) is not null)
            return;
        if (FindAncestor<ButtonBase>(source, typeof(ListBoxItem)) is not null)
            return;

        _dragCandidate = container.DataContext as ActivityItemViewModel;
        _dragStartPoint = e.GetPosition(null);
    }

    private void ActivitiesList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _dragCandidate = null;
            return;
        }

        if (_dragging)
        {
            MoveGhost(e);
            UpdateDropTarget(e);
            e.Handled = true;
            return;
        }

        if (_dragCandidate is null)
            return;

        Point position = e.GetPosition(null);
        if (Math.Abs(position.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        BeginDrag(e);
    }

    private void ActivitiesList_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _dragCandidate = null;
        if (!_dragging)
            return;

        MoveGhost(e);
        UpdateDropTarget(e);
        EndDrag(commit: true);
        e.Handled = true;
    }

    private void ActivitiesList_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_dragging)
            EndDrag(commit: false);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (TypeCombo.IsDropDownOpen)
            {
                TypeCombo.IsDropDownOpen = false;
                e.Handled = true;
                return;
            }
            if (DisplayCombo.IsDropDownOpen)
            {
                DisplayCombo.IsDropDownOpen = false;
                e.Handled = true;
                return;
            }
        }

        if (e.Key == Key.Escape && _dragging)
        {
            EndDrag(commit: false);
            e.Handled = true;
            return;
        }

        // Extra common redo gesture; Undo/Redo themselves are handled by the native TextBox.
        if (e.Key == Key.Z &&
            Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) &&
            Keyboard.FocusedElement is TextBox textBox &&
            ApplicationCommands.Redo.CanExecute(null, textBox))
        {
            ApplicationCommands.Redo.Execute(null, textBox);
            e.Handled = true;
        }
    }

    private void BeginDrag(MouseEventArgs e)
    {
        ActivityItemViewModel? dragged = _dragCandidate;
        _dragCandidate = null;
        if (dragged is null)
            return;
        if (ActivitiesList.ItemContainerGenerator.ContainerFromItem(dragged) is not ListBoxItem container)
            return;
        if (container.ActualWidth <= 0 || container.ActualHeight <= 0)
            return;

        _dragging = true;
        _dragItem = dragged;
        _dragSourceContainer = container;

        // Offset between the pointer and the physical top-left corner of the card.
        // TranslatePoint(0,0) returns the right edge in RTL, so use the transformed bounds.
        Point pointer = e.GetPosition(RootGrid);
        Rect cardBounds = container.TransformToAncestor(RootGrid)
            .TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
        Point cardTopLeft = new Point(cardBounds.Left, cardBounds.Top);
        _dragPointerOffset = new Point(pointer.X - cardTopLeft.X, pointer.Y - cardTopLeft.Y);
        _dragGhostX = cardTopLeft.X;
        _dragGhostHeight = container.ActualHeight;
        Point listTopLeft = ActivitiesList.TranslatePoint(new Point(0, 0), RootGrid);
        _dragListTop = listTopLeft.Y;
        _dragListBottom = _dragListTop + ActivitiesList.ActualHeight;

        ShowGhost(container);
        dragged.IsDragging = true;
        MoveGhost(e);
        UpdateDropTarget(e);

        ActivitiesList.CaptureMouse();
        e.Handled = true;
    }

    private void ShowGhost(ListBoxItem container)
    {
        double width = container.ActualWidth;
        double height = container.ActualHeight;

        // The floating card reuses the list item template and follows the active direction.
        DragGhost.DataContext = container.DataContext;
        DragGhost.Width = width;
        DragGhost.Height = height;
        DragGhost.FlowDirection = _vm.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        DragGhostContent.ContentTemplate = ActivitiesList.ItemTemplate;
        DragGhostContent.Content = container.DataContext;

        double scale = _vm.ReduceMotion ? 1 : 1.03;
        DragGhostScale.ScaleX = scale;
        DragGhostScale.ScaleY = scale;

        DragGhostPopup.IsOpen = true;
    }

    private void MoveGhost(MouseEventArgs e)
    {
        if (!DragGhostPopup.IsOpen)
            return;

        Point pointer = e.GetPosition(RootGrid);

        // Vertical only: keep the card in its column and inside the activities list.
        double maxTop = Math.Max(_dragListTop, _dragListBottom - _dragGhostHeight);
        double top = Math.Clamp(pointer.Y - _dragPointerOffset.Y, _dragListTop, maxTop);

        DragGhostPopup.HorizontalOffset = _dragGhostX;
        DragGhostPopup.VerticalOffset = top;
    }

    private void UpdateDropTarget(MouseEventArgs e)
    {
        ClearInsertMarks();
        _dropTargetContainer = null;
        _dropPosition = InsertPosition.None;

        Point point = e.GetPosition(ActivitiesList);
        if (point.X < 0 || point.Y < 0 || point.X > ActivitiesList.ActualWidth || point.Y > ActivitiesList.ActualHeight)
            return;

        HitTestResult? hit = VisualTreeHelper.HitTest(ActivitiesList, point);
        if (hit?.VisualHit is not DependencyObject visual)
            return;

        ListBoxItem? container = FindAncestor<ListBoxItem>(visual);
        if (container is null || container.DataContext is not ActivityItemViewModel target)
            return;
        if (ReferenceEquals(container, _dragSourceContainer) || ReferenceEquals(target, _dragItem))
            return;

        Point position = e.GetPosition(container);
        _dropPosition = position.Y < container.ActualHeight / 2 ? InsertPosition.Before : InsertPosition.After;
        _dropTargetContainer = container;
        DragDropHelper.SetInsert(container, _dropPosition);
    }

    private void EndDrag(bool commit)
    {
        if (!_dragging)
            return;

        _dragging = false;
        ActivityItemViewModel? dragged = _dragItem;
        ListBoxItem? source = _dragSourceContainer;
        ActivityItemViewModel? target = _dropTargetContainer?.DataContext as ActivityItemViewModel;
        bool before = _dropPosition != InsertPosition.After;

        _dragItem = null;
        _dragSourceContainer = null;
        _dropTargetContainer = null;
        _dropPosition = InsertPosition.None;

        ClearInsertMarks();
        DragGhostPopup.IsOpen = false;
        DragGhostContent.Content = null;
        DragGhost.DataContext = null;

        if (ActivitiesList.IsMouseCaptured)
            ActivitiesList.ReleaseMouseCapture();

        if (dragged is not null)
            dragged.IsDragging = false;
        if (source is not null)
            source.Opacity = 1;

        if (!commit || dragged is null || target is null || ReferenceEquals(dragged, target))
            return;

        var oldPositions = _vm.ReduceMotion ? null : CaptureItemPositions();
        _vm.MoveActivity(dragged, target, before);
        _vm.SelectedActivity = dragged;
        ActivitiesList.SelectedItem = dragged;

        if (oldPositions is not null)
            PlayFlip(oldPositions);
    }

    // ------------------------------------------------------------------ FLIP reorder animation

    private Dictionary<ActivityItemViewModel, double> CaptureItemPositions()
    {
        var positions = new Dictionary<ActivityItemViewModel, double>();
        foreach (ActivityItemViewModel item in _vm.Activities)
        {
            if (ActivitiesList.ItemContainerGenerator.ContainerFromItem(item) is not ListBoxItem container || !container.IsVisible)
                continue;

            // Measure without a leftover reorder offset.
            container.RenderTransform = Transform.Identity;
            positions[item] = container.TranslatePoint(new Point(0, 0), ActivitiesList).Y;
        }
        return positions;
    }

    private void PlayFlip(Dictionary<ActivityItemViewModel, double> oldPositions)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (_vm.ReduceMotion)
                return;

            var duration = TimeSpan.FromMilliseconds(240);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            foreach (ActivityItemViewModel item in _vm.Activities)
            {
                if (ActivitiesList.ItemContainerGenerator.ContainerFromItem(item) is not ListBoxItem container || !container.IsVisible)
                    continue;
                if (!oldPositions.TryGetValue(item, out double oldY))
                    continue;

                double newY = container.TranslatePoint(new Point(0, 0), ActivitiesList).Y;
                double offset = oldY - newY;
                if (Math.Abs(offset) < 0.5)
                    continue;

                var translate = new TranslateTransform(0, offset);
                container.RenderTransform = translate;

                var animation = new DoubleAnimation(offset, 0, duration) { EasingFunction = ease };
                animation.Completed += (_, _) =>
                {
                    if (ReferenceEquals(container.RenderTransform, translate))
                        container.RenderTransform = Transform.Identity;
                };
                translate.BeginAnimation(TranslateTransform.YProperty, animation);
            }
        }));
    }

    private void ClearInsertMarks()
    {
        foreach (ActivityItemViewModel item in _vm.Activities)
        {
            if (ActivitiesList.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container)
                DragDropHelper.SetInsert(container, InsertPosition.None);
        }
    }

    /// <summary>Dark tray menu colours, close to the Discord card colours.</summary>
    private sealed class TrayMenuColors : WinForms.ProfessionalColorTable
    {
        public static readonly System.Drawing.Color Background = System.Drawing.Color.FromArgb(0x2B, 0x2D, 0x31);
        public static readonly System.Drawing.Color Text = System.Drawing.Color.FromArgb(0xDB, 0xDE, 0xE1);
        private static readonly System.Drawing.Color Hover = System.Drawing.Color.FromArgb(0x40, 0x43, 0x48);
        private static readonly System.Drawing.Color Border = System.Drawing.Color.FromArgb(0x1F, 0x1F, 0x22);

        public override System.Drawing.Color MenuBorder => Border;
        public override System.Drawing.Color MenuItemBorder => Hover;
        public override System.Drawing.Color MenuItemSelected => Hover;
        public override System.Drawing.Color MenuItemSelectedGradientBegin => Hover;
        public override System.Drawing.Color MenuItemSelectedGradientEnd => Hover;
        public override System.Drawing.Color MenuItemPressedGradientBegin => Hover;
        public override System.Drawing.Color MenuItemPressedGradientEnd => Hover;
        public override System.Drawing.Color ToolStripDropDownBackground => Background;
        public override System.Drawing.Color ImageMarginGradientBegin => Background;
        public override System.Drawing.Color ImageMarginGradientMiddle => Background;
        public override System.Drawing.Color ImageMarginGradientEnd => Background;
        public override System.Drawing.Color SeparatorDark => Hover;
        public override System.Drawing.Color SeparatorLight => Hover;
    }

    private static T? FindAncestor<T>(DependencyObject? start, Type? stopAt = null) where T : DependencyObject
    {
        DependencyObject? current = start;
        while (current is not null)
        {
            if (current is T match)
                return match;

            if (stopAt is not null && current.GetType() == stopAt)
                return null;

            DependencyObject? parent = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);

            if (parent is null && current is FrameworkElement fe)
                parent = fe.Parent;

            current = parent;
        }

        return null;
    }
}
