using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Threading;

namespace Fantasia;

// Input ownership limited to the two shoulder buttons while this specific native
// addon has focus. Uses the game's PadDevice virtual dispatch entry, not XInput,
// DirectInput, keyboard hooks, persistent keybind changes or controller firmware.
// Dalamud's existing PadDevice update remains in the original callback chain.
internal sealed unsafe class NativeBumperCapture:IDisposable
{
    private Hook<PadDevice.Delegates.Update>? _hook;
    private nint _owner;
    private int _step;
    private NativeBumperCaptureState _state;
    private bool _failed;
    public bool Enabled=>_hook?.IsEnabled==true&&!_failed;
    public bool Failed=>_failed;
    public bool Start(AtkUnitBase* owner)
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
            if(Interlocked.CompareExchange(ref _owner,0,0)!=(nint)owner)
            {
                _state=default;Interlocked.Exchange(ref _step,0);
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
            if(owner==0)return;
            var mgr=RaptureAtkUnitManager.Instance();
            bool focused=mgr!=null&&(nint)mgr->FocusedAddon==owner&&mgr->FocusedAddon->IsVisible;
            ref var data=ref pad->GamepadInputData;
            var sample=_state.Sample(focused,(ushort)data.Buttons,(ushort)data.ButtonsPressed);
            if(sample.Step!=0)Interlocked.Add(ref _step,sample.Step);
            if(sample.Suppress==0)return;
            var mask=(GamepadButtonsFlags)sample.Suppress;
            data.Buttons&=~mask;
            data.ButtonsPressed&=~mask;
            data.ButtonsReleased&=~mask;
            data.ButtonsRepeat&=~mask;
            // These analog fields are only meaningful for native PlayStation devices.
            if((mask&GamepadButtonsFlags.L1)!=0)data.L1=0;
            if((mask&GamepadButtonsFlags.R1)!=0)data.R1=0;
        }
        catch(Exception e)
        {
            _failed=true;Interlocked.Exchange(ref _owner,0);Interlocked.Exchange(ref _step,0);
            Service.Logger.Error(e,"Fantasia bumper capture disabled; original input restored");
        }
    }
    public int TakeStep(AtkUnitBase* owner)=>Interlocked.CompareExchange(ref _owner,0,0)==(nint)owner?Interlocked.Exchange(ref _step,0):0;
    public void Stop(AtkUnitBase* owner){if(Interlocked.CompareExchange(ref _owner,0,0)==(nint)owner)Stop();}
    public void Stop()
    {
        Interlocked.Exchange(ref _owner,0);Interlocked.Exchange(ref _step,0);
        if(_hook?.IsEnabled==true)_hook.Disable();
        _state=default;
    }
    public void Dispose(){Stop();_hook?.Dispose();_hook=null;}
}
