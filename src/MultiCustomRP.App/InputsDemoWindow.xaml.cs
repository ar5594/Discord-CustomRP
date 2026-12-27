using System.Collections;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MultiCustomRP.App.Controls;

namespace MultiCustomRP.App;

public partial class InputsDemoWindow : Wpf.Ui.Controls.FluentWindow
{
    private sealed record DemoOption(string Name);
    private sealed class DemoErrorSource : INotifyDataErrorInfo
    {
        public bool HasErrors => true;
        public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;
        public IEnumerable GetErrors(string? propertyName) =>
            propertyName == "demo" ? new[] { "قيمة غير صحيحة" } : Array.Empty<string>();
    }

    private enum DemoFieldKind
    {
        Text,
        Number,
        Search,
        Password,
        DateTime,
        TextArea,
        Dropdown,
    }

    private enum DemoFieldState
    {
        Normal,
        Hover,
        Focus,
        Error,
        ErrorFocus,
        Disabled,
        ReadOnly,
    }

    private static readonly DemoOption[] Options =
    {
        new("الخيار الأول"),
        new("الخيار الثاني"),
        new("الخيار الثالث"),
    };

    private readonly DemoErrorSource _errorSource = new();
    private bool _dark = true;

    public InputsDemoWindow()
    {
        InitializeComponent();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        App.CurrentApp?.ApplyTheme(_dark);
        UpdateThemeButton();

        InteractiveCombo.ItemsSource = Options;
        InteractiveCombo.SelectedIndex = 0;

        BuildGallery();
    }

