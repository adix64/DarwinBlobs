// Darwin-only integration fixture. Requires BOTH -darwinlivingtest and -bgautotest:
// the latter selects the SDK's isolated save directory before any game bootstrap runs.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BatGizmo;
using Unity.Profiling;
using UnityEngine;

[DefaultExecutionOrder(10000)] // Observe after DarwinBlobVisual.LateUpdate, including screenshot frames.
public sealed class DarwinLivingTest : MonoBehaviour
{
    [Serializable] public sealed class Run
    {
        public int seed, generation, eaten, encounterMask, hunterTells, hunterLunges, bloomCollected;
        public float seconds;
        public bool finite, visible, naturallyEvolved;
    }
    [Serializable] public sealed class Habitat
    {
        public int generation, encounter;
        public float currentStrength;
        public bool finite;
    }
    [Serializable] public sealed class Performance
    {
        public string platform, cpu, gpu, graphicsApi, limitation = "Desktop measurements only; no Redmi Note 10 or other physical Android device was tested.";
        public int width, height, samples, maxDrawCalls, maxTriangles, gen0Collections, gen1Collections, gen2Collections;
        public bool profiled, drawCounterAvailable, triangleCounterAvailable, gcCounterAvailable;
        public float duration, meanFrameMs, medianFrameMs, p95FrameMs, p99FrameMs, meanFps, framesOver16_7Percent, framesOver33_3Percent;
        public long maxGcBytesInFrame, totalRecordedGcBytes;
    }
    [Serializable] public sealed class AnimationObservation
    {
        public int frames, steadyFrames, slowFrames, missedFrames;
        public bool allFinite = true;
        public float maxLength, maxSteadyFrameStep, maxSlowFrameStep, largestRawFrameSeconds;
    }
    [Serializable] public sealed class Report
    {
        public int fails, runtimeErrors;
        public string mode;
        public bool naturalRunsExecuted;
        public List<string> checks = new List<string>();
        public List<Run> runs = new List<Run>();
        public List<Habitat> habitats = new List<Habitat>();
        public Performance performance = new Performance();
        public AnimationObservation animation = new AnimationObservation();
    }

    static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    readonly Report report = new Report();
    readonly List<float> frameMs = new List<float>(24000);
    ProfilerRecorder drawCalls, triangles, gcBytes;
    string output, normalSaveHash, normalBackupHash;
    DarwinGame game;
    int gc0, gc1, gc2;
    bool profiling;
    bool observingTail;
    DarwinBlobVisual observedVisual;
    Vector3 observedLastTip;
    int observedLastFrame = -1;
    static BGShell Shell => BGShell.I;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook()
    {
        if (!BG.HasArg("-darwinlivingtest")) return;
        // Suppress the general SDK harness: this fixture owns play and timing.
        BGAutoTest.Started = true;
        var host = new GameObject("Darwin living ecosystem verification");
        DontDestroyOnLoad(host); host.AddComponent<DarwinLivingTest>();
    }

    IEnumerator Start()
    {
        Application.runInBackground = true;
        if (!BG.HasArg("-bgautotest"))
        {
            Debug.LogError("BG_RESULT darwin_living FAIL requires_-bgautotest_to_protect_normal_save");
            Application.Quit(2); yield break;
        }
        normalSaveHash = FileHash(Path.Combine(Application.persistentDataPath, "bgsave.json"));
        normalBackupHash = FileHash(Path.Combine(Application.persistentDataPath, "bgsave.bak"));
        Application.logMessageReceived += OnLog;
        output = BG.ArgValue("-bgshots", Path.Combine(Application.persistentDataPath, "BGAutoTest", "darwin_living"));
        Directory.CreateDirectory(output);
        for (float t = 0; !Shell && t < 20f; t += Time.unscaledDeltaTime) yield return null;
        Check("darwin_shell_created", Shell && Shell.Game is DarwinGame);
        if (!Shell || !(Shell.Game is DarwinGame)) { Finish(); yield break; }
        game = (DarwinGame)Shell.Game;
        BGSave.WipeAll(); BGSettings.Load(); BGTutorial.SkipAll = true;
        // These values represent an established lineage's permanent data, not run power.
        BGSave.SetString("darwin.living.sentinel", "retained-generation-and-mutation-test");
        BGSave.SetInt("coins", 1729); BGEconomy.Grant("sp_coral"); BGEconomy.Equip("species", "sp_coral");
        BGSave.Flush();
        yield return new WaitForSecondsRealtime(1f);
        bool targetsOnly = BG.HasArg("-darwinlivingtargetsonly");
        report.mode = targetsOnly ? "targeted-only; ordinary runs skipped; performance not profiled" : "full; ordinary runs and desktop profile included";
        if (!targetsOnly)
        {
            report.naturalRunsExecuted = true;
            StartCounters();
            yield return NaturalRuns();
            EndCounters();
        }
        yield return HabitatChecks();
        yield return ProgressionChecks();
        yield return EnvironmentChecks();
        yield return NutrientRenderCheck();
        yield return AnimationChecks();
        yield return FlowChecks();
        CheckMaterials();
        Check("normal_save_untouched", normalSaveHash == FileHash(Path.Combine(Application.persistentDataPath, "bgsave.json"))) ;
        Check("normal_save_backup_untouched", normalBackupHash == FileHash(Path.Combine(Application.persistentDataPath, "bgsave.bak")));
        Check("no_runtime_errors", report.runtimeErrors == 0, "errors=" + report.runtimeErrors);
        yield return Shot("final_ecosystem");
        Finish();
    }

