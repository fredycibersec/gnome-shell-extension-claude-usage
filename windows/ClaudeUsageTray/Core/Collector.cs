// SPDX-License-Identifier: GPL-2.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace ClaudeUsageTray.Core;

public sealed class Bucket
{
    public double Cost { get; set; }
    public long Input { get; set; }
    public long CacheWrite { get; set; }
    public long CacheRead { get; set; }
    public long Output { get; set; }
    public int Requests { get; set; }
    public long Tokens => Input + CacheWrite + CacheRead + Output;

    public void Add(LogEntry e, double? cost)
    {
        Cost += cost ?? 0;
        Input += e.Input;
        CacheWrite += e.CacheWrite5m + e.CacheWrite1h;
        CacheRead += e.CacheRead;
        Output += e.Output;
        Requests++;
    }
}

public sealed class NamedBucket
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Bucket Bucket { get; init; } = new();
}

public sealed class LocalUsage
{
    public Dictionary<string, Bucket> Periods { get; } = new();
    public List<(DateOnly Date, Bucket Bucket)> Daily { get; } = new();
    public Bucket[] HourlyToday { get; } = Enumerable.Range(0, 24).Select(_ => new Bucket()).ToArray();
    public List<NamedBucket> Models { get; } = new();
    public List<NamedBucket> Projects { get; } = new();
    public List<string> UnpricedModels { get; } = new();
    public int Entries { get; set; }
}

/// <summary>Everything the tray icon and the flyout show, collected in one pass.</summary>
public sealed class Snapshot
{
    public double GeneratedAt { get; init; }
    public string? Plan { get; init; }
    public List<Limit> Limits { get; init; } = new();
    public ExtraUsage? Extra { get; init; }
    public double? FetchedAt { get; init; }
    public bool Stale { get; init; }
    public string? Error { get; init; }
    public LocalUsage? Local { get; set; }
    public List<string> Errors { get; } = new();
    public string PricingUpdated { get; init; } = "";
    public string PricingOrigin { get; init; } = "";

    public Limit? Session => Limits.FirstOrDefault(l => l.Kind == "session");
    public Limit? Weekly => Limits.FirstOrDefault(l => l.Kind == "weekly");
}

public static class Collector
{
    static readonly Dictionary<string, string> PrettyFamily = new()
    {
        ["fable"] = "Fable", ["mythos"] = "Mythos", ["opus"] = "Opus", ["sonnet"] = "Sonnet", ["haiku"] = "Haiku",
    };
    static readonly Regex ModelRx = new(@"^claude-([a-z]+)-(\d+(?:-\d+)?)$", RegexOptions.Compiled);

    public static readonly Dictionary<string, double> WindowSeconds = new()
    {
        ["session"] = 5 * 3600, ["weekly"] = 7 * 86400, ["weekly_model"] = 7 * 86400,
    };

    /// <summary>claude-sonnet-4-5 → Sonnet 4.5</summary>
    public static string PrettyModel(string model)
    {
        var m = ModelRx.Match(model);
        if (!m.Success)
            return model;
        var fam = PrettyFamily.TryGetValue(m.Groups[1].Value, out var f)
            ? f : char.ToUpperInvariant(m.Groups[1].Value[0]) + m.Groups[1].Value[1..];
        return $"{fam} {m.Groups[2].Value.Replace('-', '.')}";
    }

    public static Snapshot Collect(HttpClient http, bool useApi, double apiMaxAge, bool remotePricing, bool rescan = false)
    {
        var pricing = PricingTable.Load(http, remotePricing);
        var usage = useApi
            ? UsageApi.Fetch(http, apiMaxAge)
            : new UsageResult { Stale = true, Error = Strings.T("API query disabled") };
        var (limits, extra) = UsageApi.Summarize(usage);
        var snap = new Snapshot
        {
            GeneratedAt = UsageApi.Now, Plan = usage.Subscription, Limits = limits, Extra = extra,
            FetchedAt = usage.FetchedAt, Stale = usage.Stale, Error = usage.Error,
            PricingUpdated = pricing.Updated, PricingOrigin = pricing.Origin,
        };
        try
        {
            var (entries, errors) = LogScanner.Scan(rescan);
            snap.Local = Aggregate(entries, pricing);
            AttachWindowModels(limits, entries, pricing);
            snap.Errors.AddRange(errors.Take(5));
        }
        catch (Exception e)       // never lose the limits because of the logs: the flyout shows the error
        {
            snap.Errors.Add(Strings.F("Error reading the local logs: {0}", e.Message));
        }
        return snap;
    }

