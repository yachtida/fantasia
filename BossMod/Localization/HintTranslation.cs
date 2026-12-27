using System.Text.RegularExpressions;

namespace BossMod;

// Runtime values (counts, actor names, countdowns) must not be discarded.
// Curated, anchored phrase patterns only; leave unknown instructions in the original English.
internal static class HintTranslation
{
    private static readonly (Regex Regex, string Replacement)[] Patterns =
    [
        Rule(@"Heart enrage in: (\d+(?:[.,]\d+)?)s", "心核の時間切れまで $1 秒"),
        Rule(@"Nail enrage in: (\d+(?:[.,]\d+)?)s", "楔の時間切れまで $1 秒"),
        Rule(@"Activate the (.+) or wipe!", "$1 を起動！失敗すると全滅"),
        Rule(@"Next death sentence in ~(\d+(?:[.,]\d+)?)s", "次のデスセンテンスまで約 $1 秒"),
        Rule(@"Next fireball in ~(\d+(?:[.,]\d+)?)s", "次のファイアボールまで約 $1 秒"),
        Rule(@"Next conflagrate in ~(\d+(?:[.,]\d+)?)s", "次のファイアストームまで約 $1 秒"),
        Rule(@"Next cleave in ~(\d+(?:[.,]\d+)?)s", "次の薙ぎ払いまで約 $1 秒"),
        Rule(@"Clone HP: ([-+]?\d+(?:[.,]\d+)?)%, distance: (\d+(?:[.,]\d+)?), check in (\d+(?:[.,]\d+)?)s", "分身HP差：$1%　距離：$2　判定まで$3秒"),
        Rule(@"Rot: (\d+(?:[.,]\d+)?)s", "アラガンロット：$1秒"),
        Rule(@"Leave unsafe area! (\d+(?:[.,]\d+)?)s until activation\.", "危険範囲から離れる！発動まで$1秒"),
        Rule(@"Enrage in (\d+(?:[.,]\d+)?)s", "時間切れまで$1秒"),
        Rule(@"Wicked wheel in ~(\d+(?:[.,]\d+)?)s", "次のウィケッドホイールまで約$1秒"),
        Rule(@"Safe count \((\d+)\) - stay", "安全な数（$1）：その場に留まる"),
        Rule(@"(\d+) is even - GTFO!", "$1 は偶数：範囲から離れる！"),
        Rule(@"(\d+) is a multiple of 3 - GTFO!", "$1 は3の倍数：範囲から離れる！"),
        Rule(@"Roulette: kill hourglasses \((\d+) left\)!", "ルーレット：砂時計を倒す！（残り$1）"),
        Rule(@"Charge #(\d+): go to the edge, away from the raid!", "突進 #$1：味方から離れて端へ！"),
        Rule(@"Raidwide x(\d+)!?", "全体攻撃 $1 回"),
        Rule(@"Tankbuster x(\d+)!?", "タンク強攻撃 $1 回"),
        Rule(@"(\d+)x [Rr]aidwide!?", "全体攻撃 $1 回"),
        Rule(@"Carry (\d+) totem\(s\) out of the purple circle!", "トーテム$1個を紫の円から運び出す！"),
        Rule(@"Destroy fetters on (.+)!", "$1 の拘束具を壊す！"),
        Rule(@"(.+) is about to be fettered!", "$1 がもうすぐ拘束される！"),
        Rule(@"Spread! \(debuff: green\)", "散開！（緑デバフ）"),
        Rule(@"Spread! \(debuff: purple\)", "散開！（紫デバフ）"),
        Rule(@"Spread! \(debuff: none\)", "散開！（デバフなし）"),
        Rule(@"Barrier gaps: (.+) - get knocked into an intact barrier!", "バリアの隙間：$1　壊れていないバリアでノックバックを受ける！"),
        Rule(@"Rose of Hate: aim it through a gap \((.+)\)", "Rose of Hate：隙間（$1）を通るように向ける"),
        Rule(@"Focus on (.+)!", "$1 を集中攻撃！"),
        Rule(@"Bitter Hate x(\d+): pass aggro to co-tank!", "Bitter Hate $1：相方タンクへヘイトを渡す！"),
        Rule(@"Vedrfolnir HP: (\d+(?:[.,]\d+)?)% \(minimum 20\)", "ヴェズルフェルニルHP：$1%（最低20%）"),
        Rule(@"Bait the boss away from the middle of the arena\. \n(.+) will cast x2 Fire Puddles & x2 Ice Puddles\. \nAfter the 4th puddle is dropped, run to the middle\.", "ボスを中央から離して誘導。\n$1 が炎2回、氷2回の床範囲を設置する。\n4回目の設置後、中央へ走る。"),
        Rule(@"Run to the middle of the arena! \n(.+) is about to cast a donut AOE!", "中央へ走る！\n$1 がドーナツ範囲攻撃を詠唱する！"),
        Rule(@"(.+) will spawn 4 zombies, you can either kite them or kill them\. The BloodRain raidwide will also kill them if they're still alive\. \nThe boss will also life-steal however much HP is left of the Succubus, you're choice if you want to kill it or not\.", "$1 がゾンビを4体召喚する。引きながら逃げるか倒す。生き残ったゾンビはBloodRainの全体攻撃でも倒れる。\nボスはサキュバスの残HPを吸収する。倒すかどうかは選択できる。"),
        Rule(@"(.+) will cast Trounce \(Cone AOE\) from the East and West wall\. \nMake sure to stay near him to dodge the AOE\. \n.+ will also cast Ecliptic Meteor at 10% HP, plan accordingly!", "$1 が東・西壁から扇範囲のトラウンスを使用。近くで回避する。HP10%でエクリプスメテオも使うため注意！"),
        Rule(@"(.+) will cast Trounce \(Cone AOE\) from the South and North wall\. \nMake sure to stay near him to dodge the AOE\. \n.+ will also cast Ecliptic Meteor at 15% HP, plan accordingly!", "$1 が南・北壁から扇範囲のトラウンスを使用。近くで回避する。HP15%でエクリプスメテオも使うため注意！"),
    ];

    private static (Regex, string) Rule(string pattern, string replacement)
        => (new Regex(@"\A(?:" + pattern + @")\z", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(10)), replacement);

    public static string Translate(string text)
    {
        // Some engine messages add punctuation to otherwise identical localization keys.
        if (Loc.Current == UILanguage.Japanese)
        {
            if (text is "Raidwide damage incoming!" or "Raidwide damage incoming") return "全体攻撃が来る";
            if (text is "Spread out!" or "Spread out") return "散開！";
            if (text is "Move out of the AoE!" or "Move out of the AoE") return "攻撃範囲外へ！";
        }
        var localized = Loc.T(text);
        if (localized != text || Loc.Current != UILanguage.Japanese || text.Length > 4096)
            return localized;
        foreach (var (pattern, replacement) in Patterns)
        {
            try
            {
                var match = pattern.Match(text);
                if (match.Success)
                    return match.Result(replacement);
            }
            catch (RegexMatchTimeoutException)
            {
                // A hint must always remain visible, even if a regex does not finish in time.
                return text;
            }
        }
        return text;
    }
}
