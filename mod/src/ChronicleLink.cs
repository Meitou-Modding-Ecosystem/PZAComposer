// PZA's Composer for Meitou: optional reflection link to PZA's Chronicle (pza.chronicle). Author: PZA. Licence: GPLv3 or later.
// Records fired story beats to ChronicleApi and fetches display-only historical callback hints without affecting Composer's hashed state.
// The row says only that a story reached the player. Chronicle reads Dustlife's and Supply Lines' events itself, and counts sieges, falls,
// famines and raids by their kind, so a row with the beat's own kind counted the same siege twice (until 0.2.2).
using System.Reflection;

namespace PZA.Composer.Meitou;

internal sealed class ChronicleLink
{
    /// <summary>A kind none of Chronicle's counts look for.</summary>
    public const string RowKind = "composer.beat";

    private Type? _api;
    private PropertyInfo? _active;
    private MethodInfo? _recordEvent;
    private MethodInfo? _historicalContext;
    private bool _probed;

    public string OnBeatShown(Beat beat, double now, bool isPeak)
    {
        if (!EnsureBound()) return string.Empty;
        try
        {
            if (_active?.GetValue(null) is not true) return string.Empty;

            string callback = string.Empty;
            if (_historicalContext != null && !string.IsNullOrWhiteSpace(beat.Place))
            {
                if (_historicalContext.Invoke(null, [beat.Place, null, beat.Kind]) is IReadOnlyDictionary<string, object> ctx
                    && ctx.TryGetValue("CallbackHint", out var hintObj))
                {
                    callback = hintObj?.ToString() ?? string.Empty;
                }
            }

            if (_recordEvent != null)
            {
                string text = $"{(isPeak ? "Peak" : "Story")}: {(callback.Length > 0 ? callback : beat.Kind)}";
                // no factions: a beat names none. The place's name only when it is one; a node key is not for reading
                _recordEvent.Invoke(null, [
                    "composer", RowKind, beat.Place, beat.Place.Contains(':') ? "" : beat.Place, "", "",
                    now, 1, text, null, $"{beat.Source}:{beat.Id}"
                ]);
            }

            return callback;
        }
        catch
        {
            return string.Empty;
        }
    }

    private bool EnsureBound()
    {
        if (_probed && _api != null) return true;
        _probed = true;
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = asm.GetType("PZA.Chronicle.Meitou.ChronicleApi", throwOnError: false);
            if (t == null) continue;
            _api = t;
            _active = t.GetProperty("Active", BindingFlags.Public | BindingFlags.Static);
            // by their exact parameters: another overload later must not make the lookup throw
            Type s = typeof(string);
            _recordEvent = t.GetMethod("RecordEvent", BindingFlags.Public | BindingFlags.Static, [s, s, s, s, s, s, typeof(double), typeof(int), s, s, s]);
            _historicalContext = t.GetMethod("HistoricalContext", BindingFlags.Public | BindingFlags.Static, [s, s, s]);
            return _recordEvent != null || _historicalContext != null;
        }
        return false;
    }
}
