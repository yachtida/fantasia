namespace Fantasia;

internal sealed record NativeQuestCard(uint Id,byte Sequence,string Name,string Objective,string Next,string Place,bool HasTarget,bool Tracked);
internal enum NativeQuestAction { Track,Mark,Move }
internal static class NativeQuestModel
{
    public const int PageSize=3;
    public static int PageCount(int count)=>Math.Max(1,(count+PageSize-1)/PageSize);
    public static int ClampPage(int page,int count)=>Math.Clamp(page,0,PageCount(count)-1);
    public static bool SameStage(NativeQuestCard shown,uint actualId,byte actualSequence,bool accepted)
        =>accepted&&shown.Id!=0&&shown.Id==actualId&&shown.Sequence==actualSequence;
    public static string Compact(string? text,int max)
    {
        var value=(text??"").Replace('\n',' ').Replace('\r',' ').Trim();
        if(value.Length<=max)return value;
        int n=Math.Max(0,max-1);
        if(n>0&&char.IsHighSurrogate(value[n-1]))n--;
        return value[..n]+"…";
    }
}
