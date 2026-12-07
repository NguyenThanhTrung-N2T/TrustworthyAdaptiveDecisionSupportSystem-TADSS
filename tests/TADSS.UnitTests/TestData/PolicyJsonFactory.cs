using System.Globalization;
using System.Text.Json.Nodes;
using Shared.DecisionContractSDK.Common;
using TADSS.Policy;
using TADSS.Strategies.Default;
using TADSS.Strategies.MockAlternative;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// Sinh file chính sách tương đương một bộ tham số của strategy C# (Default, MockAlternative) để so tương đương trên nhiều cấu hình:
/// bỏ cổng từ chối khi <c>PaymentExpiryRejectThreshold = 0</c>, bỏ điều chỉnh giờ thấp điểm khi giảm cọc tắt.
/// </summary>
internal static class PolicyJsonFactory
{
    /// <summary>File tương đương <see cref="DefaultDecisionStrategy"/> với tham số cho trước.</summary>
    public static string Default(DefaultStrategyOptions options, string name, string version)
    {
        var rejectGates = new JsonArray();
        if (options.PaymentExpiryRejectThreshold > 0)
        {
            rejectGates.Add(Rule("repeated-payment-expiry", PolicyReasonCodes.RepeatedPaymentExpiry, "Bỏ thanh toán nhiều lần.",
                All(Compare("customer.history.paymentExpiredCount", ">=", options.PaymentExpiryRejectThreshold),
                    new JsonObject { ["field"] = "customer.history.paymentExpiredCount", ["op"] = ">", ["ref"] = "customer.history.completedCount" })));
        }

        var approvalGates = new JsonArray
        {
            Rule("high-value", ReasonCodes.HighValueReview, "Đơn giá trị lớn.", Compare("totalPrice", ">=", options.HighValueThreshold),
                Recommendations(("REQUIRE_APPROVAL", "Manager xem xét đơn giá trị lớn và quyết định mức cọc."))),
            Rule("no-show-history", ReasonCodes.NoShowHistoryReview, "Lịch sử không đến.",
                Compare("customer.history.noShowCount", ">=", options.NoShowReviewThreshold),
                Recommendations(("REQUIRE_APPROVAL", "Manager xem xét lịch sử không đến của khách và quyết định mức cọc.")))
        };

        var baseRules = new JsonArray
        {
            Base("guest", options.StandardDepositRate, Compare("customer.isGuest", "==", true)),
            Base("silver", options.SilverDepositRate, Compare("customer.tier", "==", "SILVER")),
            Base("gold", options.GoldDepositRate, Compare("customer.tier", "==", "GOLD")),
            Base("premium", options.PremiumDepositRate, Compare("customer.tier", "in", new JsonArray("PLATINUM", "DIAMOND"))),
            Base("standard", options.StandardDepositRate, null)
        };

        var adjustments = new JsonArray();
        if (options.OffPeakDiscountEnabled)
        {
            var tiers = new JsonArray(options.OffPeakDiscountTiers.Select(tier => (JsonNode?)JsonValue.Create(tier.ToString())).ToArray());
            var adjustment = Rule("off-peak", ReasonCodes.OffPeakDeposit, "Giảm cọc giờ thấp điểm.",
                All(Compare("customer.isGuest", "==", false),
                    Compare("customer.tier", "in", tiers),
                    Compare("customer.history.noShowCount", "<=", options.OffPeakDiscountMaxNoShowCount),
                    Compare("customer.history.paymentExpiredCount", "<=", options.OffPeakDiscountMaxPaymentExpiredCount),
                    Compare("isPeak", "==", false)));
            adjustment["op"] = "capAt";
            adjustment["value"] = options.OffPeakDiscountRate;
            adjustments.Add(adjustment);
        }

        return Document(name, version, rejectGates, approvalGates, baseRules, adjustments);
    }

    /// <summary>File tương đương <see cref="MockAlternativeDecisionStrategy"/> với tham số cho trước.</summary>
    public static string Mock(MockAlternativeStrategyOptions options, string name, string version)
    {
        var approvalGates = new JsonArray
        {
            Rule("peak-high-value", ReasonCodes.HighValueReview, "Đơn giá trị lớn vào giờ cao điểm.",
                All(Compare("isPeak", "==", true), Compare("totalPrice", ">=", options.HighValueThreshold)),
                Recommendations(
                    ("REQUIRE_APPROVAL", "Manager xem xét đơn giá trị lớn vào giờ cao điểm."),
                    ("ALTERNATIVE_SLOT", "Gợi ý khách chuyển sang khung giờ thấp điểm để được cọc thấp hơn.")))
        };

        var baseRules = new JsonArray
        {
            Base("peak", options.PeakDepositRate, Compare("isPeak", "==", true), ReasonCodes.PeakHourDeposit),
            Base("off-peak", options.OffPeakDepositRate, null, ReasonCodes.OffPeakDeposit)
        };

        return Document(name, version, new JsonArray(), approvalGates, baseRules, new JsonArray());
    }

    private static string Document(string name, string version, JsonArray rejectGates, JsonArray approvalGates, JsonArray baseRules, JsonArray adjustments) =>
        new JsonObject
        {
            ["schemaVersion"] = 1,
            ["name"] = name,
            ["version"] = version,
            ["currency"] = "VND",
            ["rejectGates"] = rejectGates,
            ["approvalGates"] = approvalGates,
            ["base"] = baseRules,
            ["adjustments"] = adjustments,
            ["bounds"] = new JsonObject { ["floor"] = 0, ["ceiling"] = 1 }
        }.ToJsonString();

    private static JsonObject Rule(string name, string reasonCode, string reason, JsonObject when, JsonArray? recommendations = null)
    {
        var rule = new JsonObject { ["name"] = name, ["when"] = when, ["reasonCode"] = reasonCode, ["reason"] = reason };
        if (recommendations is not null)
        {
            rule["recommendations"] = recommendations;
        }

        return rule;
    }

    private static JsonObject Base(string name, decimal rate, JsonObject? when, string reasonCode = ReasonCodes.TierDeposit)
    {
        var rule = new JsonObject { ["name"] = name, ["rate"] = rate, ["reasonCode"] = reasonCode, ["reason"] = $"Cọc {rate.ToString(CultureInfo.InvariantCulture)}." };
        if (when is not null)
        {
            rule["when"] = when;
        }

        return rule;
    }

    private static JsonArray Recommendations(params (string Type, string Text)[] items) =>
        new(items.Select(item => (JsonNode?)new JsonObject { ["type"] = item.Type, ["text"] = item.Text }).ToArray());

    private static JsonObject All(params JsonObject[] conditions) =>
        new() { ["all"] = new JsonArray(conditions.Select(condition => (JsonNode?)condition).ToArray()) };

    private static JsonObject Compare(string field, string op, JsonNode? value) =>
        new() { ["field"] = field, ["op"] = op, ["value"] = value };

    private static JsonObject Compare(string field, string op, decimal value) => Compare(field, op, JsonValue.Create(value));

    private static JsonObject Compare(string field, string op, int value) => Compare(field, op, JsonValue.Create(value));

    private static JsonObject Compare(string field, string op, bool value) => Compare(field, op, JsonValue.Create(value));

    private static JsonObject Compare(string field, string op, string value) => Compare(field, op, JsonValue.Create(value));
}
