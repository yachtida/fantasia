namespace Fantasia;

internal sealed record NativeQuestCard(uint Id,byte Sequence,string Name,string Objective,string Next,string Place,bool HasTarget,bool Tracked);
internal enum NativeQuestAction { Track,Mark,Move,Start }
internal enum NativeNavTab { Quests,Currents,Automation,Duties,Bookmarks }
internal enum NativeNavKind { Quest,FieldCurrent,CurrentQuest,Provider,Duty,Bookmark,BookmarkRegister,WindFolder }
internal enum NativeNavAction { Track,Mark,Move,Start,OpenProvider,ProviderConfig,ProviderJournal,ProviderStop,Map,Register,ToggleFolder }
internal sealed record NativeNavButton(NativeNavAction Action,string Label,bool Enabled=true);
internal sealed record NativeNavItem(NativeNavKind Kind,uint Id,uint Territory,NativeQuestCard? Quest,bool Accepted,string Title,string Objective,string Next,string Place,IReadOnlyList<NativeNavButton> Buttons);
internal sealed record NativeNavPage(string Header,IReadOnlyList<NativeNavItem> Items);
internal static class NativeQuestModel
{
    public const int PageSize=10;
    public const int RowIconSize=18;
    public static int PreferredAction(IReadOnlyList<NativeNavButton> buttons)
    {
        for(int i=0;i<buttons.Count;i++)if(buttons[i].Enabled&&buttons[i].Action==NativeNavAction.Move)return i;
        for(int i=0;i<buttons.Count;i++)if(buttons[i].Enabled)return i;
        return -1;
    }
    public static int PageCount(int count)=>Math.Max(1,(count+PageSize-1)/PageSize);
    public static int ClampPage(int page,int count)=>Math.Clamp(page,0,PageCount(count)-1);
    public static int ListFocusNavIndex(int page,int selected,int count)
    {
        if(count<=0)return 0;
        int first=ClampPage(page,count)*PageSize;
        return 10+Math.Clamp(selected,first,Math.Min(count-1,first+PageSize-1))-first;
    }
    public static string PageLabel(int page,int count)=>count==0?"0 / 0":$"{ClampPage(page,count)+1} / {PageCount(count)}";
    public static NativeNavTab StepTab(NativeNavTab current,int delta)
        =>(NativeNavTab)(((int)current+Math.Sign(delta)+5)%5);
    public static bool SameItem(NativeNavItem a,NativeNavItem b)=>a.Kind==b.Kind&&a.Id==b.Id&&a.Territory==b.Territory;
    public static List<NativeNavItem> StableCards(IEnumerable<NativeNavItem> previous,IEnumerable<NativeNavItem> fresh)
    {
        var latest=fresh.DistinctBy(x=>(x.Kind,x.Id,x.Territory)).ToList();
        var byKey=latest.ToDictionary(x=>(x.Kind,x.Id,x.Territory));
        var ordered=new List<NativeNavItem>();
        foreach(var old in previous)
            if(byKey.Remove((old.Kind,old.Id,old.Territory),out var item))ordered.Add(item);
        foreach(var item in latest)
            if(byKey.Remove((item.Kind,item.Id,item.Territory)))ordered.Add(item);
        return ordered;
    }
    // The game Scenario Guide supplies the primary/secondary job-quest IDs.
    // Normalize its low-16-bit identifiers, discard duplicates and recheck live eligibility.
    public static IEnumerable<uint> OfferedJobQuestIds(IEnumerable<ushort> advertised,Func<uint,bool> available)
        =>advertised.Where(id=>id!=0).Select(id=>0x10000u|id).Distinct().Where(available);
    public static int? JobQuestLevel(int level,uint job,uint requiredJob,int firstLevel,bool firstMatches,int secondLevel,bool secondMatches)
    {
        if(job==0||level<=0||requiredJob!=0&&requiredJob!=job)return null;
        int? result=firstMatches&&firstLevel<=level?Math.Max(1,firstLevel):null;
        if(secondMatches&&secondLevel<=level)result=result.HasValue?Math.Min(result.Value,Math.Max(1,secondLevel)):Math.Max(1,secondLevel);
        return result;
    }
    public static bool JobQuestAvailable(bool accepted,bool complete,bool locked,bool prerequisite,bool duty,int? requiredLevel)
        =>!accepted&&!complete&&!locked&&prerequisite&&duty&&requiredLevel.HasValue;
    // Stable within each group, while ensuring an available job quest cannot be
    // buried on a later page. A newly accepted quest keeps the same item identity.
    public static List<NativeNavItem> QuestCards(IEnumerable<NativeNavItem> previous,IEnumerable<NativeNavItem> fresh)
        =>StableCards(previous,fresh).OrderBy(x=>x.Accepted&&x.Quest?.Tracked==true?0:!x.Accepted?1:2).ToList();
    public static string QuestHeader(int accepted,int available)
        =>available==0?$"進行中クエスト {accepted}件":$"進行中 {accepted}件 / ジョブ受注可 {available}件";
    public static int FocusNeighbor(IReadOnlyList<NativeFocusPosition> points,int id,int dx,int dy)
    {
        var source=points.FirstOrDefault(p=>p.Id==id);
        if(source.Id!=id)return id;
        var forward=points.Where(p=>p.Id!=id&&((p.X-source.X)*dx+(p.Y-source.Y)*dy)>0.1f)
            .Select(p=>new{p.Id,Score=Math.Abs((p.X-source.X)*dx+(p.Y-source.Y)*dy)+4*Math.Abs((p.X-source.X)*dy+(p.Y-source.Y)*dx)})
            .OrderBy(p=>p.Score).ThenBy(p=>p.Id).FirstOrDefault();
        return forward?.Id??id;
    }
    public static bool SameStage(NativeQuestCard shown,uint actualId,byte actualSequence,bool accepted)
        =>accepted&&shown.Id!=0&&shown.Id==actualId&&shown.Sequence==actualSequence;
    public static bool SameCurrent(uint shownTerritory,uint actualTerritory,uint shownId,uint actualId,bool unlocked)
        =>shownId!=0&&shownTerritory==actualTerritory&&shownId==actualId&&!unlocked;
    public static IReadOnlyList<NativeNavButton> QuestButtons(bool accepted,bool tracked,bool target,bool canStart)
    {
        List<NativeNavButton> buttons=[];
        if(accepted)buttons.Add(new(NativeNavAction.Track,tracked?"追跡解除":"追跡設定"));
        buttons.Add(new(NativeNavAction.Mark,"マーク",target));buttons.Add(new(NativeNavAction.Move,"移動",target));
        if(canStart)buttons.Add(new(NativeNavAction.Start,"自動進行"));
        return buttons;
    }
    public static IEnumerable<T> OrderWindAreas<T>(IEnumerable<T> areas,uint current,Func<T,uint> territory,Func<T,uint> expansion)
        =>areas.OrderByDescending(a=>territory(a)==current).ThenBy(expansion).ThenBy(territory);
    public static bool WindAreaVisible(uint area,uint current,int obtained,bool unlockedCrystal,bool discovered,bool showUnvisited)
        =>area==current||obtained>0||unlockedCrystal||discovered||showUnvisited;
    public static IReadOnlyList<NativeNavItem> WindFolderRows(uint area,string name,int done,int total,bool current,bool expanded,IReadOnlyList<NativeNavItem> missing)
    {
        if(missing.Count==0&&!current)return [];
        var folder=new NativeNavItem(NativeNavKind.WindFolder,area,area,null,false,
            $"{(expanded?"▼":"▶")} {name}  {(missing.Count==0?"完了":$"残り{missing.Count}")}",
            $"取得済み {done}/{total}・残り{missing.Count}件"+(current?"（現在地）":""),
            expanded?"決定で閉じる":"決定で開く",name,[new(NativeNavAction.ToggleFolder,expanded?"閉じる":"開く")]);
        return expanded?new[]{folder}.Concat(missing).ToArray():[folder];
    }
    public static string Compact(string? text,int max)
    {
        var value=(text??"").Replace('\n',' ').Replace('\r',' ').Trim();
        if(value.Length<=max)return value;
        int n=Math.Max(0,max-1);
        if(n>0&&char.IsHighSurrogate(value[n-1]))n--;
        return value[..n]+"…";
    }
}

