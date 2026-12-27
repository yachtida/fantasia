namespace Fantasia;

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

    public static bool MatchesFlag(QuestGuidePoint point,uint territory,uint map,float x,float z) =>
        point.Valid&&territory==point.Territory&&map==point.Map&&float.IsFinite(x)&&float.IsFinite(z)&&
        MathF.Abs(x-point.Position.X)<.1f&&MathF.Abs(z-point.Position.Z)<.1f;

    // Movement must never use a stale flag if the native write is rejected.
    public static bool MarkAndMove(QuestGuidePoint point,Func<bool> mark,Action start)
    {
        if(!point.Valid||!mark())return false;
        start();
        return true;
    }

    public static uint? NextSequence(uint current,IEnumerable<uint> sequences)
    {
        uint? next=null;
        foreach(var seq in sequences)
            if(seq>current&&seq<=255&&(!next.HasValue||seq<next.Value))next=seq;
        return next;
    }

    // The game uses script file IDs, e.g. HeaVnz401_01819, in the corresponding quest/018 sheet.
    public static string? QuestTextSheet(uint id,string script)
    {
        if(id<65536||id>=131072||string.IsNullOrWhiteSpace(script))return null;
        foreach(var c in script)if(!char.IsAsciiLetterOrDigit(c)&&c!='_')return null;
        uint number=id&0xffff;
        if(!script.EndsWith("_"+number.ToString("D5",System.Globalization.CultureInfo.InvariantCulture),StringComparison.Ordinal))return null;
        return $"quest/{number/100:D3}/{script}";
    }

    // A dynamic text payload may be stripped from a future objective. Do not invent its target.
    public static string PreviewText(string text)
    {
        text=text.Trim();
        if(text.Length==0)return "";
        if(text.StartsWith("を")||text.StartsWith("に")||text.StartsWith("と")||text.StartsWith("の"))
            return "対象"+text+"（詳細は進行時に確定）";
        return text;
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

