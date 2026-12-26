using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;

namespace FarmLog;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        Raise(name);
        return true;
    }
}

public sealed record DayItem(DateOnly Date, string Title, string Subtitle, string Total, double Share)
{
    public override string ToString() => $"{Title}: {Total}, {Subtitle}";
}

public sealed class TripItem(Trip trip, int number, string gap, bool isBest) : Observable
{
    private bool _isEditing;
    private string _editText = "";

    public Trip Trip { get; } = trip;
    public string Number { get; } = number.ToString();
    public string Time { get; } = trip.Time.LocalDateTime.ToString("HH:mm");
    public string Gap { get; } = gap;
    public string Amount { get; } = (trip.Amount > 0 ? "+" : "") + Text.Number(trip.Amount);
    public bool IsBest { get; } = isBest;
    public string Title => Loc.T("Ходка {0}", Number);
    public bool HasGap => Gap.Length > 0;
    public bool HasNote => Trip.Note is not null;
    public string NoteLine { get; } = string.Join(' ', (trip.Note ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    public bool IsEditing { get => _isEditing; set => Set(ref _isEditing, value); }
    public string EditText { get => _editText; set => Set(ref _editText, value); }

    public override string ToString() => Loc.T("Ходка {0}, {1}, {2}", Number, Time, Amount) + (HasNote ? ". " + NoteLine : "");

    /// <summary>То же для программ чтения с экрана.</summary>
    public string Hint => ToString();
}

public sealed class ProfileItem(Profile profile, bool isActive, string today, string total, bool canDelete) : Observable
{
    private bool _isEditing;
    private bool _isDeleting;
    private string _editText = "";

    public Profile Profile { get; } = profile;
    public string Name { get; } = profile.Name;
    public bool IsActive { get; } = isActive;
    public string Today { get; } = today;
    public string Total { get; } = Loc.T("За всё время {0}", total);
    public bool CanDelete { get; } = canDelete;
    public string DeleteQuestion { get; } = profile.Trips.Count == 0
        ? Loc.T("Удалить {0}?", profile.Name)
        : Loc.T("Удалить {0} и всю историю ({1})?", profile.Name, Text.Trips(profile.Trips.Count));

    public bool IsEditing { get => _isEditing; set => Set(ref _isEditing, value); }
    public bool IsDeleting { get => _isDeleting; set => Set(ref _isDeleting, value); }
    public string EditText { get => _editText; set => Set(ref _editText, value); }

    public override string ToString() => Loc.T("{0}, сегодня {1}", Name, Today);
}

public static class Text
{
    public static string Number(long value) => value.ToString("N0", Loc.Culture);

    public static string Trips(int n)
    {
        if (Loc.IsEnglish)
            return n == 1 ? "1 run" : $"{n} runs";
        var word = (n % 100 is >= 11 and <= 14) ? "ходок" : (n % 10) switch
        {
            1 => "ходка",
            2 or 3 or 4 => "ходки",
            _ => "ходок"
        };
        return $"{n} {word}";
    }

    /// <summary>В декабре отсчёт до праздника, до 14 января поздравление, в остальное время пусто.</summary>
    public static string NewYear(DateTime today)
    {
        if (today is { Month: 1, Day: <= 14 })
            return Loc.IsEnglish ? "Happy New Year!" : "С Новым годом!";
        if (today.Month != 12)
            return "";
        var days = 32 - today.Day;
        if (Loc.IsEnglish)
            return days == 1 ? "New Year is tomorrow!" : $"{days} days until New Year";
        var word = days % 100 is >= 11 and <= 14 ? "дней" : (days % 10) switch { 1 => "день", 2 or 3 or 4 => "дня", _ => "дней" };
        return days == 1 ? "Завтра Новый год!" : $"До Нового года {days} {word}";
    }

    public static string Gap(TimeSpan span)
    {
        var minutes = (int)span.TotalMinutes;
        if (Loc.IsEnglish)
            return minutes < 1 ? "less than a minute later"
                : minutes < 60 ? $"{minutes} min later" : $"{minutes / 60} h {minutes % 60} min later";
        return minutes < 1 ? "спустя меньше минуты"
            : minutes < 60 ? $"спустя {minutes} мин" : $"спустя {minutes / 60} ч {minutes % 60} мин";
    }

    /// <summary>Целое число, пробелы между разрядами допустимы.</summary>
    public static bool TryAmount(string? text, out long amount)
    {
        var digits = string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c)));
        amount = 0;
        return digits.Length is > 0 and <= 12
               && digits.All(char.IsAsciiDigit)
               && long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out amount);
    }
}

