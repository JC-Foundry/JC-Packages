using MailKit;
using Microsoft.Extensions.Logging;

namespace JC.Communication.Email.Helpers;

internal static class MailServiceExtensions
{
    /// <summary>
    /// Disconnects after a successful send. The email has gone, so a failure here must not be reported as a failed send.
    /// </summary>
    internal static async Task DisconnectAfterSendAsync(this IMailService client, ILogger logger)
    {
        try
        {
            await client.DisconnectAsync(true, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The email was sent, but disconnecting from the mail server failed.");
        }
    }
}
