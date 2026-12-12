using Helldivers.Models.Domain.Localization;
using Helldivers.Models.V1;
using Helldivers.Models.V1.Assignments;
using Task = Helldivers.Models.V1.Assignments.Task;

namespace Helldivers.Core.Mapping.V1;

/// <summary>
/// Handles mapping for <see cref="Assignment" />.
/// </summary>
public sealed class AssignmentMapper
{
    /// <summary>
    /// Maps a set of multi-language <see cref="Assignment" />s into a list of <see cref="Assignment" />.
    /// </summary>
    public IEnumerable<Assignment> MapToV1(MappingContext context)
    {
        // Group all translations of each assignment in a single pass.
        foreach (var translations in TranslationIndex.Group(context.Assignments, assignment => assignment.Id32))
            yield return MapToV1(translations);
    }

    /// <summary>
    /// Maps all translations of an <see cref="Assignment" /> into one assignment.
    /// </summary>
    private Assignment MapToV1(Dictionary<string, Models.ArrowHead.Assignment> translations)
    {
        var invariant = translations.First().Value;
        var titles = translations.Select(assignment => new KeyValuePair<string, string>(assignment.Key, assignment.Value.Setting.OverrideTitle));
        var briefings = translations.Select(assignment => new KeyValuePair<string, string>(assignment.Key, assignment.Value.Setting.OverrideBrief));
        var descriptions = translations.Select(assignment => new KeyValuePair<string, string>(assignment.Key, assignment.Value.Setting.TaskDescription));
        var expiration = DateTime.UtcNow.AddSeconds(invariant.ExpiresIn);

        return new Assignment(
            Id: invariant.Id32,
            Progress: invariant.Progress,
            Title: LocalizedMessage.FromStrings(titles),
            Briefing: LocalizedMessage.FromStrings(briefings),
            Description: LocalizedMessage.FromStrings(descriptions),
            Tasks: invariant.Setting.Tasks.Select(MapToV1).ToList(),
            Reward: MapToV1(invariant.Setting.Reward),
            Rewards: invariant.Setting.Rewards.Select(MapToV1).Where(reward => reward is not null).ToList()!,
            Expiration: expiration,
            Flags: invariant.Setting.Flags
        );
    }

    private Task MapToV1(Models.ArrowHead.Assignments.Task task)
    {
        return new Task(
            Type: task.Type,
            Values: task.Values,
            ValueTypes: task.ValueTypes
        );
    }

    private Reward? MapToV1(Models.ArrowHead.Assignments.Reward? reward)
    {
        if (reward is null)
            return null;

        return new Reward(
            Type: reward.Type,
            Amount: reward.Amount
        );
    }
}