public sealed class MainViewModel : Observable
{
    private readonly Store _store;
    private readonly FarmData _data;
    private DayItem? _selectedDay;
    private DateOnly _shownToday;
    private Trip? _deleted;
    private bool _rebuilding;
    private bool _settingsOpen;
    private string _amountText = "";
    private string? _message;
    private bool _profilesOpen;
    private string _newProfileName = "";
    private string? _profileMessage;
    private TripItem? _noteTrip;
    private string _noteText = "";

    private readonly Shared? _shared;
    private int _ticks;

    /// <summary>server: адрес общего учёта, null выключает его.</summary>
    public MainViewModel(Store store, string? server = null)
    {
        _store = store;
        _data = store.Load(out var warning);
        _message = warning is null ? null : Loc.T(warning);
        if (server is not null)
        {
            _shared = new Shared(_data, server, Save);
            _shared.Changed += RaiseShared;
        }
        Rebuild(Today);
        _ = _shared?.Send();
    }

    /// <summary>Общая сумма за день, если на этого персонажа записывает кто-то ещё.</summary>
    public string? Together =>
        _shared?.TotalOf(_selectedDay!.Date, ProfileName) is { } total && total != SharedHere(_selectedDay.Date)
            ? Loc.T("Вместе: {0}", Text.Number(total)) : null;

    public bool HasTogether => Together is not null;
    public bool HasShared => _shared is not null;
    public string? SharedStatus => _shared switch
    {
        null => null,
        { Online: null } => Loc.T("Discord: подключаюсь"),
        { Online: true } => Loc.T("Discord: подключён"),
        { Waiting: 0 } => Loc.T("Discord: нет связи"),
        _ => Loc.T("Discord: нет связи, ждут отправки: {0}", _shared.Waiting)
    };

    private long SharedHere(DateOnly day) =>
        _data.Active.Trips.Where(t => t.IsShared && _data.DayOf(t.Time) == day).Sum(t => t.Amount);

    private void RaiseShared()
    {
        Raise(nameof(Together));
        Raise(nameof(HasTogether));
        Raise(nameof(SharedStatus));
    }

    /// <summary>По таймеру, раз в 20 секунд: досылает неотправленное и раз в минуту обновляет общую сумму.</summary>
    public void Sync()
    {
        if (_shared is null)
            return;
        _ = _shared.Send(now: false);
        if (++_ticks % 3 == 0)
            _ = _shared.Load(_selectedDay!.Date);
    }

    /// <summary>Новая или изменённая ходка пойдёт на сервер.</summary>
    private void Share(Trip trip) => trip.Pending = trip.IsShared;

    public ObservableCollection<DayItem> Days { get; } = [];
    public ObservableCollection<TripItem> Trips { get; } = [];
    public ObservableCollection<ProfileItem> Profiles { get; } = [];

    private DateOnly Today => _data.DayOf(DateTimeOffset.Now);

    public DayItem? SelectedDay
    {
        get => _selectedDay;
        set
        {
            if (_rebuilding || value is null || !Set(ref _selectedDay, value))
                return;
            ShowDay();
        }
    }

    public string AmountText
    {
        get => _amountText;
        set
        {
            if (Set(ref _amountText, value))
                Message = null;
        }
    }

    public string? Message
    {
        get => _message;
        private set
        {
            if (Set(ref _message, value))
                Raise(nameof(HasMessage));
        }
    }

    public bool HasMessage => !string.IsNullOrEmpty(_message);

    public bool IsToday => _selectedDay?.Date == Today;
    public bool IsPastDay => !IsToday;
    public string DayTitle { get; private set; } = "";
    public string DayTotal { get; private set; } = "0";
    public string TripCount { get; private set; } = "0";
    public string Average { get; private set; } = "0";
    public string Best { get; private set; } = "0";
    public string GrandTotal => Text.Number(_data.Active.Trips.Sum(t => t.Amount));

    public string? UndoText => _deleted is null ? null : Loc.T("Ходка на {0} удалена", Text.Number(_deleted.Amount));
    public bool CanUndo => _deleted is not null;

