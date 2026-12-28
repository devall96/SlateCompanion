using System.Text.Json;

namespace SlateCompanion.UI;

/// <summary>Chinese presentation only. Never translate a save flag, identifier or path.</summary>
public static class L10n
{
    static bool? chinese;
    public static bool Chinese
    {
        get
        {
            chinese ??= !Program.Args.Contains("--english-ui") && (App.Progress?.Settings.UiLanguage ?? "en") != "en";
            return chinese.Value;
        }
    }
    static readonly Lazy<Dictionary<string, string>> Strings = new(() =>
    {
        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "ui-zh-CN.json"))) ?? [];
            return new Dictionary<string, string>(data, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { return new(StringComparer.OrdinalIgnoreCase); }
    });

    public static string T(string value)
    {
        if (!Chinese || string.IsNullOrEmpty(value)) return value;
        if (Strings.Value.TryGetValue(value, out var s)) return s;
        if (Look.Game == "longshot" && !Program.Demo && App.Longshot is { } ls)
        {
            var name = ls.GameMaps.ChineseName(ls.Settings.InstallFolder, value);
            if (name != value) return name;
        }
        // Translate presentation-only compositions without touching their internal IDs.
        if (value.StartsWith("• ", StringComparison.Ordinal)) return "• " + T(value[2..]);
        foreach (var (prefix, translated) in new (string, string)[]
        {
            ("Version ", "版本 "), ("Game files: ", "游戏文件："), ("Not connected: ", "未连接："), ("Save unreadable: ", "无法读取存档："),
            ("Drops: ", "掉落物："), ("Found in: ", "常见地点："), ("Where: ", "获取地点："),
            ("Cooking effect: ", "料理效果："), ("Treasure chests: ", "宝箱："), ("Korok seed ", "克洛格的果实 "),
            ("A crash report was saved: ", "崩溃报告已保存："), ("Couldn't check: ", "检查失败："), ("Update failed: ", "更新失败："),
        }) if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return translated + value[prefix.Length..];
        // BotW's names only on the BotW screens (never for TOTK or Ocarina)
        if (Look.Game == "botw" && App.MapBuilder != null) return Assets.OfficialName(value);
        return value;
    }

    public static string KorokTitle(string id, string? kind) => Chinese
        ? $"克洛格 {id} — {T(kind ?? "seed")}"
        : $"Korok {id} — {kind ?? "seed"}";

    public static string Joined(IEnumerable<string?> parts) => string.Join(" · ", parts.Where(s => !string.IsNullOrEmpty(s)).Select(s => T(s!)));

    public static bool Matches(string? value, string normalizedQuery) =>
        Ui.Norm(value).Contains(normalizedQuery) || Ui.Norm(T(value ?? "")).Contains(normalizedQuery);
}
