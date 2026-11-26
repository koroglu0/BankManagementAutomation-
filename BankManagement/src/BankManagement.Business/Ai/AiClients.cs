using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BankManagement.Entities;
using BankManagement.Entities.Enums;
using BankManagement.Entities.Exceptions;

namespace BankManagement.Business.Ai;

/// <summary>
/// Yapay zeka sağlayıcı ayarları. API anahtarı repoya girmez:
/// ortam değişkeni veya user-secrets üzerinden verilir.
/// </summary>
public sealed class AiSettings
{
    /// <summary>"Claude", "Gemini" veya "Ollama".</summary>
    public string Provider { get; set; } = "Claude";

    /// <summary>Boşsa sağlayıcının varsayılan modeli kullanılır.</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>Boşsa sağlayıcının varsayılan adresi kullanılır.</summary>
    public string? BaseUrl { get; set; }

    public string? ApiKey { get; set; }

    public int TimeoutSeconds { get; set; } = 120;

    public int MaxTokens { get; set; } = 16000;

    /// <summary>
    /// BANK_AI_PROVIDER, BANK_AI_MODEL, BANK_AI_BASE_URL, BANK_AI_API_KEY, BANK_AI_TIMEOUT ortam değişkenlerinden okur.
    /// Anahtar verilmemişse sağlayıcıya göre ANTHROPIC_API_KEY / GEMINI_API_KEY denenir.
    /// </summary>
    public static AiSettings FromEnvironment()
    {
        var provider = Environment.GetEnvironmentVariable("BANK_AI_PROVIDER") ?? "Claude";
        var settings = new AiSettings
        {
            Provider = provider,
            Model = Environment.GetEnvironmentVariable("BANK_AI_MODEL") ?? string.Empty,
            BaseUrl = Environment.GetEnvironmentVariable("BANK_AI_BASE_URL"),
            ApiKey = Environment.GetEnvironmentVariable("BANK_AI_API_KEY")
        };

        settings.ApiKey ??= provider.ToLowerInvariant() switch
        {
            "claude" or "anthropic" => Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"),
            "gemini" or "google" => Environment.GetEnvironmentVariable("GEMINI_API_KEY"),
            _ => null
        };

        if (int.TryParse(Environment.GetEnvironmentVariable("BANK_AI_TIMEOUT"), out var timeout) && timeout > 0)
            settings.TimeoutSeconds = timeout;

        return settings;
    }
}

/// <summary>Sağlayıcıdan bağımsız sohbet tamamlama sözleşmesi.</summary>
public interface IAiClient
{
    string ProviderName { get; }

    /// <summary>Kullanılan model (denetim / risk kaydı için).</summary>
    string ModelName { get; }

    Task<string> Complete(string systemPrompt, IEnumerable<AiMessage> messages, CancellationToken cancellationToken = default);
}

/// <summary>
/// HTTP tabanlı istemcilerin şablonu (Template Method): istek kur → gönder → yanıtı ayrıştır.
/// Ağ / HTTP / ayrıştırma hataları <see cref="AiServiceException"/>'a çevrilir.
/// </summary>
public abstract class HttpAiClientBase : IAiClient
{
    protected HttpAiClientBase(HttpClient http, AiSettings settings)
    {
        Http = http;
        Settings = settings;
    }

    protected HttpClient Http { get; }
    protected AiSettings Settings { get; }

    public abstract string ProviderName { get; }

    protected abstract string DefaultModel { get; }

    protected abstract string DefaultBaseUrl { get; }

    public string ModelName => string.IsNullOrWhiteSpace(Settings.Model) ? DefaultModel : Settings.Model;

    protected string BaseUrl => (string.IsNullOrWhiteSpace(Settings.BaseUrl) ? DefaultBaseUrl : Settings.BaseUrl).TrimEnd('/');

