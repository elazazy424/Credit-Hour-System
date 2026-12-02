using CHS.BLL.Services;
using CHS.DAL;
using CHS.DAL.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CHS.Api.Infrastructure
{
    public sealed class SmtpOptions
    {
        public string? Host { get; set; }
        public int Port { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string? UserName { get; set; }
        public string? Password { get; set; }
        public string? From { get; set; }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(From);
    }

    public interface IEmailSender
    {
        Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
    }

    /// <summary>
    /// SMTP sender. Without SMTP settings, Development writes the message to the log (so reset links can be tested)
    /// and other environments fail the delivery so it is retried once SMTP is configured.
    /// </summary>
    public sealed class SmtpEmailSender : IEmailSender
    {
        private readonly SmtpOptions options;
        private readonly IHostEnvironment environment;
        private readonly ILogger<SmtpEmailSender> logger;

        public SmtpEmailSender(IOptions<SmtpOptions> options, IHostEnvironment environment, ILogger<SmtpEmailSender> logger)
        {
            this.options = options.Value;
            this.environment = environment;
            this.logger = logger;
        }

        public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
        {
            if (!options.IsConfigured)
            {
                if (environment.IsProduction())
                    throw new InvalidOperationException("SMTP is not configured.");
                logger.LogInformation("SMTP not configured. Email to {To} | {Subject} | {Body}", to, subject, body);
                return;
            }

            using var client = new SmtpClient(options.Host, options.Port) { EnableSsl = options.EnableSsl };
            if (!string.IsNullOrEmpty(options.UserName))
                client.Credentials = new NetworkCredential(options.UserName, options.Password);
            using var message = new MailMessage(options.From!, to, subject, body);
            await client.SendMailAsync(message, ct);
        }
    }

    public sealed class WebhookSubscription
    {
        public string Url { get; set; } = string.Empty;

        /// <summary>Shared secret used to sign deliveries (header X-CHS-Signature: sha256=&lt;hex HMAC of the body&gt;).</summary>
        public string Secret { get; set; } = string.Empty;

        /// <summary>Event types to send, e.g. "grades.published"; empty = all integration events.</summary>
        public List<string> Events { get; set; } = new();
    }

    public sealed class OutboxOptions
    {
        public int PollSeconds { get; set; } = 5;
        public int BatchSize { get; set; } = 50;
        public int MaxAttempts { get; set; } = 8;
        public List<WebhookSubscription> Webhooks { get; set; } = new();
    }

    /// <summary>
    /// Delivers outbox messages: "email.send" through SMTP, every other type to the subscribed webhooks
    /// (LMS, finance, ...). Failed deliveries are retried with a growing delay, up to MaxAttempts.
    /// </summary>
    public sealed class OutboxDispatcher : BackgroundService
    {
        public const string HttpClientName = "webhooks";
        private readonly IServiceScopeFactory scopes;
        private readonly IHttpClientFactory httpClients;
        private readonly OutboxOptions options;
        private readonly TimeProvider clock;
        private readonly ILogger<OutboxDispatcher> logger;

        public OutboxDispatcher(IServiceScopeFactory scopes, IHttpClientFactory httpClients, IOptions<OutboxOptions> options,
            TimeProvider clock, ILogger<OutboxDispatcher> logger)
        {
            this.scopes = scopes;
            this.httpClients = httpClients;
            this.options = options.Value;
            this.clock = clock;
            this.logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.PollSeconds)));
            do
            {
                try
                {
                    await DispatchPendingAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Outbox dispatch failed; retrying on the next poll.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }

        public async Task<int> DispatchPendingAsync(CancellationToken ct)
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var email = scope.ServiceProvider.GetRequiredService<IEmailSender>();

            var pending = await db.OutboxMessages
                .Where(m => m.ProcessedAt == null && m.Attempts < options.MaxAttempts)
                .OrderBy(m => m.Id).Take(options.BatchSize).ToListAsync(ct);

            var now = clock.GetUtcNow();
            var sent = 0;
            foreach (var message in pending)
            {
                // Back off: wait 2^attempts × 10 s after the first failure.
                if (message.Attempts > 0 && message.OccurredAt.AddSeconds(10 * Math.Pow(2, message.Attempts)) > now)
                    continue;

                try
                {
                    if (message.Type == OutboxTypes.Email)
                    {
                        var mail = JsonSerializer.Deserialize<EmailMessage>(message.Payload, JsonSerializerOptions.Web)!;
                        await email.SendAsync(mail.To, mail.Subject, mail.Body, ct);
                    }
                    else
                    {
                        await SendWebhooksAsync(message, ct);
                    }
                    message.ProcessedAt = clock.GetUtcNow();
                    message.LastError = null;
                    sent++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    message.Attempts++;
                    message.LastError = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                    logger.LogWarning("Outbox message {Id} ({Type}) failed (attempt {Attempt}): {Error}",
                        message.Id, message.Type, message.Attempts, message.LastError);
                }
            }

            await db.SaveChangesAsync(ct);
            return sent;
        }

        private async Task SendWebhooksAsync(OutboxMessage message, CancellationToken ct)
        {
            var targets = options.Webhooks.Where(w => w.Events.Count == 0 || w.Events.Contains(message.Type, StringComparer.OrdinalIgnoreCase)).ToList();
            if (targets.Count == 0)
                return;

            var body = JsonSerializer.Serialize(new
            {
                id = message.Id,
                type = message.Type,
                occurredAt = message.OccurredAt,
                data = JsonDocument.Parse(message.Payload).RootElement
            }, JsonSerializerOptions.Web);

            var client = httpClients.CreateClient(HttpClientName);
            foreach (var target in targets)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, target.Url)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                request.Headers.Add("X-CHS-Event", message.Type);
                request.Headers.Add("X-CHS-Delivery", message.Id.ToString());
                request.Headers.Add("X-CHS-Signature", "sha256=" + Sign(body, target.Secret));

                using var response = await client.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                    throw new HttpRequestException($"Webhook {target.Url} answered {(int)response.StatusCode}.");
            }
        }

        /// <summary>Hex HMAC-SHA256 of the body; receivers recompute it with the shared secret to verify the sender.</summary>
        public static string Sign(string body, string secret) =>
            Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
    }
}
