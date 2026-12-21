using System.Collections;
using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiscordRPC;
using MultiCustomRP.App.Services;
using MultiCustomRP.Core.Models;
using MultiCustomRP.Core.Validation;

namespace MultiCustomRP.App.ViewModels;

/// <summary>
/// Root view model for the UI shell. Connection actions use mock state only;
/// Discord wiring is deferred.
/// </summary>
public sealed class MainViewModel : ObservableObject, INotifyDataErrorInfo
{
    private const int MockConnectDelayMs = 650;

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
    private string _noticeText = "";
    private CancellationTokenSource? _noticeCts;

    public DateTime StartedAtUtc { get; } = DateTime.UtcNow;

    public MainViewModel()
    {
        ConnectCommand = new AsyncRelayCommand(ConnectSelectedAsync, CanConnectSelected);
        DisconnectCommand = new RelayCommand(DisconnectSelected, CanDisconnectSelected);
        UpdateCommand = new RelayCommand(UpdateSelected, CanUpdateSelected);
        ConnectAllCommand = new AsyncRelayCommand(ConnectAllAsync, CanConnectAll);
        DisconnectAllCommand = new RelayCommand(DisconnectAll, CanDisconnectAll);
        UpdateAllCommand = new RelayCommand(UpdateAll, CanUpdateAll);

        BuildOptions();

        foreach (ActivitySlot slot in SampleData.CreateSlots(StartedAtUtc))
            Activities.Add(new ActivityItemViewModel(slot, this));

        // Mock starting state: the first enabled activities are "connected".
        int connected = 0;
        foreach (ActivityItemViewModel item in Activities)
        {
            if (item.Slot.Enabled && connected < 3)
            {
                item.IsConnected = true;
                item.ConnectedAtUtc = StartedAtUtc;
                item.PresenceUpdatedAtUtc = StartedAtUtc;
                connected++;
            }
        }

        _selectedActivity = Activities.FirstOrDefault();
        RecomputeCounts();
        foreach (ActivityItemViewModel item in Activities)
            item.Validate();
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
            RefreshLocalization();
        }
    }

    public bool IsArabic
    {
        get => _language == "ar";
        set { if (value) Language = "ar"; }
    }

    public bool IsEnglish
    {
        get => _language == "en";
        set { if (value) Language = "en"; }
    }

    public void ToggleLanguage() => Language = _language == "ar" ? "en" : "ar";

    public bool ReduceMotion
    {
        get => _reduceMotion;
        set
        {
            if (_reduceMotion == value) return;
            _reduceMotion = value;
            OnPropertyChanged();
        }
    }

    public void RefreshLocalization()
    {
        UpdateOptionNames();
        foreach (ActivityItemViewModel item in Activities)
            item.RefreshLocalization();
        OnPropertyChanged(nameof(StatusText));
    }

    // ------------------------------------------------------------------ toolbar state

    public bool MatchOrder
    {
        get => _matchOrder;
        set { if (_matchOrder == value) return; _matchOrder = value; OnPropertyChanged(); }
    }

    public int MatchDelaySeconds
    {
        get => _matchDelaySeconds;
        set { if (_matchDelaySeconds == value) return; _matchDelaySeconds = Math.Clamp(value, 1, 300); OnPropertyChanged(); }
    }

    // ------------------------------------------------------------------ connection state (mock)

    public int ConnectedCount => _connectedCount;
    public int ConnectingCount => _connectingCount;
    public bool IsConnecting => _connectingCount > 0;
    public bool IsAnyConnected => _connectedCount > 0;
    public int EnabledCount => Activities.Count(a => a.Slot.Enabled);

    public bool IsBusy
    {
        get => _isBusy;
        private set { if (_isBusy == value) return; _isBusy = value; NotifyCommands(); }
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

    public void ShowNotice(string text)
    {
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
    }

    // ------------------------------------------------------------------ edit callbacks

    public bool TrySetEnabled(ActivityItemViewModel item, bool enabled)
    {
        if (enabled)
        {
            IReadOnlyList<ValidationIssue> issues = ActivityChartValidator.CanEnable(item.Slot, Slots, RpcMode.Multi);
            if (issues.Count > 0)
            {
                ShowNotice(Loc.ForIssue(issues[0]));
                return false;
            }
        }

        item.Slot.Enabled = enabled;

        if (!enabled && (item.IsConnected || item.IsConnecting))
        {
            item.IsConnected = false;
            item.IsConnecting = false;
        }

        foreach (ActivityItemViewModel a in Activities)
            a.Validate();

        RecomputeCounts();
        NotifyCommands();
        return true;
    }

    public void OnActivityEdited(ActivityItemViewModel item)
    {
        foreach (ActivityItemViewModel a in Activities)
            a.Validate();
        RecomputeCounts();
        NotifyCommands();
    }

    // ------------------------------------------------------------------ list operations

    public ActivityItemViewModel AddActivity()
    {
        var slot = new ActivitySlot();
        slot.ClearToNewPresetDefaults(Activities.Count + 1);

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
                       ActivityChartValidator.CanEnable(copy, Slots, RpcMode.Multi).Count == 0;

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
            Activities.Remove(item);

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
    }

    private void AfterListChanged()
    {
        foreach (ActivityItemViewModel a in Activities)
            a.Validate();
        OnPropertyChanged(nameof(IsEmptyList));
        RecomputeCounts();
        NotifyCommands();
    }

    // ------------------------------------------------------------------ commands (mock)

    public IAsyncRelayCommand ConnectCommand { get; }
    public IRelayCommand DisconnectCommand { get; }
    public IRelayCommand UpdateCommand { get; }
    public IAsyncRelayCommand ConnectAllCommand { get; }
    public IRelayCommand DisconnectAllCommand { get; }
    public IRelayCommand UpdateAllCommand { get; }

    private void NotifyCommands()
    {
        ConnectCommand.NotifyCanExecuteChanged();
        DisconnectCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
        ConnectAllCommand.NotifyCanExecuteChanged();
        DisconnectAllCommand.NotifyCanExecuteChanged();
        UpdateAllCommand.NotifyCanExecuteChanged();
    }

    private bool CanConnectSelected() =>
        !IsBusy && SelectedActivity is { IsConnected: false, IsConnecting: false } item && item.Slot.Enabled;

    private async Task ConnectSelectedAsync()
    {
        ActivityItemViewModel? item = SelectedActivity;
        if (item is null || !CanConnectSelected()) return;

        IsBusy = true;
        item.IsConnecting = true;
        RecomputeCounts();
        NotifyCommands();

        await Task.Delay(MockConnectDelayMs);

        item.IsConnecting = false;
        item.IsConnected = true;
        item.ConnectedAtUtc = DateTime.UtcNow;
        item.PresenceUpdatedAtUtc = DateTime.UtcNow;
        IsBusy = false;
        AfterConnectionChanged();
    }

    private bool CanDisconnectSelected() =>
        !IsBusy && SelectedActivity is { IsConnected: true };

    private void DisconnectSelected()
    {
        ActivityItemViewModel? item = SelectedActivity;
        if (item is null || !CanDisconnectSelected()) return;
        item.IsConnected = false;
        AfterConnectionChanged();
    }

    private bool CanUpdateSelected() =>
        !IsBusy && SelectedActivity is { IsConnected: true };

    private void UpdateSelected()
    {
        ActivityItemViewModel? item = SelectedActivity;
        if (item is null || !CanUpdateSelected()) return;
        item.PresenceUpdatedAtUtc = DateTime.UtcNow;
        Tick();
    }

    private bool CanConnectAll() =>
        !IsBusy && Activities.Any(a => a.Slot.Enabled && !a.IsConnected && !a.IsConnecting);

    private async Task ConnectAllAsync()
    {
        if (!CanConnectAll()) return;

        List<ActivityItemViewModel> pending = Activities
            .Where(a => a.Slot.Enabled && !a.IsConnected && !a.IsConnecting)
            .ToList();

        IsBusy = true;
        foreach (ActivityItemViewModel item in pending)
            item.IsConnecting = true;
        RecomputeCounts();
        NotifyCommands();

        await Task.Delay(MockConnectDelayMs);

        DateTime now = DateTime.UtcNow;
        foreach (ActivityItemViewModel item in pending)
        {
            item.IsConnecting = false;
            item.IsConnected = true;
            item.ConnectedAtUtc = now;
            item.PresenceUpdatedAtUtc = now;
        }

        IsBusy = false;
        AfterConnectionChanged();
    }

    private bool CanDisconnectAll() =>
        !IsBusy && Activities.Any(a => a.IsConnected || a.IsConnecting);

    private void DisconnectAll()
    {
        if (!CanDisconnectAll()) return;
        foreach (ActivityItemViewModel item in Activities)
        {
            item.IsConnecting = false;
            item.IsConnected = false;
        }
        AfterConnectionChanged();
    }

    private bool CanUpdateAll() =>
        !IsBusy && Activities.Any(a => a.IsConnected);

    private void UpdateAll()
    {
        if (!CanUpdateAll()) return;
        DateTime now = DateTime.UtcNow;
        foreach (ActivityItemViewModel item in Activities)
        {
            if (item.IsConnected)
                item.PresenceUpdatedAtUtc = now;
        }
        Tick();
    }

    private void AfterConnectionChanged()
    {
        RecomputeCounts();
        NotifyCommands();
        Tick();
    }
}