    public async Task<string> Complete(string systemPrompt, IEnumerable<AiMessage> messages, CancellationToken cancellationToken = default)
    {
        var list = messages.ToList();
        if (list.Count == 0)
            throw new AiServiceException(ProviderName, "Gönderilecek mesaj yok.");

        using var request = BuildRequest(systemPrompt, list);
        string body;
        try
        {
            using var response = await Http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new AiServiceException(ProviderName, $"HTTP {(int)response.StatusCode}: {ExtractError(body)}");
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AiServiceException(ProviderName, $"Yanıt {Settings.TimeoutSeconds} saniye içinde gelmedi (zaman aşımı).", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new AiServiceException(ProviderName, $"Servise bağlanılamadı: {ex.Message}", ex);
        }

        try
        {
            var text = ParseResponse(body);
            if (string.IsNullOrWhiteSpace(text))
                throw new AiServiceException(ProviderName, "Boş yanıt döndü.");
            return text.Trim();
        }
        catch (JsonException ex)
        {
            throw new AiServiceException(ProviderName, "Yanıt ayrıştırılamadı.", ex);
        }
    }

    protected abstract HttpRequestMessage BuildRequest(string systemPrompt, IReadOnlyList<AiMessage> messages);

    protected abstract string ParseResponse(string json);

    protected static StringContent JsonContent(JsonNode node) =>
        new(node.ToJsonString(), Encoding.UTF8, "application/json");

    protected string RequireApiKey() =>
        string.IsNullOrWhiteSpace(Settings.ApiKey)
            ? throw new AiServiceException(ProviderName, "API anahtarı tanımlı değil (BANK_AI_API_KEY).")
            : Settings.ApiKey;

    /// <summary>Hata gövdesinden kısa ve anlamlı bir mesaj çıkarır.</summary>
    private static string ExtractError(string body)
    {
        try
        {
            var node = JsonNode.Parse(body);
            var message = node?["error"]?["message"]?.GetValue<string>()
                          ?? node?["error"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(message)) return message;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        return body.Length > 300 ? body[..300] : body;
    }
}

/// <summary>Anthropic Claude — Messages API (POST /v1/messages).</summary>
public sealed class ClaudeAiClient : HttpAiClientBase
{
    private const string ApiVersion = "2026-10-21";
    private const string FallbackBeta = "server-side-fallback-2026-07-01";

    /// <summary>Güvenlik reddinde sunucu tarafı yedek modele geçişi destekleyen modeller.</summary>
    private static readonly HashSet<string> FallbackModels = new(StringComparer.OrdinalIgnoreCase)
    {
        "claude-opus-5-5", "claude-opus-5", "claude-sonnet-5-5", "claude-fable-5-2", "claude-fable-5-1"
    };

    public ClaudeAiClient(HttpClient http, AiSettings settings) : base(http, settings) { }

    public override string ProviderName => "Claude";
    protected override string DefaultModel => "claude-opus-5-5";
    protected override string DefaultBaseUrl => "https://api.anthropic.com";

    protected override HttpRequestMessage BuildRequest(string systemPrompt, IReadOnlyList<AiMessage> messages)
    {
        var useFallback = FallbackModels.Contains(ModelName);
        var body = new JsonObject
        {
            ["model"] = ModelName,
            ["max_tokens"] = Settings.MaxTokens,
            ["system"] = systemPrompt,
            ["messages"] = new JsonArray(messages.Select(m => (JsonNode)new JsonObject
            {
                ["role"] = m.Role == AiMessageRole.User ? "user" : "assistant",
                ["content"] = m.Content
            }).ToArray())
        };
        if (useFallback) body["fallbacks"] = "default";

        var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/v1/messages") { Content = JsonContent(body) };
        request.Headers.Add("x-api-key", RequireApiKey());
        request.Headers.Add("anthropic-version", ApiVersion);
        if (useFallback) request.Headers.Add("anthropic-beta", FallbackBeta);
        return request;
    }

    protected override string ParseResponse(string json)
    {
        var root = JsonNode.Parse(json) ?? throw new JsonException("Boş JSON");
        if (root["stop_reason"]?.GetValue<string>() == "refusal")
            throw new AiServiceException(ProviderName, "Model bu isteği güvenlik politikası gereği yanıtlamadı.");

        var parts = root["content"]?.AsArray()
                        .Where(b => b?["type"]?.GetValue<string>() == "text")
                        .Select(b => b!["text"]!.GetValue<string>())
                    ?? Enumerable.Empty<string>();
        return string.Concat(parts);
    }
}

/// <summary>Google Gemini — generateContent.</summary>
public sealed class GeminiAiClient : HttpAiClientBase
{
    public GeminiAiClient(HttpClient http, AiSettings settings) : base(http, settings) { }

    public override string ProviderName => "Gemini";
    protected override string DefaultModel => "gemini-2.5-flash";
    protected override string DefaultBaseUrl => "https://generativelanguage.googleapis.com";

    protected override HttpRequestMessage BuildRequest(string systemPrompt, IReadOnlyList<AiMessage> messages)
    {
        var body = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = systemPrompt }) },
            ["contents"] = new JsonArray(messages.Select(m => (JsonNode)new JsonObject
            {
                ["role"] = m.Role == AiMessageRole.User ? "user" : "model",
                ["parts"] = new JsonArray(new JsonObject { ["text"] = m.Content })
            }).ToArray()),
            ["generationConfig"] = new JsonObject { ["maxOutputTokens"] = Settings.MaxTokens }
        };

        var url = $"{BaseUrl}/v1beta/models/{Uri.EscapeDataString(ModelName)}:generateContent";
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent(body) };
        request.Headers.Add("x-goog-api-key", RequireApiKey());
        return request;
    }

    protected override string ParseResponse(string json)
    {
        var root = JsonNode.Parse(json) ?? throw new JsonException("Boş JSON");
        var parts = root["candidates"]?[0]?["content"]?["parts"]?.AsArray()
                        .Select(p => p?["text"]?.GetValue<string>() ?? string.Empty)
                    ?? Enumerable.Empty<string>();
        return string.Concat(parts);
    }
}

