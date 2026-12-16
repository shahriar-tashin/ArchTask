using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using ArchTask.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ArchTask.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    // On Linux: ~/.config/ArchTask/tasks.json
    private static readonly string SavePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ArchTask", "tasks.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public ObservableCollection<PrioritySection> Sections { get; } = new()
    {
        new(Priority.MustDoNow, "Must do Now"),
        new(Priority.HaveItDone, "Have it Done"),
        new(Priority.Tasks, "Tasks"),
    };

    /// <summary>Finished top-level tasks. They go back to their priority when unchecked.</summary>
    public ObservableCollection<TaskItem> Completed { get; } = new();

    public bool HasCompleted => Completed.Count > 0;

    [ObservableProperty] private bool _isCompletedExpanded;

    private CancellationTokenSource? _saveCts;

    public MainWindowViewModel()
    {
        Load();
        foreach (var section in Sections)
        {
            section.Tasks.CollectionChanged += (_, _) => { Reindex(section); ScheduleSave(); };
        }
        Completed.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasCompleted)); ScheduleSave(); };
        TaskItem.Changed += ScheduleSave;
        // Deferred so the checkbox finishes its click before its row is moved away.
        TaskItem.DoneChanged += t => Dispatcher.UIThread.Post(() => Relocate(t));
    }

    [RelayCommand]
    private void ToggleCompleted() => IsCompletedExpanded = !IsCompletedExpanded;

    /// <summary>Deletes every completed task, no confirmation.</summary>
    [RelayCommand]
    private void ClearCompleted() => Completed.Clear();

    private void Relocate(TaskItem t)
    {
        if (t.Parent is not null) return;
        var section = Sections[(int)t.Priority];

        if (t.IsDone && section.Tasks.Contains(t))
        {
            section.Tasks.Remove(t);
            Completed.Add(t);
        }
        else if (!t.IsDone && Completed.Contains(t))
        {
            Completed.Remove(t);
            // back to its old position (Index is kept while it sits in Completed)
            section.Tasks.Insert(Math.Clamp(t.Index, 0, section.Tasks.Count), t);
        }
    }

    public void AddTask(string title, Priority priority)
    {
        title = title.Trim();
        if (title.Length == 0) return;
        var section = Sections[(int)priority];
        var task = new TaskItem { Title = title, Priority = priority, Index = section.Tasks.Count };
        task.Init();
        section.Tasks.Add(task);
    }

    public void Delete(TaskItem task)
    {
        if (task.Parent is { } parent) parent.SubTasks.Remove(task);
        else if (!Completed.Remove(task)) Sections[(int)task.Priority].Tasks.Remove(task);
    }

    private static void Reindex(PrioritySection section)
    {
        for (int i = 0; i < section.Tasks.Count; i++)
            if (section.Tasks[i].Index != i) section.Tasks[i].Index = i;
    }

    // ---------- persistence ----------

    private void Load()
    {
        if (!File.Exists(SavePath)) return;
        try
        {
            var items = JsonSerializer.Deserialize<List<TaskItem>>(File.ReadAllText(SavePath), JsonOptions) ?? new();
            foreach (var t in items) t.Init();
            foreach (var t in items.Where(t => !t.IsDone).OrderBy(t => t.Index))
                Sections[(int)t.Priority].Tasks.Add(t);
            foreach (var t in items.Where(t => t.IsDone))
                Completed.Add(t);
        }
        catch
        {
            // Unreadable file: keep a backup instead of silently overwriting it.
            try { File.Copy(SavePath, SavePath + ".bak", true); } catch { }
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
            var data = Sections.SelectMany(s => s.Tasks).Concat(Completed).ToList();
            var tmp = SavePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(data, JsonOptions));
            File.Move(tmp, SavePath, true);
        }
        catch { /* ignore IO errors */ }
    }

    private async void ScheduleSave()
    {
        _saveCts?.Cancel();
        _saveCts = new CancellationTokenSource();
        try
        {
            await Task.Delay(300, _saveCts.Token);
            Save();
        }
        catch (TaskCanceledException) { }
    }
}
