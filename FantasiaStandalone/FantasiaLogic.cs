using System;
namespace Fantasia;

// No game dependencies: these rules can be tested without FFXIV or Dalamud.
internal static class FantasiaLogic
{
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

// Timings are measured only while controllable. Ignore movement during cutscenes/loading.
internal sealed class FantasiaGreetingWait(bool waitForMovement, int delaySeconds)
{
    private System.Numerics.Vector3? _origin;
    private long? _due;
    public bool Ready(long now, bool blocked, System.Numerics.Vector3 position, bool movementInput=false)
    {
        if(blocked){_origin=null;_due=null;return false;}
        if(_due is {} due)return now>=due;
        if(waitForMovement&&!movementInput)
        {
            if(_origin is not {} origin){_origin=position;return false;}
            var delta=position-origin;
            if(delta.X*delta.X+delta.Z*delta.Z<0.25f*0.25f)return false;
        }
        _due=now+Math.Clamp(delaySeconds,0,15)*1000L;
        return now>=_due.Value;
    }
}


// ContentType row IDs from the game sheet: regular instanced party PvE only.
internal static class FantasiaGreetingPolicy
{
    public static bool PartyPve(uint type,bool pvp,uint linkType) =>
        !pvp && linkType==1 && type is 2 or 3 or 4 or 5 or 21 or 28 or 30 or 37;

    public static bool OtherHuman(ulong self,ulong member) =>
        self!=0 && member!=0 && self!=member;

    public static string EntryText(bool firstTimeEnabled,bool? completed,string normal,string firstTime) =>
        firstTimeEnabled && completed==false && FantasiaLogic.SafeGreeting(firstTime) ? firstTime : normal;
}

// Only a genuine alive-to-dead edge; at most one apology per duty even across wipes.
internal sealed class FantasiaDeathGreeting
{
    private bool _seenAlive,_sent;
    public bool Observe(bool eligible,bool dead)
    {
        if(!eligible){_seenAlive=false;return false;}
        if(!dead){_seenAlive=true;return false;}
        bool send=_seenAlive&&!_sent;
        _seenAlive=false;
        if(send)_sent=true;
        return send;
    }
    public void Reset(){_seenAlive=false;_sent=false;}
}
