namespace Fantasia;

public sealed class FantasiaOptions
{
    public bool ExtraCrossbars;
    public bool CrossbarVertical;
    public int CrossbarIconSize=32;
    public int CrossbarX=50;
    public int CrossbarY=68;
    public int CrossbarBackground=45;
    public bool CombatLog = true;
    public bool Hints = true;
    public bool ShowGlobalHints=true;
    public bool ShowMechanicHints=true;
    public bool FollowDutyGuide = true;
    public bool FinderGuide = true;
    public bool FinderLoadingMemo = true;
    public bool FinderNativeWindow = true;
    public int FinderEntrySeconds = 15;
    public bool FinderCloseOnAttack=true;
    public bool GuideLock; // legacy preference retained for settings migration
    public int NotificationSize=24;
    public uint NotificationWarningColor=0xFF9CC8FF;
    public uint NotificationRaidwideColor=0xFFD0E4FF;
    public uint NotificationNormalColor=0xFFF5F5F5;
    public int NotificationBackground=0;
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
    public bool NavigationWindowOpen;
    public bool NativeExclusiveBumpers = true;
    public uint SelectedQuestId;
    public bool AutoTrackNewQuest=true;
    public bool ShowUnvisitedWindAreas;
    public List<FantasiaBookmark> Bookmarks=[];
    public bool PreferRealm = true;
    public bool AutoFly = true;
    public bool AutoMount = true;
    public bool AutoSprint = true;
    public bool AutoDismount;
    public bool AutoInteract=true;
    public bool ContinueInCombat = true;
    public bool AutoTeleport;
    public int TeleportMaxGil=2000;
    public bool ArrivalSound = true;
    public int ArrivalVolume = 60;
    public bool StoryRecap=true;
    public bool StoryRecapSkipConfirmedOnly;
    public bool Greetings;
    public string Start = "よろしくお願いします！";
    public string End = "お疲れ様でした！";
    public bool FirstTimeGreeting=true;
    public string FirstTimeStart="初見です！ムービー見ます！よろしくお願いします！";
    public bool DeathGreeting;
    public string DeathMessage="すみません！！";
    public int StartDelay = 3;
    public int EndDelay = 2;
}


// Primitive values ensure JSON persistence preserves the exact XYZ and map identity.
public sealed record FantasiaBookmark(uint Id,string Name,uint Territory,uint Map,float X,float Y,float Z,bool Precise)
{
    public bool Valid=>Id!=0&&Territory!=0&&Map!=0&&!string.IsNullOrWhiteSpace(Name)&&Name.Length<=60&&
        !Name.Any(char.IsControl)&&float.IsFinite(X)&&float.IsFinite(Y)&&float.IsFinite(Z);
}
