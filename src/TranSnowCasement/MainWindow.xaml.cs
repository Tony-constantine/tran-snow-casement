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
        private const double SplitterSize = 16;
        private const int WmSysCommand = 0x112;
        private const int ScSize = 0xF000;
        private const double DefaultHistoryWidth = 324;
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
            WorkArea.SizeChanged += (_, _) => FitWorkspace();
            OutputCard.SizeChanged += (_, args) =>
            {
                if (args.WidthChanged) SetPanelTools(InputOutputSplitter.ResizeDirection != GridResizeDirection.Columns);
            };
            Closed += (_, _) => StopReading();
            IsVisibleChanged += (_, _) => { if (!IsVisible) StopReading(); };
            Activated += (_, _) => RefreshTools();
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
            if (QuickPopup.IsOpen)
            {
                if (key == Key.Escape) { CloseQuickTools(sender, e); e.Handled = true; }
                return;
            }
            if (key == Key.D && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                Compare_Click(sender, e);
                e.Handled = true;
                return;
            }
            if (Reader.IsVisible && PairList.IsKeyboardFocusWithin && key is Key.Up or Key.Down)
            {
                SelectPair(PairList.SelectedIndex + (key == Key.Up ? -1 : 1));
                e.Handled = true;
                return;
            }
            if (key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && _viewModel != null)
            {
                _viewModel.IsHistoryVisible = true;
                Dispatcher.BeginInvoke(new Action(() => { SearchBox.Focus(); SearchBox.SelectAll(); }));
                e.Handled = true;
                return;
            }
            if (key == Key.Escape)
            {
                e.Handled = true;
                foreach (var combo in new[] { TargetLanguage, ModelComboBox, HistoryProviderSelector, HistoryModelSelector })
                {
                    if (combo.IsDropDownOpen)
                    {
                        combo.IsDropDownOpen = false;
                        combo.Focus();
                        return;
                    }
                }

                if (LayoutPopup.IsOpen)
                {
                    LayoutPopup.IsOpen = false;
                    LayoutButton.Focus();
                    return;
                }

                if (HistoryDateButton.IsChecked == true)
                {
                    HistoryDateButton.IsChecked = false;
                    HistoryDateButton.Focus();
                    return;
                }

                if (InputOutputSplitter.IsDragging) { InputOutputSplitter.CancelDrag(); return; }
                if (Reader.IsVisible) { SetReading(false); return; }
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
            TranslationSelectors.Width = Math.Clamp(ActualWidth - 545, 194, 330);
            BrandName.Visibility = ActualWidth < 870 ? Visibility.Collapsed : Visibility.Visible;
            HistoryColumn.MaxWidth = Math.Max(264, Math.Min(460, ActualWidth - 495));
            MaxIcon.SetResourceReference(TagProperty, WindowState == WindowState.Maximized ? "Casement.Copy" : "Casement.Square");
            Grid.SetColumnSpan(TranslationSelectors, 1);
            FitWorkspace();
        }

        private void FitWorkspace()
        {
            // Keep the toolbar reachable when a wide history column is restored on a smaller screen.
            HistoryColumn.MaxWidth = Math.Max(264, ActualWidth - 460);
            var narrow = WorkArea.ActualWidth < (LocalizationService.CurrentLanguage == "en-US" ? 810 : 690);
            CompareLabel.Visibility = WorkArea.ActualWidth < 565 ? Visibility.Collapsed : Visibility.Visible;
            WorkspaceTitle.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            HistoryTitle.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            StatusGroup.Visibility = WorkArea.ActualWidth < 476 ? Visibility.Collapsed : Visibility.Visible;
            if (_viewModel?.ActiveLayoutPreset is not { } preset || WorkArea.ActualWidth < 10) return;
            var horizontal = preset.InputOutputOrientation == InputOutputOrientation.Horizontal && WorkArea.ActualWidth >= 550;
            SetPanelTools(!horizontal);
            ReflectLayout(horizontal);
            if (horizontal != (InputOutputSplitter.ResizeDirection == GridResizeDirection.Columns))
                ApplyWorkspaceOrientation(preset, false);
        }

        private void SetPanelTools(bool stacked)
        {
            var width = WorkArea.ActualWidth;
            var tight = stacked ? width < 550 : OutputCard.ActualWidth < 340;
            TextSizeButton.Visibility = (stacked ? width < 460 : OutputCard.ActualWidth < 288)
                ? Visibility.Collapsed : Visibility.Visible;
            CopyLabel.Visibility = tight ? Visibility.Collapsed : Visibility.Visible;
            InputCount.Visibility = OutputCount.Visibility = (stacked ? width < 530 : OutputCard.ActualWidth < 310)
                ? Visibility.Collapsed : Visibility.Visible;
            InputRidge.Height = OutputRidge.Height = stacked ? 54 : 110;
            AutoLabel.HorizontalAlignment = TargetLanguage.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            AutoLabel.Margin = TargetLanguage.Margin = stacked ? new Thickness(76,0,0,0) : new Thickness(0);
            InputTextBox.Padding = OutputTextBox.Padding = new Thickness(9,stacked ? 6 : 14,9,6);
            Grid.SetRow(SwapButton, stacked ? 1 : 0);
            Grid.SetColumn(SwapButton, stacked ? 0 : 1);
            SwapButton.VerticalAlignment = stacked ? VerticalAlignment.Center : VerticalAlignment.Top;
            SwapButton.Margin = stacked ? new Thickness(0,-10,0,-10) : new Thickness(-10,12,-10,0);
            SwapIcon.SetResourceReference(TagProperty, stacked ? "Casement.ArrowUpDown" : "Casement.ArrowRightLeft");
            foreach (var tools in new[] { InputTools, OutputTools })
            {
                Grid.SetRow(tools, stacked ? 0 : 2);
                tools.HorizontalAlignment = stacked ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
                tools.VerticalAlignment = VerticalAlignment.Center;
                tools.Margin = stacked ? new Thickness(0,0,7,0) : new Thickness(13,0,13,8);
            }
            InputHeading.Height = OutputHeading.Height = stacked ? 44 : 57;

        }

        private void QuickLayout(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null || sender is not Button { Tag: string id }) return;
            var preset = _viewModel.LayoutPresets.FirstOrDefault(p => p.Id == id);
            if (preset == null) return;
            SetReading(false);
            if (id == "compare-horizontal-history" && WorkArea.ActualWidth < 550)
                WindowStateService.ApplyLayoutSize(this, preset.WindowWidth, preset.WindowHeight);
            if (_viewModel.ActiveLayoutPreset == preset) ApplyLayout(preset, true);
            else _viewModel.ApplyLayoutCommand.Execute(preset);
            if (id == "input-focused") InputTextBox.Focus();
        }

        private void RefreshTools()
        {
            if (_viewModel is not { } vm) return;
            ReflectLayout(InputOutputSplitter.ResizeDirection == GridResizeDirection.Columns);
            ThemeIcon.SetResourceReference(TagProperty, Resources["TranSnowUsesDarkPalette"] is true ? "Casement.Sun" : "Casement.Moon");
            UpdateStatus();
        }

        private void ReflectLayout(bool horizontal)
        {
            var id = _viewModel?.ActiveLayoutPreset?.Id;
            if (id != "input-focused") id = horizontal ? "compare-horizontal-history" : "classic-vertical-history";
            foreach (var button in new[] { DualButton, StackedButton, FocusModeButton })
            {
                bool selected = button.Tag as string == id;
                button.SetResourceReference(ForegroundProperty, selected ? "AppAccentBrush" : "AppMutedTextBrush");
                if (selected) PositionLens(button, true);
                button.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        private readonly System.Diagnostics.Stopwatch _elapsed = new();

        private void UpdateStatus()
        {
            if (_viewModel is not { } vm) return;
            WaitLayer.Visibility = vm.IsLoading && string.IsNullOrEmpty(vm.OutputText) ? Visibility.Visible : Visibility.Collapsed;
            if (WaitLayer.IsVisible) WaitDots.Refresh();
            bool failed = vm.OutputText?.StartsWith("Error:", StringComparison.Ordinal) == true;
            string status = vm.IsLoading ? "Working" : failed ? "Failed" : string.IsNullOrWhiteSpace(vm.OutputText) ? "Ready" : "Finished";
            LayoutIndicator.SetResourceReference(TextBlock.TextProperty, status);
            LayoutIndicator.SetResourceReference(ForegroundProperty, failed ? "AppDangerBrush" : status == "Finished" ? "AppSuccessBrush" : "AppMutedTextBrush");
            StateIcon.SetResourceReference(TagProperty, "Casement." + (status switch
            {
                "Working" => "LoaderCircle", "Failed" => "CircleAlert",
                "Finished" => "CircleCheck", _ => "TextCursorInput"
            }));
            if (vm.IsLoading && !_elapsed.IsRunning) _elapsed.Restart();
            if (!vm.IsLoading && _elapsed.IsRunning) _elapsed.Stop();
            ElapsedLabel.Text = status == "Finished" && _elapsed.ElapsedMilliseconds > 0 && WorkArea.ActualWidth >= 565
                ? $"·   {_elapsed.Elapsed.TotalSeconds:F2} s" : "";
            ActionLabel.SetResourceReference(TextBlock.TextProperty, vm.IsLoading ? "Stop" : "MainTranslate");
            ActionIcon.SetResourceReference(TagProperty, vm.IsLoading ? "Casement.CircleStop" : "Casement.Languages");
            KeyCap.Visibility = vm.IsLoading ? Visibility.Collapsed : Visibility.Visible;
            ReadInput.IsEnabled = !string.IsNullOrWhiteSpace(vm.InputText);
            ReadOutput.IsEnabled = CopyOutput.IsEnabled = SwapButton.IsEnabled = status == "Finished";
            EraseInput.IsEnabled = ClearAction.IsEnabled = !vm.IsLoading &&
                (!string.IsNullOrEmpty(vm.InputText) || !string.IsNullOrEmpty(vm.OutputText));
            TranslateAction.IsEnabled = vm.IsLoading || !string.IsNullOrWhiteSpace(vm.InputText);
            InputTextBox.IsReadOnly = vm.IsLoading;
            HistoryPanel.IsEnabled = !vm.IsLoading;
            TargetLanguage.IsEnabled = TranslationSelectors.IsEnabled = !vm.IsLoading;
        }

        private void Translate_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;
            if (_viewModel.IsLoading) _viewModel.TranslateCommand.Cancel();
            else if (_viewModel.TranslateCommand.CanExecute(null)) _viewModel.TranslateCommand.Execute(null);
        }

        private void Prism_Click(object sender, RoutedEventArgs e) => _viewModel?.ShowPreferences(true);
        private void Theme_Click(object sender, RoutedEventArgs e)
        {
            var cfg = ConfigService.CloneConfig(_configService.CurrentConfig);
            cfg.ThemeMode = Resources["TranSnowUsesDarkPalette"] is true ? "Light" : "Dark";
            SaveAppearance(cfg);
        }

        private void SaveAppearance(AppConfig cfg)
        {
            if (_configService.CommitConfig(cfg, out var error) == ConfigSaveResult.Failed)
            {
                MessageBox.Show(this, error, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            ThemeService.ApplyPrism(cfg);
            RefreshTools();
        }

        private void Pin_Click(object sender, RoutedEventArgs e) => Topmost = !Topmost;
        private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        private void Maximize_Click(object sender, RoutedEventArgs e) =>
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        private void Paste_Click(object sender, RoutedEventArgs e)
        {
            if (InputTextBox.IsReadOnly) return;
            InputTextBox.Focus();
            InputTextBox.Paste();
        }

        private void Swap_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel is not { IsLoading: false } vm || string.IsNullOrWhiteSpace(vm.OutputText) || vm.OutputText.StartsWith("Error:")) return;
            var previous = vm.InputText;
            vm.InputText = vm.OutputText;
            vm.SetCompletedPair(vm.InputText, previous);
            vm.SelectedTargetLanguage = previous.Any(c => c >= 0x3040 && c <= 0x30ff) ? "Japanese"
                : previous.Any(c => c >= 0x4e00 && c <= 0x9fff) ? "Chinese" : "English";
        }

        private dynamic? _voice;
        private void StopReading()
        {
            if (_voice == null) return;
            try { _voice.Speak("", 3); }
            catch (COMException) { }
            finally { Marshal.FinalReleaseComObject(_voice); _voice = null; }
        }
        private void Speak_Click(object sender, RoutedEventArgs e)
        {
            var text = (sender as Button)?.Tag as string == "Input" ? InputTextBox.Text : OutputTextBox.Text;
            if (string.IsNullOrWhiteSpace(text)) return;
            try
            {
                bool playing = _voice != null && _voice!.Status.RunningState == 2;
                StopReading();
                if (playing) return;
                _voice = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true)!);
                _voice!.Speak(text, 17); // Asynchronous plain text.
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Title); }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            SaveWindowState();
            Hide();
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _isLoaded = true;
            UpdateToolbarLayout();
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

            RefreshTools();
            FilterToggle.IsChecked = !string.IsNullOrEmpty(_configService.CurrentConfig.HistoryDate) ||
                _configService.CurrentConfig.HistoryTodayOnly || !string.IsNullOrEmpty(_configService.CurrentConfig.HistoryProviderFilter) ||
                !string.IsNullOrEmpty(_configService.CurrentConfig.HistoryModelFilter);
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

            if (e.PropertyName is "IsLoading" or "OutputText" or "InputText")
            {
                if (Reader.Visibility == Visibility.Visible) SetReading(false);
                if (_viewModel?.IsLoading == false && e.PropertyName != "IsLoading") _elapsed.Reset();
                UpdateStatus();
                if (e.PropertyName == "IsLoading" && _viewModel?.IsLoading == false && ThemeService.Motion)
                    OutputTextBox.BeginAnimation(OpacityProperty, new DoubleAnimation(.3, 1, TimeSpan.FromMilliseconds(190)));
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
            var resizing = !animated || preset.Kind == LayoutPresetKind.Custom || preset.Id is "compact" or "history-focused" or "output-focused";
            animated &= ThemeService.Motion;
            RefreshTools();
            _isApplyingLayout = true;
            try
            {
                var previousOrientation = _currentOrientation;
                _currentOrientation = preset.InputOutputOrientation;
                _lastHistoryWidth = Math.Max(200, preset.HistoryWidth);

                if (resizing)
                    WindowStateService.ApplyLayoutSize(this, preset.WindowWidth, preset.WindowHeight);
                if (animated)
                    WorkspaceGrid.BeginAnimation(OpacityProperty, new DoubleAnimation(.5, 1, TimeSpan.FromMilliseconds(210)));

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
            if (!animated)
            {
                foreach (var row in WorkspaceGrid.RowDefinitions) row.BeginAnimation(RowDefinition.HeightProperty, null);
                foreach (var column in WorkspaceGrid.ColumnDefinitions) column.BeginAnimation(ColumnDefinition.WidthProperty, null);
            }
            var duration = new Duration(TimeSpan.FromMilliseconds(animated ? 220 : 1));
            var easing = new CubicEase { EasingMode = EasingMode.EaseInOut };
            var inputStar = Math.Max(0.2, preset.InputRatio);
            var outputStar = Math.Max(0.2, preset.OutputRatio);

            bool horizontal = preset.InputOutputOrientation == InputOutputOrientation.Horizontal &&
                (WorkArea.ActualWidth == 0 || WorkArea.ActualWidth >= 550);
            SetPanelTools(!horizontal);
            ReflectLayout(horizontal);
            InputRow.MinHeight = OutputRow.MinHeight = horizontal ? 0 : 115;
            InputColumn.MinWidth = OutputColumn.MinWidth = horizontal ? 235 : 0;
            if (horizontal)
            {
                Grid.SetRow(InputCard, 0);
                Grid.SetColumn(InputCard, 0);
                Grid.SetRowSpan(InputCard, 3);
                Grid.SetColumnSpan(InputCard, 1);

                Grid.SetRow(InputOutputSplitter, 0);
                Grid.SetColumn(InputOutputSplitter, 1);
                Grid.SetRowSpan(InputOutputSplitter, 3);
                Grid.SetColumnSpan(InputOutputSplitter, 1);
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
            HistoryIcon.SetResourceReference(TagProperty, isVisible ? "Casement.PanelRightClose" : "Casement.History");
            if (isVisible)
            {
                HistoryColumn.MinWidth = 264;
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
            HistoryIcon.SetResourceReference(TagProperty, isVisible ? "Casement.PanelRightClose" : "Casement.History");
            if (!ThemeService.Motion) { UpdateHistoryPanelState(isVisible); return; }
            var duration = new Duration(TimeSpan.FromMilliseconds(210));
            var easing = new CubicEase { EasingMode = EasingMode.EaseInOut };

            if (isVisible)
            {
                HistoryColumn.MinWidth = 264;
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
            RatioBadge.Visibility = Visibility.Collapsed;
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
            LayoutPopup.IsOpen = false;
            if (sender is not Button { DataContext: LayoutPreset preset } || _viewModel == null) return;
            SetReading(false);
            if (_viewModel.ActiveLayoutPreset == preset) ApplyLayout(preset, true);
            else _viewModel.ApplyLayoutCommand.Execute(preset);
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
                LayoutPopup.IsOpen = false;
            }
        }

        private void UpdateLayout_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel?.UpdateActiveCustomLayout(CaptureCurrentLayout()) == true)
            {
                LayoutPopup.IsOpen = false;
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
                LayoutPopup.IsOpen = false;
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
                LayoutPopup.IsOpen = false;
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
                LayoutPopup.IsOpen = false;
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
            var orientation = InputOutputSplitter.ResizeDirection == GridResizeDirection.Columns ? InputOutputOrientation.Horizontal : InputOutputOrientation.Vertical;
            var inputSize = orientation == InputOutputOrientation.Horizontal ? InputColumn.ActualWidth : InputRow.ActualHeight;
            var outputSize = orientation == InputOutputOrientation.Horizontal ? OutputColumn.ActualWidth : OutputRow.ActualHeight;
            var total = Math.Max(1, inputSize + outputSize);

            return new LayoutPreset
            {
                Id = "captured-layout",
                Name = "Captured Layout",
                Kind = LayoutPresetKind.Custom,
                InputOutputOrientation = orientation,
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
