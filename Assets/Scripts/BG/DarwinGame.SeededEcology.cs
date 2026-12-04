using System;
using BatGizmo;
using UnityEngine;
using UnityEngine.UI;

public partial class DarwinGame
{
    public enum SeededEcologyResult { None, Complete, Eaten, Starved, TimeLimit, Abandoned }

    BGChallengeDescriptor? seededEcologySelection;
    SpermvilleEcologyPlan seededEcology;
    Vector3 seededVisitOrigin;
    readonly int[] seededNutrientRespawns = new int[SpermvilleEcologyPlan.Nutrients];
    readonly int[] seededCreatureRespawns = new int[SpermvilleEcologyPlan.Creatures];
    bool seededIngress, seededCystOpened;
    readonly SpermvilleEcologyClock seedClock = new SpermvilleEcologyClock();
    Func<Vector3> seedFixtureInput;
    int seedFixtureVisualSalt;
    static readonly bool SeedFixtureAllowsBackground = BG.HasArg("-bgautotest") && BG.HasArg("-darwinseedcheck");
    float seededActiveSeconds, seededSegmentStart;
    RectTransform seededResultLayer;
    int seededVisitsCompleted, seededMilestones, seededMilestoneResumes, seededNearMisses;
    SeededEcologyResult seededResult;
    internal event Action<SeededEcologyResult> SeededEcologyEnded;

    public SpermvilleEcologyPlan ActiveSeededEcology => seededEcology;
    public SeededEcologyResult LastSeededEcologyResult => seededResult;
    public override bool PacingActive => seededEcology == null || playing && !choosing && !lineageMilestonePending;
    public override float? MilestoneActiveSecondsOverride => seededEcology != null && playing && !choosing
        ? seededActiveSeconds - seededSegmentStart : null;
    bool SeededForeground => SeedFixtureAllowsBackground || Application.isFocused;

    /// <summary>Select a local seed rehearsal. Calendar progression is handled separately.</summary>
    public bool SelectSeededEcology(BGChallengeDescriptor descriptor)
    {
        if (!BGShell.I || BGShell.I.Current != BGShell.State.Menu ||
            descriptor.GameId != SpermvilleEcologyPlan.GameId) return false;
        seededEcologySelection = descriptor;
        return true;
    }

    bool StartSeededEcology()
    {
        if (!seededEcologySelection.HasValue) return false;
        BGRun.Abort();
        seededEcology = new SpermvilleEcologyPlan(seededEcologySelection.Value);
        seedClock.Suspend();
        seededActiveSeconds = seededSegmentStart = 0;
        seededVisitsCompleted = seededMilestones = seededMilestoneResumes = seededNearMisses = 0;
        seededResult = SeededEcologyResult.None;
        flow?.HideHand();
        flow = null;
        gen1EatenAtEnd = 0;
        player.t.gameObject.SetActive(true);
        player.alive = true;
        player.size = startSize = 1;
        player.vel = Vector3.zero;
        player.t.position = new Vector3(0, player.t.position.y, 0);
        player.t.rotation = Quaternion.identity;
        player.t.localScale = Vector3.one;
        cam.transform.position = new Vector3(0, camH, 0);
        player.visual.ResetMotion();
        worldSeed = seededEcology.VisualSeed(0);
        playing = true;
        StartGen(1);
        return true;
    }

    void ClearSeededEcology()
    {
        if (seededResultLayer) Destroy(seededResultLayer.gameObject);
        seededResultLayer = null;
        if (seededEcology != null && seededResult == SeededEcologyResult.None)
            EndSeededEcology(SeededEcologyResult.Abandoned, false);
        seededEcology = null;
    }

