using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using TranSnowCasement.Models;
using TranSnowCasement.Services;
using TranSnowCasement.ViewModels;

namespace TranSnowCasement
{
    public partial class MainWindow : Window
    {
        private const double SplitterSize = 6;
        private const int WmSysCommand = 0x112;
        private const int ScSize = 0xF000;
        private const double DefaultHistoryWidth = 300;
        private double _lastHistoryWidth = DefaultHistoryWidth;
        private MainViewModel? _viewModel;
        private readonly ConfigService _configService;
        private readonly DispatcherTimer _windowStateSaveTimer;
        private bool _isLoaded;
        private bool _isApplyingLayout;
        private bool _isRestoringWindowState;
        private InputOutputOrientation _currentOrientation = InputOutputOrientation.Vertical;

        private enum ResizeDirection
        {
            Left = 1,
            Right = 2,
            Top = 3,
            TopLeft = 4,
            TopRight = 5,
            Bottom = 6,
            BottomLeft = 7,
            BottomRight = 8
        }

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        public MainWindow()
            : this((Application.Current as App)?.ConfigService ?? ConfigService.Default)
        {
        }

        internal MainWindow(ConfigService configService)
        {
            _configService = configService;
            InitializeComponent();
            ThemeService.ApplyTo(this, configService.CurrentConfig.ThemeMode);
            _windowStateSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _windowStateSaveTimer.Tick += (_, _) =>
            {
                _windowStateSaveTimer.Stop();
                SaveWindowState();
            };
            MouseLeftButtonDown += MainWindow_MouseLeftButtonDown;
            PreviewKeyDown += MainWindow_PreviewKeyDown;
            Loaded += MainWindow_Loaded;
            DataContextChanged += MainWindow_DataContextChanged;
            DataContext = new MainViewModel(configService);
            LocationChanged += (_, _) => ScheduleWindowStateSave();
            SizeChanged += (_, _) =>
            {
                UpdateToolbarLayout();
                ScheduleWindowStateSave();
            };
            StateChanged += (_, _) => ScheduleWindowStateSave();
        }