internal readonly record struct NativeFocusPosition(int Id,float X,float Y);
internal struct NativeShoulderInput
{
    private bool _active,_left,_right;
    public int Update(bool active,bool left,bool right)
    {
        // Never treat a held button as a new edge when focus enters the addon.
        int delta=active&&_active&&!(left&&right)?left&&!_left?-1:right&&!_right?1:0:0;
        _active=active;_left=left;_right=right;
        return delta;
    }
}

internal readonly record struct NativeBumperSample(ushort Suppress,int Step);
internal struct NativeBumperCaptureState
{
    // Identical to the official GamepadButtonsFlags masks; no other bits can be owned.
    public const ushort Left=0x0100,Right=0x0800,Shoulders=Left|Right,Triggers=0x0200|0x1000;
    private ushort _previousRaw,_owned;
    private bool _active;
    public NativeBumperSample Sample(bool focused,ushort raw,ushort pressed)
    {
        bool active=focused&&(raw&Triggers)==0;
        ushort fresh=active?(ushort)((raw|pressed)&Shoulders&~_previousRaw):(ushort)0;
        // On entry, don't steal a shoulder already held from the gameplay context.
        if(!_active)fresh=(ushort)(fresh&pressed);
        _owned|=fresh;
        ushort suppression=_owned;
        int step=0;
        if(active&&(raw&Shoulders)!=Shoulders)
            step=fresh==Left?-1:fresh==Right?1:0;
        // Continue swallowing the release of a press captured by our window even
        // if focus changes before release. A subsequent fresh press is untouched.
        _owned=(ushort)(_owned&raw);
        _previousRaw=raw;_active=active;
        return new(suppression,step);
    }
    public static ushort Filter(ushort buttons,ushort suppress)=>(ushort)(buttons&~(suppress&Shoulders));
}

// Separate CF-only ZR edge ownership. Require a neutral sample on entry, avoid
// stealing ZL+ZR combinations, and do not retrigger a held press when ownership
// moves directly from the CF window to the memo window.
internal readonly record struct NativeRightTriggerSample(ushort Suppress,bool Pressed);
internal struct NativeRightTriggerState
{
    public const ushort ZL=0x0200,ZR=0x1000;
    private bool _armed,_held,_owned;
    public bool Owned=>_owned;
    public NativeRightTriggerSample Sample(bool active,ushort raw,ushort pressed)
    {
        bool held=(raw&ZR)!=0,edge=(pressed&ZR)!=0;
        if(!active)_armed=false;
        else if(!held&&!edge)_armed=true;
        bool fire=active&&_armed&&!_held&&(held||edge)&&(raw&ZL)==0;
        if(fire){_owned=true;_armed=false;}
        ushort mask=_owned?ZR:(ushort)0;
        if(!held)_owned=false;
        _held=held;
        return new(mask,fire);
    }
}
