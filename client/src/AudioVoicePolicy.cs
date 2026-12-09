using System;
using System.Collections.Generic;

namespace Hanul.Client;

/// <summary>Presentation-only sound throttling and round-robin voice selection.</summary>
internal static class AudioVoicePolicy
{
    internal const string ClickGroup = "interface:click";
    internal static bool IsClickClip(string name) => name.StartsWith("click_", StringComparison.Ordinal);
    internal static int ClickGap(int requestedMs) => Math.Max(180, requestedMs);
    internal static float ClickVolume(float requestedDb) => Math.Min(-20f, requestedDb);

    // The four CC0 walking clips are also used for travel and gathering feedback.
    internal static bool IsFootstepFamily(string prefix) => string.Equals(prefix, "footstep0", StringComparison.Ordinal);
    internal static int FootstepGap(int requestedMs) => Math.Max(180, requestedMs);
    internal static float FootstepVolume(float requestedDb) => Math.Min(-28f, requestedDb);

    internal const string FootstepGroup = "one:footstep0";

    // Refused actions and invalid menu choices should be audible without drowning out other sounds.
    internal const string RefusalGroup = "interface:error";

    // Successful actions should remain distinct from routine clicks without interrupting other feedback.
    internal const string SuccessGroup = "interface:confirmation";

    // Named page turns and random campaign notices use the same three book clips.
    internal const string PageTurnGroup = "one:bookFlip";

    // Opening and closing panels is routine navigation, not a page turn or a battle cue.
    internal const string BookTransitionGroup = "one:bookTransition";

    /// <summary>Named and random interface, walking and book clips share their respective quiet policies.</summary>
    internal static (float VolumeDb, int GapMs, bool MayInterrupt, string? Group) ForClip(
        string name, float volumeDb, int gapMs, bool mayInterrupt, string? group)
    {
        if (name.StartsWith("click_", StringComparison.Ordinal))
        {
            return (ClickVolume(volumeDb), ClickGap(gapMs), false, ClickGroup);
        }

        if (name is "confirmation_001" or "confirmation_002")
        {
            return (Math.Min(-18f, volumeDb), Math.Max(240, gapMs), false, SuccessGroup);
        }

        if (name.StartsWith("error_", StringComparison.Ordinal))
        {
            return (Math.Min(-18f, volumeDb), Math.Max(300, gapMs), false, RefusalGroup);
        }

        if (name is "bookOpen" or "bookClose")
        {
            return (Math.Min(-20f, volumeDb), Math.Max(180, gapMs), false, BookTransitionGroup);
        }

        if (name is "bookFlip1" or "bookFlip2" or "bookFlip3")
        {
            return (Math.Min(-20f, volumeDb), Math.Max(240, gapMs), false, PageTurnGroup);
        }

        return name is "footstep00" or "footstep01" or "footstep02" or "footstep03"
            ? (FootstepVolume(volumeDb), FootstepGap(gapMs), false, FootstepGroup)
            : (volumeDb, gapMs, mayInterrupt, group);
    }

    /// <summary>Respect both the clip's own cooldown and the optional variation-family cooldown.</summary>
    internal static bool CanPlay(IReadOnlyDictionary<string, ulong> played, string name, string? group, ulong now, int gapMs)
    {
        if (gapMs <= 0)
        {
            return true;
        }

        return Ready(name) && (group is null || Ready(group));

        bool Ready(string key) => !played.TryGetValue(key, out ulong last) || now - last >= (ulong)gapMs;
    }

    /// <summary>Only call after a voice has been selected; dropped requests must not prolong the cooldown.</summary>
    internal static void RecordPlayed(IDictionary<string, ulong> played, string name, string? group, ulong now)
    {
        played[name] = now;
        if (group is not null)
        {
            played[group] = now;
        }
    }

    internal enum VoiceState : byte
    {
        Unavailable,
        Free,
        Busy,
    }

    /// <summary>Prefer a free voice; only interrupt a busy voice when the caller permits it.</summary>
    internal static int Select(int next, ReadOnlySpan<VoiceState> voices, bool mayInterrupt)
    {
        int fallback = -1;
        for (int offset = 0; offset < voices.Length; offset++)
        {
            int index = (next + offset) % voices.Length;
            if (voices[index] == VoiceState.Free)
            {
                return index;
            }

            if (mayInterrupt && fallback < 0 && voices[index] == VoiceState.Busy)
            {
                fallback = index;
            }
        }

        return fallback;
    }
}
