using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LibVLCSharp.Shared;
namespace KidsTV;

public partial class MainWindow : Window
{
    readonly LibVLC vlc;
    readonly MediaPlayer player;
    readonly Dictionary<string, TimeSpan> lengths = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    Settings settings = Settings.Load();
    Airing? current;
    bool parentBusy, allowExit;

    public MainWindow()
    {
        InitializeComponent();
        Core.Initialize();
        vlc = new LibVLC();
        player = new MediaPlayer(vlc) { EnableKeyInput = false, EnableMouseInput = false };
        // Catches keys in this window and in VideoView's overlay window.
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler(OnKey));
        timer.Tick += (_, _) => Tick();
        Loaded += async (_, _) =>
        {
            Screen.MediaPlayer = player;
            if (settings.Programmes.Count == 0)
            {
                await OpenSettings();
            }
            else
            {
                await Scan();
                if (!allowExit) timer.Start();
            }
        };
    }

    async Task Scan()
    {
        OffAir.Visibility = Visibility.Visible;
        Next.Text = "Getting shows ready…";
        var all = settings.Programmes.Select(p => p.Folder).Append(settings.AdsFolder)
            .SelectMany(Schedule.Files)
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var file in all.Where(f => !lengths.ContainsKey(f)).ToList())
        {
            if (allowExit) return;
            try
            {
                using var media = new Media(vlc, file, FromType.FromPath);
                await media.Parse(MediaParseOptions.ParseLocal, timeout: 5000);
                if (media.Duration > 0) lengths[file] = TimeSpan.FromMilliseconds(media.Duration);
            }
            catch
            {
                // Skip unreadable or broken media files.
            }
        }
    }

    void Tick()
    {
        var now = DateTime.Now;
        var currentTime = TimeOnly.FromDateTime(now);
        var airing = Schedule.Now(settings, lengths, now);
        OffAir.Visibility = airing == null ? Visibility.Visible : Visibility.Collapsed;
        var next = settings.Programmes
            .Where(p => p.AirsOn(now) && Programme.TryParseTime(p.Start, out var t) && t > currentTime)
            .Select(p => (Programme: p, Start: Programme.TryParseTime(p.Start, out var t) ? t : default))
            .OrderBy(x => x.Start)
            .Select(x => x.Programme)
            .FirstOrDefault();
        Next.Text = next == null ? "No more shows today" : $"{next.Name} starts at {next.Start}";

        if (airing == current) return;
        current = airing;
        if (airing == null) { player.Stop(); return; }
        using var media = new Media(vlc, airing.Path, FromType.FromPath);
        // Join part-way through, like real TV.
        var offset = Math.Max(0, (now - airing.Start).TotalSeconds);
        media.AddOption(":start-time=" + offset.ToString("F0", CultureInfo.InvariantCulture));
        player.Play(media);
    }

    async void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.System && e.SystemKey == Key.F4)
        {
            if (!parentBusy) e.Handled = true;
            return;
        }
        if (e.Key != Key.P || parentBusy) return;
        e.Handled = true;
        parentBusy = true;
        try
        {
            var box = new PasswordBox { Margin = new Thickness(12), FontSize = 20 };
            var ok = new Button { Content = "Unlock", IsDefault = true, Margin = new Thickness(12, 0, 12, 12) };
            var panel = new StackPanel();
            panel.Children.Add(box);
            panel.Children.Add(ok);
            var ask = new Window { Title = "Parent PIN", Content = panel, Width = 280, SizeToContent = SizeToContent.Height,
                Owner = this, Topmost = true, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            ok.Click += (_, _) => ask.DialogResult = true;
            ask.Loaded += (_, _) => box.Focus();
            if (ask.ShowDialog() == true && box.Password == settings.Pin) await OpenSettings();
        }
        finally
        {
            parentBusy = false;
        }
    }

    async Task OpenSettings()
    {
        parentBusy = true;
        try
        {
            timer.Stop();
            player.Stop();
            var window = new SettingsWindow(Settings.Load()) { Owner = this, Topmost = true };
            window.ShowDialog();
            if (window.ExitRequested) { allowExit = true; Close(); return; }
            settings = Settings.Load();
            current = null;
            await Scan();
            if (!allowExit) timer.Start();
        }
        finally
        {
            parentBusy = false;
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = !allowExit;
        if (allowExit)
        {
            timer.Stop();
            Screen.MediaPlayer = null;
            player.Dispose();
            vlc.Dispose();
        }
        base.OnClosing(e);
    }
}