/// <summary>Yerel LLM — Ollama /api/chat (API anahtarı gerekmez).</summary>
public sealed class OllamaAiClient : HttpAiClientBase
{
    public OllamaAiClient(HttpClient http, AiSettings settings) : base(http, settings) { }

    public override string ProviderName => "Ollama";
    protected override string DefaultModel => "llama3.1";
    protected override string DefaultBaseUrl => "http://localhost:11434";

    protected override HttpRequestMessage BuildRequest(string systemPrompt, IReadOnlyList<AiMessage> messages)
    {
        var all = new List<JsonNode> { new JsonObject { ["role"] = "system", ["content"] = systemPrompt } };
        all.AddRange(messages.Select(m => (JsonNode)new JsonObject
        {
            ["role"] = m.Role == AiMessageRole.User ? "user" : "assistant",
            ["content"] = m.Content
        }));

        var body = new JsonObject
        {
            ["model"] = ModelName,
            ["stream"] = false,
            ["messages"] = new JsonArray(all.ToArray())
        };

        var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/chat") { Content = JsonContent(body) };
        if (!string.IsNullOrWhiteSpace(Settings.ApiKey))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Settings.ApiKey);
        return request;
    }

    protected override string ParseResponse(string json)
    {
        var root = JsonNode.Parse(json) ?? throw new JsonException("Boş JSON");
        return root["message"]?["content"]?.GetValue<string>() ?? string.Empty;
    }
}

/// <summary>Ayarlara göre doğru istemciyi üretir (Factory).</summary>
public static class AiClientFactory
{
    // Soket tükenmesini önlemek için tek bir paylaşılan handler.
    private static readonly SocketsHttpHandler SharedHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    };

    public static IAiClient Create(AiSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var http = new HttpClient(SharedHandler, disposeHandler: false)
        {
            Timeout = TimeSpan.FromSeconds(Math.Max(10, settings.TimeoutSeconds))
        };

        return (settings.Provider ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "claude" or "anthropic" => new ClaudeAiClient(http, settings),
            "gemini" or "google" => new GeminiAiClient(http, settings),
            "ollama" or "local" => new OllamaAiClient(http, settings),
            _ => throw new AiServiceException(settings.Provider ?? "?", "Desteklenmeyen yapay zeka sağlayıcısı. Geçerli değerler: Claude, Gemini, Ollama.")
        };
    }
}
