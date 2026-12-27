using Dalamud.Hooking;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Threading;

namespace Fantasia;

// Input ownership limited to the requested shoulders/right stick/ZR while this
// specific native addon has focus. Uses the game's PadDevice virtual dispatch entry, not XInput,
// DirectInput, keyboard hooks, persistent keybind changes or controller firmware.
// Dalamud's existing PadDevice update remains in the original callback chain.
internal sealed unsafe class NativeBumperCapture:IDisposable
{
    private Hook<PadDevice.Delegates.Update>? _hook;
    private nint _owner;
    private int _step,_mode,_rightStickY,_triggerPress;
    private const int CaptureShoulders=1,CaptureStick=2,CaptureTrigger=4;
    private NativeBumperCaptureState _state;
    private NativeRightTriggerState _trigger;
    private bool _failed;
    public bool Enabled=>_hook?.IsEnabled==true&&!_failed;
    public bool Failed=>_failed;
    public bool Owns(AtkUnitBase* owner)=>!_failed&&Interlocked.CompareExchange(ref _owner,0,0)==(nint)owner;
    public bool Start(AtkUnitBase* owner,bool shoulders=true,bool rightStick=false,bool rightTrigger=false)
    {
        if(_failed||owner==null)return false;
        try
        {
            if(_hook==null)
            {
                var table=PadDevice.StaticVirtualTablePointer;
                if(table==null||table->Update==null)throw new InvalidOperationException("PadDevice update unavailable");
                _hook=Service.Interop.HookFromFunctionPointerVariable<PadDevice.Delegates.Update>((nint)(&table->Update),Detour);
            }
            int mode=(shoulders?CaptureShoulders:0)|(rightStick?CaptureStick:0)|(rightTrigger?CaptureTrigger:0);
            if(Interlocked.CompareExchange(ref _owner,0,0)!=(nint)owner||Volatile.Read(ref _mode)!=mode)
            {
                _state=default;Interlocked.Exchange(ref _step,0);Interlocked.Exchange(ref _rightStickY,0);Interlocked.Exchange(ref _triggerPress,0);
                Volatile.Write(ref _mode,mode);
                Interlocked.Exchange(ref _owner,(nint)owner);
            }
            if(!_hook.IsEnabled)_hook.Enable();
            return true;
        }
        catch(Exception e)
        {
            _failed=true;Stop();
            Service.Logger.Error(e,"Fantasia native bumper capture was not enabled");
            return false;
        }
    }
    private void Detour(PadDevice* pad)
    {
        // Do not bypass the game's original processing or Dalamud's raw input snapshot.
        _hook!.Original(pad);
        if(pad==null||_failed)return;
        try
        {
            nint owner=Interlocked.CompareExchange(ref _owner,0,0);
            if(owner==0&&!_trigger.Owned)return;
            var mgr=RaptureAtkUnitManager.Instance();
            bool focused=owner!=0&&mgr!=null&&(nint)mgr->FocusedAddon==owner&&mgr->FocusedAddon->IsVisible;
            ref var data=ref pad->GamepadInputData;
            int mode=Volatile.Read(ref _mode);
            if(focused&&(mode&CaptureStick)!=0)
            {
                // Keep the original vertical axis for scrolling. Both axes and
                // directional analog fields are hidden from game camera input.
                Volatile.Write(ref _rightStickY,data.RightStickY);
                data.RightStickX=0;data.RightStickY=0;
                data.RightStickLeft=0;data.RightStickRight=0;
                data.RightStickUp=0;data.RightStickDown=0;
            }
            else Volatile.Write(ref _rightStickY,0);
            var sample=_state.Sample(focused&&(mode&CaptureShoulders)!=0,(ushort)data.Buttons,(ushort)data.ButtonsPressed);
            if(sample.Step!=0)Interlocked.Add(ref _step,sample.Step);
            var trigger=_trigger.Sample(focused&&(mode&CaptureTrigger)!=0&&!Service.Condition[ConditionFlag.InCombat],(ushort)data.Buttons,(ushort)data.ButtonsPressed);
            if(trigger.Pressed)Interlocked.Exchange(ref _triggerPress,1);
            var mask=(GamepadButtonsFlags)(sample.Suppress|trigger.Suppress);
            if(mask==0)return;
            data.Buttons&=~mask;
            data.ButtonsPressed&=~mask;
            data.ButtonsReleased&=~mask;
            data.ButtonsRepeat&=~mask;
            // These analog fields are only meaningful for native PlayStation devices.
            if((mask&GamepadButtonsFlags.L1)!=0)data.L1=0;
            if((mask&GamepadButtonsFlags.R1)!=0)data.R1=0;
            if((mask&GamepadButtonsFlags.R2)!=0)data.R2=0;
        }
        catch(Exception e)
        {
            _failed=true;Interlocked.Exchange(ref _owner,0);Interlocked.Exchange(ref _step,0);Interlocked.Exchange(ref _triggerPress,0);Volatile.Write(ref _rightStickY,0);
            Service.Logger.Error(e,"Fantasia bumper capture disabled; original input restored");
        }
    }
    public int TakeStep(AtkUnitBase* owner)=>Interlocked.CompareExchange(ref _owner,0,0)==(nint)owner?Interlocked.Exchange(ref _step,0):0;
    public bool TakeRightTrigger(AtkUnitBase* owner)=>!_failed&&Interlocked.CompareExchange(ref _owner,0,0)==(nint)owner&&Interlocked.Exchange(ref _triggerPress,0)!=0;
    public int ReadRightStickY(AtkUnitBase* owner)=>!_failed&&Interlocked.CompareExchange(ref _owner,0,0)==(nint)owner?Volatile.Read(ref _rightStickY):0;
    public void Stop(AtkUnitBase* owner){if(Interlocked.CompareExchange(ref _owner,0,0)==(nint)owner)Stop();}
    public void Stop()
    {
        Interlocked.Exchange(ref _owner,0);Interlocked.Exchange(ref _step,0);Interlocked.Exchange(ref _triggerPress,0);Volatile.Write(ref _rightStickY,0);Volatile.Write(ref _mode,0);
        // Keep the hook just long enough to swallow an already captured ZR
        // until it is released, even if closing one window briefly leaves no owner.
        // Once neutral, the no-owner detour immediately returns unchanged.
        if(!_trigger.Owned)
        {
            if(_hook?.IsEnabled==true)_hook.Disable();
            _trigger=default;
        }
        _state=default;
    }
    public void Dispose(){Stop();_hook?.Dispose();_hook=null;}
}
