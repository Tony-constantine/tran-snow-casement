using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Text.Json;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Diagnostics;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using TranSnowCasement.Controls;
using TranSnowCasement.Models;
using TranSnowCasement.Services;
using TranSnowCasement.ViewModels;

var testRoot = Path.Combine(Path.GetTempPath(), "TranSnowCasement.Tests", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(testRoot);
var layoutPath = Path.Combine(testRoot, "layouts.json");

try
{
    CheckShadowDefaultsAndGeometry();
    CheckParallelReading();
    RunOnSta(() => CheckEditorHints(Path.Combine(testRoot, "editor-hints")));
    RunOnSta(() => FitsMigrationDialogsWithinWorkArea(Path.Combine(testRoot, "migration-dialogs")));
    ProtectsInvalidAndExternallyEditedEnv(Path.Combine(testRoot, "env-protected"));
    IsolatesMigratedProviderCredentials(Path.Combine(testRoot, "env-isolated-credentials"));
    ChecksStreamResponses().GetAwaiter().GetResult();
    ProvidesSixBuiltInLayouts(Path.Combine(testRoot, "built-ins.json"));
    PreservesLegacyMyLayoutSlot(Path.Combine(testRoot, "legacy.json"));
    SavesMultipleVisibleCustomLayoutsAndPersistsActive(Path.Combine(testRoot, "multiple.json"));
    UpdatesRenamesDeletesAndResetsCustomLayouts(Path.Combine(testRoot, "manage.json"));
    PreservesInvalidLayoutFile(Path.Combine(testRoot, "invalid-layouts.json"));
    PreservesReadOnlyLayoutAfterFailedSave(Path.Combine(testRoot, "read-only-layouts.json"));
    RunOnSta(RestoresMigratedWindowWithinWorkArea);
    BlocksSecondInstanceAndSignalsPrimary();
    ReleasesSingleInstanceLockAfterDispose();
    SeedsProvidersFromLegacySettings();
    UsesCustomProviderForModelsAndServiceFactory();
    InitializesFromExistingEnv(Path.Combine(testRoot, "env-initialize"));
    SavesMigratedEnvWithoutWriteOwner(Path.Combine(testRoot, "env-migrated-permissions"));
    CreatesEnvAndLocalConfigWhenMissing(Path.Combine(testRoot, "env-first-run"));
    SavesAllSettingsToLocalCacheAndEnv(Path.Combine(testRoot, "env-save"));
    LoadsEnvOverLocalCache(Path.Combine(testRoot, "env-priority"));
    RoundTripsSpecialEnvCharacters(Path.Combine(testRoot, "env-special-characters"));
    RejectsMalformedEnvWithoutOverwritingLocal(Path.Combine(testRoot, "env-malformed"));
    ReportsEnvSaveFailure(Path.Combine(testRoot, "env-save-failure"));
    ReportsLocalCacheFailureAfterEnvCommit(Path.Combine(testRoot, "local-save-failure"));
    SelectedModelPointerDoesNotOverwriteProviderModels();
    RejectsDuplicateProvidersWithoutDroppingCards();
    RejectsDuplicateProvidersFromEnvAndCache(Path.Combine(testRoot, "duplicate-load"));
    RejectsDuplicateProviderSaveWithoutChangingFiles(Path.Combine(testRoot, "duplicate-save"));
    PreservesNormalProviderFields();
    CrossProviderSelectionsRemainPaired(Path.Combine(testRoot, "selection-pairs"));
    RunOnSta(() => ModelOptionEventsPreserveProviderCards(Path.Combine(testRoot, "selection-events")));
    RunOnSta(() => ReadingHistoryPreservesCurrentTranslationSettings(Path.Combine(testRoot, "history-reading")));
    CleansTranslationReasoningWrappersWithoutChangingContent();
    TranslationServicesCleanOutputsAndPreserveRequests().GetAwaiter().GetResult();
    ChecksCompatibleProviderEndpoints().GetAwaiter().GetResult();
    ProviderCardConnectionTestsUseUnsavedValuesAndReportFailures().GetAwaiter().GetResult();
    RunOnSta(() => LoadingHistoryDoesNotBlockDispatcher(Path.Combine(testRoot, "history-ui-heartbeat")));
    RunOnSta(() => HistoryKeywordsDebounceAndLatestResultWins(Path.Combine(testRoot, "history-latest-query")));
    RunOnSta(() => FailedHistoryQueryPreservesRowsAndReportsError(Path.Combine(testRoot, "history-query-failure")));
    RunOnSta(() => TranslatesWithoutDatabase(Path.Combine(testRoot, "history-offline")));
    RunOnSta(() => HighlightingPreservesBindingAndCompleteText());
    RunOnSta(() => ProviderOrderingPreservesCardsAndPersists(Path.Combine(testRoot, "provider-order")));
    TestsCasementStorage(Path.Combine(testRoot, "SQLite 中文 fixture"));
    TestsProfileImport(Path.Combine(testRoot, "profile"));
    Console.WriteLine("All tests passed.");
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    Environment.ExitCode = 1;
}
finally
{
    if (Directory.Exists(testRoot))
    {
        Directory.Delete(testRoot, recursive: true);
    }
}

static void CheckEditorHints(string folder)
{
    var service = new ConfigService(Path.Combine(folder, "config.json"), Path.Combine(folder, ".env"));
    var window = (Window)Activator.CreateInstance(typeof(TranSnowCasement.MainWindow),
        BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { service }, null)!;
    var root = (FrameworkElement)window.Content;
    window.Resources["InputHint"] = "输入或粘贴要翻译的文本…";
    window.Resources["ResultHint"] = "Translations appear here";
    var viewModel = (MainViewModel)window.DataContext;
    foreach (var panel in new[] { "Input", "Output" })
    {
        var editor = (TextBox)window.FindName(panel + "TextBox");
        var hint = (TextBox)window.FindName(panel + "HintBox");
        AssertEqual(false, hint.IsHitTestVisible || hint.Focusable || hint.IsTabStop, "Hint cannot intercept editing");
        foreach (var size in new[] { 14d, 17d, 24d })
        foreach (var top in new[] { 14d, 6d })
        {
            window.Resources["ReadingSize"] = size;
            window.Resources["ReadingLine"] = size * 1.72;
            editor.Padding = new Thickness(9, top, 9, 6);
            root.Measure(new Size(1100, 700));
            root.Arrange(new Rect(0, 0, 1100, 700));
            root.UpdateLayout();
            AssertEqual(Visibility.Visible, hint.Visibility, "Empty panel shows hint");
            AssertEqual(top, hint.Padding.Top, "Hint follows editor padding");
            AssertEqual(size, hint.FontSize, "Hint uses reading size");
            AssertEqual(true, hint.Text.Length > 0, "Hint has localized text");
            var caret = editor.GetRectFromCharacterIndex(0);
            var first = hint.GetRectFromCharacterIndex(0);
            AssertEqual(false, caret.IsEmpty || first.IsEmpty, "Both first lines have layout");
            AssertEqual(editor.TranslatePoint(caret.TopLeft, root), hint.TranslatePoint(first.TopLeft, root),
                $"{panel} hint matches caret at size {size}, padding {top}");
        }
        editor.SetCurrentValue(TextBox.TextProperty, "Example");
        AssertEqual(Visibility.Collapsed, hint.Visibility, "Typing hides hint");
        editor.Clear();
        AssertEqual(Visibility.Visible, hint.Visibility, "Clearing restores hint");
        if (panel == "Output")
        {
            viewModel.IsLoading = true;
            AssertEqual(Visibility.Collapsed, hint.Visibility, "Loading replaces result hint");
            viewModel.IsLoading = false;
        }
    }
    window.Close();
}

static void CheckParallelReading()
{
    var pairs = ParagraphPair.Align("a\r\n \r\nb\nx\n\nc", "甲\n\n乙\n行\n\n丙");
    AssertEqual(3, pairs.Length, "Blank lines separate paragraphs");
    AssertEqual("b\nx", pairs[1].Source, "Single line breaks are preserved");
    AssertEqual("乙\n行", pairs[1].Translation, "Copy uses the matching paragraph");
    AssertEqual("02", pairs[1].Label, "Paragraph numbers start at one");
    var whole = ParagraphPair.Align("a\n\nb", "合译一段");
    AssertEqual(1, whole.Length, "Unequal counts fall back to an intact pair");
    AssertEqual("a\n\nb", whole[0].Source, "Fallback preserves every source paragraph");
}

static void PreservesInvalidLayoutFile(string layoutPath)
{
    const string corrupted = "{\"CustomLayouts\": [";
    File.WriteAllText(layoutPath, corrupted);
    var service = new LayoutPresetService(layoutPath);
    AssertEqual(6, service.GetVisibleLayoutPresets().Count, "Built-in layouts remain available");

    try
    {
        service.SetActiveLayout("compact");
    }
    catch (IOException)
    {
        // The unreadable file must be repaired before active layout preferences are saved.
    }

    AssertEqual(corrupted, File.ReadAllText(layoutPath), "Selecting a built-in layout preserves the corrupted file");
}

static void PreservesReadOnlyLayoutAfterFailedSave(string layoutPath)
{
    var service = new LayoutPresetService(layoutPath);
    var saved = service.SaveCustomLayout(CreateCapturedLayout(), "Migrated layout");
    var original = File.ReadAllText(layoutPath);
    File.SetAttributes(layoutPath, FileAttributes.ReadOnly);
    try
    {
        service.RenameCustomLayout(saved.Id, "Changed name");
    }
    catch (IOException)
    {
        // The service reports a recoverable save error to the caller.
    }
    finally
    {
        File.SetAttributes(layoutPath, FileAttributes.Normal);
    }

    AssertEqual(original, File.ReadAllText(layoutPath), "A failed layout write preserves the file");
    AssertEqual("Migrated layout", service.GetActiveLayout()?.Name, "A failed layout write preserves the active preset");
}

static void RestoresMigratedWindowWithinWorkArea()
{
    var workArea = SystemParameters.WorkArea;
    var offScreenLeft = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth + 100;
    var offScreenTop = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight + 100;
    var window = new Window { MinWidth = 720, MinHeight = 500, Left = offScreenLeft, Top = offScreenTop };
    new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
    var config = new AppConfig
    {
        HasWindowPlacement = true,
        WindowWidth = workArea.Width + 200,
        WindowHeight = workArea.Height + 200,
        WindowLeft = offScreenLeft,
        WindowTop = offScreenTop
    };

    WindowStateService.Restore(window, config);

    AssertEqual(true, window.Left >= workArea.Left && window.Left + window.Width <= workArea.Right + 0.01, "Migrated window fits the work area horizontally");
    AssertEqual(true, window.Top >= workArea.Top && window.Top + window.Height <= workArea.Bottom + 0.01, "Migrated window fits the work area vertically");
    window.Close();
}

static void FitsMigrationDialogsWithinWorkArea(string folder)
{
    var service = new ConfigService(Path.Combine(folder, "config.json"), Path.Combine(folder, ".env"));
    var settings = (Window)Activator.CreateInstance(typeof(TranSnowCasement.Views.SettingsWindow),
        BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { service }, null)!;
    var dialogs = new[] { settings };
    var workArea = SystemParameters.WorkArea;

    foreach (var dialog in dialogs)
    {
        try
        {
            var usualWidth = dialog.Width;
            dialog.Left = workArea.Left + 12;
            dialog.Top = workArea.Top + 12;
            dialog.MinHeight = workArea.Height + 64;
            dialog.Height = workArea.Height + 200;

            new System.Windows.Interop.WindowInteropHelper(dialog).EnsureHandle();
            dialog.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));

            AssertEqual(true, dialog.Top >= workArea.Top && dialog.Top + dialog.Height <= workArea.Bottom + 0.01,
                $"{dialog.GetType().Name} keeps the footer within the work area");
            AssertEqual(Math.Min(usualWidth, workArea.Width), dialog.Width, $"{dialog.GetType().Name} keeps its usual width when space allows");

        }
        finally
        {
            dialog.Close();
        }
    }
}

static void ProvidesSixBuiltInLayouts(string layoutPath)
{
    var service = new LayoutPresetService(layoutPath);

    AssertEqual("input-focused", service.BuiltInLayouts[5].Id, "Prism focus layout");
    AssertEqual(6, service.BuiltInLayouts.Count, "Built-in layout count");
    AssertEqual("classic-vertical-history", service.BuiltInLayouts[0].Id, "Default layout id");
    AssertEqual(InputOutputOrientation.Vertical, service.BuiltInLayouts[0].InputOutputOrientation, "Default layout orientation");
    AssertEqual(true, service.BuiltInLayouts[0].HistoryVisible, "Default layout history visibility");
    AssertEqual("compact", service.BuiltInLayouts[4].Id, "Compact layout id");
    AssertEqual(false, service.BuiltInLayouts[4].HistoryVisible, "Compact layout history visibility");
}

static void PreservesLegacyMyLayoutSlot(string layoutPath)
{
    var service = new LayoutPresetService(layoutPath);
    var current = CreateCapturedLayout();

    service.SaveMyLayout(current);
    var reloaded = new LayoutPresetService(layoutPath);

    AssertEqual(1, reloaded.CustomLayouts.Count, "Legacy my layout count");
    AssertEqual("custom-my-layout", reloaded.CustomLayouts[0].Id, "Legacy my layout id");
    AssertEqual("My Layout", reloaded.CustomLayouts[0].Name, "Legacy my layout name");
}

