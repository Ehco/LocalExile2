namespace GameServer.Core.World;

/// <summary>
/// The client's TinyMT32 random generator (Steam build 26744644), with the MSVC uniform distributions it draws through.
/// Spark's sparks (and the projectile spawn's other random choices) seed one from data the server knows, so the server
/// can draw the same numbers (<see cref="Poe2SparkPath"/>).
/// <list type="bullet">
/// <item>Seeding: tinymt32_init_by_array (0x1415deb00), mat1 0x8f7011ee, mat2 0xfc78ff1f, tmat 0x3793fdff. The client
/// folds the first step for a 4-word key into the constants 0x40336052, 0xcfa3723c, 0x3cac5f71 (verified by
/// <c>Poe2TinyMtTests</c>), then runs 7 mixing rounds, 4 final rounds and 8 state steps; no period
/// certification.</item>
/// <item>A step (0x1404eec40, inlined in every caller): the client's variant shifts the fourth word left and the mixed word
/// right, the reverse of the reference tinymt32_next_state; the output is the reference temper.</item>
/// <item><see cref="Below"/>: MSVC's _Rng_from_urng over a 32-bit engine (0x1404eec00): one draw, rejected only when it
/// falls in the last incomplete block. <see cref="Range"/>: uniform_int_distribution (0x1404ff0d0).
/// <see cref="Uniform"/>: the client's float distribution (0x1404fd600 builds it, 0x1404fe230 samples it): an integer
/// k in [0, trunc(max − min + 1) × 1000], then k / that × (max − min) + min, in single precision.</item>
/// </list>
/// </summary>
public sealed class Poe2TinyMt
{
    public const uint Mat1 = 0x8f7011ee, Mat2 = 0xfc78ff1f, TMat = 0x3793fdff;

    private readonly uint[] _s = new uint[4];

    /// <summary>The state words (tests).</summary>
    public IReadOnlyList<uint> State => _s;

    /// <summary>Seeds from a key (tinymt32_init_by_array, 0x1415deb00).</summary>
    public Poe2TinyMt(params uint[] key)
    {
        var st = _s;
        SeedPrefix(key.Length).CopyTo(st, 0);
        int count = Math.Max(key.Length + 1, 8) - 1;
        uint r;
        int i = 1, j = 0;
        for (; j < count && j < key.Length; j++)
        {
            r = Ini1(st[i % 4] ^ st[(i + 1) % 4] ^ st[(i + 3) % 4]);
            st[(i + 1) % 4] += r;
            r += key[j] + (uint)i;
            st[(i + 2) % 4] += r;
            st[i % 4] = r;
            i = (i + 1) % 4;
        }
        for (; j < count; j++)
        {
            r = Ini1(st[i % 4] ^ st[(i + 1) % 4] ^ st[(i + 3) % 4]);
            st[(i + 1) % 4] += r;
            r += (uint)i;
            st[(i + 2) % 4] += r;
            st[i % 4] = r;
            i = (i + 1) % 4;
        }
        for (j = 0; j < 4; j++)
        {
            r = Ini2(st[i % 4] + st[(i + 1) % 4] + st[(i + 3) % 4]);
            st[(i + 1) % 4] ^= r;
            r -= (uint)i;
            st[(i + 2) % 4] ^= r;
            st[i % 4] = r;
            i = (i + 1) % 4;
        }
        for (int k = 0; k < 8; k++) Step();
    }

    /// <summary>The state after init_by_array's first step for a key of <paramref name="keyLength"/> words (the client
    /// stores 0x40336052, 0xcfa3723c, 0x3cac5f71, 0x3793fdff for its 4-word keys, 0x1415deb17-0x1415deb35).</summary>
    public static uint[] SeedPrefix(int keyLength)
    {
        uint[] st = [0, Mat1, Mat2, TMat];
        uint r = Ini1(st[0] ^ st[1] ^ st[3]);
        st[1] += r;
        r += (uint)keyLength;
        st[2] += r;
        st[0] = r;
        return st;
    }

    private static uint Ini1(uint x) => (x ^ (x >> 27)) * 0x19660du;
    private static uint Ini2(uint x) => (x ^ (x >> 27)) * 0x5d588b65u;

    private void Step()
    {
        var s = _s;
        uint x = (s[0] & 0x7fffffffu) ^ s[1] ^ s[2];
        uint y3 = s[3] ^ (s[3] << 1);
        uint y = x ^ (x >> 1) ^ y3;
        uint mask = (uint)-(int)(y & 1);
        s[0] = s[1];
        s[1] = s[2] ^ (mask & Mat1);
        s[2] = y3 ^ (y << 10) ^ (mask & Mat2);
        s[3] = y;
    }

    /// <summary>The next 32-bit output (a step, then the temper).</summary>
    public uint Next()
    {
        Step();
        uint t1 = (_s[2] >> 8) + _s[0];
        return t1 ^ _s[3] ^ ((uint)-(int)(t1 & 1) & TMat);
    }

    /// <summary>A uniform integer in [0, n) (n = 0: all 32 bits), as MSVC's _Rng_from_urng (0x1404eec00 / 0x1404eeb30).
    /// n = 1 draws nothing.</summary>
    public uint Below(uint n)
    {
        if (n == 0) return Next();
        uint mask = n - 1;
        while (true)
        {
            uint ret = 0, mx = 0;
            while (mx < mask) { ret = Next(); mx = 0xffffffffu; }
            if (ret / n < mx / n || mx % n == mask) return ret % n;
        }
    }

    /// <summary>A uniform integer in [lo, hi] (uniform_int_distribution, 0x1404ff0d0).</summary>
    public int Range(int lo, int hi)
    {
        uint low = unchecked((uint)lo + 0x80000000u), high = unchecked((uint)hi + 0x80000000u);
        uint span = high - low;
        uint k = Below(span == 0xffffffffu ? 0 : span + 1);
        return unchecked((int)(k + low - 0x80000000u));
    }

    /// <summary>The client's uniform float in [min, max] (0x1404fd600 + 0x1404fe230), in single precision.</summary>
    public float Uniform(float min, float max)
    {
        float width = max - min;
        int steps = unchecked((int)(long)(width + 1f) * 1000);
        uint k = Below(unchecked((uint)steps == 0xffffffffu ? 0 : (uint)steps + 1));
        float f = (float)k;
        f /= (float)(uint)steps;
        f *= width;
        f += min;
        return f;
    }
}