    private void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        _dark = !_dark;
        App.CurrentApp?.ApplyTheme(_dark);
        UpdateThemeButton();
    }

    private void UpdateThemeButton() =>
        ThemeButton.Content = _dark ? "الوضع الفاتح" : "الوضع الداكن";

    private void DirectionButton_Click(object sender, RoutedEventArgs e)
    {
        ContentRoot.FlowDirection = ContentRoot.FlowDirection == FlowDirection.RightToLeft
            ? FlowDirection.LeftToRight
            : FlowDirection.RightToLeft;
    }

    private void BuildGallery()
    {
        GalleryHost.Children.Clear();
        GalleryHost.ColumnDefinitions.Clear();
        GalleryHost.RowDefinitions.Clear();

        GalleryHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
        foreach (DemoFieldState _ in Enum.GetValues<DemoFieldState>())
            GalleryHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });

        GalleryHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (DemoFieldKind _ in Enum.GetValues<DemoFieldKind>())
            GalleryHost.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        string[] stateTitles =
        {
            "عادي", "مرور الماوس", "تحديد", "خطأ", "خطأ + تحديد", "معطل", "قراءة فقط",
        };
        for (int c = 0; c < stateTitles.Length; c++)
        {
            var title = new TextBlock
            {
                Text = stateTitles[c],
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                Margin = new Thickness(2, 0, 12, 10),
            };
            Grid.SetRow(title, 0);
            Grid.SetColumn(title, c + 1);
            GalleryHost.Children.Add(title);
        }

        string[] fieldTitles =
        {
            "نص", "أرقام", "بحث", "كلمة المرور", "تاريخ ووقت", "نص متعدد", "قائمة منسدلة",
        };

        DemoFieldKind[] kinds = Enum.GetValues<DemoFieldKind>();
        DemoFieldState[] states = Enum.GetValues<DemoFieldState>();

        for (int r = 0; r < kinds.Length; r++)
        {
            var rowTitle = new TextBlock
            {
                Text = fieldTitles[r],
                FontSize = 12.5,
                Foreground = (Brush)FindResource("TextSecondaryBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 12, 12),
            };
            Grid.SetRow(rowTitle, r + 1);
            Grid.SetColumn(rowTitle, 0);
            GalleryHost.Children.Add(rowTitle);

            for (int c = 0; c < states.Length; c++)
            {
                FrameworkElement cell = CreateField(kinds[r], states[c]);
                cell.Margin = new Thickness(0, 0, 14, 12);
                cell.HorizontalAlignment = HorizontalAlignment.Left;
                cell.VerticalAlignment = VerticalAlignment.Top;
                Grid.SetRow(cell, r + 1);
                Grid.SetColumn(cell, c + 1);
                GalleryHost.Children.Add(cell);
            }
        }
    }

    private FrameworkElement CreateField(DemoFieldKind kind, DemoFieldState state)
    {
        const double width = 160;

        if (kind == DemoFieldKind.Dropdown && state == DemoFieldState.ReadOnly)
        {
            // WPF ComboBox has no read-only mode; show the same read-only visual on a field.
            return CreateFieldBox("الخيار الأول", state, width, isMultiline: false);
        }

        switch (kind)
        {
            case DemoFieldKind.Text:
                return CreateTextBox("نص تجريبي", state, width);
            case DemoFieldKind.Number:
                return CreateTextBox("12345", state, width, center: true);
            case DemoFieldKind.Search:
                return CreateTextBox("بحث...", state, width);
            case DemoFieldKind.Password:
                return CreatePassword(state, width);
            case DemoFieldKind.DateTime:
                return CreateFieldBox("2026-12-27 21:30", state, width, isMultiline: false, ltr: true);
            case DemoFieldKind.TextArea:
                return CreateFieldBox("السطر الأول\nالسطر الثاني", state, width, isMultiline: true);
            case DemoFieldKind.Dropdown:
                return CreateComboBox(state, width);
            default:
                return new Border { Width = width, Height = 36 };
        }
    }

    private TextBox CreateTextBox(string text, DemoFieldState state, double width, bool center = false)
    {
        var box = new TextBox
        {
            Style = (Style)FindResource("InputTextBoxStyle"),
            Width = width,
            Text = text,
            TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
        };

        if (state == DemoFieldState.ReadOnly)
            box.IsReadOnly = true;
        if (state == DemoFieldState.Disabled)
            box.IsEnabled = false;

        ApplySimulatedState(box, state);
        return box;
    }

    private FrameworkElement CreatePassword(DemoFieldState state, double width)
    {
        if (state == DemoFieldState.ReadOnly)
            return CreateTextBox("••••••••", state, width);

        var box = new PasswordBox
        {
            Style = (Style)FindResource("InputPasswordBoxStyle"),
            Width = width,
            Password = "Pass1234",
        };

        if (state == DemoFieldState.Disabled)
            box.IsEnabled = false;

        ApplySimulatedState(box, state);
        return box;
    }

    private FieldBox CreateFieldBox(string text, DemoFieldState state, double width, bool isMultiline, bool ltr = false)
    {
        var box = new FieldBox
        {
            Width = width,
            Label = "",
            Text = text,
            IsMultiline = isMultiline,
            IsLtr = ltr,
            Margin = new Thickness(0),
        };

        if (state == DemoFieldState.ReadOnly)
            box.IsReadOnly = true;
        if (state == DemoFieldState.Disabled)
            box.IsEnabled = false;

        if (state is DemoFieldState.Error or DemoFieldState.ErrorFocus)
        {
            box.DataContext = _errorSource;
            box.FieldName = "demo";
        }

        ApplySimulatedState(box, state);
        return box;
    }

    private ComboBox CreateComboBox(DemoFieldState state, double width)
    {
        var combo = new ComboBox
        {
            Style = (Style)FindResource("InputComboBoxStyle"),
            Width = width,
            ItemsSource = Options,
            SelectedIndex = 0,
        };

        if (state == DemoFieldState.Disabled)
            combo.IsEnabled = false;

        ApplySimulatedState(combo, state);
        return combo;
    }

    private static void ApplySimulatedState(DependencyObject element, DemoFieldState state)
    {
        if (state == DemoFieldState.Hover)
            InputState.SetVisualState(element, InputVisualState.Hover);
        else if (state == DemoFieldState.Focus)
            InputState.SetVisualState(element, InputVisualState.Focus);
        else if (state == DemoFieldState.Error)
            InputState.SetVisualState(element, InputVisualState.Error);
        else if (state == DemoFieldState.ErrorFocus)
            InputState.SetVisualState(element, InputVisualState.ErrorFocus);
    }
}
