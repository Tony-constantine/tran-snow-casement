using System.Threading.Tasks;
using TranSnowCasement.Models;

namespace TranSnowCasement.Services
{
    public interface ITranslationService
    {
        Task<TranslationResult> TranslateAsync(TranslationRequest request);
    }
}
