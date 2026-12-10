using System;
using System.Collections.Generic;
using System.Linq;

namespace TranSnowCasement.Models;

public record ProviderBrand(string Id, string DisplayName, string BaseUrl, string Protocol, params string[] Hosts)
{
    public string Icon => $"pack://application:,,,/TranSnowCasement;component/Assets/Providers/{Id}.png";
    public static IReadOnlyList<ProviderBrand> All { get; } = new[]
    {
        new ProviderBrand("generic", "自动识别 / 自定义", "", TranslationProviderTypes.OpenAiCompatible),
        new ProviderBrand("deepseek", "DeepSeek · 深度求索", "https://api.deepseek.com/v1", TranslationProviderTypes.OpenAiCompatible, "api.deepseek.com"),
        new ProviderBrand("qwen", "通义千问 · 阿里云百炼", "https://dashscope.aliyuncs.com/compatible-mode/v1", TranslationProviderTypes.OpenAiCompatible, "dashscope.aliyuncs.com", "dashscope-intl.aliyuncs.com", "dashscope-us.aliyuncs.com"),
        new ProviderBrand("siliconcloud", "硅基流动 · SiliconFlow", "https://api.siliconflow.cn/v1", TranslationProviderTypes.OpenAiCompatible, "api.siliconflow.cn", "api.siliconflow.com"),
        new ProviderBrand("doubao", "豆包 · 火山方舟", "https://ark.cn-beijing.volces.com/api/v3", TranslationProviderTypes.OpenAiCompatible, "ark.cn-beijing.volces.com"),
        new ProviderBrand("zhipu", "智谱 · GLM", "https://open.bigmodel.cn/api/paas/v4", TranslationProviderTypes.OpenAiCompatible, "open.bigmodel.cn"),
        new ProviderBrand("moonshot", "Kimi · 月之暗面", "https://api.moonshot.cn/v1", TranslationProviderTypes.OpenAiCompatible, "api.moonshot.cn", "api.moonshot.ai", "api.kimi.com"),
        new ProviderBrand("minimax", "MiniMax · 稀宇科技", "https://api.minimax.cn/v1", TranslationProviderTypes.OpenAiCompatible, "api.minimax.cn", "api.minimaxi.com", "api.minimax.io"),
        new ProviderBrand("wenxin", "文心 · 百度千帆", "https://qianfan.baidubce.com/v2", TranslationProviderTypes.OpenAiCompatible, "qianfan.baidubce.com"),
        new ProviderBrand("stepfun", "阶跃星辰 · StepFun", "https://api.stepfun.com/v1", TranslationProviderTypes.OpenAiCompatible, "api.stepfun.com"),
        new ProviderBrand("ollama", "Ollama · 本地模型", "http://localhost:11434", TranslationProviderTypes.Ollama),
        new ProviderBrand("openai", "OpenAI", "https://api.openai.com/v1", TranslationProviderTypes.OpenAiCompatible, "api.openai.com")
    };

    public static ProviderBrand Resolve(string? id, string? url, string protocol)
    {
        var selected = All.FirstOrDefault(b => b.Id == id && b.Id != "generic");
        if (selected != null) return selected;
        if (protocol == TranslationProviderTypes.Ollama) return All.First(b => b.Id == "ollama");
        var host = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "";
        return All.FirstOrDefault(b => b.Hosts.Contains(host, StringComparer.OrdinalIgnoreCase)) ?? All[0];
    }
}