    void EndSeededEcology(SeededEcologyResult result, bool showCard = true)
    {
        if (seededEcology == null || seededResult != SeededEcologyResult.None) return;
        seededResult = result;
        seedClock.Suspend();
        playing = false;
        choosing = false;
        drag = false;
        botDir = inputDir = Vector3.zero;
        SeededEcologyEnded?.Invoke(result);
        if (!showCard || !BGShell.I) return;
        var shell = BGShell.I;
        // The shell closes its modals on Resume. Keep this result with the game,
        // like the mutation chooser, so Resume can reveal the same controls.
        seededResultLayer = BGUI.Rect(shell.Root, "Seeded ecology result");
        BGUI.Stretch(seededResultLayer);
        var backdrop = seededResultLayer.gameObject.AddComponent<Image>();
        backdrop.color = new Color(0, .05f, .03f, .76f);
        var p = BGUI.Panel(seededResultLayer, BGUI.PanelCol).rectTransform;
        BGUI.Place(p, new Vector2(.5f, .5f), new Vector2(860, 850), Vector2.zero);
        string title = result == SeededEcologyResult.Complete ? BGLoc.T("evolve", "EVOLUTION!") :
            result == SeededEcologyResult.TimeLimit ? BGLoc.T("game_over", "GAME OVER") : GameOverTitle;
        var heading = BGUI.Label(p, title, 66, BGUI.Accent);
        BGUI.Place(heading.rectTransform, new Vector2(.5f, .5f), new Vector2(780, 130), new Vector2(0, 282));
        var details = BGUI.Label(p, ResultsExtra(), 40, BGUI.TextDim);
        BGUI.Place(details.rectTransform, new Vector2(.5f, .5f), new Vector2(760, 150), new Vector2(0, 126));
        float y = -430;
        BGShell.AddBtn(p, BGLoc.T("restart", "RESTART"), BGUI.Accent, "restart", ref y,
            () => { CleanupRun(); shell.StartRun(); });
        BGShell.AddBtn(p, BGLoc.T("home", "HOME"), BGUI.PanelCol, "home", ref y, () => shell.ShowMenu());
    }

    void OnApplicationFocus(bool focused)
    {
        if (seededEcology == null || SeedFixtureAllowsBackground) return;
        seedClock.Suspend();
        if (!focused) { drag = false; inputDir = botDir = Vector3.zero; }
    }

    void ResumeSeededMilestone()
    {
        seededMilestoneResumes++;
        seededSegmentStart = seededActiveSeconds;
        seedClock.Suspend();
    }

    int SeededVisitIndex => gen - 1;
    int SeededVisualSeed => seededEcology.VisualSeed(SeededVisitIndex) ^ seedFixtureVisualSalt;
    SpermvilleEcologyPlan.Visit SeededVisit => seededEcology[SeededVisitIndex];

    static Vector3 Water(System.Numerics.Vector2 point) => new Vector3(point.X, 0, point.Y);
    static Vector3 Water(SpermvilleEcologyPlan.Point point) => Water(point.WaterPosition);

    void BeginSeededVisit()
    {
        var visit = SeededVisit;
        habitat = (int)visit.Habitat;
        encounterMask |= 1 << habitat;
        genAge = thinkClock = foodChainClock = 0;
        graceT = 3;
        cystT = 0;
        bloomActive = habitat == 1;
        genFoodStart = foodEaten;
        shoalMeals = evadedLunges = 0;
        currentRide = 0;
        cystThisGen = seededCystOpened = seededIngress = false;
        currentDir = Water(visit.CurrentDirection);
        seededVisitOrigin = player.t.position;
        bloomCenter = seededVisitOrigin + Water(visit.Food[SpermvilleEcologyPlan.StartingNutrients]);
        Array.Clear(seededNutrientRespawns, 0, seededNutrientRespawns.Length);
        Array.Clear(seededCreatureRespawns, 0, seededCreatureRespawns.Length);
        for (int i = 0; i < visit.Food.Length; i++)
        {
            food[i].position = seededVisitOrigin + Water(visit.Food[i]);
            food[i].gameObject.SetActive(true);
        }
        food[CystIndex].gameObject.SetActive(false);
        for (int i = 0; i < visit.Prey.Length; i++)
        {
            var prey = visit.Prey[i];
            PlaceSeededCreature(npcs[i], seededVisitOrigin + Water(prey.Position),
                Water(prey.Heading), prey.SizePercent * .01f, prey.Species, false);
        }
        var hunter = npcs[SpermvilleEcologyPlan.Creatures - 1];
        hunter.alive = false;
        hunter.swallowedBy = null;
        hunter.t.gameObject.SetActive(false);
    }

