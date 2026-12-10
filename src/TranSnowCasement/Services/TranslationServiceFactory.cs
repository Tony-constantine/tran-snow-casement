using System.Collections.Generic;
using System.Linq;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services
{
    public static class TranslationServiceFactory
    {
        public static ITranslationService Create(AppConfig config, string provider)
        {
            ConfigService.NormalizeProviderSettings(config);
            var providerConfig = config.Providers.FirstOrDefault(option =>
                    string.Equals(option.Name, provider, System.StringComparison.OrdinalIgnoreCase))
                ?? config.Providers.First();

            if (providerConfig.ProviderType == TranslationProviderTypes.Ollama)
            {
                return new OllamaService(providerConfig.BaseUrl);
            }

            return new OpenAiCompatibleService(providerConfig.BaseUrl, providerConfig.ApiKey);
        }

        public static IReadOnlyList<ModelOption> GetConfiguredModels(AppConfig config)
        {
            ConfigService.NormalizeProviderSettings(config);
            return config.Providers
                .Select(provider => new ModelOption
                {
                    Name = provider.Model,
                    Provider = provider.Name,
                    IsSaved = true
                })
                .ToList();
        }

    }
}
