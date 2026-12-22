using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services
{
    public class LayoutPresetService
    {
        public const int LayoutSchemaVersion = 1;
        public const int MaxVisibleCustomLayouts = 3;
        public const int MaxCustomLayouts = 6;
        private const string MyLayoutId = "custom-my-layout";
        private const string MyLayoutName = "My Layout";
        private readonly string _layoutPath;
        private LayoutPresetDocument _document;
        private string? _loadedJson;

        public LayoutPresetService()
            : this(GetDefaultLayoutPath())
        {
        }

        public LayoutPresetService(string layoutPath)
        {
            _layoutPath = Path.GetFullPath(layoutPath);
            BuiltInLayouts = CreateBuiltInLayouts();
            _document = LoadDocument();
        }

        public IReadOnlyList<LayoutPreset> BuiltInLayouts { get; }

        public List<LayoutPreset> CustomLayouts => _document.CustomLayouts;

        public string? LoadError { get; private set; }

        public string? ActiveLayoutId => _document.ActiveLayoutId;

        public IReadOnlyList<LayoutPreset> GetVisibleLayoutPresets()
        {
            return BuiltInLayouts
                .Concat(CustomLayouts.Take(MaxVisibleCustomLayouts))
                .Select(layout => layout.Clone())
                .ToList();
        }

        public LayoutPreset? GetActiveLayout()
        {
            var activeId = ActiveLayoutId;
            if (string.IsNullOrWhiteSpace(activeId))
            {
                return null;
            }

            return GetVisibleLayoutPresets()
                .FirstOrDefault(layout => layout.Id == activeId)
                ?.Clone();
        }

        public void SetActiveLayout(string layoutId)
        {
            if (string.IsNullOrWhiteSpace(layoutId))
            {
                return;
            }

            var candidate = CopyDocument();
            candidate.ActiveLayoutId = layoutId;
            SaveDocument(candidate);
        }

        public void SaveMyLayout(LayoutPreset currentLayout)
        {
            SaveCustomLayout(currentLayout, MyLayoutName, MyLayoutId);
        }

        public LayoutPreset SaveCustomLayout(LayoutPreset currentLayout, string? name = null, string? layoutId = null)
        {
            var now = DateTimeOffset.UtcNow;
            var existing = string.IsNullOrWhiteSpace(layoutId)
                ? null
                : CustomLayouts.FirstOrDefault(layout => layout.Id == layoutId);
            var saved = currentLayout.Clone();
            saved.Id = existing?.Id ?? (string.IsNullOrWhiteSpace(layoutId) ? CreateCustomLayoutId() : layoutId);
            saved.Name = CleanLayoutName(name) ?? existing?.Name ?? CreateCustomLayoutName();
            saved.Kind = LayoutPresetKind.Custom;
            saved.CreatedAt = existing?.CreatedAt ?? now;
            saved.UpdatedAt = now;
            Normalize(saved);

            var candidate = CopyDocument();
            if (existing == null)
            {
                candidate.CustomLayouts.Insert(0, saved);
            }
            else
            {
                var index = CustomLayouts.IndexOf(existing);
                candidate.CustomLayouts[index] = saved;
            }

            while (candidate.CustomLayouts.Count > MaxCustomLayouts)
            {
                candidate.CustomLayouts.RemoveAt(candidate.CustomLayouts.Count - 1);
            }

            candidate.ActiveLayoutId = saved.Id;
            SaveDocument(candidate);
            return saved.Clone();
        }

        public bool UpdateCustomLayout(string layoutId, LayoutPreset currentLayout)
        {
            var existing = CustomLayouts.FirstOrDefault(layout => layout.Id == layoutId);
            if (existing == null)
            {
                return false;
            }

            SaveCustomLayout(currentLayout, existing.Name, existing.Id);
            return true;
        }

        public bool RenameCustomLayout(string layoutId, string name)
        {
            var cleanName = CleanLayoutName(name);
            if (cleanName == null)
            {
                return false;
            }

            var existing = CustomLayouts.FirstOrDefault(layout => layout.Id == layoutId);
            if (existing == null)
            {
                return false;
            }

            var renamed = existing.Clone();
            renamed.Name = cleanName;
            renamed.UpdatedAt = DateTimeOffset.UtcNow;
            var candidate = CopyDocument();
            candidate.CustomLayouts[CustomLayouts.IndexOf(existing)] = renamed;
            SaveDocument(candidate);
            return true;
        }

        public bool DeleteCustomLayout(string layoutId)
        {
            var existing = CustomLayouts.FirstOrDefault(layout => layout.Id == layoutId);
            if (existing == null)
            {
                return false;
            }

            var candidate = CopyDocument();
            candidate.CustomLayouts.Remove(existing);
            if (candidate.ActiveLayoutId == layoutId)
            {
                candidate.ActiveLayoutId = BuiltInLayouts.FirstOrDefault()?.Id;
            }

            SaveDocument(candidate);
            return true;
        }

        public void ResetCustomLayouts()
        {
            SaveDocument(new LayoutPresetDocument { ActiveLayoutId = BuiltInLayouts.FirstOrDefault()?.Id });
        }

        private LayoutPresetDocument CopyDocument()
        {
            return new LayoutPresetDocument
            {
                ActiveLayoutId = _document.ActiveLayoutId,
                CustomLayouts = new List<LayoutPreset>(CustomLayouts)
            };
        }

        private static string GetDefaultLayoutPath()
        {
            return Path.Combine(ConfigService.DefaultDataDirectory, "layouts.json");
        }

        private LayoutPresetDocument LoadDocument()
        {
            try
            {
                var json = ReadLayoutFile();
                if (json == null)
                {
                    return new LayoutPresetDocument();
                }

                var document = JsonSerializer.Deserialize<LayoutPresetDocument>(json);
                if (document == null || document.SchemaVersion > LayoutSchemaVersion)
                {
                    throw new JsonException();
                }
                var layouts = document.CustomLayouts ?? new List<LayoutPreset>();
                foreach (var layout in layouts)
                {
                    if (layout == null)
                    {
                        throw new JsonException();
                    }
                    Normalize(layout);
                }
                document.CustomLayouts = layouts
                    .Where(layout => !string.IsNullOrWhiteSpace(layout.Id))
                    .Take(MaxCustomLayouts)
                    .ToList();
                _loadedJson = json;
                return document;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                LoadError = string.Format(LocalizationService.Get("LayoutFileLoadFailed"), _layoutPath);
                return new LayoutPresetDocument();
            }
        }

        private string? ReadLayoutFile()
        {
            try
            {
                return File.ReadAllText(_layoutPath);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return null;
            }
        }

        private void SaveDocument(LayoutPresetDocument candidate)
        {
            if (LoadError != null)
            {
                throw new IOException(LoadError);
            }

            var folder = Path.GetDirectoryName(_layoutPath)!;
            var tempPath = Path.Combine(folder, $".layouts.{Guid.NewGuid():N}.tmp");
            var json = JsonSerializer.Serialize(candidate, new JsonSerializerOptions { WriteIndented = true });
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(tempPath, json);
                if (!string.Equals(ReadLayoutFile(), _loadedJson, StringComparison.Ordinal))
                {
                    throw new IOException(LocalizationService.Get("LayoutFileChanged"));
                }

                File.Move(tempPath, _layoutPath, overwrite: true);
                _loadedJson = json;
                _document = candidate;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new IOException(string.Format(LocalizationService.Get("LayoutFileSaveFailed"), _layoutPath, ex.Message), ex);
            }
            finally
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine(ex.Message);
                }
            }
        }

        private string CreateCustomLayoutId()
        {
            var index = 1;
            string id;
            do
            {
                id = $"custom-layout-{index}";
                index++;
            }
            while (CustomLayouts.Any(layout => layout.Id == id));

            return id;
        }

        private string CreateCustomLayoutName()
        {
            var index = 1;
            string name;
            do
            {
                name = $"Custom {index}";
                index++;
            }
            while (CustomLayouts.Any(layout => string.Equals(layout.Name, name, StringComparison.OrdinalIgnoreCase)));

            return name;
        }

        private static string? CleanLayoutName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            var trimmed = name.Trim();
            return trimmed.Length > 24 ? trimmed[..24] : trimmed;
        }

        private static List<LayoutPreset> CreateBuiltInLayouts()
        {
            return new List<LayoutPreset>
            {
                new()
                {
                    Id = "classic-vertical-history",
                    Name = "Classic",
                    Kind = LayoutPresetKind.BuiltIn,
                    InputOutputOrientation = InputOutputOrientation.Vertical,
                    InputRatio = 0.5,
                    OutputRatio = 0.5,
                    HistoryVisible = true,
                    HistoryWidth = 324,
                    WindowWidth = 1280,
                    WindowHeight = 760
                },
                new()
                {
                    Id = "compare-horizontal-history",
                    Name = "Compare",
                    Kind = LayoutPresetKind.BuiltIn,
                    InputOutputOrientation = InputOutputOrientation.Horizontal,
                    InputRatio = 0.5,
                    OutputRatio = 0.5,
                    HistoryVisible = true,
                    HistoryWidth = 324,
                    WindowWidth = 1280,
                    WindowHeight = 760
                },
                new()
                {
                    Id = "output-focused",
                    Name = "Output",
                    Kind = LayoutPresetKind.BuiltIn,
                    InputOutputOrientation = InputOutputOrientation.Vertical,
                    InputRatio = 0.35,
                    OutputRatio = 0.65,
                    HistoryVisible = true,
                    HistoryWidth = 260,
                    WindowWidth = 1160,
                    WindowHeight = 740
                },
                new()
                {
                    Id = "history-focused",
                    Name = "History",
                    Kind = LayoutPresetKind.BuiltIn,
                    InputOutputOrientation = InputOutputOrientation.Vertical,
                    InputRatio = 0.45,
                    OutputRatio = 0.55,
                    HistoryVisible = true,
                    HistoryWidth = 390,
                    WindowWidth = 1240,
                    WindowHeight = 740
                },
                new()
                {
                    Id = "compact",
                    Name = "Compact",
                    Kind = LayoutPresetKind.BuiltIn,
                    InputOutputOrientation = InputOutputOrientation.Vertical,
                    InputRatio = 0.45,
                    OutputRatio = 0.55,
                    HistoryVisible = false,
                    HistoryWidth = 260,
                    WindowWidth = 760,
                    WindowHeight = 520
                },
                new()
                {
                    Id = "input-focused",
                    Name = "Focus",
                    Kind = LayoutPresetKind.BuiltIn,
                    InputOutputOrientation = InputOutputOrientation.Horizontal,
                    InputRatio = .62,
                    OutputRatio = .38,
                    HistoryVisible = false,
                    HistoryWidth = 324,
                    WindowWidth = 1280,
                    WindowHeight = 760
                }
            };
        }

        private static void Normalize(LayoutPreset layout)
        {
            layout.InputRatio = Clamp(layout.InputRatio, 0.2, 0.8);
            layout.OutputRatio = Clamp(layout.OutputRatio, 0.2, 0.8);
            var total = layout.InputRatio + layout.OutputRatio;
            if (total <= 0)
            {
                layout.InputRatio = 0.5;
                layout.OutputRatio = 0.5;
            }
            else
            {
                layout.InputRatio /= total;
                layout.OutputRatio /= total;
            }

            layout.HistoryWidth = Clamp(layout.HistoryWidth, 200, 480);
            layout.WindowWidth = Clamp(layout.WindowWidth, 720, 1600);
            layout.WindowHeight = Clamp(layout.WindowHeight, 480, 1000);
            layout.HistoryPlacement = HistoryPlacement.Right;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return min;
            }
            return Math.Min(Math.Max(value, min), max);
        }

        private class LayoutPresetDocument
        {
            public int SchemaVersion { get; set; } = LayoutSchemaVersion;
            public string? ActiveLayoutId { get; set; }
            public List<LayoutPreset> CustomLayouts { get; set; } = new();
        }
    }
}
