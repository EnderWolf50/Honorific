namespace Honorific.Gradient;

public enum GradientAnimationStyle {
    Pulse,
    Wave,
    Static,
}

public static class GradientAnimationStyleExtensions {
    public static string GetDisplayName(this GradientAnimationStyle style) => style switch {
        GradientAnimationStyle.Pulse => Loc.T("Pulse"),
        GradientAnimationStyle.Wave => Loc.T("Wave"),
        GradientAnimationStyle.Static => Loc.T("Static"),
        _ => style.ToString(),
    };
}