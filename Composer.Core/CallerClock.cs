// PZA's Composer. Author: PZA. Licence: GPLv3 or later.
namespace PZA.Composer;

/// <summary>
/// Whose clock counts (docs/maths.md "Whose clock", checked in tools/euler/clock_check.py): always the game's. A mod may keep a clock of its
/// own (PZA's Supply Lines counts from 0 when its world is made), so the hour it calls "now" is only used to read its other hours: the
/// window moves by the difference between the clocks, the game's hour decides, and RetryAt goes back in the caller's hours.
/// </summary>
public static class CallerClock
{
    /// <summary>Clocks this close are the same clock: a world that steps once an hour lags by less than this.</summary>
    public const double SameHours = 1;

    /// <summary>What to add to the caller's hours to get the game's (0 for the same clock, or when the caller's is not a number).</summary>
    public static double Offset(double game, double caller)
    {
        double d = game - caller;
        return double.IsFinite(d) && Math.Abs(d) > SameHours ? d : 0;
    }

    public static Beat ToGame(Beat b, double offset) => offset == 0 ? b : b with { Earliest = b.Earliest + offset, Latest = b.Latest + offset };

    public static Verdict ToCaller(Verdict v, double offset) => offset == 0 ? v : v with { RetryAt = v.RetryAt - offset };
}
