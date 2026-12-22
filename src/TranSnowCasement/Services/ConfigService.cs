using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services
{
    public class AppConfig
    {
        public string DefaultTargetLanguage { get; set; } = "Chinese";
        public string SelectedProvider { get; set; } = "Ollama"; // Ollama, SiliconFlow, DeepSeek, Qwen
        public string SelectedModel { get; set; } = "";
        public List<TranslationProviderConfig> Providers { get; set; } = new();
        public bool PrioritizeDatabaseQuery { get; set; } = true;
        public int PrismPair { get; set; }
        public bool StreamTranslations { get; set; } = true;
        public bool FollowLight { get; set; }
        public ShadowOptions Shadows { get; set; } = new();
        public bool ReduceMotion { get; set; }
        public bool ShowMountains { get; set; } = true;
        public int GlassOpacity { get; set; } = 68;
        public int ReadingSize { get; set; } = 17;
        public string ThemeMode { get; set; } = "System";
        public string AppLanguage { get; set; } = "zh-CN";
        
        // Ollama Settings
        public string? OllamaBaseUrl { get; set; } = "http://localhost:11434";
        public string? OllamaModel { get; set; } = "llama3";

        // SiliconFlow Settings
        public string? SiliconFlowApiKey { get; set; } = "";
        public string? SiliconFlowBaseUrl { get; set; } = "https://api.siliconflow.cn/v1";
        public string? SiliconFlowModel { get; set; } = "Qwen/Qwen2.5-7B-Instruct";

        // DeepSeek Settings
        public string? DeepSeekApiKey { get; set; } = "";
        public string? DeepSeekBaseUrl { get; set; } = "https://api.deepseek.com";
        public string? DeepSeekModel { get; set; } = "deepseek-chat";

        // Qwen Settings
        public string? QwenApiKey { get; set; } = "";
        public string? QwenBaseUrl { get; set; } = "https://dashscope.aliyuncs.com/compatible-mode/v1";
        public string? QwenModel { get; set; } = "qwen-plus";

        public bool HotkeyEnabled { get; set; } = true;
        public string HotkeyKey { get; set; } = "S";
        public string HotkeyModifiers { get; set; } = "Ctrl+Alt";
        public string IconHash { get; set; } = "";
        public bool HasWindowPlacement { get; set; }
        public double WindowLeft { get; set; }
        public double WindowTop { get; set; }
        public double WindowWidth { get; set; } = 900;
        public double WindowHeight { get; set; } = 560;
        public bool WindowIsMaximized { get; set; }
        public string HistoryKeyword { get; set; } = "";
        public string HistoryProviderFilter { get; set; } = "";
        public string HistoryModelFilter { get; set; } = "";
        public string HistoryDate { get; set; } = "";
        public bool HistoryTodayOnly { get; set; }
    }

    internal enum ConfigSaveResult
    {
        Failed,
        Saved,
        SavedWithCacheWarning
    }

    public class ConfigService
    {
        private static readonly object PersistenceLock = new();
        private static readonly Lazy<ConfigService> DefaultInstance = new(() => new ConfigService(null, null));
        private readonly string _configPath;
        private readonly string _envPath;
        private readonly bool _usesEnvironmentFile;
        private int _storageRevision;
        private readonly object _storageChanges = new();
        private byte[]? _envDigest;
        private bool _hasLoadedConfig;
        public AppConfig CurrentConfig { get; private set; } = new AppConfig();
        public bool HasLocalCache => File.Exists(_configPath);
        public string EnvironmentFilePath => _envPath;
        public string LastError { get; private set; } = string.Empty;
        public bool IsDatabaseAvailable { get; private set; } = true;
        public string EnvironmentReadError { get; private set; } = string.Empty;
        public static ConfigService Default => DefaultInstance.Value;
        public static string DefaultDataDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TranSnowCasement");
        public string ProfileDirectory => Path.GetDirectoryName(_configPath)!;
        internal SqliteCacheService Storage { get; }
        internal int StorageRevision => System.Threading.Volatile.Read(ref _storageRevision);
        public string StorageError { get; private set; } = string.Empty;

        public ConfigService()
            : this(null, null)
        {
        }

        public ConfigService(string? configPath, string? envPath)
        {
            if (string.IsNullOrWhiteSpace(configPath))
            {
                _configPath = Path.Combine(DefaultDataDirectory, "config.json");
            }
            else
            {
                configPath = Path.IsPathRooted(configPath)
                    ? Path.GetFullPath(configPath)
                    : Path.GetFullPath(configPath, AppContext.BaseDirectory);
                _configPath = configPath;
            }

            _usesEnvironmentFile = !string.IsNullOrWhiteSpace(envPath);
            _envPath = _usesEnvironmentFile ? Path.GetFullPath(envPath!, AppContext.BaseDirectory) : string.Empty;
            // Explicit profiles (including tests) keep their own database.
            Storage = new SqliteCacheService(string.IsNullOrWhiteSpace(configPath)
                ? null : Path.Combine(ProfileDirectory, "data", "history.sqlite3"), initialize: false);
            LoadConfig();
        }

        public void LoadConfig()
        {
            lock (PersistenceLock)
            {
                LastError = string.Empty;
                EnvironmentReadError = string.Empty;
                if (!_usesEnvironmentFile)
                {
                    if (TryLoadSavedConfig(out var saved))
                    {
                        NormalizeConfigDefaults(saved);
                        CurrentConfig = saved;
                    }
                    else if (HasLocalCache)
                    {
                        LastError = EnvironmentReadError = $"无法读取本机配置 {_configPath}。请还原配置文件后重试。";
                    }
                    else
                    {
                        NormalizeConfigDefaults(CurrentConfig);
                    }
                    return;
                }
                byte[]? envFile;
                try
                {
                    envFile = ReadEnvironmentFile();
                    if (envFile != null)
                    {
                        var candidate = new AppConfig();
                        ApplyEnvSettings(candidate, ParseEnvironmentFile(envFile));
                        NormalizeConfigDefaults(candidate);
                        CurrentConfig = candidate;
                        _envDigest = SHA256.HashData(envFile);
                        _hasLoadedConfig = true;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                    or FormatException or ArgumentException or InvalidDataException)
                {
                    var reason = ex switch
                    {
                        FormatException or InvalidDataException => ex.Message,
                        UnauthorizedAccessException => "当前 Windows 用户无法读取此文件。",
                        DecoderFallbackException => "文件编码无效，请将文件保存为 UTF-8 后重试。",
                        ArgumentException => "文件中的配置参数无效。",
                        _ => "无法读取文件，请检查文件是否正在被其他程序使用。"
                    };
                    EnvironmentReadError = $"无法加载配置文件 {_envPath}\n{reason}";
                    LastError = EnvironmentReadError;
                    if (!_hasLoadedConfig && TryLoadSavedConfig(out var cachedConfig))
                    {
                        CurrentConfig = cachedConfig;
                    }
                    return;
                }

                if (envFile != null)
                {
                    RefreshLocalCache("已加载 .env，但写入本机配置失败");
                    return;
                }

                if (_envDigest != null)
                {
                    EnvironmentReadError = LastError = $"配置文件 {_envPath} 已被移除，请还原后重新读取。";
                    return;
                }

                var fallback = TryLoadSavedConfig(out var savedConfig) ? savedConfig : new AppConfig();
                NormalizeConfigDefaults(fallback);
                CurrentConfig = fallback;
                _envDigest = null;
                _hasLoadedConfig = true;
                CommitConfig(CurrentConfig, out _);
            }
        }

        public void SaveConfig()
        {
            if (CommitConfig(CurrentConfig, out _) == ConfigSaveResult.Failed && EnvironmentReadError.Length == 0)
            {
                LoadConfig();
            }
        }

        public bool TrySaveConfig(out string error)
        {
            return CommitConfig(CurrentConfig, out error) == ConfigSaveResult.Saved;
        }

        internal ConfigSaveResult CommitConfig(AppConfig candidate, out string message)
        {
            lock (PersistenceLock)
            {
                LastError = string.Empty;
                if (EnvironmentReadError.Length != 0)
                {
                    message = LastError = _usesEnvironmentFile ? $"保存 .env 失败：{EnvironmentReadError}" : EnvironmentReadError;
                    return ConfigSaveResult.Failed;
                }

                if (!_usesEnvironmentFile)
                {
                    try
                    {
                        NormalizeConfigDefaults(candidate);
                        SaveLocalCache(candidate);
                        CurrentConfig = candidate;
                        message = string.Empty;
                        return ConfigSaveResult.Saved;
                    }
                    catch (Exception ex)
                    {
                        message = LastError = $"保存本机设置失败：{ex.Message}";
                        return ConfigSaveResult.Failed;
                    }
                }

                try
                {
                    var envFile = ReadEnvironmentFile();
                    CheckEnvironmentSnapshot(envFile);
                    NormalizeConfigDefaults(candidate);
                    SaveEnvValues(candidate, envFile);
                }
                catch (Exception ex)
                {
                    message = LastError = $"保存 .env 失败：{_envPath}\n{ex.Message}";
                    return ConfigSaveResult.Failed;
                }

                CurrentConfig = candidate;
                var savedCache = RefreshLocalCache(".env 已保存，但写入本机配置失败");
                message = LastError;
                return savedCache ? ConfigSaveResult.Saved : ConfigSaveResult.SavedWithCacheWarning;
            }
        }

        private bool RefreshLocalCache(string warning)
        {
            try
            {
                SaveLocalCache();
                return true;
            }
            catch (Exception ex)
            {
                LastError = $"{warning}：{ex.Message}";
                return false;
            }
        }

        public bool EnsureDatabaseReady(out string error)
        {
            lock (_storageChanges)
            {
                System.Threading.Interlocked.Increment(ref _storageRevision);
                IsDatabaseAvailable = Storage.TryInitializeDatabase(out error);
                StorageError = error;
                return IsDatabaseAvailable;
            }
        }

        internal bool RestoreStorage(string filePath, out string error)
        {
            lock (_storageChanges)
            {
                System.Threading.Interlocked.Increment(ref _storageRevision);
                if (!Storage.TryRestore(filePath, out error)) return false;
                return EnsureDatabaseReady(out error);
            }
        }

        internal void RecordTranslation(HistoryItem item, int revision)
        {
            lock (_storageChanges)
            {
                if (IsDatabaseAvailable && revision == StorageRevision) Storage.AddHistory(item);
            }
        }

        internal AppConfig ReadLegacySettings(string path, bool includeKeys)
        {
            var config = new AppConfig();
            var settings = ParseEnvironmentFile(File.ReadAllBytes(path));
            ApplyEnvSettings(config, settings);
            NormalizeConfigDefaults(config);
            if (!includeKeys)
            {
                foreach (var provider in config.Providers) provider.ApiKey = string.Empty;
                config.SiliconFlowApiKey = config.DeepSeekApiKey = config.QwenApiKey = string.Empty;
            }
            config.HasWindowPlacement = false;
            return config;
        }

        private void SaveLocalCache(AppConfig? config = null)
        {
            var json = JsonSerializer.Serialize(config ?? CurrentConfig, new JsonSerializerOptions { WriteIndented = true });
            var encrypted = EncryptConfig(json);
            WriteTextAtomically(_configPath, encrypted);
        }

        private bool TryLoadSavedConfig(out AppConfig config)
        {
            config = new AppConfig();
            if (!File.Exists(_configPath))
            {
                return false;
            }

            try
            {
                var content = File.ReadAllText(_configPath);
                if (string.IsNullOrWhiteSpace(content))
                {
                    return false;
                }

                if (!TryDecryptConfig(content, out var json))
                {
                    json = content;
                }

                if (string.IsNullOrWhiteSpace(json) || json.Trim() == "{}")
                {
                    return false;
                }

                using var document = JsonDocument.Parse(json);
                config = document.RootElement.Deserialize<AppConfig>() ?? new AppConfig();
                return true;
            }
            catch
            {
                config = new AppConfig();
                return false;
            }
        }

        private void ApplyEnvSettings(AppConfig config, IReadOnlyDictionary<string, string> env)
        {
            if (env.TryGetValue("TRANSLATION_PROVIDERS", out var providersJson))
            {
                if (!TryDeserializeProviders(providersJson, out var providers))
                {
                    throw new FormatException(".env 中的 TRANSLATION_PROVIDERS 不是有效 JSON。");
                }
                config.Providers = providers;
            }
            if (env.TryGetValue("OLLAMA_BASE_URL", out var ollamaBaseUrl))
            {
                config.OllamaBaseUrl = ollamaBaseUrl;
                UpdateProviderEndpoint(config, env, "Ollama", "OLLAMA_BASE_URL", ollamaBaseUrl);
            }
            if (env.TryGetValue("OLLAMA_MODEL", out var ollamaModel))
            {
                config.OllamaModel = ollamaModel;
                UpdateProvider(config, "Ollama", provider => provider.Model = ollamaModel);
            }
            if (env.TryGetValue("SILICONFLOW_API_KEY", out var siliconFlowApiKey))
            {
                config.SiliconFlowApiKey = siliconFlowApiKey;
                UpdateProvider(config, "SiliconFlow", provider => provider.ApiKey = siliconFlowApiKey);
            }
            if (env.TryGetValue("SILICONFLOW_BASE_URL", out var siliconFlowBaseUrl))
            {
                config.SiliconFlowBaseUrl = siliconFlowBaseUrl;
                UpdateProviderEndpoint(config, env, "SiliconFlow", "SILICONFLOW_BASE_URL", siliconFlowBaseUrl, "SILICONFLOW_API_KEY");
            }
            if (env.TryGetValue("SILICONFLOW_MODEL", out var siliconFlowModel))
            {
                config.SiliconFlowModel = siliconFlowModel;
                UpdateProvider(config, "SiliconFlow", provider => provider.Model = siliconFlowModel);
            }
            if (env.TryGetValue("DEEPSEEK_API_KEY", out var deepSeekApiKey))
            {
                config.DeepSeekApiKey = deepSeekApiKey;
                UpdateProvider(config, "DeepSeek", provider => provider.ApiKey = deepSeekApiKey);
            }
            if (env.TryGetValue("DEEPSEEK_BASE_URL", out var deepSeekBaseUrl))
            {
                config.DeepSeekBaseUrl = deepSeekBaseUrl;
                UpdateProviderEndpoint(config, env, "DeepSeek", "DEEPSEEK_BASE_URL", deepSeekBaseUrl, "DEEPSEEK_API_KEY");
            }
            if (env.TryGetValue("DEEPSEEK_MODEL", out var deepSeekModel))
            {
                config.DeepSeekModel = deepSeekModel;
                UpdateProvider(config, "DeepSeek", provider => provider.Model = deepSeekModel);
            }
            if (env.TryGetValue("QWEN_API_KEY", out var qwenApiKey))
            {
                config.QwenApiKey = qwenApiKey;
                UpdateProvider(config, "Qwen", provider => provider.ApiKey = qwenApiKey);
            }
            if (env.TryGetValue("QWEN_BASE_URL", out var qwenBaseUrl))
            {
                config.QwenBaseUrl = qwenBaseUrl;
                UpdateProviderEndpoint(config, env, "Qwen", "QWEN_BASE_URL", qwenBaseUrl, "QWEN_API_KEY");
            }
            if (env.TryGetValue("QWEN_MODEL", out var qwenModel))
            {
                config.QwenModel = qwenModel;
                UpdateProvider(config, "Qwen", provider => provider.Model = qwenModel);
            }
            if (env.TryGetValue("DEFAULT_TARGET_LANGUAGE", out var defaultTargetLanguage))
            {
                config.DefaultTargetLanguage = defaultTargetLanguage;
            }
            if (env.TryGetValue("SELECTED_PROVIDER", out var selectedProvider))
            {
                config.SelectedProvider = selectedProvider;
            }
            if (env.TryGetValue("SELECTED_MODEL", out var selectedModel))
            {
                config.SelectedModel = selectedModel;
            }
            else
            {
                var selected = config.Providers?.FirstOrDefault(provider =>
                    string.Equals(provider.Name, config.SelectedProvider, StringComparison.OrdinalIgnoreCase));
                if (selected != null)
                {
                    config.SelectedModel = selected.Model;
                }
            }
            if (TryGetBool(env, "PRIORITIZE_DATABASE_QUERY", out var prioritizeDatabaseQuery))
            {
                config.PrioritizeDatabaseQuery = prioritizeDatabaseQuery;
            }
            if (env.TryGetValue("PRISM_SHADOWS", out var shadowJson))
                config.Shadows = JsonSerializer.Deserialize<ShadowOptions>(shadowJson) ?? new();
            if (env.TryGetValue("THEME_MODE", out var themeMode))
            {
                config.ThemeMode = themeMode;
            }
            if (env.TryGetValue("APP_LANGUAGE", out var appLanguage))
            {
                config.AppLanguage = appLanguage;
            }
            if (TryGetBool(env, "HOTKEY_ENABLED", out var hotkeyEnabled))
            {
                config.HotkeyEnabled = hotkeyEnabled;
            }
            if (env.TryGetValue("HOTKEY_KEY", out var hotkeyKey))
            {
                config.HotkeyKey = hotkeyKey;
            }
            if (env.TryGetValue("HOTKEY_MODIFIERS", out var hotkeyModifiers))
            {
                config.HotkeyModifiers = hotkeyModifiers;
            }
            if (env.TryGetValue("ICON_HASH", out var iconHash))
            {
                config.IconHash = iconHash;
            }
            if (TryGetBool(env, "HAS_WINDOW_PLACEMENT", out var hasWindowPlacement))
            {
                config.HasWindowPlacement = hasWindowPlacement;
            }
            if (TryGetDouble(env, "WINDOW_LEFT", out var left))
            {
                config.WindowLeft = left;
            }
            if (TryGetDouble(env, "WINDOW_TOP", out var top))
            {
                config.WindowTop = top;
            }
            if (TryGetDouble(env, "WINDOW_WIDTH", out var width))
            {
                config.WindowWidth = width;
            }
            if (TryGetDouble(env, "WINDOW_HEIGHT", out var height))
            {
                config.WindowHeight = height;
            }
            if (TryGetBool(env, "WINDOW_IS_MAXIMIZED", out var windowIsMaximized))
            {
                config.WindowIsMaximized = windowIsMaximized;
            }
            if (env.TryGetValue("HISTORY_KEYWORD", out var historyKeyword))
            {
                config.HistoryKeyword = historyKeyword;
            }
            if (env.TryGetValue("HISTORY_PROVIDER_FILTER", out var historyProviderFilter))
            {
                config.HistoryProviderFilter = historyProviderFilter;
            }
            if (env.TryGetValue("HISTORY_MODEL_FILTER", out var historyModelFilter))
            {
                config.HistoryModelFilter = historyModelFilter;
            }
            if (env.TryGetValue("HISTORY_DATE", out var historyDate))
            {
                config.HistoryDate = historyDate;
            }
            if (TryGetBool(env, "HISTORY_TODAY_ONLY", out var historyTodayOnly))
            {
                config.HistoryTodayOnly = historyTodayOnly;
            }
        }

        private static void UpdateProvider(AppConfig config, string providerName, Action<TranslationProviderConfig> update)
        {
            var provider = config.Providers?.FirstOrDefault(item =>
                string.Equals(item.Name?.Trim(), providerName, StringComparison.OrdinalIgnoreCase));
            if (provider != null)
            {
                update(provider);
            }
        }

        private static void UpdateProviderEndpoint(AppConfig config, IReadOnlyDictionary<string, string> env,
            string providerName, string endpointKey, string endpoint, string? apiKey = null)
        {
            UpdateProvider(config, providerName, provider =>
            {
                if ((apiKey == null || !env.ContainsKey(apiKey)) && !string.IsNullOrWhiteSpace(provider.ApiKey)
                    && !string.Equals(provider.ProviderType, TranslationProviderTypes.Ollama, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(endpoint.Trim(), provider.BaseUrl?.Trim(), StringComparison.Ordinal)
                    && !(Uri.TryCreate(provider.BaseUrl, UriKind.Absolute, out var previous)
                        && Uri.TryCreate(endpoint, UriKind.Absolute, out var next)
                        && Uri.Compare(previous, next, UriComponents.SchemeAndServer,
                            UriFormat.SafeUnescaped, StringComparison.OrdinalIgnoreCase) == 0))
                {
                    var instruction = apiKey == null
                        ? $"请移除 {endpointKey}，或在 TRANSLATION_PROVIDERS 中同时修改地址和密钥。"
                        : $"请移除 {endpointKey}，或明确填写 {apiKey}（无需认证时可留空）。";
                    throw new FormatException($"{endpointKey} 将服务商地址改到了另一来源。{instruction}");
                }
                provider.BaseUrl = endpoint;
            });
        }

        private void SaveEnvValues(AppConfig config, byte[]? environmentFile)
        {
            var values = environmentFile != null
                ? ParseEnvironmentFile(environmentFile)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            values["DEFAULT_TARGET_LANGUAGE"] = config.DefaultTargetLanguage ?? string.Empty;
            values["SELECTED_PROVIDER"] = config.SelectedProvider ?? string.Empty;
            values["SELECTED_MODEL"] = config.SelectedModel ?? string.Empty;
            values["TRANSLATION_PROVIDERS"] = JsonSerializer.Serialize(config.Providers);
            values["PRIORITIZE_DATABASE_QUERY"] = config.PrioritizeDatabaseQuery ? "true" : "false";
            values["PRISM_SHADOWS"] = JsonSerializer.Serialize(config.Shadows);
            values["THEME_MODE"] = config.ThemeMode ?? "System";
            values["APP_LANGUAGE"] = LocalizationService.Normalize(config.AppLanguage);
            values["OLLAMA_BASE_URL"] = config.OllamaBaseUrl ?? string.Empty;
            values["OLLAMA_MODEL"] = config.OllamaModel ?? string.Empty;
            values["SILICONFLOW_API_KEY"] = config.SiliconFlowApiKey ?? string.Empty;
            values["SILICONFLOW_BASE_URL"] = config.SiliconFlowBaseUrl ?? string.Empty;
            values["SILICONFLOW_MODEL"] = config.SiliconFlowModel ?? string.Empty;
            values["DEEPSEEK_API_KEY"] = config.DeepSeekApiKey ?? string.Empty;
            values["DEEPSEEK_BASE_URL"] = config.DeepSeekBaseUrl ?? string.Empty;
            values["DEEPSEEK_MODEL"] = config.DeepSeekModel ?? string.Empty;
            values["QWEN_API_KEY"] = config.QwenApiKey ?? string.Empty;
            values["QWEN_BASE_URL"] = config.QwenBaseUrl ?? string.Empty;
            values["QWEN_MODEL"] = config.QwenModel ?? string.Empty;
            values["HOTKEY_ENABLED"] = config.HotkeyEnabled ? "true" : "false";
            values["HOTKEY_KEY"] = config.HotkeyKey ?? string.Empty;
            values["HOTKEY_MODIFIERS"] = config.HotkeyModifiers ?? string.Empty;
            values["ICON_HASH"] = config.IconHash ?? string.Empty;
            values["HAS_WINDOW_PLACEMENT"] = config.HasWindowPlacement ? "true" : "false";
            values["WINDOW_LEFT"] = config.WindowLeft.ToString("R", CultureInfo.InvariantCulture);
            values["WINDOW_TOP"] = config.WindowTop.ToString("R", CultureInfo.InvariantCulture);
            values["WINDOW_WIDTH"] = config.WindowWidth.ToString("R", CultureInfo.InvariantCulture);
            values["WINDOW_HEIGHT"] = config.WindowHeight.ToString("R", CultureInfo.InvariantCulture);
            values["WINDOW_IS_MAXIMIZED"] = config.WindowIsMaximized ? "true" : "false";
            values["HISTORY_KEYWORD"] = config.HistoryKeyword ?? string.Empty;
            values["HISTORY_PROVIDER_FILTER"] = config.HistoryProviderFilter ?? string.Empty;
            values["HISTORY_MODEL_FILTER"] = config.HistoryModelFilter ?? string.Empty;
            values["HISTORY_DATE"] = config.HistoryDate ?? string.Empty;
            values["HISTORY_TODAY_ONLY"] = config.HistoryTodayOnly ? "true" : "false";

            var orderedKeys = new[]
            {
                "DEFAULT_TARGET_LANGUAGE", "SELECTED_PROVIDER", "SELECTED_MODEL", "TRANSLATION_PROVIDERS",
                "PRIORITIZE_DATABASE_QUERY", "THEME_MODE", "APP_LANGUAGE",
                "OLLAMA_BASE_URL", "OLLAMA_MODEL",
                "SILICONFLOW_API_KEY", "SILICONFLOW_BASE_URL", "SILICONFLOW_MODEL",
                "DEEPSEEK_API_KEY", "DEEPSEEK_BASE_URL", "DEEPSEEK_MODEL",
                "QWEN_API_KEY", "QWEN_BASE_URL", "QWEN_MODEL",
                "HOTKEY_ENABLED", "HOTKEY_KEY", "HOTKEY_MODIFIERS", "ICON_HASH",
                "HAS_WINDOW_PLACEMENT", "WINDOW_LEFT", "WINDOW_TOP", "WINDOW_WIDTH", "WINDOW_HEIGHT",
                "WINDOW_IS_MAXIMIZED", "HISTORY_KEYWORD", "HISTORY_PROVIDER_FILTER", "HISTORY_MODEL_FILTER",
                "HISTORY_DATE", "HISTORY_TODAY_ONLY"
            };
            var knownKeys = new HashSet<string>(orderedKeys, StringComparer.OrdinalIgnoreCase);
            var lines = orderedKeys.Select(key => $"{key}={QuoteEnvValue(values[key])}").ToList();
            lines.AddRange(values
                .Where(entry => !knownKeys.Contains(entry.Key) && !entry.Key.StartsWith("MYSQL_", StringComparison.OrdinalIgnoreCase))
                .OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .Select(entry => $"{entry.Key}={QuoteEnvValue(entry.Value)}"));

            var content = string.Join(Environment.NewLine, lines) + Environment.NewLine;
            WriteTextAtomically(_envPath, content,
                beforeReplace: () => CheckEnvironmentSnapshot(ReadEnvironmentFile()),
                overwrite: environmentFile != null);
            _envDigest = SHA256.HashData(Encoding.UTF8.GetBytes(content));
        }

        private byte[]? ReadEnvironmentFile()
        {
            try
            {
                return File.ReadAllBytes(_envPath);
            }
            catch (IOException ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        }

        private void CheckEnvironmentSnapshot(byte[]? environmentFile)
        {
            var matches = environmentFile == null
                ? _envDigest == null
                : _envDigest != null && SHA256.HashData(environmentFile).AsSpan().SequenceEqual(_envDigest);
            if (!matches)
            {
                const string message = ".env 已被其他程序修改，请重新读取后再保存。";
                EnvironmentReadError = $"{_envPath}\n{message}";
                throw new IOException(message);
            }
        }

        private static Dictionary<string, string> ParseEnvironmentFile(byte[] environmentFile)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using var reader = new StreamReader(new MemoryStream(environmentFile), new UTF8Encoding(false, true));
            for (var index = 1; reader.ReadLine() is { } rawLine; index++)
            {
                var line = rawLine.Trim();
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }
                if (line.StartsWith("export ", StringComparison.OrdinalIgnoreCase))
                {
                    line = line[7..].TrimStart();
                }

                var splitIndex = line.IndexOf('=');
                if (splitIndex <= 0)
                {
                    throw new FormatException($".env 第 {index} 行缺少有效的 KEY=VALUE。");
                }

                var key = line[..splitIndex].Trim();
                if (!IsValidEnvKey(key))
                {
                    throw new FormatException($".env 第 {index} 行的键名无效。");
                }

                values[key] = ParseEnvValue(line[(splitIndex + 1)..], index);
            }
            return values;
        }

        private static string ParseEnvValue(string rawValue, int lineNumber)
        {
            var value = rawValue.Trim();
            if (value.Length == 0)
            {
                return string.Empty;
            }

            if (value[0] == '\'' || value[0] == '"')
            {
                var quote = value[0];
                var result = new StringBuilder();
                for (var index = 1; index < value.Length; index++)
                {
                    var current = value[index];
                    if (current == quote)
                    {
                        var remainder = value[(index + 1)..].Trim();
                        if (remainder.Length > 0 && !remainder.StartsWith("#", StringComparison.Ordinal))
                        {
                            throw new FormatException($".env 第 {lineNumber} 行的引号后存在无效内容。");
                        }
                        return result.ToString();
                    }

                    if (quote == '"' && current == '\\')
                    {
                        if (++index >= value.Length)
                        {
                            throw new FormatException($".env 第 {lineNumber} 行的转义序列不完整。");
                        }
                        var escaped = value[index];
                        switch (escaped)
                        {
                            case '\\': result.Append('\\'); break;
                            case '"': result.Append('"'); break;
                            case 'n': result.Append('\n'); break;
                            case 'r': result.Append('\r'); break;
                            case 't': result.Append('\t'); break;
                            default:
                                result.Append('\\');
                                result.Append(escaped);
                                break;
                        }
                        continue;
                    }

                    result.Append(current);
                }

                throw new FormatException($".env 第 {lineNumber} 行的引号未闭合。");
            }

            for (var index = 1; index < value.Length; index++)
            {
                if (value[index] == '#' && char.IsWhiteSpace(value[index - 1]))
                {
                    return value[..index].TrimEnd();
                }
            }
            return value;
        }

        private static string QuoteEnvValue(string value)
        {
            var result = new StringBuilder(value.Length + 2);
            result.Append('"');
            foreach (var character in value)
            {
                switch (character)
                {
                    case '\\': result.Append("\\\\"); break;
                    case '"': result.Append("\\\""); break;
                    case '\r': result.Append("\\r"); break;
                    case '\n': result.Append("\\n"); break;
                    case '\t': result.Append("\\t"); break;
                    default: result.Append(character); break;
                }
            }
            result.Append('"');
            return result.ToString();
        }

        private static bool IsValidEnvKey(string key)
        {
            if (string.IsNullOrEmpty(key) || !(char.IsLetter(key[0]) || key[0] == '_'))
            {
                return false;
            }
            return key.Skip(1).All(character => char.IsLetterOrDigit(character) || character == '_');
        }

        private static bool TryGetBool(IReadOnlyDictionary<string, string> env, string key, out bool value)
        {
            value = false;
            if (!env.TryGetValue(key, out var raw))
            {
                return false;
            }
            if (bool.TryParse(raw, out value))
            {
                return true;
            }
            if (raw == "1")
            {
                value = true;
                return true;
            }
            if (raw == "0")
            {
                value = false;
                return true;
            }
            throw new FormatException($".env 中的 {key} 不是有效布尔值。");
        }

        private static bool TryGetDouble(IReadOnlyDictionary<string, string> env, string key, out double value)
        {
            value = 0;
            if (!env.TryGetValue(key, out var raw))
            {
                return false;
            }
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return true;
            }
            throw new FormatException($".env 中的 {key} 不是有效数字。");
        }

        private static bool TryDeserializeProviders(string providersJson, out List<TranslationProviderConfig> providers)
        {
            try
            {
                providers = JsonSerializer.Deserialize<List<TranslationProviderConfig>>(providersJson) ?? new List<TranslationProviderConfig>();
                return providers.All(provider => provider != null);
            }
            catch
            {
                providers = new List<TranslationProviderConfig>();
                return false;
            }
        }

        private static void WriteTextAtomically(string path, string content, Action? beforeReplace = null, bool overwrite = true)
        {
            var fullPath = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(fullPath)
                ?? throw new InvalidOperationException("配置文件目录无效。");
            Directory.CreateDirectory(directory);

            var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileInfo(temporaryPath).Create(
                    FileMode.CreateNew,
                    FileSystemRights.Write,
                    FileShare.None,
                    4096,
                    FileOptions.WriteThrough,
                    CreatePrivateFileSecurity()))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                {
                    writer.Write(content);
                    writer.Flush();
                    stream.Flush(flushToDisk: true);
                }

                beforeReplace?.Invoke();
                File.Move(temporaryPath, fullPath, overwrite);
            }
            finally
            {
                try
                {
                    if (File.Exists(temporaryPath))
                    {
                        File.Delete(temporaryPath);
                    }
                }
                catch
                {
                }
            }
        }

        private void NormalizeConfigDefaults(AppConfig config)
        {
            config.Shadows = config.Shadows?.Normalized() ?? new();
            config.OllamaBaseUrl = string.IsNullOrWhiteSpace(config.OllamaBaseUrl) ? "http://localhost:11434" : config.OllamaBaseUrl;
            config.OllamaModel = string.IsNullOrWhiteSpace(config.OllamaModel) ? "llama3" : config.OllamaModel;
            config.SiliconFlowBaseUrl = string.IsNullOrWhiteSpace(config.SiliconFlowBaseUrl) ? "https://api.siliconflow.cn/v1" : config.SiliconFlowBaseUrl;
            config.SiliconFlowModel = string.IsNullOrWhiteSpace(config.SiliconFlowModel) ? "Qwen/Qwen2.5-7B-Instruct" : config.SiliconFlowModel;
            config.SiliconFlowApiKey ??= string.Empty;
            config.DeepSeekBaseUrl = string.IsNullOrWhiteSpace(config.DeepSeekBaseUrl) ? "https://api.deepseek.com" : config.DeepSeekBaseUrl;
            config.DeepSeekModel = string.IsNullOrWhiteSpace(config.DeepSeekModel) ? "deepseek-chat" : config.DeepSeekModel;
            config.DeepSeekApiKey ??= string.Empty;
            config.QwenBaseUrl = string.IsNullOrWhiteSpace(config.QwenBaseUrl) ? "https://dashscope.aliyuncs.com/compatible-mode/v1" : config.QwenBaseUrl;
            config.QwenModel = string.IsNullOrWhiteSpace(config.QwenModel) ? "qwen-plus" : config.QwenModel;
            config.QwenApiKey ??= string.Empty;
            NormalizeProviderSettings(config);
            config.ThemeMode = string.IsNullOrWhiteSpace(config.ThemeMode) ? "System" : config.ThemeMode;
            config.AppLanguage = LocalizationService.Normalize(config.AppLanguage);
            config.HistoryKeyword ??= string.Empty;
            config.HistoryProviderFilter ??= string.Empty;
            config.HistoryModelFilter ??= string.Empty;
            config.HistoryDate ??= string.Empty;
            if (config.WindowWidth <= 0)
            {
                config.WindowWidth = 900;
            }
            if (config.WindowHeight <= 0)
            {
                config.WindowHeight = 560;
            }
        }

        public static void NormalizeProviderSettings(AppConfig config)
        {
            config.OllamaBaseUrl = string.IsNullOrWhiteSpace(config.OllamaBaseUrl) ? "http://localhost:11434" : config.OllamaBaseUrl;
            config.OllamaModel = string.IsNullOrWhiteSpace(config.OllamaModel) ? "llama3" : config.OllamaModel;
            config.SiliconFlowBaseUrl = string.IsNullOrWhiteSpace(config.SiliconFlowBaseUrl) ? "https://api.siliconflow.cn/v1" : config.SiliconFlowBaseUrl;
            config.SiliconFlowModel = string.IsNullOrWhiteSpace(config.SiliconFlowModel) ? "Qwen/Qwen2.5-7B-Instruct" : config.SiliconFlowModel;
            config.SiliconFlowApiKey ??= string.Empty;
            config.DeepSeekBaseUrl = string.IsNullOrWhiteSpace(config.DeepSeekBaseUrl) ? "https://api.deepseek.com" : config.DeepSeekBaseUrl;
            config.DeepSeekModel = string.IsNullOrWhiteSpace(config.DeepSeekModel) ? "deepseek-chat" : config.DeepSeekModel;
            config.DeepSeekApiKey ??= string.Empty;
            config.QwenBaseUrl = string.IsNullOrWhiteSpace(config.QwenBaseUrl) ? "https://dashscope.aliyuncs.com/compatible-mode/v1" : config.QwenBaseUrl;
            config.QwenModel = string.IsNullOrWhiteSpace(config.QwenModel) ? "qwen-plus" : config.QwenModel;
            config.QwenApiKey ??= string.Empty;

            config.Providers ??= new List<TranslationProviderConfig>();
            if (config.Providers.Count == 0)
            {
                config.Providers = BuildDefaultProviders(config);
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var provider in config.Providers)
            {
                if (provider == null || string.IsNullOrWhiteSpace(provider.Name))
                {
                    throw new InvalidDataException("服务商名称不能为空，请为服务商改名后重试。");
                }
                if (!names.Add(provider.Name.Trim()))
                {
                    throw new InvalidDataException($"服务商名称“{provider.Name.Trim()}”重复，请在配置中改名后重试；所有服务商配置均未合并或丢弃。");
                }
            }

            config.Providers = config.Providers.Select(NormalizeProvider).ToList();
            SyncLegacyProviderFields(config);

            if (string.IsNullOrWhiteSpace(config.SelectedProvider)
                || config.Providers.All(provider => !string.Equals(provider.Name, config.SelectedProvider, StringComparison.OrdinalIgnoreCase)))
            {
                config.SelectedProvider = config.Providers[0].Name;
            }

            ApplySelectedModelToSelectedProvider(config);
        }

        private static void ApplySelectedModelToSelectedProvider(AppConfig config)
        {
            if (string.IsNullOrWhiteSpace(config.SelectedProvider))
            {
                return;
            }

            var selected = config.Providers.FirstOrDefault(provider =>
                string.Equals(provider.Name, config.SelectedProvider, StringComparison.OrdinalIgnoreCase));
            if (selected == null)
            {
                return;
            }

            // Provider cards own their models. A stale global selection is only
            // a pointer to repair; explicit edits change the provider card first.
            config.SelectedModel = selected.Model;
        }

        private static List<TranslationProviderConfig> BuildDefaultProviders(AppConfig config)
        {
            return new List<TranslationProviderConfig>
            {
                new()
                {
                    Name = "Ollama",
                    ProviderType = TranslationProviderTypes.Ollama,
                    BaseUrl = config.OllamaBaseUrl ?? "http://localhost:11434",
                    Model = config.OllamaModel ?? "llama3"
                },
                new()
                {
                    Name = "SiliconFlow",
                    ProviderType = TranslationProviderTypes.OpenAiCompatible,
                    BaseUrl = config.SiliconFlowBaseUrl ?? "https://api.siliconflow.cn/v1",
                    ApiKey = config.SiliconFlowApiKey ?? string.Empty,
                    Model = config.SiliconFlowModel ?? "Qwen/Qwen2.5-7B-Instruct"
                },
                new()
                {
                    Name = "DeepSeek",
                    ProviderType = TranslationProviderTypes.OpenAiCompatible,
                    BaseUrl = config.DeepSeekBaseUrl ?? "https://api.deepseek.com",
                    ApiKey = config.DeepSeekApiKey ?? string.Empty,
                    Model = config.DeepSeekModel ?? "deepseek-chat"
                },
                new()
                {
                    Name = "Qwen",
                    ProviderType = TranslationProviderTypes.OpenAiCompatible,
                    BaseUrl = config.QwenBaseUrl ?? "https://dashscope.aliyuncs.com/compatible-mode/v1",
                    ApiKey = config.QwenApiKey ?? string.Empty,
                    Model = config.QwenModel ?? "qwen-plus"
                }
            };
        }

        private static TranslationProviderConfig NormalizeProvider(TranslationProviderConfig provider)
        {
            var providerType = string.Equals(provider.ProviderType, TranslationProviderTypes.Ollama, StringComparison.OrdinalIgnoreCase)
                ? TranslationProviderTypes.Ollama
                : TranslationProviderTypes.OpenAiCompatible;

            var baseUrl = string.IsNullOrWhiteSpace(provider.BaseUrl) ? GetDefaultBaseUrl(providerType) : provider.BaseUrl.Trim();
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidDataException($"服务商“{provider.Name.Trim()}”的地址必须是有效的 HTTP 或 HTTPS 地址。");
            }

            return new TranslationProviderConfig
            {
                Name = provider.Name.Trim(),
                BrandId = provider.BrandId ?? string.Empty,
                ProviderType = providerType,
                BaseUrl = baseUrl,
                ApiKey = provider.ApiKey?.Trim() ?? string.Empty,
                Model = string.IsNullOrWhiteSpace(provider.Model) ? GetDefaultModel(providerType) : provider.Model.Trim()
            };
        }

        private static string GetDefaultBaseUrl(string providerType)
        {
            return providerType == TranslationProviderTypes.Ollama
                ? "http://localhost:11434"
                : "https://api.openai.com/v1";
        }

        private static string GetDefaultModel(string providerType)
        {
            return providerType == TranslationProviderTypes.Ollama ? "llama3" : "gpt-4o-mini";
        }

        private static void SyncLegacyProviderFields(AppConfig config)
        {
            var ollama = config.Providers.FirstOrDefault(provider => provider.Name.Equals("Ollama", StringComparison.OrdinalIgnoreCase));
            if (ollama != null)
            {
                config.OllamaBaseUrl = ollama.BaseUrl;
                config.OllamaModel = ollama.Model;
            }

            var siliconFlow = config.Providers.FirstOrDefault(provider => provider.Name.Equals("SiliconFlow", StringComparison.OrdinalIgnoreCase));
            if (siliconFlow != null)
            {
                config.SiliconFlowBaseUrl = siliconFlow.BaseUrl;
                config.SiliconFlowApiKey = siliconFlow.ApiKey;
                config.SiliconFlowModel = siliconFlow.Model;
            }

            var deepSeek = config.Providers.FirstOrDefault(provider => provider.Name.Equals("DeepSeek", StringComparison.OrdinalIgnoreCase));
            if (deepSeek != null)
            {
                config.DeepSeekBaseUrl = deepSeek.BaseUrl;
                config.DeepSeekApiKey = deepSeek.ApiKey;
                config.DeepSeekModel = deepSeek.Model;
            }

            var qwen = config.Providers.FirstOrDefault(provider => provider.Name.Equals("Qwen", StringComparison.OrdinalIgnoreCase));
            if (qwen != null)
            {
                config.QwenBaseUrl = qwen.BaseUrl;
                config.QwenApiKey = qwen.ApiKey;
                config.QwenModel = qwen.Model;
            }
        }

        internal static AppConfig CloneConfig(AppConfig config)
        {
            var json = JsonSerializer.Serialize(config);
            return JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
        }

        private string EncryptConfig(string plainText)
        {
            var data = Encoding.UTF8.GetBytes(plainText);
            var encrypted = ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(encrypted);
        }

        private bool TryDecryptConfig(string input, out string json)
        {
            try
            {
                var data = Convert.FromBase64String(input);
                var decrypted = ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser);
                json = Encoding.UTF8.GetString(decrypted);
                return true;
            }
            catch
            {
                json = string.Empty;
                return false;
            }
        }

        private static FileSecurity CreatePrivateFileSecurity()
        {
            using var identity = WindowsIdentity.GetCurrent();
            var user = identity.User;
            if (user == null)
            {
                throw new InvalidOperationException("无法确定当前 Windows 用户，不能保护配置文件。");
            }
            var security = new FileSecurity();
            // Apply the DACL before writing any credentials. Windows assigns the owner at creation.
            security.SetAccessRuleProtection(true, false);
            security.SetAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl, AccessControlType.Allow));
            return security;
        }
    }
}