static void SavesMultipleVisibleCustomLayoutsAndPersistsActive(string layoutPath)
{
    var service = new LayoutPresetService(layoutPath);
    var current = CreateCapturedLayout();

    var first = service.SaveCustomLayout(current, "Reading");
    current.InputRatio = 0.25;
    current.OutputRatio = 0.75;
    var second = service.SaveCustomLayout(current, "Review");
    current.InputRatio = 0.6;
    current.OutputRatio = 0.4;
    var third = service.SaveCustomLayout(current, "Drafting");
    current.InputRatio = 0.7;
    current.OutputRatio = 0.3;
    var fourth = service.SaveCustomLayout(current, "Archive");
    var reloaded = new LayoutPresetService(layoutPath);

    AssertEqual(4, reloaded.CustomLayouts.Count, "Saved custom layout count");
    AssertEqual(fourth.Id, reloaded.ActiveLayoutId, "Persisted active custom layout id");
    AssertEqual("Archive", reloaded.CustomLayouts[0].Name, "Newest custom layout first");
    AssertEqual(LayoutPresetService.MaxVisibleCustomLayouts + 6, reloaded.GetVisibleLayoutPresets().Count, "Visible layout count includes limited custom layouts");
    AssertEqual(fourth.Id, reloaded.GetActiveLayout()?.Id, "Active layout reload");

    AssertEqual("Reading", first.Name, "First custom name");
    AssertEqual("Review", second.Name, "Second custom name");
    AssertEqual("Drafting", third.Name, "Third custom name");
}

static void UpdatesRenamesDeletesAndResetsCustomLayouts(string layoutPath)
{
    var service = new LayoutPresetService(layoutPath);
    var current = CreateCapturedLayout();
    var saved = service.SaveCustomLayout(current, "Workbench");

    current.InputRatio = 0.3;
    current.OutputRatio = 0.7;
    AssertEqual(true, service.UpdateCustomLayout(saved.Id, current), "Update active custom layout");
    AssertEqual(0.3, service.CustomLayouts[0].InputRatio, "Updated custom input ratio");

    AssertEqual(true, service.RenameCustomLayout(saved.Id, "Focused"), "Rename custom layout");
    AssertEqual("Focused", service.CustomLayouts[0].Name, "Renamed custom layout");

    AssertEqual(true, service.DeleteCustomLayout(saved.Id), "Delete custom layout");
    AssertEqual(0, service.CustomLayouts.Count, "Custom layout count after delete");
    AssertEqual("classic-vertical-history", service.ActiveLayoutId, "Active layout after delete");

    service.SaveCustomLayout(current, "One");
    service.SaveCustomLayout(current, "Two");
    service.ResetCustomLayouts();
    AssertEqual(0, service.CustomLayouts.Count, "Custom layout count after reset");
    AssertEqual("classic-vertical-history", service.ActiveLayoutId, "Active layout after reset");
}

static void BlocksSecondInstanceAndSignalsPrimary()
{
    var instanceId = $"TranSnowCasement.Tests.{Guid.NewGuid():N}";
    using var primary = new SingleInstanceCoordinator(instanceId);

    AssertEqual(true, primary.TryAcquirePrimaryInstance(), "Primary instance acquisition");

    using var activationReceived = new ManualResetEventSlim(false);
    primary.StartActivationListener(() => activationReceived.Set());

    using var secondary = new SingleInstanceCoordinator(instanceId);
    AssertEqual(false, secondary.TryAcquirePrimaryInstance(), "Secondary instance acquisition");
    AssertEqual(true, secondary.RequestActivation(), "Secondary activation request");

    if (!activationReceived.Wait(TimeSpan.FromSeconds(2)))
    {
        throw new InvalidOperationException("Primary instance did not receive activation request.");
    }
}

static void ReleasesSingleInstanceLockAfterDispose()
{
    var instanceId = $"TranSnowCasement.Tests.{Guid.NewGuid():N}";
    using (var primary = new SingleInstanceCoordinator(instanceId))
    {
        AssertEqual(true, primary.TryAcquirePrimaryInstance(), "Initial instance acquisition");
    }

    using var next = new SingleInstanceCoordinator(instanceId);
    AssertEqual(true, next.TryAcquirePrimaryInstance(), "Instance acquisition after dispose");
}

static void SeedsProvidersFromLegacySettings()
{
    var config = new AppConfig
    {
        OllamaBaseUrl = "http://localhost:11434/v1",
        OllamaModel = "huihui_ai/hunyuan-mt-abliterated:latest",
        SiliconFlowBaseUrl = "https://api.siliconflow.cn/v1",
        SiliconFlowApiKey = "sk-test",
        SiliconFlowModel = "Qwen/Qwen2.5-7B-Instruct",
        SelectedProvider = "SiliconFlow"
    };

    ConfigService.NormalizeProviderSettings(config);

    AssertEqual(4, config.Providers.Count, "Default provider count");
    AssertEqual("Ollama", config.Providers[0].Name, "Ollama provider name");
    AssertEqual("Ollama", config.Providers[0].ProviderType, "Ollama provider type");
    AssertEqual("huihui_ai/hunyuan-mt-abliterated:latest", config.Providers[0].Model, "Ollama seeded model");
    AssertEqual("OpenAICompatible", config.Providers[1].ProviderType, "SiliconFlow provider type");
    AssertEqual("sk-test", config.Providers[1].ApiKey, "SiliconFlow seeded api key");
    AssertEqual("SiliconFlow", config.SelectedProvider, "Selected provider preserved");
}

static void UsesCustomProviderForModelsAndServiceFactory()
{
    var config = new AppConfig
    {
        SelectedProvider = "MyProvider",
        Providers = new List<TranslationProviderConfig>
        {
            new()
            {
                Name = "MyProvider",
                ProviderType = "OpenAICompatible",
                BaseUrl = "https://example.com/v1",
                ApiKey = "sk-custom",
                Model = "custom-model"
            }
        }
    };

    ConfigService.NormalizeProviderSettings(config);
    var models = TranslationServiceFactory.GetConfiguredModels(config);
    var service = TranslationServiceFactory.Create(config, "MyProvider");

    AssertEqual(1, models.Count, "Custom provider model count");
    AssertEqual("custom-model", models[0].Name, "Custom provider model name");
    AssertEqual("MyProvider", models[0].Provider, "Custom provider model provider");
    AssertEqual(typeof(OpenAiCompatibleService), service.GetType(), "Custom provider service type");
}

static void InitializesFromExistingEnv(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var legacyEmptyConfig = ProtectedData.Protect(
        Encoding.UTF8.GetBytes("{}"),
        optionalEntropy: null,
        DataProtectionScope.CurrentUser);
    File.WriteAllText(configPath, Convert.ToBase64String(legacyEmptyConfig));
    File.WriteAllText(envPath, """
DEFAULT_TARGET_LANGUAGE="Japanese"
SELECTED_PROVIDER="Ollama"
TRANSLATION_PROVIDERS=[{"Name":"Ollama","ProviderType":"Ollama","BaseUrl":"http://localhost:11434","ApiKey":"","Model":"json-model"},{"Name":"SiliconFlow","ProviderType":"OpenAICompatible","BaseUrl":"https://api.siliconflow.cn/v1","ApiKey":"json-key","Model":"json-model"}]
OLLAMA_MODEL="env-model"
SILICONFLOW_API_KEY="sk=# env key"
THEME_MODE="Dark"
MYSQL_CONNECTION_STRING="Server=old-db;Port=3306;Database=old;Uid=old;Pwd=old;SslMode=None;"
MYSQL_SERVER="new-db"
MYSQL_PORT="3307"
MYSQL_DATABASE="new-database"
MYSQL_USERNAME="new-user"
MYSQL_PASSWORD="new-password"
""");

    var service = new ConfigService(configPath, envPath);

    AssertEqual("Japanese", service.CurrentConfig.DefaultTargetLanguage, "Existing env initializes language");
    AssertEqual("env-model", service.CurrentConfig.OllamaModel, "Existing env initializes Ollama model");
    AssertEqual("env-model", service.CurrentConfig.SelectedModel, "Existing env initializes selected model");
    AssertEqual("sk=# env key", service.CurrentConfig.SiliconFlowApiKey, "Existing env initializes API key");
    AssertEqual("Dark", service.CurrentConfig.ThemeMode, "Existing env initializes theme");
    AssertEqual(true, File.Exists(configPath), "Existing env creates encrypted local cache");

    var migratedEnvPath = Path.Combine(folder, "migrated.env");
    var migrated = new ConfigService(configPath, migratedEnvPath);
    AssertEqual("Japanese", migrated.CurrentConfig.DefaultTargetLanguage, "Legacy env is migrated into local cache");
    AssertEqual("env-model", migrated.CurrentConfig.OllamaModel, "Migrated local cache retains provider model");
    AssertEqual(true, File.Exists(migratedEnvPath), "Migrated local cache can recreate env");
}

static void CreatesEnvAndLocalConfigWhenMissing(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");

    var service = new ConfigService(configPath, envPath);

    AssertEqual(envPath, service.EnvironmentFilePath, "Explicit env path is retained");
    AssertEqual(true, File.Exists(envPath), "First run creates env file");
    AssertEqual(true, File.Exists(configPath), "First run creates local config");
    var envContent = File.ReadAllText(envPath);
    AssertEqual(true, envContent.Contains("DEFAULT_TARGET_LANGUAGE=\"Chinese\"", StringComparison.Ordinal), "Created env contains defaults");
}

static void SavesMigratedEnvWithoutWriteOwner(string folder)
{
    var directory = Directory.CreateDirectory(folder);
    using var identity = WindowsIdentity.GetCurrent();
    var user = identity.User ?? throw new InvalidOperationException("Test requires a Windows user SID.");
    var directorySecurity = directory.GetAccessControl();
    directorySecurity.AddAccessRule(new FileSystemAccessRule(
        user, FileSystemRights.TakeOwnership, InheritanceFlags.ObjectInherit,
        PropagationFlags.InheritOnly, AccessControlType.Deny));
    directory.SetAccessControl(directorySecurity);

    var envPath = Path.Combine(folder, ".env");
    File.WriteAllText(envPath, "QWEN_API_KEY=\"sk-migrated-test\"\nQWEN_MODEL=\"migrated-model\"\n");
    var envFile = new FileInfo(envPath);
    var envSecurity = envFile.GetAccessControl(AccessControlSections.Access);
    var oldUser = new SecurityIdentifier("S-1-5-21-100-200-300-1001");
    envSecurity.AddAccessRule(new FileSystemAccessRule(oldUser, FileSystemRights.Read, AccessControlType.Allow));
    envFile.SetAccessControl(envSecurity);
    var configPath = Path.Combine(folder, "config.json");
    // Additional entropy simulates a DPAPI cache this installation cannot decrypt.
    var unreadableCache = ProtectedData.Protect(
        Encoding.UTF8.GetBytes("{\"ThemeMode\":\"Light\"}"),
        Encoding.UTF8.GetBytes("other-installation"), DataProtectionScope.CurrentUser);
    File.WriteAllText(configPath, Convert.ToBase64String(unreadableCache));

    var service = new ConfigService(configPath, envPath);
    AssertEqual("sk-migrated-test", service.CurrentConfig.QwenApiKey, "Migrated env supplies the key with an unreadable local cache");
    service.CurrentConfig.ThemeMode = "Dark";
    AssertEqual(true, service.TrySaveConfig(out var error), $"Migrated config save without WRITE_OWNER failed: {error}");

    var reloaded = new ConfigService(configPath, envPath);
    AssertEqual("Dark", reloaded.CurrentConfig.ThemeMode, "Updated settings survive reloading the replaced env");
    AssertEqual("sk-migrated-test", reloaded.CurrentConfig.QwenApiKey, "Migrated key survives saving");
    AssertEqual("migrated-model", reloaded.CurrentConfig.QwenModel, "Migrated provider model survives saving");
    foreach (var path in new[] { envPath, configPath })
    {
        var security = new FileInfo(path).GetAccessControl();
        AssertEqual(true, security.AreAccessRulesProtected, "Saved config does not inherit directory permissions");
        var rules = security.GetAccessRules(true, true, typeof(SecurityIdentifier)).OfType<FileSystemAccessRule>().ToArray();
        AssertEqual(1, rules.Length, "Saved config grants access only to the current user");
        AssertEqual(user, rules[0].IdentityReference, "Saved config permission belongs to the current user");
        AssertEqual(AccessControlType.Allow, rules[0].AccessControlType, "Saved config allows the current user access");
    }
}

static void SavesAllSettingsToLocalCacheAndEnv(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(configPath, envPath);
    ApplyAllSettingsFixture(service.CurrentConfig);

    AssertEqual(true, service.TrySaveConfig(out var error), $"Save all settings failed: {error}");
    AssertEqual(true, File.Exists(configPath), "Local encrypted config created");
    AssertEqual(true, File.Exists(envPath), "Env file created");
    AssertEqual(false, File.ReadAllText(envPath).Contains("MYSQL_CONNECTION_STRING", StringComparison.Ordinal), "Env avoids duplicate MySQL connection string");
    var localContent = File.ReadAllText(configPath);
    AssertEqual(false, localContent.Contains("sk-saved-silicon", StringComparison.Ordinal), "Local config does not expose API keys");
    AssertEqual(false, localContent.TrimStart().StartsWith("{", StringComparison.Ordinal), "Local config remains encrypted");

    var reloaded = new ConfigService(configPath, envPath);
    AssertAllSettingsFixture(reloaded.CurrentConfig);
}

static void LoadsEnvOverLocalCache(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(configPath, envPath);
    service.CurrentConfig.DefaultTargetLanguage = "German";
    service.CurrentConfig.ThemeMode = "Light";
    AssertEqual(true, service.TrySaveConfig(out var firstError), $"Initial dual save failed: {firstError}");

    File.WriteAllText(envPath, """
DEFAULT_TARGET_LANGUAGE="Japanese"
THEME_MODE="Dark"
""");
    var reloaded = new ConfigService(configPath, envPath);

    AssertEqual("Japanese", reloaded.CurrentConfig.DefaultTargetLanguage, "Env overrides local language");
    AssertEqual("Dark", reloaded.CurrentConfig.ThemeMode, "Env overrides local theme");

    var recreatedEnvPath = Path.Combine(folder, "recreated.env");
    var localReload = new ConfigService(configPath, recreatedEnvPath);
    AssertEqual("Japanese", localReload.CurrentConfig.DefaultTargetLanguage, "Env values are synchronized to local cache");
    AssertEqual(true, File.Exists(recreatedEnvPath), "Missing env is recreated from local cache");
}

