// ─────────────────────────────────────────────────────────────────────────────
//  BspHud - on-screen text and fades for the map's messages
//
//  The importer gives an imported map's scene three UI elements: HL_Message
//  (centred text: game_text, env_message, pickups), HL_Fade (a full-screen
//  panel: env_fade, damage flashes) and HL_Crosshair. This drives them; a
//  scene without them just logs the messages.
// ─────────────────────────────────────────────────────────────────────────────
using System;
using System.Globalization;
using Elintria;

public static class BspHud
{
    const string MessageEl = "HL_Message", FadeEl = "HL_Fade";
    static float s_hideAt = -1f;
    static Color s_fade;
    static float s_fadeStart, s_fadeTime, s_fadeHold;
    static bool s_fadeIn, s_fading;
    static float s_lastTick = -1f;

    public static void Show(string text, float seconds)
    {
        if (string.IsNullOrEmpty(text)) return;
        UIRuntime.SetText(MessageEl, text.Replace("\\n", "\n"));
        UIRuntime.SetVisible(MessageEl, true);
        s_hideAt = Time.time + Math.Max(0.5f, seconds);
    }

    /// <summary>env_fade: to |color| over |duration|, held |hold| seconds;
    /// |fadeIn| goes from it to clear instead.</summary>
    public static void Fade(Color color, float duration, float hold, bool fadeIn)
    {
        s_fade = color;
        s_fadeStart = Time.time;
        s_fadeTime = Math.Max(0.01f, duration);
        s_fadeHold = Math.Max(0f, hold);
        s_fadeIn = fadeIn;
        s_fading = true;
        UIRuntime.SetVisible(FadeEl, true);
    }

    /// <summary>A short flash (damage).</summary>
    public static void Flash(Color color) => Fade(color, 0.3f, 0f, true);

    static string C(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>BspWorld calls this every frame.</summary>
    public static void Tick()
    {
        float now = Time.time;
        if (now == s_lastTick) return;
        s_lastTick = now;
        if (s_hideAt > 0f && now >= s_hideAt)
        {
            UIRuntime.SetVisible(MessageEl, false);
            s_hideAt = -1f;
        }
        if (!s_fading) return;
        float t = (now - s_fadeStart) / s_fadeTime;
        float a = s_fadeIn ? 1f - Mathf.Clamp01(t) : Mathf.Clamp01(t);
        UIRuntime.SetProp(FadeEl, "color", C(s_fade.r) + "," + C(s_fade.g) + "," + C(s_fade.b) + "," + C(s_fade.a * a));
        if (s_fadeIn)
        {
            if (t >= 1f) { s_fading = false; UIRuntime.SetVisible(FadeEl, false); }
        }
        else if (s_fadeHold > 0f && now - s_fadeStart >= s_fadeTime + s_fadeHold)
        {
            // Faded out and held: come back.
            s_fadeIn = true;
            s_fadeStart = now;
        }
    }
}
