namespace KeyBoxer.Services;

public enum MoodEmojiStage
{
    Idle,
    Relaxed,
    Focused,
    Steaming,
    Angry,
    Furious
}

public readonly record struct MoodEmojiState(
    MoodEmojiStage Stage,
    string Emoji,
    string AccentHex,
    double ShakeAmplitude,
    double ShakeFrequencyHz);

public static class MoodEmojiResolver
{
    public const int RelaxedThreshold = 60;
    public const int FocusedThreshold = 140;
    public const int SteamingThreshold = 220;
    public const int AngryThreshold = 300;
    public const int FuriousThreshold = 400;

    public static readonly MoodEmojiState IdleState = new(MoodEmojiStage.Idle, "😴", "#94A3B8", 0.0, 0.0);
    public static readonly MoodEmojiState RelaxedState = new(MoodEmojiStage.Relaxed, "😌", "#34D399", 0.0, 0.0);
    public static readonly MoodEmojiState FocusedState = new(MoodEmojiStage.Focused, "🤨", "#38BDF8", 0.0, 0.0);
    public static readonly MoodEmojiState SteamingState = new(MoodEmojiStage.Steaming, "😤", "#FBBF24", 0.45, 16.0);
    public static readonly MoodEmojiState AngryState = new(MoodEmojiStage.Angry, "😡", "#FB923C", 1.10, 24.0);
    public static readonly MoodEmojiState FuriousState = new(MoodEmojiStage.Furious, "🤬", "#F43F5E", 1.85, 34.0);

    public static MoodEmojiState Resolve(int apm)
    {
        if (apm < RelaxedThreshold)
        {
            return IdleState;
        }

        if (apm < FocusedThreshold)
        {
            return RelaxedState;
        }

        if (apm < SteamingThreshold)
        {
            return FocusedState;
        }

        if (apm < AngryThreshold)
        {
            return SteamingState;
        }

        if (apm < FuriousThreshold)
        {
            return AngryState;
        }

        return FuriousState;
    }
}
