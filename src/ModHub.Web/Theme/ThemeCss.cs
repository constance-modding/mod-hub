using System.Globalization;
using System.Text;

namespace ModHub.Web.Theme;

public sealed record ThemeFrame(int Left, int Top, int Right, int Bottom, double Scale);

public sealed record ThemeCssInput(
    string Version,
    bool HasBackground,
    bool HasTitleFont,
    bool HasBodyFont,
    ThemeFrame? Panel,
    ThemeFrame? Card,
    ThemeFrame? Dialog,
    bool HasRows,
    bool HasButtons);

public static class ThemeCss
{
    public const string Background = "#100A13";
    public const string Panel = "#2B1C2D";
    public const string PanelHover = "#3A2A3C";
    public const string Border = "#605062";
    public const string BorderHover = "#8A7A8C";
    public const string Text = "#F3E9D3";
    public const string Accent = "#7B5289";
    public const string AccentHover = "#946AA3";
    public const string Cream = "#F9E9D3";

    public static string Build(ThemeCssInput input)
    {
        var sb = new StringBuilder();
        AppendVariables(sb);
        AppendFonts(sb, input);
        AppendBody(sb, input);
        AppendPanel(sb, input);
        AppendCard(sb, input);
        AppendDialog(sb, input);
        AppendRows(sb, input);
        AppendButtons(sb, input);
        return sb.ToString();
    }

    private static string Px(double value) => string.Create(CultureInfo.InvariantCulture, $"{Math.Round(value, 1)}px");

    private static void AppendVariables(StringBuilder sb)
    {
        sb.Append($$"""
:root, .dark {
  --c-bg: {{Background}};
  --c-panel: {{Panel}};
  --c-panel-hover: {{PanelHover}};
  --c-border: {{Border}};
  --c-border-hover: {{BorderHover}};
  --c-text: {{Text}};
  --c-accent: {{Accent}};
  --c-accent-hover: {{AccentHover}};
  --c-cream: {{Cream}};
  --background: {{Background}};
  --foreground: {{Text}};
  --card: {{Panel}};
  --card-foreground: {{Text}};
  --popover: {{Panel}};
  --popover-foreground: {{Text}};
  --primary: {{Accent}};
  --primary-foreground: {{Cream}};
  --secondary: {{PanelHover}};
  --secondary-foreground: {{Text}};
  --muted: {{Panel}};
  --muted-foreground: #B9A9BB;
  --accent: {{PanelHover}};
  --accent-foreground: {{Cream}};
  --destructive: #C0504D;
  --destructive-foreground: {{Cream}};
  --border: {{Border}};
  --input: {{Border}};
  --ring: {{AccentHover}};
  --radius: 0.5rem;
}

""");
    }

    private static void AppendFonts(StringBuilder sb, ThemeCssInput input)
    {
        if (input.HasTitleFont)
        {
            sb.Append($$"""
@font-face { font-family: "Constance Title"; src: url("/theme/title-font.ttf?v={{input.Version}}") format("truetype"); font-display: swap; }

""");
        }

        if (input.HasBodyFont)
        {
            sb.Append($$"""
@font-face { font-family: "Constance Body"; src: url("/theme/body-font.ttf?v={{input.Version}}") format("truetype"); font-display: swap; }

""");
        }

        sb.Append("""
:root {
  --font-title: "Constance Title", Georgia, "Times New Roman", serif;
  --font-body: "Constance Body", system-ui, -apple-system, "Segoe UI", sans-serif;
}

""");
    }

    private static void AppendBody(StringBuilder sb, ThemeCssInput input)
    {
        if (input.HasBackground)
        {
            sb.Append($$"""
html { background: var(--c-bg); }
body { position: relative; background: none; }
body::before {
  content: "";
  position: absolute;
  top: 0; left: 0; right: 0;
  height: min(100%, max(900px, 120vh));
  z-index: -1;
  pointer-events: none;
  background: linear-gradient(rgba(16,10,19,.35), rgba(16,10,19,.75)), url("/theme/background.webp?v={{input.Version}}") center top / cover no-repeat;
  -webkit-mask-image: linear-gradient(#000 70%, transparent);
  mask-image: linear-gradient(#000 70%, transparent);
}

""");
        }
        else
        {
            sb.Append("""
html { background: var(--c-bg); }
body { position: relative; background: none; }
body::before {
  content: "";
  position: absolute;
  top: 0; left: 0; right: 0;
  height: min(100%, max(900px, 120vh));
  z-index: -1;
  pointer-events: none;
  background:
    radial-gradient(ellipse 60% 40% at 18% 8%, rgba(123,82,137,.32) 0%, transparent 70%),
    radial-gradient(ellipse 50% 35% at 85% 14%, rgba(242,193,78,.12) 0%, transparent 70%),
    radial-gradient(ellipse at 50% 0%, #3A2A3C 0%, transparent 72%);
}

""");
        }
    }

    private static void AppendFrame(StringBuilder sb, string selector, string asset, ThemeFrame frame, string version, string extra = "")
    {
        var t = Px(frame.Top * frame.Scale);
        var r = Px(frame.Right * frame.Scale);
        var b = Px(frame.Bottom * frame.Scale);
        var l = Px(frame.Left * frame.Scale);
        sb.Append($$"""
{{selector}} {
  border-style: solid;
  border-width: {{t}} {{r}} {{b}} {{l}};
  border-image: url("/theme/{{asset}}?v={{version}}") {{frame.Top}} {{frame.Right}} {{frame.Bottom}} {{frame.Left}} fill / {{t}} {{r}} {{b}} {{l}} stretch;
  {{extra}}
}

""");
    }

