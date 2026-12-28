using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml;

namespace Checkwing;

public partial class MainWindow : Window
{
    private static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Checkwing");
    private static string VideoPath => Path.Combine(
        Path.GetDirectoryName(typeof(MainWindow).Assembly.Location), "Media", "BackgroundLoop.mp4");

    private readonly Checklist checklist;
    private RadioButton SelectedFilter =>
        Active.IsChecked == true ? Active : Completed.IsChecked == true ? Completed : All;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        const int windowCornerPreference = 33;
        int doNotRound = 1;
        DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, windowCornerPreference, ref doNotRound, sizeof(int));
    }

    [STAThread]
    public static void Main()
    {
        using var instance = new Mutex(true, @"Local\Checkwing", out var first);
        if (!first)
        {
            MessageBox.Show("Checkwing is already open.", "Checkwing");
            return;
        }

        var path = Path.Combine(DataFolder, "tasks.json");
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
        Noise.Fill = CreateNoiseBrush();
        LoadBackgroundVideo();
        SetMotion(ReadMotionPreference());
        RefreshTasks();
        UpdateDate();
        var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        clock.Tick += (_, _) => UpdateDate();
        clock.Start();
        Closed += (_, _) =>
        {
            clock.Stop();
            BackgroundVideo.Stop();
        };
        Loaded += (_, _) =>
        {
            NewTask.Focus();
            Reveal(Workspace);
        };
        Closing += (_, _) => NewTask.Focus();
    }

    private static ImageBrush CreateNoiseBrush()
    {
        const int size = 256;
        var pixels = new byte[size * size];
        var random = new Random(42);
        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = (byte)(random.Next(96) + random.Next(96));

        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, pixels, size);
        var brush = new ImageBrush(bitmap)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, size, size)
        };
        brush.Freeze();
        return brush;
    }

    private void LoadBackgroundVideo()
    {
        try
        {
            if (!File.Exists(VideoPath))
                return;

            BackgroundVideo.Source = new Uri(VideoPath, UriKind.Absolute);
            BackgroundVideo.MediaEnded += (_, _) =>
            {
                BackgroundVideo.Position = TimeSpan.Zero;
                BackgroundVideo.Play();
            };
            BackgroundVideo.MediaFailed += (_, _) => BackgroundVideo.Visibility = Visibility.Collapsed;
            BackgroundVideo.Play();
        }
        catch (Exception error) when (IsStorageError(error) || error is UriFormatException)
        {
            BackgroundVideo.Visibility = Visibility.Collapsed;
        }
    }

    private void ResizeWorkspace(object sender, SizeChangedEventArgs e)
    {
        const int narrowWidth = 440;
        const int compactHeight = 540;
        var narrow = e.NewSize.Width < narrowWidth;
        var compact = e.NewSize.Height < compactHeight;
        var wide = e.NewSize.Width > Workspace.MaxWidth;
        ColumnEdges.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;

        var widthModeChanged = e.PreviousSize.Width == 0 || narrow != (e.PreviousSize.Width < narrowWidth);
        var heightModeChanged = e.PreviousSize.Height == 0 || compact != (e.PreviousSize.Height < compactHeight);
        if (!widthModeChanged && !heightModeChanged)
            return;

        var inset = narrow ? 16 : 24;
        if (widthModeChanged)
        {
            TaskList.Resources["TaskRowPadding"] = new Thickness(inset - 12, 4, inset - 10, 4);
            Progress.Width = narrow ? 72 : 96;
            AddColumn.Width = new GridLength(narrow ? 64 : 80);
            Footer.Padding = new Thickness(inset, 0, inset - 8, 0);
        }

        Heading.Margin = new Thickness(inset, compact ? 4 : 16, inset, compact ? 12 : 20);
        HeadingTitle.FontSize = compact ? 24 : narrow ? 26 : 30;
        DateLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        Composer.Margin = new Thickness(inset, 0, inset, compact ? 0 : 8);
        Filters.Height = compact ? 44 : 52;
        EmptyArt.Height = compact ? 40 : 88;
        EmptyState.Margin = compact ? new Thickness(0, 8, 0, 8) : new Thickness(0, 8, 0, 20);
        EmptyTitle.Margin = new Thickness(0, compact ? 8 : 16, 0, 4);
        Footer.Height = compact ? 44 : 56;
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
        var filter = SelectedFilter;
        var showCompleted = filter == Completed;
        TaskList.ItemsSource = filter == All
            ? checklist.Tasks
            : checklist.Tasks.Where(task => task.Completed == showCompleted).ToList();
        UpdateProgress();

        if (TaskList.HasItems)
        {
            EmptyState.Visibility = Visibility.Collapsed;
            return;
        }

        (EmptyTitle.Text, EmptyHint.Text) = showCompleted
            ? ("No completed tasks", "Check off a task to see it here.")
            : checklist.Tasks.Count == 0
                ? ("No tasks yet", "Type a task above and press Enter.")
                : ("All caught up", "You've completed every task.");
        if (EmptyState.Visibility != Visibility.Visible)
        {
            EmptyState.Visibility = Visibility.Visible;
            Reveal(EmptyState);
        }
    }

    private void UpdateProgress()
    {
        var total = checklist.Tasks.Count;
        var done = checklist.Tasks.Count(task => task.Completed);
        var left = total - done;
        SetProgress(total == 0 ? 0 : (double)done / total);
        Progress.ToolTip = $"{done} of {total} completed";
        Remaining.Text = left == 1 ? "1 task left" : $"{left} tasks left";
        Clear.IsEnabled = done > 0;
        Undo.Visibility = checklist.CanUndo ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ChangeFilter(object sender, RoutedEventArgs e)
    {
        if (checklist == null)
            return;

        MoveIndicator((RadioButton)sender, motionEnabled);
        RefreshTasks();
        TaskScroll.ScrollToTop();
        if (motionEnabled && TaskList.HasItems)
            TaskList.BeginAnimation(OpacityProperty, Transition(0.55, 1, 150));
    }

    private void AddTask(object sender, RoutedEventArgs e)
    {
        NewTask.Focus();
        if (string.IsNullOrWhiteSpace(NewTask.Text) || !TrySave(() => checklist.Add(NewTask.Text)))
            return;

        ResetEditor(NewTask, string.Empty);
        if (SelectedFilter == Completed)
            All.IsChecked = true;
        else
            RefreshTasks();
        TaskScroll.ScrollToEnd();
        RevealTask(checklist.Tasks.Last());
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
        {
            tick.GetBindingExpression(CheckBox.IsCheckedProperty)?.UpdateTarget();
            return;
        }

        if (SelectedFilter == All)
        {
            AnimateCheck(tick);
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

        if (SelectedFilter == All)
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

    private static void SetCaptionToggle(Button button, bool active, string onLabel, string offLabel)
    {
        button.ToolTip = active ? onLabel : offLabel;
        button.SetResourceReference(ForegroundProperty, active ? "Accent" : "Muted");
    }

    private void TogglePin(object sender, RoutedEventArgs e)
    {
        Topmost = !Topmost;
        SetCaptionToggle(PinButton, Topmost, "Unpin window", "Keep on top");
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
    }

    private void ToggleMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
