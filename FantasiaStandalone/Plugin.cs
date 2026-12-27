using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Fantasia;

// Standalone Fantasia entry point. No BMR types, hooks, resolver setup, graphics,
// action automation, or background worker. The user's existing configuration path
// remains the same because the internal plugin and assembly names are unchanged.
public sealed class Plugin : IDalamudPlugin
{
    private readonly IDalamudPluginInterface _pi;
    private FantasiaSuite? _suite;
    public Plugin(IDalamudPluginInterface pi)
    {
        _pi=pi;
        pi.Create<Service>();
        Service.LuminaGameData=Service.DataManager.GameData;
        pi.ConfigDirectory.Create();
        _suite=new FantasiaSuite(pi);
        pi.UiBuilder.OpenMainUi+=Open;
        pi.UiBuilder.OpenConfigUi+=Open;
    }
    private void Open()=>_suite?.Open();
    public void Dispose()
    {
        _pi.UiBuilder.OpenMainUi-=Open;
        _pi.UiBuilder.OpenConfigUi-=Open;
        _suite?.Dispose();
        _suite=null;
    }
}

internal sealed class Service
{
    [PluginService] public static IPluginLog Logger {get;private set;}=null!;
    [PluginService] public static IDataManager DataManager {get;private set;}=null!;
    [PluginService] public static IDalamudPluginInterface PluginInterface {get;private set;}=null!;
    [PluginService] public static IGameGui GameGui {get;private set;}=null!;
    [PluginService] public static IDutyState DutyState {get;private set;}=null!;
    [PluginService] public static ICondition Condition {get;private set;}=null!;
    [PluginService] public static IFramework Framework {get;private set;}=null!;
    [PluginService] public static ICommandManager CommandManager {get;private set;}=null!;
    [PluginService] public static IClientState ClientState {get;private set;}=null!;
    [PluginService] public static IObjectTable ObjectTable {get;private set;}=null!;
    [PluginService] public static IPartyList PartyList {get;private set;}=null!;
    [PluginService] public static IPlayerState PlayerState {get;private set;}=null!;
    [PluginService] public static IAetheryteList AetheryteList {get;private set;}=null!;
    public static Lumina.GameData LuminaGameData {get;set;}=null!;
}
