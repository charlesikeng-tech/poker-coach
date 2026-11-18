using System.Globalization;
using System.Net;
using PokerCoach.Application.Identity;

namespace PokerCoach.Application.Notifications;

/// <summary>Builds the weekly AI summary email (stats + optional AI insight). Three languages: fr, en, es.</summary>
public static class WeeklySummaryEmail
{
    private sealed record Texts(
        string Subject,
        string Title,
        string Hands,
        string Result,
        string VsPrevious,
        string TopLeak,
        string Rate,
        string Reference,
        string AiInsight,
        string Dashboard,
        string Leaks,
        string Unsubscribe,
        string Outro);

    private static readonly Dictionary<string, Texts> Translations = new()
    {
        ["fr"] = new(
            "Ta semaine poker en un coup d'œil",
            "Ta semaine poker",
            "Mains jouées",
            "Résultat",
            "vs semaine précédente",
            "Leak principale",
            "Ton taux",
            "Référence",
            "Conseil de ton coach",
            "Voir mon dashboard",
            "Voir mes leaks",
            "Se désabonner de ce résumé",
            "Bonne semaine. — NutsIQ"),
        ["en"] = new(
            "Your poker week at a glance",
            "Your poker week",
            "Hands played",
            "Result",
            "vs previous week",
            "Top leak",
            "Your rate",
            "Reference",
            "Coach's tip",
            "View my dashboard",
            "View my leaks",
            "Unsubscribe from this summary",
            "Good luck this week. — NutsIQ"),
        ["es"] = new(
            "Tu semana de poker en un vistazo",
            "Tu semana de poker",
            "Manos jugadas",
            "Resultado",
            "vs semana anterior",
            "Leak principal",
            "Tu ratio",
            "Referencia",
            "Consejo de tu coach",
            "Ver mi dashboard",
            "Ver mis leaks",
            "Cancelar suscripción a este resumen",
            "Buena semana. — NutsIQ"),
    };