static void RoundTripsSpecialEnvCharacters(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(configPath, envPath);
    File.AppendAllText(envPath, "CUSTOM_SETTING=\"keep # = value\"\n");
    service.LoadConfig();
    const string keyword = " 中文 leading # = \\\"quoted\\\" \\\\ path\r\nnext\tline ";
    const string providerFilter = "provider#name=value";
    service.CurrentConfig.HistoryKeyword = keyword;
    service.CurrentConfig.HistoryProviderFilter = providerFilter;

    AssertEqual(true, service.TrySaveConfig(out var error), $"Special env value save failed: {error}");
    var envContent = File.ReadAllText(envPath);
    AssertEqual(true, envContent.Contains("\\\\", StringComparison.Ordinal), "Env escapes backslashes");
    AssertEqual(true, envContent.Contains("\\\"", StringComparison.Ordinal), "Env escapes quotes");
    AssertEqual(true, envContent.Contains("\\r\\n", StringComparison.Ordinal), "Env escapes newlines");
    AssertEqual(true, envContent.Contains("CUSTOM_SETTING=\"keep # = value\"", StringComparison.Ordinal), "Env preserves unknown keys");

    var reloaded = new ConfigService(configPath, envPath);
    AssertEqual(keyword, reloaded.CurrentConfig.HistoryKeyword, "Special env keyword roundtrip");
    AssertEqual(providerFilter, reloaded.CurrentConfig.HistoryProviderFilter, "Hash and equals roundtrip");
}

static void ReportsEnvSaveFailure(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, "env-is-a-directory");
    Directory.CreateDirectory(envPath);

    var service = new ConfigService(configPath, envPath);
    var result = service.TrySaveConfig(out var error);

    AssertEqual(false, result, "Invalid env target reports save failure");
    AssertEqual(true, error.StartsWith("保存 .env 失败：", StringComparison.Ordinal), "Env save failure identifies stage");
    AssertEqual(error, service.LastError, "Env save failure is retained by config service");
    AssertEqual(false, File.Exists(configPath), "Local config is not committed when authoritative env save fails");
}

static void RejectsMalformedEnvWithoutOverwritingLocal(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(configPath, envPath);
    service.CurrentConfig.DefaultTargetLanguage = "German";
    AssertEqual(true, service.TrySaveConfig(out var saveError), $"Malformed env setup save failed: {saveError}");

    File.WriteAllText(envPath, "DEFAULT_TARGET_LANGUAGE=\"Japanese\"\nWINDOW_WIDTH=\"not-a-number\"\n");
    var reloaded = new ConfigService(configPath, envPath);

    AssertEqual("German", reloaded.CurrentConfig.DefaultTargetLanguage, "Malformed env does not partially overwrite local config");
    AssertEqual(true, reloaded.LastError.Contains("WINDOW_WIDTH", StringComparison.Ordinal), "Malformed env reports the invalid key");
}

static void ReportsLocalCacheFailureAfterEnvCommit(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config-is-a-directory");
    var envPath = Path.Combine(folder, ".env");
    Directory.CreateDirectory(configPath);
    var service = new ConfigService(configPath, envPath);
    service.CurrentConfig.ThemeMode = "Dark";

    var result = service.TrySaveConfig(out var error);

    AssertEqual(false, result, "Invalid local target reports partial save failure");
    AssertEqual(true, error.StartsWith(".env 已保存，但写入本机配置失败：", StringComparison.Ordinal), "Local save failure identifies partial commit");
    var reloaded = new ConfigService(Path.Combine(folder, "valid-config.json"), envPath);
    AssertEqual("Dark", reloaded.CurrentConfig.ThemeMode, "Env remains authoritative after local cache failure");
}

static void ProtectsInvalidAndExternallyEditedEnv(string folder)
{
    Directory.CreateDirectory(folder);
    var cachePath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(cachePath, envPath);
    var cacheBefore = File.ReadAllText(cachePath);
    using (var locked = File.Open(envPath, FileMode.Open, FileAccess.Read, FileShare.None))
    {
        service.LoadConfig();
        AssertEqual(true, service.EnvironmentReadError.Length != 0, "Unreadable env is not treated as missing");
        AssertEqual(false, service.TrySaveConfig(out _), "Unreadable env cannot be overwritten");
    }

    const string invalidCards = "TRANSLATION_PROVIDERS=[null]\n";
    File.WriteAllText(envPath, invalidCards);
    service.LoadConfig();
    AssertEqual(true, service.EnvironmentReadError.Contains("TRANSLATION_PROVIDERS", StringComparison.Ordinal), "Null provider is treated as an invalid migrated record");
    service.SaveConfig();
    AssertEqual(invalidCards, File.ReadAllText(envPath), "Null providers cannot overwrite the source env");

    const string invalidAddress = "OLLAMA_BASE_URL=invalid-address\n";
    File.WriteAllText(envPath, invalidAddress);
    service.LoadConfig();
    AssertEqual(true, service.EnvironmentReadError.Contains("Ollama", StringComparison.Ordinal), "Invalid provider URL is detected before starting its client");
    service.SaveConfig();
    AssertEqual(invalidAddress, File.ReadAllText(envPath), "Invalid provider URL is retained for correction");

    const string invalidEnv = "DEFAULT_TARGET_LANGUAGE=Japanese\nHOTKEY_ENABLED=invalid\n";
    File.WriteAllText(envPath, invalidEnv);

    service.LoadConfig();
    AssertEqual(true, service.LastError.Contains("HOTKEY_ENABLED", StringComparison.Ordinal), "Invalid env identifies the field");
    service.CurrentConfig.ThemeMode = "Dark";
    AssertEqual(false, service.TrySaveConfig(out _), "Explicit save is blocked after a failed reload");
    service.SaveConfig();
    AssertEqual(invalidEnv, File.ReadAllText(envPath), "Automatic save cannot overwrite an invalid env");
    AssertEqual(cacheBefore, File.ReadAllText(cachePath), "Invalid env neither replaces nor refreshes the cache");

    const string repairedEnv = "DEFAULT_TARGET_LANGUAGE=Japanese\nCUSTOM_SETTING=kept\n";
    File.WriteAllText(envPath, repairedEnv);
    service.LoadConfig();
    AssertEqual("Japanese", service.CurrentConfig.DefaultTargetLanguage, "A repaired env is loaded after retry");

    var outsideEdit = repairedEnv.Replace("Japanese", "German", StringComparison.Ordinal);
    File.WriteAllText(envPath, outsideEdit);
    AssertEqual(false, service.TrySaveConfig(out _), "An external edit requires a reload before saving");
    AssertEqual(outsideEdit, File.ReadAllText(envPath), "The external edit remains untouched");

    service.LoadConfig();
    service.CurrentConfig.ThemeMode = "Dark";
    AssertEqual(true, service.TrySaveConfig(out var error), $"Reloaded env can be saved: {error}");
    AssertEqual(true, File.ReadAllText(envPath).Contains("CUSTOM_SETTING=\"kept\"", StringComparison.Ordinal), "Saving preserves unknown settings");
    AssertEqual("German", new ConfigService(cachePath, envPath).CurrentConfig.DefaultTargetLanguage, "Saved config incorporates the external edit");

    service.LoadConfig();

    File.Delete(envPath);
    service.SaveConfig();
    service.LoadConfig();
    AssertEqual(false, File.Exists(envPath), "An env removed after the last successful load is not recreated from cache");
}

static void IsolatesMigratedProviderCredentials(string folder)
{
    Directory.CreateDirectory(folder);
    var cachePath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(cachePath, envPath);
    service.CurrentConfig.Providers.First(provider => provider.Name == "Qwen").ApiKey = "old-cache-key";
    AssertEqual(true, service.TrySaveConfig(out _), "Fixture destination cache was saved");

    File.WriteAllText(envPath, "QWEN_BASE_URL=https://new.example.test/v1\n");
    service.LoadConfig();
    AssertEqual(string.Empty, service.CurrentConfig.Providers.First(provider => provider.Name == "Qwen").ApiKey, "Migrated env does not inherit destination key");

    const string sourceProvider = "TRANSLATION_PROVIDERS=[{\"Name\":\"Qwen\",\"ProviderType\":\"OpenAICompatible\",\"BaseUrl\":\"https://source.example.test/v1\",\"ApiKey\":\"source-key\",\"Model\":\"qwen-plus\"}]\n";
    var conflictingQwen = sourceProvider + "QWEN_BASE_URL=https://new.example.test/v1\n";
    File.WriteAllText(envPath, conflictingQwen);
    service.LoadConfig();
    AssertEqual(true, service.EnvironmentReadError.Contains("QWEN_BASE_URL", StringComparison.Ordinal), "Changing origin without an explicit key reports a conflict");
    service.SaveConfig();
    AssertEqual(conflictingQwen, File.ReadAllText(envPath), "Recovery preserves the original key until its replacement is explicit");

    File.WriteAllText(envPath, sourceProvider + "QWEN_BASE_URL=https://source.example.test/another\n");
    service.LoadConfig();
    AssertEqual("source-key", service.CurrentConfig.Providers[0].ApiKey, "Paths on the same origin retain the source key");

    File.WriteAllText(envPath, sourceProvider + "QWEN_BASE_URL=https://new.example.test/v1\nQWEN_API_KEY=explicit-key\n");
    service.LoadConfig();
    AssertEqual("explicit-key", service.CurrentConfig.Providers[0].ApiKey, "An explicit migrated key is retained on the new origin");

    var customOllama = sourceProvider.Replace("\"Qwen\"", "\"Ollama\"", StringComparison.Ordinal);
    var conflictingOllama = customOllama + "OLLAMA_BASE_URL=https://new.example.test/v1\n";
    File.WriteAllText(envPath, conflictingOllama);
    service.LoadConfig();
    AssertEqual(true, service.EnvironmentReadError.Contains("OLLAMA_BASE_URL", StringComparison.Ordinal), "A legacy Ollama URL override cannot forward a renamed card's key");
    service.SaveConfig();
    AssertEqual(conflictingOllama, File.ReadAllText(envPath), "The renamed card's source configuration stays intact");
}

// The old override assertion encoded the single-provider bug: the global pointer
// must follow its provider card, never overwrite it with another provider's model.
static void SelectedModelPointerDoesNotOverwriteProviderModels()
{
    var config = new AppConfig
    {
        SelectedProvider = "Ollama",
        SelectedModel = "huihui_ai/hunyuan-mt-abliterated:latest",
        Providers = new List<TranslationProviderConfig>
        {
            new()
            {
                Name = "Ollama",
                ProviderType = TranslationProviderTypes.Ollama,
                BaseUrl = "http://localhost:11434",
                Model = "llama3"
            }
        }
    };

    ConfigService.NormalizeProviderSettings(config);
    var models = TranslationServiceFactory.GetConfiguredModels(config);

    AssertEqual("llama3", config.Providers[0].Model, "Selected provider card remains authoritative");
    AssertEqual("llama3", config.OllamaModel, "Legacy Ollama model follows card");
    AssertEqual("llama3", config.SelectedModel, "Selection pointer follows selected provider");
    AssertEqual("llama3", models[0].Name, "Configured model follows card");
}

static void RejectsDuplicateProvidersWithoutDroppingCards()
{
    var config = new AppConfig
    {
        Providers = new List<TranslationProviderConfig>
        {
            new() { Name = "Custom", Model = "first-model", ApiKey = "first-key" },
            new() { Name = " custom ", Model = "second-model", ApiKey = "second-key" }
        }
    };
    var before = JsonSerializer.Serialize(config.Providers);
    try
    {
        ConfigService.NormalizeProviderSettings(config);
        throw new InvalidOperationException("Duplicate provider names were accepted.");
    }
    catch (InvalidDataException ex)
    {
        AssertEqual(true, ex.Message.Contains("Custom", StringComparison.OrdinalIgnoreCase), "Duplicate error identifies name");
        AssertEqual(true, ex.Message.Contains("改名", StringComparison.Ordinal), "Duplicate error asks for rename");
    }
    AssertEqual(before, JsonSerializer.Serialize(config.Providers), "Rejected normalization preserves every provider field");
}

static void RejectsDuplicateProvidersFromEnvAndCache(string folder)
{
    Directory.CreateDirectory(folder);
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var duplicateConfig = new AppConfig
    {
        Providers = new List<TranslationProviderConfig>
        {
            new() { Name = "Repeated", Model = "one", ApiKey = "key-one" },
            new() { Name = "repeated", Model = "two", ApiKey = "key-two" }
        }
    };
    var envContent = "TRANSLATION_PROVIDERS=" + JsonSerializer.Serialize(duplicateConfig.Providers) + "\n";
    File.WriteAllText(envPath, envContent);
    var rejected = new ConfigService(configPath, envPath);
    AssertEqual(true, rejected.EnvironmentReadError.Contains("改名", StringComparison.Ordinal), "Rejected env load explains resolution");
    AssertEqual(false, rejected.TrySaveConfig(out _), "Duplicate env blocks saves until repaired");
    AssertEqual(envContent, File.ReadAllText(envPath), "Rejected env remains byte-for-byte intact");
    AssertEqual(false, File.Exists(configPath), "Conflicting env is not cached");

    File.Delete(envPath);
    var cacheContent = JsonSerializer.Serialize(duplicateConfig);
    File.WriteAllText(configPath, cacheContent);
    AssertLoadRejected();
    AssertEqual(cacheContent, File.ReadAllText(configPath), "Rejected local config remains intact");
    AssertEqual(false, File.Exists(envPath), "Conflicting local config does not overwrite env");

    File.WriteAllText(envPath, "TRANSLATION_PROVIDERS=[{\"Name\":\"Authority\",\"Model\":\"env-model\"}]\nSELECTED_PROVIDER=\"Authority\"\n");
    var authoritative = new ConfigService(configPath, envPath);
    AssertEqual("Authority", authoritative.CurrentConfig.SelectedProvider, "Valid authoritative env replaces a conflicting cache");
    AssertEqual("env-model", authoritative.CurrentConfig.SelectedModel, "Valid authoritative env retains its model");

    void AssertLoadRejected()
    {
        try
        {
            _ = new ConfigService(configPath, envPath);
            throw new InvalidOperationException("Duplicate configuration did not block loading.");
        }
        catch (InvalidDataException ex)
        {
            AssertEqual(true, ex.Message.Contains("改名", StringComparison.Ordinal), "Rejected load explains resolution");
        }
    }
}

