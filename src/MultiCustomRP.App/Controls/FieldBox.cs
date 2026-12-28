using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace MultiCustomRP.App.Controls;

public enum FieldCounterKind
{
    None,
    Characters,
    Bytes,
}

/// <summary>
/// Labeled text field with placeholder, character or UTF-8 byte counter, and an
/// inline error line fed by the data item's INotifyDataErrorInfo.
/// </summary>
[TemplatePart(Name = PartTextBox, Type = typeof(TextBox))]
public sealed class FieldBox : Control
{
    public const string PartTextBox = "PART_TextBox";

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(FieldBox), new PropertyMetadata(""));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(FieldBox),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnCounterChanged));

    public static readonly DependencyProperty PlaceholderProperty =
        DependencyProperty.Register(nameof(Placeholder), typeof(string), typeof(FieldBox), new PropertyMetadata(""));

    public static readonly DependencyProperty MaxLengthProperty =
        DependencyProperty.Register(nameof(MaxLength), typeof(int), typeof(FieldBox), new PropertyMetadata(0, OnCounterChanged));

    public static readonly DependencyProperty CounterKindProperty =
        DependencyProperty.Register(nameof(CounterKind), typeof(FieldCounterKind), typeof(FieldBox),
            new PropertyMetadata(FieldCounterKind.None, OnCounterChanged));

    public static readonly DependencyProperty IsLtrProperty =
        DependencyProperty.Register(nameof(IsLtr), typeof(bool), typeof(FieldBox), new PropertyMetadata(false));

    public static readonly DependencyProperty IsMultilineProperty =
        DependencyProperty.Register(nameof(IsMultiline), typeof(bool), typeof(FieldBox), new PropertyMetadata(false));

    public static readonly DependencyProperty IsReadOnlyProperty =
        DependencyProperty.Register(nameof(IsReadOnly), typeof(bool), typeof(FieldBox), new PropertyMetadata(false));

    public static readonly DependencyProperty FieldNameProperty =
        DependencyProperty.Register(nameof(FieldName), typeof(string), typeof(FieldBox), new PropertyMetadata("", OnFieldChanged));


    private static readonly DependencyPropertyKey ErrorTextPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(ErrorText), typeof(string), typeof(FieldBox), new PropertyMetadata(""));
    public static readonly DependencyProperty ErrorTextProperty = ErrorTextPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey HasErrorPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(HasError), typeof(bool), typeof(FieldBox), new PropertyMetadata(false));
    public static readonly DependencyProperty HasErrorProperty = HasErrorPropertyKey.DependencyProperty;

    private static readonly DependencyPropertyKey CounterTextPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(CounterText), typeof(string), typeof(FieldBox), new PropertyMetadata(""));
    public static readonly DependencyProperty CounterTextProperty = CounterTextPropertyKey.DependencyProperty;

    private INotifyDataErrorInfo? _errorSource;
    private TextBox? _textBox;
    private FrameworkElement? _placeholder;

    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string Placeholder { get => (string)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
    public int MaxLength { get => (int)GetValue(MaxLengthProperty); set => SetValue(MaxLengthProperty, value); }
    public FieldCounterKind CounterKind { get => (FieldCounterKind)GetValue(CounterKindProperty); set => SetValue(CounterKindProperty, value); }
    public bool IsLtr { get => (bool)GetValue(IsLtrProperty); set => SetValue(IsLtrProperty, value); }
    public bool IsMultiline { get => (bool)GetValue(IsMultilineProperty); set => SetValue(IsMultilineProperty, value); }
    public bool IsReadOnly { get => (bool)GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    public string FieldName { get => (string)GetValue(FieldNameProperty); set => SetValue(FieldNameProperty, value); }
    public string ErrorText => (string)GetValue(ErrorTextProperty);
    public bool HasError => (bool)GetValue(HasErrorProperty);
    public string CounterText => (string)GetValue(CounterTextProperty);

    public FieldBox()
    {
        Loaded += (_, _) =>
        {
            AttachErrorSource(DataContext as INotifyDataErrorInfo);
            RefreshError();
            UpdateCounter();
        };
        Unloaded += (_, _) => AttachErrorSource(null);
        DataContextChanged += (_, e) =>
        {
            AttachErrorSource(e.NewValue as INotifyDataErrorInfo);
            RefreshError();
        };
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _textBox = GetTemplateChild(PartTextBox) as TextBox;
        _placeholder = GetTemplateChild("PlaceholderText") as FrameworkElement;
        ApplyDirection();
        RefreshError();
        UpdateCounter();
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (e.Property == TextProperty)
        {
            UpdateContentDirection();
            UpdateVisualState();
        }
        else if (e.Property == ErrorTextProperty)
        {
            UpdateVisualState();
        }

        if (e.Property == IsLtrProperty || e.Property == FlowDirectionProperty)
            ApplyDirection();
    }

    private void ApplyDirection()
    {
        // LTR fields (IDs, URLs, dates) keep left-to-right text even in Arabic UI.
        // Use a local value so an inherited direction change (language switch) cannot override it.
        if (IsLtr)
        {
            if (_textBox is not null)
                _textBox.FlowDirection = FlowDirection.LeftToRight;
            if (_placeholder is not null)
                _placeholder.FlowDirection = FlowDirection.LeftToRight;
            return;
        }

        _placeholder?.ClearValue(FlowDirectionProperty);
        UpdateContentDirection();
    }

    /// <summary>Behaves like dir="auto": direction follows the first strong character typed.</summary>
    private void UpdateContentDirection()
    {
        if (_textBox is null)
            return;

        if (IsLtr)
        {
            if (_textBox.FlowDirection != FlowDirection.LeftToRight)
                _textBox.FlowDirection = FlowDirection.LeftToRight;
            return;
        }

        FlowDirection? detected = DetectDirection(Text);
        if (detected is null)
        {
            if (_textBox.ReadLocalValue(FlowDirectionProperty) != DependencyProperty.UnsetValue)
                _textBox.ClearValue(FlowDirectionProperty);
        }
        else if (_textBox.ReadLocalValue(FlowDirectionProperty) is not FlowDirection local || local != detected.Value)
        {
            // Always keep a local value while text has a direction. The inherited value
            // can be stale here (for example right after a language switch), so comparing
            // with the current FlowDirection would skip the assignment.
            _textBox.FlowDirection = detected.Value;
        }
    }

    private static FlowDirection? DetectDirection(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return null;

        foreach (char c in text)
        {
            if (char.IsWhiteSpace(c) || char.IsDigit(c))
                continue;
            if (IsRightToLeftLetter(c))
                return FlowDirection.RightToLeft;
            if (char.IsLetter(c))
                return FlowDirection.LeftToRight;
        }

        return null;
    }

    private static bool IsRightToLeftLetter(char c) =>
        (c >= '\u0590' && c <= '\u08FF') ||
        (c >= '\uFB1D' && c <= '\uFDFF') ||
        (c >= '\uFE70' && c <= '\uFEFF');

    private static void OnCounterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FieldBox box)
        {
            box.UpdateCounter();
            box.UpdateVisualState();
        }
    }

    private static void OnFieldChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FieldBox box)
            box.RefreshError();
    }

    private void AttachErrorSource(INotifyDataErrorInfo? source)
    {
        if (ReferenceEquals(_errorSource, source))
            return;

        if (_errorSource is not null)
            _errorSource.ErrorsChanged -= OnErrorsChanged;

        _errorSource = source;

        if (_errorSource is not null)
            _errorSource.ErrorsChanged += OnErrorsChanged;
    }

    private void OnErrorsChanged(object? sender, DataErrorsChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(FieldName) ||
            string.IsNullOrEmpty(e.PropertyName) ||
            string.Equals(e.PropertyName, FieldName, StringComparison.Ordinal))
        {
            RefreshError();
        }
    }

    private void RefreshError()
    {
        string error = "";
        if (_errorSource is not null && !string.IsNullOrEmpty(FieldName))
        {
            foreach (object? item in _errorSource.GetErrors(FieldName))
            {
                string? text = item?.ToString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    error = text!;
                    break;
                }
            }
        }

        SetValue(ErrorTextPropertyKey, error);
        SetValue(HasErrorPropertyKey, error.Length > 0);
        UpdateVisualState();
    }

    private void UpdateCounter()
    {
        string text = CounterKind == FieldCounterKind.None || MaxLength <= 0
            ? ""
            : string.Create(CultureInfo.InvariantCulture,
                $"{Measure(Text)} / {MaxLength}");

        SetValue(CounterTextPropertyKey, text);
    }

    private int Measure(string? text)
    {
        text ??= "";
        return CounterKind == FieldCounterKind.Bytes ? Encoding.UTF8.GetByteCount(text) : text.Length;
    }

    private void UpdateVisualState()
    {
        // The template uses template bindings for HasError / ErrorText / CounterText,
        // so no extra code is needed here. Kept as a hook for future states.
    }
}
