using Dalamud.Game.ClientState.Conditions;
using System.Runtime.InteropServices;

namespace BossMod;

// In-process input is restricted to four explicitly configured Windows keys.
// No HID discovery, background threads, hooks or direct writes to client input structs.
internal sealed class FantasiaController : IDisposable
{
    private readonly FantasiaOptions _options;
    private readonly FantasiaBridgeGate _gate = new();
    private readonly long[] _downAt = new long[4];
    private int _mask, _lastMask;
    private bool _extended, _partyEnabled;
    private uint _territory;
    private string _status = "停止中";
    public int Mask => _mask;
    public string Status => _status + " / キー連携専用・安全モード";
    public FantasiaController(FantasiaOptions options) => _options=options;

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd,out uint processId);
    private static bool KeyDown(int key) => (GetAsyncKeyState(key)&0x8000)!=0;
    private static bool IsGameForeground()
    {
        if(!OperatingSystem.IsWindows())return false;
        var hwnd=GetForegroundWindow();
        return hwnd!=0&&GetWindowThreadProcessId(hwnd,out uint pid)!=0&&pid==(uint)Environment.ProcessId;
    }
    private bool CanUse() => _options.Controller && Service.PlayerState.IsLoaded && !Service.ClientState.IsPvP &&
        !Service.GameGui.GameUiHidden && !Service.Condition[ConditionFlag.WatchingCutscene] &&
        !Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] && !Service.Condition[ConditionFlag.BetweenAreas] &&
        !Service.Condition[ConditionFlag.WatchingCutscene78] && IsGameForeground();
    private void Reset()
    {
        _mask=0;_lastMask=0;_gate.Reset();
    }
    public void Update()
    {
        var territory=Service.ClientState.TerritoryType;
        if(territory!=_territory || _extended!=_options.ControllerBridgeExtended || _partyEnabled!=_options.ControllerSafeParty)
        {
            _territory=territory;_extended=_options.ControllerBridgeExtended;_partyEnabled=_options.ControllerSafeParty;
            Reset();return;
        }
        if(!CanUse())
        {
            Reset();_status=_options.Controller?"FF14の入力待機中":"停止中";return;
        }
        _mask=_gate.Filter(FantasiaBridgeInput.Decode(KeyDown,_extended));
        _status=_extended?"F13～F16":"Ctrl+Alt+Shift+F9～F12";
        var now=Environment.TickCount64;
        for(int i=0;i<4;i++)
        {
            var bit=1<<i;
            bool down=(_mask&bit)!=0, was=(_lastMask&bit)!=0;
            if(down&&!was)_downAt[i]=now;
            if(!down&&was&&_partyEnabled && (!_options.LivingLongPress||i>=2||now-_downAt[i]<Math.Clamp(_options.HoldMs,250,1000)))
            {
                if(_options.Bindings[i]=="PT前")CycleParty(-1);
                else if(_options.Bindings[i]=="PT次")CycleParty(1);
            }
        }
        _lastMask=_mask;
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
    public void Dispose()=>Reset();
}
