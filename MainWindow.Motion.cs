using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using CheckMark = System.Windows.Shapes.Path;

namespace Checkwing;

public partial class MainWindow
{
    private static readonly DependencyProperty ProgressValueProperty = DependencyProperty.Register(
        "ProgressValue", typeof(double), typeof(MainWindow),
        new PropertyMetadata(-1d, (owner, change) => ((MainWindow)owner).DrawProgress((double)change.NewValue)));

    private static string MotionPath => Path.Combine(DataFolder, "animations.txt");
    private bool motionEnabled;

    private static bool ReadMotionPreference()
    {
        try
        {
            return File.Exists(MotionPath) && bool.TryParse(File.ReadAllText(MotionPath), out var enabled)
                ? enabled
                : SystemParameters.ClientAreaAnimation;
        }
        catch (Exception error) when (IsStorageError(error))
        {
            return SystemParameters.ClientAreaAnimation;
        }
    }

    private void ToggleMotion(object sender, RoutedEventArgs e)
    {
        var enabled = !motionEnabled;
        if (TrySave(() => File.WriteAllText(MotionPath, enabled.ToString())))
            SetMotion(enabled);
    }

    private void SetMotion(bool enabled)
    {
        motionEnabled = enabled;
        MotionButton.Foreground = (Brush)FindResource(enabled ? "Blue" : "Muted");
        MotionButton.ToolTip = enabled ? "Disable animations" : "Enable animations";
        AutomationProperties.SetName(MotionButton, (string)MotionButton.ToolTip);
    }

    private static DoubleAnimation Transition(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    private void SetProgress(double target)
    {
        if ((double)GetAnimationBaseValue(ProgressValueProperty) == target)
            return;

        var current = (double)GetValue(ProgressValueProperty);
        SetValue(ProgressValueProperty, target);
        BeginAnimation(ProgressValueProperty, motionEnabled && current >= 0
            ? Transition(current, target, 300)
            : null);
    }

    private void DrawProgress(double fraction)
    {
        var thickness = ProgressArc.StrokeThickness;
        var circumference = Math.PI * (Progress.Width - thickness) / thickness;
        Percentage.Text = $"{(int)(fraction * 100 + 1e-9)}%";
        ProgressArc.Visibility = fraction <= 0 ? Visibility.Hidden : Visibility.Visible;
        ProgressArc.StrokeDashArray = new DoubleCollection { circumference * fraction, circumference };
    }

    private void ResizeFilters(object sender, SizeChangedEventArgs e)
    {
        var selected = Active.IsChecked == true ? Active : Completed.IsChecked == true ? Completed : All;
        MoveIndicator(selected, false);
    }

    private void MoveIndicator(RadioButton tab, bool animate)
    {
        var width = tab.DesiredSize.Width;
        var previousWidth = FilterIndicator.Width * IndicatorStretch.ScaleX;
        var start = Canvas.GetLeft(FilterIndicator) + FilterIndicator.Width / 2;
        var end = tab.TranslatePoint(new Point(tab.ActualWidth / 2, 0), (Canvas)FilterIndicator.Parent).X;
        FilterIndicator.Width = width;
        Canvas.SetLeft(FilterIndicator, end - width / 2);
        FilterIndicator.BeginAnimation(Canvas.LeftProperty, animate
            ? Transition(start - width / 2, end - width / 2, 240)
            : null);

        if (!animate || width <= 0)
        {
            IndicatorStretch.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            return;
        }

        var peak = Math.Min(Math.Max(previousWidth, width) + 24, tab.ActualWidth);
        var stretch = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        stretch.KeyFrames.Add(new LinearDoubleKeyFrame(previousWidth / width, TimeSpan.Zero));
        stretch.KeyFrames.Add(new EasingDoubleKeyFrame(peak / width, TimeSpan.FromMilliseconds(85),
            new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        stretch.KeyFrames.Add(new EasingDoubleKeyFrame(1, TimeSpan.FromMilliseconds(240),
            new CubicEase { EasingMode = EasingMode.EaseOut }));
        IndicatorStretch.BeginAnimation(ScaleTransform.ScaleXProperty, stretch);
    }

    private void AnimateCheck(CheckBox tick)
    {
        if (!motionEnabled)
            return;

        var scale = new ScaleTransform();
        tick.RenderTransformOrigin = new Point(0.5, 0.5);
        tick.RenderTransform = scale;
        var spring = Transition(0.72, 1, 260);
        spring.EasingFunction = new BackEase { Amplitude = 1.4, EasingMode = EasingMode.EaseOut };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, spring);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, spring);

        if (tick.IsChecked == true && tick.Template.FindName("Check", tick) is CheckMark mark)
            mark.BeginAnimation(CheckMark.StrokeDashOffsetProperty, Transition(8, 0, 200));
    }

    private void RevealTask(ChecklistItem task)
    {
        if (!motionEnabled)
            return;

        Dispatcher.InvokeAsync(() =>
        {
            if (TaskList.ItemContainerGenerator.ContainerFromItem(task) is UIElement row)
                Reveal(row);
        }, DispatcherPriority.Loaded);
    }

    private void Reveal(UIElement element)
    {
        if (!motionEnabled)
            return;

        var slide = new TranslateTransform();
        element.RenderTransform = slide;
        slide.BeginAnimation(TranslateTransform.YProperty, Transition(10, 0, 220));
        element.BeginAnimation(OpacityProperty, Transition(0.2, 1, 180));
    }
}
