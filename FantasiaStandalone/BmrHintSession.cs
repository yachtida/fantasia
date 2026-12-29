namespace Fantasia;

// UI-only consumer. The factory is injected so the real state transitions and
// presentation can be exercised without loading Dalamud or starting a game.
internal sealed class BmrHintSession(Func<IBmrHintReader> connect)
{
    private BmrExternalHints? external;
    private bool inCombat,enabled,awaitingNewPull;
    private long retryAt;
    public string Status {get;private set;}="戦闘通知：BMR接続待ち";
    public void Reset()
    {
        awaitingNewPull=false;inCombat=false;retryAt=0;
        external?.Reset();Status="戦闘待機中";
    }
    public void Wipe()
    {
        awaitingNewPull=true;inCombat=false;external?.Reset();Status="全滅後：次の戦闘を待機";
    }
    public void Suspend()
    {
        // Called while loading, dead or watching a cutscene. Do not turn a wipe
        // guard into 'new pull' just because the player was temporarily unreadable.
        inCombat=false;external?.Reset();retryAt=0;Status=awaitingNewPull?"全滅後：次の戦闘を待機":"戦闘待機中";
    }
    public void Update(long now,uint zone,uint duty,bool allow,bool fighting,string player)
    {
        enabled=allow;
        if(!allow){Suspend();Status="戦闘通知は無効";return;}
        if(awaitingNewPull)
        {
            if(fighting)return;
            awaitingNewPull=false;
        }
        inCombat=fighting&&duty!=0&&zone!=0;
        if(now<retryAt)return;
        try
        {
            external??=new BmrExternalHints(connect());
            external.Refresh(now,zone,duty,inCombat,player);
            Status=external.Status;
        }
        catch(Exception)
        {
            external=null;retryAt=now+2000;
            Status="BMR IPCに接続できません：戦闘通知なし";
        }
    }
    public IReadOnlyList<FantasiaHudLine> Rows(bool showRaidwide,bool showMechanic)
    {
        if(!enabled||!inCombat||awaitingNewPull)return [];
        if(external?.Active==true)return external.HudRows(showRaidwide,showMechanic).ToArray();
        // A passive indicator (no warning icon or sound). Never fabricate a
        // mechanic when BMR's module is absent, inactive, disabled or outdated.
        return showMechanic||showRaidwide?[new(Status,FantasiaHudTone.Normal)]:[];
    }
}
