using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin;

namespace Fantasia;

// Presentation owned by Fantasia. The encounter engine supplies plain text only.
internal enum FantasiaHudTone { Normal, Title, Warning, Safe }
internal readonly record struct FantasiaHudLine(string Text, FantasiaHudTone Tone = FantasiaHudTone.Normal, string Cue = "");

internal sealed class FantasiaHud : IDisposable
{
    private readonly IFontHandle _axis;
    private readonly IFontHandle _axisSmall;
    private readonly FantasiaOptions _options;
    private readonly IDalamudPluginInterface _pi;
    private readonly Dictionary<int,IFontHandle> _notificationFonts=[];
    internal static readonly int[] NotificationSizes=[16,20,24,28,32,40,48];

    public FantasiaHud(IDalamudPluginInterface pi, FantasiaOptions options)
    {
        _options = options;
        _pi=pi;
        // AXIS is the actual FFXIV UI typeface, including its Japanese glyphs.
        _axis = pi.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Axis18));
        _axisSmall = pi.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(GameFontFamilyAndSize.Axis12));
    }

    private IFontHandle NotificationFont()
    {
        int size=_options.NotificationSize;
        if(size==24||Array.IndexOf(NotificationSizes,size)<0)return _axis;
        if(!_notificationFonts.TryGetValue(size,out var font))
        {
            font=_pi.UiBuilder.FontAtlas.NewGameFontHandle(new GameFontStyle(GameFontFamily.Axis,size));
            _notificationFonts[size]=font;
        }
        return font.Available?font:_axis;
    }
    public void Combat(IReadOnlyList<FantasiaHudLine> lines)
    {
        if(lines.Count>0)Draw("###FantasiaCombatHUD",lines,true,_options.HintX,_options.HintY,NotificationFont(),_options.NotificationBackground);
    }

    public void Guide(IReadOnlyList<FantasiaHudLine> lines)
        => Draw("###FantasiaGuideHUD", lines, false, _options.GuideX, _options.GuideY, _axisSmall, _options.GuideBackground);

    public void Finder(IReadOnlyList<FantasiaHudLine> lines)
        => Draw("###FantasiaFinderHUD", lines, false, _options.FinderX, _options.FinderY, _axisSmall, _options.FinderBackground);

    private void Draw(string id, IReadOnlyList<FantasiaHudLine> lines, bool centered, int x, int y, IFontHandle font, int background)
    {
        if (lines.Count == 0) return;
        var vp = ImGui.GetMainViewport();
        var width = MathF.Min(vp.Size.X * (centered ? .73f : .40f), centered ? 750 : 540);
        var left = vp.Pos.X + vp.Size.X * Math.Clamp(x, 0, 100) / 100f - (centered ? width / 2 : 0);
        left = Math.Clamp(left, vp.Pos.X + 8, MathF.Max(vp.Pos.X + 8, vp.Pos.X + vp.Size.X - width - 8));
        var top = vp.Pos.Y + vp.Size.Y * Math.Clamp(y, 0, 100) / 100f;
        top = Math.Clamp(top, vp.Pos.Y + 8, vp.Pos.Y + vp.Size.Y - 40);
        ImGui.SetNextWindowPos(new Vector2(MathF.Round(left), MathF.Round(top)), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(width, MathF.Max(32, vp.Pos.Y + vp.Size.Y - top - 12)), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoInputs |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus
            | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        try
        {
            if (ImGui.Begin(id, flags))
            {
                using var face = font.Push();
                var draw = ImGui.GetWindowDrawList();
                var size = ImGui.GetFontSize();
                const float padding=10;
                var pad=background>0?padding:4;
                var pos = new Vector2(MathF.Round(left), MathF.Round(top + pad));
                var limit = vp.Pos.Y + vp.Size.Y - pad - 10;
                List<(Vector2 Position,uint Color,string Text)> parts=[];
                bool clipped=false;
                foreach (var line in lines)
                {
                    if (string.IsNullOrWhiteSpace(line.Text)) continue;
                    uint color = centered ? (line.Tone switch
                    {
                        FantasiaHudTone.Title => _options.NotificationRaidwideColor,
                        FantasiaHudTone.Warning => _options.NotificationWarningColor,
                        _ => _options.NotificationNormalColor,
                    }) | 0xFF000000u : line.Tone switch
                    {
                        FantasiaHudTone.Title => 0xFFD0E4FF,
                        FantasiaHudTone.Warning => 0xFF9CC8FF,
                        FantasiaHudTone.Safe => 0xFFC5F4D5,
                        _ => 0xFFF5F5F5,
                    };
                    var label = _options.Icons && line.Cue.Length > 0 ? "◆ " + line.Text : line.Text;
                    foreach (var part in Wrap(label, width - 2*pad))
                    {
                        if (pos.Y + size > limit) {clipped=true;break;}
                        var measured = ImGui.CalcTextSize(part);
                        var p = new Vector2(MathF.Round(centered ? left + (width - measured.X) / 2f : left + pad), MathF.Round(pos.Y));
                        parts.Add((p,color,part));
                        pos.Y += MathF.Ceiling(size * 1.15f);
                    }
                    pos.Y += centered ? 4 : 2;
                    if(clipped)break;
                }
                if(clipped&&!centered&&parts.Count>0)
                {
                    var end=parts[^1];
                    parts[^1]=(end.Position,0xFFD0E4FF,"続き：/fantasia → 攻略（詳細）");
                }
                if(background>0 && parts.Count>0)
                {
                    uint opacity=(uint)(Math.Clamp(background,0,100)*255/100);
                    // Measured content-height plate; not a full-height black window.
                    var bottom=MathF.Min(vp.Pos.Y+vp.Size.Y-6,pos.Y+pad);
                    draw.AddRectFilled(new(left,top),new(left+width,bottom), (opacity<<24)|0x171411u,6);
                }
                foreach(var part in parts)
                {
                    var p=part.Position;
                    uint edge = 0xE8000000;
                    draw.AddText(p + new Vector2(-1, 0), edge, part.Text);
                    draw.AddText(p + new Vector2(1, 0), edge, part.Text);
                    draw.AddText(p + new Vector2(0, -1), edge, part.Text);
                    draw.AddText(p + new Vector2(0, 1), edge, part.Text);
                    draw.AddText(p + new Vector2(1, 2), 0xB0000000, part.Text);
                    draw.AddText(p, part.Color, part.Text);
                }
            }
        }
        finally
        {
            ImGui.End();
            ImGui.PopStyleVar(2);
        }
    }

    private static IEnumerable<string> Wrap(string text, float maxWidth)
    {
        foreach (var paragraph in text.Replace("\r", "").Split('\n'))
        {
            var start = 0;
            while (start < paragraph.Length)
            {
                var remaining = paragraph[start..];
                if (ImGui.CalcTextSize(remaining).X <= maxWidth)
                {
                    yield return remaining;
                    break;
                }
                var end = start;
                var lastSpace = -1;
                while (end < paragraph.Length)
                {
                    var next = end + (char.IsHighSurrogate(paragraph[end]) && end + 1 < paragraph.Length && char.IsLowSurrogate(paragraph[end + 1]) ? 2 : 1);
                    if (next > start + 1 && ImGui.CalcTextSize(paragraph[start..next]).X > maxWidth && end > start) break;
                    if (char.IsWhiteSpace(paragraph[end])) lastSpace = end;
                    end = next;
                }
                if (lastSpace > start && lastSpace >= start + (end - start) / 2) end = lastSpace;
                yield return paragraph[start..end].TrimEnd();
                start = end;
                while (start < paragraph.Length && char.IsWhiteSpace(paragraph[start])) ++start;
            }
        }
    }

    public void Dispose()
    {
        foreach(var font in _notificationFonts.Values)font.Dispose();
        _notificationFonts.Clear();
        _axis.Dispose();
        _axisSmall.Dispose();
    }
}

