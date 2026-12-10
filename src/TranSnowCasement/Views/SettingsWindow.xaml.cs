using System;
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows;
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
            DataContextChanged += OnDataContextChanged;
            Loaded += OnLoaded;
            SizeChanged += (_, _) => UpdateNavigationPlacement();
            DataContext = new SettingsViewModel(configService);
            ThemeService.ApplyTo(this, configService.CurrentConfig.ThemeMode);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            WindowStateService.FitDialogToWorkArea(this);
            UpdateNavigationPlacement();
            var config = _configService.CurrentConfig;
            LocalizationService.Apply(config.AppLanguage);
            ThemeService.ApplyTo(this, config.ThemeMode);
        }

        private void UpdateNavigationPlacement()
        {
            SettingsTabs.TabStripPlacement = ActualWidth < 760 ? Dock.Top : Dock.Left;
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
            if (e.PropertyName == nameof(SettingsViewModel.ThemeMode) && _viewModel != null)
            {
                ThemeService.ApplyTo(this, _viewModel.ThemeMode);
            }
        }

        private Point _dragOrigin;
        private ProviderSettingsItem? _dragCandidate;
        private ProviderSettingsItem? _draggingProvider;

        private void ProviderHandle_OnMouseDown(object sender, MouseButtonEventArgs e)
        {
            _dragOrigin = e.GetPosition(this);
            _dragCandidate = (sender as FrameworkElement)?.DataContext as ProviderSettingsItem;
        }

        private void ProviderHandle_OnMouseMove(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) { _dragCandidate = null; return; }
            var point = e.GetPosition(this);
            if (_dragCandidate == null ||
                (Math.Abs(point.X - _dragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance &&
                 Math.Abs(point.Y - _dragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance)) return;
            _draggingProvider = _dragCandidate;
            _dragCandidate = null;
            try
            {
                DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(ProviderSettingsItem), _draggingProvider), DragDropEffects.Move);
            }
            finally { _draggingProvider = null; }
        }

        private bool IsProviderDrag(DragEventArgs e) => _draggingProvider != null &&
            ReferenceEquals(e.Data.GetData(typeof(ProviderSettingsItem)), _draggingProvider);

        private void ProviderCard_OnDragOver(object sender, DragEventArgs e)
        {
            if (!IsProviderDrag(e)) return;
            var card = (Border)sender;
            var before = e.GetPosition(card).Y < card.ActualHeight / 2;
            card.BorderBrush = (Brush)FindResource("AppAccentBrush");
            card.BorderThickness = before ? new Thickness(1, 3, 1, 1) : new Thickness(1, 1, 1, 3);
            var y = e.GetPosition(ProviderScroll).Y;
            if (y < 48) ProviderScroll.ScrollToVerticalOffset(ProviderScroll.VerticalOffset - 18);
            else if (y > ProviderScroll.ActualHeight - 48) ProviderScroll.ScrollToVerticalOffset(ProviderScroll.VerticalOffset + 18);
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }

        private void ProviderCard_OnDragLeave(object sender, DragEventArgs e) => ClearDropIndicator((Border)sender);

        private static void ClearDropIndicator(Border card)
        {
            card.ClearValue(Border.BorderBrushProperty);
            card.ClearValue(Border.BorderThicknessProperty);
        }

        private void ProviderCard_OnDrop(object sender, DragEventArgs e)
        {
            var card = (Border)sender;
            ClearDropIndicator(card);
            if (!IsProviderDrag(e) || _viewModel == null || card.DataContext is not ProviderSettingsItem target) return;
            var item = _draggingProvider!;
            var source = _viewModel.TranslationProviders.IndexOf(item);
            var destination = _viewModel.TranslationProviders.IndexOf(target);
            if (e.GetPosition(card).Y >= card.ActualHeight / 2) destination++;
            if (source < destination) destination--;
            _viewModel.MoveProvider(item, destination);
            ProviderNavigation.SelectedItem = item;
            JumpToProvider(item);
            e.Handled = true;
        }

        private void ProviderNavigation_OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProviderNavigation.SelectedItem is ProviderSettingsItem item) JumpToProvider(item);
        }

        private void JumpToProvider(ProviderSettingsItem item)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (ProviderCards.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement container)
                    container.BringIntoView();
            }));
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
