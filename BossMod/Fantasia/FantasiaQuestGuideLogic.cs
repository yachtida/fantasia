namespace BossMod;

internal readonly record struct QuestGuidePoint(uint Territory, uint Map, Vector3 Position)
{
    public bool Valid => Territory != 0 && Map != 0 && float.IsFinite(Position.X) &&
        float.IsFinite(Position.Y) && float.IsFinite(Position.Z);
}

internal readonly record struct QuestGuideCandidate(uint Sequence, bool Checked, QuestGuidePoint Point);

internal static class FantasiaQuestGuideLogic
{
    // Quest.ToDoCompleteSeq denotes the step of this objective, including 255 for turn-in.
    // Never advance to a later step just because the current one has no marker.
    public static List<QuestGuidePoint> Select(uint sequence, IEnumerable<QuestGuideCandidate> candidates)
    {
        var results = new List<QuestGuidePoint>();
        foreach (var c in candidates)
            if (c.Sequence == sequence && !c.Checked && c.Point.Valid && !results.Contains(c.Point))
                results.Add(c.Point);
        return results;
    }

    // Confirmed corrections for raw AetherCurrent rows that reference the wrong quest.
    // Apply only if the game's original mapping still matches the known erroneous pair.
    public static uint CurrentQuest(uint current, uint quest) => (current, quest) switch
    {
        (2818065,67328) => 67326,
        (2818066,67334) => 67333,
        (2818096,67365) => 67364,
        (2818110,67437) => 67410,
        (2818328,70030) => 69793,
        _ => quest
    };
}
