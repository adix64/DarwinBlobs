using BatGizmo;
using UnityEngine;
using UnityEngine.Rendering;

// Encounters change the decisions in the water, rather than just increasing health/speed.
// All sensing is staggered at 6 Hz. Motion and the committed attack phases run each frame.
public partial class DarwinGame
{
    public Transform DiagnosticBloomTarget => food[CystIndex].gameObject.activeSelf ? food[CystIndex] : null;
    public bool DiagnosticObjectiveReady => ObjectiveReady;
    bool ObjectiveReady => gen <= 1 || (habitat == 1 ? foodEaten - genFoodStart >= 7 || cystThisGen :
        habitat == 2 ? SpermvilleEcologyPlan.CurrentObjective(currentRide) : habitat == 3 ? evadedLunges > 0 : habitat == 4 ? shoalMeals >= 3 : habitat == 5 ? cystThisGen : true);
    bool cystThisGen;
    string ObjectiveText()
    {
        if (player.size >= targetSize && genAge < MinimumStageSeconds)
            return BGLoc.F("eco_stabilize", "Survive while adapting: {0}s", Mathf.CeilToInt(MinimumStageSeconds - genAge));
        if (gen <= 1) return HabitatHint(habitat);
        if (ObjectiveReady) return BGLoc.T("eco_ready", "Adapted! Fill the growth bar to evolve.");
        switch (habitat)
        {
            case 1: return BGLoc.F("eco_goal_bloom", "Forage the bloom: {0}/7 nutrients, or a cyst", Mathf.Min(7, foodEaten - genFoodStart));
            case 2: return BGLoc.F("eco_goal_current", "Ride a current: {0}/4 seconds", Mathf.Min(4, Mathf.FloorToInt(currentRide)));
            case 3: return BGLoc.T("eco_goal_hunter", "Outsmart a hunter: dodge its strike or eat it");
            case 4: return BGLoc.F("eco_goal_shoal", "Catch shoal stragglers: {0}/3", Mathf.Min(3, shoalMeals));
            case 5: return BGLoc.T("eco_goal_refuge", "Find and eat a golden ancient cyst");
            default: return HabitatHint(habitat);
        }
    }
    static readonly string[] HabitatKeys = { "nursery", "bloom", "current", "hunters", "shoal", "refuge" };
    static readonly string[] HabitatNames = { "THE GLASS NURSERY", "LANTERN BLOOM", "THE SLIPSTREAM", "THE AMBUSH GARDEN", "THE GREAT MIGRATION", "TWILIGHT REFUGE" };
    static readonly string[] HabitatHints = {
        "Eat green. Flee red. Follow your curiosity.", "Rich feeding patches attract hungry neighbours.",
        "Ride the current. Cross it to escape.", "Amber hunters wind up, then strike straight.",
        "Split the shoal. Catch the stragglers.", "Still hunters guard rich feeding grounds."
    };
    string HabitatName(int h) => BGLoc.T("eco_" + HabitatKeys[h], HabitatNames[h]);
    string HabitatHint(int h) => BGLoc.T("ecoh_" + HabitatKeys[h], HabitatHints[h]);

    void RecenterGeneration()
    {
        // Change microscope magnification at evolution. Without this, exponential size
        // and inverse speed eventually made crossing one body length take minutes.
        float scale = Mathf.Max(.1f, player.size); lineageScale *= scale;
        Vector3 center = player.t.position;
        foreach (var n in npcs)
        {
            n.t.position = center + (n.t.position - center) / scale;
            n.size /= scale; n.vel /= scale; n.t.localScale = Vector3.one * n.size;
            if (n.swallowedBy != null) { n.swallowedBy = null; n.alive = true; Respawn(n, false); }
            n.visual.ResetMotion();
        }
        foreach (var f in food) f.position = center + (f.position - center) / scale;
        player.size = 1; player.vel /= scale; player.t.localScale = Vector3.one;
        player.visual.ResetMotion();
        cam.transform.position = new Vector3(center.x, camH, center.z);
    }

