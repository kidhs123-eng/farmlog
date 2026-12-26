using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Markup;

namespace FarmLog;

/// <summary>Язык интерфейса. Ключом перевода служит русский текст.</summary>
public sealed class Loc : INotifyPropertyChanged
{
    public const string Russian = "ru", English = "en";

    private static readonly CultureInfo RuCulture = CultureInfo.GetCultureInfo("ru-RU");
    private static readonly CultureInfo EnCulture = CultureInfo.GetCultureInfo("en-US");
    private string _language = SystemDefault();

    public static Loc Instance { get; } = new();
    public static bool IsEnglish => Instance.Language == English;
    public static CultureInfo Culture => IsEnglish ? EnCulture : RuCulture;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Language
    {
        get => _language;
        set
        {
            value = value == English ? English : Russian;
            if (_language == value)
                return;
            _language = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
        }
    }

    /// <summary>Язык для нового журнала: русский, если он близок системе, иначе английский.</summary>
    public static string SystemDefault() =>
        new[] { CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture }
            .Any(c => c.TwoLetterISOLanguageName is "ru" or "uk" or "be" or "kk") ? Russian : English;

    public static string T(string russian) =>
        IsEnglish && En.TryGetValue(russian, out var english) ? english : russian;

    public static string T(string russian, params object[] args) => string.Format(Culture, T(russian), args);

    private static readonly Dictionary<string, string> En = new()
    {
        ["Журнал фарма"] = "Farm Log",
        ["ЖУРНАЛ ФАРМА"] = "FARM LOG",
        ["Аномальная икра"] = "Anomalous Caviar",
        ["Игрок #{0}"] = "Player #{0}",

        ["Держать поверх игры"] = "Keep on top of the game",
        ["Настройки"] = "Settings",
        ["Свернуть"] = "Minimize",
        ["Развернуть"] = "Maximize",
        ["Закрыть"] = "Close",

        ["Сменить персонажа"] = "Switch character",
        ["Персонаж"] = "Character",
        ["Персонаж: {0}"] = "Character: {0}",
        ["Персонажи"] = "Characters",
        ["Закрыть список"] = "Close list",
        ["Сегодня на всех персонажах"] = "Today across all characters",
        ["Никнейм нового персонажа"] = "New character nickname",
        ["Новый никнейм"] = "New nickname",
        ["ДОБАВИТЬ"] = "ADD",
        ["Переименовать"] = "Rename",
        ["Удалить персонажа"] = "Delete character",
        ["Персонаж «{0}» уже есть"] = "Character “{0}” already exists",
        ["Удалить {0}?"] = "Delete {0}?",
        ["Удалить {0} и всю историю ({1})?"] = "Delete {0} and all history ({1})?",
        ["За всё время {0}"] = "All time {0}",
        ["{0}, сегодня {1}"] = "{0}, today {1}",
        ["сегодня"] = "today",

        ["Дни"] = "Days",
        ["За всё время"] = "All time",
        ["Сегодня"] = "Today",
        ["Вчера"] = "Yesterday",
        ["Сегодня, {0}"] = "Today, {0}",
        ["Ходок"] = "Runs",
        ["В среднем"] = "Average",
        ["Лучшая"] = "Best",
        ["Сколько вынес"] = "Amount brought back",
        ["Сколько вынес?"] = "How much did you bring?",
        ["ЗАПИСАТЬ"] = "LOG RUN",
        ["ВЕРНУТЬСЯ К СЕГОДНЯ"] = "BACK TO TODAY",
        ["Ходка на {0} удалена"] = "Run of {0} deleted",
        ["ВЕРНУТЬ"] = "UNDO",
        ["Ходка {0}, {1}, {2}"] = "Run {0}, {1}, {2}",
        ["Вместе: {0}"] = "Together: {0}",
        ["Сумма всех, кто записывает на этого персонажа"] = "Total from everyone logging runs for this character",
        ["Discord: подключаюсь"] = "Discord: connecting",
        ["Discord: подключён"] = "Discord: connected",
        ["Discord: нет связи"] = "Discord: no connection",
        ["Discord: нет связи, ждут отправки: {0}"] = "Discord: no connection, waiting to send: {0}",
        ["Ходка {0}"] = "Run {0}",
        ["Заметка"] = "Note",
        ["Открыть заметку"] = "Open note",
        ["Например: где фармил, с кем, что помешало"] = "For example: where you farmed, who with, what went wrong",
        ["Новое количество"] = "New amount",
        ["Исправить"] = "Edit",
        ["Сохранить"] = "Save",
        ["СОХРАНИТЬ"] = "SAVE",
        ["Удалить"] = "Delete",
        ["УДАЛИТЬ"] = "DELETE",
        ["ОТМЕНА"] = "CANCEL",

        ["Что фармишь"] = "What you farm",
        ["Раньше"] = "Earlier",
        ["Позже"] = "Later",
        ["Новый день начинается в"] = "A new day starts at",
        ["Ночные ходки до этого времени идут в предыдущий день."] = "Runs before this time count toward the previous day.",
        ["Новогоднее оформление"] = "New Year theme",
        ["Язык"] = "Language",
        ["ВКЛ"] = "ON",
        ["ВЫКЛ"] = "OFF",
        ["ГОТОВО"] = "DONE",

        ["Впиши количество целым числом, например 250"] = "Enter the amount as a whole number, for example 250",
        ["Количество должно быть целым числом"] = "The amount must be a whole number",
        ["Не получилось сохранить: {0}"] = "Could not save: {0}",
        ["Не получилось открыть файл с записями:"] = "Could not open the records file:",
        ["Файл с записями был повреждён, загружена предыдущая копия. Проверь последнюю ходку."] =
            "The records file was damaged, so the previous copy was loaded. Check your latest run.",
        ["Файл с записями повреждён. Его копия сохранена рядом, журнал начат заново."] =
            "The records file is damaged. A copy was kept next to it and a new log was started.",
    };
}

/// <summary>Перевод в разметке: {l:Tr 'Дни'}. Обновляется сразу при смене языка.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension(string text) : MarkupExtension
{
    [ConstructorArgument("text")]
    public string Text { get; set; } = text;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding(nameof(Loc.Language)) { Source = Loc.Instance, Converter = Translate.Instance, ConverterParameter = Text, Mode = BindingMode.OneWay }
            .ProvideValue(serviceProvider);

    private sealed class Translate : IValueConverter
    {
        public static readonly Translate Instance = new();
        public object Convert(object value, Type type, object parameter, CultureInfo culture) => Loc.T((string)parameter);
        public object ConvertBack(object value, Type type, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
