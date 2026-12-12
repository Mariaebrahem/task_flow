namespace TaskFlow.Web.Services;

public interface IEmailSender
{
    Task SendEmailAsync(string recipientEmail, string subject, string htmlMessage);
}
