using System.Numerics;

namespace Fantasia;

internal readonly record struct CrossbarKey(int Modifier,int Number);
internal readonly record struct CrossbarBindingCandidate(int Bar,int Slot,int Modifier,int VirtualKey);
internal readonly record struct CrossbarBinding(int Bar,int Slot,int Matches)
{
    public bool Found=>Matches==1;
    public bool Ambiguous=>Matches>1;
}
internal readonly record struct CrossbarCell(int Number,string Label,Vector2 Position);

internal static class FantasiaCrossbarModel
{
    public static readonly string[] Labels=["PL  /  Ctrl","PR  /  Alt","PL+PR  /  Shift"];
    public static readonly int[] Modifiers=[2,4,1]; // native KeyModifierFlag: Ctrl, Alt, Shift
    public static readonly string[] ButtonLabels=["A","B","X","Y","↑","↓","←","→"];

    // Read actual keybinds, not assumed bar numbers. Deduplicate secondary
    // bindings for the same slot but refuse ambiguous matches across slots.
    public static CrossbarBinding[] Resolve(IEnumerable<CrossbarBindingCandidate> candidates)
    {
        var matches=new HashSet<(int Bar,int Slot)>[24];
        foreach(var c in candidates)
        {
            if(c.Bar is <0 or >=10||c.Slot is <0 or >=12||c.VirtualKey is <49 or >56)continue;
            int layer=Array.IndexOf(Modifiers,c.Modifier);
            if(layer<0)continue;
            int i=layer*8+c.VirtualKey-49;
            (matches[i]??=new()).Add((c.Bar,c.Slot));
        }
        return matches.Select(m=>m?.Count==1
            ?new CrossbarBinding(m.First().Bar,m.First().Slot,1)
            :new CrossbarBinding(-1,-1,m?.Count??0)).ToArray();
    }

    // Number → physical button. The left diamond is D-pad; the right is
    // ABXY. This is the 9BitDo sample's key order, not screen order.
    public static CrossbarCell[] Cells(float icon)
    {
        float d=icon+3;
        float right=3*d+10;
        return [
            new(1,"A",new(right+d,2*d)),new(2,"B",new(right+2*d,d)),
            new(3,"X",new(right,d)),new(4,"Y",new(right+d,0)),
            new(5,"↑",new(d,0)),new(6,"↓",new(d,2*d)),
            new(7,"←",new(0,d)),new(8,"→",new(2*d,d))
        ];
    }
    public static Vector2 GroupSize(float icon)=>new(5*(icon+3)+10+icon,2*(icon+3)+icon+22);
    public static Vector2 WindowSize(float icon,bool vertical)
    {
        var group=GroupSize(icon);
        return vertical?new(group.X+12,group.Y*3+18+12):new(group.X*3+24+12,group.Y+12);
    }
    public static float FitIcon(float requested,Vector2 viewport,bool vertical)
    {
        float icon=Math.Clamp(requested,22,56);
        // Keep the overlay on screen even at handheld resolutions.
        for(;icon>12&& (WindowSize(icon,vertical).X>viewport.X-16||WindowSize(icon,vertical).Y>viewport.Y-16);icon--){}
        return icon;
    }
    public static (float Fraction,int Seconds,int Charges) Recast(int percentage,int seconds,int maxCharges,int availableCharges)
        =>(Math.Clamp(percentage,0,100)/100f,Math.Clamp(seconds,0,999),maxCharges>1?Math.Clamp(availableCharges,0,maxCharges):-1);
}
