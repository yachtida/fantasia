namespace Fantasia;

public sealed class FantasiaOptions
{
    public bool Hints = true;
    public bool ShowGlobalHints=true;
    public bool ShowMechanicHints=true;
    public bool FollowDutyGuide = true;
    public bool FinderGuide = true;
    public bool GuideLock; // legacy preference retained for settings migration
    public int HintX = 50;
    public int HintY = 22;
    public int GuideX = 3;
    public int GuideY = 29;
    public int FinderX = 62;
    public int FinderY = 15;
    public int FinderBackground = 92;
    public int GuideBackground = 0;
    public int FinderMemoLines = 5;
    public int GuideMemoLines = 8;
    public bool Icons = true;
    public bool Sound;
    public int Volume = 45;
    public bool Gear = true;
    public bool Navigation = true;
    public bool AutoFly = true;
    public bool AutoMount = true;
    public bool ContinueInCombat = true;
    public bool AutoTeleport;
    public int TeleportMaxGil=2000;
    public bool ArrivalSound = true;
    public int ArrivalVolume = 60;
    public bool Greetings;
    public string Start = "よろしくお願いします！";
    public string End = "お疲れ様でした！";
    public int StartDelay = 3;
    public int EndDelay = 2;
}

