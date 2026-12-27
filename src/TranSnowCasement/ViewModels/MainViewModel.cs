using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Windows;
using TranSnowCasement.Models;
using TranSnowCasement.Services;

namespace TranSnowCasement.ViewModels
{
    public partial class MainViewModel : ViewModelBase
    {
        private const string AllProviderFilter = "All providers";
        private const string AllModelFilter = "All models";
        private ITranslationService _translationService = new OllamaService("http://localhost:11434");
        private readonly HistoryService _historyService;
        private readonly ConfigService _configService;
        private readonly LayoutPresetService _layoutPresetService;
        private bool _isLoadingConfig;
        private bool _isSyncingSelection;
        private bool _isLoadingHistoryFilters;
        private Func<int, int, string?, DateTime?, bool, string?, string?, (IReadOnlyList<HistoryItem> Items, int Total)>? _historyQuery;
        private SemaphoreSlim? _historyQueryGate = new(1, 1);
        private CancellationTokenSource? _historyRequestCancellation;
        private int _historyRequestVersion;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanHistoryPrevious))]
        [NotifyPropertyChangedFor(nameof(CanHistoryNext))]
        private bool _isHistoryLoading;

        [ObservableProperty]
        private string _historyError = string.Empty;

        [ObservableProperty]
        private string _inputText = string.Empty;

        [ObservableProperty]
        private string _outputText = string.Empty;

        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private string _selectedTargetLanguage = "Chinese";

        [ObservableProperty]
        private string _selectedModel = "llama3";

        [ObservableProperty]
        private bool _prioritizeDatabaseQuery = true;
        
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CurrentIcon))]
        private string _currentProviderName = "Ollama";

        public string CurrentIcon
        {
            get
            {
                var provider = _configService.CurrentConfig.Providers.FirstOrDefault(p => p.Name == CurrentProviderName);
                return ProviderBrand.Resolve(provider?.BrandId, provider?.BaseUrl, provider?.ProviderType ?? "").Icon;
            }
        }

        [ObservableProperty]
        private ModelOption _selectedModelOption = new ModelOption();

        public ObservableCollection<ModelOption> AvailableModels { get; } = new ObservableCollection<ModelOption>();

        [ObservableProperty]
        private bool _isHistoryVisible;

        [ObservableProperty]
        private HistoryItem? _selectedHistoryItem;

        public ObservableCollection<HistoryItem> HistoryItems { get; } = new ObservableCollection<HistoryItem>();

        public ObservableCollection<HistoryItem> SelectedHistoryItems { get; } = new ObservableCollection<HistoryItem>();

        public ObservableCollection<OperationHistoryItem> OperationHistoryItems { get; } = new ObservableCollection<OperationHistoryItem>();

        public ObservableCollection<LayoutPreset> LayoutPresets { get; } = new ObservableCollection<LayoutPreset>();

        public ObservableCollection<string> HistoryProviderFilters { get; } = new ObservableCollection<string>();

        public ObservableCollection<string> HistoryModelFilters { get; } = new ObservableCollection<string>();

        [ObservableProperty]
        private LayoutPreset? _activeLayoutPreset;

        public bool CanManageActiveCustomLayout => ActiveLayoutPreset?.Kind == LayoutPresetKind.Custom;

        public string CustomLayoutUsageText => LocalizationService.Format(
            "LayoutCustomUsageFormat",
            Math.Min(_layoutPresetService.CustomLayouts.Count, LayoutPresetService.MaxVisibleCustomLayouts),
            LayoutPresetService.MaxVisibleCustomLayouts);

        [ObservableProperty]
        private string _historyKeyword = string.Empty;

        [ObservableProperty]
        private string _historyProviderFilter = AllProviderFilter;

        [ObservableProperty]
        private string _historyModelFilter = AllModelFilter;

        [ObservableProperty]
        private DateTime? _historyDate;

        public string HistoryDateDisplay => HistoryDate?.ToString("yyyy/M/d") ?? LocalizationService.Get("MainAllDates");

        public bool HasSelectedHistoryItems => SelectedHistoryItems.Count > 0;

        [ObservableProperty] private bool _hasHistoryFilter;
        public string HistoryCountLabel => LocalizationService.Format("HistoryTotal", HistoryTotalCount);
        public string SelectedHistorySummary => HasSelectedHistoryItems
            ? LocalizationService.Format("MainSelectedFormat", SelectedHistoryItems.Count)
            : LocalizationService.Get("MainNoSelection");

        [ObservableProperty]
        private bool _isTodayOnly;

        [ObservableProperty]
        private int _historyPage = 1;

        [ObservableProperty]
        private int _historyPageSize = 20;

        [ObservableProperty]
        private int _historyTotalCount;

        [ObservableProperty]
        private int _operationHistoryPage = 1;

        [ObservableProperty]
        private int _operationHistoryPageSize = 20;

        [ObservableProperty]
        private int _operationHistoryTotalCount;
        public bool IsDatabaseAvailable => _configService.IsDatabaseAvailable;

        public MainViewModel()
            : this((Application.Current as App)?.ConfigService ?? ConfigService.Default)
        {
        }

        internal MainViewModel(ConfigService configService)
        {
            _configService = configService;
            _historyService = new HistoryService(configService.Storage);
            _layoutPresetService = new LayoutPresetService(Path.Combine(configService.ProfileDirectory, "layouts.json"));
            
            LoadConfig();
            LoadLayoutPresets();
        }

        private void LoadConfig()
        {
            if (!string.IsNullOrEmpty(_configService.EnvironmentReadError))
            {
                return;
            }

            _isLoadingConfig = true;
            var config = _configService.CurrentConfig;

            CurrentProviderName = config.SelectedProvider;
            OnPropertyChanged(nameof(CurrentIcon));
            SelectedTargetLanguage = config.DefaultTargetLanguage;
            PrioritizeDatabaseQuery = config.PrioritizeDatabaseQuery;
            HistoryKeyword = config.HistoryKeyword ?? string.Empty;
            HistoryProviderFilter = string.IsNullOrWhiteSpace(config.HistoryProviderFilter) ? AllProviderFilter : config.HistoryProviderFilter;
            HistoryModelFilter = string.IsNullOrWhiteSpace(config.HistoryModelFilter) ? AllModelFilter : config.HistoryModelFilter;
            HistoryDate = DateTime.TryParse(config.HistoryDate, out var persistedDate) ? persistedDate : null;
            IsTodayOnly = config.HistoryTodayOnly;
            if (IsTodayOnly && HistoryDate == null)
            {
                HistoryDate = DateTime.Today;
            }
            // Populate AvailableModels with all configured models
            AvailableModels.Clear();
            foreach (var option in TranslationServiceFactory.GetConfiguredModels(config))
            {
                AvailableModels.Add(option);
            }

            // Set initial selection
            var currentOption = System.Linq.Enumerable.FirstOrDefault(AvailableModels, m => m.Provider == CurrentProviderName && m.Name == config.SelectedModel)
                ?? System.Linq.Enumerable.FirstOrDefault(AvailableModels, m => m.Provider == CurrentProviderName);
            if (currentOption != null)
            {
                SelectedModelOption = currentOption;
                SelectedModel = currentOption.Name;
            }
            else
            {
                SelectedModel = string.IsNullOrWhiteSpace(config.SelectedModel)
                    ? System.Linq.Enumerable.FirstOrDefault(AvailableModels)?.Name ?? "llama3"
                    : config.SelectedModel;
            }

            InitializeService();
            RefreshHistoryFilterOptions();
            LoadHistory();
            LoadOperationHistory();
            _isLoadingConfig = false;
            OnPropertyChanged(nameof(IsDatabaseAvailable));
            NotifyLocalizedComputedProperties();
        }

        private void InitializeService()
        {
            _translationService = TranslationServiceFactory.Create(_configService.CurrentConfig, CurrentProviderName);
        }

        partial void OnSelectedModelOptionChanged(ModelOption value)
        {
            if (value == null || _isSyncingSelection)
            {
                return;
            }

            if (!_configService.CurrentConfig.Providers.Any(p =>
                string.Equals(p.Name, value.Provider, StringComparison.OrdinalIgnoreCase)))
            {
                _isSyncingSelection = true;
                try
                {
                    SelectedModelOption = AvailableModels.FirstOrDefault(m =>
                        m.Provider == CurrentProviderName && m.Name == SelectedModel) ?? new ModelOption();
                }
                finally
                {
                    _isSyncingSelection = false;
                }
                if (Application.Current?.MainWindow != null)
                {
                    MessageBox.Show("该模型所属的服务商已不存在，请先在设置中恢复该服务商。", "TranSnow Casement",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            _isSyncingSelection = true;
            try
            {
                var providerChanged = CurrentProviderName != value.Provider;
                CurrentProviderName = value.Provider;
                SelectedModel = value.Name;
                if (!_isLoadingConfig)
                {
                    var provider = _configService.CurrentConfig.Providers.FirstOrDefault(p =>
                        string.Equals(p.Name, value.Provider, StringComparison.OrdinalIgnoreCase));
                    if (provider != null)
                    {
                        provider.Model = value.Name;
                    }
                }
                if (providerChanged)
                {
                    InitializeService();
                }
            }
            finally
            {
                _isSyncingSelection = false;
            }

            PersistCurrentSelection();
        }

        partial void OnSelectedModelChanged(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || _isSyncingSelection || _isLoadingConfig) return;

            _isSyncingSelection = true;
            try
            {
                var existing = System.Linq.Enumerable.FirstOrDefault(AvailableModels,
                    m => m.Name == value && m.Provider == CurrentProviderName);
                if (existing != null)
                {
                    SelectedModelOption = existing;
                }
                else
                {
                    // A typed model belongs only to the current provider.
                    var newOption = new ModelOption { Name = value, Provider = CurrentProviderName, IsSaved = false };
                    AvailableModels.Add(newOption);
                    SelectedModelOption = newOption;
                }

                var provider = _configService.CurrentConfig.Providers.FirstOrDefault(p =>
                    string.Equals(p.Name, CurrentProviderName, StringComparison.OrdinalIgnoreCase));
                if (provider != null)
                {
                    provider.Model = value;
                }
            }
            finally
            {
                _isSyncingSelection = false;
            }

            PersistCurrentSelection();
        }

        partial void OnSelectedTargetLanguageChanged(string value)
        {
            PersistCurrentSelection();
        }

        private string? _translatedSource;
        public bool CanCompare => !IsLoading && !string.IsNullOrWhiteSpace(OutputText)
            && !string.IsNullOrWhiteSpace(InputText) && InputText == _translatedSource;

        internal void SetCompletedPair(string source, string translation)
        {
            _translatedSource = source;
            OutputText = translation;
            OnPropertyChanged(nameof(CanCompare));
        }

        partial void OnInputTextChanged(string value) => OnPropertyChanged(nameof(CanCompare));
        partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(CanCompare));
        partial void OnOutputTextChanged(string value)
        {
            if (string.IsNullOrEmpty(value) || value.StartsWith("Error:", StringComparison.Ordinal))
                _translatedSource = null;
            OnPropertyChanged(nameof(CanCompare));
        }

        partial void OnSelectedHistoryItemChanged(HistoryItem? value)
        {
            if (value == null) return;

            // Reading history is independent of the providers/models still configured.
            InputText = value.SourceText;
            var translated = TranslationOutputCleaner.Clean(value.TranslatedText, value.SourceText);
            if (string.IsNullOrWhiteSpace(translated))
            {
                _translatedSource = null;
                OutputText = "此记录未包含有效译文。";
            }
            else SetCompletedPair(InputText, translated);
        }

        partial void OnActiveLayoutPresetChanged(LayoutPreset? value)
        {
            OnPropertyChanged(nameof(CanManageActiveCustomLayout));
        }

        partial void OnHistoryKeywordChanged(string value)
        {
            if (_isLoadingConfig)
            {
                return;
            }
            HistoryPage = 1;
            _ = LoadHistoryAsync(persistFilters: true, debounceMilliseconds: 300);
        }

        partial void OnHistoryProviderFilterChanged(string value)
        {
            if (_isLoadingConfig || _isLoadingHistoryFilters)
            {
                return;
            }

            RefreshHistoryModelFilters();
            PersistHistoryFilters();
            ApplyHistoryFilters();
        }

        partial void OnHistoryModelFilterChanged(string value)
        {
            if (_isLoadingConfig || _isLoadingHistoryFilters)
            {
                return;
            }

            PersistHistoryFilters();
            ApplyHistoryFilters();
        }

        partial void OnHistoryDateChanged(DateTime? value)
        {
            OnPropertyChanged(nameof(HistoryDateDisplay));
            if (_isLoadingConfig)
            {
                return;
            }
            if (value.HasValue)
            {
                IsTodayOnly = false;
            }
            PersistHistoryFilters();
            ApplyHistoryFilters();
        }

        partial void OnIsTodayOnlyChanged(bool value)
        {
            if (_isLoadingConfig)
            {
                return;
            }
            if (value)
            {
                HistoryDate = DateTime.Today;
            }
            PersistHistoryFilters();
            ApplyHistoryFilters();
        }

        partial void OnHistoryPageChanged(int value)
        {
            OnPropertyChanged(nameof(HistoryTotalPages));
            OnPropertyChanged(nameof(HistoryPageDisplay));
            OnPropertyChanged(nameof(CanHistoryPrevious));
            OnPropertyChanged(nameof(CanHistoryNext));
        }

        partial void OnHistoryPageSizeChanged(int value)
        {
            OnPropertyChanged(nameof(HistoryTotalPages));
            OnPropertyChanged(nameof(HistoryPageDisplay));
            OnPropertyChanged(nameof(CanHistoryPrevious));
            OnPropertyChanged(nameof(CanHistoryNext));
        }

        partial void OnHistoryTotalCountChanged(int value)
        {
            OnPropertyChanged(nameof(HistoryCountLabel));
            OnPropertyChanged(nameof(HistoryTotalPages));
            OnPropertyChanged(nameof(HistoryPageDisplay));
            OnPropertyChanged(nameof(CanHistoryPrevious));
            OnPropertyChanged(nameof(CanHistoryNext));
        }

        partial void OnOperationHistoryPageChanged(int value)
        {
            OnPropertyChanged(nameof(OperationHistoryTotalPages));
            OnPropertyChanged(nameof(OperationHistoryPageDisplay));
            OnPropertyChanged(nameof(CanOperationHistoryPrevious));
            OnPropertyChanged(nameof(CanOperationHistoryNext));
        }

        partial void OnOperationHistoryPageSizeChanged(int value)
        {
            OnPropertyChanged(nameof(OperationHistoryTotalPages));
            OnPropertyChanged(nameof(OperationHistoryPageDisplay));
            OnPropertyChanged(nameof(CanOperationHistoryPrevious));
            OnPropertyChanged(nameof(CanOperationHistoryNext));
        }

        partial void OnOperationHistoryTotalCountChanged(int value)
        {
            OnPropertyChanged(nameof(OperationHistoryTotalPages));
            OnPropertyChanged(nameof(OperationHistoryPageDisplay));
            OnPropertyChanged(nameof(CanOperationHistoryPrevious));
            OnPropertyChanged(nameof(CanOperationHistoryNext));
        }

        [RelayCommand]
        private async Task Translate(CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(InputText)) return;

            LogHistoryFlow($"Translate start. Provider={CurrentProviderName}, Model={SelectedModel}, Target={SelectedTargetLanguage}, InputLength={InputText.Length}");
            IsLoading = true;
            OutputText = string.Empty;

            var source = InputText;
            var target = SelectedTargetLanguage;
            var model = SelectedModel;
            var provider = CurrentProviderName;
            var client = _translationService;
            var databaseAvailable = IsDatabaseAvailable;
            var databaseVersion = _configService.StorageRevision;
            try
            {
                if (databaseAvailable && PrioritizeDatabaseQuery)
                {
                    string? cached = null;
                    try
                    {
                        cached = await Task.Run(() => _historyService.GetCachedTranslation(source, target, model, provider));
                    }
                    catch (Exception)
                    {
                        HistoryError = LocalizationService.Get("HistoryQueryFailed");
                    }
                    token.ThrowIfCancellationRequested();
                    cached = TranslationOutputCleaner.Clean(cached, source);
                    if (!string.IsNullOrWhiteSpace(cached) && databaseVersion == _configService.StorageRevision)
                    {
                        SetCompletedPair(source, cached);
                        return;
                    }
                }

                var result = await client.TranslateAsync(new TranslationRequest
                {
                    SourceText = source,
                    TargetLanguage = target,
                    Model = model,
                    Preview = _configService.CurrentConfig.StreamTranslations && !_configService.CurrentConfig.ReduceMotion
                        ? partial => { if (!token.IsCancellationRequested) OutputText = partial; } : null,
                    Cancellation = token
                });
                token.ThrowIfCancellationRequested();
                if (!result.IsSuccess)
                {
                    OutputText = $"Error: {result.Error}";
                    return;
                }

                SetCompletedPair(source, result.TranslatedText ?? string.Empty);
                if (databaseAvailable && IsDatabaseAvailable && databaseVersion == _configService.StorageRevision)
                {
                    await AddHistoryEntryAsync(source, OutputText, target, model, provider, databaseVersion);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                OutputText = string.Empty;
            }
            catch (Exception ex)
            {
                OutputText = $"Error: {ex.Message}";
            }
            finally
            {
                IsLoading = false;
            }
        }

        partial void OnPrioritizeDatabaseQueryChanged(bool value)
        {
            if (_isLoadingConfig)
            {
                return;
            }
            var config = _configService.CurrentConfig;
            config.PrioritizeDatabaseQuery = value;
            _configService.SaveConfig();
        }

        private void PersistCurrentSelection()
        {
            if (_isLoadingConfig)
            {
                return;
            }

            var config = _configService.CurrentConfig;
            config.DefaultTargetLanguage = SelectedTargetLanguage;
            config.SelectedProvider = CurrentProviderName;
            config.SelectedModel = SelectedModel;
            _configService.SaveConfig();
        }

        private void PersistHistoryFilters()
        {
            if (_isLoadingConfig)
            {
                return;
            }

            var config = _configService.CurrentConfig;
            config.HistoryKeyword = HistoryKeyword;
            config.HistoryProviderFilter = IsAllProviderFilter(HistoryProviderFilter) ? string.Empty : HistoryProviderFilter;
            config.HistoryModelFilter = IsAllModelFilter(HistoryModelFilter) ? string.Empty : HistoryModelFilter;
            config.HistoryDate = HistoryDate?.ToString("yyyy-MM-dd") ?? string.Empty;
            config.HistoryTodayOnly = IsTodayOnly;
            _configService.SaveConfig();
        }

        [RelayCommand]
        private void Clear()
        {
            if (IsLoading) TranslateCommand.Cancel();
            InputText = string.Empty;
            OutputText = string.Empty;
        }

        [RelayCommand]
        private void CopyResult()
        {
            if (!string.IsNullOrEmpty(OutputText))
            {
                Clipboard.SetText(OutputText);
            }
        }

        [RelayCommand]
        private void CopyHistorySource(HistoryItem item)
        {
            if (!string.IsNullOrWhiteSpace(item?.SourceText))
            {
                Clipboard.SetText(item.SourceText);
            }
        }

        [RelayCommand]
        private void CopyHistoryTranslation(HistoryItem item)
        {
            if (!string.IsNullOrWhiteSpace(item?.TranslatedText))
            {
                Clipboard.SetText(item.TranslatedText);
            }
        }

        [RelayCommand]
        private void CopySelectedHistorySource()
        {
            CopySelectedHistory(item => item.SourceText);
        }

        [RelayCommand]
        private void CopySelectedHistoryTranslation()
        {
            CopySelectedHistory(item => item.TranslatedText);
        }

        private void CopySelectedHistory(Func<HistoryItem, string> selector)
        {
            if (SelectedHistoryItems.Count == 0)
            {
                return;
            }

            var text = string.Join(Environment.NewLine + Environment.NewLine, SelectedHistoryItems.Select(selector).Where(value => !string.IsNullOrWhiteSpace(value)));
            if (!string.IsNullOrWhiteSpace(text))
            {
                Clipboard.SetText(text);
            }
        }

        [RelayCommand]
        private void ToggleHistory()
        {
            IsHistoryVisible = !IsHistoryVisible;
        }

        public string? LayoutLoadError => _layoutPresetService.LoadError;

        [RelayCommand]
        private void ApplyLayout(LayoutPreset? preset)
        {
            if (preset == null)
            {
                return;
            }

            ActiveLayoutPreset = preset;
            IsHistoryVisible = preset.HistoryVisible;
            if (LayoutLoadError == null)
            {
                TrySaveLayout(() =>
                {
                    _layoutPresetService.SetActiveLayout(preset.Id);
                    return true;
                });
            }
        }

        public void SaveMyLayout(LayoutPreset currentLayout)
        {
            if (!TrySaveLayout(() =>
                {
                    _layoutPresetService.SaveMyLayout(currentLayout);
                    return true;
                }))
            {
                return;
            }
            LoadLayoutPresets();
            var saved = System.Linq.Enumerable.FirstOrDefault(LayoutPresets, layout => layout.Id == "custom-my-layout");
            if (saved != null)
            {
                ActiveLayoutPreset = saved;
            }
        }

        public bool SaveCustomLayout(LayoutPreset currentLayout, string name)
        {
            return TrySaveLayout(() =>
            {
                var saved = _layoutPresetService.SaveCustomLayout(currentLayout, name);
                LoadLayoutPresets(saved.Id);
                return true;
            });
        }

        public bool UpdateActiveCustomLayout(LayoutPreset currentLayout)
        {
            if (ActiveLayoutPreset?.Kind != LayoutPresetKind.Custom)
            {
                return false;
            }

            var activeId = ActiveLayoutPreset.Id;
            if (!TrySaveLayout(() => _layoutPresetService.UpdateCustomLayout(activeId, currentLayout)))
            {
                return false;
            }

            LoadLayoutPresets(activeId);
            return true;
        }

        public bool RenameActiveCustomLayout(string name)
        {
            if (ActiveLayoutPreset?.Kind != LayoutPresetKind.Custom)
            {
                return false;
            }

            var activeId = ActiveLayoutPreset.Id;
            if (!TrySaveLayout(() => _layoutPresetService.RenameCustomLayout(activeId, name)))
            {
                return false;
            }

            LoadLayoutPresets(activeId);
            return true;
        }

        public bool DeleteActiveCustomLayout()
        {
            if (ActiveLayoutPreset?.Kind != LayoutPresetKind.Custom)
            {
                return false;
            }

            if (!TrySaveLayout(() => _layoutPresetService.DeleteCustomLayout(ActiveLayoutPreset.Id)))
            {
                return false;
            }

            LoadLayoutPresets(_layoutPresetService.ActiveLayoutId);
            return true;
        }

        public bool ResetCustomLayouts()
        {
            return TrySaveLayout(() =>
            {
                _layoutPresetService.ResetCustomLayouts();
                LoadLayoutPresets(_layoutPresetService.ActiveLayoutId);
                return true;
            });
        }

        private static bool TrySaveLayout(Func<bool> save)
        {
            try
            {
                return save();
            }
            catch (IOException ex)
            {
                MessageBox.Show(ex.Message, "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        private void LoadLayoutPresets(string? preferredLayoutId = null)
        {
            LayoutPresets.Clear();
            foreach (var layout in _layoutPresetService.GetVisibleLayoutPresets())
            {
                LayoutPresets.Add(layout);
            }

            var activeId = preferredLayoutId ?? _layoutPresetService.ActiveLayoutId ?? ActiveLayoutPreset?.Id;
            ActiveLayoutPreset = System.Linq.Enumerable.FirstOrDefault(LayoutPresets, layout => layout.Id == activeId)
                ?? _layoutPresetService.GetActiveLayout()
                ?? LayoutPresets.FirstOrDefault(p => p.Id == "compare-horizontal-history")
                ?? System.Linq.Enumerable.FirstOrDefault(LayoutPresets)
                ?? new LayoutPreset();
            IsHistoryVisible = ActiveLayoutPreset.HistoryVisible;
            OnPropertyChanged(nameof(CustomLayoutUsageText));
        }

        [RelayCommand]
        private void SearchHistory()
        {
            ApplyHistoryFilters();
        }

        [RelayCommand]
        private void ClearHistoryFilters()
        {
            HistoryKeyword = string.Empty;
            HistoryProviderFilter = LocalizationService.Get("HistoryAllProviders");
            HistoryModelFilter = LocalizationService.Get("HistoryAllModels");
            HistoryDate = null;
            IsTodayOnly = false;
            PersistHistoryFilters();
            ApplyHistoryFilters();
        }

        [RelayCommand]
        private async Task ClearHistoryAsync()
        {
            if (!IsDatabaseAvailable)
            {
                return;
            }
            if (MessageBox.Show(LocalizationService.Get("HistoryClearConfirm"), "TranSnow Casement",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try { await Task.Run(_historyService.ClearTranslations); }
            catch (Exception) { HistoryError = LocalizationService.Get("HistoryWriteFailed"); return; }
            HistoryItems.Clear();
            SelectedHistoryItems.Clear();
            SelectedHistoryItem = null;
            HistoryTotalCount = 0;
            HistoryPage = 1;
            UpdateSelectedHistoryState();
            RefreshHistoryFilterOptions();
            LoadHistory();
        }

        [RelayCommand]
        private async Task DeleteHistoryItemAsync(HistoryItem item)
        {
            if (!IsDatabaseAvailable || item == null)
            {
                return;
            }
            var result = MessageBox.Show("确定要删除这条记录吗？", "提示", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
            {
                return;
            }
            if (!await Task.Run(() => _historyService.DeleteTranslation(item.Id)))
            {
                MessageBox.Show("删除失败，请稍后重试。", "提示", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            if (SelectedHistoryItem?.Id == item.Id)
            {
                SelectedHistoryItem = null;
            }
            LoadHistory();
        }

        [RelayCommand]
        private async Task DeleteSelectedHistoryAsync()
        {
            if (!IsDatabaseAvailable || SelectedHistoryItems.Count == 0)
            {
                return;
            }

            var count = SelectedHistoryItems.Count;
            var result = MessageBox.Show($"Delete {count} selected history item(s)?", "TranSnow Casement", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            var ids = SelectedHistoryItems.Select(item => item.Id).ToArray();
            if (!await Task.Run(() => _historyService.DeleteTranslations(ids)))
            {
                MessageBox.Show("Delete failed. Please try again later.", "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            SelectedHistoryItems.Clear();
            SelectedHistoryItem = null;
            UpdateSelectedHistoryState();
            LoadHistory();
        }

        [RelayCommand]
        private void OpenSettings() => ShowPreferences(false);

        public void ShowPreferences(bool appearance) => ShowSettingsSection(appearance ? 4 : 0);

        internal void ShowSettingsSection(int index)
        {
            var revision = _configService.StorageRevision;
            var settingsWindow = new Views.SettingsWindow(_configService);
            if (Application.Current?.MainWindow is Window owner && owner != settingsWindow)
            {
                settingsWindow.Owner = owner;
            }
            settingsWindow.SelectSection(index);
            var saved = settingsWindow.ShowDialog() == true;
            if (saved || revision != _configService.StorageRevision)
            {
                if (revision != _configService.StorageRevision)
                {
                    HistoryPage = 1;
                    OperationHistoryPage = 1;
                    HistoryItems.Clear();
                    OperationHistoryItems.Clear();
                    SelectedHistoryItem = null;
                }
                LoadConfig();
            }
        }

        public void SetSelectedHistoryItems(System.Collections.IList selectedItems)
        {
            SelectedHistoryItems.Clear();
            foreach (var item in selectedItems.OfType<HistoryItem>())
            {
                SelectedHistoryItems.Add(item);
            }
            UpdateSelectedHistoryState();
        }

        private void UpdateSelectedHistoryState()
        {
            OnPropertyChanged(nameof(HasSelectedHistoryItems));
            OnPropertyChanged(nameof(SelectedHistorySummary));
        }

        private void RefreshHistoryFilterOptions()
        {
            _isLoadingHistoryFilters = true;
            try
            {
                var allProvider = LocalizationService.Get("HistoryAllProviders");
                var currentProvider = IsAllProviderFilter(HistoryProviderFilter) ? allProvider : HistoryProviderFilter;
                HistoryProviderFilters.Clear();
                HistoryProviderFilters.Add(allProvider);
                if (IsDatabaseAvailable)
                {
                    foreach (var provider in ReadHistoryOptions(() => _historyService.GetProviders()))
                    {
                        HistoryProviderFilters.Add(provider);
                    }
                }
                foreach (var provider in AvailableModels.Select(model => model.Provider).Distinct())
                {
                    if (!HistoryProviderFilters.Contains(provider))
                    {
                        HistoryProviderFilters.Add(provider);
                    }
                }
                HistoryProviderFilter = HistoryProviderFilters.Contains(currentProvider) ? currentProvider : allProvider;
            }
            finally
            {
                _isLoadingHistoryFilters = false;
            }

            RefreshHistoryModelFilters();
        }

        private void RefreshHistoryModelFilters()
        {
            _isLoadingHistoryFilters = true;
            try
            {
                var allModel = LocalizationService.Get("HistoryAllModels");
                var currentModel = IsAllModelFilter(HistoryModelFilter) ? allModel : HistoryModelFilter;
                var provider = GetActiveProviderFilter();
                HistoryModelFilters.Clear();
                HistoryModelFilters.Add(allModel);
                if (IsDatabaseAvailable)
                {
                    foreach (var model in ReadHistoryOptions(() => _historyService.GetModels(provider)))
                    {
                        HistoryModelFilters.Add(model);
                    }
                }
                foreach (var model in AvailableModels.Where(option => provider == null || option.Provider == provider).Select(option => option.Name).Distinct())
                {
                    if (!HistoryModelFilters.Contains(model))
                    {
                        HistoryModelFilters.Add(model);
                    }
                }
                HistoryModelFilter = HistoryModelFilters.Contains(currentModel) ? currentModel : allModel;
            }
            finally
            {
                _isLoadingHistoryFilters = false;
            }
        }

        private IReadOnlyList<string> ReadHistoryOptions(Func<IReadOnlyList<string>> read)
        {
            try { return read(); }
            catch (Exception) { return Array.Empty<string>(); }
        }

        private string? GetActiveProviderFilter()
        {
            return IsAllProviderFilter(HistoryProviderFilter)
                ? null
                : HistoryProviderFilter;
        }

        private string? GetActiveModelFilter()
        {
            return IsAllModelFilter(HistoryModelFilter)
                ? null
                : HistoryModelFilter;
        }

        private static bool IsAllProviderFilter(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                || value == AllProviderFilter
                || value == "全部服务商"
                || value == LocalizationService.Get("HistoryAllProviders");
        }

        private static bool IsAllModelFilter(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                || value == AllModelFilter
                || value == "全部模型"
                || value == LocalizationService.Get("HistoryAllModels");
        }

        private void NotifyLocalizedComputedProperties()
        {
            OnPropertyChanged(nameof(CustomLayoutUsageText));
            OnPropertyChanged(nameof(HistoryDateDisplay));
            OnPropertyChanged(nameof(SelectedHistorySummary));
        }

        private void LoadHistory()
        {
            _ = LoadHistoryAsync();
        }

        private async Task LoadHistoryAsync(bool persistFilters = false, int debounceMilliseconds = 0)
        {
            var version = ++_historyRequestVersion;
            _historyRequestCancellation?.Cancel();
            _historyRequestCancellation?.Dispose();
            if (!IsDatabaseAvailable)
            {
                _historyRequestCancellation = null;
                IsHistoryLoading = false;
                HistoryError = string.Empty;
                HistoryItems.Clear();
                HistoryTotalCount = 0;
                SelectedHistoryItems.Clear();
                UpdateSelectedHistoryState();
                if (persistFilters)
                {
                    PersistHistoryFilters();
                }
                return;
            }
            using var cancellation = new CancellationTokenSource();
            _historyRequestCancellation = cancellation;
            var token = cancellation.Token;
            var page = HistoryPage;
            var pageSize = HistoryPageSize;
            var keyword = HistoryKeyword;
            var date = HistoryDate;
            var todayOnly = IsTodayOnly;
            var provider = GetActiveProviderFilter();
            var model = GetActiveModelFilter();
            _historyQuery ??= (page, pageSize, keyword, date, todayOnly, selectedProvider, selectedModel) =>
                _historyService.GetTranslationPage(page, pageSize, keyword, date, todayOnly, selectedProvider, selectedModel);
            var query = _historyQuery;
            var gate = _historyQueryGate ??= new SemaphoreSlim(1, 1);
            IsHistoryLoading = true;
            HistoryError = string.Empty;
            try
            {
                if (debounceMilliseconds > 0) await Task.Delay(debounceMilliseconds, token);
                token.ThrowIfCancellationRequested();
                if (persistFilters) PersistHistoryFilters();
                await gate.WaitAsync(token);
                (IReadOnlyList<HistoryItem> Items, int Total) result;
                try
                {
                    // Keep at most one database query in flight. Superseded requests
                    // waiting for this gate are cancelled before reaching the database.
                    result = await Task.Run(() => query(page, pageSize, keyword, date, todayOnly, provider, model), token);
                }
                finally
                {
                    gate.Release();
                }
                if (version != _historyRequestVersion || token.IsCancellationRequested) return;

                HasHistoryFilter = !string.IsNullOrWhiteSpace(keyword) || date != null || todayOnly ||
                    !string.IsNullOrEmpty(provider) || !string.IsNullOrEmpty(model);
                HistoryItems.Clear();
                foreach (var item in result.Items)
                {
                    // Detached display rows only; stored historical text is unchanged.
                    item.TranslatedText = TranslationOutputCleaner.Clean(item.TranslatedText, item.SourceText);
                    if (HistoryItems.Count == 0 || HistoryItems[^1].CreatedAt.Date != item.CreatedAt.Date)
                    {
                        var day = item.CreatedAt.Date;
                        item.DateHeading = day == DateTime.Today ? LocalizationService.Get("MainToday")
                            : day == DateTime.Today.AddDays(-1) ? LocalizationService.Get("Yesterday")
                            : day.ToString("yyyy-MM-dd");
                    }
                    else item.DateHeading = null;
                    var brandConfig = _configService.CurrentConfig.Providers.FirstOrDefault(p => p.Name == item.Provider);
                    item.ProviderIcon = brandConfig != null ? ProviderBrand.Resolve(brandConfig.BrandId, brandConfig.BaseUrl, brandConfig.ProviderType).Icon
                        : ProviderBrand.All.FirstOrDefault(b => b.Id.Equals(item.Provider, StringComparison.OrdinalIgnoreCase))?.Icon
                        ?? ProviderBrand.All[0].Icon;
                    HistoryItems.Add(item);
                }
                HistoryTotalCount = result.Total;
                SelectedHistoryItems.Clear();
                UpdateSelectedHistoryState();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                if (version == _historyRequestVersion)
                {
                    Debug.WriteLine($"History query failed: {ex}");
                    HistoryError = LocalizationService.Get("HistoryQueryFailed");
                }
            }
            finally
            {
                if (version == _historyRequestVersion)
                {
                    IsHistoryLoading = false;
                    _historyRequestCancellation = null;
                }
            }
        }

        private async Task AddHistoryEntryAsync(string source, string translated, string target, string model, string provider, int revision)
        {
            var item = new HistoryItem
            {
                SourceText = source,
                SourceLanguage = "auto",
                TranslatedText = translated,
                TargetLanguage = target,
                Model = model,
                Provider = provider,
                CreatedAt = DateTime.Now
            };
            try
            {
                await Task.Run(() => _configService.RecordTranslation(item, revision));
                HistoryPage = 1;
                RefreshHistoryFilterOptions();
                LoadHistory();
                LoadOperationHistory();
            }
            catch (Exception)
            {
                HistoryError = LocalizationService.Get("HistoryWriteFailed");
            }
        }

        private static void LogHistoryFlow(string message)
        {
            var payload = $"[HistoryFlow] {message}";
            Console.WriteLine(payload);
            Debug.WriteLine(payload);
        }

        private void ApplyHistoryFilters()
        {
            HistoryPage = 1;
            LoadHistory();
        }

        private int _operationRequestVersion;

        private async void LoadOperationHistory()
        {
            var version = ++_operationRequestVersion;
            if (!IsDatabaseAvailable)
            {
                OperationHistoryItems.Clear();
                OperationHistoryTotalCount = 0;
                return;
            }
            var page = OperationHistoryPage;
            var pageSize = OperationHistoryPageSize;
            try
            {
                var result = await Task.Run(() => (_historyService.GetOperations(page, pageSize), _historyService.GetOperationCount()));
                if (version != _operationRequestVersion) return;
                OperationHistoryItems.Clear();
                foreach (var item in result.Item1) OperationHistoryItems.Add(item);
                OperationHistoryTotalCount = result.Item2;
            }
            catch (Exception)
            {
                if (version == _operationRequestVersion) HistoryError = LocalizationService.Get("HistoryQueryFailed");
            }
        }

        [RelayCommand]
        private void PreviousHistoryPage()
        {
            if (CanHistoryPrevious)
            {
                HistoryPage--;
                LoadHistory();
            }
        }

        [RelayCommand]
        private void NextHistoryPage()
        {
            if (CanHistoryNext)
            {
                HistoryPage++;
                LoadHistory();
            }
        }

        [RelayCommand]
        private void PreviousOperationHistoryPage()
        {
            if (OperationHistoryPage > 1)
            {
                OperationHistoryPage--;
                LoadOperationHistory();
            }
        }

        [RelayCommand]
        private void NextOperationHistoryPage()
        {
            if (OperationHistoryPage < OperationHistoryTotalPages)
            {
                OperationHistoryPage++;
                LoadOperationHistory();
            }
        }

        public int HistoryTotalPages => Math.Max(1, (int)Math.Ceiling((double)HistoryTotalCount / HistoryPageSize));

        public string HistoryPageDisplay => $"{HistoryPage}/{HistoryTotalPages}";

        public bool CanHistoryPrevious => !IsHistoryLoading && HistoryPage > 1;

        public bool CanHistoryNext => !IsHistoryLoading && HistoryPage < HistoryTotalPages;

        public int OperationHistoryTotalPages => Math.Max(1, (int)Math.Ceiling((double)OperationHistoryTotalCount / OperationHistoryPageSize));

        public string OperationHistoryPageDisplay => $"{OperationHistoryPage}/{OperationHistoryTotalPages}";

        public bool CanOperationHistoryPrevious => OperationHistoryPage > 1;

        public bool CanOperationHistoryNext => OperationHistoryPage < OperationHistoryTotalPages;
    }
}
