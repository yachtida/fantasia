using HidSharp;
using Dalamud.Hooking;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using System.Threading;
using System.IO;

namespace BossMod;

// Only reads standard HID input reports from the explicitly supported controller.
internal sealed class FantasiaController : IDisposable
{
    private readonly FantasiaOptions _options;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private volatile int _mask;
    private volatile bool _enabled;
    private volatile string _status = "停止中";
    private long _observed;
    private int _lastMask;
    private readonly long[] _downAt = new long[4];
    private readonly bool[] _long = new bool[4];
    private int _livingOwner = -1, _previousPage = 0;
    private int _desiredTrigger, _phase, _lastInjected;
    private long _phaseUntil;
    private uint _lastTerritory;
    private Hook<FilterDelegate>? _hook;
    private bool _hookFailed;
    private unsafe delegate void FilterDelegate(UIInputData* self);
    public int Mask => Environment.TickCount64 - Interlocked.Read(ref _observed) < 300 ? _mask : 0;
    public string Status => _status + (_hookFailed ? " / WXHB入力接続失敗" : _hook != null ? " / 入力接続済" : "");
    public FantasiaController(FantasiaOptions options)
    {
        _options = options;
        _worker = Task.Run(ReadLoop);
    }
    private async Task ReadLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            if (!_enabled)
            {
                _mask=0; _status="停止中";
                try { await Task.Delay(250,_stop.Token); } catch (OperationCanceledException) { break; }
                continue;
            }
            try
            {
                HidDevice? device=null;
                foreach(var d in DeviceList.Local.GetHidDevices(0x2dc8,0x6012))
                    if(d.GetMaxInputReportLength()==34){device=d;break;}
                if(device==null){_status="DInput機器を待機中"; await Task.Delay(800,_stop.Token);continue;}
                if(!device.TryOpen(out var stream)){_status="HIDを開けません"; await Task.Delay(800,_stop.Token);continue;}
                using(stream)
                {
                    stream.ReadTimeout=150;
                    var buffer=new byte[34]; _status="追加ボタンを監視中";
                    while(_enabled&&!_stop.IsCancellationRequested)
                    {
                        try
                        {
                            var n=stream.Read(buffer,0,buffer.Length); var decoded=FantasiaLogic.Decode(buffer.AsSpan(0,n));
                            if(decoded>=0){_mask=decoded;Interlocked.Exchange(ref _observed,Environment.TickCount64);}
                        }
                        catch(TimeoutException){_mask=0;}
                    }
                }
            }
            catch(OperationCanceledException){break;}
            catch(Exception){_status="HID再接続待ち"; _mask=0;}
            finally { _mask=0; }
            try{await Task.Delay(500,_stop.Token);}catch(OperationCanceledException){break;}
        }
    }
    private unsafe void StartHook()
    {
        if(_hook!=null||_hookFailed)return;
        try
        {
            var addr=(nint)UIInputData.MemberFunctionPointers.FilterGamepadInputs;
            if(addr==0) throw new InvalidOperationException("FilterGamepadInputs is unavailable");
            _hook=Service.Hook.HookFromAddress<FilterDelegate>(addr, Filter);
            _hook.Enable();
        }
        catch(Exception e){_hook?.Dispose();_hook=null;_hookFailed=true;Service.Logger.Error(e,"Fantasia controller hook unavailable");}
    }
    private bool CanUse() => _options.Controller && Service.PlayerState.IsLoaded && !Service.ClientState.IsPvP &&
        !Service.GameGui.GameUiHidden && !Service.Condition[ConditionFlag.WatchingCutscene] &&
        !Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] && !Service.Condition[ConditionFlag.BetweenAreas] &&
        !Service.Condition[ConditionFlag.WatchingCutscene78];
    // A paddle is a modifier only: the game receives a trigger edge, release, then a held trigger.
    // No action selection/skill input is synthesized; native WXHB timing and action selection remain in-game.
    private unsafe void Filter(UIInputData* self)
    {
        int inject=0;
        if(_desiredTrigger!=0 && _enabled && Mask!=0)
        {
            long now=Environment.TickCount64;
            if(_phase==0){_phase=1;_phaseUntil=now+45;}
            if(_phase==1){inject=_desiredTrigger;if(now>=_phaseUntil){_phase=2;_phaseUntil=now+45;}}
            else if(_phase==2){if(now>=_phaseUntil){_phase=3;inject=_desiredTrigger;}}
            else inject=_desiredTrigger;
        }
        else _phase=0;
        if(inject!=0||_lastInjected!=0)
        {
            Apply(ref self->GamepadInputs,inject,_lastInjected);
            Apply(ref self->GamepadInputs2,inject,_lastInjected);
        }
        _lastInjected=inject;
        _hook!.Original(self);
    }
    private static void Apply(ref GamepadInputData input,int current,int previous)
    {
        var now=current==1?GamepadButtonsFlags.L2:current==2?GamepadButtonsFlags.R2:0;
        var old=previous==1?GamepadButtonsFlags.L2:previous==2?GamepadButtonsFlags.R2:0;
        // Avoid changing an actually-held physical trigger when releasing a virtual modifier.
        var physicallyHeld=input.Buttons & old;
        input.Buttons |= now;
        input.ButtonsPressed |= now & ~old;
        input.ButtonsReleased |= old & ~now & ~physicallyHeld;
        if(current==1)input.L2=1;
        if(current==2)input.R2=1;
    }
    public void Update()
    {
        _enabled=_options.Controller;
        if(_enabled)StartHook();
        else if(_hook!=null){_desiredTrigger=0;_phase=0;_hook.Dispose();_hook=null;_lastInjected=0;_hookFailed=false;}
        var territory=Service.ClientState.TerritoryType;
        if(territory!=_lastTerritory){_lastTerritory=territory;_livingOwner=-1;_previousPage=0;_lastMask=0;_desiredTrigger=0;_phase=0;return;}
        if(!CanUse())
        {
            if(_livingOwner>=0&&Service.PlayerState.IsLoaded&&_previousPage>0&&!Service.ClientState.IsPvP)RestoreLiving();
            _lastMask=0; _desiredTrigger=0; _phase=0; return;
        }
        var mask=Mask; var now=Environment.TickCount64;
        if(now-Interlocked.Read(ref _observed)>=300){if(_livingOwner>=0)RestoreLiving();_lastMask=0;_desiredTrigger=0;_phase=0;return;}
        int trigger=0;
        for(int i=0;i<4;i++)
        {
            int bit=1<<i;bool pressed=(mask&bit)!=0, was=(_lastMask&bit)!=0;
            string binding=_options.Bindings[i];
            if(pressed&&!was){_downAt[i]=now;_long[i]=false;}
            if(pressed)
            {
                if(binding=="WXHB左")trigger=1;
                if(binding=="WXHB右")trigger=2;
                if(binding=="生活パレット"&&!was)OpenLiving(i);
                if(_options.LivingLongPress&&i<2&&(binding is "PT前" or "PT次")&&!_long[i]&&now-_downAt[i]>=Math.Clamp(_options.HoldMs,250,1000))
                { _long[i]=true;OpenLiving(i); }
            }
            if(!pressed&&was)
            {
                if(_livingOwner==i)RestoreLiving();
                else if(!_long[i] && binding=="PT前")CycleParty(-1);
                else if(!_long[i] && binding=="PT次")CycleParty(1);
            }
        }
        if(trigger!=_desiredTrigger){_phase=0;_desiredTrigger=trigger;}
        _lastMask=mask;
    }
    private static void CycleParty(int delta)
    {
        var members=new List<Dalamud.Game.ClientState.Objects.Types.IGameObject>();
        for(int i=0;i<Service.PartyList.Length;i++)
        {var member=Service.PartyList[i]?.GameObject;if(member!=null)members.Add(member);}
        if(members.Count==0)return;
        var selected=Service.TargetManager.SoftTarget??Service.TargetManager.Target;
        int index=members.FindIndex(o=>o.GameObjectId==selected?.GameObjectId);
        index=index<0?(delta>0?0:members.Count-1):(index+members.Count+delta)%members.Count;
        Service.TargetManager.SoftTarget=members[index];
    }
    private unsafe void OpenLiving(int owner)
    {
        if(_livingOwner>=0)return;
        var cross=(AddonActionCross*)Service.GameGui.GetAddonByName("_ActionCross").Address;
        if(cross==null)return;
        int current=cross->RaptureHotbarId-9;
        if(current is <1 or >8)return;
        _previousPage=current;
        _livingOwner=owner;
        FantasiaSuite.SendCommand("/crosshotbar change "+Math.Clamp(_options.LivingPage,1,8));
    }
    private void RestoreLiving()
    {
        if(_previousPage is >=1 and <=8)FantasiaSuite.SendCommand("/crosshotbar change "+_previousPage);
        _livingOwner=-1;_previousPage=0;
    }
    public void Dispose()
    {
        if(_livingOwner>=0&&Service.PlayerState.IsLoaded)RestoreLiving();
        _enabled=false;_desiredTrigger=0;_stop.Cancel();
        try{_worker.Wait(500);}catch{}
        _hook?.Dispose();_stop.Dispose();
    }
}
