namespace Fantasia;

internal enum JournalDeltaKind { Accepted, Advanced, Completed }
internal readonly record struct JournalQuestState(uint Id, byte Sequence, bool WasCompleted);
internal sealed record JournalFrame(ulong Character,bool Watching,bool QuestEvent,bool CanRead,bool SafeToDisplay,
    IReadOnlyList<JournalQuestState> Active,IReadOnlySet<uint> Completed);
internal readonly record struct JournalDelta(uint QuestId,byte Sequence,JournalDeltaKind Kind);
internal sealed record JournalCapture(bool SkipConfirmation,IReadOnlyList<JournalDelta> Deltas);

// Observe quest progress and cutscene boundaries only; never advance the game,
// infer a skipped scene, guess a quest ID, or read future story data.
internal sealed class QuestRecapModel
{
    private const long BaselineAge=120_000, MaxUnclear=90_000, SafeWait=8_000, ConfirmStable=400, MinSafe=700;
    private ulong character;
    private JournalFrame? baseline,before;
    private long baselineAt, lastMovie, safeAt=-1, stableAt;
    private JournalDelta[] previous=[];
    private bool watching,skipConfirmed,observedMovie;
    public ulong Character=>character;
    public bool Pending=>observedMovie;
    public string Status {get;private set;}="ムービー後のジャーナル更新を待機しています。";
    public IReadOnlyList<uint> WatchedIds=>before?.Active.Select(q=>q.Id).ToArray()??[];

    public void Reset()
    {
        character=0;baseline=null;baselineAt=0;ClearPending();
        Status="ムービー後のジャーナル更新を待機しています。";
    }
    private void ClearPending()
    {
        before=null;watching=skipConfirmed=observedMovie=false;safeAt=-1;stableAt=lastMovie=0;previous=[];
    }

    public void ConfirmSkipOperation()
    {
        // Only a confirmed "Yes" button event in the already observed movie.
        // A successful skip is not inferred; the output is journal evidence.
        if(watching&&observedMovie)skipConfirmed=true;
    }

    public JournalCapture? Observe(long now,JournalFrame frame)
    {
        if(frame.Character==0||character!=frame.Character)
        {
            Reset();character=frame.Character;
            if(character==0)return null;
        }
        if(frame.Watching)
        {
            if(!observedMovie)
            {
                observedMovie=true;
                before=baseline!=null&&now-baselineAt<=BaselineAge?baseline:null;
                skipConfirmed=false;
            }
            watching=true;lastMovie=now;safeAt=-1;stableAt=0;previous=[];
            Status=before==null?"ムービー前の進行が不明なため、この回は表示しません。":"ムービー中：進行確定を待ちます。";
            return null;
        }
        watching=false;
        if(!observedMovie)
        {
            // Freeze the last quiet snapshot during quest dialogue. The game
            // sometimes updates progress on the same frame as the movie starts.
            if(!frame.CanRead){baseline=null;baselineAt=0;}
            else if(!frame.QuestEvent){baseline=frame;baselineAt=now;}
            return null;
        }
        if(now-lastMovie>MaxUnclear)
        {
            ClearPending();baseline=null;
            Status="進行の確定を確認できませんでした。";return null;
        }
        if(!frame.CanRead||!frame.SafeToDisplay||frame.QuestEvent)
        {
            // Do not attribute a later NPC conversation to a prior movie once
            // ordinary play had resumed. Until then, dialogue/loading can be
            // part of the same scene and must remain blocked.
            if(safeAt>=0&&frame.QuestEvent)
            {
                ClearPending();baseline=null;Status="別のイベントが始まったため、この回は表示しません。";return null;
            }
            safeAt=-1;stableAt=0;previous=[];
            return null;
        }
        if(before==null)
        {
            ClearPending();baseline=frame;baselineAt=now;
            Status="ムービー前の進行が不明なため表示しませんでした。";
            return null;
        }
        if(safeAt<0)safeAt=now;
        var changes=Compare(before,frame);
        if(!changes.SequenceEqual(previous))
        {previous=changes;stableAt=now;}
        if(changes.Length>0&&now-safeAt>=MinSafe&&now-stableAt>=ConfirmStable)
        {
            var capture=new JournalCapture(skipConfirmed,changes);
            ClearPending();baseline=frame;baselineAt=now;
            Status="新しく確定したジャーナルを取得します。";
            return capture;
        }
        if(now-safeAt>=SafeWait)
        {
            ClearPending();baseline=frame;baselineAt=now;
            Status="新しく解放されたジャーナルの段階を確認できませんでした。";
        }
        return null;
    }
    private static bool KnownStage(byte sequence)=>sequence is >=1 and <=23;
    private static JournalDelta[] Compare(JournalFrame before,JournalFrame after)
    {
        if(before.Character!=after.Character||!after.CanRead||!after.SafeToDisplay)return [];
        // Hidden, malformed and repeat-completed quest work is excluded by the
        // boundary; duplicate IDs fail closed as an ambiguous snapshot.
        if(before.Active.GroupBy(q=>q.Id).Any(g=>g.Count()!=1)||after.Active.GroupBy(q=>q.Id).Any(g=>g.Count()!=1))return [];
        var old=before.Active.ToDictionary(q=>q.Id);
        var next=after.Active.ToDictionary(q=>q.Id);
        List<JournalDelta> result=[];
        foreach(var q in after.Active.OrderBy(q=>q.Id))
        {
            if(q.Id<65537||q.WasCompleted||after.Completed.Contains(q.Id)||!KnownStage(q.Sequence))continue;
            if(!old.TryGetValue(q.Id,out var prior))
            {result.Add(new(q.Id,q.Sequence,JournalDeltaKind.Accepted));continue;}
            // Read only the actual observed destination stage, not an assumed
            // range of intervening stages (branches may have been skipped).
            if(!prior.WasCompleted&&prior.Sequence<q.Sequence&&prior.Sequence<24)
                result.Add(new(q.Id,q.Sequence,JournalDeltaKind.Advanced));
        }
        foreach(var q in before.Active.OrderBy(q=>q.Id))
            if(q.Id>=65537&&!q.WasCompleted&&!before.Completed.Contains(q.Id)&&!next.ContainsKey(q.Id)&&after.Completed.Contains(q.Id))
                result.Add(new(q.Id,0,JournalDeltaKind.Completed));
        return result.OrderBy(q=>q.QuestId).ToArray();
    }
    public void SetResultStatus(string status)=>Status=status;
}

