using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiscordRPC;
using MultiCustomRP.App.Services;
using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Storage;
using MultiCustomRP.Core.Validation;

namespace MultiCustomRP.App.ViewModels;

/// <summary>
/// Root view model for the UI shell. Connection commands talk to Discord through
/// <see cref="DiscordConnectionService"/>.
/// </summary>
public sealed class MainViewModel : ObservableObject, INotifyDataErrorInfo
{
    private readonly DiscordConnectionService _discord;
    private readonly SlotStore _slotStore;
    private readonly SettingsStore _settingsStore;
    private readonly AppSettings _settings;
    private readonly System.Windows.Threading.DispatcherTimer _saveTimer;
    private int _lastLocalTimeMinute = -1;

    private bool _isDark = true;
    private string _language = "ar";
    private bool _reduceMotion;
    private int _currentPage;
    private ActivityItemViewModel? _selectedActivity;
    private bool _matchOrder;
    private int _matchDelaySeconds = 12;
    private int _connectedCount;
    private int _connectingCount;
    private bool _isBusy;
    private bool _isConnectingBatch;
    private bool _isUploadingLargeImage;
    private bool _isUploadingSmallImage;
    private string _noticeText = "";
    private string _noticeKind = "warning";
    private CancellationTokenSource? _noticeCts;

    public DateTime StartedAtUtc { get; } = DateTime.UtcNow;

