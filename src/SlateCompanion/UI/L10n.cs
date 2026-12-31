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
            ("Version ", "版本 "), ("Game files: ", "游戏文件："),
            ("Not connected: ", "未连接："), ("Save unreadable: ", "无法读取存档："), ("Could not read that: ", "无法读取："),
            ("Drops: ", "掉落物："), ("Found in: ", "常见地点："), ("Where: ", "获取地点："), ("Stats: ", "属性："),
            ("Cooking effect: ", "料理效果："), ("Effect: ", "效果："), ("Named in: ", "用于食谱："), ("Treasure chests: ", "宝箱："), ("Korok seed ", "克洛格的果实 "),
            ("A crash report was saved: ", "崩溃报告已保存："), ("Couldn't check: ", "检查失败："), ("Update failed: ", "更新失败："),
            ("The last build failed: ", "上次构建失败："), ("Not built: ", "未构建："),
            ("The cooking pot couldn't be made from your game files: ", "无法从游戏文件生成烹饪锅："),
            ("Longshot didn't start: ", "Longshot 未能启动："), ("Exported to ", "已导出至 "), ("Backed up to ", "已备份至 "), ("Backed up ", "已备份 "),
            ("Zelda Dungeon: ", "Zelda Dungeon："), ("Always: ", "固定使用："),
        }) if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return translated + value[prefix.Length..];
        if (value.StartsWith("Back to ", StringComparison.Ordinal)) return "返回" + T(value[8..]);
        if (value.StartsWith("Chest: ", StringComparison.Ordinal)) return "宝箱：" + T(value[7..]);
        if (value.StartsWith("Dungeon: ", StringComparison.Ordinal)) return "迷宫：" + T(value[9..]);
        if (value.StartsWith("The backup couldn't be made, so nothing was changed. (", StringComparison.Ordinal))
            return "无法创建备份，因此未执行任何修改。（" + value["The backup couldn't be made, so nothing was changed. (".Length..^1] + "）";
        if (value.StartsWith("The slot wasn't changed. (", StringComparison.Ordinal))
            return "存档槽未修改。（" + T(value["The slot wasn't changed. (".Length..^1]) + "）";
        if (value.StartsWith("The slot wasn't deleted. (", StringComparison.Ordinal))
            return "存档槽未删除。（" + T(value["The slot wasn't deleted. (".Length..^1]) + "）";
        if (value.StartsWith("Longshot couldn't build or update the game, or start it. The reason is in its update log (", StringComparison.Ordinal)
            && value.EndsWith(" in the game's folder).", StringComparison.Ordinal))
            return $"Longshot 无法构建、更新或启动游戏。原因已记录在游戏目录的更新日志中（{value["Longshot couldn't build or update the game, or start it. The reason is in its update log (".Length..^" in the game's folder).".Length]}）。";
        if (value.StartsWith("Longshot is running for this profile (process ", StringComparison.Ordinal)
            && value.IndexOf("): close the game first", StringComparison.Ordinal) is int pi and > 0)
            return $"Longshot 正在使用此配置运行（进程 {value["Longshot is running for this profile (process ".Length..pi]}）：请先关闭游戏，以免存档修改被覆盖。";
        if (value.StartsWith("Longshot holds ", StringComparison.Ordinal)
            && value.IndexOf(" in this profile (", StringComparison.Ordinal) is int hi and > 0)
            return $"Longshot 正在占用此配置中的 {value["Longshot holds ".Length..hi]}（游戏或其构建程序正在使用）：请先将其关闭后再试。";
        // BotW's names only on the BotW screens (never for TOTK or Ocarina)
        if (Look.Game == "botw" && App.MapBuilder != null) return Assets.OfficialName(value);
        return value;
    }

    public static string Slot(string? slotName)
    {
        if (string.IsNullOrEmpty(slotName)) return "";
        var raw = slotName.StartsWith("slot_", StringComparison.OrdinalIgnoreCase) ? slotName[5..] : slotName;
        return Chinese ? $"存档槽 {raw}" : (slotName.StartsWith("slot_", StringComparison.Ordinal) ? "Slot " + slotName[5..] : "Slot " + slotName);
    }

    public static string OotSlot(string slotName)
    {
        var en = Longshot.LongshotSlot.LabelOf(slotName);
        if (!Chinese) return en;
        if (en.StartsWith("Master Quest slot ", StringComparison.Ordinal)) return "里时之笛 存档槽 " + en["Master Quest slot ".Length..];
        if (en.StartsWith("Slot ", StringComparison.Ordinal)) return "存档槽 " + en["Slot ".Length..];
        return en;
    }

    public static string KorokTitle(string id, string? kind) => Chinese
        ? $"克洛格 {id} — {T(kind ?? "seed")}"
        : $"Korok {id} — {kind ?? "seed"}";

    public static string Joined(IEnumerable<string?> parts) => string.Join(" · ", parts.Where(s => !string.IsNullOrEmpty(s)).Select(s => T(s!)));

    public static bool Matches(string? value, string normalizedQuery) =>
        Ui.Norm(value).Contains(normalizedQuery) || Ui.Norm(T(value ?? "")).Contains(normalizedQuery);
}