static void RejectsDuplicateProviderSaveWithoutChangingFiles(string folder)
{
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(configPath, envPath);
    var envBefore = File.ReadAllText(envPath);
    var cacheBefore = File.ReadAllText(configPath);
    service.CurrentConfig.Providers.Add(new TranslationProviderConfig { Name = " ollama ", Model = "foreign-model" });
    AssertEqual(false, service.TrySaveConfig(out var error), "Duplicate save reports failure");
    AssertEqual(true, error.Contains("改名", StringComparison.Ordinal), "Duplicate save explains rename requirement");
    AssertEqual(error, service.LastError, "Duplicate save retains error");
    AssertEqual(envBefore, File.ReadAllText(envPath), "Duplicate save leaves env unchanged");
    AssertEqual(cacheBefore, File.ReadAllText(configPath), "Duplicate save leaves cache unchanged");
    AssertEqual(5, service.CurrentConfig.Providers.Count, "Duplicate save retains cards for correction");
}

static void PreservesNormalProviderFields()
{
    var config = new AppConfig();
    ApplyAllSettingsFixture(config);
    var before = JsonSerializer.Serialize(config.Providers);
    ConfigService.NormalizeProviderSettings(config);
    AssertEqual(before, JsonSerializer.Serialize(config.Providers), "Valid provider order and every field remain unchanged");
    AssertEqual("Ollama", config.SelectedProvider, "Valid selected provider remains unchanged");
    AssertEqual("huihui_ai/hunyuan-mt-abliterated:latest", config.SelectedModel, "Valid selected model remains unchanged");
}

static void CrossProviderSelectionsRemainPaired(string folder)
{
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(configPath, envPath);
    ApplyAllSettingsFixture(service.CurrentConfig);
    service.CurrentConfig.Providers.Add(new TranslationProviderConfig
    {
        Name = "SecondLocal",
        ProviderType = TranslationProviderTypes.Ollama,
        BaseUrl = "http://localhost:11435",
        Model = "second-local-model"
    });
    var originalProviders = JsonSerializer.Serialize(service.CurrentConfig.Providers);
    var providers = service.CurrentConfig.Providers.ToArray();
    foreach (var from in providers)
    {
        foreach (var to in providers)
        {
            // Simulate a stale global model while the selected provider changes;
            // normalization must repair the pointer without changing either card.
            service.CurrentConfig.SelectedProvider = to.Name;
            service.CurrentConfig.SelectedModel = from.Model;
            AssertEqual(true, service.TrySaveConfig(out var error), $"Cross-provider save failed: {error}");
            AssertEqual(to.Model, service.CurrentConfig.SelectedModel, "Current selection pair is consistent");
            AssertEqual(originalProviders, JsonSerializer.Serialize(service.CurrentConfig.Providers), "All six provider cards remain unchanged");
            var env = File.ReadAllText(envPath);
            AssertEqual(true, env.Contains($"SELECTED_PROVIDER=\"{to.Name}\"", StringComparison.Ordinal), "Env persists paired provider");
            AssertEqual(true, env.Contains($"SELECTED_MODEL=\"{to.Model}\"", StringComparison.Ordinal), "Env persists paired model");
            var reloaded = new ConfigService(configPath, envPath);
            AssertEqual(to.Name, reloaded.CurrentConfig.SelectedProvider, "Reload preserves selected provider");
            AssertEqual(to.Model, reloaded.CurrentConfig.SelectedModel, "Reload preserves selected model");
            AssertEqual(originalProviders, JsonSerializer.Serialize(reloaded.CurrentConfig.Providers), "Reload preserves all six provider cards");
        }
    }
}

static void ModelOptionEventsPreserveProviderCards(string folder)
{
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(configPath, envPath);
    ApplyAllSettingsFixture(service.CurrentConfig);
    service.CurrentConfig.Providers.Add(new TranslationProviderConfig
    {
        Name = "SecondLocal", ProviderType = TranslationProviderTypes.Ollama,
        BaseUrl = "http://localhost:11435", Model = "second-local-model"
    });
    AssertEqual(true, service.TrySaveConfig(out var error), $"Selection event setup failed: {error}");
    var vm = CreateSelectionViewModel(service);
    var before = JsonSerializer.Serialize(service.CurrentConfig.Providers);
    var options = vm.AvailableModels.ToArray();
    foreach (var from in options)
    {
        vm.SelectedModelOption = from;
        foreach (var to in options)
        {
            vm.SelectedModelOption = to;
            AssertEqual(to.Provider, vm.CurrentProviderName, "Option setter selects its provider");
            AssertEqual(to.Name, vm.SelectedModel, "Option setter selects its model");
            AssertEqual(before, JsonSerializer.Serialize(service.CurrentConfig.Providers), "Option event chain preserves all six cards");
            AssertSelectionPersisted(service, envPath, to.Provider, to.Name);
            vm.SelectedModelOption = from;
        }
    }

    // Identical names on different providers must still switch the provider.
    service.CurrentConfig.Providers[1].Model = service.CurrentConfig.Providers[0].Model;
    vm = CreateSelectionViewModel(service);
    var sharedOptions = vm.AvailableModels.Take(2).ToArray();
    vm.SelectedModelOption = sharedOptions[0];
    vm.SelectedModelOption = sharedOptions[1];
    AssertEqual(sharedOptions[1].Provider, vm.CurrentProviderName, "Shared model name does not prevent provider switch");
    AssertSelectionPersisted(service, envPath, sharedOptions[1].Provider, sharedOptions[1].Name);

    // Typing an existing foreign provider's model stays on the current provider
    // and edits that card alone, rather than choosing the first name match.
    var selectedProvider = vm.CurrentProviderName;
    var foreignModel = service.CurrentConfig.Providers[2].Model;
    var unchanged = service.CurrentConfig.Providers
        .Where(p => p.Name != selectedProvider)
        .ToDictionary(p => p.Name, p => JsonSerializer.Serialize(p));
    vm.SelectedModel = foreignModel;
    AssertEqual(selectedProvider, vm.CurrentProviderName, "Typed foreign model keeps current provider");
    AssertEqual(selectedProvider, vm.SelectedModelOption.Provider, "Typed foreign model option belongs to current provider");
    AssertEqual(foreignModel, FindProvider(service.CurrentConfig, selectedProvider).Model, "Typed model edits current card");
    foreach (var provider in service.CurrentConfig.Providers.Where(p => p.Name != selectedProvider))
    {
        AssertEqual(unchanged[provider.Name], JsonSerializer.Serialize(provider), "Typing never changes a foreign card");
    }
    AssertSelectionPersisted(service, envPath, selectedProvider, foreignModel);

    // A history option can outlive its provider. Reject it without changing the
    // current pair, provider cards, or durable configuration.
    var selectedOption = vm.SelectedModelOption;
    var configBeforeInvalidOption = JsonSerializer.Serialize(service.CurrentConfig);
    var envBeforeInvalidOption = File.ReadAllText(envPath);
    vm.SelectedModelOption = new ModelOption { Provider = "RemovedProvider", Name = "orphan-model" };
    AssertEqual(selectedProvider, vm.CurrentProviderName, "Missing provider option preserves current provider");
    AssertEqual(foreignModel, vm.SelectedModel, "Missing provider option preserves current model");
    AssertEqual(selectedOption, vm.SelectedModelOption, "Missing provider option restores previous selection");
    AssertEqual(configBeforeInvalidOption, JsonSerializer.Serialize(service.CurrentConfig), "Missing provider option preserves every config and card field");
    AssertEqual(envBeforeInvalidOption, File.ReadAllText(envPath), "Missing provider option leaves env unchanged");
}

static void CleansTranslationReasoningWrappersWithoutChangingContent()
{
    const string source = "Translate this sentence.";
    const string orphan = "Okay, the user wants a translation.\r\n\r\nWait, choose a single term.\r\n</think>\r\n\r\nPaper";
    AssertEqual("Paper", TranslationOutputCleaner.Clean(orphan, "论文"), "Missing reasoning opener before multiple paragraphs");
    AssertEqual("Paper", TranslationOutputCleaner.Clean("notes</THINK>Paper", "论文"), "Adjacent mixed case closing tag");
    AssertEqual("", TranslationOutputCleaner.Clean("notes\n</think>\n", "论文"), "Reasoning without translation");
    AssertEqual("A\nB", TranslationOutputCleaner.Clean("notes</analysis>\nA\nB", "论文"), "Keep multiline final answer");
    AssertEqual("text</think>literal", TranslationOutputCleaner.Clean("text</think>literal", "文</think>字"), "Source XML remains literal");
    AssertEqual("这是译文。", TranslationOutputCleaner.Clean("</think>\r\n\r\n这是译文。", source), "Screenshot orphan closing think marker is removed");
    AssertEqual("这是译文。", TranslationOutputCleaner.Clean("<think>Choose the natural wording.</think>\n这是译文。", source), "Complete thinking block is removed");
    AssertEqual("第一行译文。\n第二行译文。", TranslationOutputCleaner.Clean("<think>\r\nFirst internal step.\r\nSecond internal step.\r\n</think>\r\n第一行译文。\n第二行译文。", source), "Multiline reasoning is removed while translation line breaks remain");
    AssertEqual("这是译文。", TranslationOutputCleaner.Clean("<analysis>Internal analysis.</analysis>\n<reasoning>Internal reasoning.</reasoning>\n这是译文。", source), "Consecutive dedicated reasoning wrappers are removed");
    AssertEqual("这是译文。", TranslationOutputCleaner.Clean("<|im_start|>assistant\n<think>Internal reasoning.</think>\n这是译文。<|im_end|>", source), "Model chat boundary tokens do not wrap the translation");
    AssertEqual(string.Empty, TranslationOutputCleaner.Clean("<think>Unfinished private reasoning", source), "Unclosed thinking is not exposed as translation");
    AssertEqual(string.Empty, TranslationOutputCleaner.Clean("<analysis>Unfinished private analysis", source), "Unclosed analysis is not exposed as translation");
    AssertEqual(string.Empty, TranslationOutputCleaner.Clean("<think>Only private reasoning.</think>", source), "Thinking-only response has no translation");
    AssertEqual(string.Empty, TranslationOutputCleaner.Clean(null, source), "Missing output has no translation");
    AssertEqual("这是译文。", TranslationOutputCleaner.Clean("\uFEFF  <THINK>Private reasoning.</THINK>\r\n这是译文。", source), "BOM and casing do not prevent removing a reasoning wrapper");
    AssertEqual("这是译文。", TranslationOutputCleaner.Clean("<think>Outer step.<think>Nested step.</think>Final internal step.</think>\n这是译文。", source), "Nested leading reasoning blocks are removed completely");

    var normalOutputs = new[]
    {
        "这是一段正常译文。",
        "第一段译文。\n\n第二段译文。",
        "当 $x < y$ 且 $y > 0$ 时，公式为 $f(x)=x^2$。",
        "<p>若 a < b，则 <strong>成立</strong>。</p>",
        "# 标题\n\n- **重点**\n- [链接](https://example.com)\n\n```html\n<p>译文</p>\n```",
        "这里的内联代码是 `<think>literal</think>`，应保留。",
        "  这是一段保留首尾空白的译文。\r\n\t",
        "\r\n    return x < y;\r\n    // 保留代码缩进\r\n"
    };
    foreach (var output in normalOutputs)
    {
        AssertEqual(output, TranslationOutputCleaner.Clean(output, source), "Normal text, formulas, HTML, code, and Markdown remain intact");
    }

    foreach (var tag in new[] { "think", "analysis", "reasoning" })
    {
        var taggedSource = $"<{tag}>Literal source XML.</{tag}>";
        var taggedTranslation = $"<{tag}>源文 XML 的译文。</{tag}>";
        AssertEqual(taggedTranslation, TranslationOutputCleaner.Clean(taggedTranslation, taggedSource), "A reasoning-like tag present in the source retains its meaning");
    }
    AssertEqual("</think>是关闭标记。", TranslationOutputCleaner.Clean("</think>是关闭标记。", "</think> is a closing tag."), "A source closing marker is preserved as content");
    AssertEqual("<think>文本</think>", TranslationOutputCleaner.Clean("<think>文本</think>", "The inline code is `<think>text</think>`."), "Thinking-like tags mentioned in source code are preserved");
    AssertEqual("<think> 是 XML 元素的开始标签。", TranslationOutputCleaner.Clean("<think> 是 XML 元素的开始标签。", "The literal \"<think>\" starts an XML element."), "An unclosed tag quoted in the source is literal content");
    const string sourceToken = "The exact token is <|im_end|>.";
    const string translatedToken = "这个确切的标记是 <|im_end|>。";
    AssertEqual(translatedToken, TranslationOutputCleaner.Clean(translatedToken, sourceToken), "A special token explicitly present in the source is preserved");

    foreach (var output in normalOutputs.Concat(new[]
    {
        "</think>\n这是译文。", "<think>Outer<think>Inner</think>End</think>\n这是译文。",
        "<|im_start|>assistant\n<analysis>Reasoning</analysis>\n这是译文。<|im_end|>", "<think>Unfinished"
    }))
    {
        var cleaned = TranslationOutputCleaner.Clean(output, source);
        AssertEqual(cleaned, TranslationOutputCleaner.Clean(cleaned, source), "Cleaning translation output is idempotent");
    }
}

static void AssertChatRequest(JsonElement payload, bool stream)
{
    var fields = payload.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal);
    AssertEqual("messages,model,stream", string.Join(",", fields),
        "Compatible models must use their own sampling defaults, including temperature");
    AssertEqual(stream, payload.GetProperty("stream").GetBoolean(), "Chat request uses the requested response mode");
}

