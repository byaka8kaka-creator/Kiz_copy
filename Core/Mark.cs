using ZXing.Common;
using ZXing.Datamatrix.Encoder;

namespace KizCopy;

public sealed class Mark
{
    public const char GS = '\x1d';
    public string Payload { get; }
    public string Gtin => Payload.Substring(2, 14);
    public string Profile => Payload.Length == 31 ? "КИЗ-30" : "КИЗ-76";

    private Mark(string payload) => Payload = payload;

    public static Mark? Parse(string raw)
    {
        if (raw.Length is < 30 or > 78) return null;
        var s = raw.Replace(GS.ToString(), "");
        if (s.Length is not (30 or 76) || !s.StartsWith("01", StringComparison.Ordinal)
            || s[16..18] != "21" || !s[..19].All(char.IsAsciiDigit)
            || s.Any(c => c is < '!' or > '~')) return null;

        var sum = 0;
        for (int i = 2; i < 16; i++)
            sum += (s[i] - '0') * (i % 2 == 0 ? 3 : 1);
        if (sum % 10 != 0) return null;

        if (s.Length == 30)
        {
            if (s[24..26] != "93") return null;
        }
        else
        {
            if (s[24..26] != "91" || s[30..32] != "92"
                || !s[26..30].All(char.IsAsciiLetterOrDigit)
                || !s[32..75].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '/')
                || s[^1] != '=') return null;
        }

        // A keyboard scanner may omit both separators. Never silently relocate a received GS.
        string payload = s.Length == 30 ? s[..24] + GS + s[24..]
            : s[..24] + GS + s[24..30] + GS + s[30..];
        return raw == s || raw == payload ? new Mark(payload) : null;
    }

    public BitMatrix Encode()
    {
        // ECC200 ASCII mode only. Each pair of digits fits into one codeword.
        const char fnc1 = (char)232;
        var words = new System.Text.StringBuilder().Append(fnc1);
        for (int i = 0; i < Payload.Length; i++)
        {
            char c = Payload[i];
            if (c == GS) words.Append(fnc1);
            else if (char.IsAsciiDigit(c) && i + 1 < Payload.Length && char.IsAsciiDigit(Payload[i+1]))
                words.Append((char)(130 + 10 * (c - '0') + Payload[++i] - '0'));
            else words.Append((char)(c + 1));
        }

        // Supported profiles always fit in a single Reed-Solomon block (<=36x36).
        var info = SymbolInfo.lookup(words.Length, SymbolShapeHint.FORCE_SQUARE);
        int capacity = info.getDataLengthForInterleavedBlock(1);
        if (words.Length < capacity) words.Append((char)129);
        while (words.Length < capacity)
        {
            int pad = 130 + (149 * (words.Length + 1)) % 253;
            words.Append((char)(pad > 254 ? pad - 254 : pad));
        }

        var ecc = ErrorCorrection.encodeECC200(words.ToString(), info);
        var data = new DefaultPlacement(ecc, info.getSymbolDataWidth(), info.getSymbolDataHeight());
        data.place();
        var matrix = Frame(data, info);
        var check = new ZXing.Datamatrix.Internal.Decoder().decode((BitMatrix)matrix.Clone());
        if (check?.Text != GS + Payload || check.RawBytes[0] != fnc1)
            throw new InvalidOperationException("Не удалось подтвердить данные GS1 Data Matrix.");
        return matrix;
    }

    // Add solid left/bottom and alternating top/right borders around each data region.
    static BitMatrix Frame(DefaultPlacement data, SymbolInfo info)
    {
        int side = info.getSymbolWidth();
        int region = info.matrixWidth + 2;
        var matrix = new BitMatrix(side);
        for (int y = 0; y < side; y++)
        for (int x = 0; x < side; x++)
        {
            int col = x % region, row = y % region;
            matrix[x,y] = row == 0 ? col % 2 == 0 :
                row == region - 1 || col == 0 ? true :
                col == region - 1 ? row % 2 == 1 :
                data.getBit(x - 1 - 2 * (x / region), y - 1 - 2 * (y / region));
        }
        return matrix;
    }
}
