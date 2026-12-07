using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace SlateCompanion.UI;

/// <summary>
/// The look of the game on screen. Breath of the Wild keeps the Sheikah Slate's cold blue glow on dark slate; Tears of
/// the Kingdom gets an original Zonai look: dark green-grey stone, a teal-green glow and gold accents. Every colour of
/// the app (resources, styles and colours set in code) is written for the Sheikah palette and mapped here, so both
/// games share every screen's layout.
/// </summary>
public static class Look
{
    public static string Game { get; private set; } = "botw";
    /// <summary>The game on screen.</summary>
    public static GameDef Current => Games.Get(Game);

    public static string GameName(string g) => Games.Get(g).Name;
    public static string ShortName(string g) => Games.Get(g).Short;

    /// <summary>A colour of the Sheikah palette in the current game's look.</summary>
    public static Color Map(Color c) => Current.Map(c);
    public static Color Parse(string hex) => Map(Color.Parse(hex));
    public static IBrush Brush(string hex) => new SolidColorBrush(Parse(hex));

    public static Color Zonai(Color c)
    {
        var hsl = c.ToHsl();
        double h = hsl.H, s = hsl.S, l = hsl.L;
        if (s < 0.06) return c;                                   // greys stay
        if (h >= 175 && h <= 230)                                 // the slate's blues
        {
            if (l < 0.24) { h = 78; s = Math.Min(s, 0.55) * 0.42; l *= 0.95; }   // backgrounds, panels, lines: dark mossy stone
            else if (l > 0.8) { h = 52; s = Math.Min(s, 0.6) * 0.5; }           // text: warm ivory
            else if (s < 0.35) { h = 70; s *= 0.7; }                             // muted text: warm grey-green
            else { h = 163; s = Math.Min(1, s * 0.95); l = Math.Min(l, 0.6); }    // glow: Zonai teal-green
        }
        else if (h >= 12 && h < 48) { h = 43; s = Math.Min(1, s) * 0.88; }        // orange: Zonai gold
        else if (h >= 140 && h < 175) { h = 86; s *= 0.85; }                      // done green: leafy lime
        return HslColor.ToRgb(h, s, l, c.A / 255.0);
    }

    // the Sheikah values, kept to switch back
    static readonly Dictionary<object, Color> resourceColors = [];
    static readonly Dictionary<(object owner, object key), object?> originals = [];

    /// <summary>Puts the app in a game's look. The window is rebuilt after this, so new controls take the new values.</summary>
    public static void Apply(string game)
    {
        Game = Games.Get(game).Id;
        Ui.ResetBrushes();
        var app = Application.Current;
        if (app == null) return;
        var brushes = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var key in app.Resources.Keys.ToList())
        {
            var v = app.Resources[key];
            if (v is SolidColorBrush b)
            {
                if (!resourceColors.TryGetValue(b, out var orig)) resourceColors[b] = orig = b.Color;
                b.Color = Map(orig);
                brushes.Add(b);
            }
            else if (v is Color col || originals.ContainsKey((app.Resources, key)))
            {
                if (!originals.TryGetValue((app.Resources, key), out var o)) originals[(app.Resources, key)] = o = v;
                if (o is Color oc) app.Resources[key] = Map(oc);
            }
        }
        foreach (var style in app.Styles) Walk(style, brushes);
    }

    static void Walk(IStyle style, HashSet<object> resourceBrushes)
    {
        if (style is Style st)
            foreach (var setter in st.Setters.OfType<Setter>())
            {
                if (!originals.TryGetValue((setter, "v"), out var orig))
                {
                    if (setter.Value is ISolidColorBrush or Color or BoxShadows && !resourceBrushes.Contains(setter.Value!)) originals[(setter, "v")] = orig = setter.Value;
                    else continue;
                }
                setter.Value = orig switch
                {
                    ISolidColorBrush b => new SolidColorBrush(Map(b.Color), b.Opacity),
                    Color c => Map(c),
                    BoxShadows bs => MapShadows(bs),
                    _ => orig,
                };
            }
        if (style is StyleBase sb) foreach (var child in sb.Children) Walk(child, resourceBrushes);
        if (style is Styles ss) foreach (var child in ss) Walk(child, resourceBrushes);
    }

    static BoxShadows MapShadows(BoxShadows bs)
    {
        var list = new List<BoxShadow>();
        foreach (var x in bs) list.Add(x with { Color = Map(x.Color) });
        return list.Count == 0 ? bs : new BoxShadows(list[0], list.Skip(1).ToArray());
    }
}