static async Task TranslationServicesCleanOutputsAndPreserveRequests()
{
    const string source = "# Source\n\n<p>If a < b, keep **format**.</p>\n```csharp\nreturn x > 0;\n```";
    foreach (var openAi in new[] { false, true })
    {
        await VerifyResponse(openAi, MakeResponse(openAi, "</think>\r\n訳文です。"), "訳文です。", source);
        await VerifyResponse(openAi, MakeResponse(openAi, "notes about wording\n</think>\nPaper"), "Paper", "论文");
        await VerifyResponse(openAi, MakeResponse(openAi, "<think>Unfinished private reasoning"), null, source);
        await VerifyResponse(openAi, MakeResponse(openAi, "  \r\n"), null, source);
        await VerifyResponse(openAi, openAi ? "{\"choices\":[]}" : "{}", null, source);
        const string formattedTranslation = "  # 見出し\n\n    return x < y;\n\n<p>**書式**</p>\n";
        await VerifyResponse(openAi, MakeResponse(openAi, formattedTranslation), formattedTranslation, source);
        const string taggedTranslation = "<think> は引用されたタグです。";
        await VerifyResponse(openAi, MakeResponse(openAi, taggedTranslation), taggedTranslation, "The literal \"<think>\" is a quoted tag.");
    }

    static string MakeResponse(bool openAi, string output) => openAi
        ? JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = output } } } })
        : JsonSerializer.Serialize(new { response = output });

    static async Task VerifyResponse(bool openAi, string responseJson, string? expectedTranslation, string sourceText)
    {
        ITranslationService service = openAi
            ? new OpenAiCompatibleService("https://translation.invalid/tenant/v1/chat/completions?version=1", "test-key")
            : new OllamaService("https://translation.invalid");
        using var handler = new StubTranslationHttpHandler(responseJson);
        using var client = new HttpClient(handler) { BaseAddress = new Uri("https://translation.invalid/v1/") };
        var field = service.GetType().GetField("_httpClient", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Translation HTTP client test seam was not found.");
        ((HttpClient?)field.GetValue(service))?.Dispose();
        field.SetValue(service, client);
        const string model = "custom/model:v3-long-name";
        const string targetLanguage = "Japanese";
        var request = new TranslationRequest
        {
            SourceText = sourceText, TargetLanguage = targetLanguage, Model = model, Provider = "MockProvider"
        };
        var result = await service.TranslateAsync(request);
        var label = openAi ? "OpenAI-compatible" : "Ollama";
        AssertEqual(1, handler.RequestBodies.Count, $"{label} performs exactly one mocked request");
        AssertEqual(sourceText, request.SourceText, $"{label} preserves source request");
        AssertEqual(targetLanguage, request.TargetLanguage, $"{label} preserves target language request");
        AssertEqual(model, request.Model, $"{label} preserves model request");
        using var document = JsonDocument.Parse(handler.RequestBodies[0]);
        var payload = document.RootElement;
        AssertEqual(model, payload.GetProperty("model").GetString(), $"{label} sends selected model unchanged");
        string instructions;
        string userPrompt;
        if (openAi)
        {
            AssertChatRequest(payload, stream: false);
            AssertEqual("https://translation.invalid/tenant/v1/chat/completions?version=1", handler.RequestUri,
                "Full chat endpoint and query are preserved");
            AssertEqual("Bearer test-key", handler.Authorization, "Translation sends the configured credential");
            var messages = payload.GetProperty("messages");
            AssertEqual("system", messages[0].GetProperty("role").GetString(), "OpenAI uses system instructions");
            AssertEqual("user", messages[1].GetProperty("role").GetString(), "OpenAI sends source as user content");
            instructions = messages[0].GetProperty("content").GetString()!;
            userPrompt = messages[1].GetProperty("content").GetString()!;
        }
        else
        {
            AssertEqual(false, payload.GetProperty("stream").GetBoolean(), "Ollama uses a complete response");
            AssertEqual(false, payload.GetProperty("think").GetBoolean(), "Ollama requests direct translation");
            userPrompt = payload.GetProperty("prompt").GetString()!;
            instructions = userPrompt[..^sourceText.Length];
        }
        AssertEqual(true, userPrompt.EndsWith(sourceText, StringComparison.Ordinal), $"{label} sends exact source formatting");
        AssertEqual(true, userPrompt.Contains(targetLanguage, StringComparison.Ordinal), $"{label} sends selected target language");
        AssertEqual(true, instructions.Contains("only the translation", StringComparison.OrdinalIgnoreCase), $"{label} asks for translation only");
        AssertEqual(true, instructions.Contains("Do not output", StringComparison.OrdinalIgnoreCase)
            && instructions.Contains("reasoning", StringComparison.OrdinalIgnoreCase), $"{label} excludes reasoning from output");
        foreach (var format in new[] { "Preserve", "Markdown", "HTML", "code", "mathematical" })
        {
            AssertEqual(true, instructions.Contains(format, StringComparison.OrdinalIgnoreCase), $"{label} prompt preserves {format}");
        }
        if (expectedTranslation != null)
        {
            AssertEqual(true, result.IsSuccess, $"{label} valid translation succeeds: {result.Error}");
            AssertEqual(expectedTranslation, result.TranslatedText, $"{label} returns clean translation without damaging formatting");
        }
        else
        {
            AssertEqual(false, result.IsSuccess, $"{label} missing or thinking-only output reports failure");
            AssertEqual(false, string.IsNullOrWhiteSpace(result.Error), $"{label} invalid output has a feedback error");
            AssertEqual(string.Empty, result.TranslatedText, $"{label} does not return reasoning as a translation");
        }
    }
}

static async Task ChecksCompatibleProviderEndpoints()
{
    var endpoints = ProviderBrand.All
        .Where(brand => brand.Protocol == TranslationProviderTypes.OpenAiCompatible && brand.BaseUrl.Length > 0)
        .Select(brand => (BaseUrl: brand.BaseUrl, Expected: brand.BaseUrl.TrimEnd('/') + "/chat/completions"))
        .Append(("https://gateway.invalid/", "https://gateway.invalid/v1/chat/completions"))
        .Append(("https://gateway.invalid/tenant/", "https://gateway.invalid/tenant/v1/chat/completions"))
        .Append(("https://gateway.invalid/v3/?api-version=2#fragment", "https://gateway.invalid/v3/chat/completions?api-version=2"))
        .Append(("https://gateway.invalid/chat/completions/", "https://gateway.invalid/chat/completions"));
    foreach (var (baseUrl, expected) in endpoints)
    {
        var provider = new TranslationProviderConfig
        {
            ProviderType = TranslationProviderTypes.OpenAiCompatible, BaseUrl = baseUrl, Model = "mock-model"
        };
        using var handler = new StubTranslationHttpHandler("{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}");
        using var client = new HttpClient(handler);
        var result = await ProviderConnectionTester.TestAsync(provider, httpClient: client);
        AssertEqual(true, result.IsSuccess, $"Mock connection to {baseUrl}");
        AssertEqual(expected, handler.RequestUri, $"Chat endpoint for {baseUrl}");
        using var body = JsonDocument.Parse(handler.RequestBodies.Single());
        AssertChatRequest(body.RootElement, stream: false);
    }
}

static async Task ProviderCardConnectionTestsUseUnsavedValuesAndReportFailures()
{
    foreach (var ollama in new[] { false, true })
    {
        var provider = new TranslationProviderConfig
        {
            Name = "Unsaved card",
            ProviderType = ollama ? TranslationProviderTypes.Ollama : TranslationProviderTypes.OpenAiCompatible,
            BaseUrl = ollama ? "https://unsaved-local.invalid/v1" : "https://unsaved-card.invalid/tenant/v1",
            ApiKey = "unsaved-card-key",
            Model = "unsaved-card-model"
        };
        var providerBefore = JsonSerializer.Serialize(provider);
        string? uri = null;
        string? authorization = null;
        string? body = null;
        using (var handler = new DelegateHttpHandler(async (request, token) =>
        {
            uri = request.RequestUri!.AbsoluteUri;
            authorization = request.Headers.Authorization?.ToString();
            body = await request.Content!.ReadAsStringAsync(token);
            return JsonResponse(HttpStatusCode.OK, ollama
                ? "{\"response\":\"OK\",\"done\":true}"
                : "{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}");
        }))
        using (var client = new HttpClient(handler))
        {
            var success = await ProviderConnectionTester.TestAsync(provider, httpClient: client);
            AssertEqual(true, success.IsSuccess, $"Unsaved {provider.ProviderType} card test succeeds: {success.Message}");
            AssertEqual(false, string.IsNullOrWhiteSpace(success.Message), "Successful card test supplies feedback");
            AssertEqual(1, handler.Calls, "Card test performs one mocked request");
        }
        AssertEqual(ollama ? "https://unsaved-local.invalid/api/generate" : "https://unsaved-card.invalid/tenant/v1/chat/completions",
            uri, "Card test uses its unsaved server and correct API path");
        AssertEqual(ollama ? null : "Bearer unsaved-card-key", authorization, "Card test uses only this card's supported authentication");
        using (var payload = JsonDocument.Parse(body!))
        {
            AssertEqual(provider.Model, payload.RootElement.GetProperty("model").GetString(), "Card test sends the unsaved model");
            if (!ollama) AssertChatRequest(payload.RootElement, stream: false);
            AssertEqual(false, payload.RootElement.GetProperty("stream").GetBoolean(), "Card test requests a complete response");
            var prompt = ollama
                ? payload.RootElement.GetProperty("prompt").GetString()
                : payload.RootElement.GetProperty("messages")[0].GetProperty("content").GetString();
            AssertEqual("Reply with OK only.", prompt, "Card test sends synthetic content instead of user translation text");
        }

        const string privateBody = "private-error-body-marker unsaved-card-key";
        foreach (var status in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.NotFound })
        {
            using var handler = new DelegateHttpHandler((_, _) => Task.FromResult(JsonResponse(status, privateBody)));
            using var client = new HttpClient(handler);
            var failure = await ProviderConnectionTester.TestAsync(provider, httpClient: client);
            AssertSafeFailure(failure, "HTTP card test failure");
            AssertEqual(true, failure.Message.Contains(((int)status).ToString(), StringComparison.Ordinal), "HTTP failure identifies status for corrective action");
        }
        foreach (var response in new[]
        {
            ollama ? "{\"response\":\"\"}" : "{\"choices\":[]}",
            ollama ? "{\"response\":\"<think>Unfinished\"}" : "{\"choices\":[{\"message\":{\"content\":\"<think>Unfinished\"}}]}",
            string.Empty,
            "{\"error\":\"private-error-body-marker unsaved-card-key\"}"
        })
        {
            using var handler = new DelegateHttpHandler((_, _) => Task.FromResult(JsonResponse(HttpStatusCode.OK, response)));
            using var client = new HttpClient(handler);
            AssertSafeFailure(await ProviderConnectionTester.TestAsync(provider, httpClient: client), "Empty, thinking-only, malformed, or remote-error response");
        }
        using (var handler = new DelegateHttpHandler((_, _) => Task.FromException<HttpResponseMessage>(new TaskCanceledException(privateBody))))
        using (var client = new HttpClient(handler))
        {
            var timeout = await ProviderConnectionTester.TestAsync(provider, httpClient: client);
            AssertSafeFailure(timeout, "Card test timeout");
            AssertEqual(LocalizationService.Get("ProviderTestTimeout"), timeout.Message, "Timeout supplies specific retry guidance");
        }
        using (var handler = new DelegateHttpHandler((_, _) => Task.FromException<HttpResponseMessage>(new HttpRequestException(privateBody))))
        using (var client = new HttpClient(handler))
        {
            AssertSafeFailure(await ProviderConnectionTester.TestAsync(provider, httpClient: client), "Card test network error");
        }
        var transportFailures = new (HttpRequestError Error, string MessageKey)[]
        {
            (HttpRequestError.NameResolutionError, "ProviderTestDnsFailed"),
            (HttpRequestError.ConnectionError, "ProviderTestConnectFailed"),
            (HttpRequestError.SecureConnectionError, "ProviderTestTlsFailed"),
            (HttpRequestError.ProxyTunnelError, "ProviderTestProxyFailed")
        };
        foreach (var (error, messageKey) in transportFailures)
        {
            using var handler = new DelegateHttpHandler((_, _) =>
                Task.FromException<HttpResponseMessage>(new HttpRequestException(error, privateBody)));
            using var client = new HttpClient(handler);
            var failure = await ProviderConnectionTester.TestAsync(provider, httpClient: client);
            AssertSafeFailure(failure, "Card test transport error");
            var expectedMessage = LocalizationService.Get(messageKey);
            AssertEqual(false, string.Equals(messageKey, expectedMessage, StringComparison.Ordinal), "Transport diagnostic is localized");
            AssertEqual(expectedMessage, failure.Message, $"Card test identifies {error}");
        }
        using (var cancellation = new CancellationTokenSource())
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var handler = new DelegateHttpHandler(async (_, token) =>
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException("Canceled request unexpectedly resumed.");
            });
            using var client = new HttpClient(handler);
            var pending = ProviderConnectionTester.TestAsync(provider, cancellation.Token, client);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
            cancellation.Cancel();
            try
            {
                await pending.WaitAsync(TimeSpan.FromSeconds(2));
                throw new InvalidOperationException("Caller cancellation was swallowed by card test.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        }
        AssertEqual(providerBefore, JsonSerializer.Serialize(provider), "Testing never changes or saves the unsaved provider card");
    }

    static void AssertSafeFailure(ProviderConnectionTestResult result, string label)
    {
        AssertEqual(false, result.IsSuccess, label);
        AssertEqual(false, string.IsNullOrWhiteSpace(result.Message), $"{label} is visible");
        AssertEqual(false, result.Message.Contains("private-error-body-marker", StringComparison.Ordinal), $"{label} does not expose response or exception bodies");
        AssertEqual(false, result.Message.Contains("unsaved-card-key", StringComparison.Ordinal), $"{label} does not expose API keys");
    }

    static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };
}

