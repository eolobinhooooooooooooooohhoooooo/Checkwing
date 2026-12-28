using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;

namespace Checkwing;

public partial class MainWindow : Window
{
    private readonly Checklist checklist;

    [STAThread]
    public static void Main()
    {
        using var instance = new Mutex(true, @"Local\Checkwing", out var first);
        if (!first)
        {
            MessageBox.Show("Checkwing is already open.", "Checkwing");
            return;
        }

        var folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var path = Path.Combine(folder, "Checkwing", "tasks.json");
        Checklist checklist;
        try
        {
            checklist = new Checklist(path);
        }
        catch (Exception error) when (IsStorageError(error))
        {
            MessageBox.Show($"Could not open your checklist. Check the file and its backup:\n\n{path}\n{path}.bak",
                "Checkwing", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var app = new Application();
        app.Run(new MainWindow(checklist));
    }

    internal MainWindow(Checklist checklist)
    {
        InitializeComponent();
        this.checklist = checklist;
        RefreshTasks();
        UpdateDate();
        var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        clock.Tick += (_, _) => UpdateDate();
        clock.Start();
        Closed += (_, _) => clock.Stop();
        Loaded += (_, _) => NewTask.Focus();
        Closing += (_, _) => NewTask.Focus();
    }

    private void UpdateDate() =>
        DateLabel.Text = DateTime.Now.ToString("dddd, MMMM d", CultureInfo.InvariantCulture);

    private static bool IsStorageError(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException
            or SerializationException or XmlException;

    private bool TrySave(Action change)
    {
        try
        {
            change();
            return true;
        }
        catch (Exception error) when (IsStorageError(error))
        {
            MessageBox.Show(this, "Could not save this change. Check your disk space and folder permissions.",
                "Checkwing", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private void RefreshTasks()
    {
        var active = Active.IsChecked == true;
        var completed = Completed.IsChecked == true;
        TaskList.ItemsSource = checklist.Tasks.Where(task =>
            task.Completed ? !active : !completed).ToList();
        EmptyState.Visibility = TaskList.HasItems ? Visibility.Collapsed : Visibility.Visible;
        (EmptyTitle.Text, EmptyHint.Text) = completed
            ? ("No completed tasks", "Check off a task to see it here.")
            : checklist.Tasks.Count == 0
                ? ("No tasks yet", "Type a task above and press Enter.")
                : ("All caught up", "You've completed every task.");
        UpdateProgress();
    }

    private void UpdateProgress()
    {
        var total = checklist.Tasks.Count;
        var done = checklist.Tasks.Count(task => task.Completed);
        var left = total - done;
        var diameter = Progress.Width - ProgressArc.StrokeThickness;
        var circumference = Math.PI * diameter / ProgressArc.StrokeThickness;
        var fraction = total == 0 ? 0 : (double)done / total;

        Percentage.Text = total == 0 ? "0%" : $"{100L * done / total}%";
        Progress.ToolTip = $"{done} of {total} completed";
        ProgressArc.Visibility = done == 0 ? Visibility.Hidden : Visibility.Visible;
        ProgressArc.StrokeDashArray = new DoubleCollection { circumference * fraction, circumference };
        Remaining.Text = left == 1 ? "1 task left" : $"{left} tasks left";
        Clear.IsEnabled = done > 0;
        Undo.Visibility = checklist.CanUndo ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ChangeFilter(object sender, RoutedEventArgs e)
    {
        if (checklist == null)
            return;

        RefreshTasks();
        TaskScroll.ScrollToTop();
    }

    private void AddTask(object sender, RoutedEventArgs e)
    {
        NewTask.Focus();
        if (string.IsNullOrWhiteSpace(NewTask.Text) || !TrySave(() => checklist.Add(NewTask.Text)))
            return;

        ResetEditor(NewTask, string.Empty);
        if (Completed.IsChecked == true)
            All.IsChecked = true;
        else
            RefreshTasks();
        TaskScroll.ScrollToEnd();
    }

    private void OnNewTaskKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            AddTask(sender, e);
        }
    }

    private void ToggleTask(object sender, RoutedEventArgs e)
    {
        var tick = (CheckBox)sender;
        var task = (ChecklistItem)tick.DataContext;
        if (!TrySave(() => checklist.Update(task, task.Title, !task.Completed)))
            tick.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateTarget();

        if (All.IsChecked == true)
        {
            UpdateProgress();
            return;
        }

        NewTask.Focus();
        RefreshTasks();
    }

    private void SaveTitle(object sender, KeyboardFocusChangedEventArgs e)
    {
        var editor = (TextBox)sender;
        if (editor.DataContext is not ChecklistItem task)
            return;

        var title = editor.Text.Trim();
        if (title.Length > 0 && title != task.Title)
            TrySave(() => checklist.Update(task, title, task.Completed));

        ResetEditor(editor, task.Title);
    }

    private static void ResetEditor(TextBox editor, string title)
    {
        editor.IsUndoEnabled = false;
        editor.Text = title;
        editor.IsUndoEnabled = true;
    }

    private void OnTitleKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Enter))
            return;

        var editor = (TextBox)sender;
        if (e.Key == Key.Escape)
            editor.Text = ((ChecklistItem)editor.DataContext).Title;
        e.Handled = true;
        NewTask.Focus();
    }

    private void DeleteTask(object sender, RoutedEventArgs e)
    {
        var task = (ChecklistItem)((Button)sender).DataContext;
        if (TrySave(() => checklist.Remove(item => item == task)))
            RefreshTasks();
    }

    private void ClearCompleted(object sender, RoutedEventArgs e)
    {
        if (TrySave(() => checklist.Remove(task => task.Completed)))
            RefreshTasks();
    }

    private void UndoRemoval(object sender, RoutedEventArgs e)
    {
        NewTask.Focus();
        if (!TrySave(checklist.UndoRemoval))
            return;

        if (All.IsChecked == true)
            RefreshTasks();
        else
            All.IsChecked = true;
    }

    private void OnShortcut(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
            return;

        if (e.Key == Key.N)
        {
            e.Handled = true;
            NewTask.Focus();
        }
        else if (e.Key == Key.Z && checklist.CanUndo && Keyboard.FocusedElement is not TextBox { CanUndo: true })
        {
            e.Handled = true;
            UndoRemoval(sender, e);
        }
    }

    private void TogglePin(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        PinButton.ToolTip = Topmost ? "Unpin window" : "Keep on top";
        AutomationProperties.SetName(PinButton, (string)PinButton.ToolTip);
        PinButton.Foreground = (Brush)FindResource(Topmost ? "Blue" : "Muted");
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
        AutomationProperties.SetName(MaximizeButton, (string)MaximizeButton.ToolTip);
    }

    private void ToggleMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