    IEnumerator NaturalRuns()
    {
        float limit = 100f;
        if (float.TryParse(BG.ArgValue("-darwinlivingseconds", ""), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var parsed)) limit = Mathf.Clamp(parsed, 20f, 240f);
        int generationLimit = 4;
        if (int.TryParse(BG.ArgValue("-darwinlivinggeneration", ""), out var parsedGeneration)) generationLimit = Mathf.Clamp(parsedGeneration, 2, 12);
        int evolutions = 0;
        foreach (int seed in new[] { 731, 732, 733 })
        {
            ResetToMenu(); UnityEngine.Random.InitState(seed); Shell.StartRun();
            float age = 0; bool finite = true, visible = true; int maxGen = 1, shotGen = 0;
            while (game.DiagnosticPlaying && Shell.Current == BGShell.State.Playing && age < limit && maxGen < generationLimit)
            {
                game.BotTick();
                float dt = Time.unscaledDeltaTime; age += dt;
                finite &= game.DiagnosticFinite;
                visible &= game.DiagnosticPlayerVisual && game.DiagnosticPlayerVisual.gameObject.activeInHierarchy;
                maxGen = Mathf.Max(maxGen, game.DiagnosticGeneration);
                if (age > 4f && !game.DiagnosticChoosing && Time.timeScale > .99f && Time.timeScale < 1.01f) SampleFrame(dt);
                if (game.DiagnosticGeneration != shotGen && !game.DiagnosticChoosing && age > 1f)
                {
                    shotGen = game.DiagnosticGeneration;
                    yield return Shot("natural_" + seed + "_generation_" + shotGen);
                }
                yield return null;
            }
            var result = new Run
            {
                seed = seed, generation = maxGen, eaten = game.DiagnosticEaten, encounterMask = game.DiagnosticEncounterMask,
                hunterTells = game.DiagnosticHunterTells, hunterLunges = game.DiagnosticHunterLunges,
                bloomCollected = game.DiagnosticBloomCollected, seconds = age, finite = finite, visible = visible, naturallyEvolved = maxGen > 1
            };
            if (result.naturallyEvolved) evolutions++;
            report.runs.Add(result);
            Check("natural_run_finite_" + seed, finite, "generation=" + maxGen + " eaten=" + result.eaten + " seconds=" + age.ToString("0.0"));
            Check("natural_player_remains_visible_" + seed, visible);
        }
        // Survival is deliberately not guaranteed. The lower bound catches an impossible opening.
        Check("natural_evolution_reachable", evolutions > 0, "evolved_runs=" + evolutions + "/3; no food, size or mutations granted");
    }

