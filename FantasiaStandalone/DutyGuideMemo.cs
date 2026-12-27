namespace Fantasia;

internal enum DutyGuideMemoKind { Critical, Note, Mechanic, Status }
internal readonly record struct DutyGuideMemoEntry(string Text, DutyGuideMemoKind Kind);

// Shared by CF, live guide and expanded details. Never discard the rest of the
// encounter merely because one critical warning or researched note exists.
internal static class DutyGuideMemo
{
    public static IReadOnlyList<DutyGuideMemoEntry> Build(DutyGuideStage stage, int max, Func<uint,string> actionName, bool detailed=false)
    {
        List<DutyGuideMemoEntry> rows=[];
        HashSet<string> texts=new(StringComparer.Ordinal);
        max=Math.Max(1,max);
        void Add(string text,DutyGuideMemoKind kind)
        {
            if(!string.IsNullOrWhiteSpace(text)&&texts.Add(text.Trim()))
                rows.Add(new(text.Trim(),kind));
        }
        foreach(var warning in stage.Critical)Add(warning,DutyGuideMemoKind.Critical);
        foreach(var note in stage.Notes)
        {
            if(rows.Count>=max&&!detailed)break;
            Add(note,DutyGuideMemoKind.Note);
        }
        var specificCount=rows.Count;
        // First show mechanically distinct categories, then named variations in the full view.
        var kinds=new HashSet<string>(StringComparer.Ordinal);
        var names=new HashSet<string>(StringComparer.Ordinal);
        List<(DutyGuideCard Card,string Name)> candidates=[];
        var sorted=(DutyGuideCard[])stage.Cards.Clone();
        Array.Sort(sorted,(a,b)=>a.Priority!=b.Priority?b.Priority.CompareTo(a.Priority):a.Action.CompareTo(b.Action));
        foreach(var card in sorted)
        {
            var name=actionName(card.Action);
            if(string.IsNullOrWhiteSpace(name)||!names.Add(name))continue;
            candidates.Add((card,name));
        }
        foreach(var (card,name) in candidates)
        {
            if(rows.Count>=max&&!detailed)break;
            if(kinds.Add(card.Type))Add(name+"： "+card.Text,DutyGuideMemoKind.Mechanic);
        }
        if(detailed)
            foreach(var (card,name) in candidates)Add(name+"： "+card.Text,DutyGuideMemoKind.Mechanic);
        if(rows.Count==0)Add("攻略データ未登録。画面の予兆を確認。",DutyGuideMemoKind.Status);
        else if(specificCount==0)rows.Insert(0,new("固有の攻略詳細は未確認。以下は判定データから。",DutyGuideMemoKind.Status));
        return rows;
    }
}

