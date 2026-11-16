using PokerCoach.Application.Coaching;

namespace PokerCoach.Infrastructure.Coaching;

/// <summary>Read-only catalog backed by the static prompt constants in <see cref="AnthropicCoachingModel"/>.</summary>
internal sealed class PromptRegistry : IPromptRegistry
{
    private static readonly IReadOnlyList<PromptBlockInfo> Blocks = AnthropicCoachingModel.GetPromptBlocks()
        .Select(b => new PromptBlockInfo(b.Name, b.Category, b.Text.Trim()))
        .ToList();

    public IReadOnlyList<PromptBlockInfo> ListBlocks() => Blocks;

    public PromptPreviewResult? PreviewTask(string taskName, string stakesLevel, string format)
    {
        var stakes = AnthropicCoachingModel.ParseStakes(stakesLevel);
        var tableFormat = AnthropicCoachingModel.ParseFormat(format);
        var assembled = AnthropicCoachingModel.AssembleInstructions(taskName, stakes, tableFormat);
        return assembled is null ? null : new PromptPreviewResult(taskName, assembled);
    }
}