    void BeginHabitat()
    {
        if (seededEcology != null) { BeginSeededVisit(); return; }
        habitat = (gen - 1) % 6; encounterMask |= 1 << habitat;
        genAge = thinkClock = 0; pressureClock = 8f; bloomSerial = 0; graceT = 3f; cystT = 0; bloomActive = false;
        genFoodStart = foodEaten; shoalMeals = evadedLunges = 0; currentRide = 0; cystThisGen = false;
        // Seeded direction changes on every visit, including subsequent habitat cycles.
        var rng = new BGRng(BGRng.Hash(worldSeed, gen));
        float angle = rng.Range(0f, Mathf.PI * 2f);
        currentDir = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        if (gen > 1)
        {
            for (int i = 0; i < npcs.Count; i++)
            {
                var n = npcs[i]; Respawn(n, false);
                // A small school is immediately available; hunters enter from the edge.
                if (i < 7)
                {
                    float a = i * 2.399963f + angle;
                    n.size = .5f + (i % 3) * .07f;
                    n.t.position = player.t.position + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (3.5f + i * .32f);
                    n.t.localScale = Vector3.one * n.size;
                }
                if (habitat == 3 && i >= npcs.Count - 2)
                {
                    n.size = 1.42f; n.t.localScale = Vector3.one * n.size;
                    n.formidable = true;
                    n.t.position = player.t.position + new Vector3(i % 2 == 0 ? -1 : 1, 0, 1.3f).normalized * 7f;
                }
            }
            if (habitat == 1 || habitat == 5) OpenBloom(false);
            for (int i = 0; i < food.Count; i++) RespawnFood(i, true);
        }
        for (int i = 0; i < npcs.Count; i++)
        {
            npcs[i].species = SpeciesFor(i); npcs[i].visual.SetEcologyStyle(npcs[i].species);
            if (habitat == 3 && i >= npcs.Count - 2) { npcs[i].species = 4; npcs[i].visual.SetEcologyStyle(4); }
        }
        food[CystIndex].gameObject.SetActive(false);
    }

    int SpeciesFor(int id)
    {
        if (gen <= 1) return id % 5 == 0 ? 1 : 0;
        if (habitat == 3 && id >= npcs.Count - 2) return 4;
        if (habitat == 4) return id % 5 == 0 ? 3 : 1;
        if (habitat == 3 || habitat == 5) return id % 3 == 0 ? 4 : id % 3 == 1 ? 2 : 0;
        return (id + habitat) % Mathf.Min(5, gen + 1);
    }

    Vector3 CurrentAt(Vector3 p)
    {
        if (gen < 3 || !playing) return Vector3.zero;
        if (seededEcology != null) return SeededCurrentAt(p);
        bool active = habitat == 2 || (gen > 6 && habitat == 4);
        if (!active) return Vector3.zero;
        // Broad lanes: predictable drift with quiet gaps, never a turbulent input fight.
        float cross = p.x * -currentDir.z + p.z * currentDir.x;
        float lane = Mathf.SmoothStep(.1f, .9f, .5f + .5f * Mathf.Sin(cross * .34f + genAge * .12f));
        float tide = .7f + .3f * Mathf.Sin(genAge * .18f);
        return currentDir * (1.7f * lane * tide);
    }

    void TickHabitat(float dt)
    {
        if (seededEcology != null) { TickSeededVisit(dt); return; }
        pressureClock -= dt;
        if (pressureClock <= 0)
        {
            pressureClock = Mathf.Max(9f, 14f - Mathf.Min(gen, 6) * .7f);
            BringPursuer();
        }
        if (habitat == 2 && CurrentAt(player.t.position).magnitude > .6f && player.vel.sqrMagnitude > .4f) currentRide += dt;
        if (cystT > 0)
        {
            cystT = Mathf.Max(0, cystT - dt);
            if (cystT <= 0) food[CystIndex].gameObject.SetActive(false);
        }
        thinkClock -= dt;
        if (thinkClock <= 0) { thinkClock = .16f; UpdatePlayerAttention(); }
        if (gen <= 1) return;
        // Ecological beats during a generation: a route opens, a cyst appears, the
        // population converges. Later cycles also combine the migration and current.
        int beat = Mathf.FloorToInt(genAge / 17f);
        if (beat > bloomSerial)
        {
            bloomSerial = beat; OpenBloom(true);
            if ((beat + gen) % 2 == 0) OpenCyst();
        }
        if (genAge > 7f && genAge - dt <= 7f) OpenCyst();
    }

