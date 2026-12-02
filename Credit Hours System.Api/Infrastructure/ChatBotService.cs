using Microsoft.Extensions.Options;
using System.Net.Http.Headers;
using System.Text.Json.Serialization;

namespace CHS.Api.Infrastructure
{
    public sealed class OpenAIOptions
    {
        /// <summary>Keep this out of source control: set it with user secrets, an environment variable or Key Vault.</summary>
        public string? ApiKey { get; set; }
        public string Model { get; set; } = "gpt-4o-mini";
        public string BaseUrl { get; set; } = "https://api.openai.com/v1/";
        public int MaxTokens { get; set; } = 300;
        public string SystemPrompt { get; set; } =
            "You are a helpful assistant for a university credit-hour registration system. " +
            "Answer questions about courses, registration, credit hours and GPA briefly and clearly.";
    }

    public sealed class ChatBotUnavailableException : Exception
    {
        public ChatBotUnavailableException(string message) : base(message) { }
    }

    /// <summary>Typed HttpClient that calls the OpenAI Chat Completions API.</summary>
    public sealed class ChatBotService
    {
        private readonly HttpClient httpClient;
        private readonly OpenAIOptions options;
        private readonly ILogger<ChatBotService> logger;

        public ChatBotService(HttpClient httpClient, IOptions<OpenAIOptions> options, ILogger<ChatBotService> logger)
        {
            this.httpClient = httpClient;
            this.options = options.Value;
            this.logger = logger;
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(options.ApiKey);

        public async Task<string> AskAsync(string message, CancellationToken ct)
        {
            if (!IsConfigured)
                throw new ChatBotUnavailableException("The chatbot is not configured.");

            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(options.BaseUrl), "chat/completions"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);
            request.Content = JsonContent.Create(new
            {
                model = options.Model,
                max_tokens = options.MaxTokens,
                messages = new[]
                {
                    new { role = "system", content = options.SystemPrompt },
                    new { role = "user", content = message }
                }
            });

            using var response = await httpClient.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("OpenAI request failed with {StatusCode}.", (int)response.StatusCode);
                throw new ChatBotUnavailableException("The chatbot is temporarily unavailable.");
            }

            var body = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(cancellationToken: ct);
            return body?.Choices?.FirstOrDefault()?.Message?.Content?.Trim() ?? string.Empty;
        }

        private sealed class ChatCompletionResponse
        {
            [JsonPropertyName("choices")] public List<Choice>? Choices { get; set; }
        }

        private sealed class Choice
        {
            [JsonPropertyName("message")] public ChoiceMessage? Message { get; set; }
        }

        private sealed class ChoiceMessage
        {
            [JsonPropertyName("content")] public string? Content { get; set; }
        }
    }
}