    private static void AppendPanel(StringBuilder sb, ThemeCssInput input)
    {
        if (input.Panel is { } panel)
        {
            sb.Append("""
.c-panel { position: relative; isolation: isolate; background: none; border: 0; }
.c-panel::before, .c-panel::after { content: ""; position: absolute; inset: 0; pointer-events: none; }
.c-panel::before { z-index: -2; }
.c-panel::after { z-index: -1; }

""");
            AppendPanelLayer(sb, ".c-panel::before", "panel-backdrop.png", panel, input.Version);
            AppendPanelLayer(sb, ".c-panel::after", "panel-frame.png", panel, input.Version);
            sb.Append($$"""
.c-panel { padding: {{Px(panel.Top * panel.Scale + 8)}} {{Px(panel.Right * panel.Scale + 8)}} {{Px(panel.Bottom * panel.Scale + 8)}} {{Px(panel.Left * panel.Scale + 8)}}; }
.site-main .c-panel:not(.notice-panel) { margin-inline: -8px; }

""");
        }
        else
        {
            sb.Append("""
.c-panel { position: relative; background: rgba(43,28,45,.92); border: 1px solid var(--c-border); border-radius: 18px; padding: 1.25rem; }

""");
        }
    }

    private static void AppendPanelLayer(StringBuilder sb, string selector, string asset, ThemeFrame frame, string version)
    {
        var t = Px(frame.Top * frame.Scale);
        var r = Px(frame.Right * frame.Scale);
        var b = Px(frame.Bottom * frame.Scale);
        var l = Px(frame.Left * frame.Scale);
        sb.Append($$"""
{{selector}} {
  border-style: solid;
  border-width: {{t}} {{r}} {{b}} {{l}};
  border-image: url("/theme/{{asset}}?v={{version}}") {{frame.Top}} {{frame.Right}} {{frame.Bottom}} {{frame.Left}} fill / {{t}} {{r}} {{b}} {{l}} stretch;
}

""");
    }

    private static void AppendCard(StringBuilder sb, ThemeCssInput input)
    {
        if (input.Card is { } card)
        {
            AppendFrame(sb, ".c-card", "card-frame.png", card, input.Version, "background: none; box-sizing: border-box;");
            sb.Append("""
.c-card { padding: .25rem .35rem; }

""");
        }
        else
        {
            sb.Append("""
.c-card { background: rgba(43,28,45,.92); border: 1px solid var(--c-border); border-radius: 14px; padding: 1rem; }

""");
        }
    }

    private static void AppendDialog(StringBuilder sb, ThemeCssInput input)
    {
        if (input.Dialog is { } dialog)
        {
            AppendFrame(sb, ".c-dialog", "dialog.png", dialog, input.Version, "background: none; box-sizing: border-box;");
        }
        else
        {
            sb.Append("""
.c-dialog { background: var(--c-panel); border: 1px solid var(--c-border); border-radius: 12px; }

""");
        }
    }

    private static void AppendRows(StringBuilder sb, ThemeCssInput input)
    {
        if (input.HasRows)
        {
            sb.Append($$"""
.c-row { background: url("/theme/row.png?v={{input.Version}}") 0 0 / 100% 100% no-repeat; }
.c-row.is-selected, .c-row:hover { background-image: url("/theme/row-selected.png?v={{input.Version}}"); }

""");
        }
        else
        {
            sb.Append("""
.c-row { background: rgba(43,28,45,.6); border-radius: 10px; }
.c-row.is-selected, .c-row:hover { background: rgba(123,82,137,.55); }

""");
        }
    }

    private static void AppendButtons(StringBuilder sb, ThemeCssInput input)
    {
        sb.Append("""
.btn.btn-primary { background: rgba(123,82,137,.55); color: var(--c-cream); border: 1px solid var(--c-border-hover); }
.btn.btn-primary:hover, .btn.btn-primary:focus-visible { background: var(--c-accent-hover); }
.btn.btn-primary:active { background: #5E3D6B; }

""");
        if (input.HasButtons)
        {
            // The game brush stroke is irregular, so it is only a hover/pressed accent drawn slightly outside the solid rest-state button.
            sb.Append($$"""
.btn.btn-primary { position: relative; isolation: isolate; }
.btn.btn-primary::after { content: ""; position: absolute; inset: -4px -6px; z-index: -1; pointer-events: none; background: url("/theme/btn-hover.png?v={{input.Version}}") center / 100% 100% no-repeat; opacity: 0; transform: scale(.94, .88); transition: opacity .18s ease, transform .22s cubic-bezier(.2,.7,.2,1); }
.btn.btn-primary:is(:hover, :focus-visible):not(:disabled):not([aria-disabled="true"]):not(.is-busy) { background-color: transparent; border-color: transparent; }
.btn.btn-primary:is(:hover, :focus-visible):not(:disabled):not([aria-disabled="true"]):not(.is-busy)::after { opacity: 1; transform: none; }
.btn.btn-primary:active:not(:disabled)::after { background-image: url("/theme/btn-pressed.png?v={{input.Version}}"); filter: brightness(.9); }
.btn.btn-primary:is(:disabled, [aria-disabled="true"], .is-busy)::after { content: none; }
.btn.btn-primary.btn-sm::after { inset: -3px -4px; }

""");
        }
    }
}
