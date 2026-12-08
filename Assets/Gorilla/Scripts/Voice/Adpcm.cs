/// <summary>
/// Squeezes voice to a quarter of its size (IMA ADPCM: 4 bits a sample instead of 16) and back. Each 20 ms piece
/// starts with the coder's state, so a lost piece never garbles the ones after it.
/// </summary>
public static class Adpcm
{
    static readonly int[] IndexTable = { -1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8 };
    static readonly int[] StepTable =
    {
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97,
        107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796,
        876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871,
        5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623,
        27086, 29794, 32767,
    };

    public const int Header = 3;

    /// <summary>Bytes needed for this many samples.</summary>
    public static int Size(int samples) => Header + (samples + 1) / 2;

    /// <summary>Encodes samples (-1..1) into dst at offset. The state carries on between pieces; returns bytes written.</summary>
    public static int Encode(float[] pcm, int count, byte[] dst, int offset, ref int pred, ref int index)
    {
        dst[offset] = (byte)(pred & 0xFF);
        dst[offset + 1] = (byte)((pred >> 8) & 0xFF);
        dst[offset + 2] = (byte)index;
        int o = offset + Header;
        for (int i = 0; i < count; i++)
        {
            int s = (int)(System.Math.Max(-1f, System.Math.Min(1f, pcm[i])) * 32767f);
            int step = StepTable[index];
            int diff = s - pred;
            int code = 0;
            if (diff < 0) { code = 8; diff = -diff; }
            int delta = step >> 3;
            if (diff >= step) { code |= 4; diff -= step; delta += step; }
            step >>= 1;
            if (diff >= step) { code |= 2; diff -= step; delta += step; }
            step >>= 1;
            if (diff >= step) { code |= 1; delta += step; }
            pred += (code & 8) != 0 ? -delta : delta;
            if (pred > 32767) pred = 32767; else if (pred < -32768) pred = -32768;
            index += IndexTable[code];
            if (index < 0) index = 0; else if (index > 88) index = 88;
            if ((i & 1) == 0) dst[o] = (byte)code;
            else dst[o++] |= (byte)(code << 4);
        }
        if ((count & 1) == 1) o++;
        return o - offset;
    }

    /// <summary>Decodes one piece (from its own header) into pcm (-1..1); returns samples written.</summary>
    public static int Decode(byte[] src, int offset, int length, float[] pcm, int samples)
    {
        if (length < Header) return 0;
        int pred = (short)(src[offset] | (src[offset + 1] << 8));
        int index = src[offset + 2];
        if (index > 88) index = 88;
        int n = System.Math.Min(samples, (length - Header) * 2);
        int o = offset + Header;
        for (int i = 0; i < n; i++)
        {
            int code = (i & 1) == 0 ? src[o] & 0x0F : (src[o++] >> 4) & 0x0F;
            int step = StepTable[index];
            int delta = step >> 3;
            if ((code & 4) != 0) delta += step;
            if ((code & 2) != 0) delta += step >> 1;
            if ((code & 1) != 0) delta += step >> 2;
            pred += (code & 8) != 0 ? -delta : delta;
            if (pred > 32767) pred = 32767; else if (pred < -32768) pred = -32768;
            index += IndexTable[code];
            if (index < 0) index = 0; else if (index > 88) index = 88;
            pcm[i] = pred / 32768f;
        }
        return n;
    }
}
