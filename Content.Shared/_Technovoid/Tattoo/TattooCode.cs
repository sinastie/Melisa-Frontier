using System.Diagnostics.CodeAnalysis;

namespace Content.Shared._Technovoid.Tattoo;

public static class TattooCode
{
    private const byte Version = 1;
    private const int Head = 3;
    private const int InkBytes = 3;
    private const int FaceHead = 6;
    private const int Nibble = 4;
    private const int Low = 15;
    private const int InkShort = 15;
    private const int BareShort = 14;
    private const int Longest = 256;
    private const int ToneMark = 15;
    private const int StartTone = TattooSheet.Tones - 1;

    public static string Clean(string? text, TattooLimits limits)
    {
        if (string.IsNullOrEmpty(text) || !TryRead(text, limits, out var sheet))
            return string.Empty;
        return Write(sheet);
    }

    public static string Write(TattooSheet sheet)
    {
        var body = new List<byte>();
        var inks = new List<int>();
        for (var i = 0; i < TattooBody.Layers.Length; i++)
        {
            for (var side = 0; side < TattooBody.Sides; side++)
            {
                if (sheet.Faces.TryGetValue((TattooBody.Layers[i], (TattooSide) side), out var face))
                    WriteFace(body, face, sheet.Grid, (byte) i, (byte) side, inks);
            }
        }
        if (inks.Count == 0)
            return string.Empty;

        var bytes = new List<byte> { Version, (byte) sheet.Grid, (byte) inks.Count };
        foreach (var ink in inks)
        {
            var color = sheet.Inks[ink - 1];
            bytes.Add(color.RByte);
            bytes.Add(color.GByte);
            bytes.Add(color.BByte);
        }
        bytes.AddRange(body);
        return Convert.ToBase64String(bytes.ToArray());
    }

    public static bool TryRead(string text, TattooLimits limits, [NotNullWhen(true)] out TattooSheet? sheet)
    {
        sheet = null;
        if (text.Length > limits.Bytes * 4 / 3 + 4)
            return false;
        var bytes = new byte[text.Length];
        if (!Convert.TryFromBase64String(text, bytes, out var length) || length < Head)
            return false;
        if (bytes[0] != Version || bytes[1] != limits.Grid || bytes[2] == 0 || bytes[2] > limits.Inks)
            return false;

        var read = new TattooSheet(limits.Grid);
        var at = Head;
        if (at + bytes[2] * InkBytes > length)
            return false;
        for (var i = 0; i < bytes[2]; i++, at += InkBytes)
            read.Inks.Add(new Color(bytes[at], bytes[at + 1], bytes[at + 2]));

        var cells = 0;
        while (at < length)
        {
            if (!ReadFace(bytes, length, ref at, read, ref cells) || cells > limits.Cells)
                return false;
        }
        if (cells == 0)
            return false;
        sheet = read;
        return true;
    }

    private static bool ReadFace(byte[] bytes, int length, ref int at, TattooSheet sheet, ref int cells)
    {
        if (at + FaceHead > length)
            return false;
        var (layer, side, left, top, width, height) = (bytes[at], bytes[at + 1], bytes[at + 2], bytes[at + 3], bytes[at + 4], bytes[at + 5]);
        at += FaceHead;
        if (layer >= TattooBody.Layers.Length || side >= TattooBody.Sides || width == 0 || height == 0 ||
            left + width > sheet.Grid || top + height > sheet.Grid)
            return false;
        var key = (TattooBody.Layers[layer], (TattooSide) side);
        if (sheet.Faces.ContainsKey(key))
            return false;

        var face = sheet.Face(key.Item1, key.Item2);
        var filled = 0;
        var tone = StartTone;
        while (filled < width * height)
        {
            if (at >= length)
                return false;
            var ink = bytes[at] >> Nibble;
            var low = bytes[at] & Low;
            at++;
            if (ink > sheet.Inks.Count)
                return false;

            var brief = ink == 0 ? BareShort : InkShort;
            var run = low + 1;
            if (low >= brief)
            {
                if (at >= length)
                    return false;
                var next = bytes[at];
                at++;
                if (ink == 0 && low == ToneMark)
                {
                    if (next >= TattooSheet.Tones)
                        return false;
                    tone = next;
                    continue;
                }
                run = brief + 1 + next;
            }
            if (filled + run > width * height)
                return false;
            if (ink == 0)
            {
                filled += run;
                continue;
            }
            var cell = (byte) (ink << TattooSheet.ToneBits | tone);
            for (var end = filled + run; filled < end; filled++)
                face[(top + filled / width) * sheet.Grid + left + filled % width] = cell;
            cells += run;
        }
        return true;
    }

    private static void WriteFace(List<byte> bytes, byte[] face, int grid, byte layer, byte side, List<int> inks)
    {
        int left = grid, top = grid, right = -1, bottom = -1;
        for (var i = 0; i < face.Length; i++)
        {
            if (face[i] == 0)
                continue;
            left = Math.Min(left, i % grid);
            right = Math.Max(right, i % grid);
            top = Math.Min(top, i / grid);
            bottom = Math.Max(bottom, i / grid);
        }
        if (right < 0)
            return;

        var width = right - left + 1;
        var height = bottom - top + 1;
        bytes.AddRange(new[] { layer, side, (byte) left, (byte) top, (byte) width, (byte) height });
        var tone = StartTone;
        for (var i = 0; i < width * height;)
        {
            var cell = At(i);
            var run = 1;
            while (i + run < width * height && At(i + run) == cell)
                run++;
            i += run;
            WriteRun(bytes, cell, run, inks, ref tone);
        }

        byte At(int i) => face[(top + i / width) * grid + left + i % width];
    }

    private static void WriteRun(List<byte> bytes, byte cell, int run, List<int> inks, ref int tone)
    {
        var ink = 0;
        var brief = BareShort;
        if (cell != 0)
        {
            var own = TattooSheet.InkOf(cell);
            if (!inks.Contains(own))
                inks.Add(own);
            ink = inks.IndexOf(own) + 1;
            brief = InkShort;
            var wanted = cell & TattooSheet.Tones - 1;
            if (wanted != tone)
            {
                bytes.Add(ToneMark);
                bytes.Add((byte) wanted);
                tone = wanted;
            }
        }
        while (run > 0)
        {
            var part = Math.Min(run, brief + Longest);
            if (part <= brief)
            {
                bytes.Add((byte) (ink << Nibble | part - 1));
            }
            else
            {
                bytes.Add((byte) (ink << Nibble | brief));
                bytes.Add((byte) (part - brief - 1));
            }
            run -= part;
        }
    }
}
