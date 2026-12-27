using System;
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows;
using System.Linq;
using System.Windows.Media.Animation;
using TranSnowCasement.Services;
using TranSnowCasement.ViewModels;

namespace TranSnowCasement.Views
{
    public partial class SettingsWindow : Window
    {
        private readonly ConfigService _configService;
        private SettingsViewModel? _viewModel;

        public SettingsWindow()
            : this((Application.Current as App)?.ConfigService ?? ConfigService.Default)
        {
        }

        internal SettingsWindow(ConfigService configService)
        {
            _configService = configService;
            InitializeComponent();
            SetResourceReference(ShadowPaletteProperty, "AppShadows");
            PreviewMouseMove += (_, e) =>
            {
                if (_dragCandidate == null) return;
                if (e.LeftButton == MouseButtonState.Pressed) TrackProvider(e.GetPosition(this));
                else FinishProviderDrag(false);
            };
            PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (_dragCandidate == null) return;
                TrackProvider(e.GetPosition(this));
                FinishProviderDrag(true);
                e.Handled = true;
            };
            LostMouseCapture += (_, _) => FinishProviderDrag(false);
            MouseLeave += (_, _) => { if (!IsMouseCaptured) FinishProviderDrag(false); };
            PreviewKeyDown += (_, e) =>
            {
                if (_dragCandidate == null || e.Key != Key.Escape) return;
                FinishProviderDrag(false);
                e.Handled = true;
            };
            DataContextChanged += OnDataContextChanged;
            Loaded += OnLoaded;
            SizeChanged += (_, _) => UpdateNavigationPlacement();
            DataContext = new SettingsViewModel(configService);
            Closed += (_, _) => ThemeService.ApplyPrism(_configService.CurrentConfig);
            SettingsTabs.SelectionChanged += (_, e) =>
            {
                if (e.OriginalSource == SettingsTabs && ThemeService.Motion && SettingsTabs.SelectedContent is UIElement panel)
                    panel.BeginAnimation(OpacityProperty, new DoubleAnimation(.4, 1, TimeSpan.FromMilliseconds(160)));
            };
            ThemeService.ApplyTo(this, configService.CurrentConfig.ThemeMode);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            WindowStateService.FitDialogToWorkArea(this);
            ProviderNavigation.SelectedItem = _viewModel?.TranslationProviders.FirstOrDefault(p => p.Name == _viewModel.SelectedProvider)
                ?? _viewModel?.TranslationProviders.FirstOrDefault();
            if (ProviderNavigation.SelectedItem is ProviderSettingsItem initial) JumpToProvider(initial);
            RefreshSwatches();
            UpdateNavigationPlacement();
            var config = _configService.CurrentConfig;
            LocalizationService.Apply(config.AppLanguage);
            ThemeService.ApplyTo(this, config.ThemeMode);
        }

