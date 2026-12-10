using System;

namespace TranSnowCasement.Models
{
    public enum LayoutPresetKind
    {
        BuiltIn,
        Custom
    }

    public enum InputOutputOrientation
    {
        Vertical,
        Horizontal
    }

    public enum HistoryPlacement
    {
        Right
    }

    public class LayoutPreset
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public LayoutPresetKind Kind { get; set; }
        public InputOutputOrientation InputOutputOrientation { get; set; } = InputOutputOrientation.Vertical;
        public double InputRatio { get; set; } = 0.5;
        public double OutputRatio { get; set; } = 0.5;
        public bool HistoryVisible { get; set; } = true;
        public double HistoryWidth { get; set; } = 260;
        public HistoryPlacement HistoryPlacement { get; set; } = HistoryPlacement.Right;
        public double WindowWidth { get; set; } = 900;
        public double WindowHeight { get; set; } = 560;
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

        public LayoutPreset Clone()
        {
            return new LayoutPreset
            {
                Id = Id,
                Name = Name,
                Kind = Kind,
                InputOutputOrientation = InputOutputOrientation,
                InputRatio = InputRatio,
                OutputRatio = OutputRatio,
                HistoryVisible = HistoryVisible,
                HistoryWidth = HistoryWidth,
                HistoryPlacement = HistoryPlacement,
                WindowWidth = WindowWidth,
                WindowHeight = WindowHeight,
                CreatedAt = CreatedAt,
                UpdatedAt = UpdatedAt
            };
        }
    }
}
