using Dalamud.Bindings.ImGui;

namespace Fantasia;

// Production renderer also exercised by the headless smoke harness.
internal static class QuestRecapWindow
{
    internal static bool Draw(JournalRecap recap)
    {
        ImGui.SetNextWindowSize(new Vector2(580,340),ImGuiCond.FirstUseEver);
        bool open=true;
        if(ImGui.Begin("Fantasia 物語###FantasiaStoryRecap",ref open,ImGuiWindowFlags.NoFocusOnAppearing|ImGuiWindowFlags.NoSavedSettings))
        {
            ImGui.TextUnformatted(recap.SkipConfirmation?"スキップ確認操作後のジャーナル更新":"ムービー後のジャーナル更新");
            ImGui.TextWrapped("ゲーム内ジャーナルの原文（ムービーそのものの要約ではありません）");
            ImGui.Separator();
            foreach(var entry in recap.Entries)
            {
                string kind=entry.Kind switch{JournalDeltaKind.Accepted=>"受注後",JournalDeltaKind.Completed=>"完了済み・最後の項目",_=>"進行更新"};
                ImGui.TextColored(new Vector4(1f,.86f,.50f,1f),entry.QuestName+"  ["+kind+"]");
                ImGui.TextWrapped(entry.Text);
                ImGui.Spacing();
            }
            if(recap.Unavailable>0)ImGui.TextWrapped($"{recap.Unavailable}件は対応する本文を安全に取得できませんでした。");
            if(ImGui.Button("閉じる"))open=false;
        }
        ImGui.End();return open;
    }
}
