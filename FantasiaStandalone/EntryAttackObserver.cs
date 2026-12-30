using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using System.Threading;

namespace Fantasia;

// Read-only observation of server-confirmed action effects. Original processing is
// always called with all arguments untouched. One receiver shared by entry-memo detection and the optional local combat log.
internal sealed unsafe class EntryAttackObserver:IDisposable
{
    private Hook<ActionEffectHandler.Delegates.Receive>? _hook;
    private uint _armedEntity;
    private int _attack;
    private bool _failed;
    private FantasiaCombatLog? _combatLog;
    public bool ObserveCombatLog(FantasiaCombatLog? log)
    {
        _combatLog=log;
        return log!=null&&EnsureHook();
    }
    public void Arm(uint entity)
    {
        if(entity!=0&&EnsureHook())Volatile.Write(ref _armedEntity,entity);
    }
    private bool EnsureHook()
    {
        if(_failed)return false;
        try
        {
            if(_hook==null)
            {
                var address=ActionEffectHandler.Addresses.Receive.Value;
                if(address==0)throw new InvalidOperationException("Action effect receiver unavailable");
                _hook=Service.Interop.HookFromAddress<ActionEffectHandler.Delegates.Receive>(address,Receive);
                _hook.Enable();
            }
            return true;
        }
        catch(Exception e){_failed=true;Disarm();Service.Logger.Debug(e,"Fantasia combat observation unavailable");return false;}
    }
    private void Receive(uint casterEntityId,Character* casterPtr,Vector3* targetPos,ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects,GameObjectId* targetEntityIds)
    {
        try
        {
            _combatLog?.ObserveAction(casterEntityId,header,effects,targetEntityIds);
            uint id=Volatile.Read(ref _armedEntity);
            if(id!=0&&casterEntityId==id&&header!=null&&effects!=null&&header->NumTargets<=32)
            {
                for(int i=0;i<header->NumTargets;i++)
                    foreach(var effect in effects[i].Effects)
                        if(effect.Type is 1 or 2 or 3 or 5 or 6) // miss/resist/damage/block/parry; never heal
                        {Interlocked.Exchange(ref _attack,1);break;}
            }
        }
        catch(Exception){Volatile.Write(ref _armedEntity,0);}
        finally{_hook!.Original(casterEntityId,casterPtr,targetPos,header,effects,targetEntityIds);}
    }
    public bool TakeAttack()=>Interlocked.Exchange(ref _attack,0)!=0;
    public void Disarm(){Volatile.Write(ref _armedEntity,0);Interlocked.Exchange(ref _attack,0);}
    public void Dispose(){_combatLog=null;Disarm();_hook?.Dispose();_hook=null;}
}
