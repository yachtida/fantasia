namespace Dalamud.Bindings.ImGui;
[Flags]public enum ImGuiWindowFlags {NoFocusOnAppearing=1,NoSavedSettings=2}
public enum ImGuiCond {FirstUseEver}
public static class ImGui
{
    public static List<string> Text=[];
    public static bool Close;
    public static ImGuiWindowFlags Flags;
    public static void SetNextWindowSize(Vector2 _,ImGuiCond __){}
    public static bool Begin(string label,ref bool open,ImGuiWindowFlags flags){Flags=flags;Text.Add(label);return true;}
    public static void End(){}
    public static void TextUnformatted(string text)=>Text.Add(text);
    public static void TextWrapped(string text)=>Text.Add(text);
    public static void TextColored(Vector4 _,string text)=>Text.Add(text);
    public static void Separator(){}
    public static void Spacing(){}
    public static bool Button(string label)=>Close&&label=="閉じる";
}