// A deliberate UI event, not a time-based cutscene heuristic. The yes/no
// dialog must be the cutscene agent's exact live dialog and exact Yes node.
internal readonly record struct SkipConfirmationEvidence(bool Watching,uint AgentDialogId,uint ActualDialogId,bool CallbackPresent,
    bool Visible,bool YesEnabled,bool ButtonClick,nint YesNode,nint EventTarget)
{
    public bool Matches=>Watching&&AgentDialogId!=0&&AgentDialogId==ActualDialogId&&CallbackPresent&&Visible&&YesEnabled&&ButtonClick&&
        YesNode!=0&&EventTarget==YesNode;
}

internal sealed record JournalEntry(uint QuestId,string QuestName,JournalDeltaKind Kind,string Text);
internal sealed record JournalRecap(bool SkipConfirmation,IReadOnlyList<JournalEntry> Entries,int Unavailable);

// Rendering data is session-only. A second proof from the live snapshot is
// required by the adapter before it supplies each entry.
internal sealed class QuestRecapPresentation(Func<JournalDelta,JournalEntry?> read)
{
    public JournalRecap? Latest {get;private set;}
    public bool Open {get;private set;}
    private long closeAt;
    public void Reset(){Latest=null;Open=false;closeAt=0;}
    public void Close()=>Open=false;
    public void Toggle()
    {
        if(Latest==null)return;
        Open=!Open;closeAt=0;
    }
    public void Show(){if(Latest!=null){Open=true;closeAt=0;}}
    public void Tick(long now,bool watching)
    {
        if(watching||closeAt!=0&&now>=closeAt)Open=false;
    }
    public JournalRecap? Accept(JournalCapture capture,long now,bool allMovies,int seconds)
    {
        List<JournalEntry> entries=[];
        // Bound accidental CPU/UI work if a bizarre snapshot updates dozens of
        // quests. No data from unproven or truncated entries is requested.
        int unavailable=Math.Max(0,capture.Deltas.Count-4);
        foreach(var delta in capture.Deltas.Take(4))
        {
            JournalEntry? entry=read(delta);
            if(entry==null)unavailable++;
            else entries.Add(entry);
        }
        if(entries.Count==0)return null;
        Latest=new(capture.SkipConfirmation,entries,unavailable);
        Open=seconds>0&&(capture.SkipConfirmation||allMovies);
        closeAt=Open?now+Math.Clamp(seconds,0,90)*1000L:0;
        return Latest;
    }
}
