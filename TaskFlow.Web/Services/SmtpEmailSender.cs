using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;

namespace TaskFlow.Web.Services;

public sealed class SmtpEmailSender : IEmailSender
{
    private readonly string _smtpServer;
    private readonly int _port;
    private readonly string _senderName;
    private readonly string _senderEmail;
    private readonly string _password;

    public SmtpEmailSender(IConfiguration configuration)
    {
        _smtpServer = GetRequiredSetting(configuration, "EmailSettings:SmtpServer");
        _senderName = GetRequiredSetting(configuration, "EmailSettings:SenderName");
        _senderEmail = GetRequiredSetting(configuration, "EmailSettings:SenderEmail");
        _password = GetRequiredSetting(configuration, "EmailSettings:Password");

        var portValue = GetRequiredSetting(configuration, "EmailSettings:Port");
        if (!int.TryParse(portValue, out _port) || _port is < 1 or > 65535)
        {
            throw new InvalidOperationException("EmailSettings:Port must be a valid TCP port.");
        }
    }

    public async Task SendEmailAsync(string recipientEmail, string subject, string htmlMessage)
    {
        using var message = new MailMessage
        {
            From = new MailAddress(_senderEmail, _senderName),
            Subject = subject,
            Body = htmlMessage,
            IsBodyHtml = true
        };
        message.To.Add(new MailAddress(recipientEmail));

        using var client = new SmtpClient(_smtpServer, _port)
        {
            EnableSsl = true,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(_senderEmail, _password)
        };

        await client.SendMailAsync(message);
    }

    private static string GetRequiredSetting(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Configuration setting '{key}' is required to send email.");
        }

        return value;
    }
}
