namespace GameServer.Core.World;

/// <summary>
/// The PoE2 client's test of whether an action that names a target is in range, or must first walk into range (Steam
/// build 26744644; PORTING-POE2.md, "The client's walk-in range test"). A monster's 0x1c8 goes through StartAction
/// (0x141e4d4d0) and the Actor's queue (0x141e4ef20): an action whose vtable +0x48 (0x14197b170) says it must approach
/// (every action of an object without the Player component's flag, unless the skill does not pathfind) is moved into the
/// movement slot (Actor +0x240, 0x141e50030) and started with the Pathfinding component's MoveTo (0x141e50b10 →
/// 0x141dd95f0), towards the target object's own cell (the action's +0xd8: target +0x98 +0x444, read every frame). MoveTo
/// first asks this test (0x141dd8ed0); when it holds, the action starts at once (the swing plays in the same frame);
/// otherwise the client walks (Run) and asks again as the object moves, and the swing starts on the first frame it holds.
/// <para>All distances are whole grid cells: d² = (target cell − own cell)², the two objects' Positioned +0x444. The
/// parameters come from the action (0x141986570): the minimum and maximum distance (vtable +0x218, +0x228), each less 1;
/// the target's targeting size (+0x248: target Positioned +0x1fa); a line-of-sight flag (+0x240).</para>
/// </summary>
public static class Poe2ClientReach
{
    /// <summary>A Positioned body (constructor 0x141de5750, the .ot parser 0x141de3a40): object_size (+0x1f8),
    /// secondary_object_size (+0x1f9) and the targeting size (+0x1fa: object_targeting_size when the .ot sets it, else
    /// the larger of the two).</summary>
    public readonly record struct Body(int ObjectSize, int SecondarySize, int TargetingSize)
    {
        /// <summary>The size the range test adds for the mover itself: the larger of object_size and
        /// secondary_object_size (0x141dd9347).</summary>
        public int Size => Math.Max(ObjectSize, SecondarySize);

        /// <summary>A monster: the Monster component writes its MonsterVarieties ObjectSize over the Positioned data's
        /// object_size (0x141da1027, the variety's +0x1c); secondary_object_size is 0 unless its .ot sets one (the data's
        /// default, 0x141dd0ec3), and so the targeting size is the object size.</summary>
        public static Body Monster(int objectSize) => new(objectSize, 0, objectSize);
    }

    /// <summary>The player (Metadata/Characters/Character.ot, Positioned): object_size 0, secondary_object_size 4,
    /// object_targeting_size 3.</summary>
    public static readonly Body Player = new(0, 4, 3);

    /// <summary>The most a distance parameter can be (MoveTo clamps both at 0x400).</summary>
    public const int MaxParameter = 0x400;

    /// <summary>
    /// The maximum distance (cells) of a monster's melee attack, the Melee action's vtable +0x220 (0x141a17520; +0x228
    /// subtracts +0x258, the conditional step distance, 0 for monsters): with melee_swing_not_scaled_by_area_modifiers
    /// (Monster.ot sets it for every monster) the hand's maximum attack distance plus attack_maximum_action_distance_+
    /// (0x141a4b270); then, for an attacker with a Monster component whose target's body is larger than its targeting
    /// size (the player: 4 against 3), at least the attacker's size + the target's body − its targeting size + 2.
    /// </summary>
    /// <param name="maximumAttackDistance">The hand's maximum attack distance (MonsterVarieties MaximumAttackDistance).</param>
    /// <param name="bonus">attack_maximum_action_distance_+ of the skill.</param>
    public static int MeleeMaximumDistance(int maximumAttackDistance, int bonus, Body attacker, Body target)
    {
        int range = maximumAttackDistance + bonus;
        if (target.Size > target.TargetingSize) range = Math.Max(range, attacker.Size + target.Size - target.TargetingSize + 2);
        return range;
    }

    /// <summary>
    /// Whether the client starts the action now (0x141dd8ed0, its branch for a target size of 0 or more, 0x141dd92e0;
    /// the step range of vtable +0x258 is 0). From <paramref name="self"/> to <paramref name="target"/> (whole cells):
    /// <list type="number">
    /// <item>closer than (min − 1 − T)² (when min − 1 is not 0): out of range (too close);</item>
    /// <item>within (T + 1 + A)², the two bodies touching: in range;</item>
    /// <item>beyond (max − 1 + T)²: out of range;</item>
    /// <item>else in range when the cells are the same, when T ≥ max − 1, when the skill needs no line of sight, or when
    /// the terrain line from self to target is clear (0x141d1d4f0); a blocked line still counts when the point where it
    /// is blocked lies within T of the target.</item>
    /// </list>
    /// T is the target's targeting size, A the mover's <see cref="Body.Size"/>.
    /// </summary>
    /// <param name="lineBlockedAt">The first blocked cell of the terrain line from self to target, null when clear; null
    /// to treat the line as clear (the server does not have the client's line test, 0x141d1d4f0).</param>
    public static bool InRange((int X, int Y) self, (int X, int Y) target, int minimumDistance, int maximumDistance,
        Body attacker, Body targetBody, bool needsLineOfSight = true, Func<(int X, int Y), (int X, int Y), (int X, int Y)?>? lineBlockedAt = null)
    {
        int min1 = Math.Min(Math.Max(minimumDistance, 1) - 1, MaxParameter);
        int max1 = Math.Min(Math.Max(maximumDistance, 1) - 1, MaxParameter);
        int t = targetBody.TargetingSize, a = attacker.Size;
        long dx = target.X - self.X, dy = target.Y - self.Y, d2 = dx * dx + dy * dy;
        long lo = min1 == 0 ? 0 : (long)(min1 - t) * (min1 - t);
        if (d2 < lo) return false;
        long touch = t + 1 + a;
        if (d2 <= touch * touch) return true;
        long hi = max1 + t;
        if (d2 > hi * hi) return false;
        if (d2 == 0 || t >= max1 || !needsLineOfSight || lineBlockedAt is null) return true;
        if (lineBlockedAt(self, target) is not { } blocked) return true;
        long bx = target.X - blocked.X, by = target.Y - blocked.Y;
        return bx * bx + by * by <= (long)t * t;
    }

    /// <summary>Whether <see cref="InRange"/> fails only because the mover is closer than the minimum distance allows
    /// (step 1). MoveTo then paths with the same minimum (0x141edeb10; PoE1's goal test was 0 inside [min, max], the
    /// PoE2 one is not traced), a step the server does not walk.</summary>
    public static bool TooClose((int X, int Y) self, (int X, int Y) target, int minimumDistance, Body targetBody)
    {
        int min1 = Math.Min(Math.Max(minimumDistance, 1) - 1, MaxParameter), t = targetBody.TargetingSize;
        long dx = target.X - self.X, dy = target.Y - self.Y;
        return min1 != 0 && dx * dx + dy * dy < (long)(min1 - t) * (min1 - t);
    }

    /// <summary>The farthest whole-cell distance (centre to centre) at which <see cref="InRange"/> holds on a clear line:
    /// the larger of max − 1 + T and A + T + 1.</summary>
    public static int Reach(int maximumDistance, Body attacker, Body target) =>
        Math.Max(Math.Min(Math.Max(maximumDistance, 1) - 1, MaxParameter) + target.TargetingSize, target.TargetingSize + 1 + attacker.Size);
}
