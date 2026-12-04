using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using BatGizmo;

/// <summary>Generated ecology placed into the native food and creature pools.</summary>
public sealed class SpermvilleEcologyPlan
{
    public const string GameId = "darwinblobs";
    public const int Version = 1, Visits = 4, Nutrients = 89, Creatures = 30, StartingNutrients = 8;
    public const float WindupSeconds = .85f, LungeSeconds = .65f, RecoverSeconds = 1.7f;
    public const float CystSeconds = 12f, RideSeconds = 4f, CurrentLimit = 1.53f;
    public const float RunLimit = 120f;
    public const double FixedStep = 1d / 60d;
    public enum Habitat { GlassNursery, LanternBloom, Slipstream }

    public readonly struct Point
    {
        public readonly int X, Z;
        public Point(int x, int z) { X = x; Z = z; }
        public Vector2 WaterPosition => new Vector2(X, Z) * .01f;
    }

    public readonly struct Creature
    {
        public readonly Point Position, Heading;
        public readonly int SizePercent, Species;
        public Creature(Point position, Point heading, int sizePercent, int species)
        { Position = position; Heading = heading; SizePercent = sizePercent; Species = species; }
    }

    public sealed class Visit
    {
        public readonly Habitat Habitat;
        public readonly Point CystOffset, HunterOffset, CurrentAxis;
        public readonly int CystAtMilliseconds, HunterAtMilliseconds, CurrentPercent;
        public readonly Point[] Food;
        public readonly Creature[] Prey;
        public Vector2 CurrentDirection => Vector2.Normalize(CurrentAxis.WaterPosition);

        internal Visit(Habitat habitat, Point axis, Point cyst, Point hunter, int cystAt, int hunterAt, int current, Point[] food, Creature[] prey)
        {
            Habitat = habitat;
            CurrentAxis = axis;
            CystOffset = cyst;
            HunterOffset = hunter;
            CystAtMilliseconds = cystAt;
            HunterAtMilliseconds = hunterAt;
            CurrentPercent = current;
            Food = food;
            Prey = prey;
        }

        public Vector2 Current(Vector2 position, float activeSeconds)
        {
            if (Habitat != SpermvilleEcologyPlan.Habitat.Slipstream) return Vector2.Zero;
            var direction = CurrentDirection;
            float across = position.X * -direction.Y + position.Y * direction.X;
            float phase = .5f + .5f * (float)Math.Sin(across * .34f + activeSeconds * .12f);
            float lane = .1f + .8f * phase * phase * (3f - 2f * phase);
            float tide = .7f + .3f * (float)Math.Sin(activeSeconds * .18f);
            return direction * (1.7f * lane * tide * (CurrentPercent * .01f));
        }
    }

    public readonly BGChallengeDescriptor Descriptor;
    readonly Visit[] visits = new Visit[Visits];
    public Visit this[int index] => visits[index];

    public SpermvilleEcologyPlan(BGChallengeDescriptor descriptor)
    {
        if (descriptor.GameId != GameId) throw new ArgumentException("Expected a Spermville descriptor.", nameof(descriptor));
        Descriptor = descriptor;
        for (int i = 0; i < visits.Length; i++) visits[i] = Generate(i);
    }

    Visit Generate(int index)
    {
        var habitat = index == 1 ? Habitat.LanternBloom : index == 2 ? Habitat.Slipstream : Habitat.GlassNursery;
        var rng = Stream(index, 0, 0);
        int angle = rng.Next(360);
        var axis = Polar(angle, 1000);
        var cyst = new Point(Between(ref rng, -125, 125), Between(ref rng, 220, 310));
        var hunter = new Point((rng.Next(2) == 0 ? -1 : 1) * Between(ref rng, 465, 515), Between(ref rng, 65, 130));
        int preyOffset = rng.Next(360), cystAt = habitat == Habitat.LanternBloom ? Between(ref rng, 6900, 8100) : 0;
        int hunterAt = Between(ref rng, 6300, 8400), current = Between(ref rng, 85, 100);
        var food = new Point[Nutrients];
        for (int i = 0; i < food.Length; i++)
        {
            if (i < StartingNutrients)
            {
                food[i] = new Point((i % 4 - 1) * 28 - 14 + Between(ref rng, -8, 8),
                    116 + i / 4 * 30 + Between(ref rng, -8, 8));
            }
            else
            {
                int patch = (i - StartingNutrients) / 8;
                var center = Polar(angle + patch * 33, Between(ref rng, 205, 310));
                food[i] = new Point(center.X + Between(ref rng, -40, 40), center.Z + Between(ref rng, -40, 40));
            }
        }
        var prey = new Creature[Creatures - 1]; // The last actual pooled actor is the ingress hunter.
        for (int i = 0; i < prey.Length; i++)
        {
            var position = Polar(preyOffset + i * 137, i == 0 ? Between(ref rng, 188, 215) :
                i < 10 ? Between(ref rng, 240, 460) : Between(ref rng, 470, 840));
            int species = i == 0 ? 0 : (i + rng.Next(2)) % 3;
            prey[i] = new Creature(position, Polar(preyOffset + i * 83, 100), Between(ref rng, 64, 69), species);
        }
        return new Visit(habitat, axis, cyst, hunter, cystAt, hunterAt, current, food, prey);
    }