    void BringPursuer()
    {
        // A readable hunter approaches from the view edge, leaving the opposite side
        // open. Its size stays genuinely dangerous even after a rich feeding patch.
        if (npcs.Count < 3 || graceT > 0 || LearningFirstGeneration && genAge < 18f) return;
        int slot = npcs.Count - 1 - Mathf.FloorToInt(genAge / 10f) % 3;
        var hunter = npcs[slot];
        if (hunter.swallowedBy != null) return;
        float separation = (hunter.t.position - player.t.position).magnitude;
        if (hunter.alive && hunter.size > player.size * 1.2f && separation < ViewRadius * 1.1f) return;
        Respawn(hunter, false);
        hunter.size = player.size * (1.32f + Mathf.Min(gen, 7) * .025f);
        hunter.t.localScale = Vector3.one * hunter.size;
        float side = ((slot + gen) & 1) == 0 ? -1f : 1f;
        var half = ViewHalf;
        hunter.t.position = player.t.position + new Vector3(side * half.x * 1.16f, 0, half.y * .28f);
        hunter.species = gen >= 3 && (slot & 1) == 0 ? 3 : 0;
        hunter.formidable = true; hunter.huntState = 0; hunter.brainT = 0;
        hunter.visual.SetEcologyStyle(hunter.species); hunter.visual.ResetMotion();
    }

    void OpenBloom(bool notify)
    {
        bloomActive = true;
        Vector3 side = currentDir.sqrMagnitude > .5f ? currentDir : Vector3.right;
        bloomCenter = player.t.position + side * (bloomSerial % 2 == 0 ? 4.5f : -4.5f);
        for (int i = 0; i < 36; i++) RespawnFood(i, true);
        if (notify && playing) BGAudio.Synth("powerup", .35f, 1.6f);
    }

    void OpenCyst()
    {
        cystT = 12f;
        food[CystIndex].position = player.t.position + currentDir * 3.4f;
        food[CystIndex].gameObject.SetActive(true);
    }

    void CollectCyst()
    {
        cystT = 0; food[CystIndex].gameObject.SetActive(false); bloomCollected++; cystThisGen = true;
        Grow(player, SpermvilleEcologyPlan.CystArea(Lv("metab"))); genT = Mathf.Min(genLen, genT + 7f);
        graceT = Mathf.Max(graceT, 2.4f); player.visual.Swallow(.85f);
        if (seededEcology == null) { BGRun.Score += 60 * gen; BGRun.Add("cysts"); }
        BGAudio.Synth("unlock", .55f, 1.3f);
        BGOverlay.I.Float(player.t.position, BGLoc.T("eco_cyst", "ANCIENT CYST  +7s"), new Color(1f, .85f, .3f), 48, cam);
    }

    void UpdatePlayerAttention()
    {
        B target = null; float priority = 0;
        foreach (var n in npcs)
        {
            if (!n.alive) continue;
            float d2 = (n.t.position - player.t.position).sqrMagnitude;
            if (d2 > 85f) continue;
            bool threat = n.size > player.size * EatRatio(false);
            float score = (threat ? 12f : 4f) / (1f + d2);
            if (score > priority) { priority = score; target = n; }
        }
        if (target != null) player.visual.LookAt(target.t.position + target.vel * .12f, target.size > player.size ? 1f : .65f);
        else
        {
            var f = NearestFood();
            if (f && (f.position - player.t.position).sqrMagnitude < 30f) player.visual.LookAt(f.position, .4f);
            else player.visual.ClearAttention();
        }
    }

