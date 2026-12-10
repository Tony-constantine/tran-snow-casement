using System;
using System.Collections.Generic;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services
{
    public class HistoryService
    {
        private readonly SqliteCacheService _cacheService;

        public HistoryService(SqliteCacheService cacheService)
        {
            _cacheService = cacheService;
        }

        public string? GetCachedTranslation(string source, string targetLanguage, string model, string? provider = null)
        {
            return _cacheService.GetCachedTranslation(source, targetLanguage, model, provider);
        }

        public IReadOnlyList<HistoryItem> GetTranslations(int page, int pageSize, string? keyword, DateTime? date, bool todayOnly, string? provider, string? model)
        {
            return _cacheService.GetHistory(page, pageSize, keyword, date, todayOnly, provider, model);
        }

        public int GetTranslationCount(string? keyword, DateTime? date, bool todayOnly, string? provider, string? model)
        {
            return _cacheService.GetHistoryCount(keyword, date, todayOnly, provider, model);
        }

        public (IReadOnlyList<HistoryItem> Items, int Total) GetTranslationPage(int page, int pageSize,
            string? keyword, DateTime? date, bool todayOnly, string? provider, string? model)
        {
            return _cacheService.GetHistoryPage(page, pageSize, keyword, date, todayOnly, provider, model);
        }

        public void AddTranslation(HistoryItem item)
        {
            _cacheService.AddHistory(item);
        }

        public void ClearTranslations()
        {
            _cacheService.ClearHistory();
        }

        public bool DeleteTranslation(long id)
        {
            return _cacheService.DeleteHistory(id);
        }

        public bool DeleteTranslations(IReadOnlyCollection<long> ids)
        {
            return _cacheService.DeleteHistoryBatch(ids);
        }

        public IReadOnlyList<string> GetProviders()
        {
            return _cacheService.GetHistoryProviders();
        }

        public IReadOnlyList<string> GetModels(string? provider)
        {
            return _cacheService.GetHistoryModels(provider);
        }

        public IReadOnlyList<OperationHistoryItem> GetOperations(int page, int pageSize)
        {
            return _cacheService.GetOperationHistory(page, pageSize);
        }

        public int GetOperationCount()
        {
            return _cacheService.GetOperationHistoryCount();
        }
    }
}