    public MainViewModel()
    {
        _discord = new DiscordConnectionService(StartedAtUtc);
        _discord.ConnectionLost += OnDiscordConnectionLost;
        _discord.PresenceRejected += OnDiscordPresenceRejected;

        ConnectCommand = new AsyncRelayCommand(ConnectSelectedAsync, CanConnectSelected);
        DisconnectCommand = new AsyncRelayCommand(DisconnectSelectedAsync, CanDisconnectSelected);
        UpdateCommand = new AsyncRelayCommand(UpdateSelectedAsync, CanUpdateSelected);
        ConnectAllCommand = new AsyncRelayCommand(ConnectAllAsync, CanConnectAll);
        DisconnectAllCommand = new AsyncRelayCommand(DisconnectAllAsync, CanDisconnectAll);
        UpdateAllCommand = new AsyncRelayCommand(UpdateAllAsync, CanUpdateAll);
        UploadLargeImageCommand = new AsyncRelayCommand(() => UploadImageAsync(true), CanUploadImage);
        UploadSmallImageCommand = new AsyncRelayCommand(() => UploadImageAsync(false), CanUploadImage);
        DeleteLargeImageCommand = new RelayCommand(() => DeleteImage(true), CanUploadImage);
        DeleteSmallImageCommand = new RelayCommand(() => DeleteImage(false), CanUploadImage);

        BuildOptions();

        // Auto-save: slots.json and settings.json live in %LOCALAPPDATA%\MultiCustomRP.
        AppPaths paths = AppPaths.Default;
        _slotStore = new SlotStore(paths);
        _settingsStore = new SettingsStore(paths);
        bool hasSavedSettings = _settingsStore.Exists;
        _settings = _settingsStore.Load(out _);
        // First run keeps the app defaults (Arabic, dark theme).
        if (hasSavedSettings)
        {
            _isDark = _settings.DarkMode;
            _language = AppSettings.NormalizeLanguage(_settings.Language);
            _reduceMotion = _settings.ReduceMotion;
            _matchOrder = _settings.MatchDiscordListOrder;
            _matchDelaySeconds = Math.Clamp((int)_settings.MatchListOrderDelaySeconds, 1, 300);
        }

        string selectedSlotId = "";
        if (_slotStore.TryLoad(out SlotConfig? saved, out _) && saved is not null)
        {
            selectedSlotId = saved.SelectedSlotId ?? "";
            foreach (ActivitySlot slot in SlotStore.ToActivitySlots(saved))
                Activities.Add(new ActivityItemViewModel(slot, this));
        }

        _saveTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500),
        };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            SaveNow();
        };

        _selectedActivity = Activities.FirstOrDefault(a => a.Slot.SlotId == selectedSlotId)
            ?? (Activities.Count > 0 ? Activities[0] : null);
        if (_selectedActivity is not null)
            _selectedActivity.ErrorsChanged += SelectedActivity_ErrorsChanged;
        RecomputeCounts();
        foreach (ActivityItemViewModel item in Activities)
            item.Validate();
        OnPropertyChanged(nameof(IsEmptyList));
        OnPropertyChanged(nameof(HasSelection));
        Tick();
    }

    // ------------------------------------------------------------------ collections & options

    public ObservableCollection<ActivityItemViewModel> Activities { get; } = [];

    /// <summary>Snapshot of the underlying slots for chart validation.</summary>
    public IReadOnlyList<ActivitySlot> Slots => Activities.Select(a => a.Slot).ToList();

    public IReadOnlyList<OptionItem> TypeOptions { get; private set; } = [];
    public IReadOnlyList<OptionItem> DisplayOptions { get; private set; } = [];
    public IReadOnlyList<OptionItem> TimestampOptions { get; private set; } = [];

    private void BuildOptions()
    {
        // Collections are created once and their names updated in place on language
        // change, so bound SelectedValue / SelectedItem stay valid.
        TypeOptions =
        [
            new((int)ActivityType.Playing, ""),
            new((int)ActivityType.Listening, ""),
            new((int)ActivityType.Watching, ""),
            new((int)ActivityType.Competing, ""),
        ];

        DisplayOptions =
        [
            new((int)StatusDisplayType.Name, ""),
            new((int)StatusDisplayType.State, ""),
            new((int)StatusDisplayType.Details, ""),
        ];

        TimestampOptions =
        [
            new((int)ActivityTimestampType.SinceLastConnection, ""),
            new((int)ActivityTimestampType.SinceStartup, ""),
            new((int)ActivityTimestampType.SincePresenceUpdate, ""),
            new((int)ActivityTimestampType.LocalTime, ""),
            new((int)ActivityTimestampType.Custom, ""),
        ];

        UpdateOptionNames();
    }

    private void UpdateOptionNames()
    {
        SetOptionName(TypeOptions, (int)ActivityType.Playing, Loc.Get("Type.Playing"));
        SetOptionName(TypeOptions, (int)ActivityType.Listening, Loc.Get("Type.Listening"));
        SetOptionName(TypeOptions, (int)ActivityType.Watching, Loc.Get("Type.Watching"));
        SetOptionName(TypeOptions, (int)ActivityType.Competing, Loc.Get("Type.Competing"));

        SetOptionName(DisplayOptions, (int)StatusDisplayType.Name, Loc.Get("Editor.Display.Name", "Name"));
        SetOptionName(DisplayOptions, (int)StatusDisplayType.State, Loc.Get("Editor.Display.State", "State"));
        SetOptionName(DisplayOptions, (int)StatusDisplayType.Details, Loc.Get("Editor.Display.Details", "Details"));

        SetOptionName(TimestampOptions, (int)ActivityTimestampType.SinceLastConnection, Loc.Get("Editor.Ts.SinceLastConnection"));
        SetOptionName(TimestampOptions, (int)ActivityTimestampType.SinceStartup, Loc.Get("Editor.Ts.SinceStartup"));
        SetOptionName(TimestampOptions, (int)ActivityTimestampType.SincePresenceUpdate, Loc.Get("Editor.Ts.SincePresenceUpdate"));
        SetOptionName(TimestampOptions, (int)ActivityTimestampType.LocalTime, Loc.Get("Editor.Ts.LocalTime"));
        SetOptionName(TimestampOptions, (int)ActivityTimestampType.Custom, Loc.Get("Editor.Ts.Custom"));
    }

    private static void SetOptionName(IReadOnlyList<OptionItem> options, int value, string name)
    {
        foreach (OptionItem option in options)
        {
            if (option.Value == value)
            {
                option.Name = name;
                return;
            }
        }
    }

    // ------------------------------------------------------------------ selection & pages

    public ActivityItemViewModel? SelectedActivity
    {
        get => _selectedActivity;
        set
        {
            if (ReferenceEquals(_selectedActivity, value)) return;
            if (_selectedActivity is not null)
                _selectedActivity.ErrorsChanged -= SelectedActivity_ErrorsChanged;
            _selectedActivity = value;
            if (_selectedActivity is not null)
                _selectedActivity.ErrorsChanged += SelectedActivity_ErrorsChanged;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelection));
            NotifyCommands();
            ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(string.Empty));
            OnPropertyChanged(nameof(HasErrors));
            RequestSave();
        }
    }

    // Forward the selected activity's field errors so FieldBox (DataContext = MainViewModel)
    // can show inline messages.
    public event EventHandler<DataErrorsChangedEventArgs>? ErrorsChanged;

    public bool HasErrors => _selectedActivity?.HasErrors ?? false;

    public IEnumerable GetErrors(string? propertyName) =>
        _selectedActivity?.GetErrors(propertyName) ?? Array.Empty<string>();

    private void SelectedActivity_ErrorsChanged(object? sender, DataErrorsChangedEventArgs e)
    {
        ErrorsChanged?.Invoke(this, new DataErrorsChangedEventArgs(e.PropertyName ?? string.Empty));
        OnPropertyChanged(nameof(HasErrors));
    }

    public bool HasSelection => _selectedActivity is not null;
    public bool IsEmptyList => Activities.Count == 0;

    public int CurrentPage
    {
        get => _currentPage;
        set
        {
            if (_currentPage == value) return;
            _currentPage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsActivitiesPage));
            OnPropertyChanged(nameof(IsSettingsPage));
        }
    }

    public bool IsActivitiesPage
    {
        get => _currentPage == 0;
        set { if (value) CurrentPage = 0; }
    }

    public bool IsSettingsPage
    {
        get => _currentPage == 1;
        set { if (value) CurrentPage = 1; }
    }

    // ------------------------------------------------------------------ appearance & language

    public bool IsDark
    {
        get => _isDark;
        set
        {
            if (_isDark == value) return;
            _isDark = value;
            App.CurrentApp?.ApplyTheme(value);
            OnPropertyChanged();
            RequestSave();
        }
    }

    public string Language
    {
        get => _language;
        set
        {
            string lang = value == "en" ? "en" : "ar";
            if (_language == lang) return;
            _language = lang;
            App.CurrentApp?.ApplyLanguage(lang);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsArabic));
            OnPropertyChanged(nameof(IsEnglish));
            OnPropertyChanged(nameof(LanguageSwitchText));
            OnPropertyChanged(nameof(StatusFlowDirection));
            RefreshLocalization();
            RequestSave();
        }
    }

    public bool IsArabic
    {
        get => _language == "ar";
        set { if (value) Language = "ar"; }
    }

    /// <summary>Keeps the status badge parentheses correct in both languages.</summary>
    public System.Windows.FlowDirection StatusFlowDirection =>
        IsArabic ? System.Windows.FlowDirection.RightToLeft : System.Windows.FlowDirection.LeftToRight;

    public bool IsEnglish
    {
        get => _language == "en";
        set { if (value) Language = "en"; }
    }

    public void ToggleLanguage() => Language = _language == "ar" ? "en" : "ar";

    /// <summary>Name of the language the switch button will change to.</summary>
    public string LanguageSwitchText =>
        IsArabic ? Loc.Get("Settings.English", "English") : Loc.Get("Settings.Arabic", "العربية");

    public bool ReduceMotion
    {
        get => _reduceMotion;
        set
        {
            if (_reduceMotion == value) return;
            _reduceMotion = value;
            OnPropertyChanged();
            RequestSave();
        }
    }

    public void RefreshLocalization()
    {
        UpdateOptionNames();
        foreach (ActivityItemViewModel item in Activities)
            item.RefreshLocalization();
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(UploadLargeImageText));
        OnPropertyChanged(nameof(UploadSmallImageText));
    }

    // ------------------------------------------------------------------ image upload

    public IAsyncRelayCommand UploadLargeImageCommand { get; }
    public IAsyncRelayCommand UploadSmallImageCommand { get; }
    public IRelayCommand DeleteLargeImageCommand { get; }
    public IRelayCommand DeleteSmallImageCommand { get; }

    public bool CanModifyImage => CanUploadImage();

    public bool IsUploadingLargeImage
    {
        get => _isUploadingLargeImage;
        private set
        {
            if (_isUploadingLargeImage == value) return;
            _isUploadingLargeImage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(UploadLargeImageText));
            OnPropertyChanged(nameof(CanModifyImage));
            NotifyUploadCommands();
        }
    }

    public bool IsUploadingSmallImage
    {
        get => _isUploadingSmallImage;
        private set
        {
            if (_isUploadingSmallImage == value) return;
            _isUploadingSmallImage = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(UploadSmallImageText));
            OnPropertyChanged(nameof(CanModifyImage));
            NotifyUploadCommands();
        }
    }

    public string UploadLargeImageText =>
        Loc.Get(_isUploadingLargeImage ? "Editor.UploadingImage" : "Editor.UploadImage");

    public string UploadSmallImageText =>
        Loc.Get(_isUploadingSmallImage ? "Editor.UploadingImage" : "Editor.UploadImage");

    private bool CanUploadImage() =>
        SelectedActivity is not null && !_isUploadingLargeImage && !_isUploadingSmallImage;

    private void NotifyUploadCommands()
    {
        UploadLargeImageCommand.NotifyCanExecuteChanged();
        UploadSmallImageCommand.NotifyCanExecuteChanged();
        DeleteLargeImageCommand.NotifyCanExecuteChanged();
        DeleteSmallImageCommand.NotifyCanExecuteChanged();
    }

    private void DeleteImage(bool large)
    {
        ActivityItemViewModel? item = SelectedActivity;
        if (item is null || !CanUploadImage()) return;

        if (large)
        {
            item.LargeImageKey = "";
            item.LargeImageText = "";
            item.LargeImageUrl = "";
        }
        else
        {
            item.SmallImageKey = "";
            item.SmallImageText = "";
            item.SmallImageUrl = "";
        }
    }

    private async Task UploadImageAsync(bool large)
    {
        ActivityItemViewModel? item = SelectedActivity;
        if (item is null || !CanUploadImage()) return;

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.Get("Upload.DialogTitle", "Choose an image"),
            Filter = Loc.Get("Upload.Filter", "Image files|*.png;*.jpg;*.jpeg;*.gif;*.webp"),
            CheckFileExists = true,
            Multiselect = false,
        };

        if (dialog.ShowDialog() != true) return;

        string path = dialog.FileName;
        if (!ImageUploadService.IsSupported(path))
        {
            ShowNotice(Loc.Get("Upload.Unsupported"));
            return;
        }

        try
        {
            var info = new System.IO.FileInfo(path);
            if (!info.Exists || info.Length == 0 || info.Length > ImageUploadService.MaxFileBytes)
            {
                ShowNotice(Loc.Get("Upload.TooLarge"));
                return;
            }
        }
        catch (Exception ex)
        {
            ShowNotice(Loc.Format("Upload.Failed", "Could not upload the image: {0}", ex.Message));
            return;
        }

        if (large) IsUploadingLargeImage = true;
        else IsUploadingSmallImage = true;
        ShowNotice(Loc.Get("Upload.Uploading"), "info");

        byte[]? localBytes = null;
        try
        {
            localBytes = await System.IO.File.ReadAllBytesAsync(path);
            _ = item.ShowLocalPreviewAsync(localBytes, large);

            string url = await ImageUploadService.UploadAsync(path);
            PreviewImageLoader.Seed(url, localBytes);
            if (large) item.LargeImageKey = url;
            else item.SmallImageKey = url;
            ShowNotice(Loc.Get("Upload.Success"), "success");
        }
        catch (Exception ex)
        {
            if (localBytes is not null)
                item.RestorePreviewFromKey(large);
            ShowNotice(Loc.Format("Upload.Failed", "Could not upload the image: {0}", ex.Message));
        }
        finally
        {
            if (large) IsUploadingLargeImage = false;
            else IsUploadingSmallImage = false;
        }
    }

    // ------------------------------------------------------------------ toolbar state

    public bool MatchOrder
    {
        get => _matchOrder;
        set { if (_matchOrder == value) return; _matchOrder = value; OnPropertyChanged(); RequestSave(); }
    }

    public int MatchDelaySeconds
    {
        get => _matchDelaySeconds;
        set
        {
            int clamped = Math.Clamp(value, 1, 300);
            if (_matchDelaySeconds == clamped) return;
            _matchDelaySeconds = clamped;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MatchDelayText));
            RequestSave();
        }
    }

    /// <summary>Text shown in the Delay box; invalid input falls back and out-of-range values clamp.</summary>
    public string MatchDelayText
    {
        get => _matchDelaySeconds.ToString(CultureInfo.InvariantCulture);
        set
        {
            string text = (value ?? "").Trim();
            int seconds = _matchDelaySeconds;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                seconds = Math.Clamp(parsed, 1, 300);
            if (_matchDelaySeconds != seconds)
            {
                _matchDelaySeconds = seconds;
                RequestSave();
            }
            OnPropertyChanged(nameof(MatchDelaySeconds));
            OnPropertyChanged(nameof(MatchDelayText));
        }
    }

    // ------------------------------------------------------------------ connection state (mock)

    public int ConnectedCount => _connectedCount;
    public int ConnectingCount => _connectingCount;
    public bool IsConnecting => _connectingCount > 0 || _isConnectingBatch;
    public bool IsAnyConnected => _connectedCount > 0;
    public int EnabledCount => Activities.Count(a => a.Slot.Enabled);

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
            NotifyCommands();
        }
    }

    public string StatusText
    {
        get
        {
            if (IsConnecting) return Loc.Get("Sidebar.Connecting");
            if (IsAnyConnected)
                return Loc.Format("Sidebar.ConnectedCount", "Connected ({0}/{1})", _connectedCount, Math.Max(EnabledCount, _connectedCount));
            return Loc.Get("Sidebar.Disconnected");
        }
    }

    public string NoticeText
    {
        get => _noticeText;
        private set
        {
            if (_noticeText == value) return;
            _noticeText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasNotice));
        }
    }

    public bool HasNotice => _noticeText.Length > 0;

    /// <summary>Notice look: "warning" (default), "info" or "success".</summary>
    public string NoticeKind => _noticeKind;

    public void ShowNotice(string text, string kind = "warning")
    {
        if (_noticeKind != kind)
        {
            _noticeKind = kind;
            OnPropertyChanged(nameof(NoticeKind));
        }
        NoticeText = text;
        _noticeCts?.Cancel();
        var cts = _noticeCts = new CancellationTokenSource();
        _ = ClearNoticeLaterAsync(cts.Token);
    }

    private async Task ClearNoticeLaterAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(3500, token);
            if (!token.IsCancellationRequested)
                NoticeText = "";
        }
        catch (TaskCanceledException)
        {
        }
    }

    private void RecomputeCounts()
    {
        _connectedCount = Activities.Count(a => a.IsConnected);
        _connectingCount = Activities.Count(a => a.IsConnecting);
        OnPropertyChanged(nameof(ConnectedCount));
        OnPropertyChanged(nameof(ConnectingCount));
        OnPropertyChanged(nameof(IsConnecting));
        OnPropertyChanged(nameof(IsAnyConnected));
        OnPropertyChanged(nameof(EnabledCount));
        OnPropertyChanged(nameof(StatusText));
    }

    public void Tick()
    {
        DateTime utc = DateTime.UtcNow;
        DateTime local = DateTime.Now;
        foreach (ActivityItemViewModel item in Activities)
            item.UpdateTimestamp(utc, local);

        // Local-time presences must be refreshed once per minute.
        if (local.Minute != _lastLocalTimeMinute)
        {
            _lastLocalTimeMinute = local.Minute;
            foreach (ActivityItemViewModel item in Activities)
            {
                if (item.IsConnected && item.Slot.TimestampType == ActivityTimestampType.LocalTime)
                    _ = _discord.UpdateAsync(item.Slot);
            }
        }
    }

    // ------------------------------------------------------------------ edit callbacks

    public bool TrySetEnabled(ActivityItemViewModel item, bool enabled)
    {
        if (enabled)
        {
            IReadOnlyList<ValidationIssue> issues = ActivityChartValidator.CanEnable(item.Slot, Slots, RpcMode.Multi);
            ValidationIssue? error = issues.FirstOrDefault(i => i.IsError);
            if (error is not null)
            {
                ShowNotice(Loc.ForIssue(error));
                return false;
            }
        }

        item.Slot.Enabled = enabled;

        if (!enabled && (item.IsConnected || item.IsConnecting))
        {
            item.IsConnected = false;
            item.IsConnecting = false;
            _ = _discord.DisconnectAsync(item.Slot.SlotId);
        }

        foreach (ActivityItemViewModel a in Activities)
            a.Validate();

        RecomputeCounts();
        NotifyCommands();
        RequestSave();
        return true;
    }

    public void OnActivityEdited(ActivityItemViewModel item)
    {
        foreach (ActivityItemViewModel a in Activities)
            a.Validate();
        RecomputeCounts();
        NotifyCommands();
        RequestSave();
    }

    // ------------------------------------------------------------------ list operations

    public ActivityItemViewModel AddActivity()
    {
        var slot = new ActivitySlot();
        slot.ClearToNewPresetDefaults(Activities.Count + 1);

        // Honor the chart rules at creation time (max 5 enabled, one Playing,
        // unique IDs) so the list can never start above the allowed limits.
        IReadOnlyList<ValidationIssue> issues = ActivityChartValidator.CanEnable(slot, Slots, RpcMode.Multi);
        ValidationIssue? firstError = issues.FirstOrDefault(i => i.IsError);
        slot.Enabled = firstError is null;
        if (firstError is not null)
            ShowNotice(Loc.ForIssue(firstError));

        var item = new ActivityItemViewModel(slot, this);
        Activities.Add(item);
        AfterListChanged();
        SelectedActivity = item;
        return item;
    }

    public ActivityItemViewModel? DuplicateActivity(ActivityItemViewModel? source)
    {
        if (source is null) return null;

        ActivitySlot copy = source.Slot.Duplicate();
        // A copy starts disabled if its type or state would break chart rules.
        copy.Enabled = source.Slot.Enabled &&
                       source.Slot.ActivityType != ActivityType.Playing &&
                       ActivityChartValidator.CanEnable(copy, Slots, RpcMode.Multi).All(i => !i.IsError);

        var item = new ActivityItemViewModel(copy, this);
        int index = Activities.IndexOf(source);
        Activities.Insert(index < 0 ? Activities.Count : index + 1, item);
        AfterListChanged();
        SelectedActivity = item;
        return item;
    }

    public void RemoveActivities(IEnumerable<ActivityItemViewModel> items)
    {
        var list = items.Distinct().ToList();
        if (list.Count == 0) return;

        int selectedIndex = SelectedActivity is null ? -1 : Activities.IndexOf(SelectedActivity);

        foreach (ActivityItemViewModel item in list)
        {
            if (item.IsConnected || item.IsConnecting)
            {
                item.IsConnected = false;
                item.IsConnecting = false;
                _ = _discord.DisconnectAsync(item.Slot.SlotId);
            }

            Activities.Remove(item);
        }

        ActivityItemViewModel? next = SelectedActivity;
        if (next is null || list.Contains(next))
        {
            next = Activities.Count == 0
                ? null
                : Activities[Math.Clamp(selectedIndex, 0, Activities.Count - 1)];
        }

        AfterListChanged();
        SelectedActivity = next;
    }

    public void MoveActivity(ActivityItemViewModel source, ActivityItemViewModel? target, bool before)
    {
        int oldIndex = Activities.IndexOf(source);
        if (oldIndex < 0) return;
        if (ReferenceEquals(source, target)) return;

        Activities.RemoveAt(oldIndex);

        int newIndex;
        if (target is null)
        {
            newIndex = Activities.Count;
        }
        else
        {
            int targetIndex = Activities.IndexOf(target);
            if (targetIndex < 0) targetIndex = Activities.Count - 1;
            newIndex = before ? targetIndex : targetIndex + 1;
        }

        Activities.Insert(Math.Clamp(newIndex, 0, Activities.Count), source);
        RequestSave();
    }

    private void AfterListChanged()
    {
        foreach (ActivityItemViewModel a in Activities)
            a.Validate();
        OnPropertyChanged(nameof(IsEmptyList));
        RecomputeCounts();
        NotifyCommands();
        RequestSave();
    }

    // ------------------------------------------------------------------ auto-save

    /// <summary>Queues a save after 500 ms so typing does not write to disk on every key.</summary>
    private void RequestSave()
    {
        _saveTimer?.Stop();
        _saveTimer?.Start();
    }

    private void SaveNow()
    {
        try
        {
            _settings.Language = _language;
            _settings.DarkMode = _isDark;
            _settings.ReduceMotion = _reduceMotion;
            _settings.MatchDiscordListOrder = _matchOrder;
            _settings.MatchListOrderDelaySeconds = _matchDelaySeconds;
            _settingsStore.Save(_settings);
            _slotStore.SaveSlots(Slots, _selectedActivity?.Slot.SlotId);
        }
        catch (Exception)
        {
            // A disk error must not stop the app. Values stay in memory.
        }
    }

    // ------------------------------------------------------------------ commands (Discord RPC)

    public IAsyncRelayCommand ConnectCommand { get; }
    public IAsyncRelayCommand DisconnectCommand { get; }
    public IAsyncRelayCommand UpdateCommand { get; }
    public IAsyncRelayCommand ConnectAllCommand { get; }
    public IAsyncRelayCommand DisconnectAllCommand { get; }
    public IAsyncRelayCommand UpdateAllCommand { get; }

    private void NotifyCommands()
    {
        ConnectCommand.NotifyCanExecuteChanged();
        DisconnectCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
        ConnectAllCommand.NotifyCanExecuteChanged();
        DisconnectAllCommand.NotifyCanExecuteChanged();
        UpdateAllCommand.NotifyCanExecuteChanged();
        NotifyUploadCommands();
        OnPropertyChanged(nameof(CanModifyImage));
    }

    private ValidationIssue? FirstConnectIssue(ActivityItemViewModel item)
    {
        ValidationIssue? dateIssue = item.CustomDateIssue();
        if (dateIssue is not null) return dateIssue;

        IReadOnlyList<ValidationIssue> chart = ActivityChartValidator.ValidateSlotForConnect(item.Slot, Slots, RpcMode.Multi);
        ValidationIssue? chartError = chart.FirstOrDefault(i => i.IsError);
        if (chartError is not null) return chartError;

        foreach (ValidationIssue issue in SlotValidator.Validate(item.Slot, connectRequirements: true))
        {
            if (issue.IsError) return issue;
        }

        return null;
    }

    private ValidationIssue? FirstConnectAllIssue()
    {
        IReadOnlyList<ValidationIssue> chart = ActivityChartValidator.ValidateForConnectAll(Slots, RpcMode.Multi);
        ValidationIssue? chartError = chart.FirstOrDefault(i => i.IsError);
        if (chartError is not null) return chartError;

        foreach (ActivityItemViewModel item in Activities)
        {
            if (!item.Slot.Enabled) continue;
            ValidationIssue? dateIssue = item.CustomDateIssue();
            if (dateIssue is not null) return dateIssue;
            foreach (ValidationIssue issue in SlotValidator.Validate(item.Slot, connectRequirements: true))
            {
                if (issue.IsError) return issue;
            }
        }

        return null;
    }

    private bool CanConnectSelected() =>
        !IsBusy && SelectedActivity is { IsConnected: false, IsConnecting: false } item && item.Slot.Enabled;

    private async Task ConnectSelectedAsync()
    {
        ActivityItemViewModel? item = SelectedActivity;
        if (item is null || !CanConnectSelected()) return;

        ValidationIssue? issue = FirstConnectIssue(item);
        if (issue is not null)
        {
            ShowNotice(Loc.ForIssue(issue));
            return;
        }

        IsBusy = true;
        item.IsConnecting = true;
        RecomputeCounts();
        NotifyCommands();

        DateTime now = DateTime.UtcNow;
        int index = Activities.IndexOf(item);
        ConnectResult result = await _discord.ConnectAsync(item.Slot, index, now);

        item.IsConnecting = false;
        if (result.Success)
        {
            if (Activities.Contains(item) && item.Slot.Enabled)
            {
                item.IsConnected = true;
                item.ConnectedAtUtc = now;
                item.PresenceUpdatedAtUtc = now;
            }
            else
            {
                _ = _discord.DisconnectAsync(item.Slot.SlotId);
            }
        }
        else
        {
            ShowNotice(Loc.Format("Error.ConnectFailedDetail", "Connection failed: {0}", result.Error));
        }

        IsBusy = false;
        AfterConnectionChanged();
    }

    private bool CanDisconnectSelected() =>
        !IsBusy && SelectedActivity is { IsConnected: true };

    private async Task DisconnectSelectedAsync()
    {
        ActivityItemViewModel? item = SelectedActivity;
        if (item is null || !CanDisconnectSelected()) return;

        IsBusy = true;
        await _discord.DisconnectAsync(item.Slot.SlotId);
        item.IsConnected = false;
        IsBusy = false;
        AfterConnectionChanged();
    }

    private bool CanUpdateSelected() =>
        !IsBusy && SelectedActivity is { IsConnected: true };

    private async Task UpdateSelectedAsync()
    {
        ActivityItemViewModel? item = SelectedActivity;
        if (item is null || !CanUpdateSelected()) return;

        ValidationIssue? dateIssue = item.CustomDateIssue();
        if (dateIssue is not null)
        {
            ShowNotice(Loc.ForIssue(dateIssue));
            return;
        }

        ConnectResult result = await _discord.UpdateAsync(item.Slot);
        if (result.Success)
        {
            item.PresenceUpdatedAtUtc = DateTime.UtcNow;
            Tick();
        }
        else
        {
            ShowNotice(Loc.Format("Error.UpdateFailed", "Update failed: {0}", result.Error));
        }
    }

    private bool CanConnectAll() =>
        !IsBusy && Activities.Any(a => a.Slot.Enabled && !a.IsConnected && !a.IsConnecting);

    private async Task ConnectAllAsync()
    {
        if (!CanConnectAll()) return;

        ValidationIssue? issue = FirstConnectAllIssue();
        if (issue is not null)
        {
            ShowNotice(Loc.ForIssue(issue));
            return;
        }

        List<ActivityItemViewModel> pending = Activities
            .Where(a => a.Slot.Enabled && !a.IsConnected && !a.IsConnecting)
            .ToList();

        IsBusy = true;
        // Keep the status pulse running for the whole batch. Without this the pulse
        // stops and restarts between activities, which makes it look jumpy.
        _isConnectingBatch = true;
        OnPropertyChanged(nameof(IsConnecting));

        try
        {
            foreach (ActivityItemViewModel item in pending)
            {
                item.IsConnecting = true;
                RecomputeCounts();
                NotifyCommands();

                DateTime now = DateTime.UtcNow;
                int index = Activities.IndexOf(item);
                ConnectResult result = await _discord.ConnectAsync(item.Slot, index, now);
                item.IsConnecting = false;

                if (!result.Success)
                {
                    ShowNotice(Loc.Format("Error.ConnectFailedDetail", "Connection failed: {0}", result.Error));
                    break;
                }

                if (Activities.Contains(item) && item.Slot.Enabled)
                {
                    item.IsConnected = true;
                    item.ConnectedAtUtc = now;
                    item.PresenceUpdatedAtUtc = now;
                }
                else
                {
                    _ = _discord.DisconnectAsync(item.Slot.SlotId);
                }

                RecomputeCounts();
                NotifyCommands();

                bool isLast = ReferenceEquals(item, pending[^1]);
                bool needsDelay = MatchOrder && !isLast &&
                    (item.Slot.ActivityType == ActivityType.Listening || item.Slot.ActivityType == ActivityType.Watching);
                if (needsDelay)
                    await Task.Delay(Math.Clamp(MatchDelaySeconds, 1, 300) * 1000);
            }
        }
        finally
        {
            _isConnectingBatch = false;
            OnPropertyChanged(nameof(IsConnecting));
            IsBusy = false;
            AfterConnectionChanged();
        }
    }

    private bool CanDisconnectAll() =>
        !IsBusy && Activities.Any(a => a.IsConnected || a.IsConnecting);

    private async Task DisconnectAllAsync()
    {
        if (!CanDisconnectAll()) return;

        IsBusy = true;
        List<ActivityItemViewModel> list = Activities.Where(a => a.IsConnected || a.IsConnecting).ToList();
        foreach (ActivityItemViewModel item in list)
            item.IsConnecting = false;

        // Clean every tracked connection, including any orphaned after an unexpected
        // Discord close that the UI no longer reflects.
        await _discord.DisconnectAllTrackedAsync();

        foreach (ActivityItemViewModel item in list)
            item.IsConnected = false;

        IsBusy = false;
        AfterConnectionChanged();
    }

    private bool CanUpdateAll() =>
        !IsBusy && Activities.Any(a => a.IsConnected);

    private async Task UpdateAllAsync()
    {
        if (!CanUpdateAll()) return;

        DateTime now = DateTime.UtcNow;
        string? error = null;
        foreach (ActivityItemViewModel item in Activities.Where(a => a.IsConnected))
        {
            ValidationIssue? dateIssue = item.CustomDateIssue();
            if (dateIssue is not null)
            {
                error ??= Loc.ForIssue(dateIssue);
                continue;
            }
            ConnectResult result = await _discord.UpdateAsync(item.Slot);
            if (result.Success)
                item.PresenceUpdatedAtUtc = now;
            else
                error ??= result.Error;
        }

        if (error is not null)
            ShowNotice(Loc.Format("Error.UpdateFailed", "Update failed: {0}", error));
        Tick();
    }

    private void AfterConnectionChanged()
    {
        RecomputeCounts();
        NotifyCommands();
        Tick();
    }

    // ------------------------------------------------------------------ Discord service events

    private void OnDiscordConnectionLost(string slotId, string message) => RunOnUi(() =>
    {
        ActivityItemViewModel? item = Activities.FirstOrDefault(a => a.Slot.SlotId == slotId);
        if (item is null) return;

        item.IsConnected = false;
        item.IsConnecting = false;
        ShowNotice(message);
        AfterConnectionChanged();
    });

    private void OnDiscordPresenceRejected(string slotId, string message) => RunOnUi(() =>
    {
        ShowNotice(Loc.Format("Error.PresenceRejected", "Discord rejected the activity: {0}", message));
    });

    private static void RunOnUi(Action action)
    {
        System.Windows.Threading.Dispatcher? dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            action();
            return;
        }

        if (dispatcher.CheckAccess())
            action();
        else
            dispatcher.BeginInvoke(action);
    }

    /// <summary>Clears every Discord presence and closes connections (app exit).</summary>
    public void Shutdown()
    {
        _saveTimer.Stop();
        SaveNow();
        _discord.ConnectionLost -= OnDiscordConnectionLost;
        _discord.PresenceRejected -= OnDiscordPresenceRejected;
        _discord.Dispose();
    }
}
