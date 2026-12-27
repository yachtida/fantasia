namespace Fantasia;

internal readonly record struct FollowFrame(ulong Player,uint Territory,ulong Member,Vector3 Here,Vector3 Target,bool Allowed,bool Manual,bool Conflict);
internal interface IPartyFollowEngine
{
    bool Ready{get;}
    bool ExternalBusy{get;}
    bool Moving{get;}
    Task<List<Vector3>> Find(Vector3 start,Vector3 target,CancellationToken cancel);
    void Move(List<Vector3> path);
    void Stop();
}
internal static class PartyFollowLogic
{
    internal static bool Finite(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
    internal static bool Valid(FollowFrame f)=>f.Player!=0&&f.Member!=0&&f.Member!=f.Player&&f.Territory!=0&&Finite(f.Here)&&Finite(f.Target)&&f.Allowed&&!f.Manual&&!f.Conflict;

    // Keep an actual reachable route and terminate at the first intersection
    // with the desired 3D distance sphere around the party member.
    internal static List<Vector3>? Approach(Vector3 origin,IReadOnlyList<Vector3> path,Vector3 target,float radius)
    {
        if(!Finite(origin)||!Finite(target)||!float.IsFinite(radius)||radius<.5f||path.Count==0||
           path.Any(p=>!Finite(p))||Vector3.Distance(path[^1],target)>2.5f)return null;
        if(Vector3.Distance(origin,target)<=radius)return [];
        var result=new List<Vector3>();var prev=origin;
        foreach(var point in path)
        {
            var d=point-prev;
            float a=Vector3.Dot(d,d);
            if(a<.0001f)continue;
            var v=prev-target;
            float b=2*Vector3.Dot(v,d),c=Vector3.Dot(v,v)-radius*radius;
            float det=b*b-4*a*c;
            if(det>=0)
            {
                float t=(-b-MathF.Sqrt(det))/(2*a);
                if(t>=0&&t<=1)
                {
                    result.Add(prev+d*t);return result;
                }
            }
            result.Add(point);prev=point;
        }
        return Vector3.Distance(prev,target)<=radius+.75f?result:null;
    }
}

// At most one cancellable path computation, no automatic actions/teleport/mount,
// no persistent tracking past an unsafe state. The local path backend is shared.
internal sealed class PartyFollowSession(IPartyFollowEngine engine):IDisposable
{
    private Task<List<Vector3>>? _pending;
    private CancellationTokenSource? _cts;
    private ulong _player;
    private uint _territory;
    private Vector3 _origin,_plannedTarget;
    private long _nextPlan,_started;
    private bool _ownsPath;
    private int _failures;
    public ulong Member{get;private set;}
    public bool Active=>Member!=0;
    public float Distance{get;private set;}
    public string Status{get;private set;}="パーティメンバーを選択して追従を開始できます。";
    public bool Start(FollowFrame frame,long now)
    {
        if(Active)Stop("追従を解除しました。");
        if(!PartyFollowLogic.Valid(frame)){Status="戦闘外で同じエリアのパーティメンバーを選択してください。";return false;}
        try
        {
            if(!engine.Ready){Status="vnavmeshを有効にし、地形データの準備完了を待ってください。";return false;}
            if(engine.ExternalBusy||engine.Moving){Status="別の移動を中止してから追従してください。";return false;}
            _player=frame.Player;_territory=frame.Territory;Member=frame.Member;
            Distance=Math.Max(.5f,Vector3.Distance(frame.Here,frame.Target));_nextPlan=now;_failures=0;
            Status=$"追従開始：距離 {Distance:0.0}y（戦闘外）";return true;
        }
        catch(Exception){Status="追従エンジンに接続できません。";return false;}
    }
    public void Update(FollowFrame frame,long now)
    {
        if(!Active)return;
        if(!PartyFollowLogic.Valid(frame)||frame.Player!=_player||frame.Territory!=_territory||frame.Member!=Member)
        {Stop("戦闘・手動移動・対象消失などを検知したため追従を解除しました。");return;}
        try
        {
            if(!engine.Ready||engine.ExternalBusy){Stop("別の移動または地形準備の変化で追従を解除しました。");return;}
            float distance=Vector3.Distance(frame.Here,frame.Target);
            if(distance<=Distance+.25f)
            {
                ForgetPending();StopPath();_failures=0;return;
            }
            if(_pending is {} task)
            {
                if(now-_started>4000){ForgetPending();Retry(now);return;}
                if(!task.IsCompleted)return;
                _pending=null;_cts?.Dispose();_cts=null;
                if(!task.IsCompletedSuccessfully){_=task.Exception;Retry(now);return;}
                if(Vector3.Distance(frame.Here,_origin)>2.5f||Vector3.Distance(frame.Target,_plannedTarget)>3f)
                { _nextPlan=now+250;return; }
                var path=PartyFollowLogic.Approach(_origin,task.Result,_plannedTarget,Distance);
                if(path==null){Retry(now);return;}
                if(path.Count==0){_nextPlan=now+500;return;}
                if(engine.Moving||engine.ExternalBusy){Stop("別の移動を検知したため追従を解除しました。");return;}
                engine.Move(path);_ownsPath=true;_failures=0;_nextPlan=now+1000;return;
            }
            if(_ownsPath)
            {
                if(!engine.Moving)_ownsPath=false;
                else if(now>=_nextPlan&&Vector3.Distance(frame.Target,_plannedTarget)>4f)StopPath();
                else return;
            }
            if(engine.Moving){Stop("別の移動を検知したため追従を解除しました。");return;}
            if(distance<Distance+1.0f||now<_nextPlan)return;
            _origin=frame.Here;_plannedTarget=frame.Target;_started=now;
            _cts=new();_pending=engine.Find(_origin,_plannedTarget,_cts.Token);
        }
        catch(Exception){Stop("追従の経路処理を中止しました。");}
    }
    private void Retry(long now)
    {
        if(++_failures>=3)Stop("到達可能な地上経路が見つからないため追従を解除しました。");
        else _nextPlan=now+800;
    }
    private void ForgetPending()
    {
        var task=_pending;var cts=_cts;_pending=null;_cts=null;
        if(cts==null)return;
        try{if(task!=null&&!task.IsCompleted)cts.Cancel();}catch{}
        if(task!=null)_=task.ContinueWith(t=>{_=t.Exception;cts.Dispose();},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        else cts.Dispose();
    }
    private void StopPath()
    {
        if(!_ownsPath)return;
        _ownsPath=false;
        if(engine.Moving)engine.Stop();
    }
    public void Stop(string reason)
    {
        Member=0;ForgetPending();
        try{StopPath();Status=reason;}
        catch{Status="追従停止通知に失敗しました。vnavmesh側で停止してください。";}
    }
    public void Dispose()=>Stop("追従を解除しました。");
}
