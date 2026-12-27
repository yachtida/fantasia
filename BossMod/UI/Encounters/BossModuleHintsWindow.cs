namespace BossMod;

// The legacy BMR hints window is permanently disabled in Fantasia.
// FantasiaSuite draws the engine's hint data through FantasiaHud.
public sealed class BossModuleHintsWindow : UIWindow
{
    public BossModuleHintsWindow(BossModuleManager mgr, ZoneModuleManager zmm) : base("Boss module hints", false, new(400f, 100f)) { }
    public override void PreOpenCheck() => IsOpen = false;
    public override void Draw() { }
}
