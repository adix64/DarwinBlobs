using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BatGizmo;
#if UNITY_EDITOR
using System.IO;
using UnityEngine;
using Vector2 = System.Numerics.Vector2;
#endif

public static class EvergreenSeedChecks
{
    const int SeedCount = 10000;
    const float Dt = (float)SpermvilleEcologyPlan.FixedStep;

    public static void Run()
    {
        string summary = Verify();
#if UNITY_EDITOR
        string report = BG.ArgValue("-darwinseedreport", "");
        if (report.Length > 0) File.WriteAllText(report, summary + Environment.NewLine);
        Debug.Log(summary);
#else
        Console.WriteLine(summary);
#endif
    }

    public static string Verify()
    {
        VerifyClockAndContact();
        VerifyBloomDecisions();
        int bloomWindows = 0, concurrentBloomRoutes = 0, currentRides = 0, escapes = 0, foodRoutes = 0;
        int minimumOpening = SpermvilleEcologyPlan.StartingNutrients;
        float minimumEscapedClearance = float.MaxValue, maximumCurrent = 0, minimumBiomassSurplus = float.MaxValue;
        float minimumBloomClearance = float.MaxValue, longestCystCapture = 0;
        var seen = new HashSet<string>();
        using var sha = SHA256.Create();
        using var aggregate = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int seed = 0; seed < SeedCount; seed++)
        {
            bool weekly = seed >= SeedCount / 2;
            int day = weekly ? (seed - SeedCount / 2) * 7 : seed;
            var cadence = weekly ? BGChallengeCadence.Weekly : BGChallengeCadence.Daily;
            var descriptor = BGCalendar.Describe(SpermvilleEcologyPlan.GameId, cadence, day);
            var plan = new SpermvilleEcologyPlan(descriptor);
            var key = plan.GameplayKey();
            byte[] fingerprint = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
            Require(seen.Add(Hex(fingerprint)), descriptor, "duplicate emitted ecology");
            aggregate.AppendData(fingerprint);

            // Exercise address-independent food/actor streams and perturb the isolated
            // visual stream before re-emitting every gameplay layout.
            var replay = new SpermvilleEcologyPlan(BGCalendar.Describe(descriptor.GameId, cadence, day));
            var visual = plan.Stream(2, 3, 0);
            for (int draw = 0; draw < (seed % 31) + 1; draw++) visual.NextUInt();
            var respawn = plan.Respawn(2, 7, 3, true);
            _ = plan.Respawn(2, 19, 51, false);
            var replayed = replay.Respawn(2, 7, 3, true);
            Require(key == replay.GameplayKey() && respawn.X == replayed.X && respawn.Z == replayed.Z,
                descriptor, "visual stream, respawn order or retry changed gameplay");

            for (int stage = 0; stage < SpermvilleEcologyPlan.Visits; stage++)
            {
                var visit = plan[stage];
                int generation = stage + 1;
                Require((int)visit.Habitat == (stage == 3 ? 0 : stage), descriptor, "bad habitat order");
                Require(visit.Food.Length == SpermvilleEcologyPlan.Nutrients &&
                    visit.Prey.Length == SpermvilleEcologyPlan.Creatures - 1, descriptor, "native pool overflow");
                int opening = OpeningFood(visit);
                Require(opening >= 7, descriptor, "starting pocket cannot be collected by a plain forward swim");
                minimumOpening = Math.Min(opening, minimumOpening);
                foodRoutes++;
                float area = 1f + visit.Food.Length * SpermvilleEcologyPlan.NutrientArea(0);
                float closePreyArea = 0;
                for (int chance = 0; chance < visit.Prey.Length; chance++)
                {
                    var prey = visit.Prey[chance];
                    float size = prey.SizePercent * .01f;
                    Require(prey.Position.WaterPosition.Length() <= 8.42f && 1f > size * SpermvilleEcologyPlan.EatRatio(true, 0),
                        descriptor, "native mouth ratio or prey footprint rejected");
                    if (chance < 10) closePreyArea += SpermvilleEcologyPlan.PreyArea(size, generation, 0);
                }
                float target = SpermvilleEcologyPlan.TargetSize(generation);
                float surplus = Math.Min(area, 1 + closePreyArea + 18 * SpermvilleEcologyPlan.NutrientArea(0)) - target * target;
                Require(surplus > .12f, descriptor, "insufficient biomass without a particular mutation roll");
                minimumBiomassSurplus = Math.Min(minimumBiomassSurplus, surplus);

                var ingress = visit.HunterOffset.WaterPosition;
                Require(visit.HunterAtMilliseconds >= 6300 && visit.HunterAtMilliseconds <= 8400 &&
                    ingress.Length() >= 4.65f && ingress.Length() <= 5.32f, descriptor, "unsafe ingress timing or distance");
                bool lunger = visit.Habitat == SpermvilleEcologyPlan.Habitat.Slipstream;
                foreach (float size in new[] { 1f, target, 2.2f })
                {
                    var dodge = Escape(visit, generation, size, true);
                    Require(!dodge.contact && (!lunger || dodge.dodged), descriptor,
                        FormattableString.Invariant($"no steering escape in generation {generation} from scale {size:F3}, clearance {dodge.clearance:F3}"));
                    minimumEscapedClearance = Math.Min(minimumEscapedClearance, dodge.clearance);
                    escapes++;
                }

                if (visit.Habitat == SpermvilleEcologyPlan.Habitat.LanternBloom)
                {
                    float size = seed % 3 == 0 ? 1f : seed % 3 == 1 ? target : 2.2f;
                    Vector2 away = -SpermvilleSeedTactics.Unit(visit.CystOffset.WaterPosition);
                    Vector2 initial = (seed % 2 == 0 ? away : SpermvilleSeedTactics.Side(away)) *
                        SpermvilleEcologyPlan.BaseSpeed(size);
                    var cyst = CystRoute(visit, size, seed % 4 == 0 ? 1 : 0, initial);
                    Require(visit.CystAtMilliseconds >= 6900 && visit.CystAtMilliseconds <= 8100 &&
                        visit.CystOffset.WaterPosition.Length() < 3.36f && cyst.captured,
                        descriptor, FormattableString.Invariant($"timed cyst not captured with concurrent hunter: size {size:F3}, clearance {cyst.clearance:F4}"));
                    minimumBloomClearance = Math.Min(minimumBloomClearance, cyst.clearance);
                    longestCystCapture = Math.Max(longestCystCapture, cyst.seconds);
                    if (cyst.concurrent) concurrentBloomRoutes++;
                    bloomWindows++;
                }
                else Require(visit.CystAtMilliseconds == 0, descriptor, "unplanned cyst");
                if (lunger)
                {
                    float ride = Ride(visit, ref maximumCurrent);
                    Require(SpermvilleEcologyPlan.CurrentObjective(ride), descriptor, "no ordinary current ride");
                    currentRides++;
                }
            }
        }