    void PlaceSeededCreature(B n, Vector3 position, Vector3 heading, float size, int species, bool hunter)
    {
        n.t.position = position;
        n.t.rotation = Quaternion.LookRotation(heading.normalized);
        n.t.localScale = Vector3.one * size;
        n.t.gameObject.SetActive(true);
        n.alive = true;
        n.swallowedBy = null;
        n.size = size;
        n.vel = Vector3.zero;
        n.wander = n.desired = heading;
        n.wanderT = 1.3f + (n.id % 5) * .31f;
        n.fleeDur = n.fleeRest = n.stateT = 0;
        n.brainT = hunter ? 0 : n.id * .006f;
        n.huntState = 0;
        n.swimMult = hunter ? .7f : .52f;
        n.species = species;
        n.formidable = hunter;
        n.col = hunter ? new Color(.86f, .29f, .31f) : new Color(.29f, .74f, .59f);
        n.visual.SetEcologyStyle(species);
        n.visual.ResetMotion();
        Tint(n, n.col);
        if (n.trail) n.trail.Clear();
    }

    void RespawnSeededCreature(B creature)
    {
        if (creature.id == SpermvilleEcologyPlan.Creatures - 1)
        {
            creature.swallowedBy = null;
            creature.alive = false;
            creature.t.gameObject.SetActive(false);
            return;
        }
        var prey = SeededVisit.Prey[creature.id];
        var offset = seededEcology.Respawn(SeededVisitIndex, creature.id, ++seededCreatureRespawns[creature.id], false);
        PlaceSeededCreature(creature, player.t.position + Water(offset), Water(prey.Heading),
            prey.SizePercent * .01f, prey.Species, false);
    }

    void RespawnSeededFood(int i)
    {
        if (i == CystIndex)
        {
            // The one timed cyst stays where it opened until capture/expiry.
            if (cystT <= 0) food[i].gameObject.SetActive(false);
            return;
        }
        var offset = seededEcology.Respawn(SeededVisitIndex, i, ++seededNutrientRespawns[i], true);
        food[i].position = player.t.position + Water(offset);
        food[i].gameObject.SetActive(true);
    }

    Vector3 SeededCurrentAt(Vector3 position)
    {
        var relative = position - seededVisitOrigin;
        return Water(SeededVisit.Current(new System.Numerics.Vector2(relative.x, relative.z), genAge));
    }

    void TickSeededVisit(float dt)
    {
        var visit = SeededVisit;
        if (!seededIngress && genAge * 1000 >= visit.HunterAtMilliseconds)
        {
            seededIngress = true;
            var offset = Water(visit.HunterOffset);
            PlaceSeededCreature(npcs[SpermvilleEcologyPlan.Creatures - 1], player.t.position + offset,
                -offset.normalized, player.size * SpermvilleEcologyPlan.IngressRatio(gen),
                habitat == 2 ? 3 : 0, true);
        }
        if (!seededCystOpened && visit.CystAtMilliseconds > 0 && genAge * 1000 >= visit.CystAtMilliseconds)
        {
            seededCystOpened = true;
            cystT = SpermvilleEcologyPlan.CystSeconds;
            food[CystIndex].position = player.t.position + Water(visit.CystOffset);
            food[CystIndex].gameObject.SetActive(true);
        }
        if (cystT > 0)
        {
            cystT = Mathf.Max(0, cystT - dt);
            if (cystT <= 0) food[CystIndex].gameObject.SetActive(false);
        }
        if (habitat == 2 && SpermvilleEcologyPlan.IsCurrentRide(SeededCurrentAt(player.t.position).magnitude, player.vel.sqrMagnitude))
            currentRide += dt;
        thinkClock -= dt;
        if (thinkClock <= 0) { thinkClock = .16f; UpdatePlayerAttention(); }
    }
}