    public bool SettingsOpen { get => _settingsOpen; set => Set(ref _settingsOpen, value); }

    public string ResourceName
    {
        get => _data.ResourceName;
        set
        {
            var name = value.Trim();
            if (name.Length == 0 || name == _data.ResourceName)
                return;
            _data.ResourceName = name;
            Save();
            Raise();
        }
    }

    public bool AlwaysOnTop
    {
        get => _data.AlwaysOnTop;
        set
        {
            if (_data.AlwaysOnTop == value)
                return;
            _data.AlwaysOnTop = value;
            Save();
            Raise();
        }
    }

    /// <summary>Новогоднее оформление.</summary>
    public bool Festive
    {
        get => _data.Festive;
        set
        {
            if (_data.Festive == value)
                return;
            _data.Festive = value;
            Save();
            Raise();
        }
    }

    public bool IsRussian { get => !Loc.IsEnglish; set { if (value) SetLanguage(Loc.Russian); } }
    public bool IsEnglish { get => Loc.IsEnglish; set { if (value) SetLanguage(Loc.English); } }

    private void SetLanguage(string language)
    {
        if (_data.Language == language)
            return;
        _data.Language = language;
        _data.Normalize();
        Message = null;
        Save();
        Raise(nameof(IsRussian));
        Raise(nameof(IsEnglish));
        Raise(nameof(ResourceName));
        Raise(nameof(ProfileHint));
        RaiseUndo();
        Rebuild(_selectedDay!.Date);
    }

    public string ProfileHint => Loc.T("Персонаж: {0}", ProfileName);
    public string Greeting => Text.NewYear(DateTime.Today);

    public string ProfileName => _data.Active.Name;
    public string AllToday => Text.Number(_data.Profiles.Sum(TodaySum));

    public bool ProfilesOpen
    {
        get => _profilesOpen;
        set
        {
            if (value)
            {
                NewProfileName = "";
                RebuildProfiles();
            }
            Set(ref _profilesOpen, value);
        }
    }

    public string NewProfileName
    {
        get => _newProfileName;
        set
        {
            if (Set(ref _newProfileName, value))
                ProfileMessage = null;
        }
    }

    public string? ProfileMessage
    {
        get => _profileMessage;
        private set
        {
            if (Set(ref _profileMessage, value))
                Raise(nameof(HasProfileMessage));
        }
    }

    public bool HasProfileMessage => !string.IsNullOrEmpty(_profileMessage);

    /// <summary>Переключает журнал на другого персонажа.</summary>
    public void OpenProfile(ProfileItem item)
    {
        if (item.Profile != _data.Active)
        {
            _data.ActiveProfileId = item.Profile.Id;
            Save();
            ShowActiveProfile();
        }
        ProfilesOpen = false;
    }

    public void AddProfile()
    {
        var name = NewProfileName.Trim();
        if (name.Length == 0)
            name = _data.FreeName();
        if (!CheckName(name, null))
            return;
        _data.Profiles.Add(new Profile { Name = name });
        NewProfileName = "";
        Save();
        RebuildProfiles();
    }

    public void BeginRename(ProfileItem item)
    {
        foreach (var other in Profiles)
            other.IsEditing = other.IsDeleting = false;
        item.EditText = item.Name;
        item.IsEditing = true;
    }

    public void CommitRename(ProfileItem item)
    {
        var name = item.EditText.Trim();
        if (name.Length == 0)
        {
            item.IsEditing = false;
            return;
        }
        if (!CheckName(name, item.Profile))
            return;
        item.Profile.Name = name;
        foreach (var trip in item.Profile.Trips.Where(t => _data.DayOf(t.Time) == Today))
            Share(trip); // сегодняшние ходки переходят на новый ник, прошлые дни остаются как были
        Save();
        _ = _shared?.Send();
        RaiseShared();
        RebuildProfiles();
        Raise(nameof(ProfileName));
        Raise(nameof(ProfileHint));
    }

    public void AskDelete(ProfileItem item)
    {
        foreach (var other in Profiles)
            other.IsEditing = other.IsDeleting = false;
        item.IsDeleting = true;
    }