    // Consumers get independent streams. A different visual seed, camera draw or
    // order of independent respawns cannot change another slot or a mutation draft.
    public BGCalendarRng Stream(int visit, int category, int ordinal)
    {
        return new BGCalendarRng(unchecked(Descriptor.Seed ^ (uint)(visit + 1) * 0x9e3779b9u ^
            (uint)(category + 1) * 0x7feb352du ^ (uint)(ordinal + 1) * 0x846ca68bu));
    }

    public Point Respawn(int visit, int slot, int repetition, bool food)
    {
        var rng = Stream(visit, food ? 1 : 2, checked(slot + repetition * 97));
        return Polar(rng.Next(360), food ? Between(ref rng, 230, 470) : Between(ref rng, 350, 600));
    }

    public int VisualSeed(int visit) => unchecked((int)Stream(visit, 3, 0).NextUInt());

    public static float AdaptationSeconds(int generation) => Math.Min(28f, 22f + Math.Max(0, generation - 1) * 2f);
    public static float BaseSpeed(float size) => 4.2f / (float)Math.Pow(Math.Max(.6f, Math.Min(2.5f, size)), .28f) + .6f;
    public static float ContactRadius(float player, float other) => (player + other) * .4f;
    public static float CaptureRadius(float player, bool cyst) => player * .5f + (cyst ? .3f : .1f);
    public static float EatRatio(bool playerEats, int mouth) => playerEats ? 1.15f - .06f * mouth : 1.15f;
    public static float NutrientArea(int metabolism) => .022f * (1 + .3f * metabolism);
    public static float CystArea(int metabolism) => .19f * (1 + .3f * metabolism);
    public static float PreyArea(float size, int generation, int metabolism) =>
        size * size * (generation <= 1 ? .70f : .36f) * (1 + .15f * metabolism);
    public static bool IsCurrentRide(float strength, float swimSpeedSquared) => strength > .6f && swimSpeedSquared > .4f;
    public static bool CurrentObjective(float riddenSeconds) => riddenSeconds >= RideSeconds;
    public static float IngressRatio(int generation) => 1.32f + Math.Min(generation, 7) * .025f;
    public static float TargetSize(int generation) => 1.6f + Math.Min(.2f, Math.Max(0, generation - 1) * .02f);

    static int Between(ref BGCalendarRng rng, int min, int max) => min + rng.Next(max - min + 1);
    static Point Polar(int degrees, int magnitude)
    {
        double angle = (degrees % 360) * (Math.PI / 180);
        return new Point((int)Math.Round(Math.Cos(angle) * magnitude), (int)Math.Round(Math.Sin(angle) * magnitude));
    }

    public string GameplayKey()
    {
        var value = new StringBuilder(8000);
        void Number(int n) { value.Append(n.ToString(CultureInfo.InvariantCulture)); value.Append(','); }
        void Position(Point p) { Number(p.X); Number(p.Z); }
        foreach (var visit in visits)
        {
            Number((int)visit.Habitat); Number(visit.CystAtMilliseconds); Number(visit.HunterAtMilliseconds);
            Position(visit.HunterOffset);
            if (visit.Habitat == Habitat.LanternBloom) Position(visit.CystOffset);
            if (visit.Habitat == Habitat.Slipstream) { Number(visit.CurrentPercent); Position(visit.CurrentAxis); }
            foreach (var food in visit.Food) Position(food);
            foreach (var prey in visit.Prey) { Position(prey.Position); Position(prey.Heading); Number(prey.SizePercent); Number(prey.Species); }
        }
        return value.ToString();
    }
}

public sealed class SpermvilleEcologyClock
{
    double observed = double.NaN, available;

    public void Observe(double monotonicSeconds, bool live)
    {
        if (!live) { Suspend(); return; }
        if (!double.IsNaN(observed)) available += Math.Max(0, monotonicSeconds - observed);
        observed = monotonicSeconds;
    }

    public bool TryStep()
    {
        if (available + 1e-9 < SpermvilleEcologyPlan.FixedStep) return false;
        available -= SpermvilleEcologyPlan.FixedStep;
        return true;
    }

    public void Suspend()
    {
        observed = double.NaN;
        available = 0;
    }
}

