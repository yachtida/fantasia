using System.Text;
using Dalamud.Game.Text;
using Dalamud.Plugin.Services;

namespace Fantasia;

// Local client chat log formatting; never generates a chat command, network
// packet, party/FC/tell message, link payload or sender impersonation.
internal static class QuestRecapChat
{
    internal const int MaxUtf8Bytes=512;
    internal const string Prefix="[Fantasia 物語] ";

    // Preserve all printable Unicode runes. Newlines become separate chat rows.
    // Raw control bytes (including STX/ETX/NUL of SeString) are never passed on.
    internal static IEnumerable<string> Lines(string text)
    {
        int budget=MaxUtf8Bytes-Encoding.UTF8.GetByteCount(Prefix);
        var chunk=new StringBuilder();
        int bytes=0;
        foreach(var rune in text.Replace("\r\n","\n").Replace('\r','\n').EnumerateRunes())
        {
            if(rune.Value=='\n')
            {
                if(chunk.Length>0){yield return Prefix+chunk;chunk.Clear();bytes=0;}
                continue;
            }
            if(Rune.IsControl(rune))
            {
                if(rune.Value!='\t')continue;
                if(bytes>=budget){yield return Prefix+chunk;chunk.Clear();bytes=0;}
                chunk.Append(' ');bytes++;continue;
            }
            if(bytes+rune.Utf8SequenceLength>budget)
            {yield return Prefix+chunk;chunk.Clear();bytes=0;}
            chunk.Append(rune.ToString());bytes+=rune.Utf8SequenceLength;
        }
        if(chunk.Length>0)yield return Prefix+chunk;
    }
    internal static IEnumerable<string> Format(JournalRecap recap,bool replay)
    {
        string heading=replay?"直近のジャーナル更新（再読）":
            recap.SkipConfirmation?"スキップ確認操作後のジャーナル更新":"ムービー後のジャーナル更新";
        foreach(var line in Lines(heading+"｜ゲーム内原文（ムービー自体の要約ではありません）"))yield return line;
        foreach(var entry in recap.Entries)
        {
            string kind=entry.Kind switch{JournalDeltaKind.Accepted=>"受注後",JournalDeltaKind.Completed=>"完了済み・最後の項目",_=>"進行更新"};
            foreach(var line in Lines("《"+entry.QuestName+"》 ["+kind+"]"))yield return line;
            foreach(var line in Lines(entry.Text))yield return line;
        }
        if(recap.Unavailable>0)
            foreach(var line in Lines($"{recap.Unavailable}件は本文を安全に取得できませんでした。"))yield return line;
    }

    // Dalamud's Print(XivChatEntry) enqueues directly to the local RaptureLog
    // module. Explicit Echo is independent of configurable GeneralChatType.
    // Use only UTF-8 plain text, no NameBytes and no SeString payloads.
    internal static void Print(IChatGui chat,string line)
    {
        var bytes=Encoding.UTF8.GetBytes(line);
        if(bytes.Length==0||bytes.Length>MaxUtf8Bytes)
            throw new InvalidOperationException("Unsafe local journal chat line.");
        foreach(var rune in line.EnumerateRunes())
            if(Rune.IsControl(rune))throw new InvalidOperationException("Unsafe local journal chat control byte.");
        chat.Print(new XivChatEntry{Type=XivChatType.Echo,MessageBytes=bytes,Silent=true});
    }
}

internal sealed class QuestRecapChatSession(Func<JournalDelta,JournalEntry?> read,Func<bool> safe,Action<string> printLocal)
{
    public JournalRecap? Latest {get;private set;}
    public bool LastAutoPrinted {get;private set;}
    public void Reset(){Latest=null;LastAutoPrinted=false;}

    // Called exactly once for each committed model capture, never from Draw.
    public JournalRecap? Accept(JournalCapture capture,bool skipConfirmedOnly)
    {
        LastAutoPrinted=false;
        List<JournalEntry> entries=[];
        int unavailable=Math.Max(0,capture.Deltas.Count-4);
        foreach(var delta in capture.Deltas.Take(4))
        {
            JournalEntry? entry=read(delta);
            if(entry==null)unavailable++;
            else entries.Add(entry);
        }
        if(entries.Count==0)return null;
        Latest=new(capture.SkipConfirmation,entries,unavailable);
        // Default independent of the unverified pad/Yes event route. A user
        // who explicitly selects confirmed-only can still replay updates.
        if(!skipConfirmedOnly||capture.SkipConfirmation)LastAutoPrinted=Emit(QuestRecapChat.Format(Latest,false));
        return Latest;
    }
    public bool Replay(string currentStatus)
    {
        if(!safe())return false;
        if(Latest is {} recap)return Emit(QuestRecapChat.Format(recap,true));
        // Explicit /fantasia recap always gives an honest local diagnostic
        // when no newly unlocked story text has been captured.
        return Emit(QuestRecapChat.Lines("再読できるジャーナル更新はありません。"+currentStatus));
    }
    private bool Emit(IEnumerable<string> lines)
    {
        if(!safe())return false;
        foreach(var line in lines)printLocal(line);
        return true;
    }
}
