using System;
namespace BossMod;

// No game dependencies: these rules can be tested without FFXIV or Dalamud.
internal static class FantasiaLogic
{
    public static int Decode(ReadOnlySpan<byte> report)
    {
        if (report.Length != 34 || report[0] != 1) return -1;
        return (report[10]&1) | (((report[10]>>1)&1)<<1) |
               (((report[8]>>5)&1)<<2) | (((report[8]>>2)&1)<<3);
    }
    public static string Classify(string text)
    {
        var t=text.ToLowerInvariant().Trim();
        // Do not invent or reverse instructions. Ambiguous hints retain their text only.
        if(t.Contains("don't")||t.Contains("do not")||t.Contains("not stack")||t.Contains("not spread")||t.Contains("avoid stacking")||t.Contains("するな")||t.Contains("しない"))return "";
        if(t.StartsWith("spread")||t.Contains("spread out")||t.Contains("散開"))return "散開";
        if(t.StartsWith("stack with")||t.StartsWith("stack up")||t.StartsWith("stack together")||t=="stack!"||t.Contains("頭割り")||t.Contains("集合"))return "集合";
        if(t.Contains("raidwide")||t.Contains("raid-wide")||t.Contains("全体攻撃"))return "全体攻撃";
        if(t.StartsWith("look away")||t.StartsWith("face away")||t.Contains("視線を外"))return "背を向ける";
        if(t.StartsWith("move behind")||t.StartsWith("get behind")||t.StartsWith("hide behind")||t.StartsWith("go behind"))return "背後へ";
        if(t.StartsWith("move out of")||t.StartsWith("dodge")||t.StartsWith("avoid aoe")||t.Contains("範囲外へ"))return "回避";
        return "";
    }
    public static bool SafeGreeting(string text)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>100)return false;
        foreach(var c in text)if(char.IsControl(c))return false;
        return true;
    }
}
