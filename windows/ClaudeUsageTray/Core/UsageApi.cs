// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClaudeUsageTray.Core;

public sealed class Limit
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    /// <summary>session, weekly or weekly_model</summary>
    public string Kind { get; init; } = "";
    public string? Model { get; init; }
    public double Percent { get; init; }
    public DateTimeOffset? ResetsAt { get; init; }
    public double? WindowStart { get; set; }
    public List<WindowModel>? Models { get; set; }
}

public sealed class WindowModel
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double Cost { get; set; }
    public long Tokens { get; set; }
    public int Requests { get; set; }
    public double Share { get; set; }
    public double EstPercent { get; set; }
}

public sealed class ExtraUsage
{
    public double? Used { get; init; }
    public double? Limit { get; init; }
    public string Currency { get; init; } = "USD";
    public double? Percent { get; init; }
    public bool LimitReached { get; init; }
}

public sealed class UsageResult
{
    public JsonNode? Data { get; init; }
    public double? FetchedAt { get; init; }
    public string? Subscription { get; init; }
    public string? Tier { get; init; }
    public bool Stale { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Subscription limits from GET https://api.anthropic.com/api/oauth/usage with the OAuth token Claude Code
/// stores in ~/.claude/.credentials.json. The token is only READ, never refreshed: refreshing would rotate the
/// refresh token and could sign Claude Code out. When it has expired, the last saved data is returned with a
/// warning.
/// </summary>
public static class UsageApi
{
    const string Url = "https://api.anthropic.com/api/oauth/usage";

    sealed class SavedUsage
    {
        public JsonNode? Data { get; set; }
        public double FetchedAt { get; set; }
    }

    static string CachePath => Path.Combine(Paths.CacheDir, "usage-v1.json");

    public static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    public static UsageResult Fetch(HttpClient http, double maxAgeSeconds)
    {
        var cached = JsonFile.Load<SavedUsage>(CachePath);
        var now = Now;
        string? err = null, token = null, sub = null, tier = null;
        double expiresAt = 0;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Paths.CredentialsFile()));
            if (doc.RootElement.TryGetProperty("claudeAiOauth", out var o) && o.ValueKind == JsonValueKind.Object)
            {
                token = o.TryGetProperty("accessToken", out var t) ? t.GetString() : null;
                sub = o.TryGetProperty("subscriptionType", out var s) ? s.GetString() : null;
                tier = o.TryGetProperty("rateLimitTier", out var r) ? r.GetString() : null;
                expiresAt = o.TryGetProperty("expiresAt", out var x) && x.ValueKind == JsonValueKind.Number
                    ? x.GetDouble() / 1000 : 0;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
                                      or InvalidOperationException) { }
        if (token == null)
            err = Strings.T("No Claude Code credentials found (sign in with `claude`)");

        if (cached?.Data != null && now - cached.FetchedAt < maxAgeSeconds)
            return new UsageResult { Data = cached.Data, FetchedAt = cached.FetchedAt, Subscription = sub, Tier = tier };

        if (token != null && expiresAt < now + 30)
        {
            err = Strings.T("The Claude Code token has expired: open `claude` to renew it");
            token = null;
        }
        if (token != null)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, Url);
                req.Headers.TryAddWithoutValidation("Authorization", $"Bearer {token}");
                req.Headers.TryAddWithoutValidation("anthropic-beta", "oauth-2025-04-20");
                req.Headers.TryAddWithoutValidation("Accept", "application/json");
                using var resp = http.Send(req);
                if (resp.IsSuccessStatusCode)
                {
                    using var s = resp.Content.ReadAsStream();
                    var data = JsonNode.Parse(s);
                    var saved = new SavedUsage { Data = data, FetchedAt = now };
                    try { JsonFile.SaveAtomic(CachePath, saved); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    return new UsageResult { Data = data, FetchedAt = now, Subscription = sub, Tier = tier };
                }
                err = resp.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => Strings.T("Token rejected (401): open `claude` to renew the session"),
                    HttpStatusCode.Forbidden => Strings.T("Not allowed to query usage (403)"),
                    HttpStatusCode.TooManyRequests => Strings.T("Too many requests (429): will retry later"),
                    _ => Strings.F("HTTP error {0} querying usage", (int)resp.StatusCode),
                };
            }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
            {
                err = Strings.F("Cannot reach api.anthropic.com ({0})", e.Message);
            }
            catch (JsonException)
            {
                err = Strings.T("Invalid response from the usage API");
            }
        }
        // Fallback: the last good data, flagged as stale
        if (cached?.Data != null)
            return new UsageResult { Data = cached.Data, FetchedAt = cached.FetchedAt, Subscription = sub, Tier = tier,
                                     Stale = true, Error = err };
        return new UsageResult { Subscription = sub, Tier = tier, Stale = true, Error = err };
    }

    static double? Num(JsonNode? n)
    {
        if (n is not JsonValue v)
            return null;
        if (v.TryGetValue<double>(out var d))
            return d;
        if (v.TryGetValue<string>(out var s) && double.TryParse(s, System.Globalization.NumberStyles.Float,
                                                              System.Globalization.CultureInfo.InvariantCulture, out d))
            return d;
        return null;
    }

    static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    static DateTimeOffset? Time(JsonNode? n) =>
        DateTimeOffset.TryParse(Str(n), System.Globalization.CultureInfo.InvariantCulture,
                                System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    /// <summary>Extracts the limits of interest from the API response, under stable names.</summary>
    public static (List<Limit> Limits, ExtraUsage? Extra) Summarize(UsageResult usage)
    {
        var d = usage.Data as JsonObject;
        var limits = new List<Limit>();
        if (d == null)
            return (limits, null);

        void Win(string key, string label, string kind, string? model = null)
        {
            if (d[key] is JsonObject w && Num(w["utilization"]) is double pct)
                limits.Add(new Limit { Id = key, Label = label, Kind = kind, Model = model, Percent = pct,
                                       ResetsAt = Time(w["resets_at"]) });
        }

        Win("five_hour", Strings.T("Session (5 h)"), "session");
        Win("seven_day", Strings.T("Weekly"), "weekly");
        if (!limits.Exists(l => l.Id == "seven_day"))
            Win("seven_day_oauth_apps", Strings.T("Weekly"), "weekly");
        Win("seven_day_opus", Strings.F("Weekly {0}", "Opus"), "weekly_model", "Opus");
        Win("seven_day_sonnet", Strings.F("Weekly {0}", "Sonnet"), "weekly_model", "Sonnet");
        if (d["limits"] is JsonArray arr)          // per-model weekly limits (e.g. Fable)
            foreach (var l in arr)
            {
                if (l is not JsonObject lo || Str(lo["kind"]) != "weekly_scoped")
                    continue;
                var name = Str(lo["scope"]?["model"]?["display_name"]) ?? "model";
                if (limits.Exists(x => x.Model == name))
                    continue;
                limits.Add(new Limit { Id = $"weekly_{name.ToLowerInvariant()}", Label = Strings.F("Weekly {0}", name),
                                       Kind = "weekly_model", Model = name, Percent = Num(lo["percent"]) ?? 0,
                                       ResetsAt = Time(lo["resets_at"]) });
            }

        ExtraUsage? extra = null;
        bool reached = d["extra_usage"] is JsonObject eu0 && eu0["spend_limit_reached"] is JsonValue r
                       && r.TryGetValue<bool>(out var rb) && rb;
        if (d["spend"] is JsonObject sp && sp["enabled"] is JsonValue en && en.TryGetValue<bool>(out var enabled) && enabled)
        {
            static double? Money(JsonNode? m) =>
                m is JsonObject mo ? (Num(mo["amount_minor"]) ?? 0) / Math.Pow(10, Num(mo["exponent"]) ?? 2) : null;
            extra = new ExtraUsage
            {
                Used = Money(sp["used"]), Limit = Money(sp["limit"]),
                Currency = Str(sp["used"]?["currency"]) ?? Str(sp["limit"]?["currency"]) ?? "USD",
                Percent = Num(sp["percent"]), LimitReached = reached,
            };
        }
        else if (d["extra_usage"] is JsonObject eu && eu["is_enabled"] is JsonValue ie
                 && ie.TryGetValue<bool>(out var isEnabled) && isEnabled)
        {
            var div = Math.Pow(10, Num(eu["decimal_places"]) ?? 2);
            extra = new ExtraUsage
            {
                Used = (Num(eu["used_credits"]) ?? 0) / div, Limit = (Num(eu["monthly_limit"]) ?? 0) / div,
                Currency = Str(eu["currency"]) ?? "USD", Percent = Num(eu["utilization"]), LimitReached = reached,
            };
        }
        return (limits, extra);
    }
}