static void LoadingHistoryDoesNotBlockDispatcher(string folder)
{
    var service = new ConfigService(Path.Combine(folder, "config.json"), Path.Combine(folder, ".env"));
    var vm = CreateSelectionViewModel(service);
    SetField("<HistoryItems>k__BackingField", new ObservableCollection<HistoryItem>());
    SetField("<SelectedHistoryItems>k__BackingField", new ObservableCollection<HistoryItem>());
    SetField("_historyPage", 1);
    SetField("_historyPageSize", 20);
    SetField("_historyProviderFilter", "All providers");
    SetField("_historyModelFilter", "All models");
    var dispatcher = Dispatcher.CurrentDispatcher;
    var previousContext = SynchronizationContext.Current;
    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
    var heartbeatRanWhileQueryWasPending = false;
    var queryRunning = false;
    var heartbeat = new DispatcherTimer(DispatcherPriority.Send, dispatcher)
    {
        Interval = TimeSpan.FromMilliseconds(10)
    };
    heartbeat.Tick += (_, _) =>
    {
        if (Volatile.Read(ref queryRunning)) heartbeatRanWhileQueryWasPending = true;
    };
    Func<int, int, string?, DateTime?, bool, string?, string?, (IReadOnlyList<HistoryItem> Items, int Total)> query =
        (_, _, _, _, _, _, _) =>
        {
            Volatile.Write(ref queryRunning, true);
            Thread.Sleep(350);
            Volatile.Write(ref queryRunning, false);
            return (new[] { new HistoryItem { Id = 1, SourceText = "Delayed history" } }, 1);
        };
    SetField("_historyQuery", query);
    heartbeat.Start();
    try
    {
        var elapsed = Stopwatch.StartNew();
        typeof(MainViewModel).GetMethod("LoadHistory", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, null);
        elapsed.Stop();
        AssertEqual(true, elapsed.Elapsed < TimeSpan.FromMilliseconds(150), "Starting a delayed history query does not block the UI setter");
        PumpDispatcherUntil(() => vm.HistoryItems.Count == 1, TimeSpan.FromSeconds(3));
        AssertEqual(true, heartbeatRanWhileQueryWasPending, "Dispatcher heartbeat continues while history SQL is pending");
    }
    finally
    {
        heartbeat.Stop();
        SynchronizationContext.SetSynchronizationContext(previousContext);
    }

    void SetField(string name, object value) => typeof(MainViewModel)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(vm, value);
}

static void PumpDispatcherUntil(Func<bool> completed, TimeSpan timeout)
{
    var dispatcher = Dispatcher.CurrentDispatcher;
    var frame = new DispatcherFrame();
    var elapsed = Stopwatch.StartNew();
    var timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = TimeSpan.FromMilliseconds(5) };
    timer.Tick += (_, _) =>
    {
        if (completed() || elapsed.Elapsed >= timeout) frame.Continue = false;
    };
    timer.Start();
    try { Dispatcher.PushFrame(frame); }
    finally { timer.Stop(); }
    AssertEqual(true, completed(), "Asynchronous history check completes before timeout");
}

static void TranslatesWithoutDatabase(string folder)
{
    var service = new ConfigService(Path.Combine(folder, "config.json"), Path.Combine(folder, ".env"));
    typeof(ConfigService).GetProperty(nameof(ConfigService.IsDatabaseAvailable))!.SetValue(service, false);
    var vm = CreateHistoryViewModel(service);
    var translator = new OfflineTestTranslationService();
    SetPrivateField(vm, "_translationService", translator);
    SetPrivateField(vm, "_prioritizeDatabaseQuery", true);
    vm.InputText = "Synthetic translation input.";

    AssertEqual(true, vm.PrioritizeDatabaseQuery, "Offline mode preserves the database-first preference");
    vm.TranslateCommand.ExecuteAsync(null).GetAwaiter().GetResult();
    AssertEqual(1, translator.Calls, "Offline translation reaches the provider despite the database-first preference");
    AssertEqual(true, vm.CanCompare, "An offline translation can be compared");
    AssertEqual("Synthetic translation output.", vm.OutputText, "Offline result appears without reading or writing a history service");
    AssertEqual(0, vm.HistoryItems.Count, "Offline translations do not create history records");
}

static MainViewModel CreateHistoryViewModel(ConfigService service)
{
    var vm = CreateSelectionViewModel(service);
    SetPrivateField(vm, "<HistoryItems>k__BackingField", new ObservableCollection<HistoryItem>());
    SetPrivateField(vm, "<SelectedHistoryItems>k__BackingField", new ObservableCollection<HistoryItem>());
    SetPrivateField(vm, "_historyPage", 1);
    SetPrivateField(vm, "_historyPageSize", 20);
    SetPrivateField(vm, "_historyProviderFilter", "All providers");
    SetPrivateField(vm, "_historyModelFilter", "All models");
    return vm;
}

static void SetPrivateField(object target, string name, object? value) => target.GetType()
    .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