    public void DeleteProfile(ProfileItem item)
    {
        if (_data.Profiles.Count < 2)
            return;
        var wasActive = item.Profile == _data.Active;
        _data.Profiles.Remove(item.Profile);
        _data.ActiveProfileId = _data.Active.Id;
        Save();
        if (wasActive)
            ShowActiveProfile();
        RebuildProfiles();
    }

    private bool CheckName(string name, Profile? except)
    {
        ProfileMessage = _data.HasName(name, except) ? Loc.T("Персонаж «{0}» уже есть", name) : null;
        return ProfileMessage is null;
    }

    private long TodaySum(Profile profile) =>
        profile.Trips.Where(t => _data.DayOf(t.Time) == Today).Sum(t => t.Amount);

    private void ShowActiveProfile()
    {
        Message = null;
        ForgetDeleted(); // отмена удаления не должна попасть другому персонажу
        Raise(nameof(ProfileName));
        Raise(nameof(ProfileHint));
        Rebuild(Today);
    }

    private void RebuildProfiles()
    {
        ProfileMessage = null;
        Profiles.Clear();
        foreach (var profile in _data.Profiles)
            Profiles.Add(new ProfileItem(profile, profile == _data.Active, Text.Number(TodaySum(profile)),
                Text.Number(profile.Trips.Sum(t => t.Amount)), _data.Profiles.Count > 1));
        Raise(nameof(AllToday));
    }

    public string DayStart => $"{_data.DayStartHour:00}:00";

    public void ShiftDayStart(int hours)
    {
        _data.DayStartHour = (_data.DayStartHour + hours + 24) % 24;
        Save();
        Raise(nameof(DayStart));
        Rebuild(Today);
    }

    public bool AddTrip()
    {
        if (!Text.TryAmount(AmountText, out var amount))
        {
            Message = Loc.T("Впиши количество целым числом, например 250");
            return false;
        }
        var trip = new Trip { Time = DateTimeOffset.Now, Amount = amount, IsShared = _shared is not null };
        Share(trip);
        _data.Active.Trips.Add(trip);
        AmountText = "";
        ForgetDeleted();
        Save();
        Rebuild(Today);
        _ = _shared?.Send();
        return true;
    }

    public void BeginEdit(TripItem item)
    {
        foreach (var other in Trips)
            other.IsEditing = false;
        item.EditText = item.Trip.Amount.ToString(CultureInfo.InvariantCulture);
        item.IsEditing = true;
    }

    public void CommitEdit(TripItem item)
    {
        if (!Text.TryAmount(item.EditText, out var amount))
        {
            Message = Loc.T("Количество должно быть целым числом");
            return;
        }
        Message = null;
        item.Trip.Amount = amount;
        Share(item.Trip);
        Save();
        Rebuild(_selectedDay!.Date);
        _ = _shared?.Send();
    }

    /// <summary>Ходка, заметка которой сейчас открыта.</summary>
    public TripItem? NoteTrip
    {
        get => _noteTrip;
        private set
        {
            if (Set(ref _noteTrip, value))
                Raise(nameof(NoteOpen));
        }
    }

    public bool NoteOpen => _noteTrip is not null;
    public string NoteText { get => _noteText; set => Set(ref _noteText, value); }

    public void OpenNote(TripItem item)
    {
        foreach (var other in Trips)
            other.IsEditing = false;
        NoteText = item.Trip.Note ?? "";
        NoteTrip = item;
    }

    /// <summary>Закрывает заметку. Текст сохраняется всегда, пустой удаляет заметку.</summary>
    public void CloseNote()
    {
        if (_noteTrip is null)
            return;
        var trip = _noteTrip.Trip;
        var note = NoteText.Trim();
        NoteTrip = null;
        if (note == (trip.Note ?? ""))
            return;
        trip.Note = note.Length == 0 ? null : note;
        Save();
        Rebuild(_selectedDay!.Date);
    }

    public void Delete(TripItem item)
    {
        _data.Active.Trips.Remove(item.Trip);
        _deleted = item.Trip;
        if (item.Trip.IsShared)
            _data.DeletedRuns.Add(item.Trip.Id);
        RaiseUndo();
        Save();
        Rebuild(_selectedDay!.Date);
        _ = _shared?.Send();
    }

    public void UndoDelete()
    {
        if (_deleted is null)
            return;
        _data.Active.Trips.Add(_deleted);
        _data.DeletedRuns.Remove(_deleted.Id);
        Share(_deleted);
        var day = _data.DayOf(_deleted.Time);
        ForgetDeleted();
        Save();
        Rebuild(day);
        _ = _shared?.Send();
    }

