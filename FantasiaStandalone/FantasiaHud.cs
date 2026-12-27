using Dalamud.Bindings.ImGui;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;
using Dalamud.Plugin;

namespace Fantasia;

// Presentation owned by Fantasia. The encounter engine supplies plain text only.
internal enum FantasiaHudTone { Normal, Title, Warning, Safe }
internal readonly record struct FantasiaHudLine(string Text, FantasiaHudTone Tone = FantasiaHudTone.Normal, string Cue = "");

internal readonly record struct FinderPageRange(int Start,int Count);
internal static class FinderPageLayout
{
    public static List<FinderPageRange> Split(IReadOnlyList<float> positions,float lineHeight,float availableHeight)
    {
        var pages=new List<FinderPageRange>();
        float height=Math.Max(lineHeight,availableHeight);
        int start=0;
        while(start<positions.Count)
        {
            int end=start+1;
            while(end<positions.Count&&positions[end]-positions[start]+lineHeight<=height)end++;
            pages.Add(new(start,end-start));
            start=end;
        }
        return pages;
    }
}
internal sealed class FantasiaHud : IDisposable
{
    private readonly IFontHandle _axis;
    private readonly IFontHandle _axisSmall;
    private readonly FantasiaOptions _options;
    private readonly IDalamudPluginInterface _pi;
    private readonly Dictionary<int,IFontHandle> _notificationFonts=[];
    private uint _finderDuty;
    private int _finderPage,_finderPageCount=1;
    internal int FinderPage=>_finderPage;
    internal int FinderPageCount=>_finderPageCount;
    public void MoveFinderPage(int delta)=>_finderPage=Math.Clamp(_finderPage+Math.Sign(delta),0,Math.Max(0,_finderPageCount-1));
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

    public void Finder(IReadOnlyList<FantasiaHudLine> lines,uint duty=0,bool interactive=true)
        => Draw("###FantasiaFinderHUD", lines, false, _options.FinderX, _options.FinderY, _axisSmall, _options.FinderBackground,true,duty,interactive);

    private void Draw(string id, IReadOnlyList<FantasiaHudLine> lines, bool centered, int x, int y, IFontHandle font, int background,bool finderPages=false,uint duty=0,bool interactive=false)
    {
        if (lines.Count == 0) return;
        if(finderPages&&_finderDuty!=duty){_finderDuty=duty;_finderPage=0;_finderPageCount=1;}
        bool canInteract=finderPages&&interactive&&_finderPageCount>1;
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
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground |
            ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoBringToFrontOnFocus
            | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        flags|=canInteract?ImGuiWindowFlags.NoNav:ImGuiWindowFlags.NoInputs;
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
                        if (!finderPages && pos.Y + size > limit) {clipped=true;break;}
                        var measured = ImGui.CalcTextSize(part);
                        var p = new Vector2(MathF.Round(centered ? left + (width - measured.X) / 2f : left + pad), MathF.Round(pos.Y));
                        parts.Add((p,color,part));
                        pos.Y += MathF.Ceiling(size * 1.15f);
                    }
                    pos.Y += centered ? 4 : 2;
                    if(clipped)break;
                }
                bool multiplePages=false;
                float footerY=0;
                if(finderPages&&parts.Count>0)
                {
                    float contentTop=top+pad;
                    var positions=parts.Select(p=>p.Position.Y).ToArray();
                    var pages=FinderPageLayout.Split(positions,size,limit-contentTop);
                    multiplePages=pages.Count>1;
                    if(multiplePages)
                    {
                        footerY=Math.Max(contentTop+size+3,limit-24);
                        pages=FinderPageLayout.Split(positions,size,footerY-contentTop-4);
                    }
                    _finderPageCount=Math.Max(1,pages.Count);
                    _finderPage=Math.Clamp(_finderPage,0,_finderPageCount-1);
                    if(canInteract&&ImGui.IsWindowHovered())
                    {
                        float wheel=ImGui.GetIO().MouseWheel;
                        if(wheel!=0)MoveFinderPage(wheel<0?1:-1);
                    }
                    if(multiplePages)
                    {
                        var range=pages[_finderPage];float offset=parts[range.Start].Position.Y-contentTop;
                        parts=parts.GetRange(range.Start,range.Count).Select(p=>(p.Position-new Vector2(0,offset),p.Color,p.Text)).ToList();
                        pos.Y=footerY+23;
                    }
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
                if(multiplePages)
                {
                    string label=$"{_finderPage+1} / {_finderPageCount}";
                    float center=left+(width-ImGui.CalcTextSize(label).X)/2;
                    draw.AddText(new(center,footerY+2),0xFFD0E4FF,label);
                    if(canInteract)
                    {
                        ImGui.SetCursorScreenPos(new(left+pad,footerY));
                        ImGui.BeginDisabled(_finderPage==0);
                        if(ImGui.SmallButton("前へ##cfmemo"))MoveFinderPage(-1);
                        ImGui.EndDisabled();
                        ImGui.SetCursorScreenPos(new(left+width-pad-58,footerY));
                        ImGui.BeginDisabled(_finderPage>=_finderPageCount-1);
                        if(ImGui.SmallButton("次へ##cfmemo"))MoveFinderPage(1);
                        ImGui.EndDisabled();
                    }
                    else if(!interactive)draw.AddText(new(left+pad,footerY+2),0xFFD0E4FF,"/fantasia memo next");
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

