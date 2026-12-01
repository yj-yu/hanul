using System;

namespace Hanul.Client;

/// <summary>Presentation-only selection of a sound voice, in round-robin order.</summary>
internal static class AudioVoicePolicy
{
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
