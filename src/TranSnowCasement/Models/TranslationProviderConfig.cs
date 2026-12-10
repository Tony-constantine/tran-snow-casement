namespace TranSnowCasement.Models
{
    public static class TranslationProviderTypes
    {
        public const string OpenAiCompatible = "OpenAICompatible";
        public const string Ollama = "Ollama";
    }

    public class TranslationProviderConfig
    {
        public string BrandId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ProviderType { get; set; } = TranslationProviderTypes.OpenAiCompatible;
        public string BaseUrl { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
    }
}