static void HistoryKeywordsDebounceAndLatestResultWins(string folder)
{
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(Path.Combine(folder, "config.json"), envPath);
    var vm = CreateHistoryViewModel(service);
    vm.HistoryItems.Add(new HistoryItem { Id = 10, SourceText = "Existing row" });
    vm.HistoryTotalCount = 1;
    using var firstEntered = new ManualResetEventSlim();
    using var releaseFirst = new ManualResetEventSlim();
    var queriedKeywords = new ConcurrentQueue<string>();
    var displayedIds = new List<long>();
    var concurrencyLock = new object();
    var activeQueries = 0;
    var maximumQueries = 0;
    Func<int, int, string?, DateTime?, bool, string?, string?, (IReadOnlyList<HistoryItem> Items, int Total)> query =
        (_, _, keyword, _, _, _, _) =>
        {
            lock (concurrencyLock)
            {
                activeQueries++;
                maximumQueries = Math.Max(maximumQueries, activeQueries);
            }
            queriedKeywords.Enqueue(keyword ?? string.Empty);
            try
            {
                if (keyword == "old")
                {
                    firstEntered.Set();
                    if (!releaseFirst.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Test query was not released.");
                    return (new[] { new HistoryItem { Id = 11, SourceText = "Obsolete result" } }, 1);
                }
                return (new[] { new HistoryItem { Id = 12, SourceText = "Newest result" } }, 1);
            }
            finally { lock (concurrencyLock) activeQueries--; }
        };
    SetPrivateField(vm, "_historyQuery", query);
    vm.HistoryItems.CollectionChanged += (_, args) =>
    {
        if (args.NewItems != null)
            foreach (HistoryItem item in args.NewItems) displayedIds.Add(item.Id);
    };
    var previousContext = SynchronizationContext.Current;
    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
    try
    {
        vm.HistoryKeyword = "old";
        PumpDispatcherUntil(() => firstEntered.IsSet, TimeSpan.FromSeconds(3));
        var envBeforeRapidTyping = Convert.ToHexString(File.ReadAllBytes(envPath));
        var elapsed = Stopwatch.StartNew();
        vm.HistoryKeyword = "n";
        vm.HistoryKeyword = "ne";
        vm.HistoryKeyword = "new";
        elapsed.Stop();
        AssertEqual(true, elapsed.Elapsed < TimeSpan.FromMilliseconds(150), "Rapid keyword setters do not synchronously query or save configuration");
        AssertEqual(envBeforeRapidTyping, Convert.ToHexString(File.ReadAllBytes(envPath)), "Typing does not persist each intermediate keyword");
        PumpDispatcherUntil(() => service.CurrentConfig.HistoryKeyword == "new", TimeSpan.FromSeconds(3));
        AssertEqual("old", string.Join(",", queriedKeywords), "Superseded keywords do not reach the occupied query gate");
        releaseFirst.Set();
        PumpDispatcherUntil(() => !vm.IsHistoryLoading && vm.HistoryItems.Count == 1 && vm.HistoryItems[0].Id == 12, TimeSpan.FromSeconds(3));
        AssertEqual("old,new", string.Join(",", queriedKeywords), "Debounce queries only the initial and latest complete keywords");
        AssertEqual(false, displayedIds.Contains(11), "A superseded query never overwrites displayed rows");
        AssertEqual(1, maximumQueries, "Only one history query runs at a time");
        AssertEqual(0, activeQueries, "All delayed queries finish cleanly");
        AssertEqual(string.Empty, vm.HistoryError, "Successful latest query clears failure feedback");
        AssertEqual(true, File.ReadAllText(envPath).Contains("HISTORY_KEYWORD=\"new\"", StringComparison.Ordinal), "Debounced persistence saves the latest keyword");
    }
    finally
    {
        releaseFirst.Set();
        SynchronizationContext.SetSynchronizationContext(previousContext);
    }
}

static void FailedHistoryQueryPreservesRowsAndReportsError(string folder)
{
    var service = new ConfigService(Path.Combine(folder, "config.json"), Path.Combine(folder, ".env"));
    var vm = CreateHistoryViewModel(service);
    var existing = new HistoryItem { Id = 21, SourceText = "Keep this row on failure" };
    vm.HistoryItems.Add(existing);
    vm.HistoryTotalCount = 7;
    var queryInvoked = false;
    Func<int, int, string?, DateTime?, bool, string?, string?, (IReadOnlyList<HistoryItem> Items, int Total)> query =
        (_, _, _, _, _, _, _) =>
        {
            queryInvoked = true;
            throw new InvalidOperationException("Simulated database unavailable");
        };
    SetPrivateField(vm, "_historyQuery", query);
    var previousContext = SynchronizationContext.Current;
    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
    try
    {
        var pending = (Task)typeof(MainViewModel).GetMethod("LoadHistoryAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(vm, new object[] { false, 0 })!;
        PumpDispatcherUntil(() => pending.IsCompleted, TimeSpan.FromSeconds(3));
        pending.GetAwaiter().GetResult();
        AssertEqual(true, queryInvoked, "Failure regression drives the actual query delegate");
        AssertEqual(false, vm.IsHistoryLoading, "History failure exits loading state");
        AssertEqual(false, string.IsNullOrWhiteSpace(vm.HistoryError), "History failure supplies visible feedback");
        AssertEqual(1, vm.HistoryItems.Count, "History failure preserves existing row count");
        AssertEqual(existing, vm.HistoryItems[0], "History failure preserves the existing displayed row");
        AssertEqual(7, vm.HistoryTotalCount, "History failure preserves previous total");
    }
    finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
}

static void HighlightingPreservesBindingAndCompleteText()
{
    var source = new HighlightSourceModel();
    var block = new HighlightedTextBlock();
    BindingOperations.SetBinding(block, HighlightedTextBlock.SourceTextProperty, new Binding(nameof(HighlightSourceModel.Text))
    {
        Source = source, Mode = BindingMode.OneWay
    });
    var highlights = new[] { "graph", "GRAPH", string.Empty, "missing-word" };
    for (var index = 0; index < 150; index++)
    {
        source.Text = $"Update {index}: Graph connects GRAPH nodes and graph edges.";
        block.HighlightText = highlights[index % highlights.Length];
        var binding = BindingOperations.GetBindingExpression(block, HighlightedTextBlock.SourceTextProperty);
        AssertEqual(true, binding != null, "SourceText binding survives highlighting updates");
        binding!.UpdateTarget();
        block.Measure(new Size(700, double.PositiveInfinity));
        block.Arrange(new Rect(0, 0, 700, Math.Max(1, block.DesiredSize.Height)));
        AssertEqual(source.Text, block.SourceText, "Bound source updates remain intact");
        AssertEqual(source.Text, new TextRange(block.ContentStart, block.ContentEnd).Text, "Highlighting and layout never lose text");
        var matches = block.Inlines.OfType<Run>().Where(run => run.Background != null).ToArray();
        var expectedMatches = string.Equals(block.HighlightText, "graph", StringComparison.OrdinalIgnoreCase) ? 3 : 0;
        AssertEqual(expectedMatches, matches.Length, "Only matching words receive a highlight background");
        AssertEqual(true, matches.All(run => string.Equals(run.Text, "graph", StringComparison.OrdinalIgnoreCase)), "Highlighted runs contain the complete matching word");
    }
}

static void ReadingHistoryPreservesCurrentTranslationSettings(string folder)
{
    var configPath = Path.Combine(folder, "config.json");
    var envPath = Path.Combine(folder, ".env");
    var service = new ConfigService(configPath, envPath);
    ApplyAllSettingsFixture(service.CurrentConfig);
    AssertEqual(true, service.TrySaveConfig(out var error), $"History reading setup failed: {error}");
    var vm = CreateSelectionViewModel(service);
    var providerBefore = vm.CurrentProviderName;
    var modelBefore = vm.SelectedModel;
    var languageBefore = vm.SelectedTargetLanguage;
    var optionBefore = vm.SelectedModelOption;
    var optionsBefore = JsonSerializer.Serialize(vm.AvailableModels.Select(option => new { option.Name, option.Provider, option.IsSaved }));
    var configBefore = JsonSerializer.Serialize(service.CurrentConfig);
    var envBefore = Convert.ToHexString(File.ReadAllBytes(envPath));
    var translationService = new CountingTranslationService();
    typeof(MainViewModel).GetField("_translationService", BindingFlags.Instance | BindingFlags.NonPublic)!
        .SetValue(vm, translationService);
    var otherProvider = service.CurrentConfig.Providers[1];
    var histories = new (HistoryItem Item, string ExpectedTranslation)[]
    {
        (new HistoryItem { Provider = providerBefore, Model = modelBefore, TargetLanguage = "English",
            SourceText = "论文", TranslatedText = "Preamble\n</think>\n\nPaper" }, "Paper"),
        (new HistoryItem
        {
            Provider = "RemovedProvider", Model = "retired-model", TargetLanguage = "French",
            SourceText = "Deleted provider history source", TranslatedText = "Deleted provider history translation"
        }, "Deleted provider history translation"),
        (new HistoryItem
        {
            Provider = providerBefore, Model = "previous-model", TargetLanguage = "English",
            SourceText = "Retired model history source", TranslatedText = "Retired model history translation"
        }, "Retired model history translation"),
        (new HistoryItem
        {
            Provider = otherProvider.Name, Model = otherProvider.Model, TargetLanguage = "Chinese",
            SourceText = "Active provider history source", TranslatedText = "Active provider history translation"
        }, "Active provider history translation"),
        (new HistoryItem
        {
            Provider = "RemovedProvider", Model = "retired-model", TargetLanguage = "French",
            SourceText = "Old wrapped translation source", TranslatedText = "</think>\r\n保存的译文。"
        }, "保存的译文。"),
        (new HistoryItem
        {
            Provider = "RemovedProvider", Model = "retired-model", TargetLanguage = "French",
            SourceText = "Old thinking-only history source", TranslatedText = "<think>Unfinished internal reasoning"
        }, "此记录未包含有效译文。")
    };

    foreach (var (history, expectedTranslation) in histories)
    {
        var storedHistory = JsonSerializer.Serialize(history);
        vm.SelectedHistoryItem = history;
        AssertEqual(history.SourceText, vm.InputText, "History selection displays stored source text");
        AssertEqual(expectedTranslation, vm.OutputText, "History selection displays clean translation or explicit empty-record feedback");
        AssertEqual(expectedTranslation != "此记录未包含有效译文。", vm.CanCompare, "Only completed records can be compared");
        vm.InputText += "!";
        AssertEqual(false, vm.CanCompare, "Edited source must not be paired with stale output");
        vm.InputText = history.SourceText;
        AssertEqual(storedHistory, JsonSerializer.Serialize(history), "History display cleanup never rewrites the stored history item");
        AssertEqual(0, translationService.Calls, "Reading history never invokes a translation provider");
        AssertEqual(providerBefore, vm.CurrentProviderName, "Reading history preserves current provider");
        AssertEqual(modelBefore, vm.SelectedModel, "Reading history preserves current model");
        AssertEqual(languageBefore, vm.SelectedTargetLanguage, "Reading history preserves current target language");
        AssertEqual(optionBefore, vm.SelectedModelOption, "Reading history preserves current model option");
        AssertEqual(optionsBefore, JsonSerializer.Serialize(vm.AvailableModels.Select(option => new { option.Name, option.Provider, option.IsSaved })), "Reading history does not insert or change model options");
        AssertEqual(configBefore, JsonSerializer.Serialize(service.CurrentConfig), "Reading history preserves all provider cards and configuration");
        AssertEqual(envBefore, Convert.ToHexString(File.ReadAllBytes(envPath)), "Reading history leaves env bytes unchanged");
    }
}

static MainViewModel CreateSelectionViewModel(ConfigService service)
{
    // Skip unrelated constructor I/O (real database and user layouts); exercise
    // the actual generated setters, callbacks, factory, and persistence below.
    var vm = (MainViewModel)RuntimeHelpers.GetUninitializedObject(typeof(MainViewModel));
    SetField("_configService", service);
    SetField("<AvailableModels>k__BackingField", new ObservableCollection<ModelOption>());
    SetField("_isLoadingConfig", true);
    vm.CurrentProviderName = service.CurrentConfig.SelectedProvider;
    vm.SelectedTargetLanguage = service.CurrentConfig.DefaultTargetLanguage;
    foreach (var option in TranslationServiceFactory.GetConfiguredModels(service.CurrentConfig))
    {
        vm.AvailableModels.Add(option);
    }
    vm.SelectedModelOption = vm.AvailableModels.First(p => p.Provider == vm.CurrentProviderName);
    SetField("_isLoadingConfig", false);
    return vm;

    void SetField(string name, object value)
    {
        var field = typeof(MainViewModel).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"Selection test field '{name}' was not found.");
        field.SetValue(vm, value);
    }
}

static void AssertSelectionPersisted(ConfigService service, string envPath, string provider, string model)
{
    AssertEqual(string.Empty, service.LastError, "Selection persistence succeeds");
    AssertEqual(provider, service.CurrentConfig.SelectedProvider, "Selection event persists provider");
    AssertEqual(model, service.CurrentConfig.SelectedModel, "Selection event persists model");
    var env = File.ReadAllText(envPath);
    AssertEqual(true, env.Contains($"SELECTED_PROVIDER=\"{provider}\"", StringComparison.Ordinal), "Selection event env provider");
    AssertEqual(true, env.Contains($"SELECTED_MODEL=\"{model}\"", StringComparison.Ordinal), "Selection event env model");
}

static void RunOnSta(Action action)
{
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try { action(); }
        catch (Exception ex) { failure = ex; }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    if (!thread.Join(TimeSpan.FromSeconds(30)))
    {
        throw new TimeoutException("STA selection regression did not complete within 30 seconds.");
    }
    if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
}

static void CheckShadowDefaultsAndGeometry()
{
    var defaults = new ShadowOptions();
    AssertEqual(defaults, JsonSerializer.Deserialize<AppConfig>("{}")!.Shadows, "Legacy profiles default to layered shadows");
    AssertEqual(160, (defaults with { Strength=500 }).Normalized().Strength, "Maximum intensity");
    AssertEqual(0, (defaults with { Strength=-1 }).Normalized().Strength, "Minimum intensity");
    static ShadowPalette Palette(ShadowOptions options, bool dark=false) =>
        new(options, dark, default, default, default, default);

    var tone = Palette(defaults);
    AssertEqual("box-shadow: none;", tone.Css(0), "Flat layer");
    AssertEqual(3, tone.Layers(2).Length, "Three separate layers");
    AssertEqual(13.02, Math.Round(tone.Layers(2)[2].Blur,2), "L2 blur");
    AssertEqual(49.5, tone.Layers(4)[2].Blur, "L4 blur");
    AssertEqual(0d, Palette(defaults with { Contact=false }).Layers(2)[0].Alpha, "Independent contact layer");
    AssertEqual("box-shadow: none;", Palette(defaults with { Strength=0 }).Css(4), "Zero strength");
    AssertEqual(0, Palette(defaults with { Layered=false }).Layers(4).Length, "Original mode");
    AssertEqual(1.72, Math.Round(Palette(defaults,true).Layers(2)[1].Alpha/tone.Layers(2)[1].Alpha,2), "Dark multiplier");
    AssertEqual(true, tone.Layers(3,true,true)[1].Y > tone.Layers(3,true)[1].Y, "Primary hover");
}

static void ApplyAllSettingsFixture(AppConfig config)
{
    config.Shadows = new ShadowOptions(false, 125, false, true, false);
    config.DefaultTargetLanguage = "Japanese";
    config.SelectedProvider = "Ollama";
    config.SelectedModel = "huihui_ai/hunyuan-mt-abliterated:latest";
    config.Providers = new List<TranslationProviderConfig>
    {
        new()
        {
            Name = "Ollama",
            ProviderType = TranslationProviderTypes.Ollama,
            BaseUrl = "http://localhost:11434/v1",
            Model = "huihui_ai/hunyuan-mt-abliterated:latest"
        },
        new()
        {
            Name = "SiliconFlow",
            ProviderType = TranslationProviderTypes.OpenAiCompatible,
            BaseUrl = "https://api.siliconflow.cn/v1",
            ApiKey = "sk-saved-silicon",
            Model = "Qwen/Qwen2.5-72B-Instruct"
        },
        new()
        {
            Name = "DeepSeek",
            ProviderType = TranslationProviderTypes.OpenAiCompatible,
            BaseUrl = "https://api.deepseek.com/v1",
            ApiKey = "sk-saved-deepseek",
            Model = "deepseek-reasoner"
        },
        new()
        {
            Name = "Qwen",
            ProviderType = TranslationProviderTypes.OpenAiCompatible,
            BaseUrl = "https://dashscope.aliyuncs.com/compatible-mode/v1",
            ApiKey = "sk-saved-qwen",
            Model = "qwen-max"
        },
        new()
        {
            Name = "CustomAI",
            ProviderType = TranslationProviderTypes.OpenAiCompatible,
            BaseUrl = "https://custom.example.com/v1",
            ApiKey = "sk-custom-saved",
            Model = "custom-saved-model"
        }
    };
    config.PrioritizeDatabaseQuery = false;
    config.ThemeMode = "Dark";
    config.AppLanguage = "en-US";
    config.HotkeyEnabled = false;
    config.HotkeyKey = "T";
    config.HotkeyModifiers = "Ctrl+Shift";
    config.IconHash = "icon-hash-saved";
    config.HasWindowPlacement = true;
    config.WindowLeft = 101.5;
    config.WindowTop = 202.25;
    config.WindowWidth = 1000;
    config.WindowHeight = 700;
    config.WindowIsMaximized = true;
    config.HistoryKeyword = "saved keyword";
    config.HistoryProviderFilter = "SiliconFlow";
    config.HistoryModelFilter = "Qwen/Qwen2.5-72B-Instruct";
    config.HistoryDate = "2026-07-09";
    config.HistoryTodayOnly = false;
}

static void AssertAllSettingsFixture(AppConfig config)
{
    AssertEqual(new ShadowOptions(false, 125, false, true, false), config.Shadows, "Shadow preferences round trip");
    AssertEqual("Japanese", config.DefaultTargetLanguage, "Reload env default target language");
    AssertEqual("Ollama", config.SelectedProvider, "Reload env selected provider");
    AssertEqual("huihui_ai/hunyuan-mt-abliterated:latest", config.SelectedModel, "Reload env selected model");
    AssertEqual(false, config.PrioritizeDatabaseQuery, "Reload env prioritize database query");
    AssertEqual("Dark", config.ThemeMode, "Reload env theme mode");
    AssertEqual("en-US", config.AppLanguage, "Reload env app language");
    AssertEqual("http://localhost:11434/v1", config.OllamaBaseUrl, "Reload env Ollama base url");
    AssertEqual("huihui_ai/hunyuan-mt-abliterated:latest", config.OllamaModel, "Reload env Ollama model");
    AssertEqual("https://api.siliconflow.cn/v1", config.SiliconFlowBaseUrl, "Reload env SiliconFlow base url");
    AssertEqual("sk-saved-silicon", config.SiliconFlowApiKey, "Reload env SiliconFlow api key");
    AssertEqual("Qwen/Qwen2.5-72B-Instruct", config.SiliconFlowModel, "Reload env SiliconFlow model");
    AssertEqual("https://api.deepseek.com/v1", config.DeepSeekBaseUrl, "Reload env DeepSeek base url");
    AssertEqual("sk-saved-deepseek", config.DeepSeekApiKey, "Reload env DeepSeek api key");
    AssertEqual("deepseek-reasoner", config.DeepSeekModel, "Reload env DeepSeek model");
    AssertEqual("https://dashscope.aliyuncs.com/compatible-mode/v1", config.QwenBaseUrl, "Reload env Qwen base url");
    AssertEqual("sk-saved-qwen", config.QwenApiKey, "Reload env Qwen api key");
    AssertEqual("qwen-max", config.QwenModel, "Reload env Qwen model");
    AssertEqual(false, config.HotkeyEnabled, "Reload env hotkey enabled");
    AssertEqual("T", config.HotkeyKey, "Reload env hotkey key");
    AssertEqual("Ctrl+Shift", config.HotkeyModifiers, "Reload env hotkey modifiers");
    AssertEqual("icon-hash-saved", config.IconHash, "Reload env icon hash");
    AssertEqual(true, config.HasWindowPlacement, "Reload env window placement flag");
    AssertEqual(101.5, config.WindowLeft, "Reload env window left");
    AssertEqual(202.25, config.WindowTop, "Reload env window top");
    AssertEqual(1000d, config.WindowWidth, "Reload env window width");
    AssertEqual(700d, config.WindowHeight, "Reload env window height");
    AssertEqual(true, config.WindowIsMaximized, "Reload env window maximized");
    AssertEqual("saved keyword", config.HistoryKeyword, "Reload env history keyword");
    AssertEqual("SiliconFlow", config.HistoryProviderFilter, "Reload env history provider filter");
    AssertEqual("Qwen/Qwen2.5-72B-Instruct", config.HistoryModelFilter, "Reload env history model filter");
    AssertEqual("2026-07-09", config.HistoryDate, "Reload env history date");
    AssertEqual(false, config.HistoryTodayOnly, "Reload env history today only");
    AssertEqual(5, config.Providers.Count, "Reload env provider count");
    AssertProvider(config, "Ollama", TranslationProviderTypes.Ollama, "http://localhost:11434/v1", string.Empty, "huihui_ai/hunyuan-mt-abliterated:latest");
    AssertProvider(config, "SiliconFlow", TranslationProviderTypes.OpenAiCompatible, "https://api.siliconflow.cn/v1", "sk-saved-silicon", "Qwen/Qwen2.5-72B-Instruct");
    AssertProvider(config, "DeepSeek", TranslationProviderTypes.OpenAiCompatible, "https://api.deepseek.com/v1", "sk-saved-deepseek", "deepseek-reasoner");
    AssertProvider(config, "Qwen", TranslationProviderTypes.OpenAiCompatible, "https://dashscope.aliyuncs.com/compatible-mode/v1", "sk-saved-qwen", "qwen-max");
    AssertProvider(config, "CustomAI", TranslationProviderTypes.OpenAiCompatible, "https://custom.example.com/v1", "sk-custom-saved", "custom-saved-model");
}

static void AssertProvider(AppConfig config, string name, string providerType, string baseUrl, string apiKey, string model)
{
    var provider = FindProvider(config, name);
    AssertEqual(providerType, provider.ProviderType, $"{name} provider type");
    AssertEqual(baseUrl, provider.BaseUrl, $"{name} base url");
    AssertEqual(apiKey, provider.ApiKey, $"{name} api key");
    AssertEqual(model, provider.Model, $"{name} model");
}

static TranslationProviderConfig FindProvider(AppConfig config, string name)
{
    foreach (var provider in config.Providers)
    {
        if (provider.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return provider;
        }
    }

    throw new InvalidOperationException($"Provider '{name}' was not found.");
}

static LayoutPreset CreateCapturedLayout()
{
    return new LayoutPreset
    {
        Id = "captured-layout",
        Name = "Captured Layout",
        Kind = LayoutPresetKind.Custom,
        InputOutputOrientation = InputOutputOrientation.Horizontal,
        InputRatio = 0.42,
        OutputRatio = 0.58,
        HistoryVisible = true,
        HistoryWidth = 320,
        HistoryPlacement = HistoryPlacement.Right,
        WindowWidth = 920,
        WindowHeight = 560,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };
}

static void AssertEqual<T>(T expected, T actual, string label)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
    {
        throw new InvalidOperationException($"{label}: expected '{expected}', got '{actual}'.");
    }
}

