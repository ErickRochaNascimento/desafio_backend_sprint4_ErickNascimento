using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace LocadoraAPI.IA;

public record ResultadoModelo(string Texto, int? TokensEntrada, int? TokensSaida);

/// <summary>
/// Contrato do provedor de modelo de linguagem. A implementação atual usa
/// as ferramentas do Google (API Gemini); trocar de provedor não exige
/// alterar os serviços que consomem esta interface.
/// </summary>
public interface IProvedorIa
{
    bool Configurado { get; }
    string Modelo { get; }
    Task<ResultadoModelo?> GerarTextoAsync(string prompt, CancellationToken ct = default);
}

/// <summary>
/// Provedor Google Gemini via HttpClient (generativelanguage.googleapis.com).
/// A chave vem apenas da configuração/variável de ambiente Ia__ApiKey e
/// nunca fica no código nem no repositório. Sem chave ou em qualquer falha,
/// retorna null para o chamador usar o texto determinístico de fallback.
/// </summary>
public class GeminiProvedorIa : IProvedorIa
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly ILogger<GeminiProvedorIa> _logger;

    public GeminiProvedorIa(HttpClient http, IConfiguration config, ILogger<GeminiProvedorIa> logger)
    {
        _http = http;
        _config = config;
        _logger = logger;
    }

    public string Modelo => _config["Ia:Modelo"] ?? "gemini-3.5-flash-lite";

    public bool Configurado => !string.IsNullOrWhiteSpace(_config["Ia:ApiKey"]);

    public async Task<ResultadoModelo?> GerarTextoAsync(string prompt, CancellationToken ct = default)
    {
        var chave = _config["Ia:ApiKey"];
        if (string.IsNullOrWhiteSpace(chave)) return null;

        try
        {
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Modelo}:generateContent";
            var corpo = new
            {
                contents = new[]
                {
                    new { parts = new[] { new { text = prompt } } }
                },
                generationConfig = new { temperature = 0.2, maxOutputTokens = 800 }
            };

            using var requisicao = new HttpRequestMessage(HttpMethod.Post, url);
            requisicao.Headers.Add("x-goog-api-key", chave);
            requisicao.Content = new StringContent(
                JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json");
            requisicao.Content.Headers.ContentType =
                new MediaTypeHeaderValue("application/json");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));

            using var resposta = await _http.SendAsync(requisicao, timeout.Token);
            if (!resposta.IsSuccessStatusCode)
            {
                _logger.LogWarning("Gemini respondeu HTTP {Status}.", (int)resposta.StatusCode);
                return null;
            }

            var json = await resposta.Content.ReadAsStringAsync(timeout.Token);
            using var doc = JsonDocument.Parse(json);
            var raiz = doc.RootElement;

            var texto = raiz
                .GetProperty("candidates")[0]
                .GetProperty("content")
                .GetProperty("parts")[0]
                .GetProperty("text")
                .GetString();

            if (string.IsNullOrWhiteSpace(texto)) return null;

            int? tokensEntrada = null, tokensSaida = null;
            if (raiz.TryGetProperty("usageMetadata", out var uso))
            {
                if (uso.TryGetProperty("promptTokenCount", out var pe)) tokensEntrada = pe.GetInt32();
                if (uso.TryGetProperty("candidatesTokenCount", out var ps)) tokensSaida = ps.GetInt32();
            }

            return new ResultadoModelo(texto.Trim(), tokensEntrada, tokensSaida);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Falha ao chamar o provedor de IA; usando fallback.");
            return null;
        }
    }
}
