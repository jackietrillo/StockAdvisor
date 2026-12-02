using System.Globalization;
using System.Net;
using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using StockAlertAgent.Functions.Abstractions;
using StockAlertAgent.Functions.Models;

namespace StockAlertAgent.Functions.Services;

internal sealed class GmailEmailService : IEmailService
{
    private readonly GmailOptions _gmail;
    private readonly ILogger<GmailEmailService> _logger;

    public GmailEmailService(IOptions<GmailOptions> gmail, ILogger<GmailEmailService> logger)
    {
        _gmail = gmail.Value;
        _logger = logger;
    }

    public async Task SendDigestAsync(AlertDigest digest, CancellationToken ct = default)
    {
        if (!digest.HasAnyAlerts)
        {
            _logger.LogInformation("Skipping email for {Subscriber}: no movers.", digest.Subscriber.Name);
            return;
        }

        var message = new MimeMessage();
        message.From.Add(MailboxAddress.Parse(digest.Subscriber.SenderEmail));
        message.To.Add(MailboxAddress.Parse(digest.Subscriber.RecipientEmail));
        message.Subject = $"Stock Alert: {digest.Movers.Count} mover(s) on {digest.GeneratedAt.LocalDateTime:yyyy-MM-dd}";

        var body = new BodyBuilder { HtmlBody = BuildHtml(digest), TextBody = BuildText(digest) };
        message.Body = body.ToMessageBody();

        using var smtp = new SmtpClient();
        try
        {
            await smtp.ConnectAsync(_gmail.Host, _gmail.Port, SecureSocketOptions.StartTls, ct)
                .ConfigureAwait(false);
            await smtp.AuthenticateAsync(digest.Subscriber.SenderEmail, _gmail.AppPassword, ct)
                .ConfigureAwait(false);
            await smtp.SendAsync(message, ct).ConfigureAwait(false);
            _logger.LogInformation(
                "Sent digest with {Count} mover(s) from {From} to {To}.",
                digest.Movers.Count, digest.Subscriber.SenderEmail, digest.Subscriber.RecipientEmail);
        }
        finally
        {
            if (smtp.IsConnected)
                await smtp.DisconnectAsync(true, ct).ConfigureAwait(false);
        }
    }

    // CultureInfo.InvariantCulture's currency symbol is the generic placeholder "\u00A4"
    // (renders as a circle-with-spokes in HTML), so we use en-US for currency formatting
    // while keeping InvariantCulture for stable decimal/percent output.
    private static readonly CultureInfo Usd = CultureInfo.GetCultureInfo("en-US");

    private static string BuildHtml(AlertDigest digest)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append("<html><body style='font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#222;'>");
        sb.Append("<h2 style='margin:0 0 8px 0;'>Stock Alert Digest</h2>");
        sb.AppendFormat(ci, "<p style='margin:0 0 16px 0;color:#666;'>Generated {0:yyyy-MM-dd HH:mm} ({1} mover(s))</p>",
            digest.GeneratedAt.LocalDateTime, digest.Movers.Count);

        foreach (var m in digest.Movers)
        {
            sb.Append("<div style='border:1px solid #e3e3e3;border-radius:8px;padding:12px;margin:0 0 16px 0;'>");
            sb.AppendFormat(ci,
                "<h3 style='margin:0 0 4px 0;'>{0} &mdash; {1} ({2:+0.00;-0.00}% vs {3:N0}d avg {4})</h3>",
                WebUtility.HtmlEncode(m.Snapshot.Ticker),
                m.Snapshot.CurrentPrice.ToString("C2", Usd),
                m.Snapshot.DeltaPercent,
                7,
                m.Snapshot.BaselineAverage.ToString("C2", Usd));

            if (m.FairValue is not null)
            {
                var premium = m.FairValue.PremiumPercentVs(m.Snapshot.CurrentPrice);
                sb.AppendFormat(ci,
                    "<p style='margin:0 0 8px 0;color:#555;font-size:13px;'>Fair value ({0}): <strong>{1}</strong>",
                    WebUtility.HtmlEncode(m.FairValue.Source),
                    m.FairValue.IntrinsicValue.ToString("C2", Usd));
                if (premium.HasValue)
                {
                    var color = premium.Value >= 0 ? "#b54708" : "#067647";
                    var label = premium.Value >= 0 ? "premium" : "discount";
                    sb.AppendFormat(ci,
                        " &mdash; current is <span style='color:{0};font-weight:600;'>{1:+0.00;-0.00}% {2}</span>",
                        color, premium.Value, label);
                }
                sb.Append("</p>");
            }

            sb.Append("<p style='margin:8px 0;'>")
              .Append(WebUtility.HtmlEncode(m.AiSummary).Replace("\n", "<br/>"))
              .Append("</p>");

            if (m.Headlines.Count > 0)
            {
                sb.Append("<ul style='margin:8px 0 0 0;padding-left:20px;'>");
                foreach (var h in m.Headlines)
                {
                    sb.Append("<li><a href='")
                      .Append(WebUtility.HtmlEncode(h.Url))
                      .Append("'>")
                      .Append(WebUtility.HtmlEncode(h.Title))
                      .Append("</a></li>");
                }
                sb.Append("</ul>");
            }
            sb.Append("</div>");
        }
        sb.Append("<p style='color:#999;font-size:12px;'>Generated by StockAlertAgent. Threshold based on rolling-average baseline.</p>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string BuildText(AlertDigest digest)
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("Stock Alert Digest");
        sb.AppendFormat(ci, "Generated {0:yyyy-MM-dd HH:mm} ({1} mover(s))", digest.GeneratedAt.LocalDateTime, digest.Movers.Count).AppendLine();
        sb.AppendLine();
        foreach (var m in digest.Movers)
        {
            sb.AppendFormat(ci, "{0} - {1} ({2:+0.00;-0.00}% vs baseline {3})",
                m.Snapshot.Ticker,
                m.Snapshot.CurrentPrice.ToString("C2", Usd),
                m.Snapshot.DeltaPercent,
                m.Snapshot.BaselineAverage.ToString("C2", Usd)).AppendLine();
            if (m.FairValue is not null)
            {
                var premium = m.FairValue.PremiumPercentVs(m.Snapshot.CurrentPrice);
                sb.AppendFormat(ci, "Fair value ({0}): {1}",
                    m.FairValue.Source,
                    m.FairValue.IntrinsicValue.ToString("C2", Usd));
                if (premium.HasValue)
                {
                    sb.AppendFormat(ci, " (current at {0:+0.00;-0.00}% {1})",
                        premium.Value,
                        premium.Value >= 0 ? "premium" : "discount");
                }
                sb.AppendLine();
            }
            sb.AppendLine(m.AiSummary);
            foreach (var h in m.Headlines)
            {
                sb.Append(" * ").Append(h.Title).Append(" - ").AppendLine(h.Url);
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
