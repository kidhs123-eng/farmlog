using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace FarmLog;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(20) };

    public MainWindow(MainViewModel model)
    {
        _model = model;
        DataContext = model;
        InitializeComponent();

        _timer.Tick += (_, _) =>
        {
            _model.CheckDayChange();
            _model.Sync();
        };
        _timer.Start();

        // Переключился из игры, и сразу можно печатать число.
        Activated += (_, _) =>
        {
            _model.CheckDayChange();
            FocusAmount();
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Прямые углы окна, как у панелей в игре (Windows 11 скругляет их сама).
        var square = 1;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref square, sizeof(int));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _model.CloseNote(); // недописанная заметка не теряется
        base.OnClosing(e);
    }

    private void FocusAmount()
    {
        if (_model.IsToday && !_model.SettingsOpen && !_model.ProfilesOpen && !_model.NoteOpen && !_model.Trips.Any(t => t.IsEditing))
            Dispatcher.BeginInvoke(() => AmountBox.Focus(), DispatcherPriority.Input);
    }

    private void AddTrip(object sender, RoutedEventArgs e) => AddTrip();

    private void AddTrip()
    {
        if (_model.AddTrip())
            FlashTotal();
        FocusAmount();
    }

    /// <summary>Итог коротко вспыхивает зелёным: видно, что ходка записалась.</summary>
    private void FlashTotal()
    {
        var good = ((SolidColorBrush)FindResource("Good")).Color;
        var ink = ((SolidColorBrush)FindResource("Ink")).Color;
        var brush = new SolidColorBrush(ink);
        DayTotalText.Foreground = brush;
        brush.BeginAnimation(SolidColorBrush.ColorProperty,
            new ColorAnimation(good, ink, TimeSpan.FromMilliseconds(900)) { FillBehavior = FillBehavior.Stop });
    }

    private void AmountKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        AddTrip();
        e.Handled = true;
    }

    /// <summary>Случайные клавиши из игры не попадают в поле с числом.</summary>
    private void DigitsOnly(object sender, TextCompositionEventArgs e) =>
        e.Handled = !e.Text.All(char.IsAsciiDigit);

    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void ToggleMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void GoToToday(object sender, RoutedEventArgs e)
    {
        _model.GoToToday();
        FocusAmount();
    }

    private static TripItem ItemOf(object sender) => (TripItem)((FrameworkElement)sender).DataContext;

    private void EditTrip(object sender, RoutedEventArgs e) => _model.BeginEdit(ItemOf(sender));

    private void SaveTrip(object sender, RoutedEventArgs e) => _model.CommitEdit(ItemOf(sender));

    private void DeleteTrip(object sender, RoutedEventArgs e) => _model.Delete(ItemOf(sender));

    private void UndoDelete(object sender, RoutedEventArgs e) => _model.UndoDelete();

    private void OpenNote(object sender, RoutedEventArgs e)
    {
        _model.OpenNote(ItemOf(sender));
        Dispatcher.BeginInvoke(() =>
        {
            NoteBox.Focus();
            NoteBox.CaretIndex = NoteBox.Text.Length;
        }, DispatcherPriority.Input);
    }

    private void CloseNote(object sender, RoutedEventArgs e) => CloseNote();

    private void CloseNote()
    {
        _model.CloseNote();
        FocusAmount();
    }

    private void NoteKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        CloseNote();
        e.Handled = true;
    }

    private void EditKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            _model.CommitEdit(ItemOf(sender));
        else if (e.Key == Key.Escape)
            ItemOf(sender).IsEditing = false;
        else
            return;
        e.Handled = true;
    }

    private void EditShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is not true)
            return;
        var box = (TextBox)sender;
        Dispatcher.BeginInvoke(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void OpenProfiles(object sender, RoutedEventArgs e)
    {
        _model.ProfilesOpen = true;
        Dispatcher.BeginInvoke(() => NewProfileBox.Focus(), DispatcherPriority.Input);
    }

    private void CloseProfiles(object sender, RoutedEventArgs e) => CloseProfiles();

    private void CloseProfiles()
    {
        _model.ProfilesOpen = false;
        FocusAmount();
    }

    private void ProfilesKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        CloseProfiles();
        e.Handled = true;
    }

    private static ProfileItem ProfileOf(object sender) => (ProfileItem)((FrameworkElement)sender).DataContext;

    private void PickProfile(object sender, RoutedEventArgs e)
    {
        _model.OpenProfile(ProfileOf(sender));
        FocusAmount();
    }

    private void AddProfile(object sender, RoutedEventArgs e)
    {
        _model.AddProfile();
        NewProfileBox.Focus();
    }

    private void NewProfileKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        _model.AddProfile();
        e.Handled = true;
    }

    private void RenameProfile(object sender, RoutedEventArgs e) => _model.BeginRename(ProfileOf(sender));

    private void SaveProfileName(object sender, RoutedEventArgs e) => _model.CommitRename(ProfileOf(sender));

    private void ProfileEditKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            _model.CommitRename(ProfileOf(sender));
        else if (e.Key == Key.Escape)
            ProfileOf(sender).IsEditing = false;
        else
            return;
        e.Handled = true;
    }

    private void AskDeleteProfile(object sender, RoutedEventArgs e) => _model.AskDelete(ProfileOf(sender));

    private void CancelDeleteProfile(object sender, RoutedEventArgs e) => ProfileOf(sender).IsDeleting = false;

    private void ConfirmDeleteProfile(object sender, RoutedEventArgs e) => _model.DeleteProfile(ProfileOf(sender));

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        _model.SettingsOpen = true;
        Dispatcher.BeginInvoke(() =>
        {
            ResourceBox.Focus();
            ResourceBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void CloseSettings(object sender, RoutedEventArgs e) => CloseSettings();

    private void SettingsKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Enter))
            return;
        CloseSettings();
        e.Handled = true;
    }

    private void CloseSettings()
    {
        var binding = ResourceBox.GetBindingExpression(TextBox.TextProperty)!;
        binding.UpdateSource();
        binding.UpdateTarget();
        _model.SettingsOpen = false;
        FocusAmount();
    }

    private void DayStartEarlier(object sender, RoutedEventArgs e) => _model.ShiftDayStart(-1);

    private void DayStartLater(object sender, RoutedEventArgs e) => _model.ShiftDayStart(1);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