        return string.Format(CultureInfo.InvariantCulture,
            "BG_RESULT darwin_seed failures=0 distinctSeeds={0} foodRoutes={1} bloomWindows={2} currentRides={3} " +
            "escapeWitnesses={4} minimumOpening={5} minimumBiomassSurplus={6:F6} minimumClearance={7:F6} " +
             "maximumCurrent={8:F6} hunterLossObjectiveCases=3 interruptedClockCases=5 fingerprint={9} " +
             "coupledCystCases={2} concurrentHunterCystCases={12} minimumCystClearance={10:F6} maximumCystSeconds={11:F6} bloomDecisionCases=4",
            seen.Count, foodRoutes, bloomWindows, currentRides, escapes, minimumOpening, minimumBiomassSurplus,
            minimumEscapedClearance, maximumCurrent, Hex(aggregate.GetHashAndReset()), minimumBloomClearance,
            longestCystCapture, concurrentBloomRoutes);
    }

    static int OpeningFood(SpermvilleEcologyPlan.Visit visit)
    {
        var position = Vector2.Zero;
        var velocity = Vector2.Zero;
        int captured = 0, bits = 0;
        float area = 1;
        Span<Vector2> points = stackalloc Vector2[SpermvilleEcologyPlan.StartingNutrients];
        for (int i = 0; i < points.Length; i++) points[i] = visit.Food[i].WaterPosition;
        for (int step = 0; step < 60; step++)
        {
            float age = step * Dt;
            Swim(visit, age, MathF.Sqrt(area), Vector2.UnitY, ref position, ref velocity, 0);
            for (int i = 0; i < SpermvilleEcologyPlan.StartingNutrients; i++)
            {
                if ((bits & 1 << i) != 0) continue;
                // Capture tests use the pre-drift distance in the native loop.
                var point = points[i];
                float radius = SpermvilleEcologyPlan.CaptureRadius(MathF.Sqrt(area), false);
                points[i] += visit.Current(point, age) * (Dt * .6f);
                if (Vector2.Distance(point, position) >= radius) continue;
                captured++;
                bits |= 1 << i;
                area += SpermvilleEcologyPlan.NutrientArea(0);
            }
        }
        return captured;
    }

    struct BloomActors
    {
        public Vector2 Player, Velocity, Hunter, HunterVelocity, HunterDesired;
        public float Size, HunterSize, Brain, Remaining;
    }

    static (bool captured, float clearance, float seconds, bool concurrent) CystRoute(
        SpermvilleEcologyPlan.Visit visit, float size, int flagella, Vector2 initialVelocity)
    {
        var actors = new BloomActors { Size = size, Velocity = initialVelocity };
        Vector2 cyst = Vector2.Zero;
        bool hunterPresent = false, cystOpened = false, concurrent = false;
        int firstSlice = Math.Max(1, (int)(Math.Min(visit.HunterAtMilliseconds, visit.CystAtMilliseconds) * .001f / Dt) - 2);
        float clearance = float.MaxValue, opened = 0;
        Span<SpermvilleSeedTactics.CystThreat> threat = stackalloc SpermvilleSeedTactics.CystThreat[1];
        for (int slice = firstSlice; slice <= 24f / Dt; slice++)
        {
            float age = slice * Dt;
            // Native input is chosen from the prior state. The habitat ticks
            // and can open or close the cyst before that input moves the player.
            var input = BloomInput(actors, cyst, flagella, hunterPresent, threat);
            if (!hunterPresent && age * 1000 >= visit.HunterAtMilliseconds)
            {
                hunterPresent = true;
                var offset = visit.HunterOffset.WaterPosition;
                actors.Hunter = actors.Player + offset;
                actors.HunterDesired = SpermvilleSeedTactics.Unit(-offset);
                actors.HunterSize = size * SpermvilleEcologyPlan.IngressRatio(2);
            }
            if (!cystOpened && age * 1000 >= visit.CystAtMilliseconds)
            {
                cystOpened = true;
                opened = age;
                cyst = actors.Player + visit.CystOffset.WaterPosition;
                actors.Remaining = SpermvilleEcologyPlan.CystSeconds;
            }
            actors.Remaining -= Dt;
            Swim(visit, age, size, input, ref actors.Player, ref actors.Velocity, flagella);
            if (hunterPresent)
            {
                float gap = MoveBloomHunter(ref actors);
                clearance = Math.Min(clearance, gap);
                concurrent |= actors.Remaining > 0;
                if (gap <= 0) return (false, clearance, age - opened, concurrent);
            }
            if (actors.Remaining > 0 && Vector2.Distance(actors.Player, cyst) < SpermvilleEcologyPlan.CaptureRadius(size, true))
                return (true, clearance, age - opened, concurrent);
            if (cystOpened && actors.Remaining <= 0) break;
        }
        return (false, clearance, 0, concurrent);
    }

    static Vector2 BloomInput(BloomActors actors, Vector2 cyst, int flagella, bool hunter,
        Span<SpermvilleSeedTactics.CystThreat> threat)
    {
        var toHunter = actors.Hunter - actors.Player;
        if (hunter)
            threat[0] = new SpermvilleSeedTactics.CystThreat(actors.Hunter, actors.HunterVelocity,
                actors.Size, actors.HunterSize, 0, 0);
        if (actors.Remaining > 0)
        {
            if (SpermvilleSeedTactics.TryBloomCystApproach(
                actors.Player, actors.Velocity, actors.Size, flagella, 0,
                cyst, actors.Remaining, threat.Slice(0, hunter ? 1 : 0), out var steer)) return steer;
            return hunter ? -SpermvilleSeedTactics.Unit(toHunter) : Vector2.Zero;
        }
        return hunter && toHunter.Length() < threat[0].ContactRadius + 2.4f ?
            -SpermvilleSeedTactics.Unit(toHunter) : Vector2.Zero;
    }

    static float MoveBloomHunter(ref BloomActors actors)
    {
        actors.Brain -= Dt;
        if (actors.Brain <= 0)
        {
            // The authored pool reserves odd id29. It leads and flanks during
            // Bloom; the third habitat's committed strike remains in Escape.
            actors.Brain = .15f + (SpermvilleEcologyPlan.Creatures - 1) % 4 * .012f;
            Vector2 toPlayer = actors.Player - actors.Hunter;
            Vector2 flank = SpermvilleSeedTactics.Side(SpermvilleSeedTactics.Unit(toPlayer)) *
                Math.Min(1.5f, toPlayer.Length() * .18f);
            actors.HunterDesired = SpermvilleSeedTactics.Unit(toPlayer + actors.Velocity * .35f + flank);
        }
        actors.HunterVelocity = Vector2.Lerp(actors.HunterVelocity, actors.HunterDesired *
            (SpermvilleEcologyPlan.BaseSpeed(actors.HunterSize) * .912f), Response(2.7f));
        actors.Hunter += actors.HunterVelocity * Dt;
        return Vector2.Distance(actors.Player, actors.Hunter) -
            SpermvilleEcologyPlan.ContactRadius(actors.Size, actors.HunterSize);
    }

    static void VerifyBloomDecisions()
    {
        var daily = BGCalendar.Describe(SpermvilleEcologyPlan.GameId, BGChallengeCadence.Daily, 2524);
        var visit = new SpermvilleEcologyPlan(daily)[1];
        // Measured first active cyst sample from passive native run 3b1237bf.
        var opening = new BloomActors
        {
            Player = new Vector2(2.1795723f, -2.1122806f), Velocity = new Vector2(-3.0212173f, -.39922446f),
            Hunter = new Vector2(5.95788f, -1.6716269f), HunterVelocity = new Vector2(-2.964851f, -1.0235862f),
            HunterDesired = new Vector2(-.9578559f, -.28724924f), Size = 1.7551498f, HunterSize = 2.3933673f,
            Remaining = 11.983334f
        };
        var cyst = new Vector2(1.7299259f, .1243732f);
        Span<SpermvilleSeedTactics.CystThreat> threat = stackalloc SpermvilleSeedTactics.CystThreat[1];
        for (int phase = 0; phase <= 10; phase++)
        {
            var next = opening;
            next.Brain = phase * Dt;
            bool captured = false, oldCaptured = false;
            var old = next;
            for (int tick = 0; tick < 120; tick++)
            {
                float age = 7.716713f + tick * Dt;
                var input = BloomInput(next, cyst, 0, true, threat);
                Swim(visit, age, next.Size, input, ref next.Player, ref next.Velocity, 0);
                Require(MoveBloomHunter(ref next) > 0, daily, "observed Bloom opening intercepted revised input");
                captured |= Vector2.Distance(next.Player, cyst) < SpermvilleEcologyPlan.CaptureRadius(next.Size, true);
                if (captured) break;
                next.Remaining -= Dt;
            }
            for (int tick = 0; tick < 120; tick++)
            {
                var toward = old.Hunter - old.Player;
                float hazard = SpermvilleEcologyPlan.ContactRadius(old.Size, old.HunterSize) + 2.4f;
                var input = toward.Length() < hazard ? -SpermvilleSeedTactics.Unit(toward) :
                    SpermvilleSeedTactics.Unit(cyst - old.Player);
                Swim(visit, 7.716713f + tick * Dt, old.Size, input, ref old.Player, ref old.Velocity, 0);
                MoveBloomHunter(ref old);
                oldCaptured |= Vector2.Distance(old.Player, cyst) < SpermvilleEcologyPlan.CaptureRadius(old.Size, true);
            }
            Require(captured && !oldCaptured, daily, "observed Bloom control did not distinguish prior starvation from revised capture");
        }
        var weekly = new SpermvilleEcologyPlan(BGCalendar.Describe(SpermvilleEcologyPlan.GameId, BGChallengeCadence.Weekly, 2524));
        Require(CystRoute(weekly[1], 1.75515f, 0, Vector2.Zero).captured, daily, "native weekly vector has no modeled cyst route");
        var target = new Vector2(0, 3f);
        Span<SpermvilleSeedTactics.CystThreat> twoThreats = stackalloc SpermvilleSeedTactics.CystThreat[2];
        twoThreats[0] = new SpermvilleSeedTactics.CystThreat(new Vector2(8, 0), Vector2.Zero, 1, 1.5f, 0, 0);
        twoThreats[1] = new SpermvilleSeedTactics.CystThreat(new Vector2(0, 2.6f), Vector2.Zero, 1, 1.5f, 0, 0);
        Require(SpermvilleSeedTactics.TryBloomCystApproach(Vector2.Zero, Vector2.Zero, 1, 0, 0,
            target, 12, twoThreats.Slice(0, 1), out var direct) && direct == Vector2.UnitY &&
            SpermvilleSeedTactics.TryBloomCystApproach(Vector2.Zero, Vector2.Zero, 1, 0, 0,
            target, 12, twoThreats, out var turn) && Math.Abs(turn.X) > .5f && turn.Y > 0,
            daily, "a second actual threat on the direct path did not lead to a safe progressive tangent");
        threat[0] = new SpermvilleSeedTactics.CystThreat(new Vector2(0, .8f), Vector2.Zero, 1, 1.5f, 0, 0);
        Require(!SpermvilleSeedTactics.TryBloomCystApproach(Vector2.Zero, Vector2.Zero, 1, 0, 0,
                target, 12, threat, out _) &&
            !SpermvilleSeedTactics.TryBloomCystApproach(Vector2.Zero, Vector2.Zero, 1, 0, 0,
                target, Dt, ReadOnlySpan<SpermvilleSeedTactics.CystThreat>.Empty, out _),
            daily, "an enclosed or expired native approach offered false movement credit");
    }

    static float Ride(SpermvilleEcologyPlan.Visit visit, ref float maximumCurrent)
    {
        Vector2 position = Vector2.Zero, velocity = Vector2.Zero;
        float ridden = 0;
        for (int step = 0; step < 540; step++)
        {
            float age = step * Dt;
            float strength = visit.Current(position, age).Length();
            maximumCurrent = Math.Max(maximumCurrent, strength);
            if (strength > SpermvilleEcologyPlan.CurrentLimit + .00001f)
                throw new InvalidOperationException("Current exceeds the authored motion bound.");
            if (SpermvilleEcologyPlan.IsCurrentRide(strength, velocity.LengthSquared())) ridden += Dt;
            Swim(visit, age, 1.4f, visit.CurrentDirection, ref position, ref velocity, 0);
        }
        return ridden;
    }

    static void Swim(SpermvilleEcologyPlan.Visit visit, float age, float size, Vector2 input,
        ref Vector2 position, ref Vector2 velocity, int flagella)
    {
        var target = input * SpermvilleEcologyPlan.BaseSpeed(size) * (1 + .15f * flagella);
        velocity = Vector2.Lerp(velocity, target, Response(6 + flagella));
        position += velocity * Dt;
        position += visit.Current(position, age) * (Dt / (1 + .3f * flagella));
    }

    static float Response(float rate) => 1 - MathF.Exp(-Dt * rate);

    static (bool contact, bool dodged, float clearance) Escape(SpermvilleEcologyPlan.Visit visit,
        int generation, float playerSize, bool steer)
    {
        Vector2 player = Vector2.Zero, velocity = Vector2.Zero;
        Vector2 hunter = visit.HunterOffset.WaterPosition, hunterVelocity = Vector2.Zero;
        Vector2 desired = SpermvilleSeedTactics.Unit(-hunter), strike = Vector2.Zero;
        float hunterSize = playerSize * SpermvilleEcologyPlan.IngressRatio(generation);
        float radius = SpermvilleEcologyPlan.ContactRadius(playerSize, hunterSize);
        float brain = 0, stateTime = 0, minClearance = float.MaxValue;
        int phase = 0;
        bool canLunge = visit.Habitat == SpermvilleEcologyPlan.Habitat.Slipstream;
        bool dodged = false;
        float speed = SpermvilleEcologyPlan.BaseSpeed(hunterSize), swimMultiplier = .7f;
        for (int step = 0; step < 300; step++)
        {
            float age = visit.HunterAtMilliseconds * .001f + step * Dt;
            var input = steer ? SpermvilleSeedTactics.Escape(hunter - player, strike, canLunge, phase) : Vector2.Zero;
            Swim(visit, age, playerSize, input, ref player, ref velocity, 0);
            Vector2 toPlayer = player - hunter;
            float distance = toPlayer.Length();
            brain -= Dt;
            if (brain <= 0)
            {
                brain = .15f + (SpermvilleEcologyPlan.Creatures - 1) % 4 * .012f;
                swimMultiplier = .7f;
                if (phase == 0)
                {
                    desired = SpermvilleSeedTactics.Unit(toPlayer);
                    if (canLunge)
                    {
                        swimMultiplier = .52f;
                        if (distance < 5.1f)
                        {
                            phase = 1; stateTime = SpermvilleEcologyPlan.WindupSeconds;
                            strike = SpermvilleSeedTactics.Unit(toPlayer + velocity * .22f);
                        }
                    }
                    else
                    {
                        var flank = SpermvilleSeedTactics.Side(desired) * Math.Min(1.5f, distance * .18f);
                        desired = SpermvilleSeedTactics.Unit(toPlayer + velocity * .35f + flank);
                        swimMultiplier = .88f + .016f * Math.Min(generation, 6);
                    }
                }
            }
            float multiplier = swimMultiplier;
            stateTime -= Dt;
            switch (phase)
            {
                case 1:
                    multiplier = .08f;
                    if (stateTime <= 0) { phase = 2; stateTime = SpermvilleEcologyPlan.LungeSeconds; }
                    break;
                case 2:
                    desired = strike;
                    multiplier = 1.65f;
                    if (stateTime <= 0)
                    {
                        phase = 3; stateTime = SpermvilleEcologyPlan.RecoverSeconds;
                        if (distance > radius && distance < 6f) dodged = true;
                    }
                    break;
                case 3:
                    multiplier = .18f;
                    if (stateTime <= 0) phase = 0;
                    break;
            }
            hunterVelocity = Vector2.Lerp(hunterVelocity, desired * speed * multiplier, Response(phase == 2 ? 9f : 2.7f));
            hunter += hunterVelocity * Dt;
            hunter += visit.Current(hunter, age) * (Dt * .8f);
            float clearance = Vector2.Distance(hunter, player) - radius;
            minClearance = Math.Min(minClearance, clearance);
            if (clearance <= 0 && hunterSize > playerSize * SpermvilleEcologyPlan.EatRatio(false, 0))
                return (true, dodged, minClearance);
            // The committed strike and complete recovery are witnessed before exiting.
            if (dodged && phase == 0) return (false, true, minClearance);
        }
        return (false, dodged, minClearance);
    }

    static void VerifyClockAndContact()
    {
        var descriptor = BGCalendar.Describe(SpermvilleEcologyPlan.GameId, BGChallengeCadence.Daily, 0);
        var plan = new SpermvilleEcologyPlan(descriptor);
        var clock = new SpermvilleEcologyClock();
        int Steps()
        {
            int steps = 0;
            while (clock.TryStep()) steps++;
            return steps;
        }
        clock.Observe(10, true);
        clock.Observe(11, true);
        Require(Steps() == 60, descriptor, "stall discarded actual elapsed time");
        clock.Observe(12, false);
        clock.Observe(22, false);
        clock.Observe(40, true);
        Require(Steps() == 0, descriptor, "paused or unfocused time leaked across resume");
        clock.Observe(40.325, true);
        Require(Steps() == 19, descriptor, "foreground clock lost substeps");
        clock.Observe(40.350, true);
        Require(Steps() == 2, descriptor, "foreground clock discarded its fractional carry");
        clock.Suspend();
        clock.Observe(100, true);
        clock.Observe(172.05, true);
        Require(Steps() == 4323, descriptor, "admitted gameplay clock lost the elapsed recovery threshold");
        clock.Suspend();
        clock.Observe(230, true);
        Require(Steps() == 0, descriptor, "a completed recovery leaked its waiting interval");

        VerifyCurrentAfterHunterOutcomes(plan, descriptor);
        for (int generation = 1; generation <= 6; generation++)
            Require(SpermvilleEcologyPlan.AdaptationSeconds(generation) == Math.Min(28, 20 + 2 * generation),
                descriptor, "adaptation window changed");
        Require(SpermvilleEcologyPlan.EatRatio(true, 2) < 1.15f && SpermvilleEcologyPlan.EatRatio(false, 2) == 1.15f,
            descriptor, "player mouth altered predator contact");
        Require(Escape(plan[0], 1, 1f, false).contact, descriptor, "ordinary no-input predator contact did not fail");
        Require(Escape(plan[2], 3, 1f, false).contact, descriptor, "standing in a committed strike passed");
    }

    static void VerifyCurrentAfterHunterOutcomes(SpermvilleEcologyPlan plan, BGChallengeDescriptor descriptor)
    {
        // A current ride is earned by motion, regardless of what happened to the
        // separate opportunistic hunter. Keep three physical contexts distinct.
        var visit = plan[2];
        var hunter = visit.HunterOffset.WaterPosition;
        Vector2 stride = SpermvilleSeedTactics.Unit(-hunter);
        Vector2 positionAfterRecycle = hunter + stride * (2.6f * 12f + .5f);
        Require(Vector2.Distance(positionAfterRecycle, hunter) > 2.6f * 12f, descriptor, "expected out-of-view recycle boundary");
        Require(ContinueRideAfterOpportunity(visit, positionAfterRecycle, stride * 3f, 1.4f, 3f), descriptor,
            "a recycled actor obstructed later current progress");

        float swallowedSize = 1.35f, eater = 1.50f;
        float contact = SpermvilleEcologyPlan.ContactRadius(eater, swallowedSize);
        Require(eater <= swallowedSize * SpermvilleEcologyPlan.EatRatio(true, 0) &&
            eater > swallowedSize * SpermvilleEcologyPlan.EatRatio(true, 1),
            descriptor, "the native mouth choice must make this previously inedible size ratio usable");
        float afterMeal = MathF.Sqrt(eater * eater + SpermvilleEcologyPlan.PreyArea(swallowedSize, 3, 0));
        Require(ContinueRideAfterOpportunity(visit, hunter - stride * contact * .5f, Vector2.Zero, afterMeal, 3f),
            descriptor, "swallowing the opportunity obstructed later current progress");
        Require(ContinueRideAfterOpportunity(visit, hunter + stride * 7f, stride * 4f, 1.3f, 3f),
            descriptor, "steering outside the dodge-credit radius obstructed later current progress");
        Require(!SpermvilleEcologyPlan.CurrentObjective(3.99f) &&
            !SpermvilleEcologyPlan.IsCurrentRide(1.3f, 0) &&
            !SpermvilleEcologyPlan.IsCurrentRide(.59f, 1f),
            descriptor, "elapsed time, passive drift or swimming in weak current granted objective credit");
    }

    static bool ContinueRideAfterOpportunity(SpermvilleEcologyPlan.Visit visit, Vector2 position, Vector2 velocity,
        float size, float ridden)
    {
        var axis = visit.CurrentDirection;
        var across = SpermvilleSeedTactics.Side(axis);
        for (int step = 0; step < 900; step++)
        {
            float age = 9f + step * Dt;
            if (SpermvilleEcologyPlan.IsCurrentRide(visit.Current(position, age).Length(), velocity.LengthSquared())) ridden += Dt;
            if (SpermvilleEcologyPlan.CurrentObjective(ridden)) return true;
            float crossing = (MathF.PI * .5f - age * .12f) / .34f;
            // Shift to the closest equivalent lane without relocating the body.
            float period = 2f * MathF.PI / .34f;
            float offset = crossing - Vector2.Dot(position, across);
            offset -= MathF.Round(offset / period) * period;
            float correction = Math.Max(-.7f, Math.Min(.7f, offset * .45f));
            var steer = SpermvilleSeedTactics.Unit(axis + across * correction);
            Swim(visit, age, size, steer, ref position, ref velocity, 0);
        }
        return false;
    }

    static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
    static void Require(bool pass, BGChallengeDescriptor descriptor, string condition)
    {
        if (!pass) throw new InvalidOperationException(descriptor.Id + " " + condition);
    }
}
