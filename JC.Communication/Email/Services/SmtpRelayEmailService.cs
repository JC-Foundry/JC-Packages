using JC.Communication.Email.Helpers;
using JC.Communication.Email.Models;
using JC.Communication.Email.Models.Options;
using JC.Communication.Logging.Services;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace JC.Communication.Email.Services;

public class SmtpRelayEmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly EmailOptions _options;
    private readonly EmailLogService _logService;
    private readonly ILogger<SmtpRelayEmailService> _logger;

    public SmtpRelayEmailService(IConfiguration config,
        IOptions<EmailOptions> options,
        EmailLogService logService,
        ILogger<SmtpRelayEmailService> logger)
    {
        _config = config;
        _options = options.Value;
        _logService = logService;
        _logger = logger;
    }
    
    public Task<EmailSendResult> SendAsync(IEnumerable<EmailRecipient> recipients, string subject, 
        string plainBody, string? htmlBody = null, IEnumerable<EmailRecipient>? ccRecipients = null, 
        IEnumerable<EmailRecipient>? bccRecipients = null, IEnumerable<EmailAttachment>? attachments = null)
    {
        var fromAddress = _config[EmailOptions.ConfigFromAddress];
        if(string.IsNullOrEmpty(fromAddress))
            throw new InvalidOperationException("From address is not configured.");

        var message = new EmailMessage(fromAddress, htmlBody ?? string.Empty, plainBody, subject,
            recipients, ccRecipients ?? [], bccRecipients ?? []);

        if (attachments != null)
            message.WithAttachments(attachments);

        return SendAsync(message);
    }

    public async Task<EmailSendResult> SendAsync(EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        var validationErrors = message.ValidateEmailMessage(_options.MaxTotalAttachmentBytes);
        if (validationErrors != null)
        {
            var failed = new EmailSendResult(validationErrors, EmailProvider.SmtpRelay);
            await _logService.LogAsync(message, failed, cancellationToken);
            return failed;
        }

        EmailSendResult result;

        try
        {
            var msg = BuildEmail.BuildMimeMessage(message, _config);

            await using var client = new SmtpClient();
            client.Timeout = _options.TimeoutMs;
            client.SslProtocols = _options.SslProtocol;

            var socketOptions = _options.EnableSsl
                ? SecureSocketOptions.StartTls
                : SecureSocketOptions.None;

            await client.ConnectAsync(_options.Host, _options.Port,
                socketOptions, cancellationToken);

            var username = _options.UsernameRequired 
                ? _config[SmtpRelayOptions.Username]
                : null;
            var secret = _config[SmtpRelayOptions.Password]
                         ?? _config[SmtpRelayOptions.ApiKey]
                         ?? _config[SmtpRelayOptions.Secret]
                         ?? throw new InvalidOperationException("No password or API key found.");

            if (!string.IsNullOrEmpty(username))
                await client.AuthenticateAsync(username, secret, cancellationToken);
            else if (!string.IsNullOrEmpty(secret))
                await client.AuthenticateAsync("apikey", secret, cancellationToken);

            var timeStamp = DateTime.UtcNow;
            var sendResult = await client.SendAsync(msg, cancellationToken);
            await client.DisconnectAfterSendAsync(_logger);

            result = new EmailSendResult(timeStamp, EmailProvider.SmtpRelay, sendResult.ResponseText);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email to {RecipientCount} recipient(s) with subject: {Subject}",
                message.ToAddresses.Count,
                message.Subject);

            result = new EmailSendResult(ex.Message, EmailProvider.SmtpRelay);
        }

        // Not cancellable: the attempt has happened, so it must be logged.
        await _logService.LogAsync(message, result, CancellationToken.None);
        return result;
    }
}
