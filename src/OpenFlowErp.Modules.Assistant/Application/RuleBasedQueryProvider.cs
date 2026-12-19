using System.Text.RegularExpressions;
using OpenFlowErp.Core.AI;

namespace OpenFlowErp.Modules.Assistant.Application;

public sealed partial class RuleBasedQueryProvider : IQueryUnderstandingProvider
{
    private static readonly Dictionary<string, string> CommonMisspellings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["inventroy"] = "inventory",
        ["invetory"] = "inventory",
        ["inventry"] = "inventory",
        ["recievables"] = "receivables",
        ["receviable"] = "receivables",
        ["recievable"] = "receivables",
        ["receivbles"] = "receivables",
        ["paybles"] = "payables",
        ["payabls"] = "payables",
        ["supplers"] = "suppliers",
        ["supliers"] = "suppliers",
        ["suplier"] = "supplier",
        ["customrs"] = "customers",
        ["custmers"] = "customers",
        ["customr"] = "customer",
        ["warehosue"] = "warehouse",
        ["warehous"] = "warehouse",
        ["warhouse"] = "warehouse",
        ["invoies"] = "invoices",
        ["invoic"] = "invoice",
        ["invoce"] = "invoice",
        ["purchse"] = "purchase",
        ["purchas"] = "purchase",
        ["expens"] = "expenses",
        ["expnses"] = "expenses",
        ["revenu"] = "revenue",
        ["revnue"] = "revenue",
        ["prodct"] = "product",
        ["prodcts"] = "products",
        ["vendr"] = "vendor",
        ["vendrs"] = "vendors",
        ["balanc"] = "balance",
        ["overdu"] = "overdue",
        ["ovrdue"] = "overdue",
        ["journl"] = "journal",
        ["acount"] = "account",
        ["acounts"] = "accounts",
        ["ledgr"] = "ledger",
        ["reordr"] = "reorder",
        ["quantty"] = "quantity",
        ["shipmnt"] = "shipment",
        ["delivry"] = "delivery"
    };

    private static readonly string[] UnsupportedDomainKeywords =
    [
        "payroll",
        "human resources",
        "hr",
        "leave request",
        "attendance",
        "timesheet",
        "manufacturing",
        "bill of materials",
        "bom",
        "work order",
        "mrp",
        "pharmacy",
        "prescription",
        "patient",
        "crm",
        "helpdesk",
        "ticketing",
        "fleet",
        "fixed asset",
        "sales",
        "invoices",
        "customers",
        "receivables",
        "purchasing",
        "purchase orders",
        "suppliers",
        "payables",
        "accounting",
        "expenses",
        "cash flow"
    ];

    public string ProviderName => "RuleBased";

    public Task<QueryUnderstandingResult> UnderstandAsync(
        string question,
        AssistantContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrWhiteSpace(question))
        {
            return Task.FromResult(new QueryUnderstandingResult(
                IsUnderstood: false,
                Confidence: 0.0,
                ProviderName: ProviderName,
                ClarificationMessage: "Please enter a business question."));
        }

        if (context.EnabledModules.Count == 0)
        {
            return Task.FromResult(new QueryUnderstandingResult(
                IsUnderstood: false,
                Confidence: 0.0,
                ProviderName: ProviderName,
                UnsupportedReason: "No AI-enabled ERP modules are currently available."));
        }

        var normalized = NormalizeQuestion(question);
        var tokens = Tokenize(normalized);

        // Extract period, limit, and groupBy hints
        var (period, fromDate, toDate) = ExtractPeriod(normalized, context.TodayUtc);
        var limit = ExtractLimit(normalized, context.MaxRows);

        // Score all (Module, Intent) candidates
        var bestScore = 0.0;
        ModuleMetadata? bestModule = null;
        SupportedIntentMetadata? bestIntent = null;

        foreach (var module in context.EnabledModules)
        {
            if (!module.IsEnabled)
            {
                continue;
            }

            var moduleBoost = ComputeModuleBoost(normalized, tokens, module);

            foreach (var intent in module.SupportedIntents)
            {
                var score = ScoreIntent(normalized, tokens, intent, moduleBoost);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestModule = module;
                    bestIntent = intent;
                }
            }
        }

        // Check unsupported/disabled domain if we don't have a strong enabled match
        if (bestScore < 0.60)
        {
            var unsupportedTerm = DetectUnsupportedDomain(normalized, tokens, context.EnabledModules);
            if (unsupportedTerm is not null)
            {
                return Task.FromResult(new QueryUnderstandingResult(
                    IsUnderstood: false,
                    Confidence: 0.0,
                    ProviderName: ProviderName,
                    UnsupportedReason: $"'{unsupportedTerm}' is not supported or enabled in this OpenFlow ERP instance."));
            }
        }

        if (bestModule is null || bestIntent is null || bestScore < 0.35)
        {
            var examples = context.EnabledModules
                .SelectMany(m => m.SupportedIntents)
                .SelectMany(i => i.ExampleQuestions)
                .Where(q => !string.IsNullOrWhiteSpace(q))
                .Take(3)
                .ToList();

            var hint = examples.Count > 0
                ? $" Try asking: {string.Join(" | ", examples)}"
                : string.Empty;

            return Task.FromResult(new QueryUnderstandingResult(
                IsUnderstood: false,
                Confidence: Math.Round(bestScore, 2),
                ProviderName: ProviderName,
                ClarificationMessage: $"Could not confidently match your question to an enabled ERP module.{hint}"));
        }

        var groupBy = ExtractGroupBy(normalized, bestIntent.AllowedGroupByFields);
        var filters = ExtractFilters(normalized, bestIntent.AllowedFilters);

        var plan = new QueryPlan(
            Module: bestModule.ModuleId,
            Intent: bestIntent.IntentId,
            Filters: filters,
            GroupBy: groupBy,
            Limit: limit,
            Period: period,
            FromDate: fromDate,
            ToDate: toDate);

        var confidence = Math.Clamp(Math.Round(bestScore, 2), 0.0, 1.0);

        return Task.FromResult(new QueryUnderstandingResult(
            IsUnderstood: true,
            Confidence: confidence,
            ProviderName: ProviderName,
            Plan: plan));
    }

    internal static string NormalizeQuestion(string question)
    {
        var lower = question.ToLowerInvariant().Trim();
        var cleaned = PunctuationRegex().Replace(lower, " ");
        var collapsed = WhitespaceRegex().Replace(cleaned, " ").Trim();

        var words = collapsed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
        {
            if (CommonMisspellings.TryGetValue(words[i], out var corrected))
            {
                words[i] = corrected;
            }
        }

        return string.Join(' ', words);
    }

    private static string[] Tokenize(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static double ComputeModuleBoost(string normalized, string[] tokens, ModuleMetadata module)
    {
        var boost = 0.0;

        if (normalized.Contains(module.ModuleId, StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains(module.ModuleName, StringComparison.OrdinalIgnoreCase))
        {
            boost += 0.18;
        }

        foreach (var term in module.BusinessTerms)
        {
            if (string.IsNullOrWhiteSpace(term))
            {
                continue;
            }

            if (normalized.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                boost += 0.12;
                break;
            }

            if (HasFuzzyTokenMatch(tokens, term))
            {
                boost += 0.08;
                break;
            }
        }

        return Math.Min(boost, 0.25);
    }

    private static double ScoreIntent(
        string normalized,
        string[] tokens,
        SupportedIntentMetadata intent,
        double moduleBoost)
    {
        var bestSynonymScore = 0.0;

        foreach (var synonym in intent.Synonyms)
        {
            if (string.IsNullOrWhiteSpace(synonym))
            {
                continue;
            }

            var normSyn = synonym.ToLowerInvariant().Trim();
            if (normalized.Contains(normSyn, StringComparison.Ordinal))
            {
                var wordCount = normSyn.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                var candidateScore = wordCount >= 2 ? 0.78 : 0.60;
                if (candidateScore > bestSynonymScore)
                {
                    bestSynonymScore = candidateScore;
                }
                continue;
            }

            var synTokens = normSyn.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (synTokens.Length == 0)
            {
                continue;
            }

            var matchedCount = 0;
            var fuzzyMatchedCount = 0;

            foreach (var synToken in synTokens)
            {
                if (tokens.Contains(synToken, StringComparer.OrdinalIgnoreCase))
                {
                    matchedCount++;
                }
                else if (synToken.Length >= 5 && HasFuzzyTokenMatch(tokens, synToken))
                {
                    fuzzyMatchedCount++;
                }
            }

            if (matchedCount > 0 || fuzzyMatchedCount > 0)
            {
                var coverage = (matchedCount + (fuzzyMatchedCount * 0.75)) / synTokens.Length;
                var candidateScore = coverage * (synTokens.Length >= 2 ? 0.72 : 0.55);
                if (candidateScore > bestSynonymScore)
                {
                    bestSynonymScore = candidateScore;
                }
            }
        }

        // Also check example questions for token overlap if synonym score is low
        var exampleScore = 0.0;
        foreach (var example in intent.ExampleQuestions)
        {
            if (string.IsNullOrWhiteSpace(example))
            {
                continue;
            }

            var exTokens = NormalizeQuestion(example)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(t => t.Length >= 4)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (exTokens.Count == 0)
            {
                continue;
            }

            var overlap = exTokens.Count(t => tokens.Contains(t, StringComparer.OrdinalIgnoreCase) || HasFuzzyTokenMatch(tokens, t));
            var ratio = (double)overlap / exTokens.Count;
            if (ratio > exampleScore)
            {
                exampleScore = ratio * 0.65;
            }
        }

        var raw = Math.Max(bestSynonymScore, exampleScore) + moduleBoost;
        return Math.Clamp(raw, 0.0, 1.0);
    }

    private static string? DetectUnsupportedDomain(
        string normalized,
        string[] tokens,
        IReadOnlyList<ModuleMetadata> enabledModules)
    {
        foreach (var keyword in UnsupportedDomainKeywords)
        {
            var matched = keyword.Contains(' ', StringComparison.Ordinal)
                ? normalized.Contains(keyword, StringComparison.Ordinal)
                : tokens.Contains(keyword, StringComparer.OrdinalIgnoreCase);

            if (!matched)
            {
                continue;
            }

            var isEnabledModule = enabledModules.Any(m =>
                m.ModuleId.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                m.ModuleName.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                m.BusinessTerms.Any(bt => bt.Contains(keyword, StringComparison.OrdinalIgnoreCase)));

            if (!isEnabledModule)
            {
                return keyword;
            }
        }

        return null;
    }

    private static (string? Period, DateOnly? FromDate, DateOnly? ToDate) ExtractPeriod(string normalized, DateOnly today)
    {
        if (normalized.Contains("today", StringComparison.Ordinal))
        {
            return ("today", today, today);
        }

        if (normalized.Contains("yesterday", StringComparison.Ordinal))
        {
            var y = today.AddDays(-1);
            return ("yesterday", y, y);
        }

        var lastNDaysMatch = LastNDaysRegex().Match(normalized);
        if (lastNDaysMatch.Success && int.TryParse(lastNDaysMatch.Groups[1].Value, out var days) && days > 0)
        {
            var clampedDays = Math.Min(days, 3650);
            return ($"last_{clampedDays}_days", today.AddDays(-(clampedDays - 1)), today);
        }

        if (normalized.Contains("this week", StringComparison.Ordinal))
        {
            var diff = ((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
            return ("this_week", today.AddDays(-diff), today);
        }

        if (normalized.Contains("last week", StringComparison.Ordinal))
        {
            var diff = ((int)today.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7;
            var startOfThisWeek = today.AddDays(-diff);
            return ("last_week", startOfThisWeek.AddDays(-7), startOfThisWeek.AddDays(-1));
        }

        if (normalized.Contains("this month", StringComparison.Ordinal) ||
            normalized.Contains("current month", StringComparison.Ordinal) ||
            normalized.Contains("mtd", StringComparison.Ordinal))
        {
            return ("this_month", new DateOnly(today.Year, today.Month, 1), today);
        }

        if (normalized.Contains("last month", StringComparison.Ordinal) ||
            normalized.Contains("previous month", StringComparison.Ordinal))
        {
            var firstOfThisMonth = new DateOnly(today.Year, today.Month, 1);
            var firstOfLastMonth = firstOfThisMonth.AddMonths(-1);
            return ("last_month", firstOfLastMonth, firstOfThisMonth.AddDays(-1));
        }

        if (normalized.Contains("this quarter", StringComparison.Ordinal) ||
            normalized.Contains("current quarter", StringComparison.Ordinal) ||
            normalized.Contains("qtd", StringComparison.Ordinal))
        {
            var qStartMonth = (((today.Month - 1) / 3) * 3) + 1;
            return ("this_quarter", new DateOnly(today.Year, qStartMonth, 1), today);
        }

        if (normalized.Contains("last quarter", StringComparison.Ordinal) ||
            normalized.Contains("previous quarter", StringComparison.Ordinal))
        {
            var qStartMonth = (((today.Month - 1) / 3) * 3) + 1;
            var firstOfThisQuarter = new DateOnly(today.Year, qStartMonth, 1);
            var firstOfLastQuarter = firstOfThisQuarter.AddMonths(-3);
            return ("last_quarter", firstOfLastQuarter, firstOfThisQuarter.AddDays(-1));
        }

        if (normalized.Contains("this year", StringComparison.Ordinal) ||
            normalized.Contains("current year", StringComparison.Ordinal) ||
            normalized.Contains("ytd", StringComparison.Ordinal))
        {
            return ("this_year", new DateOnly(today.Year, 1, 1), today);
        }

        if (normalized.Contains("last year", StringComparison.Ordinal) ||
            normalized.Contains("previous year", StringComparison.Ordinal))
        {
            return ("last_year", new DateOnly(today.Year - 1, 1, 1), new DateOnly(today.Year - 1, 12, 31));
        }

        return (null, null, null);
    }

    private static int? ExtractLimit(string normalized, int maxRows)
    {
        var match = TopLimitRegex().Match(normalized);
        if (match.Success && int.TryParse(match.Groups[1].Value, out var n) && n > 0)
        {
            return Math.Clamp(n, 1, Math.Max(1, maxRows));
        }

        return null;
    }

    private static string? ExtractGroupBy(string normalized, IReadOnlyList<string> allowedGroupByFields)
    {
        foreach (var field in allowedGroupByFields)
        {
            if (string.IsNullOrWhiteSpace(field))
            {
                continue;
            }

            if (normalized.Contains($"by {field}", StringComparison.OrdinalIgnoreCase) ||
                normalized.Contains($"per {field}", StringComparison.OrdinalIgnoreCase))
            {
                return field;
            }
        }

        return null;
    }

    private static IReadOnlyList<QueryFilter> ExtractFilters(string normalized, IReadOnlyList<string> allowedFilters)
    {
        var filters = new List<QueryFilter>();

        if (allowedFilters.Contains("status", StringComparer.OrdinalIgnoreCase))
        {
            if (normalized.Contains("overdue", StringComparison.Ordinal))
            {
                filters.Add(new QueryFilter("status", "eq", "Overdue"));
            }
            else if (normalized.Contains("pending", StringComparison.Ordinal))
            {
                filters.Add(new QueryFilter("status", "eq", "Pending"));
            }
            else if (normalized.Contains("draft", StringComparison.Ordinal))
            {
                filters.Add(new QueryFilter("status", "eq", "Draft"));
            }
        }

        return filters;
    }

    private static bool HasFuzzyTokenMatch(string[] tokens, string target)
    {
        if (target.Length < 5)
        {
            return false;
        }

        foreach (var token in tokens)
        {
            if (token.Length < 4)
            {
                continue;
            }

            if (Math.Abs(token.Length - target.Length) > 2)
            {
                continue;
            }

            if (LevenshteinDistance(token, target) <= 2)
            {
                return true;
            }
        }

        return false;
    }

    internal static int LevenshteinDistance(string source, string target)
    {
        if (source.Length == 0)
        {
            return target.Length;
        }

        if (target.Length == 0)
        {
            return source.Length;
        }

        var prev = new int[target.Length + 1];
        var curr = new int[target.Length + 1];

        for (var j = 0; j <= target.Length; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= source.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= target.Length; j++)
            {
                var cost = char.ToLowerInvariant(source[i - 1]) == char.ToLowerInvariant(target[j - 1]) ? 0 : 1;
                curr[j] = Math.Min(
                    Math.Min(curr[j - 1] + 1, prev[j] + 1),
                    prev[j - 1] + cost);
            }

            (prev, curr) = (curr, prev);
        }

        return prev[target.Length];
    }

    [GeneratedRegex(@"[^\w\s\-/]", RegexOptions.Compiled)]
    private static partial Regex PunctuationRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(@"\b(?:last|past)\s+(\d{1,4})\s+days?\b", RegexOptions.Compiled)]
    private static partial Regex LastNDaysRegex();

    [GeneratedRegex(@"\b(?:top|first|limit)\s+(\d{1,3})\b", RegexOptions.Compiled)]
    private static partial Regex TopLimitRegex();
}
