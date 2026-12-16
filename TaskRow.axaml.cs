using System;
using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ArchTask.Models;

namespace ArchTask;

public partial class TaskRow : UserControl
{
    private const double DragThreshold = 5;
    private const double IndentPerLevel = 26;
    private bool _pencilPressed;

    // drag state
    private Point _start;
    private bool _pressed, _dragging;
    private ItemsControl? _items;
    private ObservableCollection<TaskItem>? _list;
    private Control? _container;
    private int _oldIndex;

    public TaskRow()
    {
        InitializeComponent();

        // Tunnel = runs before the button handles the press, so the flag is set
        // before the text box loses focus.
        EditButton.AddHandler(PointerPressedEvent, (_, _) => _pencilPressed = true, RoutingStrategies.Tunnel);

        // Indent by nesting level (task 0, sub-task 1, sub-sub-task 2)
        DataContextChanged += (_, _) =>
        {
            if (DataContext is TaskItem t)
                RowRoot.Margin = new Thickness(t.Depth * IndentPerLevel, 2, 0, 2);
        };
    }

    private TaskItem Task => (TaskItem)DataContext!;
    private MainWindow Window => (MainWindow)TopLevel.GetTopLevel(this)!;

    // ---------- buttons ----------

    private void OnAddSubTask(object? sender, RoutedEventArgs e) =>
        Window.PromptForTitle((Control)sender!, "New sub-task…", title => Task.AddSubTask(title));

    private void OnDelete(object? sender, RoutedEventArgs e) => Window.Vm.Delete(Task);

    private void OnToggleExpand(object? sender, RoutedEventArgs e) => Task.IsExpanded = !Task.IsExpanded;

    // ---------- rename (text box replaces the title) ----------

    private void OnEdit(object? sender, RoutedEventArgs e)
    {
        _pencilPressed = false;
        if (Task.IsEditing) { CommitEdit(); return; }   // pencil doubles as "save"

        EditBox.Text = Task.Title;
        Task.IsEditing = true;
        Dispatcher.UIThread.Post(() => { EditBox.Focus(); EditBox.SelectAll(); }, DispatcherPriority.Input);
    }

    private void OnEditKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { CommitEdit(); e.Handled = true; }
        else if (e.Key == Key.Escape) { Task.IsEditing = false; e.Handled = true; }   // cancel
    }

    private void OnEditLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_pencilPressed) return;   // the pencil's own click will save
        CommitEdit();
    }

    private void OnEditCaptureLost(object? sender, PointerCaptureLostEventArgs e) => _pencilPressed = false;

    private void CommitEdit()
    {
        if (!Task.IsEditing) return;
        var text = EditBox.Text?.Trim();
        if (!string.IsNullOrEmpty(text)) Task.Title = text;   // empty = keep the old title
        Task.IsEditing = false;
    }

    // ---------- drag to reorder (within the same list only) ----------

    private void OnTitlePressed(object? sender, PointerPressedEventArgs e)
    {
        if (Task.IsEditing || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        _items = this.FindAncestorOfType<ItemsControl>();
        _list = _items?.ItemsSource as ObservableCollection<TaskItem>;
        if (_items is null || _list is null) return;

        _oldIndex = _list.IndexOf(Task);
        _container = _items.ContainerFromIndex(_oldIndex);
        if (_container is null) return;

        _start = e.GetPosition(Window);
        _pressed = true;
        _dragging = false;
        e.Pointer.Capture((IInputElement)sender!);
    }

    private void OnTitleMoved(object? sender, PointerEventArgs e)
    {
        if (!_pressed || _container is null) return;

        var dy = e.GetPosition(Window).Y - _start.Y;
        if (!_dragging)
        {
            if (Math.Abs(dy) < DragThreshold) return;
            _dragging = true;
            _container.Opacity = 0.7;
            _container.ZIndex = 1;
        }
        _container.RenderTransform = new TranslateTransform(0, dy);   // follows the pointer
    }

    private void OnTitleReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressed) return;

        var items = _items;
        var list = _list;
        var old = _oldIndex;
        var newIndex = old;

        if (_dragging && items is not null && list is not null && _container is not null)
        {
            var dy = e.GetPosition(Window).Y - _start.Y;
            var center = _container.Bounds.Y + _container.Bounds.Height / 2 + dy;

            // new position = number of other siblings whose centre is above the dragged centre
            newIndex = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (i == old) continue;
                var c = items.ContainerFromIndex(i);
                if (c is not null && c.Bounds.Y + c.Bounds.Height / 2 < center) newIndex++;
            }
        }

        var wasDragging = _dragging;
        Reset(e.Pointer);

        if (wasDragging && list is not null && newIndex != old)
            list.Move(old, newIndex);   // indexes are updated and saved automatically
    }

    private void OnTitleCaptureLost(object? sender, PointerCaptureLostEventArgs e) => Reset();

    private void Reset(IPointer? pointer = null)
    {
        if (_container is not null)
        {
            _container.RenderTransform = null;
            _container.Opacity = 1;
            _container.ZIndex = 0;
        }
        _pressed = _dragging = false;
        _container = null;
        pointer?.Capture(null);
    }
}