    public void GoToToday() => Rebuild(Today);

    /// <summary>Вызывается по таймеру: если наступил новый день, переключается на него.</summary>
    public void CheckDayChange()
    {
        if (_shownToday == Today || Trips.Any(t => t.IsEditing))
            return;
        var wasOnToday = _selectedDay?.Date == _shownToday;
        Rebuild(wasOnToday ? Today : _selectedDay!.Date);
    }

    private void Save()
    {
        try
        {
            _store.Save(_data);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = Loc.T("Не получилось сохранить: {0}", e.Message);
        }
    }

    private void ForgetDeleted()
    {
        _deleted = null;
        RaiseUndo();
    }

    private void RaiseUndo()
    {
        Raise(nameof(UndoText));
        Raise(nameof(CanUndo));
    }

    private void Rebuild(DateOnly select)
    {
        _shownToday = Today;
        Raise(nameof(Greeting));
        var byDay = _data.Active.Trips.GroupBy(t => _data.DayOf(t.Time)).ToDictionary(g => g.Key, g => g.ToList());

        var bestDay = Math.Max(1, byDay.Values.Select(d => d.Sum(t => t.Amount)).DefaultIfEmpty().Max());

        _rebuilding = true;
        Days.Clear();
        foreach (var date in byDay.Keys.Append(_shownToday).Append(select).Distinct().OrderDescending())
        {
            var trips = byDay.GetValueOrDefault(date) ?? [];
            var total = trips.Sum(t => t.Amount);
            Days.Add(new DayItem(date, ShortTitle(date), Text.Trips(trips.Count), Text.Number(total), (double)total / bestDay));
        }
        _rebuilding = false;

        _selectedDay = Days.First(d => d.Date == select);
        Raise(nameof(SelectedDay));
        Raise(nameof(GrandTotal));
        ShowDay();
    }

    private void ShowDay()
    {
        var date = _selectedDay!.Date;
        var trips = _data.Active.Trips.Where(t => _data.DayOf(t.Time) == date).OrderBy(t => t.Time).ToList();

        var best = trips.Count == 0 ? 0 : trips.Max(t => t.Amount);

        Trips.Clear();
        for (var i = trips.Count - 1; i >= 0; i--)
        {
            var gap = i == 0 ? "" : Text.Gap(trips[i].Time - trips[i - 1].Time);
            Trips.Add(new TripItem(trips[i], i + 1, gap, trips.Count > 1 && trips[i].Amount == best));
        }

        var full = date.ToString(Loc.IsEnglish ? "dddd, MMMM d" : "dddd, d MMMM", Loc.Culture);
        if (date.Year != _shownToday.Year)
            full += (Loc.IsEnglish ? ", " : " ") + date.Year;
        DayTitle = date == _shownToday ? Loc.T("Сегодня, {0}", date.ToString(Loc.IsEnglish ? "MMMM d" : "d MMMM", Loc.Culture)) : char.ToUpper(full[0]) + full[1..];

        var total = trips.Sum(t => t.Amount);
        DayTotal = Text.Number(total);
        TripCount = trips.Count.ToString();
        Average = Text.Number(trips.Count == 0 ? 0 : (long)Math.Round((double)total / trips.Count));
        Best = Text.Number(best);

        Raise(nameof(DayTitle));
        Raise(nameof(DayTotal));
        Raise(nameof(TripCount));
        Raise(nameof(Average));
        Raise(nameof(Best));
        Raise(nameof(IsToday));
        Raise(nameof(IsPastDay));
        RaiseShared();
        if (_shared is not null && !_shared.Busy)
            _ = _shared.Load(date);
    }

    private string ShortTitle(DateOnly date)
    {
        if (date == _shownToday) return Loc.T("Сегодня");
        if (date == _shownToday.AddDays(-1)) return Loc.T("Вчера");
        var sameYear = date.Year == _shownToday.Year;
        return Loc.IsEnglish
            ? date.ToString(sameYear ? "ddd, MMM d" : "MMM d, yyyy", Loc.Culture)
            : date.ToString(sameYear ? "d MMMM, ddd" : "d MMM yyyy", Loc.Culture);
    }
}
