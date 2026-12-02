using System.Net;
using System.Net.Mail;

namespace Credit_Hours_System.Api.Services
{
    public interface IEmailSender
    {
        Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken = default);
    }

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

    /// <summary>
    /// Sends email through the SMTP server in the "Smtp" config section.
    /// When SMTP is not configured, in Development the message is written to the log so
    /// password-reset links can still be tested; in other environments it is not sent and a warning is logged.
    /// </summary>
    public sealed class SmtpEmailSender : IEmailSender
    {
        private readonly SmtpOptions options;
        private readonly IHostEnvironment environment;
        private readonly ILogger<SmtpEmailSender> logger;

        public SmtpEmailSender(Microsoft.Extensions.Options.IOptions<SmtpOptions> options, IHostEnvironment environment, ILogger<SmtpEmailSender> logger)
        {
            this.options = options.Value;
            this.environment = environment;
            this.logger = logger;
        }

        public async Task SendAsync(string to, string subject, string body, CancellationToken cancellationToken = default)
        {
            if (!options.IsConfigured)
            {
                if (environment.IsDevelopment())
                    logger.LogInformation("SMTP not configured. Email to {To} | {Subject} | {Body}", to, subject, body);
                else
                    logger.LogWarning("SMTP not configured; email '{Subject}' was not sent.", subject);
                return;
            }

            using var client = new SmtpClient(options.Host, options.Port) { EnableSsl = options.EnableSsl };
            if (!string.IsNullOrEmpty(options.UserName))
                client.Credentials = new NetworkCredential(options.UserName, options.Password);

            using var message = new MailMessage(options.From!, to, subject, body);
            await client.SendMailAsync(message, cancellationToken);
        }
    }
}
