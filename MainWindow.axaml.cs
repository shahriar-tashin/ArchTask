using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using ArchTask.Models;
using ArchTask.ViewModels;

namespace ArchTask;

public partial class MainWindow : Window
{
    public MainWindowViewModel Vm => (MainWindowViewModel)DataContext!;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
        Closing += (_, _) => Vm.Save();
        Focusable = true;

        // Clicking empty space drops keyboard focus (which also saves an open rename).
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            var source = e.Source as Visual;
            if (source?.FindAncestorOfType<TextBox>(true) is null &&
                source?.FindAncestorOfType<Button>(true) is null)
                Focus();
        }, RoutingStrategies.Tunnel);
    }

    // "+" next to a priority name: add a task to that priority
    private void OnAddToSection(object? sender, RoutedEventArgs e)
    {
        var button = (Button)sender!;
        var section = (PrioritySection)button.DataContext!;
        PromptForTitle(button, $"Add to {section.Name}…", title => Vm.AddTask(title, section.Priority));
    }

    // "+" under the tasks: popup with a text box and the priority list
    private void OnAddTask(object? sender, RoutedEventArgs e)
    {
        var box = new TextBox { PlaceholderText = "Add a task…" };
        var priorities = new ListBox
        {
            Background = Brushes.Transparent,
            ItemsSource = new[] { "Must do Now", "Have it Done", "Tasks" },
            SelectedIndex = (int)Priority.Tasks            // "Tasks" selected by default
        };

        var flyout = new Flyout
        {
            Content = new StackPanel { Width = 260, Spacing = 8, Children = { box, priorities } },
            Placement = PlacementMode.Center
        };

        flyout.Opened += (_, _) => box.Focus();
        box.KeyDown += (_, args) =>
        {
            if (args.Key == Key.Enter)
            {
                Vm.AddTask(box.Text ?? "", (Priority)priorities.SelectedIndex);
                flyout.Hide();
                args.Handled = true;
            }
            else if (args.Key == Key.Escape)
            {
                flyout.Hide();
                args.Handled = true;
            }
        };
        flyout.ShowAt(this);
    }

    /// <summary>Small popup centred in the window. Enter submits, Esc cancels.</summary>
    public void PromptForTitle(Control target, string watermark, Action<string> onSubmit)
    {
        var box = new TextBox { Width = 260, PlaceholderText = watermark };
        var flyout = new Flyout { Content = box, Placement = PlacementMode.Center };

        flyout.Opened += (_, _) => box.Focus();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                if (!string.IsNullOrWhiteSpace(box.Text)) onSubmit(box.Text);
                flyout.Hide();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                flyout.Hide();
                e.Handled = true;
            }
        };
        flyout.ShowAt(this);
    }
}
