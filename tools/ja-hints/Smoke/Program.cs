using System.Text.Json;
namespace BossMod;
internal enum UILanguage { English, Japanese }
internal static class Loc
{
    private static readonly Dictionary<string,string> Table =
        JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"ja.json")))!;
    public static UILanguage Current { get; set; } = UILanguage.Japanese;
    public static string T(string text) => Current == UILanguage.Japanese ? Table.GetValueOrDefault(text,text) : text;
}
internal static class Program
{
    static void Main()
    {
        var cases = new Dictionary<string,string>{
            ["GTFO from aoe!"]="攻撃範囲外へ！",
            ["Spread!"]="散開！",
            ["Stack!"]="頭割り！",
            ["Get hit by AOE!"]="範囲攻撃を受ける！",
            ["Soak the tower!"]="塔に入る！",
            ["GTFO from tower!"]="塔から離れる！",
            ["Don't move!"]="動かない！",
            ["Move!"]="移動！",
            ["Raidwide"]="全体攻撃",
            ["Raidwide damage incoming!"]="全体攻撃が来る",
            ["Raidwide damage incoming"]="全体攻撃が来る",
            ["Spread out!"]="散開！",
            ["Move out of the AoE!"]="攻撃範囲外へ！",
            ["Raidwide x7"]="全体攻撃 7 回",
            ["Tankbuster x3"]="タンク強攻撃 3 回",
            ["Charge #2: go to the edge, away from the raid!"]="突進 #2：味方から離れて端へ！",
            ["Next cleave in ~3.2s"]="次の薙ぎ払いまで約 3.2 秒",
            ["Activate the Magitek Converter or wipe!"]="Magitek Converter を起動！失敗すると全滅",
            ["Safe count (4) - stay"]="安全な数（4）：その場に留まる",
            ["4 is even - GTFO!"]="4 は偶数：範囲から離れる！",
            ["Spread! (debuff: green)"]="散開！（緑デバフ）",
            ["Leave unsafe area! 3.1s until activation."]="危険範囲から離れる！発動まで3.1秒",
            ["Run to the middle of the arena! \nTest Boss is about to cast a donut AOE!"]="中央へ走る！\nTest Boss がドーナツ範囲攻撃を詠唱する！",
            ["Unknown mechanic: approach?"]="Unknown mechanic: approach?",
            ["未知のギミック"]="未知のギミック",
            [""]="",
        };
        foreach(var (source,expected) in cases)
        {
            var actual=HintTranslation.Translate(source);
            if(actual!=expected) throw new InvalidOperationException($"{source}: {actual} != {expected}");
        }
        Loc.Current=UILanguage.English;
        if(HintTranslation.Translate("Spread!")!="Spread!"||HintTranslation.Translate("Raidwide x7")!="Raidwide x7")
            throw new InvalidOperationException("Non-Japanese mode must retain English");
        Console.WriteLine($"PASS {cases.Count + 2} cases: exact, numerical, actor names, opposite mechanics, multiline, unknown, and non-Japanese fallback.");
    }
}
