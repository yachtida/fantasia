namespace Fantasia;

internal enum DutyMemoQueueState { None=0,Pending=1,Queued=2,Ready=3,Accepted=4,InContent=5 }
internal readonly record struct DutyMemoView(uint MatchedDuty,uint LoadingDuty,uint EntryDuty,bool WaitingForRoulette,int RemainingSeconds);

// All inputs are snapshots of confirmed client state. Never use a roulette ID as a CFC ID.
internal sealed class DutyEntryMemo
{
    private uint _matched,_actual;
    private int _ticket;
    private bool _queueSeen,_accepted,_entryPending,_lastReadable;
    private long _lastTick,_remainingMs;

    private void ClearQueue(){_matched=0;_ticket=0;_queueSeen=false;_accepted=false;}
    public void Reset(){ClearQueue();_actual=0;_entryPending=false;_lastReadable=false;_lastTick=0;_remainingMs=0;}

    public DutyMemoView Update(long now,DutyMemoQueueState queue,int ticket,uint confirmedMatch,bool roulette,
        uint actualDuty,bool loading,bool readable,int durationSeconds,bool localAttack=false)
    {
        durationSeconds=Math.Clamp(durationSeconds,0,60);
        if(queue is DutyMemoQueueState.Ready or DutyMemoQueueState.Accepted)
        {
            // A new matching window must not inherit a previous, canceled match.
            if(!_queueSeen||ticket!=0&&_ticket!=0&&ticket!=_ticket)ClearQueue();
            _queueSeen=true;
            if(ticket!=0)_ticket=ticket;
            if(confirmedMatch!=0)_matched=confirmedMatch;
            if(queue==DutyMemoQueueState.Accepted)_accepted=true;
        }
        else if(queue==DutyMemoQueueState.InContent&&_queueSeen)
        {
            _accepted=true;
        }
        else if(!(loading&&_accepted))
        {
            ClearQueue();
        }

        if(actualDuty!=_actual)
        {
            _actual=actualDuty;
            _remainingMs=actualDuty!=0?durationSeconds*1000L:0;
            _entryPending=actualDuty!=0;
            _lastReadable=false;
        }
        if(localAttack&&actualDuty!=0&&!loading){_remainingMs=0;_entryPending=false;}
        if(durationSeconds==0)_remainingMs=0;
        else _remainingMs=Math.Min(_remainingMs,durationSeconds*1000L);

        uint loadingDuty=0,entryDuty=0,matchedDuty=0;
        bool canRead=readable&&!loading&&actualDuty!=0;
        if(loading)
        {
            if(_entryPending&&actualDuty!=0)loadingDuty=actualDuty;
            else if(_accepted&&_matched!=0&&(actualDuty==0||actualDuty==_matched))loadingDuty=_matched;
        }
        else if(canRead)
        {
            // Time is only spent while in the actual duty, after loading/cutscenes.
            // A stalled game frame must not consume an entire reading window.
            if(_lastReadable&&now>=_lastTick)_remainingMs=Math.Max(0,_remainingMs-Math.Min(now-_lastTick,1000));
            _entryPending=false;
            ClearQueue();
            if(_remainingMs>0)entryDuty=actualDuty;
        }
        else if(actualDuty==0&&(queue is DutyMemoQueueState.Ready or DutyMemoQueueState.Accepted))
        {
            matchedDuty=_matched;
        }
        _lastTick=now;
        _lastReadable=canRead;
        bool waiting=actualDuty==0&&!loading&&queue==DutyMemoQueueState.Ready&&roulette&&matchedDuty==0;
        return new(matchedDuty,loadingDuty,entryDuty,waiting,(int)Math.Ceiling(_remainingMs/1000.0));
    }
}
