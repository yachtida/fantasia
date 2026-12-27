using HidSharp;
using Dalamud.Game.ClientState.Conditions;
using FFXIVClientStructs.FFXIV.Client.UI;
using System.Threading;
using System.IO;
using System.Runtime.InteropServices;

namespace BossMod;

// Manual controller remapping: direct HID, or held keyboard keys from a virtual XInput companion.
internal sealed class FantasiaController : IDisposable
{
    private readonly FantasiaOptions _options;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private volatile int _mask;
    private volatile bool _enabled;
    private volatile bool _hidEnabled;
    private volatile bool _usingBridge;
    private bool _bridgeExtended;
    private volatile int _bridgeMask;
    private long _bridgeObserved;
    private readonly FantasiaBridgeGate _bridgeGate = new();
    private string _bridgeStatus = "キー連携待機中";
    private volatile string _status = "停止中";
    private long _observed;
    private int _lastMask;
    private readonly long[] _downAt = new long[4];
    private readonly bool[] _long = new bool[4];
    private uint _lastTerritory;
    public int Mask => _usingBridge
        ? (Environment.TickCount64 - Interlocked.Read(ref _bridgeObserved) < 300 ? _bridgeMask : 0)
        : (Environment.TickCount64 - Interlocked.Read(ref _observed) < 300 ? _mask : 0);
    public string Status => (_usingBridge ? _bridgeStatus : _status) + " / 安全モード";
    public FantasiaController(FantasiaOptions options)
    {
        _options = options;
        _worker = Task.Run(ReadLoop);
    }
    private async Task ReadLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            if (!_hidEnabled)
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
                    while(_hidEnabled&&!_stop.IsCancellationRequested)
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
    private bool CanUse() => _options.Controller && Service.PlayerState.IsLoaded && !Service.ClientState.IsPvP &&
        !Service.GameGui.GameUiHidden && !Service.Condition[ConditionFlag.WatchingCutscene] &&
        !Service.Condition[ConditionFlag.OccupiedInCutSceneEvent] && !Service.Condition[ConditionFlag.BetweenAreas] &&
        !Service.Condition[ConditionFlag.WatchingCutscene78];
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd,out uint processId);
    private static bool IsGameForeground()
    {
        if (!OperatingSystem.IsWindows()) return false;
        var hwnd=GetForegroundWindow();
        return hwnd!=0 && GetWindowThreadProcessId(hwnd,out uint pid)!=0 && pid==(uint)Environment.ProcessId;
    }
    private static bool KeyDown(int key) => (GetAsyncKeyState(key) & 0x8000)!=0;
    private void ResetInput()
    {
        _lastMask=0; _bridgeMask=0;
        _bridgeGate.Reset(); Interlocked.Exchange(ref _bridgeObserved,0);
    }
    public void Update()
    {
        var requestedBridge=_options.ControllerKeyboardBridge;
        var requestedExtended=_options.ControllerBridgeExtended;
        if(requestedBridge!=_usingBridge || requestedExtended!=_bridgeExtended)
        {
            ResetInput();
            _usingBridge=requestedBridge; _bridgeExtended=requestedExtended;
            Interlocked.Exchange(ref _observed,0); _mask=0;
        }
        _enabled=_options.Controller;
        _hidEnabled=_enabled&&!_usingBridge;
        var territory=Service.ClientState.TerritoryType;
        if(territory!=_lastTerritory){_lastTerritory=territory;ResetInput();return;}
        if(!CanUse() || (_usingBridge && !IsGameForeground()))
        {
            ResetInput();
            if(_usingBridge)_bridgeStatus=_enabled?"FF14の入力待機中":"停止中";
            return;
        }
        var now=Environment.TickCount64;
        if(_usingBridge)
        {
            var raw=FantasiaBridgeInput.Decode(KeyDown,_bridgeExtended);
            _bridgeMask=_bridgeGate.Filter(raw);
            Interlocked.Exchange(ref _bridgeObserved,now);
            _bridgeStatus=_bridgeExtended?"キー連携 F13～F16":"キー連携 Ctrl+Alt+Shift+F9～F12";
        }
        var mask=Mask;
        long observed=_usingBridge?Interlocked.Read(ref _bridgeObserved):Interlocked.Read(ref _observed);
        if(now-observed>=300){ResetInput();return;}
        for(int i=0;i<4;i++)
        {
            int bit=1<<i;bool pressed=(mask&bit)!=0, was=(_lastMask&bit)!=0;
            string binding=_options.Bindings[i];
            if(pressed&&!was){_downAt[i]=now;_long[i]=false;}
            if(pressed && _options.ControllerSafeParty && _options.LivingLongPress&&i<2&&(binding is "PT前" or "PT次")&&!_long[i]&&now-_downAt[i]>=Math.Clamp(_options.HoldMs,250,1000))
                _long[i]=true; // native hotbar switching disabled in safety release
            if(!pressed&&was && _options.ControllerSafeParty && !_long[i])
            {
                if(binding=="PT前")CycleParty(-1);
                else if(binding=="PT次")CycleParty(1);
            }
        }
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
    public void Dispose()
    {
        _enabled=false;_hidEnabled=false;_bridgeMask=0;_stop.Cancel();
        try{_worker.Wait(500);}catch{}
        _stop.Dispose();
    }
}