        private void MainWindow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && !IsInteractiveElement(e.OriginalSource as DependencyObject))
            {
                DragMove();
            }
        }

        private static bool IsInteractiveElement(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is TextBox
                    || source is PasswordBox
                    || source is ButtonBase
                    || source is Selector
                    || source is DatePicker
                    || source is Calendar
                    || source is GridSplitter)
                {
                    return true;
                }

                source = VisualTreeHelper.GetParent(source);
            }

            return false;
        }

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Escape)
            {
                e.Handled = true;
                foreach (var combo in new[] { ModelComboBox, HistoryProviderSelector, HistoryModelSelector })
                {
                    if (combo.IsDropDownOpen)
                    {
                        combo.IsDropDownOpen = false;
                        combo.Focus();
                        return;
                    }
                }

                if (LayoutButton.IsChecked == true)
                {
                    LayoutButton.IsChecked = false;
                    LayoutButton.Focus();
                    return;
                }

                if (HistoryDateButton.IsChecked == true)
                {
                    HistoryDateButton.IsChecked = false;
                    HistoryDateButton.Focus();
                    return;
                }

                SaveWindowState();
                Hide();
            }
            else if (key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Alt) == ModifierKeys.Alt)
            {
                if (DataContext is MainViewModel vm && vm.TranslateCommand.CanExecute(null))
                {
                    vm.TranslateCommand.Execute(null);
                    e.Handled = true;
                }
            }
        }

        private void UpdateToolbarLayout()
        {
            var compact = ActualWidth < 730;
            Grid.SetRow(TranslationSelectors, compact ? 1 : 0);
            Grid.SetColumn(TranslationSelectors, compact ? 0 : 1);
            Grid.SetColumnSpan(TranslationSelectors, compact ? 3 : 1);
            TranslationSelectors.Margin = compact ? new Thickness(0, 8, 0, 0) : new Thickness(14, 0, 4, 0);
            LayoutIndicator.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            HistoryColumn.MaxWidth = Math.Max(200, (ActualWidth - 38) * 0.46);

            var stackFooter = ActualWidth < 630;
            Grid.SetRow(FooterActions, stackFooter ? 1 : 0);
            Grid.SetColumn(FooterActions, stackFooter ? 0 : 2);
            Grid.SetColumnSpan(FooterActions, stackFooter ? 3 : 1);
            FooterActions.Margin = stackFooter ? new Thickness(0, 8, 0, 0) : new Thickness(0);
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            SaveWindowState();
            Hide();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _isLoaded = true;
            LocalizationService.Apply(_configService.CurrentConfig.AppLanguage);
            ThemeService.ApplyTo(this, _configService.CurrentConfig.ThemeMode);
            AttachToViewModel(DataContext as MainViewModel);
            if (_viewModel?.ActiveLayoutPreset != null)
            {
                ApplyLayout(_viewModel.ActiveLayoutPreset, animated: false);
            }
            else
            {
                UpdateHistoryPanelState(_viewModel?.IsHistoryVisible ?? false);
            }

            _isRestoringWindowState = true;
            try
            {
                WindowStateService.Restore(this, _configService.CurrentConfig);
            }
            finally
            {
                _isRestoringWindowState = false;
            }

            if (_viewModel?.LayoutLoadError is { } error)
            {
                MessageBox.Show(this, error, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void MainWindow_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            DetachFromViewModel();
            AttachToViewModel(e.NewValue as MainViewModel);
        }

        private void AttachToViewModel(MainViewModel? vm)
        {
            _viewModel = vm;
            if (vm != null)
            {
                vm.PropertyChanged += ViewModel_PropertyChanged;
            }
        }

        private void DetachFromViewModel()
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
                _viewModel = null;
            }
        }

        private void ViewModel_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (!_isLoaded)
            {
                return;
            }

            if (e.PropertyName == nameof(MainViewModel.IsHistoryVisible) && !_isApplyingLayout)
            {
                AnimateHistoryPanel(_viewModel?.IsHistoryVisible ?? false);
            }
            else if (e.PropertyName == nameof(MainViewModel.ActiveLayoutPreset) && _viewModel?.ActiveLayoutPreset != null)
            {
                ApplyLayout(_viewModel.ActiveLayoutPreset, animated: true);
            }
        }

        private void ApplyLayout(LayoutPreset preset, bool animated)
        {
            _isApplyingLayout = true;
            try
            {
                var previousOrientation = _currentOrientation;
                _currentOrientation = preset.InputOutputOrientation;
                _lastHistoryWidth = Math.Max(200, preset.HistoryWidth);

                WindowStateService.ApplyLayoutSize(this, preset.WindowWidth, preset.WindowHeight);

                ApplyWorkspaceOrientation(preset, animated && previousOrientation == preset.InputOutputOrientation);

                if (_viewModel != null && _viewModel.IsHistoryVisible != preset.HistoryVisible)
                {
                    _viewModel.IsHistoryVisible = preset.HistoryVisible;
                }

                if (animated)
                {
                    AnimateHistoryPanel(preset.HistoryVisible);
                }
                else
                {
                    UpdateHistoryPanelState(preset.HistoryVisible);
                }
            }
            finally
            {
                _isApplyingLayout = false;
            }
        }

        private void ApplyWorkspaceOrientation(LayoutPreset preset, bool animated)
        {
            var duration = new Duration(TimeSpan.FromMilliseconds(animated ? 220 : 1));
            var easing = new CubicEase { EasingMode = EasingMode.EaseInOut };
            var inputStar = Math.Max(0.2, preset.InputRatio);
            var outputStar = Math.Max(0.2, preset.OutputRatio);

            if (preset.InputOutputOrientation == InputOutputOrientation.Horizontal)
            {
                Grid.SetRow(InputCard, 0);
                Grid.SetColumn(InputCard, 0);
                Grid.SetRowSpan(InputCard, 3);
                Grid.SetColumnSpan(InputCard, 1);

                Grid.SetRow(InputOutputSplitter, 0);
                Grid.SetColumn(InputOutputSplitter, 1);
                Grid.SetRowSpan(InputOutputSplitter, 3);
                InputOutputSplitter.HorizontalAlignment = HorizontalAlignment.Center;
                InputOutputSplitter.VerticalAlignment = VerticalAlignment.Stretch;
                InputOutputSplitter.ResizeDirection = GridResizeDirection.Columns;
                InputOutputSplitter.Width = SplitterSize;
                InputOutputSplitter.Height = double.NaN;

                Grid.SetRow(OutputCard, 0);
                Grid.SetColumn(OutputCard, 2);
                Grid.SetRowSpan(OutputCard, 3);
                Grid.SetColumnSpan(OutputCard, 1);

                SetGridLength(InputRow, new GridLength(1, GridUnitType.Star), animated, duration, easing);
                SetGridLength(InputOutputSplitterRow, new GridLength(0), animated, duration, easing);
                SetGridLength(OutputRow, new GridLength(0), animated, duration, easing);
                SetGridLength(InputOutputSplitterColumn, new GridLength(SplitterSize), animated, duration, easing);
                if (animated)
                {
                    AnimateColumnsToStar(inputStar, outputStar, duration, easing);
                }
                else
                {
                    InputColumn.Width = new GridLength(inputStar, GridUnitType.Star);
                    OutputColumn.Width = new GridLength(outputStar, GridUnitType.Star);
                }
            }
            else
            {
                Grid.SetRow(InputCard, 0);
                Grid.SetColumn(InputCard, 0);
                Grid.SetRowSpan(InputCard, 1);
                Grid.SetColumnSpan(InputCard, 3);

                Grid.SetRow(InputOutputSplitter, 1);
                Grid.SetColumn(InputOutputSplitter, 0);
                Grid.SetRowSpan(InputOutputSplitter, 1);
                Grid.SetColumnSpan(InputOutputSplitter, 3);
                InputOutputSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
                InputOutputSplitter.VerticalAlignment = VerticalAlignment.Center;
                InputOutputSplitter.ResizeDirection = GridResizeDirection.Rows;
                InputOutputSplitter.Width = double.NaN;
                InputOutputSplitter.Height = SplitterSize;

                Grid.SetRow(OutputCard, 2);
                Grid.SetColumn(OutputCard, 0);
                Grid.SetRowSpan(OutputCard, 1);
                Grid.SetColumnSpan(OutputCard, 3);

                SetGridLength(InputOutputSplitterRow, new GridLength(SplitterSize), animated, duration, easing);
                if (animated)
                {
                    AnimateRowsToStar(inputStar, outputStar, duration, easing);
                }
                else
                {
                    InputRow.Height = new GridLength(inputStar, GridUnitType.Star);
                    OutputRow.Height = new GridLength(outputStar, GridUnitType.Star);
                }
                SetGridLength(InputColumn, new GridLength(1, GridUnitType.Star), animated, duration, easing);
                SetGridLength(InputOutputSplitterColumn, new GridLength(0), animated, duration, easing);
                SetGridLength(OutputColumn, new GridLength(0), animated, duration, easing);
            }
        }

        private void AnimateRowsToStar(double inputStar, double outputStar, Duration duration, IEasingFunction easing)
        {
            var total = Math.Max(1, InputRow.ActualHeight + OutputRow.ActualHeight);
            var starTotal = Math.Max(0.1, inputStar + outputStar);
            var inputTarget = total * inputStar / starTotal;
            var outputTarget = total * outputStar / starTotal;
            AnimateRowHeight(InputRow, InputRow.ActualHeight, inputTarget, new GridLength(inputStar, GridUnitType.Star), duration, easing);
            AnimateRowHeight(OutputRow, OutputRow.ActualHeight, outputTarget, new GridLength(outputStar, GridUnitType.Star), duration, easing);
        }

        private void AnimateColumnsToStar(double inputStar, double outputStar, Duration duration, IEasingFunction easing)
        {
            var total = Math.Max(1, InputColumn.ActualWidth + OutputColumn.ActualWidth);
            var starTotal = Math.Max(0.1, inputStar + outputStar);
            var inputTarget = total * inputStar / starTotal;
            var outputTarget = total * outputStar / starTotal;
            AnimateColumnWidth(InputColumn, InputColumn.ActualWidth, inputTarget, new GridLength(inputStar, GridUnitType.Star), duration, easing);
            AnimateColumnWidth(OutputColumn, OutputColumn.ActualWidth, outputTarget, new GridLength(outputStar, GridUnitType.Star), duration, easing);
        }

        private void UpdateHistoryPanelState(bool isVisible)
        {
            if (isVisible)
            {
                HistoryColumn.MinWidth = 200;
                HistoryColumn.Width = new GridLength(_lastHistoryWidth);
                SplitterColumn.Width = new GridLength(SplitterSize);
                HistoryPanel.Opacity = 1;
                HistoryPanel.IsHitTestVisible = true;
                HistorySplitter.IsHitTestVisible = true;
            }
            else
            {
                HistoryColumn.MinWidth = 0;
                HistoryColumn.Width = new GridLength(0);
                SplitterColumn.Width = new GridLength(0);
                HistoryPanel.Opacity = 0;
                HistoryPanel.IsHitTestVisible = false;
                HistorySplitter.IsHitTestVisible = false;
            }
        }

        private void AnimateHistoryPanel(bool isVisible)
        {
            var duration = new Duration(TimeSpan.FromMilliseconds(240));
            var easing = new CubicEase { EasingMode = EasingMode.EaseInOut };

            if (isVisible)
            {
                HistoryColumn.MinWidth = 200;
                var targetWidth = _lastHistoryWidth > 0 ? _lastHistoryWidth : DefaultHistoryWidth;
                AnimateColumnWidth(HistoryColumn, HistoryColumn.ActualWidth, targetWidth, duration, easing);
                AnimateColumnWidth(SplitterColumn, SplitterColumn.ActualWidth, SplitterSize, duration, easing);
                AnimateOpacity(HistoryPanel, HistoryPanel.Opacity, 1, duration, easing);
                HistoryPanel.IsHitTestVisible = true;
                HistorySplitter.IsHitTestVisible = true;
            }
            else
            {
                _lastHistoryWidth = Math.Max(HistoryColumn.ActualWidth, 200);
                HistoryColumn.MinWidth = 0;
                AnimateColumnWidth(HistoryColumn, HistoryColumn.ActualWidth, 0, duration, easing);
                AnimateColumnWidth(SplitterColumn, SplitterColumn.ActualWidth, 0, duration, easing);
                AnimateOpacity(HistoryPanel, HistoryPanel.Opacity, 0, duration, easing);
                HistoryPanel.IsHitTestVisible = false;
                HistorySplitter.IsHitTestVisible = false;
            }
        }

        private void SetGridLength(RowDefinition row, GridLength value, bool animated, Duration duration, IEasingFunction easing)
        {
            if (!animated || row.Height.GridUnitType == GridUnitType.Star || value.GridUnitType == GridUnitType.Star)
            {
                row.Height = value;
                return;
            }

            var animation = CreateGridLengthAnimation(row.ActualHeight, value.Value, duration, easing);
            animation.Completed += (_, _) =>
            {
                row.Height = value;
                row.BeginAnimation(RowDefinition.HeightProperty, null);
            };
            row.BeginAnimation(RowDefinition.HeightProperty, animation);
        }

        private void SetGridLength(ColumnDefinition column, GridLength value, bool animated, Duration duration, IEasingFunction easing)
        {
            if (!animated || column.Width.GridUnitType == GridUnitType.Star || value.GridUnitType == GridUnitType.Star)
            {
                column.Width = value;
                return;
            }

            AnimateColumnWidth(column, column.ActualWidth, value.Value, duration, easing);
        }

        private static Converters.GridLengthAnimation CreateGridLengthAnimation(double from, double to, Duration duration, IEasingFunction easing)
        {
            return new Converters.GridLengthAnimation
            {
                From = new GridLength(from),
                To = new GridLength(to),
                Duration = duration,
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            };
        }

        private void AnimateColumnWidth(ColumnDefinition column, double from, double to, Duration duration, IEasingFunction easing)
        {
            AnimateColumnWidth(column, from, to, new GridLength(to), duration, easing);
        }

        private void AnimateColumnWidth(ColumnDefinition column, double from, double to, GridLength finalWidth, Duration duration, IEasingFunction easing)
        {
            var animation = CreateGridLengthAnimation(from, to, duration, easing);
            animation.Completed += (_, _) =>
            {
                column.Width = finalWidth;
                column.BeginAnimation(ColumnDefinition.WidthProperty, null);
            };
            column.BeginAnimation(ColumnDefinition.WidthProperty, animation);
        }

        private void AnimateRowHeight(RowDefinition row, double from, double to, GridLength finalHeight, Duration duration, IEasingFunction easing)
        {
            var animation = CreateGridLengthAnimation(from, to, duration, easing);
            animation.Completed += (_, _) =>
            {
                row.Height = finalHeight;
                row.BeginAnimation(RowDefinition.HeightProperty, null);
            };
            row.BeginAnimation(RowDefinition.HeightProperty, animation);
        }

        private void AnimateOpacity(UIElement element, double from, double to, Duration duration, IEasingFunction easing)
        {
            var animation = new DoubleAnimation
            {
                From = from,
                To = to,
                Duration = duration,
                EasingFunction = easing,
                FillBehavior = FillBehavior.Stop
            };
            animation.Completed += (_, _) =>
            {
                element.Opacity = to;
                element.BeginAnimation(UIElement.OpacityProperty, null);
            };
            element.BeginAnimation(UIElement.OpacityProperty, animation);
        }

        private void HistorySplitter_DragCompleted(object sender, DragCompletedEventArgs e)
        {
            _lastHistoryWidth = Math.Max(HistoryColumn.ActualWidth, 200);
        }

        private void ResizeGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                return;
            }

            if (sender is FrameworkElement element
                && element.Tag is string tag
                && Enum.TryParse(tag, out ResizeDirection direction))
            {
                var handle = new WindowInteropHelper(this).Handle;
                ReleaseCapture();
                SendMessage(handle, WmSysCommand, (IntPtr)(ScSize + (int)direction), IntPtr.Zero);
                e.Handled = true;
            }
        }

        private void HistoryListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ListBox listBox && DataContext is MainViewModel vm)
            {
                vm.SetSelectedHistoryItems(listBox.SelectedItems);
            }
        }

        private void InputOutputSplitter_DragCompleted(object sender, DragCompletedEventArgs e)
        {
        }

        private void HistoryCalendar_SelectedDatesChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is Calendar calendar && calendar.SelectedDate.HasValue)
            {
                var vm = _viewModel ?? DataContext as MainViewModel;
                if (vm != null && vm.HistoryDate != calendar.SelectedDate)
                {
                    vm.HistoryDate = calendar.SelectedDate;
                }

                HistoryDateButton.IsChecked = false;
            }
        }

        private void LayoutPreset_Click(object sender, RoutedEventArgs e)
        {
            LayoutButton.IsChecked = false;
        }

        private void SaveLayout_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null)
            {
                return;
            }

            var name = PromptForLayoutName("Save layout", $"Custom {_viewModel.LayoutPresets.Count(layout => layout.Kind == LayoutPresetKind.Custom) + 1}");
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            if (_viewModel.SaveCustomLayout(CaptureCurrentLayout(), name))
            {
                LayoutButton.IsChecked = false;
            }
        }

        private void UpdateLayout_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel?.UpdateActiveCustomLayout(CaptureCurrentLayout()) == true)
            {
                LayoutButton.IsChecked = false;
            }
        }

        private void RenameLayout_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel?.ActiveLayoutPreset == null)
            {
                return;
            }

            var name = PromptForLayoutName("Rename layout", _viewModel.ActiveLayoutPreset.Name);
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            if (_viewModel.RenameActiveCustomLayout(name))
            {
                LayoutButton.IsChecked = false;
            }
        }

        private void DeleteLayout_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel?.ActiveLayoutPreset == null)
            {
                return;
            }

            var result = MessageBox.Show(this, $"Delete layout \"{_viewModel.ActiveLayoutPreset.Name}\"?", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes && _viewModel.DeleteActiveCustomLayout())
            {
                LayoutButton.IsChecked = false;
            }
        }

        private void ResetLayouts_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null)
            {
                return;
            }

            var result = MessageBox.Show(this, "Reset all custom layouts?", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result == MessageBoxResult.Yes && _viewModel.ResetCustomLayouts())
            {
                LayoutButton.IsChecked = false;
            }
        }

        private string? PromptForLayoutName(string title, string initialName)
        {
            var input = new TextBox
            {
                Text = initialName,
                MinWidth = 260,
                Height = 32,
                Padding = new Thickness(8, 4, 8, 4),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            input.SelectAll();

            var okButton = new Button
            {
                Content = "OK",
                MinWidth = 72,
                Height = 32,
                IsDefault = true
            };
            var cancelButton = new Button
            {
                Content = "Cancel",
                MinWidth = 72,
                Height = 32,
                Margin = new Thickness(8, 0, 0, 0),
                IsCancel = true
            };

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };
            buttons.Children.Add(okButton);
            buttons.Children.Add(cancelButton);

            var panel = new StackPanel { Margin = new Thickness(16) };
            panel.Children.Add(new TextBlock
            {
                Text = "Layout name",
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            });
            panel.Children.Add(input);
            panel.Children.Add(buttons);

            var dialog = new Window
            {
                Owner = this,
                Title = title,
                Content = panel,
                Width = 340,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.NoResize
            };

            okButton.Click += (_, _) => dialog.DialogResult = true;
            dialog.Loaded += (_, _) => input.Focus();

            return dialog.ShowDialog() == true ? input.Text.Trim() : null;
        }

        private void OperationDetailButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement element && element.Tag is OperationHistoryItem item)
            {
                ShowOperationDetail(item);
            }
        }

        private void ShowOperationDetail(OperationHistoryItem item)
        {
            var panel = new StackPanel
            {
                Margin = new Thickness(18)
            };

            panel.Children.Add(CreateDetailField(LocalizationService.Get("OperationTimeLabel"), item.OperationTime.ToString("yyyy-MM-dd HH:mm:ss")));
            panel.Children.Add(CreateDetailField(LocalizationService.Get("OperationTypeLabel"), item.OperationType));
            panel.Children.Add(CreateDetailField(LocalizationService.Get("OperationStatusLabel"), item.Status));

            panel.Children.Add(new TextBlock
            {
                Text = LocalizationService.Get("OperationSqlLabel"),
                FontWeight = FontWeights.SemiBold,
                Foreground = FindResource("AppMutedTextBrush") as Brush,
                Margin = new Thickness(0, 8, 0, 6)
            });

            panel.Children.Add(new TextBox
            {
                Text = item.SqlText,
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MinHeight = 150,
                MaxHeight = 210,
                Padding = new Thickness(10),
                BorderBrush = FindResource("AppStrokeBrush") as Brush,
                Background = FindResource("AppControlBrush") as Brush,
                Foreground = FindResource("AppTextBrush") as Brush
            });

            var closeButton = new Button
            {
                Content = LocalizationService.Get("CommonClose"),
                MinWidth = 90,
                Height = 34,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0),
                IsDefault = true,
                IsCancel = true,
                Style = TryFindResource("ChromeButtonStyle") as Style
            };
            panel.Children.Add(closeButton);

            var dialog = new Window
            {
                Owner = this,
                Title = LocalizationService.Get("OperationDetailTitle"),
                Content = panel,
                Width = 520,
                SizeToContent = SizeToContent.Height,
                MaxHeight = 460,
                Background = FindResource("AppSurfaceBrush") as Brush,
                Icon = new BitmapImage(new Uri("pack://application:,,,/icon.ico")),
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ResizeMode = ResizeMode.CanResize
            };

            closeButton.Click += (_, _) => dialog.Close();
            ThemeService.ApplyTo(dialog, _configService.CurrentConfig.ThemeMode);
            dialog.Loaded += (_, _) => WindowStateService.FitDialogToWorkArea(dialog);
            dialog.ShowDialog();
        }

        private UIElement CreateDetailField(string label, string value)
        {
            var panel = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 8)
            };
            panel.Children.Add(new TextBlock
            {
                Text = label,
                FontWeight = FontWeights.SemiBold,
                Foreground = FindResource("AppMutedTextBrush") as Brush,
                Margin = new Thickness(0, 0, 0, 4)
            });
            panel.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(value) ? "-" : value,
                Foreground = FindResource("AppTextBrush") as Brush,
                TextWrapping = TextWrapping.Wrap
            });
            return panel;
        }

        private LayoutPreset CaptureCurrentLayout()
        {
            var inputSize = _currentOrientation == InputOutputOrientation.Horizontal ? InputColumn.ActualWidth : InputRow.ActualHeight;
            var outputSize = _currentOrientation == InputOutputOrientation.Horizontal ? OutputColumn.ActualWidth : OutputRow.ActualHeight;
            var total = Math.Max(1, inputSize + outputSize);

            return new LayoutPreset
            {
                Id = "captured-layout",
                Name = "Captured Layout",
                Kind = LayoutPresetKind.Custom,
                InputOutputOrientation = _currentOrientation,
                InputRatio = inputSize / total,
                OutputRatio = outputSize / total,
                HistoryVisible = _viewModel?.IsHistoryVisible ?? HistoryPanel.IsHitTestVisible,
                HistoryWidth = Math.Max(HistoryColumn.ActualWidth, _lastHistoryWidth),
                HistoryPlacement = HistoryPlacement.Right,
                WindowWidth = ActualWidth > 0 ? ActualWidth : Width,
                WindowHeight = ActualHeight > 0 ? ActualHeight : Height,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow
            };
        }

        private void ModelComboBox_DropDownOpened(object sender, EventArgs e)
        {
            if (sender is not ComboBox combo || ActualHeight <= 0)
            {
                return;
            }

            var position = combo.TransformToAncestor(this).Transform(new Point(0, 0));
            const double margin = 16;
            var below = ActualHeight - (position.Y + combo.ActualHeight) - margin;
            var above = position.Y - margin;
            var available = Math.Max(below, above);
            combo.MaxDropDownHeight = Math.Max(120, available);
        }

        private void ScheduleWindowStateSave()
        {
            if (!_isLoaded || _isRestoringWindowState)
            {
                return;
            }

            _windowStateSaveTimer.Stop();
            _windowStateSaveTimer.Start();
        }

        private void SaveWindowState()
        {
            WindowStateService.Capture(this, _configService.CurrentConfig);
            _configService.SaveConfig();
        }
    }
}
