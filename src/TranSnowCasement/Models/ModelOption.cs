using System.Windows.Media;

namespace TranSnowCasement.Models
{
    public class ModelOption
    {
        public string Name { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public bool IsSaved { get; set; }

        public string DisplayName => Name;
        
        // For visual distinction
        public string DisplayText => IsSaved ? Name : $"{Name} (Unsaved)";
        public Brush DisplayColor => IsSaved ? Brushes.Black : Brushes.Gray;
        public string IconKind => IsSaved ? "ContentSave" : "Pencil"; // If using MaterialDesign, otherwise ignored
    }
}