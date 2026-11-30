namespace Quasar.Ui.Components;

/// <summary>
/// Compares a number a control was given with the one it kept, so the control rebuilds its texts and keys only when the
/// number really changed. The comparison is exact, bit for bit, because a tolerance would keep a text for a number the
/// control no longer holds.
/// </summary>
internal static class QuasarNumbers
{
    /// <summary>True when the two numbers are the same, bit for bit.</summary>
    internal static bool Same(double left, double right) =>
        BitConverter.DoubleToInt64Bits(left) == BitConverter.DoubleToInt64Bits(right);

    /// <summary>True when both numbers are absent, or both are the same number, bit for bit.</summary>
    internal static bool Same(double? left, double? right) =>
        left.HasValue ? right.HasValue && Same(left.Value, right.Value) : !right.HasValue;
}
