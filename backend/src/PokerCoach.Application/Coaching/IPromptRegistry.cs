namespace PokerCoach.Application.Coaching;

/// <summary>One named block of the coaching prompt library (read-only catalog).</summary>
public sealed record PromptBlockInfo(string Name, string Category, string Text);

/// <summary>The assembled instructions for a task, as they would be sent to the model.</summary>
public sealed record PromptPreviewResult(string TaskName, string AssembledInstructions);

/// <summary>Read-only catalog of the AI coaching prompt blocks and a preview assembler.</summary>
public interface IPromptRegistry
{
    IReadOnlyList<PromptBlockInfo> ListBlocks();

    PromptPreviewResult? PreviewTask(string taskName, string stakesLevel, string format);
}
