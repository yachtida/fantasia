using System.Text.RegularExpressions;

namespace Fantasia;

internal readonly record struct GearSetItem(uint Id,int Slot,int Il,string Name);
internal static class FantasiaGearLogic
{
    private static readonly int[] ArmorSlots=[3,4,5,7,8];
    private static string Normalize(string text) => text.Replace('’','\'').Trim();
    // A job-specific attire coffer can be resolved only if all five matching unique
    // armor pieces exist at exactly its advertised IL. Random or role-select coffers
    // are intentionally not guessed.
    public static uint[] ResolveAttire(string name,IEnumerable<GearSetItem> eligible)
    {
        var m=Regex.Match(Normalize(name),@"^(.+) (?:Attire|Armor|Garb) Coffer \(IL (\d+)\)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!m.Success||!int.TryParse(m.Groups[2].Value,out var il))return [];
        string prefix=m.Groups[1].Value+" ";
        var matches=eligible.Where(a=>a.Il==il&&ArmorSlots.Contains(a.Slot)&&(Normalize(a.Name).StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||Normalize(a.Name).StartsWith("Antiquated "+prefix,StringComparison.OrdinalIgnoreCase))).DistinctBy(a=>a.Id).ToArray();
        return ArmorSlots.All(s=>matches.Count(a=>a.Slot==s)==1)?ArmorSlots.Select(s=>matches.Single(a=>a.Slot==s).Id).ToArray():[];
    }
    public static int? CofferIl(string name)
    {
        var m=Regex.Match(name,@" Coffer \(IL (\d+)\)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        return m.Success&&int.TryParse(m.Groups[1].Value,out var il)?il:null;
    }
    public static bool PrerequisitesMet(IEnumerable<bool> completed,int join)
    {
        var values=completed.ToArray();
        return values.Length==0 || (join==2?values.Any(x=>x):values.All(x=>x));
    }
    public static bool SuitableStats(int role,int primary,int equipLevel,int slot,int str,int dex,int vit,int intelligence,int mind)
    {
        // Crafting/gathering or unknown roles keep the game's class/job restrictions.
        if(role==0||primary is not (1 or 2 or 4 or 5))return true;
        int own=primary switch{1=>str,2=>dex,4=>intelligence,5=>mind,_=>0};
        if(own>0)return true;
        bool wrong=(primary!=1&&str>0)||(primary!=2&&dex>0)||(primary!=4&&intelligence>0)||(primary!=5&&mind>0);
        if(wrong)return false;
        // Older equipment can be all-classes and statless. High-level armor/accessories
        // must actually carry the job's main stat (or legacy tank vitality).
        if(equipLevel>=50&&slot>=3&&slot<=12)return role==1&&vit>0;
        return true;
    }
    public static bool PreservesRolePower(int slot,int main,int previousMain,int weapon,int previousWeapon)
        =>slot==1&&weapon!=previousWeapon?weapon>previousWeapon:main>=previousMain;
    public static bool OffhandCompatible(uint mainSlotCategory)=>mainSlotCategory==1;
    public static bool Better(int candidate,int equipped,int alreadyOwned=0) => candidate>Math.Max(equipped,alreadyOwned);
    public static string SlotName(int slot)=>slot switch{1=>"武器",2=>"盾",3=>"頭",4=>"胴",5=>"手",7=>"脚",8=>"足",9=>"耳",10=>"首",11=>"腕",12=>"指輪",_=>"装備"};
}
