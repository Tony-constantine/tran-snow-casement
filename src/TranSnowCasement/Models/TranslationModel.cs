using System;

namespace TranSnowCasement.Models
{
    public class TranslationRequest
    {
        public Action<string>? Preview { get; init; }
        public System.Threading.CancellationToken Cancellation { get; init; }
        public string SourceText { get; set; } = string.Empty;
        public string TargetLanguage { get; set; } = "Chinese";
        public string Provider { get; set; } = "Ollama";
        public string Model { get; set; } = "llama3";
    }

    public class TranslationResult
    {
        public string TranslatedText { get; set; } = string.Empty;
        public string Error { get; set; } = string.Empty;
        public bool IsSuccess => string.IsNullOrEmpty(Error);
    }

    public class HistoryItem
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public string? DateHeading { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string ProviderIcon { get; set; } = "";
        public string SourcePreview => SingleLine(SourceText);
        public string TranslationPreview => SingleLine(TranslatedText);
        private static string SingleLine(string? value) => (value ?? string.Empty).ReplaceLineEndings(" ");
        public long Id { get; set; }
        public string SourceText { get; set; } = string.Empty;
        public string SourceLanguage { get; set; } = "auto";
        public string TranslatedText { get; set; } = string.Empty;
        public string TargetLanguage { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class OperationHistoryItem
    {
        public long Id { get; set; }
        public DateTime OperationTime { get; set; }
        public string OperationType { get; set; } = string.Empty;
        public string SqlText { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
}
