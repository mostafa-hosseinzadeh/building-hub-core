namespace BuildingHub.Infrastructure.Statements;

/// <summary>
/// Splits one line of text into directional runs in visual (left-to-right) order: a reduced form of the Unicode
/// bidirectional algorithm (UAX #9) that covers statement text: Persian and Latin words, numbers with separators,
/// and neutral punctuation, without explicit embedding controls. HarfBuzz shapes each run in its own direction.
/// </summary>
internal static class BidiLine
{
    internal enum CharClass
    {
        Right,
        Left,
        Number,
        NumberSeparator,
        Neutral,
    }

    internal readonly record struct Run(string Text, bool RightToLeft);

    public static IReadOnlyList<Run> VisualRuns(string text, bool paragraphRightToLeft)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length == 0)
        {
            return [];
        }

        var classes = text.Select(Classify).ToArray();
        ResolveNumberSeparators(classes);
        ResolveNumbersAfterLeft(classes, paragraphRightToLeft);
        var levels = ResolveLevels(classes, paragraphRightToLeft);
        return Reorder(text, levels);
    }

    internal static CharClass Classify(char c) => c switch
    {
        >= '0' and <= '9' => CharClass.Number,
        >= '٠' and <= '٩' => CharClass.Number,
        >= '۰' and <= '۹' => CharClass.Number,
        ',' or '.' or '/' or ':' or '-' or '٫' or '٬' or '،' => CharClass.NumberSeparator,
        >= '֐' and <= 'ࣿ' => CharClass.Right,
        >= 'יִ' and <= '﷿' => CharClass.Right,
        >= 'ﹰ' and <= '﻿' => CharClass.Right,
        '‏' => CharClass.Right,
        '‎' => CharClass.Left,
        _ when char.IsLetter(c) => CharClass.Left,
        _ => CharClass.Neutral,
    };

    // W4: a single separator between two numbers belongs to the number (1,250,000 · 1404/01/15).
    private static void ResolveNumberSeparators(CharClass[] classes)
    {
        for (var i = 1; i < classes.Length - 1; i++)
        {
            if (classes[i] == CharClass.NumberSeparator && classes[i - 1] == CharClass.Number && classes[i + 1] == CharClass.Number)
            {
                classes[i] = CharClass.Number;
            }
        }

        for (var i = 0; i < classes.Length; i++)
        {
            if (classes[i] == CharClass.NumberSeparator)
            {
                classes[i] = CharClass.Neutral;
            }
        }
    }

    // W7: a number whose previous strong character (or the paragraph start) is left-to-right becomes left-to-right.
    private static void ResolveNumbersAfterLeft(CharClass[] classes, bool paragraphRightToLeft)
    {
        var lastStrongIsLeft = !paragraphRightToLeft;
        for (var i = 0; i < classes.Length; i++)
        {
            switch (classes[i])
            {
                case CharClass.Left:
                    lastStrongIsLeft = true;
                    break;
                case CharClass.Right:
                    lastStrongIsLeft = false;
                    break;
                case CharClass.Number when lastStrongIsLeft:
                    classes[i] = CharClass.Left;
                    break;
                default:
                    break;
            }
        }
    }

    // N1, N2, I1, I2: neutrals between characters of the same direction take it, other neutrals take the paragraph
    // direction (numbers count as right-to-left here); then embedding levels.
    private static int[] ResolveLevels(CharClass[] classes, bool paragraphRightToLeft)
    {
        var paragraphLevel = paragraphRightToLeft ? 1 : 0;
        var resolved = (CharClass[])classes.Clone();
        for (var i = 0; i < resolved.Length;)
        {
            if (resolved[i] != CharClass.Neutral)
            {
                i++;
                continue;
            }

            var end = i;
            while (end < resolved.Length && resolved[end] == CharClass.Neutral)
            {
                end++;
            }

            var before = i == 0 ? Paragraph(paragraphRightToLeft) : AsStrong(resolved[i - 1]);
            var after = end == resolved.Length ? Paragraph(paragraphRightToLeft) : AsStrong(resolved[end]);
            var direction = before == after ? before : Paragraph(paragraphRightToLeft);
            for (var j = i; j < end; j++)
            {
                resolved[j] = direction;
            }

            i = end;
        }

        var levels = new int[resolved.Length];
        for (var i = 0; i < resolved.Length; i++)
        {
            levels[i] = (paragraphLevel, resolved[i]) switch
            {
                (0, CharClass.Right) => 1,
                (0, CharClass.Number) => 2,
                (1, CharClass.Left) or (1, CharClass.Number) => 2,
                _ => paragraphLevel,
            };
        }

        return levels;
    }

    private static CharClass Paragraph(bool rightToLeft) => rightToLeft ? CharClass.Right : CharClass.Left;

    private static CharClass AsStrong(CharClass c) => c == CharClass.Number ? CharClass.Right : c;

    // L2: from the highest level down to the lowest odd level, reverse every sequence at that level or higher.
    // Characters inside a run stay in logical order; HarfBuzz orders the glyphs of right-to-left runs.
    private static List<Run> Reorder(string text, int[] levels)
    {
        var runs = new List<(string Text, int Level)>();
        var start = 0;
        for (var i = 1; i <= text.Length; i++)
        {
            if (i == text.Length || levels[i] != levels[start])
            {
                runs.Add((text[start..i], levels[start]));
                start = i;
            }
        }

        var highest = runs.Max(r => r.Level);
        var lowestOdd = runs.Where(r => r.Level % 2 == 1).Select(r => r.Level).DefaultIfEmpty(highest + 1).Min();
        for (var level = highest; level >= lowestOdd; level--)
        {
            for (var i = 0; i < runs.Count;)
            {
                if (runs[i].Level < level)
                {
                    i++;
                    continue;
                }

                var end = i;
                while (end < runs.Count && runs[end].Level >= level)
                {
                    end++;
                }

                runs.Reverse(i, end - i);
                i = end;
            }
        }

        return [.. runs.Select(r => new Run(r.Text, r.Level % 2 == 1))];
    }
}
