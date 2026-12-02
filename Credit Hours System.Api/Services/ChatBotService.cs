using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Credit_Hours_System.Api.Services
{
    public sealed class OpenAIOptions
    {
        /// <summary>Keep this out of source control: set it with user secrets or an environment variable.</summary>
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

        public ChatBotService(HttpClient httpClient, Microsoft.Extensions.Options.IOptions<OpenAIOptions> options, ILogger<ChatBotService> logger)
        {
            this.httpClient = httpClient;
            this.options = options.Value;
            this.logger = logger;
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(options.ApiKey);

        public async Task<string> AskAsync(string message, CancellationToken cancellationToken)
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

            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync(cancellationToken);
                logger.LogWarning("OpenAI request failed with {StatusCode}: {Error}", (int)response.StatusCode, error);
                throw new ChatBotUnavailableException("The chatbot is temporarily unavailable.");
            }

            var body = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(cancellationToken: cancellationToken);
            return body?.Choices?.FirstOrDefault()?.Message?.Content?.Trim() ?? string.Empty;
        }

        private sealed class ChatCompletionResponse
        {
            [JsonPropertyName("choices")]
            public List<Choice>? Choices { get; set; }
        }

        private sealed class Choice
        {
            [JsonPropertyName("message")]
            public ChoiceMessage? Message { get; set; }
        }

        private sealed class ChoiceMessage
        {
            [JsonPropertyName("content")]
            public string? Content { get; set; }
        }
    }
}
