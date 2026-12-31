namespace SingAlong.Mobile.Services;

internal sealed class NaturalStringComparer : IComparer<string>
{
    public static NaturalStringComparer Instance { get; } = new();

    public int Compare(string? left, string? right)
    {
        left ??= string.Empty;
        right ??= string.Empty;
        var leftIndex = 0;
        var rightIndex = 0;

        while (leftIndex < left.Length && rightIndex < right.Length)
        {
            if (char.IsAsciiDigit(left[leftIndex]) && char.IsAsciiDigit(right[rightIndex]))
            {
                var leftEnd = FindDigitEnd(left, leftIndex);
                var rightEnd = FindDigitEnd(right, rightIndex);
                var leftNumberStart = SkipLeadingZeros(left, leftIndex, leftEnd);
                var rightNumberStart = SkipLeadingZeros(right, rightIndex, rightEnd);
                var leftNumberLength = leftEnd - leftNumberStart;
                var rightNumberLength = rightEnd - rightNumberStart;

                var numberLengthResult = leftNumberLength.CompareTo(rightNumberLength);
                if (numberLengthResult != 0)
                    return numberLengthResult;

                var numberResult = string.Compare(left, leftNumberStart, right, rightNumberStart,
                    leftNumberLength, StringComparison.Ordinal);
                if (numberResult != 0)
                    return numberResult;

                var digitLengthResult = (leftEnd - leftIndex).CompareTo(rightEnd - rightIndex);
                if (digitLengthResult != 0)
                    return digitLengthResult;

                leftIndex = leftEnd;
                rightIndex = rightEnd;
                continue;
            }

            var characterResult = char.ToUpperInvariant(left[leftIndex])
                .CompareTo(char.ToUpperInvariant(right[rightIndex]));
            if (characterResult != 0)
                return characterResult;
            leftIndex++;
            rightIndex++;
        }

        return (left.Length - leftIndex).CompareTo(right.Length - rightIndex);
    }

    private static int FindDigitEnd(string value, int start)
    {
        var end = start;
        while (end < value.Length && char.IsAsciiDigit(value[end]))
            end++;
        return end;
    }

    private static int SkipLeadingZeros(string value, int start, int end)
    {
        while (start < end - 1 && value[start] == '0')
            start++;
        return start;
    }
}
