using System;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;

public class EmailService
{
    private readonly IHotelInfoService _hotelInfoService;

    private readonly bool _enabled;

    public EmailService(IHotelInfoService hotelInfoService, IConfiguration configuration, IHostEnvironment environment)
    {
        _hotelInfoService = hotelInfoService;
        _enabled = configuration.GetValue("EmailSettings:Enabled", !environment.IsDevelopment());
    }

    public bool GuestDelivery => _enabled;

    public async Task DeliverGuestAsync(string address,string subject,string body)
    {
        if(!_enabled)throw new InvalidOperationException("Mail disabled.");
        var settings=await _hotelInfoService.GetEmailSettingsAsync();
        if(!settings.TryGetValue("SmtpServer",out var host) || string.IsNullOrWhiteSpace(host) ||
           !settings.TryGetValue("SenderEmail",out var sender) ||
           !settings.TryGetValue("SenderPassword",out var secret) || string.IsNullOrWhiteSpace(secret) ||
           !settings.TryGetValue("SmtpPort",out var raw) || !int.TryParse(raw,out var port))
            throw new InvalidOperationException("Mail settings incomplete.");
        using var smtp=new SmtpClient(host,port){EnableSsl=true,Credentials=new NetworkCredential(sender,secret)};
        using var mail=new MailMessage(new MailAddress(sender),new MailAddress(address)){Subject=subject,Body=body,IsBodyHtml=false};
        await smtp.SendMailAsync(mail);
    }

    public async Task SendEmailAsync(string toEmail, string subject, string body)
    {
        if (!_enabled)
            return;

        // Retrieve email settings
        var emailSettings = await _hotelInfoService.GetEmailSettingsAsync();

        // Extract settings or use defaults
        var smtpServer = emailSettings.TryGetValue("SmtpServer", out var server) ? server : "default.smtp.server";
        var smtpPort = emailSettings.TryGetValue("SmtpPort", out var port) ? int.Parse(port) : 25;
        var senderEmail = emailSettings.TryGetValue("SenderEmail", out var email) ? email : "default@hotel.com";
        var senderName = emailSettings.TryGetValue("SenderName", out var name) ? name : "Default Hotel";
        var senderPassword = emailSettings.TryGetValue("SenderPassword", out var password) ? password : string.Empty;

        var smtpClient = new SmtpClient(smtpServer)
        {
            Port = smtpPort,
            Credentials = new NetworkCredential(senderEmail, senderPassword),
            EnableSsl = smtpPort == 465 // Enable SSL only for port 465
        };

        var mailMessage = new MailMessage
        {
            From = new MailAddress(senderEmail, senderName),
            Subject = subject,
            Body = body,
            IsBodyHtml = true
        };

        mailMessage.To.Add(toEmail);

        try
        {
            await smtpClient.SendMailAsync(mailMessage);
        }
        catch (SmtpException smtpEx)
        {
            // Log SMTP-specific errors
            Console.WriteLine($"SMTP Error: {smtpEx.Message}");
        }
        catch (Exception ex)
        {
            // Log general errors
            Console.WriteLine($"Error sending email: {ex.Message}");
        }
    }

    public async Task SendEmailWithAttachmentAsync(string toEmail, string subject, string body, byte[] attachment, string attachmentName)
    {
        if (!_enabled)
            return;

        // Retrieve email settings
        var emailSettings = await _hotelInfoService.GetEmailSettingsAsync();

        // Extract settings or use defaults
        var smtpServer = emailSettings.TryGetValue("SmtpServer", out var server) ? server : "default.smtp.server";
        var smtpPort = emailSettings.TryGetValue("SmtpPort", out var port) ? int.Parse(port) : 25;
        var senderEmail = emailSettings.TryGetValue("SenderEmail", out var email) ? email : "default@hotel.com";
        var senderName = emailSettings.TryGetValue("SenderName", out var name) ? name : "Default Hotel";
        var senderPassword = emailSettings.TryGetValue("SenderPassword", out var password) ? password : string.Empty;

        var smtpClient = new SmtpClient(smtpServer)
        {
            Port = smtpPort,
            Credentials = new NetworkCredential(senderEmail, senderPassword),
            EnableSsl = smtpPort == 465 // Enable SSL only for port 465
        };

        var mailMessage = new MailMessage
        {
            From = new MailAddress(senderEmail, senderName),
            Subject = subject,
            Body = body,
            IsBodyHtml = true
        };

        mailMessage.To.Add(toEmail);

        // Add attachment
        using (var stream = new MemoryStream(attachment))
        {
            mailMessage.Attachments.Add(new Attachment(stream, attachmentName, MediaTypeNames.Application.Pdf));

            try
            {
                await smtpClient.SendMailAsync(mailMessage);
            }
            catch (SmtpException smtpEx)
            {
                // Log SMTP-specific errors
                Console.WriteLine($"SMTP Error: {smtpEx.Message}");
            }
            catch (Exception ex)
            {
                // Log general errors
                Console.WriteLine($"Error sending email: {ex.Message}");
            }
        }
    }
}
