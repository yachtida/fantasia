using Dalamud.Plugin.Ipc;
namespace Fantasia;

// Public API only: no setters, rotation, movement, replay or plugin-management endpoints.
internal sealed class BmrDalamudReader : IBmrHintReader
{
    private const string Prefix="BossModReborn.";
    private readonly ICallGateSubscriber<(int,int)> version=Service.PluginInterface.GetIpcSubscriber<(int,int)>(Prefix+"ApiVersion");
    private readonly ICallGateSubscriber<uint,string> duty=Service.PluginInterface.GetIpcSubscriber<uint,string>(Prefix+"Modules.GetForDuty");
    private readonly ICallGateSubscriber<bool> active=Service.PluginInterface.GetIpcSubscriber<bool>(Prefix+"HasActiveModule");
    private readonly ICallGateSubscriber<string?> kind=Service.PluginInterface.GetIpcSubscriber<string?>(Prefix+"ActiveModuleType");
    private readonly ICallGateSubscriber<List<(string Text,bool IsRisk)>> player=Service.PluginInterface.GetIpcSubscriber<List<(string Text,bool IsRisk)>>(Prefix+"Hints.GetPlayerHints");
    private readonly ICallGateSubscriber<List<string>> global=Service.PluginInterface.GetIpcSubscriber<List<string>>(Prefix+"Hints.GetGlobalHints");
    private readonly ICallGateSubscriber<float> raid=Service.PluginInterface.GetIpcSubscriber<float>(Prefix+"Hints.NextRaidwideDamageIn");
    private readonly ICallGateSubscriber<float> tank=Service.PluginInterface.GetIpcSubscriber<float>(Prefix+"Hints.NextTankbusterDamageIn");
    public bool Available => version.HasFunction && duty.HasFunction && active.HasFunction && kind.HasFunction && player.HasFunction && global.HasFunction && raid.HasFunction && tank.HasFunction;
    // Settings diagnostics use the very same eight public gates as combat.
    internal IReadOnlyList<string> MissingEndpoints()
    {
        List<string> result=[];
        if(!version.HasFunction)result.Add("ApiVersion");
        if(!duty.HasFunction)result.Add("Modules.GetForDuty");
        if(!active.HasFunction)result.Add("HasActiveModule");
        if(!kind.HasFunction)result.Add("ActiveModuleType");
        if(!player.HasFunction)result.Add("Hints.GetPlayerHints");
        if(!global.HasFunction)result.Add("Hints.GetGlobalHints");
        if(!raid.HasFunction)result.Add("Hints.NextRaidwideDamageIn");
        if(!tank.HasFunction)result.Add("Hints.NextTankbusterDamageIn");
        return result;
    }
    public (int,int) ApiVersion()=>version.InvokeFunc();
    public string GetForDuty(uint cfc)=>duty.InvokeFunc(cfc);
    public bool HasActiveModule()=>active.InvokeFunc();
    public string? ActiveModuleType()=>kind.InvokeFunc();
    public List<(string Text,bool IsRisk)> PlayerHints()=>player.InvokeFunc();
    public List<string> GlobalHints()=>global.InvokeFunc();
    public float RaidwideIn()=>raid.InvokeFunc();
    public float TankbusterIn()=>tank.InvokeFunc();
}
