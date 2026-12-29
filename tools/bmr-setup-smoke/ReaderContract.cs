namespace Fantasia;
internal interface IBmrHintReader
{
    bool Available {get;}
    (int,int) ApiVersion();
    string GetForDuty(uint cfc);
    bool HasActiveModule();
    string? ActiveModuleType();
    List<(string Text,bool IsRisk)> PlayerHints();
    List<string> GlobalHints();
    float RaidwideIn();
    float TankbusterIn();
}