    void TickCreatures(float dt, bool live)
    {
        foreach (var n in npcs)
        {
            if (n.swallowedBy != null) { UpdateSwallow(n, dt); continue; }
            if (!n.alive) continue;
            n.brainT -= dt;
            if (n.brainT <= 0) { n.brainT = .15f + (n.id % 4) * .012f; Think(n, live); }
            float multiplier = n.swimMult;
            n.stateT -= dt;
            if (n.huntState == 1)
            {
                multiplier = .08f;
                if (n.stateT <= 0) { n.huntState = 2; n.stateT = SpermvilleEcologyPlan.LungeSeconds; hunterLunges++; }
            }
            else if (n.huntState == 2)
            {
                n.desired = n.strikeDir; multiplier = 1.65f;
                if (n.stateT <= 0)
                {
                    n.huntState = 3; n.stateT = SpermvilleEcologyPlan.RecoverSeconds;
                    float miss = (player.t.position - n.t.position).magnitude;
                    if (live && player.alive && graceT <= 0 && miss > SpermvilleEcologyPlan.ContactRadius(player.size, n.size) && miss < 6f)
                    {
                        evadedLunges++;
                        if (seededEcology != null && n.id == SpermvilleEcologyPlan.Creatures - 1) seededNearMisses++;
                    }
                }
            }
            else if (n.huntState == 3)
            {
                multiplier = .18f;
                if (n.stateT <= 0) n.huntState = 0;
            }
            float response = n.huntState == 2 ? 9f : n.species == 2 ? 4.5f : 2.7f;
            n.vel = Vector3.Lerp(n.vel, n.desired * BaseSpeed(n.size) * multiplier, 1f - Mathf.Exp(-response * dt));
            Move(n, dt);
            float d2 = (n.t.position - player.t.position).sqrMagnitude;
            if (d2 > ViewRadius * ViewRadius * 6.76f) Respawn(n, false);
            bool edible = player.size > n.size * EatRatio(true), danger = n.size > player.size * EatRatio(false);
            Color c = !live ? n.col : edible ? Color.Lerp(n.col, new Color(.35f, 1f, .5f), .67f) : danger ? Color.Lerp(n.col, new Color(1f, .2f, .25f), .8f) : Color.Lerp(n.col, Color.white, .4f);
            // Amber is a warning phase, never a change in edibility; hunters remain red edged.
            if (live && danger && n.huntState == 1) c = Color.Lerp(c, new Color(1f, .62f, .12f), .7f + .15f * Mathf.Sin(n.stateT * 24f));
            n.visual.State(n.vel, n.size, c, danger ? 1f : 0);
            if (live && playing) Interact(n, Mathf.Sqrt(d2));
        }
    }

