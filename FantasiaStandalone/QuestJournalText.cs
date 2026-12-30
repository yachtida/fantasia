using Lumina.Text.Payloads;
using Lumina.Text.ReadOnly;

namespace Fantasia;

internal enum JournalTextState { Missing, Blank, Unresolved, Available }
internal readonly record struct JournalTextResult(JournalTextState State,string Text);

// The game stores Japanese journal descriptions in quest/NNN/QuestScriptId;
// rows 0..23 are TEXT_<ID>_SEQ_nn. TODO/npc dialogue are different keys and
// must never be read as a story recap. Check the key before decoding content.
internal static class QuestJournalText
{
    public const int MaxStage=23;
    internal static string? SheetPath(string scriptId)
    {
        var parts=scriptId.Split('_');
        if(parts.Length!=2||parts[0].Length is <1 or >32||!parts[0].All(char.IsAsciiLetterOrDigit)||
           parts[1].Length!=5||!parts[1].All(char.IsAsciiDigit))return null;
        return $"quest/{parts[1][..3]}/{scriptId}";
    }
    internal static string Key(string scriptId,int stage)=>$"TEXT_{scriptId.ToUpperInvariant()}_SEQ_{stage:00}";
    internal static JournalTextResult Decode(string scriptId,int stage,string key,Func<ReadOnlySeString> readValue)
    {
        if(stage is <0 or >MaxStage||SheetPath(scriptId)==null||!string.Equals(key,Key(scriptId,stage),StringComparison.Ordinal))
            return new(JournalTextState.Missing,"");
        var raw=readValue(); // call only after exact SEQ row identity proven
        if(raw.IsEmpty)return new(JournalTextState.Blank,"");
        if(raw.ByteLength>64000)return new(JournalTextState.Unresolved,"");
        foreach(var payload in raw)
        {
            // Lumina 8.0.1's whole-string Validate() currently returns false
            // even for valid plain text; use the per-payload public validator.
            if(payload.Type==ReadOnlySePayloadType.Text)
            {
                if(!payload.Validate())return new(JournalTextState.Unresolved,"");
                continue;
            }
            // Presentation-only markup, not a conditional expression, sheet
            // lookup, dialogue or unreliably evaluated local parameter.
            if(payload.Type!=ReadOnlySePayloadType.Macro||payload.MacroCode is not
                (MacroCode.NewLine or MacroCode.NonBreakingSpace or MacroCode.SoftHyphen or MacroCode.Hyphen or
                 MacroCode.Color or MacroCode.EdgeColor or MacroCode.ShadowColor or MacroCode.ColorType or
                 MacroCode.EdgeColorType or MacroCode.Bold or MacroCode.Italic or MacroCode.Edge or MacroCode.Shadow or
                 MacroCode.Icon or MacroCode.Icon2 or MacroCode.Ruby)||!payload.Validate())
                return new(JournalTextState.Unresolved,"");
        }
        var text=raw.ExtractText().Trim();
        if(text.Length==0||text.Equals("dummy",StringComparison.OrdinalIgnoreCase)||
            text.Equals("deleted",StringComparison.OrdinalIgnoreCase)||text.Equals("placeholder",StringComparison.OrdinalIgnoreCase)||
            text.Equals("Marked for deletion",StringComparison.OrdinalIgnoreCase))
            return new(JournalTextState.Blank,"");
        return new(JournalTextState.Available,text);
    }

    // The active quest's exact observed sequence is the only row requested.
    // The game uses 255 for a non-numeric progression state; no guessed row.
    // Only after a proven first completion can the terminal journal entry be read.
    internal static JournalTextResult Select(JournalDelta delta,Func<int,JournalTextResult> read)
    {
        if(delta.Kind!=JournalDeltaKind.Completed)
            return delta.Sequence is >=1 and <=MaxStage?read(delta.Sequence):new(JournalTextState.Missing,"");
        for(int n=MaxStage;n>=1;--n)
        {
            var entry=read(n);
            if(entry.State is JournalTextState.Available or JournalTextState.Unresolved)return entry;
            // A missing/mismatched key is not a reason to scan unrelated data.
            if(entry.State==JournalTextState.Missing)return entry;
        }
        return new(JournalTextState.Blank,"");
    }
}
