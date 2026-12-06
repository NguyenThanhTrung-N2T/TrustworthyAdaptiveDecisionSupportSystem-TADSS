using Shared.DecisionContractSDK.Enums;

namespace TADSS.Policy.Documents;

/// <summary>Khuyến nghị gắn với cổng chờ duyệt.</summary>
/// <param name="Type">Loại khuyến nghị của contract.</param>
/// <param name="Text">Mô tả cho người duyệt.</param>
public sealed record RecommendationSpec(RecommendationType Type, string Text);
