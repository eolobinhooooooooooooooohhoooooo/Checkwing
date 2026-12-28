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
using System.Windows.Shell;
using System.Windows.Threading;
using System.Xml;

namespace Checkwing;

public partial class MainWindow : Window
{
    private static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Checkwing");

    private readonly Checklist checklist;
    private WindowChrome savedChrome;
    private WindowState previousState;
    private RadioButton SelectedFilter =>
        Active.IsChecked == true ? Active : Completed.IsChecked == true ? Completed : All;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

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
        BackgroundVideo.Effect = new BackgroundEffect(((SolidColorBrush)FindResource("Accent")).Color);
        Noise.Fill = CreateNoiseBrush();
        SetMotion(ReadMotionPreference());
        RefreshTasks();
        UpdateDate();
        var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        clock.Tick += (_, _) => UpdateDate();
        clock.Start();
        Closed += (_, _) =>
        {
            clock.Stop();
            BackgroundVideo.Close();
        };
        Loaded += (_, _) =>
        {
            LoadBackgroundVideo();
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

    private static string GetVideoPath()
    {
        const string fileName = "BackgroundLoop.mp4";
        var assembly = typeof(MainWindow).Assembly;
        using var video = assembly.GetManifestResourceStream(fileName)
            ?? throw new InvalidOperationException("The embedded video could not be loaded.");
        var cache = Directory.CreateDirectory(Path.Combine(DataFolder, "Media"));
        var temporary = Path.Combine(cache.FullName, $"BackgroundLoop-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                video.CopyTo(output);
            var path = Path.Combine(cache.FullName, $"BackgroundLoop-{video.Length}.mp4");
            try
            {
                File.Move(temporary, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                // Another instance of this user completed the extraction first.
            }
            return path;
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private void LoadBackgroundVideo()
    {
        try
        {
            BackgroundVideo.MediaFailed += (_, _) =>
            {
                BackgroundVideo.Visibility = Visibility.Collapsed;
                VideoFrame.Visibility = Visibility.Collapsed;
            };
            BackgroundVideo.MediaEnded += (_, _) =>
            {
                BackgroundVideo.Position = TimeSpan.Zero;
                UpdatePlayback();
            };
            BackgroundVideo.Source = new Uri(GetVideoPath(), UriKind.Absolute);
            UpdatePlayback();
        }
        catch (Exception error) when (IsStorageError(error) || error is UriFormatException)
        {
            BackgroundVideo.Visibility = Visibility.Collapsed;
            VideoFrame.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdatePlayback()
    {
        if (BackgroundVideo?.Source == null)
            return;

        if (WindowState != WindowState.Minimized)
            BackgroundVideo.Play();
        else
            BackgroundVideo.Pause();
    }

    private void ResizeWorkspace(object sender, SizeChangedEventArgs e)
    {
        const int narrowWidth = 440;
        const int compactHeight = 540;
        var narrow = e.NewSize.Width < narrowWidth;
        var compact = e.NewSize.Height < compactHeight;
        var wide = e.NewSize.Width >= 960;
        var large = e.NewSize.Width >= 1440;
        var scale = large && e.NewSize.Height >= 880 ? 1.25 : wide && e.NewSize.Height >= 700 ? 1.125 : 1;
        if (Workspace.LayoutTransform.Value.M11 != scale)
            Workspace.LayoutTransform = scale == 1 ? Transform.Identity : new ScaleTransform(scale, scale);

        var inset = narrow ? 16 : large ? 40 : wide ? 32 : 24;
        var widthModeChanged = e.PreviousSize.Width == 0 || Heading.Margin.Left != inset;
        var heightModeChanged = e.PreviousSize.Height == 0 || compact != (e.PreviousSize.Height < compactHeight);
        if (!widthModeChanged && !heightModeChanged)
            return;

        if (widthModeChanged)
        {
            FullScreenButton.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            TaskList.Resources["TaskRowPadding"] = new Thickness(inset - 12, 4, inset - 10, 4);
            Progress.Width = narrow ? 72 : large ? 192 : wide ? 144 : 96;
            AddColumn.Width = new GridLength(narrow ? 64 : wide ? 112 : 80);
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
        var exitFullScreen = e.Key == Key.Escape && savedChrome != null &&
            Keyboard.FocusedElement is not TextBox { DataContext: ChecklistItem };
        if (Keyboard.Modifiers == ModifierKeys.None && (e.Key == Key.F11 || exitFullScreen))
        {
            e.Handled = true;
            if (!e.IsRepeat)
                ToggleFullScreen(sender, e);
            return;
        }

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
        const int paddedBorder = 92;
        var maximized = WindowState == WindowState.Maximized;
        var padding = GetSystemMetrics(paddedBorder) / VisualTreeHelper.GetDpi(this).DpiScaleX;
        WindowFrame.Margin = new Thickness(maximized && savedChrome == null
            ? SystemParameters.WindowResizeBorderThickness.Left + padding : 0);
        MaximizeButton.ToolTip = maximized ? "Restore" : "Maximize";
        UpdatePlayback();
    }

    private void ToggleMaximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void ToggleFullScreen(object sender, RoutedEventArgs e)
    {
        if (savedChrome == null)
        {
            previousState = WindowState;
            savedChrome = WindowChrome.GetWindowChrome(this);
            WindowState = WindowState.Normal;
            WindowChrome.SetWindowChrome(this, null);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            TitleBar.Visibility = Visibility.Collapsed;
            WindowFrame.BorderThickness = new Thickness(0);
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.CanResize;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowChrome.SetWindowChrome(this, savedChrome);
            savedChrome = null;
            TitleBar.Visibility = Visibility.Visible;
            WindowFrame.BorderThickness = new Thickness(1);
            WindowState = previousState;
        }
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
}
