using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

internal static class MonitoringTaskRefresh
{
    internal static async Task SynchronizeAsync(IReadOnlyList<MonitoringTaskDraft> diskTasks,
        MonitoringCoordinator coordinator, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(diskTasks);
        ArgumentNullException.ThrowIfNull(coordinator);

        var onDisk = diskTasks.ToDictionary(task => task.TaskId);
        var protectedTasks = coordinator.States
            .Where(state => state.CollectionState is MonitoringCollectionState.Starting
                or MonitoringCollectionState.Waiting or MonitoringCollectionState.Collecting)
            .Select(state => state.TaskId).ToHashSet();
        foreach (var capture in coordinator.PendingCaptures)
            protectedTasks.Add(capture.Capture.Definition.TaskId);

        foreach (var current in coordinator.Definitions.Where(task => !onDisk.ContainsKey(task.TaskId)))
        {
            token.ThrowIfCancellationRequested();
            if (!protectedTasks.Contains(current.TaskId))
                await coordinator.RemoveTaskAsync(current.TaskId, token);
        }

        var inMemory = coordinator.Definitions.ToDictionary(task => task.TaskId);
        foreach (var task in diskTasks)
        {
            token.ThrowIfCancellationRequested();
            if (!inMemory.TryGetValue(task.TaskId, out var current))
                await coordinator.AddTaskAsync(task, token);
            else if (!protectedTasks.Contains(task.TaskId)
                     && (!current.Points.SequenceEqual(task.Points)
                         || !Equals(current with { Points = task.Points }, task)))
                await coordinator.UpdateTaskAsync(task, token);
        }
    }
}
