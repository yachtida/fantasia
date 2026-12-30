using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Fantasia;

// Independent plugin entry point; BMR battle hints are received through IPC only.
// No BMR assembly, resolver, AI or renderer. The user's existing configuration path
// remains the same because the internal plugin and assembly names are unchanged.
public sealed class Plugin : IAsyncDalamudPlugin
{
    private readonly IDalamudPluginInterface _pi;
    private FantasiaSuite? _suite;
    public Plugin(IDalamudPluginInterface pi)
    {
        _pi=pi;
    }
    public Task LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pi=_pi;
        pi.Create<Service>();
        Service.LuminaGameData=Service.DataManager.GameData;
        pi.ConfigDirectory.Create();
        _suite=new FantasiaSuite(pi);
        pi.UiBuilder.OpenMainUi+=Open;
        pi.UiBuilder.OpenConfigUi+=Open;
        return Task.CompletedTask;
    }
    private void Open()=>_suite?.Open();
    public async ValueTask DisposeAsync()
    {
        _pi.UiBuilder.OpenMainUi-=Open;
        _pi.UiBuilder.OpenConfigUi-=Open;
        var suite=_suite;_suite=null;
        if(suite!=null)
        {
            try{suite.Dispose();}finally{await suite.DisposeNativeAsync();}
        }
    }
}

internal sealed class Service
{
    [PluginService] public static IPluginLog Logger {get;private set;}=null!;
    [PluginService] public static ITextureProvider TextureProvider {get;private set;}=null!;
    [PluginService] public static IDataManager DataManager {get;private set;}=null!;
    [PluginService] public static IDalamudPluginInterface PluginInterface {get;private set;}=null!;
    [PluginService] public static IGameInteropProvider Interop {get;private set;}=null!;
    [PluginService] public static IGameGui GameGui {get;private set;}=null!;
    [PluginService] public static IDutyState DutyState {get;private set;}=null!;
    [PluginService] public static ICondition Condition {get;private set;}=null!;
    [PluginService] public static IAddonLifecycle AddonLifecycle {get;private set;}=null!;
    [PluginService] public static IFramework Framework {get;private set;}=null!;
    [PluginService] public static ICommandManager CommandManager {get;private set;}=null!;
    [PluginService] public static IClientState ClientState {get;private set;}=null!;
    [PluginService] public static IObjectTable ObjectTable {get;private set;}=null!;
    [PluginService] public static ITargetManager TargetManager {get;private set;}=null!;
    [PluginService] public static IChatGui ChatGui {get;private set;}=null!;
    [PluginService] public static IPartyList PartyList {get;private set;}=null!;
    [PluginService] public static IPlayerState PlayerState {get;private set;}=null!;
    [PluginService] public static IAetheryteList AetheryteList {get;private set;}=null!;
    public static Lumina.GameData LuminaGameData {get;set;}=null!;
}
