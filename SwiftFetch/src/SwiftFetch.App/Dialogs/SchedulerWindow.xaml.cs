using System.Collections.ObjectModel;
using System.Windows;
using SwiftFetch.App.Core.Services;
using SwiftFetch.Engine.Core;

namespace SwiftFetch.App.Dialogs;

public partial class SchedulerWindow : Window
{
    private readonly SchedulerService _service;
    private readonly QueueService _queues;
    private readonly DownloadEngine _engine;
    private readonly ObservableCollection<Schedule> _items = new();

    public SchedulerWindow(SchedulerService service, QueueService queues, DownloadEngine engine)
    {
        InitializeComponent();
        _service = service;
        _queues = queues;
        _engine = engine;
        foreach (var schedule in service.Schedules) _items.Add(schedule);
        ScheduleList.ItemsSource = _items;
        QueuePicker.ItemsSource = queues.Queues;
        QueuePicker.SelectedValue = 1L;
    }

    private void ManageQueues_Click(object sender, RoutedEventArgs e)
    {
        new QueueManagerWindow(_queues, _engine) { Owner = this }.ShowDialog();
        QueuePicker.ItemsSource = null;
        QueuePicker.ItemsSource = _queues.Queues;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (!TimeSpan.TryParse(StartTime.Text, out var start) || !TimeSpan.TryParse(StopTime.Text, out var stop))
        {
            MessageBox.Show(this, "Enter start and stop times in HH:mm format.", "Scheduler", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (QueuePicker.SelectedItem is not DownloadQueue queue || string.IsNullOrWhiteSpace(ScheduleName.Text))
        {
            MessageBox.Show(this, "Enter a schedule name and choose a queue.", "Scheduler", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var schedule = new Schedule
        {
            Name = ScheduleName.Text.Trim(),
            QueueId = queue.Id,
            Enabled = true,
            StartTime = start,
            StopTime = stop,
            Days = Enum.GetValues<DayOfWeek>()
        };
        _service.Add(schedule); _items.Add(schedule);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (ScheduleList.SelectedItem is Schedule schedule)
        {
            _service.Remove(schedule.Id);
            _items.Remove(schedule);
        }
    }
}