    /// <param name="hands">Hands played this week.</param>
    /// <param name="resultBb100">BB/100 this week; null if unknown.</param>
    /// <param name="previousBb100">BB/100 previous week; null if first week or unknown.</param>
    /// <param name="topLeakName">Display name of the most costly leak; null if no leaks detected.</param>
    /// <param name="topLeakRate">Hero's rate for the top leak (0–1); null when no leak.</param>
    /// <param name="topLeakRefMin">Reference range min; null when no leak.</param>
    /// <param name="topLeakRefMax">Reference range max; null when no leak.</param>
    /// <param name="aiInsight">AI-generated insight (2-3 sentences); null when AI was unavailable.</param>
    /// <param name="dashboardLink">Link to the dashboard page.</param>
    /// <param name="leaksLink">Link to the leaks page.</param>
    /// <param name="unsubscribeLink">Link to unsubscribe from this email.</param>
    public static EmailMessage Build(
        string to,
        string language,
        int hands,
        decimal? resultBb100,
        decimal? previousBb100,
        string? topLeakName,
        decimal? topLeakRate,
        decimal? topLeakRefMin,
        decimal? topLeakRefMax,
        string? aiInsight,
        string dashboardLink,
        string leaksLink,
        string unsubscribeLink)
    {
        var t = Translations.TryGetValue(language, out var found) ? found : Translations["en"];
        var resultText = resultBb100 is { } r ? FormatBb100(r) : "—";
        var trendText = FormatTrend(resultBb100, previousBb100, t.VsPrevious);

        // Plain text version.
        var text = $"{t.Title}\n\n"
            + $"{t.Hands}: {hands}\n"
            + $"{t.Result}: {resultText} BB/100{trendText}\n";

        if (topLeakName is not null)
        {
            text += $"\n{t.TopLeak}: {topLeakName}\n"
                + $"{t.Rate}: {FormatPct(topLeakRate)} ({t.Reference}: {FormatPct(topLeakRefMin)}–{FormatPct(topLeakRefMax)})\n";
        }

        if (aiInsight is not null)
        {
            text += $"\n{t.AiInsight}:\n{aiInsight}\n";
        }

        text += $"\n{t.Dashboard}: {dashboardLink}\n";
        text += $"{t.Leaks}: {leaksLink}\n";
        text += $"\n{t.Unsubscribe}: {unsubscribeLink}\n";
        text += $"\n{t.Outro}";

        // HTML version.
        var html = $"""
            <div style="font-family:system-ui,-apple-system,'Segoe UI',sans-serif;max-width:520px;color:#e8efe8;line-height:1.6;background:#111611;border-radius:12px;padding:24px">
              <p style="font-size:20px;font-weight:700;color:#e9b949;margin:0 0 16px">{Enc(t.Title)}</p>
              <table style="width:100%;border-collapse:collapse;margin-bottom:16px">
                <tr>
                  <td style="padding:8px 12px;background:#1a1f1a;border-radius:8px 0 0 0;color:#9ca89c;font-size:13px">{Enc(t.Hands)}</td>
                  <td style="padding:8px 12px;background:#1a1f1a;border-radius:0 8px 0 0;text-align:right;font-weight:600;font-size:16px">{hands}</td>
                </tr>
                <tr>
                  <td style="padding:8px 12px;background:#1a1f1a;color:#9ca89c;font-size:13px;border-top:1px solid #252b25">{Enc(t.Result)}</td>
                  <td style="padding:8px 12px;background:#1a1f1a;text-align:right;font-weight:600;font-size:16px;border-top:1px solid #252b25;color:{ResultColor(resultBb100)}">{Enc(resultText)} BB/100{Enc(trendText)}</td>
                </tr>
              </table>
            """;

        if (topLeakName is not null)
        {
            html += $"""
                <div style="background:#1a1f1a;border-radius:8px;padding:12px 16px;margin-bottom:16px;border-left:3px solid #e9b949">
                  <p style="margin:0 0 4px;color:#e9b949;font-weight:600;font-size:13px;text-transform:uppercase">{Enc(t.TopLeak)}</p>
                  <p style="margin:0;font-size:15px;font-weight:600">{Enc(topLeakName)}</p>
                  <p style="margin:4px 0 0;color:#9ca89c;font-size:13px">{Enc(t.Rate)}: {Enc(FormatPct(topLeakRate))} — {Enc(t.Reference)}: {Enc(FormatPct(topLeakRefMin))}–{Enc(FormatPct(topLeakRefMax))}</p>
                </div>
                """;
        }

        if (aiInsight is not null)
        {
            html += $"""
                <div style="background:#1a1f1a;border-radius:8px;padding:12px 16px;margin-bottom:16px">
                  <p style="margin:0 0 6px;color:#e9b949;font-weight:600;font-size:13px;text-transform:uppercase">💡 {Enc(t.AiInsight)}</p>
                  <p style="margin:0;font-size:14px;color:#c8d0c8;line-height:1.5">{Enc(aiInsight)}</p>
                </div>
                """;
        }

        html += $"""
              <div style="text-align:center;margin:20px 0">
                <a href="{Enc(dashboardLink)}" style="display:inline-block;padding:12px 24px;border-radius:10px;background:#e9b949;color:#1a1405;font-weight:600;text-decoration:none;margin-right:8px">{Enc(t.Dashboard)}</a>
                <a href="{Enc(leaksLink)}" style="display:inline-block;padding:12px 24px;border-radius:10px;background:transparent;color:#e9b949;font-weight:600;text-decoration:none;border:1px solid #e9b949">{Enc(t.Leaks)}</a>
              </div>
              <p style="color:#5b6b63;font-size:12px;text-align:center;margin-top:20px">
                {Enc(t.Outro)}<br/>
                <a href="{Enc(unsubscribeLink)}" style="color:#5b6b63;text-decoration:underline">{Enc(t.Unsubscribe)}</a>
              </p>
            </div>
            """;

        return new EmailMessage(to, t.Subject, text, html);
    }

    private static string FormatBb100(decimal value) =>
        (value >= 0 ? "+" : "") + value.ToString("F1", CultureInfo.InvariantCulture);

    private static string FormatPct(decimal? value) =>
        value is { } v ? (v * 100).ToString("F1", CultureInfo.InvariantCulture) + "%" : "—";

    private static string FormatTrend(decimal? current, decimal? previous, string vsText)
    {
        if (current is null || previous is null) return string.Empty;
        var delta = current.Value - previous.Value;
        var arrow = delta > 0.5m ? " ↗" : delta < -0.5m ? " ↘" : " →";
        return $" ({arrow} {vsText})";
    }

    private static string ResultColor(decimal? bb100) => bb100 switch
    {
        > 0 => "#4ade80",
        < 0 => "#f87171",
        _ => "#e8efe8",
    };

    private static string Enc(string value) => WebUtility.HtmlEncode(value);
}
