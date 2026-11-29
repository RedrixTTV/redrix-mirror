using System.Text.Json;
using System.Text.Json.Serialization;

namespace RedrixMirror;

/// <summary>
/// App level (app_settings.json) - deliberately SEPARATE from mirror_config.json, which holds
/// the render parameters and is reloaded live. This file holds what only matters at launch,
/// plus the remembered window state. Unknown keys are ignored, so the agent_* keys left behind
/// by an older install do no harm.
/// </summary>
public sealed class AppSettings
{
    // Start mirroring automatically when the app launches (otherwise it just idles in the tray).
    [JsonPropertyName("autostart_mirror")] public bool AutostartMirror { get; set; } = false;

    // -- Remembered UI state ----------------------------------------------
    // Which Settings page was open last, and where the window was. Saved when the window closes,
    // so reopening it lands exactly where it was left rather than back on the first page.
    [JsonPropertyName("ui_page")]   public int UiPage { get; set; } = 0;
    [JsonPropertyName("ui_x")]      public int UiX { get; set; } = -1;      // -1 = centre on screen
    [JsonPropertyName("ui_y")]      public int UiY { get; set; } = -1;
    [JsonPropertyName("ui_width")]  public int UiWidth { get; set; } = 0;   // 0 = default size
    [JsonPropertyName("ui_height")] public int UiHeight { get; set; } = 0;

    private static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
    private static readonly JsonSerializerOptions WriteOpts = new() { WriteIndented = true };

    public static AppSettings Load(string path)
    {
        try { return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), ReadOpts) ?? new AppSettings(); }
        catch { return new AppSettings(); }
    }

    public void Save(string path)
    {
        try { MirrorConfig.WriteAtomically(path, JsonSerializer.Serialize(this, WriteOpts)); } catch { }
    }
}
