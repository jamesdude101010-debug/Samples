using System.Windows;
using System.Windows.Controls;
using SwiftFetch.App.Core.Services;
using SwiftFetch.Engine.Core;

namespace SwiftFetch.App.Dialogs;

public partial class QueueManagerWindow : Window
{
    private readonly QueueService _queues;
    private readonly DownloadEngine _engine;

    public QueueManagerWindow(QueueService queues, DownloadEngine engine)
    {
        InitializeComponent();
        _queues = queues;
        _engine = engine;
        RefreshQueues();
    }

    private void RefreshQueues()
    {
        var selectedId = (QueueList.SelectedItem as DownloadQueue)?.Id;
        QueueList.ItemsSource = _queues.Queues;
        QueueList.SelectedItem = _queues.Get(selectedId ?? 1);
    }

    private void QueueList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (QueueList.SelectedItem is not DownloadQueue queue) return;
        QueueName.Text = queue.Name;
        QueueLimit.Text = queue.MaxConcurrent.ToString();
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        if (!TryReadFields(out var name, out var limit)) return;
        _queues.Add(name, limit);
        RefreshQueues();
    }

    private void Update_Click(object sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedItem is not DownloadQueue queue || !TryReadFields(out var name, out var limit)) return;
        if (!_queues.Update(queue with { Name = name, MaxConcurrent = limit }))
        {
            MessageBox.Show(this, "The queue could not be updated.", "Manage queues", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        RefreshQueues();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedItem is not DownloadQueue queue) return;
        if (_engine.Jobs.Any(job => job.Snapshot().QueueId == queue.Id))
        {
            MessageBox.Show(this, "Move or remove downloads from this queue before deleting it.", "Manage queues", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!_queues.Remove(queue.Id))
        {
            MessageBox.Show(this, "The built-in queues cannot be deleted.", "Manage queues", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        RefreshQueues();
    }

    private void Start_Click(object sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedItem is DownloadQueue queue) _engine.ResumeQueue(queue.Id);
    }

    private async void Stop_Click(object sender, RoutedEventArgs e)
    {
        if (QueueList.SelectedItem is DownloadQueue queue) await _engine.PauseQueueAsync(queue.Id);
    }

    private bool TryReadFields(out string name, out int limit)
    {
        name = QueueName.Text.Trim();
        limit = 0;
        if (string.IsNullOrWhiteSpace(name) || !int.TryParse(QueueLimit.Text, out limit) || limit < 0)
        {
            MessageBox.Show(this, "Enter a queue name and a non-negative active-download limit.", "Manage queues", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        return true;
    }
}