    void Think(B n, bool live)
    {
        Vector3 to = player.t.position - n.t.position; float d = to.magnitude;
        bool prey = player.size > n.size * EatRatio(true), hunter = n.size > player.size * EatRatio(false);
        float preySpeed = seededEcology == null ? BGRemote.F("darwin_prey_speed_mult", .52f) : .52f;
        n.swimMult = prey ? preySpeed + (gen > 1 ? .055f * Mathf.Min(gen - 1, 4) : 0) : .7f;
        n.wanderT -= .17f;
        if (n.wanderT <= 0)
        {
            n.wanderT = 1.3f + (n.id % 5) * .31f;
            n.wander = Quaternion.Euler(0, Mathf.Sin(genAge + n.id * 2.7f) * 78f, 0) * (n.wander.sqrMagnitude > .01f ? n.wander.normalized : Vector3.forward);
        }
        if (n.huntState == 2) return; // A lunge cannot home in after committing.
        if (n.huntState == 1) { n.visual.LookAt(n.t.position + n.strikeDir * 4f, 1); return; }
        if (n.huntState == 3) { n.desired = n.wander.normalized; return; }
        n.desired = n.wander.normalized;
        float stillCamo = Lv("camo") > 0 && player.vel.sqrMagnitude < .4f ? .72f : 1f;
        float sense = (6.3f + Mathf.Min(gen, 8) * .18f) * (1 - .25f * Lv("camo")) * stillCamo;
        if (n.formidable) sense = Mathf.Max(sense, ViewHalf.x * 1.45f);
        if (live && hunter && graceT <= 0 && d < sense)
        {
            if (n.species >= 3) n.formidable = true;
            n.visual.LookAt(player.t.position, 1f);
            if ((n.species == 3 || n.species == 4) && gen >= 3)
            {
                n.swimMult = n.species == 4 ? .22f : .52f;
                n.desired = to.normalized;
                if (d < (n.species == 4 ? 4.2f : 5.1f))
                {
                    n.huntState = 1; n.stateT = SpermvilleEcologyPlan.WindupSeconds;
                    n.strikeDir = (to + player.vel * .22f).normalized; hunterTells++;
                }
            }
            else
            {
                // Different hunters lead or flank instead of all following one point.
                Vector3 flank = Vector3.Cross(Vector3.up, to.normalized) * ((n.id & 1) == 0 ? 1 : -1);
                n.desired = (to + player.vel * .35f + flank * Mathf.Min(1.5f, d * .18f)).normalized;
                n.swimMult = .88f + .016f * Mathf.Min(gen, 6);
            }
            return;
        }
        // A real local food web: NPCs notice one another too. Opening shoal is protected
        // from offscreen predators, while later feeding grounds can be contested.
        B threat = null, meal = null; float td = 9f, md = 20f;
        Vector3 center = Vector3.zero, alignment = Vector3.zero, separation = Vector3.zero; int friends = 0;
        foreach (var other in npcs)
        {
            if (other == n || !other.alive) continue;
            Vector3 delta = other.t.position - n.t.position; float d2 = delta.sqrMagnitude;
            if (d2 < td && other.size > n.size * 1.2f) { td = d2; threat = other; }
            if (d2 < md && n.size > other.size * 1.2f) { md = d2; meal = other; }
            if (n.species == 1 && other.species == 1 && d2 < 16f)
            {
                center += other.t.position; alignment += other.vel; friends++;
                if (d2 < 1.3f) separation -= delta / Mathf.Max(.1f, d2);
            }
        }
        n.fleeRest = Mathf.Max(0, n.fleeRest - .17f);
        bool fleePlayer = live && prey && d < sense * (seededEcology == null ? BGRemote.F("darwin_prey_detect", .4f) : .4f);
        if ((fleePlayer || threat != null) && n.fleeRest <= 0)
        {
            if (n.fleeDur <= 0) n.fleeDur = seededEcology == null ? BGRemote.F("darwin_prey_flee_time", 1.1f) : 1.1f;
            Vector3 away = fleePlayer ? -to : n.t.position - threat.t.position;
            // Darters jink, then tire. A wide turn cuts across their escape rather than
            // requiring the player to win an endless straight-line speed contest.
            float jink = n.species == 2 ? Mathf.Sin(genAge * 4f + n.id) * .8f : .13f;
            n.desired = (away.normalized + Vector3.Cross(Vector3.up, away.normalized) * jink).normalized;
            n.swimMult *= n.species == 2 ? 1.22f : 1.02f;
            n.visual.LookAt(fleePlayer ? player.t.position : threat.t.position, 1);
            n.fleeDur -= .17f;
            if (n.fleeDur <= 0) n.fleeRest = 2.4f;
            return;
        }
        n.fleeDur = 0;
        int forage = -1; float forageDistance = 25f;
        if (n.species < 3)
            for (int i = 0; i < CystIndex; i++)
            {
                if (!food[i].gameObject.activeSelf) continue;
                float d2 = (food[i].position - n.t.position).sqrMagnitude;
                if (d2 < forageDistance) { forageDistance = d2; forage = i; }
            }
        if (forage >= 0 && forageDistance < n.size * n.size * .25f)
        {
            // Feeding patches really are shared resources. Grazers gain a little size,
            // and a meal leaves the patch rather than immediately replacing itself there.
            Grow(n, .006f); n.visual.Swallow(.3f);
            bool clustered = bloomActive; bloomActive = false; RespawnFood(forage, false); bloomActive = clustered;
        }
        if (friends > 0)
            n.desired = (n.desired * .25f + (center / friends - n.t.position) * .3f + alignment.normalized * .8f + separation * 1.2f).normalized;
        else if (meal != null && gen > 1 && d > 4f)
        {
            n.desired = (meal.t.position - n.t.position).normalized; n.visual.LookAt(meal.t.position, .7f); return;
        }
        else if (bloomActive && (bloomCenter - n.t.position).sqrMagnitude < 100f)
            n.desired = (bloomCenter - n.t.position + n.wander * 1.4f).normalized;
        else if (forage >= 0) n.desired = (food[forage].position - n.t.position).normalized;
        if (live && prey && d < 7) n.visual.LookAt(player.t.position, .45f);
        else if (bloomActive) n.visual.LookAt(bloomCenter, .35f);
        else n.visual.ClearAttention();
    }

