using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DiscordRPC;
using MultiCustomRP.App.Services;
using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Validation;

namespace MultiCustomRP.App.ViewModels;

/// <summary>
/// Editable view of one activity. Writes directly to its <see cref="ActivitySlot"/>
/// and exposes localized validation through INotifyDataErrorInfo.
/// </summary>
public sealed class ActivityItemViewModel : ObservableObject, INotifyDataErrorInfo
{
    private const string DatePartFormat = "yyyy-MM-dd";
    private const string TimePartFormat = "HH:mm";
    public const string CustomStartTimeField = "CustomTimestampTime";
    public const string CustomEndTimeField = "CustomTimestampEndTime";
    private static readonly DateTime UnsetDate = new(1969, 1, 1);

    private readonly MainViewModel _owner;
    private readonly Dictionary<string, List<string>> _errors = new(StringComparer.Ordinal);
    private readonly HashSet<string> _deferredSingleCharFields = new(StringComparer.Ordinal);

    private bool _isConnected;
    private bool _isConnecting;
    private bool _isDragging;
    private string _customStartDateText = "";
    private string _customStartTimeText = "";
    private string _customEndDateText = "";
    private string _customEndTimeText = "";
    private string _customStartDateError = "";
    private string _customStartTimeError = "";
    private string _customEndDateError = "";
    private string _customEndTimeError = "";
    private bool _showCustomDateErrors = true;
    private string _timestampText = "";
    private DateTime _connectedAtUtc;
    private DateTime _presenceUpdatedAtUtc;
    private ImageSource? _previewLargeImage;
    private ImageSource? _previewSmallImage;
    private string _previewLargeImageUrl = "\u0000";
    private string _previewSmallImageUrl = "\u0000";
    private IReadOnlyList<BitmapSource>? _largeFrames;
    private IReadOnlyList<TimeSpan>? _largeDelays;
    private int _largeFrameIndex;
    private DispatcherTimer? _largeTimer;
    private bool _isLoadingLargePreview;
    private bool _isLoadingSmallPreview;
    private IReadOnlyList<BitmapSource>? _smallFrames;
    private IReadOnlyList<TimeSpan>? _smallDelays;
    private int _smallFrameIndex;
    private DispatcherTimer? _smallTimer;

    public ActivityItemViewModel(ActivitySlot slot, MainViewModel owner)
    {
        Slot = slot;
        _owner = owner;
        (_customStartDateText, _customStartTimeText) = FormatDatePartsOrEmpty(slot.CustomTimestamp);
        (_customEndDateText, _customEndTimeText) = FormatDatePartsOrEmpty(slot.CustomTimestampEnd);
        _connectedAtUtc = owner.StartedAtUtc;
        _presenceUpdatedAtUtc = owner.StartedAtUtc;
        RefreshPreviewImages();
    }

    public ActivitySlot Slot { get; }

    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    // ------------------------------------------------------------------ editable fields

    public string Label
    {
        get => Slot.Label;
        set { value ??= ""; if (Slot.Label == value) return; Slot.Label = value; Changed(nameof(Label)); }
    }

    public bool Enabled
    {
        get => Slot.Enabled;
        set
        {
            if (Slot.Enabled == value) return;
            if (!_owner.TrySetEnabled(this, value))
            {
                // Toggle refused (chart rules); re-notify so the switch snaps back.
                OnPropertyChanged();
                return;
            }
            Changed(nameof(Enabled));
        }
    }

    public string ApplicationId
    {
        get => Slot.ApplicationId;
        set { value ??= ""; if (Slot.ApplicationId == value) return; Slot.ApplicationId = value; Changed(nameof(ApplicationId)); }
    }

    public int Type
    {
        get => Slot.Type;
        set { if (Slot.Type == value) return; Slot.Type = value; Changed(nameof(Type)); }
    }

    public int Display
    {
        get => Slot.Display;
        set { if (Slot.Display == value) return; Slot.Display = value; Changed(nameof(Display)); }
    }

    public string Name
    {
        get => Slot.Name;
        set { value ??= ""; if (Slot.Name == value) return; Slot.Name = value; Changed(nameof(Name)); }
    }

    public string Details
    {
        get => Slot.Details;
        set { value ??= ""; if (Slot.Details == value) return; Slot.Details = value; Changed(nameof(Details)); }
    }

    public string DetailsUrl
    {
        get => Slot.DetailsUrl;
        set { value ??= ""; if (Slot.DetailsUrl == value) return; Slot.DetailsUrl = value; Changed(nameof(DetailsUrl)); }
    }

    public string State
    {
        get => Slot.State;
        set { value ??= ""; if (Slot.State == value) return; Slot.State = value; Changed(nameof(State)); }
    }

