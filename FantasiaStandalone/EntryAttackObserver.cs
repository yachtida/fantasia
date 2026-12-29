using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using System.Threading;
using System.Collections.Concurrent;

namespace Fantasia;

// Read-only observation of server-confirmed action effects. Original processing is
// always called with all arguments untouched. No hooks if the option is never used.
internal readonly record struct ObservedAbility(uint Action,ulong Source,ulong Target,long Time);
internal sealed unsafe class EntryAttackObserver:IDisposable
{
    private Hook<ActionEffectHandler.Delegates.Receive>? _hook;
    private uint _armedEntity;
    private int _attack;
    private int _observeAbilities;
    private readonly ConcurrentQueue<ObservedAbility> _abilities=new();
    public void ObserveAbilities(bool enable)
    {
        if(enable&&!_failed&&EnsureHook())Volatile.Write(ref _observeAbilities,1);
        else{Volatile.Write(ref _observeAbilities,0);_abilities.Clear();}
    }
    public IReadOnlyList<ObservedAbility> TakeAbilities()
    {
        List<ObservedAbility> result=[];
        while(result.Count<256&&_abilities.TryDequeue(out var a))result.Add(a);
        return result;
    }
    private bool _failed;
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
            uint id=Volatile.Read(ref _armedEntity);
            if(Volatile.Read(ref _observeAbilities)!=0&&header!=null&&header->ActionType==1&&header->ActionId!=0&&header->NumTargets<=32)
            {
                long now=Environment.TickCount64;
                if(targetEntityIds!=null&&header->NumTargets>0)
                    for(int i=0;i<header->NumTargets&&_abilities.Count<256;i++)
                        _abilities.Enqueue(new(header->ActionId,casterEntityId,(ulong)targetEntityIds[i],now));
                else if(_abilities.Count<256)_abilities.Enqueue(new(header->ActionId,casterEntityId,0,now));
            }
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
    public void Dispose(){ObserveAbilities(false);Disarm();_hook?.Dispose();_hook=null;}
}