    static Mesh MakeNutrientMesh()
    {
        // 48 triangles instead of Unity's 760-triangle sphere, instanced in one draw.
        const int rings = 4, sides = 8;
        var vertices = new Vector3[(rings + 1) * sides]; var normals = new Vector3[vertices.Length];
        var triangles = new int[rings * sides * 6]; int ti = 0;
        for (int y = 0; y <= rings; y++)
        {
            float theta = y * Mathf.PI / rings;
            for (int x = 0; x < sides; x++)
            {
                float a = x * Mathf.PI * 2 / sides; int i = y * sides + x;
                normals[i] = new Vector3(Mathf.Sin(theta) * Mathf.Cos(a), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(a));
                vertices[i] = normals[i] * .5f;
                if (y == rings) continue;
                int j = y * sides + (x + 1) % sides;
                triangles[ti++] = i; triangles[ti++] = j; triangles[ti++] = i + sides;
                triangles[ti++] = j; triangles[ti++] = j + sides; triangles[ti++] = i + sides;
            }
        }
        var mesh = new Mesh { name = "Shared nutrient organelle" }; mesh.vertices = vertices; mesh.normals = normals; mesh.triangles = triangles;
        mesh.RecalculateBounds(); mesh.UploadMeshData(true); return mesh;
    }

    void RenderFood()
    {
        if (!foodMat || !nutrientMesh) return;
        int count = 0;
        for (int i = 0; i < food.Count; i++)
        {
            var f = food[i]; if (!f.gameObject.activeSelf) continue;
            float pulse = 1f + Mathf.Sin(Time.time * 2.2f + i * 2.4f) * .09f;
            float scale = (i == CystIndex ? .66f : .22f) * pulse;
            foodMatrices[count] = Matrix4x4.TRS(f.position, Quaternion.identity, Vector3.one * scale);
            foodColors[count] = i == CystIndex ? new Vector4(1f, .76f, .18f, 1) : (Vector4)foodCol[i]; count++;
        }
        foodBlock.SetVectorArray("_Color", foodColors);
        if (SystemInfo.supportsInstancing)
            Graphics.DrawMeshInstanced(nutrientMesh, 0, foodMat, foodMatrices, count, foodBlock, ShadowCastingMode.Off, false, 0, cam, LightProbeUsage.Off);
        else
        {
            for (int i = 0; i < count; i++)
            {
                mpb.Clear(); mpb.SetColor("_Color", foodColors[i]);
                Graphics.DrawMesh(nutrientMesh, foodMatrices[i], foodMat, 0, cam, 0, mpb, ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
            }
        }
        if (cystHalo)
        {
            cystHalo.enabled = cystT > 0 && playing;
            if (cystHalo.enabled)
            {
                cystHalo.transform.position = food[CystIndex].position + Vector3.down * .25f;
                cystHalo.transform.localScale = Vector3.one * (1.15f + Mathf.Sin(Time.time * 3f) * .12f);
            }
        }
    }

    void OnDestroy()
    {
        if (foodMat) Destroy(foodMat); if (nutrientMesh) Destroy(nutrientMesh);
        if (cystHalo) Destroy(cystHalo.gameObject);
        if (microcosm) Destroy(microcosm.gameObject);
        foreach (var f in food) if (f) Destroy(f.gameObject);
    }
}