    public string StateUrl
    {
        get => Slot.StateUrl;
        set { value ??= ""; if (Slot.StateUrl == value) return; Slot.StateUrl = value; Changed(nameof(StateUrl)); }
    }

    public int PartySize
    {
        get => Slot.PartySize;
        set { if (Slot.PartySize == value) return; Slot.PartySize = value; Changed(nameof(PartySize)); }
    }

    public int PartyMax
    {
        get => Slot.PartyMax;
        set { if (Slot.PartyMax == value) return; Slot.PartyMax = value; Changed(nameof(PartyMax)); }
    }

    public int Timestamps
    {
        get => Slot.Timestamps;
        set
        {
            if (Slot.Timestamps == value) return;
            Slot.Timestamps = value;
            if (value == (int)ActivityTimestampType.Custom && Slot.CustomTimestamp.Year < 1970)
            {
                // An unset date is 1969-01-01, which Discord rejects. Start from now.
                FillCustomStartNow();
                OnPropertyChanged(nameof(CustomStartDateText));
                OnPropertyChanged(nameof(CustomStartTimeText));
            }
            Changed(nameof(Timestamps));
        }
    }

    public bool CustomTimestampEndEnabled
    {
        get => Slot.CustomTimestampEndEnabled;
        set
        {
            if (Slot.CustomTimestampEndEnabled == value) return;
            Slot.CustomTimestampEndEnabled = value;
            if (value && Slot.CustomTimestampEnd.Year < 1970)
            {
                DateTime start = Slot.CustomTimestamp.Year < 1970
                    ? DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified)
                    : Slot.CustomTimestamp;
                Slot.CustomTimestampEnd = start.AddHours(1);
                (_customEndDateText, _customEndTimeText) = FormatDatePartsOrEmpty(Slot.CustomTimestampEnd);
                OnPropertyChanged(nameof(CustomEndDateText));
                OnPropertyChanged(nameof(CustomEndTimeText));
            }
            Changed(nameof(CustomTimestampEndEnabled));
        }
    }

    public string CustomStartDateText
    {
        get => _customStartDateText;
        set
        {
            string raw = value ?? "";
            string formatted = FormatDatePartInput(raw);
            if (_customStartDateText == formatted)
            {
                // Snap back to the formatted value when the user types a letter or symbol.
                if (raw != formatted)
                    OnPropertyChanged();
                return;
            }

            _customStartDateText = formatted;
            _showCustomDateErrors = false;
            OnPropertyChanged();
            UpdateCustomStart();
        }
    }

    public string CustomStartTimeText
    {
        get => _customStartTimeText;
        set
        {
            string raw = value ?? "";
            string formatted = FormatTimeInput(raw);
            if (_customStartTimeText == formatted)
            {
                if (raw != formatted)
                    OnPropertyChanged();
                return;
            }

            _customStartTimeText = formatted;
            _showCustomDateErrors = false;
            OnPropertyChanged();
            UpdateCustomStart();
        }
    }

    public string CustomEndDateText
    {
        get => _customEndDateText;
        set
        {
            string raw = value ?? "";
            string formatted = FormatDatePartInput(raw);
            if (_customEndDateText == formatted)
            {
                if (raw != formatted)
                    OnPropertyChanged();
                return;
            }

            _customEndDateText = formatted;
            _showCustomDateErrors = false;
            OnPropertyChanged();
            UpdateCustomEnd();
        }
    }

    public string CustomEndTimeText
    {
        get => _customEndTimeText;
        set
        {
            string raw = value ?? "";
            string formatted = FormatTimeInput(raw);
            if (_customEndTimeText == formatted)
            {
                if (raw != formatted)
                    OnPropertyChanged();
                return;
            }

            _customEndTimeText = formatted;
            _showCustomDateErrors = false;
            OnPropertyChanged();
            UpdateCustomEnd();
        }
    }

    private void UpdateCustomStart()
    {
        _customStartDateError = DatePartError(_customStartDateText);
        _customStartTimeError = TimePartError(_customStartTimeText);
        if (_customStartDateError.Length == 0 && _customStartTimeError.Length == 0 &&
            TryParseDatePart(_customStartDateText, out DateTime date) &&
            TryParseTimePart(_customStartTimeText, out TimeSpan time))
        {
            Slot.CustomTimestamp = DateTime.SpecifyKind(date.Date + time, DateTimeKind.Unspecified);
        }
        Changed(nameof(CustomStartDateText));
    }

    private void UpdateCustomEnd()
    {
        _customEndDateError = DatePartError(_customEndDateText);
        _customEndTimeError = TimePartError(_customEndTimeText);
        if (_customEndDateError.Length == 0 && _customEndTimeError.Length == 0 &&
            TryParseDatePart(_customEndDateText, out DateTime date) &&
            TryParseTimePart(_customEndTimeText, out TimeSpan time))
        {
            Slot.CustomTimestampEnd = DateTime.SpecifyKind(date.Date + time, DateTimeKind.Unspecified);
        }
        Changed(nameof(CustomEndDateText));
    }

    private static string DatePartError(string text) =>
        text.Length == 0
            ? Loc.Get("Validation.required")
            : TryParseDatePart(text, out _) ? "" : Loc.Get("Validation.invalid_date");

    private static string TimePartError(string text) =>
        text.Length == 0
            ? Loc.Get("Validation.required")
            : TryParseTimePart(text, out _) ? "" : Loc.Get("Validation.invalid_time");

    public string LargeImageKey
    {
        get => Slot.LargeImageKey;
        set { value ??= ""; if (Slot.LargeImageKey == value) return; Slot.LargeImageKey = value; Changed(nameof(LargeImageKey)); }
    }

    public string LargeImageText
    {
        get => Slot.LargeImageText;
        set { value ??= ""; if (Slot.LargeImageText == value) return; Slot.LargeImageText = value; Changed(nameof(LargeImageText)); }
    }

    public string LargeImageUrl
    {
        get => Slot.LargeImageUrl;
        set { value ??= ""; if (Slot.LargeImageUrl == value) return; Slot.LargeImageUrl = value; Changed(nameof(LargeImageUrl)); }
    }

    public string SmallImageKey
    {
        get => Slot.SmallImageKey;
        set { value ??= ""; if (Slot.SmallImageKey == value) return; Slot.SmallImageKey = value; Changed(nameof(SmallImageKey)); }
    }

    public string SmallImageText
    {
        get => Slot.SmallImageText;
        set { value ??= ""; if (Slot.SmallImageText == value) return; Slot.SmallImageText = value; Changed(nameof(SmallImageText)); }
    }

    public string SmallImageUrl
    {
        get => Slot.SmallImageUrl;
        set { value ??= ""; if (Slot.SmallImageUrl == value) return; Slot.SmallImageUrl = value; Changed(nameof(SmallImageUrl)); }
    }

    public string Button1Text
    {
        get => Slot.Button1Text;
        set { value ??= ""; if (Slot.Button1Text == value) return; Slot.Button1Text = value; Changed(nameof(Button1Text)); }
    }

    public string Button1Url
    {
        get => Slot.Button1Url;
        set { value ??= ""; if (Slot.Button1Url == value) return; Slot.Button1Url = value; Changed(nameof(Button1Url)); }
    }

    public string Button2Text
    {
        get => Slot.Button2Text;
        set { value ??= ""; if (Slot.Button2Text == value) return; Slot.Button2Text = value; Changed(nameof(Button2Text)); }
    }

    public string Button2Url
    {
        get => Slot.Button2Url;
        set { value ??= ""; if (Slot.Button2Url == value) return; Slot.Button2Url = value; Changed(nameof(Button2Url)); }
    }

    // ------------------------------------------------------------------ mock connection state

    public bool IsConnected
    {
        get => _isConnected;
        set { if (_isConnected == value) return; _isConnected = value; OnPropertyChanged(); }
    }

    public bool IsConnecting
    {
        get => _isConnecting;
        set { if (_isConnecting == value) return; _isConnecting = value; OnPropertyChanged(); }
    }

    public bool IsDragging
    {
        get => _isDragging;
        set { if (_isDragging == value) return; _isDragging = value; OnPropertyChanged(); }
    }

    public DateTime ConnectedAtUtc { get => _connectedAtUtc; set => _connectedAtUtc = value; }
    public DateTime PresenceUpdatedAtUtc { get => _presenceUpdatedAtUtc; set => _presenceUpdatedAtUtc = value; }

    // ------------------------------------------------------------------ preview (computed)

    private string KindName => (ActivityType)Slot.Type switch
    {
        ActivityType.Playing => "Playing",
        ActivityType.Listening => "Listening",
        ActivityType.Watching => "Watching",
        ActivityType.Competing => "Competing",
        _ => "",
    };

    public string TypeName => KindName.Length == 0 ? "" : Loc.Get("Type." + KindName);

    public Wpf.Ui.Controls.SymbolRegular TypeSymbol => (ActivityType)Slot.Type switch
    {
        ActivityType.Playing => Wpf.Ui.Controls.SymbolRegular.Games24,
        ActivityType.Listening => Wpf.Ui.Controls.SymbolRegular.Headphones24,
        ActivityType.Watching => Wpf.Ui.Controls.SymbolRegular.Eye24,
        ActivityType.Competing => Wpf.Ui.Controls.SymbolRegular.Trophy24,
        _ => Wpf.Ui.Controls.SymbolRegular.Circle24,
    };
    public string PreviewVerb => KindName.Length == 0 ? "" : Loc.Get("Preview.Verb." + KindName);

    /// <summary>Icon Discord shows next to the timer for this activity type.</summary>
    public Wpf.Ui.Controls.SymbolRegular PreviewTimerSymbol => (ActivityType)Slot.Type switch
    {
        ActivityType.Playing => Wpf.Ui.Controls.SymbolRegular.Games24,
        ActivityType.Listening => Wpf.Ui.Controls.SymbolRegular.MusicNote224,
        ActivityType.Watching => Wpf.Ui.Controls.SymbolRegular.PlayCircle24,
        ActivityType.Competing => Wpf.Ui.Controls.SymbolRegular.Games24,
        _ => Wpf.Ui.Controls.SymbolRegular.Circle24,
    };
    public bool IsPlaying => Slot.Type == (int)ActivityType.Playing;
    public bool IsCustomTimestamp => Slot.Timestamps == (int)ActivityTimestampType.Custom;

    private static bool IsRejectedSingleChar(string? value) => (value ?? "").Trim().Length == 1;

    public string PreviewName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Slot.Name) && !IsRejectedSingleChar(Slot.Name)) return Slot.Name.Trim();
            if (!string.IsNullOrWhiteSpace(Slot.Label) && !IsRejectedSingleChar(Slot.Label)) return Slot.Label.Trim();
            return Loc.Get("Preview.Empty");
        }
    }

    public string PreviewInitial
    {
        get
        {
            string name = PreviewName;
            return name.Length == 0 ? "?" : char.ToUpperInvariant(name[0]).ToString();
        }
    }

    public string PreviewDetails => IsRejectedSingleChar(Slot.Details) ? "" : (Slot.Details ?? "").Trim();
    public string PreviewState => IsRejectedSingleChar(Slot.State) ? "" : (Slot.State ?? "").Trim();

    public string PreviewSmallInitial =>
        string.IsNullOrWhiteSpace(Slot.SmallImageText) || IsRejectedSingleChar(Slot.SmallImageText)
            ? ""
            : Slot.SmallImageText.Trim()[0].ToString();

    /// <summary>Green letter tile shows only while the small badge has no loaded image.</summary>
    public bool ShowSmallInitial => _previewSmallImage is null && PreviewSmallInitial.Length > 0;

    /// <summary>Image shown in the preview large tile when the large image key is a URL; null keeps the letter placeholder.</summary>
    public ImageSource? PreviewLargeImage => _previewLargeImage;

    /// <summary>Image shown in the preview small badge when the small image key is a URL; null keeps the letter placeholder.</summary>
    public ImageSource? PreviewSmallImage => _previewSmallImage;

    /// <summary>True while the large image URL is downloading or decoding.</summary>
    public bool IsLoadingLargePreview => _isLoadingLargePreview;

    /// <summary>True while the small image URL is downloading or decoding.</summary>
    public bool IsLoadingSmallPreview => _isLoadingSmallPreview;

    public bool HasSmallImage =>
        !string.IsNullOrWhiteSpace(Slot.SmallImageKey) || PreviewSmallInitial.Length > 0;

    /// <summary>Shows the letter tile only for a non-URL asset key that has no loaded image yet.</summary>
    public bool ShowPreviewPlaceholder
    {
        get
        {
            string key = (Slot.LargeImageKey ?? "").Trim();
            return key.Length > 0 && _previewLargeImage is null && !PreviewImageLoader.IsImageUrl(key);
        }
    }

    /// <summary>Small image badge sits on the large image, so it hides on an empty tile.</summary>
    public bool ShowSmallBadge => HasSmallImage && (_previewLargeImage is not null || ShowPreviewPlaceholder);

    public bool ShowParty => IsPlaying && Slot.PartySize > 0 && Slot.PartyMax > 0;
    public string PartyText => Loc.Format("Preview.PartyFormat", "{0} of {1}", Slot.PartySize, Slot.PartyMax);

    public bool ShowButton1 => !string.IsNullOrWhiteSpace(Slot.Button1Text) && !string.IsNullOrWhiteSpace(Slot.Button1Url) && !IsRejectedSingleChar(Slot.Button1Text);
    public bool ShowButton2 => !string.IsNullOrWhiteSpace(Slot.Button2Text) && !string.IsNullOrWhiteSpace(Slot.Button2Url) && !IsRejectedSingleChar(Slot.Button2Text);
    public string PreviewButton1Text => IsRejectedSingleChar(Slot.Button1Text) ? "" : (Slot.Button1Text ?? "").Trim();
    public string PreviewButton2Text => IsRejectedSingleChar(Slot.Button2Text) ? "" : (Slot.Button2Text ?? "").Trim();

    public string TimestampText
    {
        get => _timestampText;
        private set
        {
            if (_timestampText == value) return;
            _timestampText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasTimestamp));
        }
    }

    public bool HasTimestamp => _timestampText.Length > 0;

    public void UpdateTimestamp(DateTime utcNow, DateTime localNow)
    {
        string text = "";
        switch (Slot.TimestampType)
        {
            case ActivityTimestampType.SinceLastConnection:
                text = FormatDuration(utcNow - _connectedAtUtc);
                break;
            case ActivityTimestampType.SinceStartup:
                text = FormatDuration(utcNow - _owner.StartedAtUtc);
                break;
            case ActivityTimestampType.SincePresenceUpdate:
                text = FormatDuration(utcNow - _presenceUpdatedAtUtc);
                break;
            case ActivityTimestampType.LocalTime:
                text = localNow.ToString("HH:mm", CultureInfo.InvariantCulture);
                break;
            case ActivityTimestampType.Custom:
                DateTime start = Slot.CustomTimestamp;
                if (start.Year < 1970)
                    break;
                if (Slot.CustomTimestampEndEnabled)
                {
                    if (Slot.CustomTimestampEnd.Year < 1970 || Slot.CustomTimestampEnd <= start)
                        break;
                    text = FormatDuration(Slot.CustomTimestampEnd - localNow);
                }
                else if (start <= localNow)
                    text = FormatDuration(localNow - start);
                else
                    text = FormatDuration(start - localNow);
                break;
        }

        TimestampText = text;
    }

    private static string FormatDuration(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        int totalHours = (int)span.TotalHours;
        return totalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{totalHours}:{span.Minutes:00}:{span.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{span.Minutes:00}:{span.Seconds:00}");
    }

    private static string FormatDatePart(DateTime value) => value.ToString(DatePartFormat, CultureInfo.InvariantCulture);

    private static string FormatTimePart(DateTime value) => value.ToString(TimePartFormat, CultureInfo.InvariantCulture);

    private static (string Date, string Time) FormatDatePartsOrEmpty(DateTime value) =>
        value == UnsetDate ? ("", "") : (FormatDatePart(value), FormatTimePart(value));

    /// <summary>Keeps only digits and adds [-] so the date always keeps the shape yyyy-MM-dd.</summary>
    private static string FormatDatePartInput(string input)
    {
        var digits = new StringBuilder(8);
        foreach (char c in input)
        {
            if (char.IsAsciiDigit(c) && digits.Length < 8)
                digits.Append(c);
        }

        if (digits.Length == 0)
            return "";

        var text = new StringBuilder(10);
        for (int i = 0; i < digits.Length; i++)
        {
            if (i == 4 || i == 6) text.Append('-');
            text.Append(digits[i]);
        }

        return text.ToString();
    }

    /// <summary>Keeps only digits and adds [:] so the time always keeps the shape HH:mm.</summary>
    private static string FormatTimeInput(string input)
    {
        var digits = new StringBuilder(4);
        foreach (char c in input)
        {
            if (char.IsAsciiDigit(c) && digits.Length < 4)
                digits.Append(c);
        }

        if (digits.Length == 0)
            return "";

        var text = new StringBuilder(5);
        for (int i = 0; i < digits.Length; i++)
        {
            if (i == 2) text.Append(':');
            text.Append(digits[i]);
        }

        return text.ToString();
    }

    private static bool TryParseDatePart(string text, out DateTime value) =>
        DateTime.TryParseExact(text, DatePartFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);

    private static bool TryParseTimePart(string text, out TimeSpan value)
    {
        if (DateTime.TryParseExact(text, TimePartFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
        {
            value = parsed.TimeOfDay;
            return true;
        }
        value = default;
        return false;
    }

    // ------------------------------------------------------------------ validation

    public bool HasErrors => _errors.Count > 0;

    public IEnumerable GetErrors(string? propertyName) =>
        propertyName is not null && _errors.TryGetValue(propertyName, out List<string>? list)
            ? list
            : Array.Empty<string>();

    public void Validate()
    {
        var newErrors = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        void Add(string field, string message)
        {
            if (!newErrors.TryGetValue(field, out List<string>? list))
                newErrors[field] = list = [];
            if (!list.Contains(message))
                list.Add(message);
        }

        // Enabled activities also show the connect rules: a missing Application ID,
        // a missing activity type, or an empty activity turns the field red at once.
        foreach (ValidationIssue issue in SlotValidator.Validate(Slot, connectRequirements: Slot.Enabled))
        {
            // Hide the single-character error until focus leaves the field being edited.
            if (issue.Code == ValidationCodes.SingleCharacter && _deferredSingleCharFields.Contains(issue.Field))
                continue;
            Add(issue.Field, Loc.ForIssue(issue));
        }

        if (_showCustomDateErrors)
        {
            if (_customStartDateError.Length > 0)
                Add(nameof(Slot.CustomTimestamp), _customStartDateError);
            if (_customStartTimeError.Length > 0)
                Add(CustomStartTimeField, _customStartTimeError);
            if (Slot.CustomTimestampEndEnabled)
            {
                if (_customEndDateError.Length > 0)
                    Add(nameof(Slot.CustomTimestampEnd), _customEndDateError);
                if (_customEndTimeError.Length > 0)
                    Add(CustomEndTimeField, _customEndTimeError);
            }
        }

        if (Slot.Enabled)
        {
            foreach (ValidationIssue issue in ActivityChartValidator.CanEnable(Slot, _owner.Slots, RpcMode.Multi))
            {
                string field = issue.Code switch
                {
                    ValidationCodes.MultiplePlaying => nameof(Slot.Type),
                    ValidationCodes.MaxEnabled => "Slots",
                    ValidationCodes.DuplicateName => nameof(Slot.Name),
                    _ => nameof(Slot.ApplicationId),
                };
                Add(field, Loc.ForIssue(issue));
            }
        }

        var keys = new HashSet<string>(_errors.Keys, StringComparer.Ordinal);
        foreach (string key in newErrors.Keys) keys.Add(key);

        bool changed = false;
        foreach (string key in keys)
        {
            _errors.TryGetValue(key, out List<string>? oldList);
            newErrors.TryGetValue(key, out List<string>? newList);

            bool same = (oldList is null && newList is null) ||
                        (oldList is not null && newList is not null && oldList.SequenceEqual(newList));
            if (same) continue;

            if (newList is null)
                _errors.Remove(key);
            else
                _errors[key] = newList;

            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(key));
            changed = true;
        }

        if (changed)
            OnPropertyChanged(nameof(HasErrors));
    }

    /// <summary>Returns the first invalid custom date text, so Connect and Update wait for a valid date.</summary>
    public ValidationIssue? CustomDateIssue()
    {
        if (Slot.TimestampType != ActivityTimestampType.Custom)
            return null;
        if (_customStartDateError.Length > 0 || _customStartTimeError.Length > 0)
            return new(nameof(Slot.CustomTimestamp), ValidationCodes.InvalidDate,
                _customStartDateError.Length > 0 ? _customStartDateError : _customStartTimeError);
        if (Slot.CustomTimestampEndEnabled && (_customEndDateError.Length > 0 || _customEndTimeError.Length > 0))
            return new(nameof(Slot.CustomTimestampEnd), ValidationCodes.InvalidDate,
                _customEndDateError.Length > 0 ? _customEndDateError : _customEndTimeError);
        return null;
    }

    /// <summary>Fills the Start date and time fields with the current local time.</summary>
    public void SetCustomStartNow()
    {
        FillCustomStartNow();
        _showCustomDateErrors = true;
        OnPropertyChanged(nameof(CustomStartDateText));
        OnPropertyChanged(nameof(CustomStartTimeText));
        Changed(nameof(CustomStartDateText));
    }

    /// <summary>Fills the End date and time fields with the current local time.</summary>
    public void SetCustomEndNow()
    {
        FillCustomEndNow();
        _showCustomDateErrors = true;
        OnPropertyChanged(nameof(CustomEndDateText));
        OnPropertyChanged(nameof(CustomEndTimeText));
        Changed(nameof(CustomEndDateText));
    }

    private void FillCustomStartNow()
    {
        DateTime now = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);
        Slot.CustomTimestamp = now;
        _customStartDateText = FormatDatePart(now);
        _customStartTimeText = FormatTimePart(now);
        _customStartDateError = "";
        _customStartTimeError = "";
    }

    private void FillCustomEndNow()
    {
        DateTime now = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified);
        Slot.CustomTimestampEnd = now;
        _customEndDateText = FormatDatePart(now);
        _customEndTimeText = FormatTimePart(now);
        _customEndDateError = "";
        _customEndTimeError = "";
    }

    /// <summary>Focus left a date field: show its error now and keep the typed value.</summary>
    public void NormalizeCustomDateTexts()
    {
        if (_showCustomDateErrors)
            return;

        _showCustomDateErrors = true;
        Validate();
    }

    // ------------------------------------------------------------------ notifications

    private void Changed(string propertyName)
    {
        // The field is still being typed in; single-character errors wait for focus loss.
        _deferredSingleCharFields.Add(propertyName);
        OnPropertyChanged(propertyName);
        RefreshComputed();
        _owner.OnActivityEdited(this);
    }

    /// <summary>Focus left a field: allow its single-character error to show now.</summary>
    public void EndFieldEdit(string fieldName)
    {
        bool changed = _deferredSingleCharFields.Remove(fieldName);
        if (fieldName is nameof(Slot.CustomTimestamp) or nameof(Slot.CustomTimestampEnd)
            or CustomStartTimeField or CustomEndTimeField)
        {
            _showCustomDateErrors = true;
            changed = true;
        }
        if (changed)
            Validate();
    }

    public void RefreshComputed()
    {
        OnPropertyChanged(nameof(TypeName));
        OnPropertyChanged(nameof(TypeSymbol));
        OnPropertyChanged(nameof(PreviewVerb));
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(IsCustomTimestamp));
        OnPropertyChanged(nameof(PreviewName));
        OnPropertyChanged(nameof(PreviewInitial));
        OnPropertyChanged(nameof(PreviewDetails));
        OnPropertyChanged(nameof(PreviewState));
        OnPropertyChanged(nameof(PreviewSmallInitial));
        OnPropertyChanged(nameof(ShowSmallInitial));
        OnPropertyChanged(nameof(HasSmallImage));
        OnPropertyChanged(nameof(ShowPreviewPlaceholder));
        OnPropertyChanged(nameof(ShowSmallBadge));
        OnPropertyChanged(nameof(ShowParty));
        OnPropertyChanged(nameof(PartyText));
        OnPropertyChanged(nameof(ShowButton1));
        OnPropertyChanged(nameof(ShowButton2));
        OnPropertyChanged(nameof(PreviewButton1Text));
        OnPropertyChanged(nameof(PreviewButton2Text));
        RefreshPreviewImages();
    }

    private void RefreshPreviewImages()
    {
        string largeUrl = (Slot.LargeImageKey ?? "").Trim();
        if (!string.Equals(largeUrl, _previewLargeImageUrl, StringComparison.Ordinal))
        {
            _previewLargeImageUrl = largeUrl;
            _ = LoadPreviewImageAsync(largeUrl, large: true);
        }

        string smallUrl = (Slot.SmallImageKey ?? "").Trim();
        if (!string.Equals(smallUrl, _previewSmallImageUrl, StringComparison.Ordinal))
        {
            _previewSmallImageUrl = smallUrl;
            _ = LoadPreviewImageAsync(smallUrl, large: false);
        }
    }

    private async Task LoadPreviewImageAsync(string url, bool large)
    {
        PreviewImage? image = null;
        bool isImageUrl = PreviewImageLoader.IsImageUrl(url);
        if (isImageUrl && PreviewImageLoader.TryGetCached(url, out byte[]? cached) && cached is not null)
        {
            int cachedWidth = large ? 144 : 52;
            var cacheDispatcher = System.Windows.Application.Current?.Dispatcher;
            image = cacheDispatcher is not null && !cacheDispatcher.CheckAccess()
                ? await cacheDispatcher.InvokeAsync(() => PreviewImageLoader.Decode(cached, cachedWidth))
                : PreviewImageLoader.Decode(cached, cachedWidth);
        }
        else if (isImageUrl)
        {
            SetPreviewLoading(url, large, true);
            for (int attempt = 0; attempt < 2 && image is null; attempt++)
            {
                if (attempt > 0)
                {
                    await Task.Delay(1500).ConfigureAwait(false);
                    if (!string.Equals(((large ? Slot.LargeImageKey : Slot.SmallImageKey) ?? "").Trim(), url, StringComparison.Ordinal))
                        return;
                }

                byte[]? bytes = await PreviewImageLoader.DownloadAsync(url).ConfigureAwait(false);
                if (bytes is null) continue;

                int pixelWidth = large ? 144 : 52;
                var dispatcher = System.Windows.Application.Current?.Dispatcher;
                image = dispatcher is not null && !dispatcher.CheckAccess()
                    ? await dispatcher.InvokeAsync(() => PreviewImageLoader.Decode(bytes, pixelWidth))
                    : PreviewImageLoader.Decode(bytes, pixelWidth);
                break;
            }
        }

        var appDispatcher = System.Windows.Application.Current?.Dispatcher;
        if (appDispatcher is not null && !appDispatcher.CheckAccess())
        {
            appDispatcher.Invoke(() => ApplyPreviewImage(url, large, image));
            return;
        }

        ApplyPreviewImage(url, large, image);
    }

    /// <summary>Shows a picked local file at once while its upload runs in the background.</summary>
    public async Task ShowLocalPreviewAsync(byte[] bytes, bool large)
    {
        int pixelWidth = large ? 144 : 52;
        PreviewImage? image = await Task.Run(() => PreviewImageLoader.Decode(bytes, pixelWidth));
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            await dispatcher.InvokeAsync(() => ApplyPreviewFrames(large, image));
        else
            ApplyPreviewFrames(large, image);
    }

    /// <summary>Puts the saved key's image back after a failed upload.</summary>
    public void RestorePreviewFromKey(bool large)
    {
        string url = ((large ? Slot.LargeImageKey : Slot.SmallImageKey) ?? "").Trim();
        _ = LoadPreviewImageAsync(url, large);
    }

    private void SetPreviewLoading(string url, bool large, bool loading)
    {
        if (!string.Equals(((large ? Slot.LargeImageKey : Slot.SmallImageKey) ?? "").Trim(), url, StringComparison.Ordinal))
            return;

        if (large)
        {
            if (_isLoadingLargePreview == loading) return;
            _isLoadingLargePreview = loading;
            OnPropertyChanged(nameof(IsLoadingLargePreview));
        }
        else
        {
            if (_isLoadingSmallPreview == loading) return;
            _isLoadingSmallPreview = loading;
            OnPropertyChanged(nameof(IsLoadingSmallPreview));
        }
    }

    private void ApplyPreviewImage(string url, bool large, PreviewImage? image)
    {
        if (!string.Equals(((large ? Slot.LargeImageKey : Slot.SmallImageKey) ?? "").Trim(), url, StringComparison.Ordinal))
            return;

        SetPreviewLoading(url, large, false);
        ApplyPreviewFrames(large, image);
    }

    private void ApplyPreviewFrames(bool large, PreviewImage? image)
    {
        if (large)
        {
            _largeTimer?.Stop();
            _largeFrames = image?.Frames;
            _largeDelays = image?.Delays;
            _largeFrameIndex = 0;
            SetPreviewFrame(large: true);
            if (image is { IsAnimated: true })
            {
                _largeTimer = CreateFrameTimer(advance: () =>
                {
                    if (_largeFrames is null || _largeDelays is null) return;
                    _largeFrameIndex = (_largeFrameIndex + 1) % _largeFrames.Count;
                    SetPreviewFrame(large: true);
                    _largeTimer!.Interval = _largeDelays[_largeFrameIndex];
                });
                _largeTimer.Interval = _largeDelays![0];
                _largeTimer.Start();
            }
            else
            {
                _largeTimer = null;
            }
        }
        else
        {
            _smallTimer?.Stop();
            _smallFrames = image?.Frames;
            _smallDelays = image?.Delays;
            _smallFrameIndex = 0;
            SetPreviewFrame(large: false);
            if (image is { IsAnimated: true })
            {
                _smallTimer = CreateFrameTimer(advance: () =>
                {
                    if (_smallFrames is null || _smallDelays is null) return;
                    _smallFrameIndex = (_smallFrameIndex + 1) % _smallFrames.Count;
                    SetPreviewFrame(large: false);
                    _smallTimer!.Interval = _smallDelays[_smallFrameIndex];
                });
                _smallTimer.Interval = _smallDelays![0];
                _smallTimer.Start();
            }
            else
            {
                _smallTimer = null;
            }
        }
    }

    private DispatcherTimer CreateFrameTimer(Action advance)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Render);
        timer.Tick += (_, _) =>
        {
            if (!_owner.Activities.Contains(this))
            {
                timer.Stop();
                return;
            }

            advance();
        };
        return timer;
    }

    private void SetPreviewFrame(bool large)
    {
        if (large)
        {
            ImageSource? image = _largeFrames is { Count: > 0 } frames ? frames[_largeFrameIndex] : null;
            if (ReferenceEquals(_previewLargeImage, image)) return;
            _previewLargeImage = image;
            OnPropertyChanged(nameof(PreviewLargeImage));
            OnPropertyChanged(nameof(ShowPreviewPlaceholder));
            OnPropertyChanged(nameof(ShowSmallBadge));
        }
        else
        {
            ImageSource? image = _smallFrames is { Count: > 0 } frames ? frames[_smallFrameIndex] : null;
            if (ReferenceEquals(_previewSmallImage, image)) return;
            _previewSmallImage = image;
            OnPropertyChanged(nameof(PreviewSmallImage));
            OnPropertyChanged(nameof(ShowSmallInitial));
        }
    }

    public void RefreshLocalization()
    {
        RefreshComputed();
        UpdateTimestamp(DateTime.UtcNow, DateTime.Now);
        Validate();
    }
}