static void ProviderOrderingPreservesCardsAndPersists(string root)
{
    Directory.CreateDirectory(root);
    var service = new ConfigService(Path.Combine(root, "config.json"), Path.Combine(root, ".env"));
    var vm = (SettingsViewModel)Activator.CreateInstance(typeof(SettingsViewModel), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { service }, null)!;
    var first = vm.TranslationProviders[0];
    first.Model = "organization/qwen3:8b";
    first.ApiKey = "unsaved-key";
    var selection = vm.SelectedProvider;
    vm.MoveProvider(first, vm.TranslationProviders.Count - 1);
    if (!ReferenceEquals(first, vm.TranslationProviders[^1]) || first.ApiKey != "unsaved-key" || vm.SelectedProvider != selection)
        throw new Exception("Reordering lost card identity, fields or selected provider.");
    vm.MoveProviderDownCommand.Execute(first);
    if (!ReferenceEquals(first, vm.TranslationProviders[^1])) throw new Exception("Last card moved beyond boundary.");
    vm.MoveProviderUpCommand.Execute(first);
    if (!ReferenceEquals(first, vm.TranslationProviders[^2])) throw new Exception("Move-up button failed.");
    if (first.ModelTag != "qwen3:8b") throw new Exception("Model variant label lost family information.");
    var notifications = new List<string?>();
    first.PropertyChanged += (_, e) => notifications.Add(e.PropertyName);
    first.Model = "organization/qwen3:32b";
    if (!notifications.Contains("ModelTag") || !notifications.Contains("NavigationLabel")) throw new Exception("Navigation label did not update.");
    service.CurrentConfig.Providers = vm.TranslationProviders.Select(p => p.ToConfig()).ToList();
    if (!service.TrySaveConfig(out var error)) throw new Exception(error);
    var restored = new ConfigService(Path.Combine(root, "config.json"), Path.Combine(root, ".env"));
    if (!restored.CurrentConfig.Providers.Select(p => p.Name).SequenceEqual(vm.TranslationProviders.Select(p => p.Name)))
        throw new Exception("Provider order changed after saving and reopening.");
    var brandCard = new ProviderSettingsItem { Name = "Brand preset test", Model = "keep-model", ApiKey = "keep-key" };
    foreach (var brand in ProviderBrand.All.Skip(1))
    {
        brandCard.SelectedBrand = brand;
        AssertEqual(brand.BaseUrl, brandCard.BaseUrl, "Preset endpoint");
        AssertEqual(brand.Protocol, brandCard.ProviderType, "Preset protocol");
        AssertEqual(brand.Icon, brandCard.ProviderIcon, "Preset icon");
    }
    brandCard.SelectedBrand = ProviderBrand.All.First(b => b.Id == "qwen");
    brandCard.BaseUrl = "https://proxy.example.test/v1";
    var reloadedBrand = ProviderSettingsItem.FromConfig(brandCard.ToConfig());
    AssertEqual(brandCard.ProviderIcon, reloadedBrand.ProviderIcon, "Proxy retains explicit brand");
    AssertEqual(brandCard.BaseUrl, reloadedBrand.BaseUrl, "Loading does not apply preset URL");
    AssertEqual("keep-model", reloadedBrand.Model, "Preset preserves model");
    AssertEqual("keep-key", reloadedBrand.ApiKey, "Preset preserves key");
    service.CurrentConfig.Providers.Add(brandCard.ToConfig());
    if (!service.TrySaveConfig(out error)) throw new Exception(error);
    var brandConfig = new ConfigService(Path.Combine(root, "config.json"), Path.Combine(root, ".env"));
    AssertEqual("qwen", brandConfig.CurrentConfig.Providers.Last().BrandId, "Brand persists through env and normalization");
    AssertEqual("deepseek", ProviderBrand.Resolve("", "https://api.deepseek.com/v1", TranslationProviderTypes.OpenAiCompatible).Id, "Legacy auto detection");
    AssertEqual("generic", ProviderBrand.Resolve("", "https://api.deepseek.com.evil.test", TranslationProviderTypes.OpenAiCompatible).Id, "No substring brand matching");
    // Instantiate the real XAML, including pack URI images and generated command bindings.
    var window = (TranSnowCasement.Views.SettingsWindow)Activator.CreateInstance(typeof(TranSnowCasement.Views.SettingsWindow), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { service }, null)!;
    foreach (var brand in ProviderBrand.All)
    {
        var bitmap = new System.Windows.Media.Imaging.BitmapImage(new Uri(brand.Icon));
        var converted = new System.Windows.Media.Imaging.FormatConvertedBitmap(bitmap, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var pixels = new byte[converted.PixelWidth * converted.PixelHeight * 4];
        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        var visible = 0;
        for (var i = 0; i < pixels.Length; i += 4)
            if (pixels[i + 3] > 128 && Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2])) < 180) visible++;
        if (visible < 30) throw new Exception($"Icon {brand.Id} is invisible on white.");
    }
    window.Close();
}

static void TestsCasementStorage(string folder)
{
    var store = new SqliteCacheService(Path.Combine(folder, "history.sqlite3"), initialize: false);
    AssertEqual(true, store.TryInitializeDatabase(out var error), error);
    store.AddHistory(new HistoryItem { SourceText = "apple", TranslatedText = "苹果 🍎",
        SourceLanguage = "auto", TargetLanguage = "Chinese", Provider = "Demo", Model = "v1", CreatedAt = DateTime.Now });
    store.AddHistory(new HistoryItem { SourceText = "pinapple!", TranslatedText = "松树",
        SourceLanguage = "auto", TargetLanguage = "Chinese", Provider = "Other", Model = "v1", CreatedAt = DateTime.Now });
    AssertEqual("苹果 🍎", store.GetCachedTranslation("apple", "Chinese", "v1", "Demo"), "SQLite scoped cache hit");
    AssertEqual<string?>(null, store.GetCachedTranslation("apple", "Chinese", "v2", "Demo"), "Model isolation");
    AssertEqual<string?>(null, store.GetCachedTranslation("apple", "Chinese", "v1", "Other"), "Provider isolation");
    var page = store.GetHistoryPage(1, 10, "APPLE", null, false, null, null);
    AssertEqual(2, page.Total, "Substring search");
    AssertEqual("apple", page.Items[0].SourceText, "Exact match first");
    var migrated = Path.Combine(folder, "migrated.sqlite3");
    var import = typeof(SqliteCacheService).GetMethod("ImportPreviousHistory", BindingFlags.NonPublic | BindingFlags.Static)!;
    import.Invoke(null, new object[] { store.DatabasePath, migrated });
    var copy = new SqliteCacheService(migrated, initialize: false);
    AssertEqual(true, copy.TryCheckIntegrity(out error), error);
    AssertEqual(2, copy.GetHistoryCount(null, null, false), "Legacy snapshot includes both translations");
    copy.ClearHistory();
    import.Invoke(null, new object[] { store.DatabasePath, migrated });
    AssertEqual(0, copy.GetHistoryCount(null, null, false), "Existing destination is never replaced");
    AssertEqual(2, store.GetHistoryCount(null, null, false), "Legacy history is intact");
    AssertEqual(@"Q:\TranSnowEmber\data\history.sqlite3", new SqliteCacheService(initialize: false).DatabasePath, "Default history location");
    var backup = Path.Combine(folder, "backup.sqlite3");
    AssertEqual(true, store.TryBackup(backup, out error), error);
    AssertEqual(false, store.TryBackup(backup, out error), "Backup preserves existing file");
    store.ClearHistory();
    AssertEqual(0, store.GetHistoryCount(null, null, false, null, null), "Clear committed");
    AssertEqual(true, store.TryRestore(backup, out error), error);
    AssertEqual(2, store.GetHistoryCount(null, null, false, null, null), "Restore committed");
    AssertEqual(true, store.TryCheckIntegrity(out error), error);
}

static void TestsProfileImport(string folder)
{
    Directory.CreateDirectory(folder);
    var oldEnv = Path.Combine(folder, "legacy.env");
    var cache = Path.Combine(folder, "config.json");
    const string before = "SELECTED_PROVIDER=Qwen\nQWEN_API_KEY=fixture-only\nMYSQL_PORT=obsolete\nTHEME_MODE=Dark\n";
    File.WriteAllText(oldEnv, before);
    var config = new ConfigService(cache, null);
    var parse = typeof(ConfigService).GetMethod("ReadLegacySettings", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var imported = (AppConfig)parse.Invoke(config, new object[] { oldEnv, false })!;
    AssertEqual("Dark", imported.ThemeMode, "Imports non-secret preferences");
    AssertEqual("", imported.QwenApiKey, "Keys require opt-in");
    imported = (AppConfig)parse.Invoke(config, new object[] { oldEnv, true })!;
    AssertEqual("fixture-only", imported.QwenApiKey, "Opt-in imports key");
    AssertEqual(before, File.ReadAllText(oldEnv), "Preserves legacy .env");
    config.CurrentConfig.ThemeMode = "Dark";
    AssertEqual(true, config.TrySaveConfig(out var error), error);
    AssertEqual("Dark", new ConfigService(cache, null).CurrentConfig.ThemeMode, "Reloads DPAPI configuration");
    AssertEqual(false, File.ReadAllText(cache).Contains("Dark", StringComparison.Ordinal), "Encrypted data does not expose settings");
    AssertEqual(false, File.Exists(Path.Combine(folder, ".env")), "Normal startup does not create plaintext configuration");
}

static async Task ChecksStreamResponses()
{
    foreach (var ollama in new[] { false, true })
    {
        string Content(string value) => ollama
            ? JsonSerializer.Serialize(new { response = value, done = false }) + "\n"
            : "data: " + JsonSerializer.Serialize(new { choices = new[] { new { delta = new { content = value } } } }) + "\n\n";
        var end = ollama ? "{\"done\":true}\n" : "data: [DONE]\n";
        var reasoning = ollama ? "{\"thinking\":\"private\"}\n"
            : "data: {\"choices\":[{\"delta\":{\"reasoning_content\":\"private\"}}]}\n\n";
        foreach (var (payload, expected, firstPreview) in new (string, string?, string?)[]
        {
            (Content("你") + Content("好") + end, "你好", null),
            (Content("你"), null, null),
            (reasoning + Content("你") + Content("好") + end, "你好", "你"),
            (Content("Okay, the user") + Content(" wants a term.\\n</thi") + Content("nk>\n\nPaper") + end, "Paper", null),
            (Content("private") + Content("</think>") + end, null, null),
            (Content("<thi") + Content("nk>private</think>\nPaper") + end, "Paper", null)
        })
        {
            using var handler = new StubTranslationHttpHandler(payload, ollama ? "application/x-ndjson" : "text/event-stream");
            using var client = new HttpClient(handler) { BaseAddress = new Uri("https://translation.invalid/") };
            ITranslationService service = ollama ? new OllamaService() : new OpenAiCompatibleService("https://translation.invalid/v1", "");
            var field = service.GetType().GetField("_httpClient", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ((HttpClient)field.GetValue(service)!).Dispose();
            field.SetValue(service, client);
            var chunks = new List<string>();
            var result = await service.TranslateAsync(new TranslationRequest { SourceText = "Hi", Preview = chunks.Add });
            AssertEqual(expected != null, result.IsSuccess, "Incomplete and reasoning-only streams are rejected");
            if (expected != null) AssertEqual(expected, result.TranslatedText, "Stream translation");
            if (firstPreview != null) AssertEqual(firstPreview, chunks.First(), "Separate reasoning channel supports incremental preview");
            AssertEqual(true, chunks.All(part => expected?.StartsWith(part, StringComparison.Ordinal) == true),
                "No preamble, partial marker, or thinking may reach the preview");
            using var body = JsonDocument.Parse(handler.RequestBodies.Single());
            if (ollama) AssertEqual(true, body.RootElement.GetProperty("stream").GetBoolean(), "Requests stream");
            else
            {
                AssertChatRequest(body.RootElement, stream: true);
                AssertEqual("https://translation.invalid/v1/chat/completions", handler.RequestUri, "Chat endpoint under /v1");
                AssertEqual<string?>(null, handler.Authorization, "Keyless providers receive no empty Bearer header");
            }
        }
    }
}

sealed class StubTranslationHttpHandler : HttpMessageHandler
{
    private readonly string _responseJson;
    public List<string> RequestBodies { get; } = new();
    public string? RequestUri { get; private set; }
    public string? Authorization { get; private set; }

    private readonly string _type;
    public StubTranslationHttpHandler(string responseJson, string type = "application/json")
    {
        _type = type;
        _responseJson = responseJson;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestUri = request.RequestUri?.AbsoluteUri;
        Authorization = request.Headers.Authorization?.ToString();
        RequestBodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(_responseJson, Encoding.UTF8, _type)
        };
    }
}

sealed class OfflineTestTranslationService : ITranslationService
{
    public int Calls { get; private set; }

    public Task<TranslationResult> TranslateAsync(TranslationRequest request)
    {
        Calls++;
        return Task.FromResult(new TranslationResult { TranslatedText = "Synthetic translation output." });
    }
}

sealed class CountingTranslationService : ITranslationService
{
    public int Calls { get; private set; }

    public Task<TranslationResult> TranslateAsync(TranslationRequest request)
    {
        Calls++;
        return Task.FromResult(new TranslationResult { Error = "History reading must not invoke a provider." });
    }
}

sealed class DelegateHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond;
    public int Calls { get; private set; }

    public DelegateHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) => _respond = respond;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        return _respond(request, cancellationToken);
    }
}

sealed class HighlightSourceModel : INotifyPropertyChanged
{
    private string _text = string.Empty;
    public string Text
    {
        get => _text;
        set { _text = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text))); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

