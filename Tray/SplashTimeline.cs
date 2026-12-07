namespace InstantReplay.Tray;

internal enum SplashPhase { Intro, Slide, Lock, Hold, Reveal }
internal enum SplashStage { Preloading, SplashIntroduction, LayoutReadiness, WindowExpansion, ProgressiveReveal, ApplicationReady }
internal enum SplashCue { Intro, Swoosh, Lock, Reveal }
internal readonly record struct SplashCuePoint(double Seconds, SplashCue Cue, string File);

internal static class SplashTimeline
{
    internal const double IntroEnd = 0.30, SlideEnd = 1.10, LockEnd = 1.32, RevealTime = 1.34, RevealDuration = 0.60;
    internal const double ExpansionDuration = 0.48, RevealStart = 0.0; // Minimal 20ms post-lock settle; ultra-snappy Clip-Led Stagger
    internal static double FrostedSettleDuration => Math.Min(0.16, RevealDuration * 0.27);
    internal static double RegionTimeScale => RevealDuration / 0.95;

    internal static readonly SplashCuePoint[] Cues =
    [
        new(0.00, SplashCue.Intro, "signature-intro"),
        new(0.28, SplashCue.Swoosh, "signature-swoosh"),
        new(1.10, SplashCue.Lock, "signature-lock")
    ];

    internal static SplashPhase Phase(double seconds) => seconds switch
    {
        < IntroEnd => SplashPhase.Intro,
        < SlideEnd => SplashPhase.Slide,
        < LockEnd => SplashPhase.Lock,
        < RevealTime => SplashPhase.Hold,
        _ => SplashPhase.Reveal
    };

    internal static float ClipOpacity(double seconds)
    {
        if (seconds <= 0) return 0f;
        if (seconds >= 0.24) return 1f;
        var u = seconds / 0.24;
        return (float)(1.0 - Math.Pow(1.0 - u, 3.0));
    }

    internal static float ClipScale(double seconds)
    {
        if (seconds <= 0) return 0.90f;
        if (seconds < 0.26)
        {
            var u = seconds / 0.26;
            var eased = 1.0 - Math.Pow(1.0 - u, 3.0);
            return (float)(0.90 + 0.10 * eased);
        }
        if (seconds > SlideEnd && seconds < LockEnd)
        {
            var u = (seconds - SlideEnd) / (LockEnd - SlideEnd);
            return 1f + (float)(0.045 * Math.Sin(Math.PI * u) * (1.0 - u));
        }
        return 1f;
    }

    internal static float ClipAngle(double seconds)
    {
        if (seconds <= IntroEnd) return 15.0f;
        if (seconds < SlideEnd) return 15.0f + 3.5f * ClipVelocity(seconds);
        if (seconds < LockEnd)
        {
            var u = (seconds - SlideEnd) / (LockEnd - SlideEnd);
            return (float)(15.0 * Math.Pow(1.0 - u, 2.2) * Math.Cos(Math.PI * 1.15 * u));
        }
        return 0f;
    }

    internal static double SlideProgress(double seconds)
    {
        if (seconds <= IntroEnd) return 0.0;
        if (seconds >= SlideEnd) return 1.0;
        var linear = (seconds - IntroEnd) / (SlideEnd - IntroEnd);
        var u = Math.Pow(linear, 0.90);
        return u * u * u * (10.0 + u * (-15.0 + 6.0 * u));
    }

    internal static float ClipX(double seconds)
    {
        if (seconds <= IntroEnd) return SignatureLogoVector.ClipStartX;
        if (seconds < SlideEnd)
            return SignatureLogoVector.ClipStartX + (SignatureLogoVector.ClipEndX - SignatureLogoVector.ClipStartX) * (float)SlideProgress(seconds);
        if (seconds < LockEnd)
        {
            var u = (seconds - SlideEnd) / (LockEnd - SlideEnd);
            var settle = 1.4 * Math.Sin(Math.PI * u) * (1.0 - u);
            return SignatureLogoVector.ClipEndX + (float)settle;
        }
        return SignatureLogoVector.ClipEndX;
    }

    internal static float ClipVelocity(double seconds)
    {
        if (seconds <= IntroEnd || seconds >= SlideEnd) return 0f;
        const double dt = 0.002;
        var t0 = Math.Max(IntroEnd, seconds - dt);
        var t1 = Math.Min(SlideEnd, seconds + dt);
        var dp = SlideProgress(t1) - SlideProgress(t0);
        var speed = t1 > t0 ? dp / (t1 - t0) : 0.0;
        return Math.Clamp((float)(speed / 2.45), 0f, 1f);
    }

    internal static float? RevealMaskRight(double seconds)
    {
        if (seconds <= IntroEnd) return 0f;
        if (seconds >= SlideEnd) return null;
        var x = ClipX(seconds);
        return x >= SignatureLogoVector.WordmarkRight + 3f ? null : x;
    }

    internal static double Expansion(double t)
    {
        var u = Math.Clamp(t, 0, 1);
        return 1.0 - Math.Pow(1.0 - u, 5.0);
    }
}
