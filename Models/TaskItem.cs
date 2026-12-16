using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ArchTask.Models;

public enum Priority { MustDoNow = 0, HaveItDone = 1, Tasks = 2 }

/// <summary>
/// A task. Sub-tasks are just more TaskItems, so the model is recursive.
/// The UI limits nesting to: task -> sub-task -> sub-sub-task (Depth 0..2).
/// </summary>
public partial class TaskItem : ObservableObject
{
    public const int MaxDepth = 2;

    /// <summary>Raised whenever something that gets saved changes.</summary>
    public static event Action? Changed;

    /// <summary>Raised when a top-level task is checked or unchecked.</summary>
    public static event Action<TaskItem>? DoneChanged;

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private Priority _priority = Priority.Tasks;
    [ObservableProperty] private int _index;           // position inside its priority (or inside its parent)
    [ObservableProperty] private bool _isExpanded = true;
    [ObservableProperty] [property: JsonIgnore] private bool _isEditing;   // UI only, never saved

    public ObservableCollection<TaskItem> SubTasks { get; set; } = new();

    [JsonIgnore] public TaskItem? Parent { get; private set; }
    [JsonIgnore] public int Depth => Parent is null ? 0 : Parent.Depth + 1;
    [JsonIgnore] public bool CanAddSubTask => Depth < MaxDepth;
    [JsonIgnore] public bool HasSubTasks => SubTasks.Count > 0;

    /// <summary>0-100. With sub-tasks it is the average of their progress.</summary>
    [JsonIgnore]
    public int Progress => HasSubTasks
        ? (int)Math.Round(SubTasks.Average(s => s.Progress))
        : (IsDone ? 100 : 0);

    [JsonIgnore] public string ProgressText => $"{Progress}%";

    private bool _syncing;

    public TaskItem() { }

    /// <summary>Wires up parent links and change tracking. Call after creating or loading.</summary>
    public void Init(TaskItem? parent = null)
    {
        Parent = parent;
        SubTasks.CollectionChanged -= OnSubTasksChanged;
        SubTasks.CollectionChanged += OnSubTasksChanged;
        foreach (var s in SubTasks)
        {
            s.Init(this);
            s.PropertyChanged -= OnChildChanged;
            s.PropertyChanged += OnChildChanged;
        }
    }

    public void AddSubTask(string title)
    {
        if (!CanAddSubTask || string.IsNullOrWhiteSpace(title)) return;
        SubTasks.Add(new TaskItem { Title = title.Trim() });
        IsExpanded = true;
    }

    partial void OnIsDoneChanged(bool value)
    {
        if (!_syncing && HasSubTasks)
        {
            _syncing = true;
            foreach (var s in SubTasks) s.IsDone = value;
            _syncing = false;
        }
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
        if (Parent is null) DoneChanged?.Invoke(this);
    }

    private void OnSubTasksChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // A Move (drag and drop reorder) only changes the order, nothing to re-wire.
        if (e.Action != NotifyCollectionChangedAction.Move)
        {
            if (e.OldItems != null)
                foreach (TaskItem t in e.OldItems) t.PropertyChanged -= OnChildChanged;
            if (e.NewItems != null)
                foreach (TaskItem t in e.NewItems)
                {
                    t.Init(this);
                    t.PropertyChanged += OnChildChanged;
                }
        }

        for (int i = 0; i < SubTasks.Count; i++)
            if (SubTasks[i].Index != i) SubTasks[i].Index = i;

        OnPropertyChanged(nameof(HasSubTasks));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
        if (HasSubTasks) SyncDoneFromChildren();
        Changed?.Invoke();
    }

    private void OnChildChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(Progress)) return;
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
        if (!_syncing) SyncDoneFromChildren();
    }

    private void SyncDoneFromChildren()
    {
        var all = SubTasks.All(x => x.IsDone);
        if (IsDone == all) return;
        _syncing = true;
        IsDone = all;
        _syncing = false;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(Title) or nameof(IsDone) or nameof(Priority)
            or nameof(Index) or nameof(IsExpanded))
            Changed?.Invoke();
    }
}

public class PrioritySection : ObservableObject
{
    public Priority Priority { get; }
    public string Name { get; }
    public ObservableCollection<TaskItem> Tasks { get; } = new();

    /// <summary>When false the whole section (title included) is hidden.</summary>
    public bool HasTasks => Tasks.Count > 0;

    public PrioritySection(Priority priority, string name)
    {
        Priority = priority;
        Name = name;
        Tasks.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasTasks));
    }
}
