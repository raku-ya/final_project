using Azure;
using Azure.Communication.Email;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Options;
using System.Net.Http;

namespace FinalProject.Services
{
    public class AzureEmailSender: IEmailSender
    {
        private readonly EmailClient _client;
        private readonly AcsEmailOptions _options;
        private readonly ILogger<AzureEmailSender> _logger;
        
        public AzureEmailSender(
            EmailClient client,
            IOptions<AcsEmailOptions> options,
            ILogger<AzureEmailSender> logger)
        {
            _client = client;
            _options = options.Value;
            _logger = logger;
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            try
            {
                await _client.SendAsync(
                    WaitUntil.Started,            // return once accepted, don't wait for delivery
                    senderAddress: _options.SenderAddress,
                    recipientAddress: email,
                    subject: subject,
                    htmlContent: htmlMessage);
            }
            catch (RequestFailedException ex)
            {
                _logger.LogError(ex, "ACS email send failed (status {Status})", ex.Status);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "ACS email send failed due to a transport error.");
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogError(ex, "ACS email send timed out.");
            }
        }
    }
}