    IEnumerator HabitatChecks()
    {
        int mask = 0;
        for (int generation = 1; generation <= 6; generation++)
        {
            ResetToMenu(); UnityEngine.Random.InitState(900 + generation); Shell.StartRun();
            Invoke(game, "StartGen", generation);
            yield return null;
            var h = new Habitat { generation = generation, encounter = game.DiagnosticEncounter,
                currentStrength = game.DiagnosticCurrentStrength, finite = game.DiagnosticFinite };
            report.habitats.Add(h); mask |= 1 << h.encounter;
            Check("habitat_" + generation, h.finite && h.encounter == generation - 1,
                "encounter=" + h.encounter + " current=" + h.currentStrength.ToString("0.00"));
            // Movement in a paused world must not consume generation time or update the current.
            for (float age = 0; age < 2.2f; age += Time.unscaledDeltaTime)
            { game.BotTick(); yield return null; }
            if (generation == 3) Check("current_changes_movement_space", game.DiagnosticCurrentStrength > .01f);
            yield return Shot("habitat_" + generation);
        }
        Check("six_distinct_habitats", mask == 63, "mask=" + mask);

        ResetToMenu(); Shell.StartRun(); Invoke(game, "StartGen", 4);
        Set(game, "runAge", 30f); Set(game, "graceT", 0f); Set(game, "spikesLeft", 8);
        Set(game, "botActive", true); Set(game, "botDir", Vector3.zero);
        var player = Field(game, "player"); var pt = (Transform)Field(player, "t");
        var list = (IList)Field(game, "npcs");
        object hunter = null;
        foreach (var npc in list)
        {
            var t = (Transform)Field(npc, "t");
            t.position = pt.position + Vector3.right * (45f + list.IndexOf(npc));
            Set(npc, "alive", false); t.gameObject.SetActive(false);
            if ((float)Field(npc, "size") > (float)Field(player, "size") * 1.15f) hunter = npc;
        }
        if (hunter != null)
        {
            var ht = (Transform)Field(hunter, "t");
            Set(hunter, "alive", true); ht.gameObject.SetActive(true);
            Set(hunter, "species", 4); Set(hunter, "huntState", 0); Set(hunter, "brainT", 0f);
            ht.position = pt.position + Vector3.forward * 3.2f; Set(hunter, "vel", Vector3.zero);
            int tells = game.DiagnosticHunterTells, lunges = game.DiagnosticHunterLunges;
            for (float age = 0; age < 5f && game.DiagnosticPlaying; age += Time.unscaledDeltaTime) yield return null;
            Check("hunter_telegraphs_before_lunging", game.DiagnosticHunterTells > tells && game.DiagnosticHunterLunges > lunges,
                "tells=" + (game.DiagnosticHunterTells - tells) + " lunges=" + (game.DiagnosticHunterLunges - lunges));
            yield return Shot("hunter_commitment");
        }
        else Check("hunter_telegraphs_before_lunging", false, "no large hunter present in hunter habitat");

        ResetToMenu(); Shell.StartRun(); Invoke(game, "StartGen", 2); Invoke(game, "OpenCyst");
        var cyst = game.DiagnosticBloomTarget;
        Check("golden_cyst_opens_real_target", cyst != null);
        if (cyst)
        {
            player = Field(game, "player"); pt = (Transform)Field(player, "t");
            foreach (Transform nutrient in (IList)Field(game, "food"))
                if (nutrient != cyst) nutrient.gameObject.SetActive(false);
            foreach (var npc in (IList)Field(game, "npcs"))
            { Set(npc, "alive", false); ((Transform)Field(npc, "t")).gameObject.SetActive(false); }
            float oldSize = (float)Field(game, "targetSize") + .1f;
            Set(player, "size", oldSize);
            int oldCollected = game.DiagnosticBloomCollected;
            Set(game, "genT", 40f); Set(game, "botActive", false); Set(game, "botDir", Vector3.zero); Set(game, "inputDir", Vector3.zero);
            Set(game, "genAge", game.DiagnosticMinimumStageSeconds);
            Set(player, "vel", Vector3.zero);
            yield return null; yield return null;
            Check("growth_alone_requires_habitat_discovery", !game.DiagnosticObjectiveReady && !game.DiagnosticChoosing
                && (float)Field(player, "size") >= (float)Field(game, "targetSize"));
            Set(player, "vel", Vector3.zero); pt.position = cyst.position;
            yield return null; yield return null;
            Check("golden_cyst_grants_growth_and_time", game.DiagnosticBloomCollected == oldCollected + 1
                && (float)Field(player, "size") > oldSize + .05f && (float)Field(game, "genT") > 46f
                && !game.DiagnosticBloomTarget, "collected=" + game.DiagnosticBloomCollected + " timer=" + ((float)Field(game, "genT")).ToString("0.00"));
            Check("real_cyst_discovery_unlocks_evolution", game.DiagnosticObjectiveReady && game.DiagnosticChoosing && game.DiagnosticGeneration == 2);
        }

        ResetToMenu(); Shell.StartRun(); player = Field(game, "player");
        Set(player, "size", 1.8f); Invoke(game, "StartGen", 2);
        Check("generation_magnification_preserves_lineage", Mathf.Abs((float)Field(player, "size") - 1f) < .0001f
            && Mathf.Abs((float)Field(game, "lineageScale") - 1.8f) < .0001f
            && game.ResultsExtra().Contains(1.8f.ToString("0.0")), game.ResultsExtra());

        ResetToMenu(); Shell.StartRun(); Set(game, "botActive", false); PrimeEvolution(); Invoke(game, "Evolve");
        yield return new WaitForSecondsRealtime(.45f);
        var cards = (RectTransform)Field(game, "cardLayer");
        bool hadCards = game.DiagnosticChoosing && cards && cards.gameObject.activeSelf;
        Shell.Pause(); yield return new WaitForSecondsRealtime(.2f);
        bool hidCards = cards && !cards.gameObject.activeSelf;
        Shell.Resume(); yield return new WaitForSecondsRealtime(.2f);
        Check("pause_preserves_mutation_choice", hadCards && hidCards && game.DiagnosticChoosing && cards && cards.gameObject.activeSelf && Time.timeScale == 0);
        // Dismiss using the real card callback, then verify transition retains magnification.
        if (cards)
        {
            var button = cards.GetComponentInChildren<UnityEngine.UI.Button>();
            if (button) button.onClick.Invoke();
        }
        yield return null;
        Check("mutation_choice_resumes_next_generation", !game.DiagnosticChoosing && game.DiagnosticGeneration == 2 && Time.timeScale == 1);
    }

