namespace SampleAudition.Core.Browsing;

/// <summary>
/// Case-insensitive comparison that orders embedded numbers by value,
/// so "Kick 2" sorts before "Kick 10" (the way Explorer does).
/// </summary>
public sealed class NaturalStringComparer : IComparer<string?>
{
    public static readonly NaturalStringComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        int i = 0, j = 0;
        int leadingZeroTieBreak = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                int startI = i, startJ = j;
                while (i < x.Length && char.IsAsciiDigit(x[i])) i++;
                while (j < y.Length && char.IsAsciiDigit(y[j])) j++;

                var numX = x.AsSpan(startI, i - startI).TrimStart('0');
                var numY = y.AsSpan(startJ, j - startJ).TrimStart('0');

                // More significant digits means a larger number.
                if (numX.Length != numY.Length) return numX.Length.CompareTo(numY.Length);
                int digits = numX.SequenceCompareTo(numY);
                if (digits != 0) return Math.Sign(digits);
                // Equal values like "01" vs "1": remember which has fewer leading zeros,
                // but only use it if the rest of the names are identical.
                if (leadingZeroTieBreak == 0) leadingZeroTieBreak = (i - startI).CompareTo(j - startJ);
            }
            else
            {
                int c = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
                if (c != 0) return c;
                i++;
                j++;
            }
        }

        int remaining = (x.Length - i).CompareTo(y.Length - j);
        if (remaining != 0) return remaining;
        if (leadingZeroTieBreak != 0) return leadingZeroTieBreak;
        return string.CompareOrdinal(x, y);
    }
}