    static LocalUsage Aggregate(List<LogEntry> entries, PricingTable pricing, int days = 30)
    {
        var local = new LocalUsage { Entries = entries.Count };
        var now = DateTimeOffset.Now;
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        var startDay = today.AddDays(-(days - 1));
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var nowEpoch = now.ToUnixTimeMilliseconds() / 1000.0;

        foreach (var k in new[] { "today", "yesterday", "last_hour", "last_5h", "week", "month", "days30", "all" })
            local.Periods[k] = new Bucket();
        var daily = new SortedDictionary<DateOnly, Bucket>();
        for (var i = 0; i < days; i++)
            daily[startDay.AddDays(i)] = new Bucket();
        var byModel = new Dictionary<string, Bucket>();
        var byProject = new Dictionary<string, Bucket>();
        var unpriced = new SortedSet<string>();

        foreach (var e in entries)
        {
            var c = pricing.Cost(e);
            if (c == null)
                unpriced.Add(e.Model);
            var dt = DateTimeOffset.FromUnixTimeMilliseconds((long)(e.Ts * 1000)).ToLocalTime();
            var d = DateOnly.FromDateTime(dt.DateTime);
            local.Periods["all"].Add(e, c);
            if (d == today)
            {
                local.Periods["today"].Add(e, c);
                local.HourlyToday[dt.Hour].Add(e, c);
            }
            else if (d == today.AddDays(-1))
                local.Periods["yesterday"].Add(e, c);
            if (e.Ts >= nowEpoch - 3600)
                local.Periods["last_hour"].Add(e, c);
            if (e.Ts >= nowEpoch - 5 * 3600)
                local.Periods["last_5h"].Add(e, c);
            if (d > today.AddDays(-7))
                local.Periods["week"].Add(e, c);
            if (d >= monthStart)
                local.Periods["month"].Add(e, c);
            if (d >= startDay && d <= today)
            {
                local.Periods["days30"].Add(e, c);
                daily[d].Add(e, c);
                (byModel.TryGetValue(e.Model, out var bm) ? bm : byModel[e.Model] = new Bucket()).Add(e, c);
                (byProject.TryGetValue(e.Project, out var bp) ? bp : byProject[e.Project] = new Bucket()).Add(e, c);
            }
        }
        foreach (var kv in daily)
            local.Daily.Add((kv.Key, kv.Value));
        local.Models.AddRange(byModel.OrderByDescending(kv => kv.Value.Cost)
            .Select(kv => new NamedBucket { Id = kv.Key, Name = PrettyModel(kv.Key), Bucket = kv.Value }));
        local.Projects.AddRange(byProject.OrderByDescending(kv => kv.Value.Cost).Take(8)
            .Select(kv => new NamedBucket { Id = kv.Key, Name = kv.Key, Bucket = kv.Value }));
        local.UnpricedModels.AddRange(unpriced);
        return local;
    }

    /// <summary>
    /// Adds to each limit the local usage per model inside its current window. The API only gives the overall
    /// percentage (and, for some models such as Fable, a percentage of their own); the split per model is
    /// estimated from each model's weight in the API-equivalent cost of the window.
    /// </summary>
    static void AttachWindowModels(List<Limit> limits, List<LogEntry> entries, PricingTable pricing)
    {
        var now = UsageApi.Now;
        foreach (var l in limits)
        {
            if (!WindowSeconds.TryGetValue(l.Kind, out var length))
                continue;
            var start = l.ResetsAt is { } r ? r.ToUnixTimeMilliseconds() / 1000.0 - length : now - length;
            var scope = l.Kind == "weekly_model" ? (l.Model ?? "").ToLowerInvariant() : null;
            var byModel = new Dictionary<string, WindowModel>();
            foreach (var e in entries)
            {
                if (e.Ts < start)
                    continue;
                var name = PrettyModel(e.Model);
                if (scope != null && !name.ToLowerInvariant().StartsWith(scope, StringComparison.Ordinal))
                    continue;
                if (!byModel.TryGetValue(e.Model, out var m))
                    byModel[e.Model] = m = new WindowModel { Id = e.Model, Name = name };
                m.Cost += pricing.Cost(e) ?? 0;
                m.Tokens += e.Tokens;
                m.Requests++;
            }
            var total = byModel.Values.Sum(m => m.Cost);
            foreach (var m in byModel.Values)
            {
                m.Share = total > 0 ? m.Cost / total : 0;
                m.EstPercent = l.Percent * m.Share;
            }
            l.WindowStart = start;
            l.Models = byModel.Values.OrderByDescending(m => m.Cost).ToList();
        }
    }
}
