using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.IO;
using System.Diagnostics;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using TranSnowCasement.Models;
using TranSnowCasement.Services;

namespace TranSnowCasement.ViewModels
{
    public partial class ProviderSettingsItem : ObservableObject
    {
        [ObservableProperty] private bool _isEditing;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(NavigationLabel))]
        private string _name = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ProviderIcon))]
        private string _providerType = TranslationProviderTypes.OpenAiCompatible;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ProviderIcon))]
        private string _baseUrl = string.Empty;

        [ObservableProperty]
        private string _apiKey = string.Empty;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ModelTag))]
        [NotifyPropertyChangedFor(nameof(NavigationLabel))]
        private string _model = string.Empty;

        // Keep the model family and variant together (e.g. qwen3:8b, not just 8b).
        public string ModelTag => string.IsNullOrWhiteSpace(Model) ? "—" : Model.Trim().Split('/').Last();
        public string NavigationLabel => $"{Name} · {Model}";
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ProviderIcon))]
        [NotifyPropertyChangedFor(nameof(SelectedBrand))]
        private string _brandId = string.Empty;

        public IReadOnlyList<ProviderBrand> BrandOptions => ProviderBrand.All;
        public string ProviderIcon => ProviderBrand.Resolve(BrandId, BaseUrl, ProviderType).Icon;
        public ProviderBrand SelectedBrand
        {
            get => ProviderBrand.All.FirstOrDefault(b => b.Id == BrandId) ?? ProviderBrand.All[0];
            set
            {
                if (value == null || value.Id == SelectedBrand.Id) return;
                // Only explicit user selection applies a preset; loading never rewrites custom URLs.
                BrandId = value.Id;
                if (value.Id != "generic")
                {
                    ProviderType = value.Protocol;
                    BaseUrl = value.BaseUrl;
                }
            }
        }

        private CancellationTokenSource? _connectionTestCancellation;
        private int _configurationVersion;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(TestConnectionCommand))]
        [NotifyCanExecuteChangedFor(nameof(CancelConnectionTestCommand))]
        private bool _isTestingConnection;

        [ObservableProperty]
        private string _connectionTestMessage = string.Empty;

        [ObservableProperty]
        private bool _isConnectionTestSuccess;

        private bool CanTestConnection() => !IsTestingConnection;
        private bool CanCancelConnectionTest() => IsTestingConnection;

        [RelayCommand(CanExecute = nameof(CanTestConnection))]
        private async Task TestConnection()
        {
            var version = _configurationVersion;
            var provider = ToConfig(); // Snapshot only this unsaved card, never the current global selection.
            using var cancellation = new CancellationTokenSource();
            _connectionTestCancellation = cancellation;
            IsTestingConnection = true;
            IsConnectionTestSuccess = false;
            ConnectionTestMessage = LocalizationService.Get("ProviderTestRunning");
            try
            {
                var result = await ProviderConnectionTester.TestAsync(provider, cancellation.Token);
                if (version != _configurationVersion || cancellation.IsCancellationRequested) return;
                IsConnectionTestSuccess = result.IsSuccess;
                ConnectionTestMessage = result.Message;
            }
            catch (OperationCanceledException)
            {
                if (version == _configurationVersion)
                {
                    ConnectionTestMessage = LocalizationService.Get("ProviderTestCancelled");
                }
            }
            catch (Exception)
            {
                if (version == _configurationVersion)
                {
                    ConnectionTestMessage = LocalizationService.Get("ProviderTestNetworkFailed");
                }
            }
            finally
            {
                _connectionTestCancellation = null;
                IsTestingConnection = false;
            }
        }

        [RelayCommand(CanExecute = nameof(CanCancelConnectionTest))]
        private void CancelConnectionTest()
        {
            _connectionTestCancellation?.Cancel();
            ConnectionTestMessage = LocalizationService.Get("ProviderTestCancelled");
        }

        internal void InvalidateConnectionTest()
        {
            _configurationVersion++;
            _connectionTestCancellation?.Cancel();
            if (IsTestingConnection || !string.IsNullOrEmpty(ConnectionTestMessage))
            {
                IsConnectionTestSuccess = false;
                ConnectionTestMessage = LocalizationService.Get("ProviderTestStale");
            }
        }

        partial void OnNameChanged(string value) => InvalidateConnectionTest();
        partial void OnBaseUrlChanged(string value) => InvalidateConnectionTest();
        partial void OnApiKeyChanged(string value) => InvalidateConnectionTest();
        partial void OnModelChanged(string value) => InvalidateConnectionTest();

        public IReadOnlyList<SettingOption> ProviderTypeOptions { get; } = new[]
        {
            new SettingOption(TranslationProviderTypes.OpenAiCompatible, "OpenAI Compatible"),
            new SettingOption(TranslationProviderTypes.Ollama, "Ollama")
        };

        public bool UsesApiKey => ProviderType != TranslationProviderTypes.Ollama;

        public static ProviderSettingsItem FromConfig(TranslationProviderConfig config)
        {
            return new ProviderSettingsItem
            {
                Name = config.Name,
                BrandId = config.BrandId ?? string.Empty,
                ProviderType = config.ProviderType,
                BaseUrl = config.BaseUrl,
                ApiKey = config.ApiKey,
                Model = config.Model
            };
        }

        public TranslationProviderConfig ToConfig()
        {
            return new TranslationProviderConfig
            {
                Name = Name.Trim(),
                BrandId = BrandId,
                ProviderType = ProviderType,
                BaseUrl = BaseUrl.Trim(),
                ApiKey = ApiKey.Trim(),
                Model = Model.Trim()
            };
        }

        partial void OnProviderTypeChanged(string value)
        {
            OnPropertyChanged(nameof(UsesApiKey));
            InvalidateConnectionTest();
        }
    }

    public partial class SettingsViewModel : ViewModelBase
    {
        private readonly ConfigService _configService;

        [ObservableProperty]
        private string _selectedProvider = string.Empty;

        [ObservableProperty]
        private string _defaultLanguage = string.Empty;

        [ObservableProperty]
        private string _themeMode = "System";

        [ObservableProperty]
        private string _appLanguage = "zh-CN";

        [ObservableProperty]
        private string _ollamaBaseUrl = string.Empty;

        [ObservableProperty]
        private string _ollamaModel = string.Empty;

        [ObservableProperty]
        private string _siliconFlowApiKey = string.Empty;

        [ObservableProperty]
        private string _siliconFlowBaseUrl = string.Empty;

        [ObservableProperty]
        private string _siliconFlowModel = string.Empty;

        [ObservableProperty]
        private string _deepSeekApiKey = string.Empty;

        [ObservableProperty]
        private string _deepSeekBaseUrl = string.Empty;

        [ObservableProperty]
        private string _deepSeekModel = string.Empty;

        [ObservableProperty]
        private string _qwenApiKey = string.Empty;

        [ObservableProperty]
        private string _qwenBaseUrl = string.Empty;

        [ObservableProperty]
        private string _qwenModel = string.Empty;

        [ObservableProperty]
        private bool _hotkeyEnabled;

        [ObservableProperty]
        private string _hotkeyKey = string.Empty;

        [ObservableProperty]
        private bool _hotkeyCtrl;

        [ObservableProperty]
        private bool _hotkeyAlt;

        [ObservableProperty]
        private bool _hotkeyShift;

        [ObservableProperty]
        private bool _hotkeyWin;

        public ObservableCollection<ProviderSettingsItem> TranslationProviders { get; } = new();
        public ObservableCollection<string> ProviderNames { get; } = new();
        [ObservableProperty] private int _prismPair;
        [ObservableProperty] private bool _streamTranslations;
        [ObservableProperty] private bool _followLight;
        [ObservableProperty] private bool _layeredShadows = true;
        [ObservableProperty] private int _shadowStrength = 100;
        [ObservableProperty] private bool _shadowContact = true;
        [ObservableProperty] private bool _shadowKey = true;
        [ObservableProperty] private bool _shadowAmbient = true;

        public ShadowOptions ShadowDraft => new ShadowOptions(LayeredShadows, ShadowStrength,
            ShadowContact, ShadowKey, ShadowAmbient).Normalized();

        private void LoadShadows(ShadowOptions options)
        {
            LayeredShadows = options.Layered;
            ShadowStrength = options.Strength;
            ShadowContact = options.Contact;
            ShadowKey = options.Key;
            ShadowAmbient = options.Ambient;
        }

        [RelayCommand]
        private void ResetShadows() => LoadShadows(new());

        [ObservableProperty] private bool _reduceMotion;
        [ObservableProperty] private bool _showMountains;
        [ObservableProperty] private int _glassOpacity;
        [ObservableProperty] private int _readingSize;

        public ObservableCollection<string> ThemeModes { get; } = new() { "System", "Light", "Dark" };
        public ObservableCollection<SettingOption> AppLanguageOptions { get; } = new()
        {
            new SettingOption("zh-CN", "中文"),
            new SettingOption("en-US", "English")
        };
        public ObservableCollection<string> AvailableHotkeys { get; } = new();
        public SettingsViewModel()
            : this((Application.Current as App)?.ConfigService ?? ConfigService.Default)
        {
        }

        internal SettingsViewModel(ConfigService configService)
        {
            _configService = configService;
            LoadHotkeyOptions();
            LoadSettings();
        }

        private void LoadSettings(AppConfig? source = null)
        {
            var config = source ?? _configService.CurrentConfig;
            ConfigService.NormalizeProviderSettings(config);
            LoadProviderSettings(config);
            SelectedProvider = string.IsNullOrWhiteSpace(config.SelectedProvider) ? "Ollama" : config.SelectedProvider;
            DefaultLanguage = config.DefaultTargetLanguage;
            PrismPair = Math.Clamp(config.PrismPair, 0, 3);
            StreamTranslations = config.StreamTranslations;
            FollowLight = config.FollowLight;
            LoadShadows(config.Shadows);
            ReduceMotion = config.ReduceMotion;
            ShowMountains = config.ShowMountains;
            GlassOpacity = Math.Clamp(config.GlassOpacity, 35, 100);
            ReadingSize = Math.Clamp(config.ReadingSize, 14, 24);
            ThemeMode = string.IsNullOrWhiteSpace(config.ThemeMode) ? "System" : config.ThemeMode;
            AppLanguage = LocalizationService.Normalize(config.AppLanguage);

            OllamaBaseUrl = config.OllamaBaseUrl ?? string.Empty;
            OllamaModel = config.OllamaModel ?? string.Empty;
            SiliconFlowApiKey = config.SiliconFlowApiKey ?? string.Empty;
            SiliconFlowBaseUrl = string.IsNullOrWhiteSpace(config.SiliconFlowBaseUrl) ? "https://api.siliconflow.cn/v1" : config.SiliconFlowBaseUrl;
            SiliconFlowModel = config.SiliconFlowModel ?? string.Empty;
            DeepSeekApiKey = config.DeepSeekApiKey ?? string.Empty;
            DeepSeekBaseUrl = string.IsNullOrWhiteSpace(config.DeepSeekBaseUrl) ? "https://api.deepseek.com" : config.DeepSeekBaseUrl;
            DeepSeekModel = config.DeepSeekModel ?? string.Empty;
            QwenApiKey = config.QwenApiKey ?? string.Empty;
            QwenBaseUrl = string.IsNullOrWhiteSpace(config.QwenBaseUrl) ? "https://dashscope.aliyuncs.com/compatible-mode/v1" : config.QwenBaseUrl;
            QwenModel = config.QwenModel ?? string.Empty;


            HotkeyEnabled = config.HotkeyEnabled;
            HotkeyKey = string.IsNullOrWhiteSpace(config.HotkeyKey) ? "S" : config.HotkeyKey;
            ParseModifiers(config.HotkeyModifiers, out var ctrl, out var alt, out var shift, out var win);
            HotkeyCtrl = ctrl;
            HotkeyAlt = alt;
            HotkeyShift = shift;
            HotkeyWin = win;
        }

        [RelayCommand]
        private void Save()
        {
            if (HotkeyEnabled && !(HotkeyCtrl || HotkeyAlt || HotkeyShift || HotkeyWin))
            {
                MessageBox.Show(LocalizationService.Get("DialogChooseModifier"), "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (HotkeyEnabled && string.IsNullOrWhiteSpace(HotkeyKey))
            {
                MessageBox.Show(LocalizationService.Get("DialogChooseHotkey"), "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!TryBuildProviderConfigs(out var providerConfigs, out var providerMessage))
            {
                MessageBox.Show(providerMessage, "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var persisted = _configService.CurrentConfig;
            var config = ConfigService.CloneConfig(persisted);
            config.SelectedProvider = SelectedProvider;
            config.DefaultTargetLanguage = DefaultLanguage;
            config.ThemeMode = ThemeMode;
            config.PrismPair = PrismPair;
            config.FollowLight = FollowLight;
            config.Shadows = ShadowDraft;
            config.ReduceMotion = ReduceMotion;
            config.StreamTranslations = StreamTranslations;
            config.ShowMountains = ShowMountains;
            config.GlassOpacity = GlassOpacity;
            config.ReadingSize = ReadingSize;
            config.AppLanguage = LocalizationService.Normalize(AppLanguage);
            config.Providers = providerConfigs;
            config.SelectedModel = providerConfigs.First(provider => provider.Name.Equals(SelectedProvider, StringComparison.OrdinalIgnoreCase)).Model;
            config.HotkeyEnabled = HotkeyEnabled;
            config.HotkeyKey = HotkeyKey;
            config.HotkeyModifiers = BuildModifierString();

            var app = Application.Current as App;
            var hotkeyChanged = app != null && (config.HotkeyEnabled != persisted.HotkeyEnabled
                || config.HotkeyKey != persisted.HotkeyKey || config.HotkeyModifiers != persisted.HotkeyModifiers);
            if (hotkeyChanged && !app!.TryUpdateHotkey(HotkeyKey, BuildModifierKeys(), HotkeyEnabled, out var hotkeyError))
            {
                RestoreHotkey(app, persisted);
                MessageBox.Show(hotkeyError, "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var result = _configService.CommitConfig(config, out var message);
            if (result == ConfigSaveResult.Failed)
            {
                if (hotkeyChanged)
                {
                    RestoreHotkey(app!, persisted);
                }
                MessageBox.Show(message, "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            LocalizationService.Apply(config.AppLanguage);
            ThemeService.ApplyPrism(config);
            if (result == ConfigSaveResult.SavedWithCacheWarning)
            {
                MessageBox.Show(message, "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
            }

            var settingsWindow = Application.Current?.Windows.OfType<Views.SettingsWindow>()
                .FirstOrDefault(window => ReferenceEquals(window.DataContext, this));
            if (settingsWindow != null)
            {
                settingsWindow.DialogResult = true;
            }
        }

        private static void RestoreHotkey(App app, AppConfig config)
        {
            ParseModifiers(config.HotkeyModifiers, out var ctrl, out var alt, out var shift, out var win);
            var modifiers = ModifierKeys.None;
            if (ctrl) modifiers |= ModifierKeys.Control;
            if (alt) modifiers |= ModifierKeys.Alt;
            if (shift) modifiers |= ModifierKeys.Shift;
            if (win) modifiers |= ModifierKeys.Windows;
            app.TryUpdateHotkey(config.HotkeyKey, modifiers, config.HotkeyEnabled, out _);
        }

        [RelayCommand]
        private void AddProvider()
        {
            var item = new ProviderSettingsItem
            {
                Name = CreateUniqueProviderName(),
                ProviderType = TranslationProviderTypes.OpenAiCompatible,
                BaseUrl = "https://api.openai.com/v1",
                Model = "gpt-4o-mini"
            };

            AddProviderItem(item);
            RefreshProviderNames();
            SelectedProvider = item.Name;
        }

        public void MoveProvider(ProviderSettingsItem item, int destination)
        {
            var source = TranslationProviders.IndexOf(item);
            if (source < 0 || destination < 0 || destination >= TranslationProviders.Count || source == destination) return;
            TranslationProviders.Move(source, destination);
            RefreshProviderNames();
        }

        [RelayCommand]
        private void MoveProviderUp(ProviderSettingsItem item) => MoveProvider(item, TranslationProviders.IndexOf(item) - 1);

        [RelayCommand]
        private void MoveProviderDown(ProviderSettingsItem item) => MoveProvider(item, TranslationProviders.IndexOf(item) + 1);

        [RelayCommand]
        private void DeleteProvider(ProviderSettingsItem? item)
        {
            if (item == null)
            {
                return;
            }

            if (TranslationProviders.Count <= 1)
            {
                MessageBox.Show(LocalizationService.Get("DialogProviderAtLeastOne"), "TranSnow Casement", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            item.InvalidateConnectionTest();
            item.PropertyChanged -= OnProviderItemPropertyChanged;
            TranslationProviders.Remove(item);
            RefreshProviderNames();
        }

        private void LoadHotkeyOptions()
        {
            AvailableHotkeys.Clear();
            for (var i = 0; i < 26; i++)
            {
                AvailableHotkeys.Add(((char)('A' + i)).ToString());
            }
            for (var i = 1; i <= 12; i++)
            {
                AvailableHotkeys.Add($"F{i}");
            }
            AvailableHotkeys.Add("Space");
            AvailableHotkeys.Add("Enter");
            AvailableHotkeys.Add("Tab");
            AvailableHotkeys.Add("Escape");
        }

        private void LoadProviderSettings(AppConfig config)
        {
            foreach (var item in TranslationProviders)
            {
                item.InvalidateConnectionTest();
                item.PropertyChanged -= OnProviderItemPropertyChanged;
            }

            TranslationProviders.Clear();
            foreach (var provider in config.Providers)
            {
                AddProviderItem(ProviderSettingsItem.FromConfig(provider));
            }
            RefreshProviderNames();
        }

        private void AddProviderItem(ProviderSettingsItem item)
        {
            item.PropertyChanged += OnProviderItemPropertyChanged;
            TranslationProviders.Add(item);
        }

        private void OnProviderItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ProviderSettingsItem.Name))
            {
                RefreshProviderNames();
            }
        }

        private void RefreshProviderNames()
        {
            var selectedProvider = SelectedProvider;
            ProviderNames.Clear();
            foreach (var name in TranslationProviders.Select(provider => provider.Name.Trim()).Where(name => !string.IsNullOrWhiteSpace(name)))
            {
                if (!ProviderNames.Contains(name))
                {
                    ProviderNames.Add(name);
                }
            }

            if (ProviderNames.Count == 0)
            {
                return;
            }

            SelectedProvider = ProviderNames.Contains(selectedProvider) ? selectedProvider : ProviderNames[0];
        }

        private string CreateUniqueProviderName()
        {
            const string baseName = "Custom Provider";
            if (TranslationProviders.All(provider => !provider.Name.Equals(baseName, StringComparison.OrdinalIgnoreCase)))
            {
                return baseName;
            }

            var index = 2;
            while (TranslationProviders.Any(provider => provider.Name.Equals($"{baseName} {index}", StringComparison.OrdinalIgnoreCase)))
            {
                index++;
            }

            return $"{baseName} {index}";
        }

        private bool TryBuildProviderConfigs(out List<TranslationProviderConfig> providers, out string message)
        {
            providers = new List<TranslationProviderConfig>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in TranslationProviders)
            {
                var provider = item.ToConfig();
                if (string.IsNullOrWhiteSpace(provider.Name))
                {
                    message = LocalizationService.Get("DialogProviderNameRequired");
                    return false;
                }
                if (!names.Add(provider.Name))
                {
                    message = LocalizationService.Get("DialogProviderDuplicate");
                    return false;
                }
                if (string.IsNullOrWhiteSpace(provider.BaseUrl))
                {
                    message = LocalizationService.Get("DialogProviderBaseUrlRequired");
                    return false;
                }
                if (string.IsNullOrWhiteSpace(provider.Model))
                {
                    message = LocalizationService.Get("DialogProviderModelRequired");
                    return false;
                }

                providers.Add(provider);
            }

            if (providers.Count == 0)
            {
                message = LocalizationService.Get("DialogProviderAtLeastOne");
                return false;
            }

            if (providers.All(provider => !provider.Name.Equals(SelectedProvider, StringComparison.OrdinalIgnoreCase)))
            {
                SelectedProvider = providers[0].Name;
            }

            message = string.Empty;
            return true;
        }

        private ModifierKeys BuildModifierKeys()
        {
            var modifiers = ModifierKeys.None;
            if (HotkeyCtrl) modifiers |= ModifierKeys.Control;
            if (HotkeyAlt) modifiers |= ModifierKeys.Alt;
            if (HotkeyShift) modifiers |= ModifierKeys.Shift;
            if (HotkeyWin) modifiers |= ModifierKeys.Windows;
            return modifiers;
        }

        private string BuildModifierString()
        {
            var parts = new ObservableCollection<string>();
            if (HotkeyCtrl) parts.Add("Ctrl");
            if (HotkeyAlt) parts.Add("Alt");
            if (HotkeyShift) parts.Add("Shift");
            if (HotkeyWin) parts.Add("Win");
            return string.Join("+", parts);
        }

        private static void ParseModifiers(string value, out bool ctrl, out bool alt, out bool shift, out bool win)
        {
            ctrl = value?.IndexOf("Ctrl", StringComparison.OrdinalIgnoreCase) >= 0;
            alt = value?.IndexOf("Alt", StringComparison.OrdinalIgnoreCase) >= 0;
            shift = value?.IndexOf("Shift", StringComparison.OrdinalIgnoreCase) >= 0;
            win = value?.IndexOf("Win", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public string StoragePath => _configService.Storage.DatabasePath;
        public string StorageStatus => _configService.IsDatabaseAvailable
            ? LocalizationService.Get("StorageReady")
            : LocalizationService.Format("StorageUnavailable", _configService.StorageError);
        public bool CanCloseSettings => !IsStorageBusy;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanCloseSettings))]
        private bool _isStorageBusy;

        [ObservableProperty]
        private string _storageMessage = string.Empty;

        [ObservableProperty]
        private bool _includeLegacyKeys;

        [RelayCommand]
        private void OpenStorageFolder()
        {
            try
            {
                var folder = Directory.CreateDirectory(Path.GetDirectoryName(StoragePath)!).FullName;
                Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                StorageMessage = ex.Message;
            }
        }

        [RelayCommand]
        private Task RetryStorageAsync() => RunStorageAsync(() =>
        {
            var success = _configService.EnsureDatabaseReady(out var error);
            return (success, error);
        }, "StorageReady");

        [RelayCommand]
        private async Task BackupStorageAsync()
        {
            if (IsStorageBusy) return;
            var picker = new SaveFileDialog
            {
                InitialDirectory = Path.GetDirectoryName(StoragePath),
                Filter = "SQLite (*.sqlite3)|*.sqlite3",
                FileName = $"history-{DateTime.Now:yyyyMMdd-HHmmss}.sqlite3",
                DefaultExt = ".sqlite3",
                AddExtension = true
            };
            if (picker.ShowDialog() != true) return;
            await RunStorageAsync(() =>
            {
                var success = _configService.Storage.TryBackup(picker.FileName, out var error);
                return (success, error);
            }, "StorageBackupComplete");
        }

        [RelayCommand]
        private async Task RestoreStorageAsync()
        {
            if (IsStorageBusy) return;
            var picker = new OpenFileDialog { InitialDirectory = Path.GetDirectoryName(StoragePath), Filter = "SQLite (*.sqlite3;*.db)|*.sqlite3;*.db" };
            if (picker.ShowDialog() != true) return;
            if (MessageBox.Show(LocalizationService.Get("StorageRestoreConfirm"), "TranSnow Casement",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await RunStorageAsync(() =>
            {
                var success = _configService.RestoreStorage(picker.FileName, out var error);
                return (success, error);
            }, "StorageRestoreComplete");
        }

        [RelayCommand]
        private async Task ImportLegacySettingsAsync()
        {
            if (IsStorageBusy) return;
            var picker = new OpenFileDialog { Filter = "TranSnow .env (.env)|.env|All files (*.*)|*.*" };
            if (picker.ShowDialog() != true) return;
            IsStorageBusy = true;
            try
            {
                var includeKeys = IncludeLegacyKeys;
                var imported = await Task.Run(() => _configService.ReadLegacySettings(picker.FileName, includeKeys));
                LoadSettings(imported);
                StorageMessage = LocalizationService.Get("StorageConfigImported");
            }
            catch (Exception ex)
            {
                StorageMessage = ex.Message;
            }
            finally
            {
                IsStorageBusy = false;
            }
        }

        private async Task RunStorageAsync(Func<(bool Success, string Error)> action, string successKey)
        {
            if (IsStorageBusy) return;
            IsStorageBusy = true;
            StorageMessage = LocalizationService.Get("StorageWorking");
            try
            {
                var result = await Task.Run(action);
                StorageMessage = result.Success ? LocalizationService.Get(successKey) : result.Error;
                OnPropertyChanged(nameof(StorageStatus));
            }
            catch (Exception ex)
            {
                StorageMessage = ex.Message;
            }
            finally
            {
                IsStorageBusy = false;
            }
        }
    }
}