/// <summary>Steering supplied by the acceptance witness through the ordinary input seam.</summary>
public static class SpermvilleSeedTactics
{
    public static Vector2 Escape(Vector2 toHunter, Vector2 hunterStrike, bool lungingSpecies, int phase)
    {
        if (!lungingSpecies) return -Unit(toHunter);
        if (phase == 0) return Unit(toHunter) * .28f;
        if (phase == 3) return -Unit(toHunter);
        var flank = Side(Unit(hunterStrike));
        // Continue away from the strike line, regardless of which side launched.
        return flank * (Vector2.Dot(toHunter, flank) > 0 ? -.56f : .56f);
    }

    // Bloom has no ambient current. These limits come from the native predator
    // and swimmer updates; this forecast is used only by the acceptance witness.
    const float Step = (float)SpermvilleEcologyPlan.FixedStep;

    public readonly struct CystThreat
    {
        public readonly Vector2 Position, Velocity;
        public readonly float ContactRadius, MaxSpeed, VelocityRetention;

        public CystThreat(Vector2 position, Vector2 velocity, float playerSize, float size, int species, int state)
        {
            Position = position;
            Velocity = velocity;
            ContactRadius = SpermvilleEcologyPlan.ContactRadius(playerSize, size);
            bool committing = state == 1 || state == 2;
            MaxSpeed = SpermvilleEcologyPlan.BaseSpeed(size) * (committing ? 1.65f : .912f);
            VelocityRetention = MathF.Exp(-Step * (committing ? 9f : species == 2 ? 4.5f : 2.7f));
        }

        public bool Clear(Vector2 playerPosition, int ticks, float playerSpeed)
        {
            // Sum the still-retained measured velocity. Everything the native
            // acceleration can add, regardless of heading, lies in the disk.
            float driftTime = Step * VelocityRetention * (1 - MathF.Pow(VelocityRetention, ticks)) / (1 - VelocityRetention);
            Vector2 center = Position + Velocity * driftTime;
            float steeringReach = MaxSpeed * (ticks * Step - driftTime);
            float nextSliceTravel = Step * (playerSpeed + MaxSpeed);
            return Vector2.Distance(playerPosition, center) > ContactRadius + steeringReach + nextSliceTravel;
        }
    }

    public static bool TryBloomCystApproach(Vector2 position, Vector2 velocity, float size, int flagella, float dashSeconds,
        Vector2 cyst, float cystSeconds, ReadOnlySpan<CystThreat> threats, out Vector2 direction)
    {
        int available = Math.Min(75, (int)Math.Ceiling(cystSeconds / Step) - 1);
        direction = Vector2.Zero;
        if (available < 1) return false;
        Vector2 toward = Unit(cyst - position);
        if (threats.IsEmpty || CystProgress(position, velocity, size, flagella, dashSeconds, cyst, threats, toward,
                trackingCyst: true, available) > 0)
        {
            direction = toward;
            return true;
        }

        // Step across one side of the direct line only if the direct segment
        // is unsafe. Recheck the live pose on every actual fixed slice.
        Vector2 across = Side(toward);
        Vector2 left = Unit(toward + across), right = Unit(toward - across);
        int shortFlight = Math.Min(available, 24);
        float leftProgress = CystProgress(position, velocity, size, flagella, dashSeconds, cyst, threats, left, false, shortFlight);
        float rightProgress = CystProgress(position, velocity, size, flagella, dashSeconds, cyst, threats, right, false, shortFlight);
        if (Math.Max(leftProgress, rightProgress) <= 0) return false;
        direction = leftProgress >= rightProgress ? left : right;
        return true;
    }

    static float CystProgress(Vector2 position, Vector2 velocity, float size, int flagella, float dashSeconds,
        Vector2 cyst, ReadOnlySpan<CystThreat> threats, Vector2 direction, bool trackingCyst, int steps)
    {
        float speed = SpermvilleEcologyPlan.BaseSpeed(size) * (1 + .15f * flagella);
        float response = 1 - MathF.Exp(-Step * (6 + flagella));
        float initialDistance = Vector2.Distance(position, cyst), distance = initialDistance;
        float captureRadius = SpermvilleEcologyPlan.CaptureRadius(size, true);
        for (int tick = 1; tick <= steps; tick++)
        {
            if (trackingCyst) direction = Unit(cyst - position);
            float stepSpeed = dashSeconds > 0 ? speed * 2.6f : speed;
            velocity = Vector2.Lerp(velocity, direction * stepSpeed, response);
            position += velocity * Step;
            foreach (var threat in threats)
                if (!threat.Clear(position, tick, stepSpeed)) return 0;
            distance = Vector2.Distance(position, cyst);
            if (distance < captureRadius) break;
            dashSeconds -= Step;
        }
        return initialDistance - distance;
    }

    public static Vector2 Side(Vector2 vector) => new Vector2(-vector.Y, vector.X);
    public static Vector2 Unit(Vector2 vector) => vector.LengthSquared() <= .000001f ? Vector2.Zero : Vector2.Normalize(vector);
}