    IEnumerator EnvironmentChecks()
    {
        ResetToMenu(); Shell.StartRun(); game.enabled = false;
        var field = FindAnyObjectByType<DarwinMicrocosm>();
        Check("living_environment_supported", field && field.DiagnosticSupported && field.DiagnosticFinite);
        if (!field) { game.enabled = true; yield break; }
        var shake = Camera.main ? Camera.main.GetComponent<BGShake>() : null;
        bool wasShaking = shake && shake.enabled;
        if (shake) shake.enabled = false;
        Check("background_resource_budget", field.DiagnosticDraws == 1 && field.DiagnosticShaderSamples <= 8 && field.DiagnosticTextureBytes < 2 * 1024 * 1024,
            "draws=" + field.DiagnosticDraws + " textureBytes=" + field.DiagnosticTextureBytes + " textureReads=" + field.DiagnosticShaderSamples);
        Check("restored_cells_use_filtered_high_resolution_mips", field.DiagnosticAtlasSize >= 512 && field.DiagnosticFiltered);
        var hidden = new List<Renderer>();
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.transform.IsChildOf(field.transform))
            { renderer.enabled = false; hidden.Add(renderer); }
        Shell.Root.gameObject.SetActive(false);
        // Settle habitat color/origin immediately, so this compares continuous motion,
        // rather than mistaking the previous generation's palette crossfade for life.
        field.SetHabitat(field.DiagnosticSeed, field.DiagnosticGeneration, field.DiagnosticEncounter, true);
        field.Tick(0); yield return new WaitForEndOfFrame();
        var first = ScreenCapture.CaptureScreenshotAsTexture();
        first.name = "Living test first microscope sample";
        File.WriteAllBytes(Path.Combine(output, "microscope_fixed_camera_a.png"), first.EncodeToPNG());
        float startClock = field.DiagnosticClock;
        for (float age = 0; age < 1.6f; age += Time.deltaTime) { field.Tick(Time.deltaTime); yield return null; }
        yield return new WaitForEndOfFrame();
        var second = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, "microscope_fixed_camera_b.png"), second.EncodeToPNG());
        Color32[] a = first.GetPixels32(), b = second.GetPixels32();
        double difference = 0; int changed = 0;
        for (int i = 0; i < a.Length && i < b.Length; i++)
        {
            int delta = Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            difference += delta; if (delta > 2) changed++;
        }
        float mean = (float)(difference / Math.Max(1, a.Length * 3));
        float changedPercent = changed * 100f / Mathf.Max(1, a.Length);
        Check("fixed_camera_environment_visibly_animates", field.DiagnosticClock - startClock > 1f && mean > .03f && changedPercent > 1f,
            "meanRGBByteDelta=" + mean.ToString("0.000") + " changedPixels=" + changedPercent.ToString("0.0") + "%");
        Destroy(first); Destroy(second);
        foreach (var renderer in hidden) if (renderer) renderer.enabled = true;
        if (shake) shake.enabled = wasShaking;
        Shell.Root.gameObject.SetActive(true); game.enabled = true;
    }

    IEnumerator AnimationChecks()
    {
        ResetToMenu(); Shell.StartRun(); game.enabled = false;
        var visual = game.DiagnosticPlayerVisual; var root = visual.transform;
        bool threeTailReplacement = false;
        foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            if (renderer.name.Contains("Three swimming flagella")) threeTailReplacement = true;
        Check("single_membrane_flagellum_without_appended_strands", !threeTailReplacement
            && root.Find("PlayerMesh").GetComponent<Renderer>().sharedMaterial.HasProperty("_Tail3"));
        root.position = new Vector3(0, root.position.y, 0); root.rotation = Quaternion.identity;
        var camera = Camera.main; Vector3 cameraPosition = camera.transform.position;
        var shake = camera.GetComponent<BGShake>(); bool wasShaking = shake && shake.enabled;
        if (shake) shake.enabled = false;
        float cameraHeight = Mathf.Max(4f, cameraPosition.y - root.position.y) * .78f;
        camera.transform.position = root.position + Vector3.up * cameraHeight;
        var microcosm = FindAnyObjectByType<DarwinMicrocosm>(); if (microcosm) microcosm.Tick(0);
        var npcs = (IList)Field(game, "npcs"); var npcActive = new bool[npcs.Count];
        for (int i = 0; i < npcs.Count; i++)
        {
            var npc = (Transform)Field(npcs[i], "t"); npcActive[i] = npc.gameObject.activeSelf; npc.gameObject.SetActive(false);
        }
        Shell.Root.gameObject.SetActive(false);
        Directory.CreateDirectory(Path.Combine(output, "animation_motion"));
        visual.ResetMotion(); visual.State(Vector3.zero, 1f, new Color(.4f, .9f, .6f));
        yield return HoldLook(visual, root.position + new Vector3(-5f, 0, 1f), .85f);
        Vector3 left = visual.DiagnosticGazeDirection;
        yield return HoldLook(visual, root.position + new Vector3(5f, 0, 1f), .85f);
        Vector3 right = visual.DiagnosticGazeDirection;
        Check("gaze_tracks_world_targets", Finite(left) && Finite(right) && right.x - left.x > .4f,
            "left=" + left.ToString("F2") + " right=" + right.ToString("F2"));
        yield return Shot("curious_eyes");
        // Leave room for the complete sideways tail after the ninety-degree turn.
        cameraHeight = Mathf.Max(cameraHeight, 5.2f / Mathf.Max(.1f, camera.aspect * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f)));
        int blinkStart = visual.DiagnosticBlinkCount;
        observedVisual = visual; observedLastFrame = -1; observingTail = true;
        float cornerLag = 0;
        int motionFrame = 0; float nextMotionFrame = 0;
        for (float age = 0; age < 9f; age += Time.deltaTime)
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            Vector3 velocity = age < 2f ? Vector3.forward * (4f * Mathf.Clamp01(age / .8f))
                : age < 4f ? Vector3.right * 4f
                : age < 5f ? Vector3.left * 4f
                : age < 6f ? Vector3.left * Mathf.Max(0, 4f - (age - 5f) * 4f) : Vector3.zero;
            root.position += velocity * dt;
            // Match Move()'s actual turn response. Teleporting the root by 180 degrees
            // in one frame is a debug transform discontinuity, not a player input turn.
            if (velocity.sqrMagnitude > .01f) root.rotation = Quaternion.Slerp(root.rotation, Quaternion.LookRotation(velocity), dt * 8f);
            camera.transform.position = root.position + Vector3.up * cameraHeight;
            if (microcosm) microcosm.Tick(dt);
            visual.State(velocity, 1f, new Color(.4f, .9f, .6f));
            yield return null;
            Vector3 tip = visual.DiagnosticTailTip;
            if (age > 2.04f && age < 2.18f) cornerLag = Mathf.Max(cornerLag, Vector3.Dot(root.position - tip, Vector3.forward));
            if (age > 2.1f && age < 2.1f + dt) yield return Shot("turn_history");
            if (age > 4.08f && age < 4.08f + dt) yield return Shot("hairpin_history");
            if (age >= nextMotionFrame)
            {
                yield return Shot("animation_motion/f_" + motionFrame.ToString("00"));
                motionFrame++; nextMotionFrame += .6f;
            }
        }
        observingTail = false;
        var observation = report.animation;
        Check("flagella_history_initialized", visual.DiagnosticHistoryReady && visual.DiagnosticHistorySamples > 3,
            "samples=" + visual.DiagnosticHistorySamples);
        Check("tail_observer_covers_rendered_frames", observation.steadyFrames >= 180 && observation.missedFrames == 0,
            "steady=" + observation.steadyFrames + " slow=" + observation.slowFrames + " missed=" + observation.missedFrames
            + " maxSlowStep=" + observation.maxSlowFrameStep.ToString("0.00") + " largestRawDt=" + observation.largestRawFrameSeconds.ToString("0.000"));
        Check("flagella_finite_and_bounded", observation.allFinite && observation.maxLength > .35f && observation.maxLength < 8f && observation.maxSteadyFrameStep < 2f,
            "maxLength=" + observation.maxLength.ToString("0.00") + " maxSteadyFrameStep=" + observation.maxSteadyFrameStep.ToString("0.00"));
        Check("flagella_retains_turn_history", cornerLag > .15f, "old_direction_lag=" + cornerLag.ToString("0.00"));
        Check("natural_blink_occurs", visual.DiagnosticBlinkCount > blinkStart,
            "blinks=" + (visual.DiagnosticBlinkCount - blinkStart));
        yield return Shot("idle_settle");
        yield return Shot("animation_motion/f_" + motionFrame.ToString("00"));
        camera.transform.position = cameraPosition;
        for (int i = 0; i < npcs.Count; i++) ((Transform)Field(npcs[i], "t")).gameObject.SetActive(npcActive[i]);
        if (shake) shake.enabled = wasShaking;
        Shell.Root.gameObject.SetActive(true);
        game.enabled = true;
    }

    void LateUpdate()
    {
        if (!observingTail || !observedVisual) return;
        var observation = report.animation;
        Vector3 tip = observedVisual.DiagnosticTailTip;
        observation.frames++; observation.allFinite &= Finite(tip);
        observation.maxLength = Mathf.Max(observation.maxLength, Vector3.Distance(observedVisual.transform.position, tip));
        float rawDt = Time.unscaledDeltaTime;
        observation.largestRawFrameSeconds = Mathf.Max(observation.largestRawFrameSeconds, rawDt);
        if (observedLastFrame >= 0)
        {
            bool consecutive = Time.frameCount == observedLastFrame + 1;
            float distance = Vector3.Distance(observedLastTip, tip);
            if (!consecutive) observation.missedFrames += Mathf.Max(1, Time.frameCount - observedLastFrame - 1);
            // PNG readback / packaging contention can stall a frame. Keep spatial/finite
            // bounds on every frame, and report those raw stalls separately from 60 Hz motion.
            if (consecutive && rawDt > 0 && rawDt <= .05f)
            {
                observation.steadyFrames++;
                observation.maxSteadyFrameStep = Mathf.Max(observation.maxSteadyFrameStep, distance);
            }
            else
            {
                observation.slowFrames++;
                observation.maxSlowFrameStep = Mathf.Max(observation.maxSlowFrameStep, distance);
            }
        }
        observedLastTip = tip; observedLastFrame = Time.frameCount;
    }

    IEnumerator NutrientRenderCheck()
    {
        ResetToMenu(); Shell.StartRun(); game.enabled = false;
        var camera = Camera.main; var field = FindAnyObjectByType<DarwinMicrocosm>();
        var shake = camera.GetComponent<BGShake>(); bool wasShaking = shake && shake.enabled;
        if (shake) shake.enabled = false;
        var hidden = new List<Renderer>();
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.transform.IsChildOf(field.transform))
            { renderer.enabled = false; hidden.Add(renderer); }
        Shell.Root.gameObject.SetActive(false);
        var foods = (IList)Field(game, "food");
        var active = new bool[foods.Count];
        for (int i = 0; i < foods.Count; i++)
        {
            var food = (Transform)foods[i]; active[i] = food.gameObject.activeSelf; food.gameObject.SetActive(false);
        }
        yield return null; yield return new WaitForEndOfFrame();
        var baseline = ScreenCapture.CaptureScreenshotAsTexture();
        var sample = (Transform)foods[0];
        var player = Field(game, "player"); var pt = (Transform)Field(player, "t");
        var plane = new Plane(Vector3.up, pt.position);
        var ray = camera.ViewportPointToRay(new Vector3(.7f, .5f, 0));
        bool intersects = plane.Raycast(ray, out float distance);
        sample.position = ray.GetPoint(distance); sample.gameObject.SetActive(true);
        // DrawMeshInstanced submits only the current frame; call before camera rendering.
        Invoke(game, "RenderFood"); yield return null;
        Invoke(game, "RenderFood"); yield return new WaitForEndOfFrame();
        var rendered = ScreenCapture.CaptureScreenshotAsTexture();
        File.WriteAllBytes(Path.Combine(output, "actual_nutrient_draw.png"), rendered.EncodeToPNG());
        Color32[] a = baseline.GetPixels32(), b = rendered.GetPixels32();
        int changed = 0; long totalDelta = 0;
        int cx = Mathf.RoundToInt(rendered.width * .7f), cy = rendered.height / 2;
        int radius = Mathf.Max(12, rendered.height / 35);
        for (int y = Mathf.Max(0, cy - radius); y < Mathf.Min(rendered.height, cy + radius); y++)
        for (int x = Mathf.Max(0, cx - radius); x < Mathf.Min(rendered.width, cx + radius); x++)
        {
            int i = y * rendered.width + x;
            int delta = Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b);
            totalDelta += delta; if (delta > 20) changed++;
        }
        Check("actual_instanced_nutrient_reaches_framebuffer", intersects && changed >= 4 && totalDelta > 200,
            "changedPixels=" + changed + " RGBByteDelta=" + totalDelta);
        Destroy(baseline); Destroy(rendered);
        for (int i = 0; i < foods.Count; i++) ((Transform)foods[i]).gameObject.SetActive(active[i]);
        foreach (var renderer in hidden) if (renderer) renderer.enabled = true;
        if (shake) shake.enabled = wasShaking;
        Shell.Root.gameObject.SetActive(true); game.enabled = true;
    }

    IEnumerator HoldLook(DarwinBlobVisual visual, Vector3 target, float duration)
    {
        for (float age = 0; age < duration; age += Time.deltaTime)
        {
            visual.LookAt(target, 1f); yield return null;
        }
    }

    IEnumerator FlowChecks()
    {
        ResetToMenu(); Shell.StartRun(); game.BotTick(); yield return new WaitForSecondsRealtime(.3f);
        var player = Field(game, "player"); var pt = (Transform)Field(player, "t");
        Shell.Pause(); Vector3 pausedPosition = pt.position; float timer = (float)Field(game, "genT");
        var field = FindAnyObjectByType<DarwinMicrocosm>(); float environmentClock = field ? field.DiagnosticClock : 0;
        int tells = game.DiagnosticHunterTells;
        yield return new WaitForSecondsRealtime(.5f);
        Check("pause_freezes_ecosystem", Shell.Current == BGShell.State.Paused && Vector3.Distance(pausedPosition, pt.position) < .0001f
            && Mathf.Abs(timer - (float)Field(game, "genT")) < .0001f && tells == game.DiagnosticHunterTells);
        Check("pause_freezes_environment", field && Mathf.Abs(field.DiagnosticClock - environmentClock) < .0001f);
        Shell.Resume(); game.BotTick(); yield return new WaitForSecondsRealtime(.25f);
        Check("resume_restores_simulation", Shell.Current == BGShell.State.Playing && Time.timeScale == 1 && game.DiagnosticPlaying
            && (float)Field(game, "genT") < timer);

        // Check the same continue transition used after an ad, without invoking a service.
        bool wasPremium = BGIAP.IsPremium;
        BGSave.SetBool("iap.premium", true); // Offline eligibility only; no purchase/ad is requested.
        game.BotForceEnd(); yield return new WaitForSecondsRealtime(.4f);
        Invoke(Shell, "DoContinue"); yield return new WaitForSecondsRealtime(.25f);
        Check("continue_restores_living_player", game.DiagnosticPlaying && game.DiagnosticFinite && pt.gameObject.activeInHierarchy
            && Shell.Current == BGShell.State.Playing);
        BGSave.SetBool("iap.premium", wasPremium);

        game.BotForceEnd(); ResetToMenu(); Shell.StartRun();
        yield return new WaitForSecondsRealtime(.55f);
        Check("stale_death_tween_cannot_hide_new_run", game.DiagnosticPlaying && pt.gameObject.activeInHierarchy
            && pt.localScale.x > .95f && Shell.Current == BGShell.State.Playing);

        // An old bot's delayed callback must not select a mutation on a replacement run.
        Set(game, "botActive", true); PrimeEvolution(); Invoke(game, "Evolve");
        ResetToMenu(); Shell.StartRun(); Set(game, "botActive", false); PrimeEvolution(); Invoke(game, "Evolve");
        var pendingCards = (RectTransform)Field(game, "cardLayer");
        yield return new WaitForSecondsRealtime(1.7f);
        Check("stale_bot_choice_cannot_select_new_cards", game.DiagnosticChoosing && pendingCards
            && pendingCards == (RectTransform)Field(game, "cardLayer") && game.DiagnosticGeneration == 1);

        ResetToMenu(); Shell.StartRun(); yield return null;
        Check("restart_resets_run_only", game.DiagnosticGeneration == 1 && game.DiagnosticEaten == 0 && game.DiagnosticFinite);
        BGSave.Flush(); BGSave.Load();
        Check("persistent_lineage_data_preserved", BGSave.GetString("darwin.living.sentinel") == "retained-generation-and-mutation-test"
            && BGEconomy.Coins >= 1729 && BGEconomy.Owns("sp_coral") && BGEconomy.Equipped("species", "") == "sp_coral");
    }

    IEnumerator ProgressionChecks()
    {
        ResetToMenu(); Shell.StartRun(); game.enabled = false; Set(game, "botActive", false);
        object player = Field(game, "player");
        Set(player, "size", 3.5f); Set(game, "genAge", 2f);
        Invoke(game, "Evolve");
        Check("rich_early_feeding_cannot_chain_evolution", !game.DiagnosticChoosing && game.DiagnosticGeneration == 1
            && (float)Field(player, "size") == 3.5f, "earned biomass retained while adaptation is active");
        PrimeEvolution(); Invoke(game, "Evolve");
        var cards = (RectTransform)Field(game, "cardLayer"); int score = BGRun.Score;
        Invoke(game, "Evolve"); Invoke(game, "Evolve");
        Check("evolution_award_and_cards_commit_once", game.DiagnosticChoosing && cards
            && cards == (RectTransform)Field(game, "cardLayer") && score == BGRun.Score);
        var choice = cards ? cards.GetComponentInChildren<UnityEngine.UI.Button>() : null;
        if (choice) choice.onClick.Invoke();
        Check("new_generation_requires_real_play", game.DiagnosticGeneration == 2 && game.DiagnosticGenerationAge == 0
            && game.DiagnosticMinimumStageSeconds >= 22 && !game.DiagnosticChoosing);
        PrimeEvolution(); Set(game, "genAge", 3f); Invoke(game, "Evolve");
        Check("late_growth_does_not_bypass_adaptation_age", !game.DiagnosticChoosing);

        // Controlled accelerated states exercise the real mutation button and shell
        // transition; they are deliberately separate from ordinary-run measurements.
        for (int completed = 2; completed <= 3; completed++)
        {
            PrimeEvolution(); Invoke(game, "Evolve");
            var mutationCards = (RectTransform)Field(game, "cardLayer");
            var mutationButton = mutationCards ? mutationCards.GetComponentInChildren<UnityEngine.UI.Button>() : null;
            if (mutationButton) mutationButton.onClick.Invoke();
        }
        Set(Shell, "activeSegmentSeconds", 80f); game.enabled = true;
        yield return null;
        Check("third_real_mutation_choice_opens_one_recovery", game.DiagnosticGeneration == 4
            && Shell.Current == BGShell.State.Recovery && Time.timeScale == 0
            && !(bool)Field(game, "lineageMilestonePending"));
        yield return Shot("lineage_milestone");
        yield return new WaitForSecondsRealtime(3.6f);
        Check("lineage_recovery_resumes_once_without_reopening", game.DiagnosticGeneration == 4
            && Shell.Current == BGShell.State.Playing && Time.timeScale == 1 && !(bool)Field(game, "lineageMilestonePending"));
        game.enabled = false;

        float earliestMilestone = 0; bool longRun = true;
        for (int generation = 1; generation <= 40; generation++)
        {
            Set(player, "size", 1.85f); Invoke(game, "StartGen", generation);
            longRun &= game.DiagnosticFinite && game.DiagnosticSwimSpeed > 4f && game.DiagnosticMinimumStageSeconds <= 28f;
            if (generation <= 3) earliestMilestone += game.DiagnosticMinimumStageSeconds;
        }
        Set(player, "size", 10000f);
        Check("long_lineage_retains_purposeful_swimming", longRun && game.DiagnosticSwimSpeed > 3.8f,
            "generation=40 extremeSizeSpeed=" + game.DiagnosticSwimSpeed.ToString("0.00"));
        Check("three_evolutions_form_one_short_segment", earliestMilestone >= 40f && earliestMilestone <= 120f,
            "minimum active seconds=" + earliestMilestone.ToString("0"));

        Set(player, "size", 1f); Invoke(game, "StartGen", 40);
        var lateTransform = (Transform)Field(player, "t"); Vector3 lateStart = lateTransform.position;
        foreach (var npc in (IList)Field(game, "npcs"))
        { Set(npc, "alive", false); ((Transform)Field(npc, "t")).gameObject.SetActive(false); }
        Set(game, "botActive", true); Set(game, "botDir", Vector3.forward); Set(player, "vel", Vector3.zero);
        game.enabled = true;
        for (float age = 0; age < 1.15f; age += Time.deltaTime) yield return null;
        float lateTravel = Vector3.Distance(lateStart, lateTransform.position);
        Check("generation_40_actual_motion_remains_responsive", lateTravel > 3f && game.DiagnosticFinite,
            "distance in 1.15 active seconds=" + lateTravel.ToString("0.00"));

        ResetToMenu(); Shell.StartRun(); game.enabled = false;
        player = Field(game, "player"); var pt = (Transform)Field(player, "t");
        var list = (IList)Field(game, "npcs");
        foreach (var npc in list)
        { Set(npc, "alive", false); ((Transform)Field(npc, "t")).gameObject.SetActive(false); }
        Set(game, "graceT", 0f); Invoke(game, "BringPursuer");
        object pursuer = null;
        foreach (var npc in list) if ((bool)Field(npc, "alive")) pursuer = npc;
        bool pursuing = false;
        if (pursuer != null)
        {
            var ht = (Transform)Field(pursuer, "t"); Invoke(game, "Think", pursuer, true);
            var desired = (Vector3)Field(pursuer, "desired");
            pursuing = (float)Field(pursuer, "size") > (float)Field(player, "size") * 1.25f
                && Vector3.Dot(desired.normalized, (pt.position - ht.position).normalized) > .8f;
        }
        Check("larger_hunter_actively_pursues_from_view_edge", pursuing);
        game.enabled = true; ResetToMenu(); yield return null;
    }

    void PrimeEvolution()
    {
        var player = Field(game, "player");
        Set(player, "size", Mathf.Max((float)Field(player, "size"), (float)Field(game, "targetSize") + .01f));
        Set(game, "genAge", game.DiagnosticMinimumStageSeconds);
        Set(game, "cystThisGen", true); Set(game, "currentRide", 4f); Set(game, "evadedLunges", 1); Set(game, "shoalMeals", 3);
    }

    void StartCounters()
    {
        report.performance.profiled = true;
        drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        gcBytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
        report.performance.drawCounterAvailable = drawCalls.Valid;
        report.performance.triangleCounterAvailable = triangles.Valid;
        report.performance.gcCounterAvailable = gcBytes.Valid;
        gc0 = GC.CollectionCount(0); gc1 = GC.CollectionCount(1); gc2 = GC.CollectionCount(2); profiling = true;
    }
    void SampleFrame(float dt)
    {
        if (!profiling || dt <= 0 || dt > 1) return;
        frameMs.Add(dt * 1000f); var p = report.performance;
        if (drawCalls.Valid) p.maxDrawCalls = Mathf.Max(p.maxDrawCalls, (int)drawCalls.LastValue);
        if (triangles.Valid) p.maxTriangles = Mathf.Max(p.maxTriangles, (int)triangles.LastValue);
        if (gcBytes.Valid) { p.maxGcBytesInFrame = Math.Max(p.maxGcBytesInFrame, gcBytes.LastValue); p.totalRecordedGcBytes += gcBytes.LastValue; }
    }
    void EndCounters()
    {
        profiling = false; drawCalls.Dispose(); triangles.Dispose(); gcBytes.Dispose();
        var p = report.performance;
        p.platform = Application.platform.ToString(); p.cpu = SystemInfo.processorType; p.gpu = SystemInfo.graphicsDeviceName;
        p.graphicsApi = SystemInfo.graphicsDeviceType.ToString(); p.width = Screen.width; p.height = Screen.height;
        p.gen0Collections = GC.CollectionCount(0) - gc0; p.gen1Collections = GC.CollectionCount(1) - gc1; p.gen2Collections = GC.CollectionCount(2) - gc2;
        p.samples = frameMs.Count;
        if (frameMs.Count > 0)
        {
            float sum = 0; int over16 = 0, over33 = 0;
            foreach (float ms in frameMs) { sum += ms; if (ms > 16.7f) over16++; if (ms > 33.3f) over33++; }
            frameMs.Sort(); p.duration = sum / 1000f; p.meanFrameMs = sum / frameMs.Count; p.meanFps = 1000f / p.meanFrameMs;
            p.medianFrameMs = Percentile(.5f); p.p95FrameMs = Percentile(.95f); p.p99FrameMs = Percentile(.99f);
            p.framesOver16_7Percent = over16 * 100f / frameMs.Count; p.framesOver33_3Percent = over33 * 100f / frameMs.Count;
        }
        Check("desktop_profile_has_live_samples", p.samples >= 180, "samples=" + p.samples + " fps=" + p.meanFps.ToString("0.0"));
    }
    float Percentile(float q) => frameMs[Mathf.Clamp(Mathf.CeilToInt(frameMs.Count * q) - 1, 0, frameMs.Count - 1)];
    void CheckMaterials()
    {
        var broken = new HashSet<string>();
        foreach (var renderer in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            if (renderer.enabled && renderer.gameObject.activeInHierarchy)
                foreach (var material in renderer.sharedMaterials)
                    if (!material || !material.shader || !material.shader.isSupported || material.shader.name.Contains("InternalErrorShader"))
                        broken.Add(renderer.name + ":" + (material ? material.name : "missing"));
        Check("all_world_shaders_supported", broken.Count == 0, string.Join(",", broken));
    }
    void ResetToMenu()
    {
        game.enabled = true; Time.timeScale = 1f;
        game.CleanupRun(); Shell.CloseAllModals(); Shell.ShowMenu(true);
    }
    static object Field(object target, string name) => target.GetType().GetField(name, Hidden).GetValue(target);
    static void Set(object target, string name, object value)
    {
        var field = target.GetType().GetField(name, Hidden); if (field != null) field.SetValue(target, value);
    }
    static object Invoke(object target, string name, params object[] args) => target.GetType().GetMethod(name, Hidden).Invoke(target, args);
    static bool Finite(Vector3 p) => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z);
    static string FileHash(string path)
    {
        if (!File.Exists(path)) return "absent";
        using (var hash = SHA256.Create()) using (var input = File.OpenRead(path)) return BitConverter.ToString(hash.ComputeHash(input));
    }
    IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        ScreenCapture.CaptureScreenshot(Path.Combine(output, name + ".png")); yield return null;
    }
    void OnLog(string message, string stack, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert) report.runtimeErrors++;
    }
    void Check(string name, bool pass, string detail = "")
    {
        string line = (pass ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " (" + detail + ")" : "");
        report.checks.Add(line); if (!pass) report.fails++;
        Debug.Log("BG_RESULT darwin_living " + line);
    }
    void Finish()
    {
        if (profiling) EndCounters();
        if (!string.IsNullOrEmpty(output)) File.WriteAllText(Path.Combine(output, "living.json"), JsonUtility.ToJson(report, true));
        Debug.Log("BG_RESULT darwin_living_fails=" + report.fails);
        Application.logMessageReceived -= OnLog; Application.Quit(report.fails == 0 ? 0 : 1);
    }
}