        private void UpdateNavigationPlacement()
        {
            Swatches.Columns = ActualWidth < 810 ? 2 : 4;
            SettingsTabs.TabStripPlacement = ActualWidth < 810 ? Dock.Top : Dock.Left;
        }

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            }

            _viewModel = DataContext as SettingsViewModel;
            if (_viewModel != null)
            {
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            }
        }

        private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_viewModel is not { } vm) return;
            if (e.PropertyName is nameof(vm.LayeredShadows) or nameof(vm.ShadowStrength)
                or nameof(vm.ShadowContact) or nameof(vm.ShadowKey) or nameof(vm.ShadowAmbient))
            {
                ThemeService.PreviewShadows(vm.ShadowDraft);
            }
            if (e.PropertyName is "ThemeMode" or "PrismPair" or "ReduceMotion" or "GlassOpacity" or "FollowLight" or "ShowMountains" or "ReadingSize")
            {
                ThemeService.Preview(vm.ThemeMode, vm.PrismPair, vm.GlassOpacity, vm.ShowMountains, vm.ReduceMotion, vm.ReadingSize, vm.FollowLight);
                RefreshSwatches();
            }
        }

        private int _shadowLevel = 2;
        private static readonly DependencyProperty ShadowPaletteProperty = DependencyProperty.Register(
            "CurrentShadows", typeof(ShadowPalette), typeof(SettingsWindow),
            new PropertyMetadata(null, (o, _) => ((SettingsWindow)o).ShowShadowValues()));

        private void SelectShadowLevel(object sender, RoutedEventArgs args)
        {
            _shadowLevel = (int)Controls.DepthBorder.GetLevel((RadioButton)sender);
            ShowShadowValues();
        }

        private void ShowShadowValues()
        {
            if (ShadowRole == null || GetValue(ShadowPaletteProperty) is not ShadowPalette palette) return;
            ShadowRole.SetResourceReference(TextBlock.TextProperty, "ShadowRole" + _shadowLevel);
            ShadowMessage.SetResourceReference(TextBlock.TextProperty, "ShadowUnits");
            var layers = palette.Layers(_shadowLevel);
            TextBlock[][] cells = [[Param11,Param12,Param13,Param14], [Param21,Param22,Param23,Param24], [Param31,Param32,Param33,Param34]];
            for (var i=0; i<cells.Length; i++)
            {
                var row = cells[i];
                var layer = layers.ElementAtOrDefault(i);
                row[0].Text = layers.Length == 0 ? "—" : layer.Y.ToString("0.##");
                row[1].Text = layers.Length == 0 ? "—" : layer.Blur.ToString("0.##");
                row[2].Text = layers.Length == 0 ? "—" : layer.Spread.ToString("0.##");
                row[3].Text = (100*layer.Alpha).ToString("0.##") + "%";
            }
        }

        private void CopyShadow(object sender, RoutedEventArgs args)
        {
            if (GetValue(ShadowPaletteProperty) is not ShadowPalette palette) return;
            try
            {
                Clipboard.SetText(palette.Css(_shadowLevel));
                ShadowMessage.SetResourceReference(TextBlock.TextProperty, "ShadowCopied");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                ShadowMessage.SetResourceReference(TextBlock.TextProperty, "ShadowFailed");
            }
        }

        internal void SelectSection(int index) => SettingsTabs.SelectedIndex = index;

        private void ProviderNavigation_KeyDown(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (Keyboard.Modifiers != ModifierKeys.Alt || key is not (Key.Left or Key.Right)
                || ProviderNavigation.SelectedItem is not ProviderSettingsItem item || _viewModel == null) return;
            e.Handled = true;
            var to = ProviderNavigation.SelectedIndex + (key == Key.Left ? -1 : 1);
            if (to < 0 || to >= ProviderNavigation.Items.Count) return;
            _viewModel.MoveProvider(item, to);
            ProviderNavigation.SelectedItem = item;
            ProviderNavigation.ScrollIntoView(item);
            ProviderNavigation.UpdateLayout();
            (ProviderNavigation.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem)?.Focus();
        }

        private void ChoosePrism(object sender, RoutedEventArgs args)
        {
            if (_viewModel == null || !int.TryParse((sender as Button)?.Tag as string, out int index)) return;
            _viewModel.PrismPair = index / 2;
            _viewModel.ThemeMode = index % 2 == 0 ? "Light" : "Dark";
        }

        private void RefreshSwatches()
        {
            if (_viewModel == null) return;
            var active = _viewModel.PrismPair * 2 + (Resources["TranSnowUsesDarkPalette"] is true ? 1 : 0);
            foreach (Button button in Swatches.Children)
            {
                bool selected = button.Tag as string == active.ToString();
                button.SetResourceReference(BorderBrushProperty, selected ? "AppAccentBrush" : "AppStrokeBrush");
                button.SetResourceReference(BackgroundProperty, selected ? "AppAccentSoftBrush" : "AppCardBrush");
            }
        }

        private Point _dragOrigin;
        private ProviderSettingsItem? _dragCandidate;
        private ListBoxItem? _dropTarget;
        private bool _moving;

        private void ProviderHandle_OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Border { DataContext: ProviderSettingsItem item }) return;
            ProviderNavigation.SelectedItem = item;
            // A non-activated host may refuse capture. Continue tracking inside the window.
            CaptureMouse();
            _dragOrigin = e.GetPosition(this);
            _dragCandidate = item;
            e.Handled = true;
        }

        private void TrackProvider(Point point)
        {
            if (_dragCandidate == null || _viewModel == null) return;
            if (!_moving && Math.Abs(point.X - _dragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(point.Y - _dragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _moving = true;
            var local = TranslatePoint(point, ProviderNavigation);
            var hit = ProviderNavigation.InputHitTest(local) as DependencyObject;
            var target = hit == null ? null : ItemsControl.ContainerFromElement(ProviderNavigation, hit) as ListBoxItem;
            if (target?.DataContext == _dragCandidate) target = null;
            Cursor = target == null ? Cursors.No : Cursors.SizeWE;
            if (target == _dropTarget) return;
            ClearIndicator();
            if (target == null) return;
            _dropTarget = target;
            var index = ProviderNavigation.ItemContainerGenerator.IndexFromContainer(target);
            bool forward = index > _viewModel.TranslationProviders.IndexOf(_dragCandidate);
            target.SetResourceReference(BorderBrushProperty, "AppAccentBrush");
            target.BorderThickness = forward ? new Thickness(0,0,3,0) : new Thickness(3,0,0,0);
            target.BringIntoView();
        }

        private void ClearIndicator()
        {
            _dropTarget?.ClearValue(BorderBrushProperty);
            _dropTarget?.ClearValue(BorderThicknessProperty);
            _dropTarget = null;
        }

        private void FinishProviderDrag(bool commit)
        {
            if (_dragCandidate is not { } item) return;
            int index = _dropTarget == null ? -1 : ProviderNavigation.ItemContainerGenerator.IndexFromContainer(_dropTarget);
            _dragCandidate = null;
            _moving = false;
            ClearIndicator();
            ClearValue(CursorProperty);
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (!commit || index < 0 || _viewModel == null) return;
            _viewModel.MoveProvider(item, index);
            ProviderNavigation.SelectedItem = item;
            ProviderNavigation.ScrollIntoView(item);
            JumpToProvider(item);
            if (ThemeService.Motion && ProviderNavigation.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem moved)
                moved.BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, TimeSpan.FromMilliseconds(180)));
        }

        private void ProviderNavigation_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProviderNavigation.SelectedItem is ProviderSettingsItem item) JumpToProvider(item);
            else Dispatcher.BeginInvoke(new Action(() =>
            {
                if (ProviderNavigation.SelectedIndex < 0 && ProviderNavigation.Items.Count > 0)
                    ProviderNavigation.SelectedIndex = 0;
            }));
        }

        private void JumpToProvider(ProviderSettingsItem item)
        {
            if (_viewModel == null) return;
            foreach (var entry in _viewModel.TranslationProviders)
                entry.IsEditing = ReferenceEquals(entry, item);
            ProviderScroll?.ScrollToHome();
            if (ThemeService.Motion && ProviderScroll != null)
                ProviderScroll.BeginAnimation(OpacityProperty, new DoubleAnimation(.55, 1, TimeSpan.FromMilliseconds(160)));
        }

        private void AddProvider_OnClick(object sender, RoutedEventArgs e)
        {
            // Button.Click precedes command execution; wait until the new card is generated.
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (_viewModel == null || _viewModel.TranslationProviders.Count == 0) return;
                var item = _viewModel.TranslationProviders[^1];
                ProviderNavigation.SelectedItem = item;
                ProviderNavigation.ScrollIntoView(item);
                JumpToProvider(item);
            }));
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_viewModel?.IsStorageBusy == true) e.Cancel = true;
            base.OnClosing(e);
        }
    }
}
