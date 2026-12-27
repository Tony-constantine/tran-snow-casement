using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using TranSnowCasement.Models;
using TranSnowCasement.Services;

namespace TranSnowCasement;

public partial class MainWindow
{
    private Button? _activeSegment;
    private void Rail_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_activeSegment != null) PositionLens(_activeSegment, false);
    }

    private void PositionLens(Button selected, bool animate)
    {
        _activeSegment = selected;
        if (!selected.IsArrangeValid || selected.ActualWidth <= 0)
        {
            if (animate && IsLoaded)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
                {
                    if (selected == _activeSegment && selected.IsArrangeValid) PositionLens(selected, true);
                });
            return;
        }
        var target = selected.TranslatePoint(new Point(), (UIElement)TabLens.Parent).X;
        if (Math.Abs(TabShift.X - target) < .1 && Math.Abs(TabLens.Width - selected.ActualWidth) < .1) return;
        var from = TabShift.X;
        var slide = animate && ThemeService.Motion && TabLens.ActualWidth > 0;
        TabLens.Width = selected.ActualWidth;
        TabShift.BeginAnimation(TranslateTransform.XProperty, null);
        TabShift.X = target;
        if (slide)
            TabShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(290))
            {
                EasingFunction = new BackEase { Amplitude = .38, EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
    }

    private void Rail_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down) { OpenQuickTools(sender, e); e.Handled = true; return; }
        if (e.Key is not (Key.Left or Key.Right)) return;
        Button[] tabs = [DualButton, StackedButton, FocusModeButton];
        var index = Array.FindIndex(tabs, b => b.IsKeyboardFocused);
        if (index < 0) return;
        var next = tabs[(index + (e.Key == Key.Left ? 2 : 1)) % 3];
        e.Handled = true;
        QuickLayout(next, e);
        next.Focus();
    }

    private void OpenQuickTools(object sender, RoutedEventArgs e)
    {
        QuickSheet.Width = Math.Max(LayoutRail.ActualWidth, LocalizationService.CurrentLanguage == "en-US" ? 341 : 266);
        QuickPopup.IsOpen = true;
    }

    private void QuickPopup_Opened(object sender, EventArgs e)
    {
        var scale = (ScaleTransform)QuickSheet.RenderTransform;
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        QuickSheet.BeginAnimation(OpacityProperty, null);
        if (ThemeService.Motion)
        {
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(.45, 1, TimeSpan.FromMilliseconds(270))
            {
                EasingFunction = new BackEase { Amplitude = .42, EasingMode = EasingMode.EaseOut }
            });
            QuickSheet.BeginAnimation(OpacityProperty, new DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(145)));
        }
        QuickActions.Children[0].Focus();
    }

    private void CloseQuickTools(object sender, RoutedEventArgs e)
    {
        QuickPopup.IsOpen = false;
        LayoutButton.Focus();
    }

    private void QuickSheet_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { CloseQuickTools(sender, e); e.Handled = true; return; }
        var step = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -3, Key.Down => 3, _ => 0 };
        if (step == 0) return;
        var cells = QuickActions.Children;
        var i = Array.FindIndex(cells.Cast<UIElement>().ToArray(), b => b.IsKeyboardFocused);
        cells[(Math.Max(0, i) + step + cells.Count) % cells.Count].Focus();
        e.Handled = true;
    }

    private void QuickAction_Click(object sender, RoutedEventArgs e)
    {
        CloseQuickTools(sender, e);
        if (sender is not Button { Tag: string key }) return;
        if (key == "Layouts") LayoutPopup.IsOpen = true;
        else if (int.TryParse(key, out int section)) _viewModel?.ShowSettingsSection(section);
    }


    private void TextSize_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = TextSizeButton, Placement = PlacementMode.Bottom };
        foreach (int size in new[] { 14, 16, 17, 18, 20, 22, 24 })
        {
            var item = new MenuItem { Header = $"{size} px", IsChecked = _configService.CurrentConfig.ReadingSize == size };
            item.Click += (_, _) =>
            {
                var cfg = ConfigService.CloneConfig(_configService.CurrentConfig);
                cfg.ReadingSize = size;
                SaveAppearance(cfg);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Compare_Click(object sender, RoutedEventArgs e) => SetReading(!Reader.IsVisible);

    private void SetReading(bool reading)
    {
        if (reading && _viewModel?.CanCompare != true) return;
        if (reading == (Reader.Visibility == Visibility.Visible)) return;
        Reader.Visibility = reading ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceGrid.Visibility = reading ? Visibility.Hidden : Visibility.Visible;
        CompareLabel.SetResourceReference(TextBlock.TextProperty, reading ? "PairEdit" : "PairRead");
        CompareIcon.SetResourceReference(TagProperty, reading ? "Casement.Pencil" : "Casement.BookOpen");
        CompareButton.SetResourceReference(ForegroundProperty, reading ? "AppAccentBrush" : "AppTextBrush");
        if (reading)
        {
            PairList.ItemsSource = ParagraphPair.Align(_viewModel!.InputText, _viewModel.OutputText);
            SelectPair(0);
        }
        else
        {
            PairList.ItemsSource = null;
            if (!InputTextBox.IsReadOnly) InputTextBox.Focus();
        }
        if (ThemeService.Motion)
            (reading ? (FrameworkElement)Reader : WorkspaceGrid).BeginAnimation(OpacityProperty,
                new DoubleAnimation(.4, 1, TimeSpan.FromMilliseconds(175)) { FillBehavior = FillBehavior.Stop });
    }

    private void SelectPair(int index)
    {
        if (index < 0 || index >= PairList.Items.Count) return;
        PairList.SelectedIndex = index;
        PairList.ScrollIntoView(PairList.SelectedItem);
        PairList.UpdateLayout();
        (PairList.ItemContainerGenerator.ContainerFromIndex(index) as ListBoxItem)?.Focus();
    }

    private void StepPair(object sender, RoutedEventArgs e) =>
        SelectPair(PairList.SelectedIndex + (sender == NextPair ? 1 : -1));

    private void PairSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var i = PairList.SelectedIndex;
        PairCount.Text = $"{i + 1} / {PairList.Items.Count}";
        PrevPair.IsEnabled = i > 0;
        NextPair.IsEnabled = i + 1 < PairList.Items.Count;
    }

    private async void CopyPair(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ParagraphPair pair, Content: Control glyph }) return;
        PairList.SelectedItem = pair;
        try { Clipboard.SetText(pair.Translation); }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            MessageBox.Show(this, LocalizationService.Get("CopyFail"), Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        glyph.SetResourceReference(TagProperty, "Casement.Check");
        await Task.Delay(850);
        glyph.SetResourceReference(TagProperty, "Casement.Copy");
    }

    private bool Columns => InputOutputSplitter.ResizeDirection == GridResizeDirection.Columns;
    private double SplitSpan => Math.Max(1, (Columns ? WorkspaceGrid.ActualWidth : WorkspaceGrid.ActualHeight) - SplitterSize);
    private double CurrentSplit => (Columns ? InputColumn.ActualWidth : InputRow.ActualHeight) / SplitSpan;

    private double LimitRatio(double value)
    {
        var min = Math.Min(.5, (Columns ? InputColumn.MinWidth : InputRow.MinHeight) / SplitSpan);
        return Math.Clamp(value, min, 1 - min);
    }

    private void ApplyRatio(double value)
    {
        value = LimitRatio(value);
        var first = new GridLength(value, GridUnitType.Star);
        var second = new GridLength(1 - value, GridUnitType.Star);
        if (Columns) { InputColumn.Width = first; OutputColumn.Width = second; }
        else { InputRow.Height = first; OutputRow.Height = second; }
    }

    private double _dragOffset;
    private void Split_Started(object sender, DragStartedEventArgs e)
    {
        var p = Mouse.GetPosition(WorkspaceGrid);
        _dragOffset = (Columns ? p.X : p.Y) - CurrentSplit * SplitSpan;
        RatioBadge.Visibility = Visibility.Visible;
        ShowRatio(CurrentSplit);
    }

    private void Split_DragDelta(object sender, DragDeltaEventArgs e)
    {
        var p = Mouse.GetPosition(WorkspaceGrid);
        var ratio = ((Columns ? p.X : p.Y) - _dragOffset) / SplitSpan;
        if (Math.Abs(ratio - .5) * SplitSpan < 6) ratio = .5;
        ApplyRatio(ratio);
        ShowRatio(ratio);
    }

    private void ShowRatio(double ratio)
    {
        ratio = LimitRatio(ratio);
        var percent = Math.Round(100 * ratio);
        RatioText.Text = $"{percent} : {100 - percent}";
        var x = Columns ? ratio * SplitSpan - 28 : WorkspaceGrid.ActualWidth / 2 + 27;
        var y = Columns ? WorkspaceGrid.ActualHeight / 2 - 68 : ratio * SplitSpan - 34;
        RatioBadge.Margin = new Thickness(x, y, 0, 0);
    }

    private void Split_Reset(object sender, MouseButtonEventArgs e)
    {
        ApplyRatio(.5);
        e.Handled = true;
    }

    private void Split_KeyDown(object sender, KeyEventArgs e)
    {
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? .06 : .02;
        switch (e.Key)
        {
            case Key.Enter: ApplyRatio(.5); break;
            case Key.Home: ApplyRatio(0); break;
            case Key.End: ApplyRatio(1); break;
            case Key.Left when Columns:
            case Key.Up when !Columns: ApplyRatio(CurrentSplit - step); break;
            case Key.Right when Columns:
            case Key.Down when !Columns: ApplyRatio(CurrentSplit + step); break;
            default: return;
        }
        e.Handled = true;
    }
}
