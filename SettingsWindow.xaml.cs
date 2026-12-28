using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace KidsTV;

public partial class SettingsWindow : Window
{
    readonly Settings settings;
    readonly ObservableCollection<Programme> rows;
    public bool ExitRequested { get; private set; }

    public SettingsWindow(Settings s)
    {
        InitializeComponent();
        settings = s;
        Grid.ItemsSource = rows = new(s.Programmes);
        DaysColumn.ItemsSource = Enum.GetValues<Days>();
        Pin.Text = s.Pin;
        Ads.Text = s.AdsFolder;
    }

    static string? PickFolder()
    {
        var dialog = new OpenFolderDialog();
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    void Add(object sender, RoutedEventArgs e)
    {
        if (PickFolder() is { } f) rows.Add(new Programme { Folder = f, Name = Path.GetFileName(f) });
    }
    void Remove(object sender, RoutedEventArgs e) { if (Grid.SelectedItem is Programme p) rows.Remove(p); }
    void PickAds(object sender, RoutedEventArgs e) { if (PickFolder() is { } f) Ads.Text = f; }
    void NoAds(object sender, RoutedEventArgs e) => Ads.Text = "";
    void Exit(object sender, RoutedEventArgs e) { ExitRequested = true; Close(); }

    void SaveClick(object sender, RoutedEventArgs e)
    {
        if (!Grid.CommitEdit(DataGridEditingUnit.Row, true))
        { MessageBox.Show(this, "Check your entries — one of the rows has an invalid value."); return; }
        if (string.IsNullOrWhiteSpace(Pin.Text))
        { MessageBox.Show(this, "Please set a parent PIN."); return; }
        var slots = new List<(TimeOnly From, TimeOnly To, Programme P)>();
        foreach (var p in rows)
        {
            if (!Programme.TryParseTime(p.Start, out var from) || !Programme.TryParseTime(p.End, out var to) || to <= from || p.EpisodesPerDay < 1)
            { MessageBox.Show(this, $"Check the times and episode count for {p.Name}. The end must be after the start, on the same day."); return; }
            var clash = slots.FirstOrDefault(x => from < x.To && to > x.From &&
                Enumerable.Range(0, 7).Any(i => p.AirsOn(DateTime.Today.AddDays(i)) && x.P.AirsOn(DateTime.Today.AddDays(i))));
            if (clash.P != null) { MessageBox.Show(this, $"{p.Name} overlaps {clash.P.Name}. Change one of the times."); return; }
            p.Start = from.ToString("HH:mm", CultureInfo.InvariantCulture);
            p.End = to.ToString("HH:mm", CultureInfo.InvariantCulture);
            slots.Add((from, to, p));
        }
        settings.Programmes = slots.OrderBy(x => x.From).Select(x => x.P).ToList();
        settings.AdsFolder = Ads.Text;
        settings.Pin = Pin.Text;
        settings.Save();
        Close();
    }
}
