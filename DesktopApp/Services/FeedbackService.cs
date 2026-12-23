using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Encodings.Web;
using System.Text.Json;
using FlowShield.Models;

namespace FlowShield.Services;

/// <summary>
/// Sends one report to the license server's <c>POST /feedback</c> (#480). Only
/// the Send button calls this: there is no retry, queue or automatic report.
/// </summary>
public sealed class FeedbackService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(FeedbackCopy.TimeoutSeconds) };

    // Keeps non-English text small enough for the server's request limit.
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Answer(bool Received);

    public async Task<FeedbackOutcome> SendAsync(string serverUrl, FeedbackPayload payload)
    {
        FeedbackOutcome outcome;
        try
        {
            using var response = await Http.PostAsJsonAsync(serverUrl.TrimEnd('/') + "/feedback", payload, Json);
            var received = false;
            if (response.IsSuccessStatusCode)
            {
                try { received = (await response.Content.ReadFromJsonAsync<Answer>(JsonSerializerOptions.Web))?.Received == true; }
                catch (Exception ex) when (ex is JsonException or NotSupportedException) { /* not our server's answer */ }
            }
            outcome = FeedbackCopy.OutcomeFor((int)response.StatusCode, received);
        }
        catch (TaskCanceledException) { outcome = FeedbackOutcome.TimedOut; }
        catch (HttpRequestException) { outcome = FeedbackOutcome.Unreachable; }
        catch (Exception ex)
        {
            Log.Error("feedback could not be sent", ex);
            outcome = FeedbackOutcome.Failed;
        }

        // The outcome only: nothing that was written goes in the log.
        if (outcome == FeedbackOutcome.Sent) Log.Info("feedback sent");
        else Log.Warn($"feedback not sent: {outcome}");
        return outcome;
    }
}
