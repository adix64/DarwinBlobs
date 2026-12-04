// Darwin's Blobs — eat, evolve, survive. Built on the original squishy blob visuals.
// Each generation: grow to the target size before time runs out (or starve). Bigger blobs eat you.
// Evolving lets you pick 1 of 3 mutations. The AI ecosystem hunts, flees and eats each other.
using System;
using System.Collections.Generic;
using BatGizmo;
using URandom = UnityEngine.Random;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.EventSystems;

public partial class DarwinGame : BGGame
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook() { SceneManager.sceneLoaded += (s, m) => { if (s.name == "MainScene" && FindAnyObjectByType<DarwinGame>() == null) new GameObject("DarwinGame").AddComponent<DarwinGame>(); }; }

    class B
    {
        public Transform t; public float size; public Vector3 vel, wander; public float wanderT;
        public Renderer body; public TrailRenderer trail; public DarwinBlobVisual visual;
        public bool alive, formidable; public Color col; public float fleeDur, fleeRest;
        public B swallowedBy; public Vector3 biteStart; public float biteAge, biteSize;
        public int id, species, huntState; public float brainT, stateT;
        public Vector3 desired, strikeDir; public float swimMult;
    }
    class Mut { public string id, icon, name, desc; public int lv, max; }
    readonly List<Mut> muts = new List<Mut>
    {
        new Mut { id = "flagella", icon = "arrow", name = "Flagella", desc = "+15% swim speed", max = 4 },
        new Mut { id = "mouth", icon = "circle", name = "Big Mouth", desc = "Eat blobs closer to your size", max = 3 },
        new Mut { id = "spikes", icon = "star", name = "Spikes", desc = "Survive one bite per generation", max = 2 },
        new Mut { id = "dash", icon = "bolt", name = "Jet Dash", desc = "Tap to dash (shorter cooldown per level)", max = 3 },
        new Mut { id = "metab", icon = "heart", name = "Metabolism", desc = "+30% growth from food", max = 3 },
        new Mut { id = "camo", icon = "shield", name = "Camouflage", desc = "Predators notice you later", max = 2 },
        new Mut { id = "magnet", icon = "gem", name = "Chemotaxis", desc = "Food drifts toward you", max = 3 },
    };

    SpriteRenderer haloSr;
    B player; readonly List<B> npcs = new List<B>(); readonly List<Transform> food = new List<Transform>(); readonly List<Color> foodCol = new List<Color>();
    GameObject npcTemplate; Material foodMat; Camera cam; MaterialPropertyBlock mpb; Color playerColor;
    bool playing, choosing; int gen, eaten, foodEaten, spikesLeft, gen1EatenAtEnd; float genT, genLen, targetSize, startSize, dashCd, dashT, camH;
    int worldEpoch;
    static bool classicFixtureSeedApplied;
    TextMeshProUGUI genLabel, sizeLabel, scoreT, coinsT; Image growBar, timeBar; Button dashBtn; RectTransform cardLayer;
    Vector2 origin; bool drag; Vector3 inputDir;
    float runAge; int worldSeed; B tutorialPredator; float avoidStartDistance;
    bool evolutionCommitted, lineageMilestonePending;
    float pressureClock;
    TextMeshProUGUI announcement;
    const int FoodCount = 90;
    public int DiagnosticGeneration => gen;
    public int DiagnosticEaten => eaten;
    public int DiagnosticGen1Eaten => gen1EatenAtEnd;
    public bool DiagnosticPlaying => playing;
    public bool DiagnosticFinite
    {
        get
        {
            if (!Finite(player)) return false;
            foreach (var n in npcs) if (!Finite(n)) return false;
            foreach (var f in food) if (!float.IsFinite(f.position.x) || !float.IsFinite(f.position.z)) return false;
            return true;
        }
    }
    static bool Finite(B b) => b != null && float.IsFinite(b.t.position.x) && float.IsFinite(b.t.position.z) && float.IsFinite(b.size) && float.IsFinite(b.vel.sqrMagnitude);

    // One opaque, animated microscope pass. All gameplay positions remain in the water plane.
    DarwinMicrocosm microcosm;
    int habitat, encounterMask, hunterTells, hunterLunges, bloomCollected, bloomSerial;
    float genAge, thinkClock, hudClock, foodChainClock, lineageScale = 1f, graceT, cystT;
    Vector3 bloomCenter, currentDir;
    bool bloomActive;
    int genFoodStart, shoalMeals, evadedLunges; float currentRide;
    TextMeshProUGUI habitatLabel, ecologyLabel;
    SpriteRenderer cystHalo;
    readonly Matrix4x4[] foodMatrices = new Matrix4x4[FoodCount];
    readonly Vector4[] foodColors = new Vector4[FoodCount];
    MaterialPropertyBlock foodBlock;
    Mesh nutrientMesh;
    string cachedGenText;
    int cachedScore = -1, cachedCoins = -1;
    const int CystIndex = FoodCount - 1;
    public int DiagnosticEncounter => habitat;
    public int DiagnosticEncounterMask => encounterMask;
    public int DiagnosticHunterTells => hunterTells;
    public int DiagnosticHunterLunges => hunterLunges;
    public int DiagnosticBloomCollected => bloomCollected;
    public float DiagnosticCurrentStrength => CurrentAt(player.t.position).magnitude;
    public bool DiagnosticChoosing => choosing;
    public DarwinBlobVisual DiagnosticPlayerVisual => player.visual;
    public float DiagnosticGenerationAge => genAge;
    public float DiagnosticMinimumStageSeconds => MinimumStageSeconds;
    public float DiagnosticSwimSpeed => BaseSpeed(player.size) * (1 + .15f * Lv("flagella"));
    float MinimumStageSeconds => SpermvilleEcologyPlan.AdaptationSeconds(gen);
    bool EvolutionReady => playing && !choosing && !evolutionCommitted && player.alive
        && genAge >= MinimumStageSeconds && player.size >= targetSize && ObjectiveReady;
    bool LearningFirstGeneration => gen == 1 && flow != null && !flow.Done;

    // ---- tutorial ----
    BGTutorialFlow flow;
    bool tutAvoidShown, tutGrowShown;

    void Awake()
    {
        BGUI.EnsureEventSystem();
        var pc = FindAnyObjectByType<PlayerControl>(); pc.enabled = false;
        foreach (var r in pc.GetComponentsInChildren<Rigidbody>()) { r.isKinematic = true; }
        foreach (var c in pc.GetComponentsInChildren<Collider>()) c.enabled = false;
        player = MakeB(pc.transform, 1f); playerColor = new Color(0.45f, 0.95f, 0.55f);
        foreach (var s in FindObjectsByType<Spawner>(FindObjectsSortMode.None)) s.enabled = false;
        var cf = FindAnyObjectByType<CameraFollow>(); if (cf) cf.enabled = false;
        cam = Camera.main; cam.gameObject.AddComponent<BGShake>(); camH = cam.transform.position.y;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.006f, .014f, .035f);
        // The legacy opaque ground was above every procedural layer and hid them completely.
        foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if (r.transform.lossyScale.sqrMagnitude > 10000f) r.enabled = false;
        mpb = new MaterialPropertyBlock();
        var others = FindObjectsByType<OtherBlob>(FindObjectsSortMode.None);
        foreach (var o in others) { o.enabled = false; foreach (var r in o.GetComponentsInChildren<Rigidbody>()) r.isKinematic = true; foreach (var c in o.GetComponentsInChildren<Collider>()) c.enabled = false; }
        npcTemplate = others.Length > 0 ? others[0].gameObject : null;
        var roots = new List<Transform>();
        foreach (var o in others) roots.Add(o.transform);
        // Clone the original, before attaching runtime visual components and their child meshes.
        while (roots.Count < 30 && npcTemplate) roots.Add(Instantiate(npcTemplate).transform);
        foreach (var t in roots) npcs.Add(MakeB(t, 1f));
        RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.55f);
        foodMat = new Material(Resources.Load<Material>("DarwinNutrients")) { name = "Instanced nutrient organelles", enableInstancing = true };
        foodBlock = new MaterialPropertyBlock(); nutrientMesh = MakeNutrientMesh();
        for (int i = 0; i < FoodCount; i++)
        {
            var f = new GameObject("Nutrient " + i);
            f.transform.localScale = Vector3.one * 0.22f; food.Add(f.transform); foodCol.Add(Color.HSVToRGB(URandom.Range(0.1f, 0.55f), 0.6f, 1f));
        }
        var halo = new GameObject("Halo"); halo.transform.SetParent(player.t, false); halo.transform.localPosition = new Vector3(0, -0.32f, 0); halo.transform.localRotation = Quaternion.Euler(90, 0, 0);
        haloSr = halo.AddComponent<SpriteRenderer>(); haloSr.sprite = BGUI.Sprite("ring"); haloSr.color = new Color(1, 1, 1, 0.5f); halo.transform.localScale = Vector3.one * 1.9f;
        var cyst = new GameObject("Golden cyst beacon"); cyst.transform.rotation = Quaternion.Euler(90, 0, 0);
        cystHalo = cyst.AddComponent<SpriteRenderer>(); cystHalo.sprite = BGUI.Sprite("ring"); cystHalo.color = new Color(1f, .8f, .25f, .65f);
        microcosm = DarwinMicrocosm.Attach(cam, player.t);
        ApplyCosmetics();
        ResetWorld(1f);
        BGShell.Create(this);
    }

    // ============================================================ WORLD
    B MakeB(Transform t, float size)
    {
        var b = new B { t = t, size = size, alive = true, id = npcs.Count, body = t.Find("PlayerMesh") ? t.Find("PlayerMesh").GetComponent<Renderer>() : t.GetComponentInChildren<Renderer>(), trail = t.GetComponent<TrailRenderer>() };
        foreach (var bl in t.GetComponents<Blob>()) bl.enabled = false;
        b.visual = DarwinBlobVisual.Attach(t, npcs.Count + (player == null ? 0 : 1));
        return b;
    }
    void ApplyCosmetics()
    {
        foreach (var it in BG.Config.shop) if (it.id == BGShell.Equipped("species")) playerColor = BG.Col(it.color);
        Tint(player, playerColor);
    }
    public override void OnCosmeticChanged(string slot, string itemId) => ApplyCosmetics();
    void Tint(B b, Color c)
    {
        if (b.visual) b.visual.State(b.vel, b.size, c, b == player ? 0 : c.r > c.g * 1.5f ? 1 : 0);
    }

    void ResetWorld(float pSize)
    {
        player.size = startSize = pSize; player.t.position = new Vector3(0, player.t.position.y, 0); player.vel = Vector3.zero;
        player.alive = true; bloomActive = false; cystT = 0; graceT = 4f;
        cam.transform.position = new Vector3(0, camH, 0);
        player.t.localScale = Vector3.one * pSize; player.visual.ResetMotion();
        for (int i = 0; i < npcs.Count; i++)
        {
            var n = npcs[i]; Respawn(n, true);
            // A legible starting shoal: green prey occupies the visible water; red hunters
            // start beyond it. An unlucky spawn cannot kill a player before they can react.
            if (i < 10)
            {
                float a = i * 2.399963f; float d = 2.5f + (i % 4) * .75f;
                n.t.position = player.t.position + new Vector3(Mathf.Cos(a) * d * .72f, 0, Mathf.Sin(a) * d);
                n.size = pSize * (.51f + (i % 3) * .055f);
                n.vel = Vector3.zero; n.wander = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                n.t.localScale = Vector3.one * n.size;
            }
            else if (i == 10)
            {
                n.size = pSize * 1.45f; n.t.localScale = Vector3.one * n.size;
                n.t.position = player.t.position + new Vector3(-4.2f, 0, 5.4f) * pSize;
                n.vel = Vector3.zero;
            }
        }
        for (int i = 0; i < food.Count; i++) RespawnFood(i, true);
    }
    Vector2 ViewHalf => cam.orthographic ? new Vector2(cam.orthographicSize * cam.aspect, cam.orthographicSize) : new Vector2(cam.aspect, 1f) * Mathf.Max(5f, cam.transform.position.y - player.t.position.y) * Mathf.Tan(cam.fieldOfView * Mathf.Deg2Rad * .5f);
    float ViewRadius => ViewHalf.y;
    void Respawn(B n, bool anywhere)
    {
        if (seededEcology != null) { RespawnSeededCreature(n); return; }
        float ang = URandom.value * Mathf.PI * 2; var half = ViewHalf;
        float dist = anywhere ? URandom.Range(.55f, 1.5f) : URandom.Range(1.18f, 1.5f);
        var p = player.t.position + new Vector3(Mathf.Cos(ang) * half.x, 0, Mathf.Sin(ang) * half.y) * dist;
        n.t.position = p; n.alive = true; n.swallowedBy = null; n.t.gameObject.SetActive(true);
        // Prey is a stable ecosystem resource, not a multiplicative copy of the player's
        // current size. The old relative respawns fed an escalating growth/zoom loop.
        float ps = Mathf.Max(.8f, startSize); float roll = URandom.value;
        float preyChance = gen <= 1 ? .72f : Mathf.Lerp(.63f, .49f, Mathf.Clamp01((gen - 2) / 6f));
        n.size = roll < preyChance ? URandom.Range(.38f, .72f) * ps : roll < .82f ? URandom.Range(.9f, 1.08f) * ps : URandom.Range(1.3f, 1.65f) * ps;
        if (n.id >= npcs.Count - 3 && npcs.Count > 5) n.size = player.size * URandom.Range(1.3f, 1.55f);
        if (anywhere && n.size > ps * 1.15f)
        {
            float safe = Mathf.Max(half.x * 1.25f, ps * 7f);
            var away = p - player.t.position;
            if (away.magnitude < safe) n.t.position = player.t.position + away.normalized * safe;
        }
        n.col = Color.HSVToRGB(URandom.Range(0f, 1f), 0.55f, 0.95f); n.wander = URandom.insideUnitSphere; n.wander.y = 0;
        n.fleeDur = n.fleeRest = 0f; n.vel = Vector3.zero; n.t.localScale = Vector3.one * n.size;
        n.species = SpeciesFor(n.id); n.huntState = 0; n.stateT = 0; n.brainT = n.id * .006f;
        n.formidable = n.size > player.size * 1.15f && n.species >= 3;
        n.visual.SetEcologyStyle(n.species);
        n.visual.ResetMotion(); Tint(n, n.col);
        if (n.trail) n.trail.Clear();
    }
    void RespawnFood(int i, bool anywhere)
    {
        if (seededEcology != null) { RespawnSeededFood(i); return; }
        var half = ViewHalf; float ang = URandom.value * Mathf.PI * 2; float d = anywhere ? Mathf.Sqrt(URandom.Range(.01f, 1.4f)) : URandom.Range(1.1f, 1.5f);
        food[i].position = player.t.position + new Vector3(Mathf.Cos(ang) * half.x * d, 0, Mathf.Sin(ang) * half.y * d);
        if (bloomActive && i < 36)
        {
            float a = i * 2.399963f + bloomSerial; float radius = .25f + Mathf.Sqrt(i / 36f) * 2.1f;
            food[i].position = bloomCenter + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
        }
        food[i].gameObject.SetActive(i != CystIndex || cystT > 0);
    }

    // ============================================================ FLOW
    public override void OnMenu()
    {
        ClearSeededEcology();
        seededEcologySelection = null;
        worldEpoch++;
        playing = false; if (flow != null) flow.HideHand(); if (cardLayer) Destroy(cardLayer.gameObject);
        choosing = false; Time.timeScale = 1; player.alive = true; player.t.gameObject.SetActive(true);
        ResetWorld(1f);
    }
    public override void StartRun()
    {
        worldEpoch++;
        foreach (var m in muts) m.lv = 0;
        eaten = foodEaten = 0; dashCd = dashT = runAge = 0; drag = false; inputDir = Vector3.zero; motionMode = null;
        lineageMilestonePending = evolutionCommitted = false;
        gen = 1; lineageScale = 1; hunterTells = hunterLunges = bloomCollected = encounterMask = bloomSerial = 0;
        if (StartSeededEcology()) return;
        // Stabilize the ordinary tutorial fixture without changing Classic or its retry.
        if (!classicFixtureSeedApplied && BGAutoTest.Started && BG.HasArg("-bgautotest") && BG.HasArg("-darwinclassicseed"))
        {
            const int seed = 731;
            if (BG.ArgValue("-darwinclassicseed") != "731" ||
                Array.FindAll(Environment.GetCommandLineArgs(), arg => arg == "-darwinclassicseed").Length != 1)
            {
                Debug.LogError("BG_RESULT darwin_classic_fixture_seed invalid; expected a single value of 731");
                Application.Quit(1);
                return;
            }
            URandom.InitState(seed);
            classicFixtureSeedApplied = true;
            Debug.Log("BG_RESULT darwin_classic_fixture_seed=731");
        }
        worldSeed = URandom.Range(1, int.MaxValue); gen1EatenAtEnd = 0; ResetWorld(1f); player.t.gameObject.SetActive(true); player.alive = true;
        tutAvoidShown = false; tutGrowShown = false;
        // Set up 4-step tutorial flow
        flow = BGTutorialFlow.Begin("darwin", 4);
        playing = true; StartGen(1);
    }
    void StartGen(int g)
    {
        if (g > 1) RecenterGeneration();
        gen = g; evolutionCommitted = false; startSize = player.size;
        targetSize = player.size * (seededEcology == null
            ? BGRemote.F("darwin_growth_per_gen", 1.6f) + Mathf.Min(.2f, Mathf.Max(0, g - 1) * .02f)
            : SpermvilleEcologyPlan.TargetSize(g));
        genLen = seededEcology == null ? BGRemote.F("darwin_gen_seconds", 70f) : 70f; genT = genLen; spikesLeft = Lv("spikes");
        BeginHabitat();
        if (seededEcology == null) BGRun.Max("generation", g);
        AnnounceGeneration(g);
        if (microcosm) microcosm.SetHabitat(seededEcology == null ? worldSeed : SeededVisualSeed, g, habitat);
        UpdateHud();
    }
    void AnnounceGeneration(int g)
    {
        if (!BGShell.I) return;
        if (announcement) Destroy(announcement.gameObject);
        announcement = BGUI.Label(BGShell.I.Root, BGLoc.F("gen_n", "GENERATION {0}", g), 86, BGUI.Accent, TextAlignmentOptions.Center, true, "Generation announcement");
        BGUI.Place(announcement.rectTransform, new Vector2(.5f, .64f), new Vector2(980, 150), Vector2.zero);
        announcement.textWrappingMode = TextWrappingModes.NoWrap; announcement.enableAutoSizing = true; announcement.fontSizeMin = 34; announcement.fontSizeMax = 86; announcement.raycastTarget = false;
        var a = announcement;
        BGTween.Run(1.4f, k => { if (a) { a.color = new Color(BGUI.Accent.r, BGUI.Accent.g, BGUI.Accent.b, 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.6f, 1f, k))); a.rectTransform.anchoredPosition = new Vector2(0, 45f * k); } }, Ease.Linear, () => { if (a) Destroy(a.gameObject); });
    }
    public override void ContinueRun() { worldEpoch++; playing = true; player.alive = true; player.t.gameObject.SetActive(true); player.t.localScale = Vector3.one * player.size; player.visual.ResetMotion(); graceT = 3f; genT = Mathf.Max(genT, 25f); tutAvoidShown = tutGrowShown = false; ClearNear(6f); BGAudio.Synth("powerup"); }
    void ClearNear(float r) { foreach (var n in npcs) if (n.size > player.size && (n.t.position - player.t.position).magnitude < r * player.size) Respawn(n, false); }
    public override void CleanupRun()
    {
        bool wasSeeded = seededEcology != null;
        ClearSeededEcology();
        worldEpoch++; playing = false; choosing = false; Time.timeScale = 1;
        if (cardLayer) Destroy(cardLayer.gameObject);
        if (flow != null) flow.HideHand();
        if (!wasSeeded) BGSave.Flush();
    }
    public override string GameOverTitle => BGLoc.T("extinct", "EXTINCT!");
    public override string ResultsExtra() => BGLoc.F("dar_results", "Generation {0}  •  Blobs eaten {1}  •  Size {2}", gen, eaten, (player.size * lineageScale).ToString("0.0"));
    public override void SetPaused(bool p)
    {
        // A pause must preserve the player's mutation choice.
        if (choosing && cardLayer) cardLayer.gameObject.SetActive(!p);
        if (seededResultLayer) seededResultLayer.gameObject.SetActive(!p);
        if (seededEcology != null) seedClock.Suspend();
        if (p) { drag = false; inputDir = botDir = Vector3.zero; }
        Time.timeScale = p || choosing ? 0 : 1;
        if (flow != null) { if (p) flow.HideHand(); else { tutAvoidShown = false; tutGrowShown = false; } }
        if (!p && choosing && cardLayer && flow != null && flow.Is(3))
        {
            var first = cardLayer.GetComponentInChildren<Button>();
            if (first) flow.Show(BGHand.Tap(cardLayer, () => RectTransformUtility.WorldToScreenPoint(null, first.transform.position), BGLoc.T("tut_dar_mutate", "Choose your next mutation!")));
        }
    }
    int Lv(string id) { foreach (var m in muts) if (m.id == id) return m.lv; return 0; }

    // ============================================================ UPDATE
    void Update()
    {
        if (!BGShell.I) return;
        float dt = Time.deltaTime;
        if (seededEcology == null) { TickFrame(dt); return; }
        if (lineageMilestonePending)
        {
            // Recover at the third choice boundary before any fourth-visit input or motion.
            // The SDK admits the real card using the same fixed-step clock as adaptation.
            seedClock.Suspend();
            if (SeededMotionActive && TryLineageMilestone(ResumeSeededMilestone)) seededMilestones++;
            return;
        }
        // Unlike Unity's capped gameplay delta, the foreground clock retains the
        // whole elapsed interval. Fixed slices keep native overlap tests from tunnelling.
        seedClock.Observe(Time.realtimeSinceStartupAsDouble, SeededMotionActive);
        if (SeededMotionActive && seedFixtureInput == null) ReadInput(Time.unscaledDeltaTime);
        while (SeededMotionActive && seedClock.TryStep()) TickFrame((float)SpermvilleEcologyPlan.FixedStep);
        if (!SeededMotionActive) seedClock.Suspend();
    }

    bool SeededMotionActive => SeededForeground && playing && !choosing && Time.timeScale > 0 &&
        BGShell.I.Current == BGShell.State.Playing && !BGShell.I.AnyModal && !BGAds.AdShowing;

    bool TryLineageMilestone(Action resume = null)
    {
        if (!BGShell.I.TryMilestone(
            BGLoc.T("dar_lineage_title", "A NEW BRANCH OF LIFE"),
            BGLoc.F("dar_lineage_detail", "{0} adaptations. Breathe before the next habitat.", gen - 1), resume))
            return false;
        lineageMilestonePending = false;
        return true;
    }

    void TickFrame(float dt)
    {
        bool live = playing && !choosing && BGShell.I.Current == BGShell.State.Playing;
        if (BGShell.I.Current == BGShell.State.Paused || BGShell.I.Current == BGShell.State.Recovery || choosing) return;
        if (live && seededEcology == null && lineageMilestonePending && TryLineageMilestone()) return;
        if (!live) inputDir = new Vector3(Mathf.Sin(Time.time * 0.4f), 0, Mathf.Cos(Time.time * 0.3f));
        else if (seededEcology == null) ReadInput(dt);
        else if (seedFixtureInput != null) { botDir = seedFixtureInput(); ReadInput(dt); }
        if (live)
        {
            if (seededEcology != null) seededActiveSeconds += dt;
            genAge += dt; graceT = Mathf.Max(0, graceT - dt); TickHabitat(dt);
        }
        // player motion
        float spd = BaseSpeed(player.size) * (1 + 0.15f * Lv("flagella")) * (dashT > 0 ? 2.6f : 1f) * (live ? 1f : 0.5f);
        player.vel = Vector3.Lerp(player.vel, inputDir * spd, 1f - Mathf.Exp(-dt * (6f + Lv("flagella"))));
        if (player.alive) Move(player, dt);
        Tint(player, playerColor);
        if (dashT > 0) dashT -= dt; if (dashCd > 0) dashCd -= dt;
        if (dashBtn) dashBtn.gameObject.SetActive(live && Lv("dash") > 0);
        TickCreatures(dt, live);
        foodChainClock -= dt;
        if (foodChainClock <= 0) { foodChainClock = .1f; NpcVsNpc(); }
        // food
        float mag = Lv("magnet");
        for (int i = 0; i < food.Count; i++)
        {
            var f = food[i]; if (!f.gameObject.activeSelf) continue;
            var tf = f.position - player.t.position; tf.y = 0; float df = tf.magnitude;
            if (mag > 0 && df < 3f + 1.5f * mag) f.position -= tf.normalized * dt * (2f + mag);
            if (live && habitat == 2) f.position += CurrentAt(f.position) * dt * .6f;
            if (df < SpermvilleEcologyPlan.CaptureRadius(player.size, i == CystIndex) && live && playing)
            {
                if (i == CystIndex) CollectCyst();
                else
                {
                    Grow(player, SpermvilleEcologyPlan.NutrientArea(Lv("metab"))); player.visual.Swallow(.35f); foodEaten++;
                    if (seededEcology == null) { BGRun.Add("food"); BGRun.Score += 1; }
                    BGAudio.Synth("pop", .18f, 1.4f + URandom.value * .4f); RespawnFood(i, false);
                }
            }
            else if (df > ViewRadius * 2f) RespawnFood(i, false);
            f.position = new Vector3(f.position.x, player.t.position.y, f.position.z);
        }
        if (haloSr) { haloSr.color = new Color(1, 1, 1, live ? 0.35f + 0.25f * Mathf.Sin(Time.time * 4f) : 0f); }
        // camera
        float h = camH * Mathf.Lerp(1f, 1f + (player.size - 1f) * 0.75f, 1f);
        var cp = cam.transform.position; cam.transform.position = Vector3.Lerp(cp, new Vector3(player.t.position.x, h, player.t.position.z), dt * 4f);
        if (microcosm)
        {
            microcosm.SetCurrent(currentDir, genAge, playing && gen >= 3 && (habitat == 2 || gen > 6 && habitat == 4));
            microcosm.Tick(dt);
        }
        if (!live || seededEcology != null && !playing) return;
        genT -= dt; runAge += dt;
        // tutorial steps
        UpdateTutorial(dt);
        if (seededEcology != null && seededActiveSeconds > SpermvilleEcologyPlan.RunLimit)
            EndSeededEcology(SeededEcologyResult.TimeLimit);
        else if (EvolutionReady) Evolve();
        else if (genT <= 0) Die("starved");
        hudClock -= dt; if (hudClock <= 0) { hudClock = .1f; UpdateHud(); }
    }

    // Instanced draws must be submitted on every rendered frame, including paused cards.
    void LateUpdate() { RenderFood(); }

    // ============================================================ TUTORIAL
    void UpdateTutorial(float dt)
    {
        if (flow == null) return;
        // Step 0: drag to swim – shown immediately at start, completed when player moves
        if (flow.NeedsShow(0))
        {
            // Show drag gesture toward nearest food
            Transform nearestFood = NearestFood();
            Func<Vector2> foodAnchor = nearestFood
                ? BGHand.AtWorld(nearestFood, cam)
                : BGHand.AtViewport(0.5f, 0.6f);
            flow.Show(BGHand.Drag(BGShell.I.Hud,
                BGHand.AtWorld(player.t, cam),
                foodAnchor,
                BGLoc.T("tut_dar_swim", "Drag to swim!")));
        }
        else if (flow.Is(0) && inputDir.sqrMagnitude > 0.3f && flow.Hand != null && flow.Hand.Age > 1.2f)
        {
            flow.Complete(); BGSave.Flush();
        }

        // Step 1: eat a green/smaller blob – shown when one is nearby
        if (flow.NeedsShow(1))
        {
            B prey = NearestPrey();
            if (prey != null)
            {
                flow.Show(BGHand.Tap(BGShell.I.Hud,
                    BGHand.AtWorld(prey.t, cam),
                    BGLoc.T("tut_dar_eat", "Eat green blobs!")));
            }
        }
        else if (flow.Is(1) && eaten > 0 && flow.Hand != null && flow.Hand.Age > 1.2f)
        {
            flow.Complete(); BGSave.Flush();
        }

        // Step 2: avoid red/bigger blobs – shown when a predator first gets close
        if (flow.NeedsShow(2) && !tutAvoidShown)
        {
            B predator = NearestPredator();
            if (predator != null)
            {
                tutAvoidShown = true;
                tutorialPredator = predator; avoidStartDistance = (predator.t.position - player.t.position).magnitude;
                flow.Show(BGHand.Tap(BGShell.I.Hud,
                    BGHand.AtWorld(predator.t, cam),
                    BGLoc.T("tut_dar_avoid", "Flee red blobs!")));
            }
        }
        else if (flow.Is(2) && flow.Hand != null && flow.Hand.Age > 1.2f && tutorialPredator != null && inputDir.sqrMagnitude > .1f && (tutorialPredator.t.position - player.t.position).magnitude > avoidStartDistance + .8f)
        {
            // Complete on an actual escape, including after a pause/resume.
            flow.Complete(); BGSave.Flush();
        }

        // Step 3: fill the growth bar – shown at ~25% progress, completed on evolve
        float growPct = Mathf.Clamp01((player.size - startSize) / Mathf.Max(0.01f, targetSize - startSize));
        if (flow.NeedsShow(3) && growPct > 0.2f && !tutGrowShown)
        {
            tutGrowShown = true;
            if (growBar != null)
                flow.Show(BGHand.Tap(BGShell.I.Hud,
                    () => RectTransformUtility.WorldToScreenPoint(null, growBar.transform.position),
                    BGLoc.T("tut_dar_grow", "Fill bar to evolve!")));
        }

        // Hide hand on pause
        if (BGShell.I.Current == BGShell.State.Paused && flow.Showing) flow.HideHand();
    }

    Transform NearestFood()
    {
        Transform best = null; float bd = 1e9f;
        foreach (var f in food)
        {
            if (!f.gameObject.activeSelf) continue;
            float d = (f.position - player.t.position).magnitude;
            if (d < bd) { bd = d; best = f; }
        }
        return best;
    }

    B NearestPrey()
    {
        B best = null; float bd = 1e9f;
        foreach (var n in npcs)
        {
            if (!n.alive) continue;
            if (!(player.size > n.size * EatRatio(true))) continue;
            if (!TutorialTargetVisible(n.t.position)) continue;
            float d = (n.t.position - player.t.position).magnitude;
            if (d < bd) { bd = d; best = n; }
        }
        return best;
    }

    B NearestPredator()
    {
        B best = null; float bd = 1e9f;
        foreach (var n in npcs)
        {
            if (!n.alive) continue;
            if (!(n.size > player.size * EatRatio(false))) continue;
            if (!TutorialTargetVisible(n.t.position)) continue;
            float d = (n.t.position - player.t.position).magnitude;
            if (d < 8f && d < bd) { bd = d; best = n; }
        }
        return best;
    }
    bool TutorialTargetVisible(Vector3 world)
    {
        var v = cam.WorldToViewportPoint(world);
        return v.z > 0 && v.x > .15f && v.x < .85f && v.y > .18f && v.y < .85f;
    }

    float EatRatio(bool playerEats) => SpermvilleEcologyPlan.EatRatio(playerEats, playerEats ? Lv("mouth") : 0);
    // Microscope magnification resets every evolution. Bound the within-stage drag too,
    // including food-web giants, so extended play never produces nearly stationary blobs.
    static float BaseSpeed(float s) => 4.2f / Mathf.Pow(Mathf.Clamp(s, .6f, 2.5f), .28f) + .6f;
    void Move(B b, float dt)
    {
        b.t.position += b.vel * dt;
        if (playing && !choosing && BGShell.I.Current == BGShell.State.Playing)
            b.t.position += CurrentAt(b.t.position) * dt * (b == player ? 1f / (1f + .3f * Lv("flagella")) : .8f);
        if (b.vel.sqrMagnitude > 0.01f) b.t.rotation = Quaternion.Slerp(b.t.rotation, Quaternion.LookRotation(b.vel.normalized), dt * 8f);
        b.t.localScale = Vector3.Lerp(b.t.localScale, Vector3.one * b.size, dt * 6f);
    }
    void Grow(B b, float area) { b.size = Mathf.Sqrt(b.size * b.size + area); }
    void Swallow(B eater, B meal)
    {
        meal.alive = false; meal.swallowedBy = eater; meal.biteStart = meal.t.position;
        meal.biteSize = meal.t.localScale.x; meal.biteAge = 0;
        meal.visual.ResetMotion(); eater.visual.Swallow();
    }
    void UpdateSwallow(B meal, float dt)
    {
        meal.biteAge += dt;
        float k = Mathf.Clamp01(meal.biteAge / .38f);
        var eater = meal.swallowedBy;
        var mouth = eater.t.position + eater.t.forward * eater.size * .42f + Vector3.up * .12f;
        meal.t.position = Vector3.Lerp(meal.biteStart, mouth, k * k);
        meal.t.localScale = Vector3.one * meal.biteSize * (1f - k);
        if (k >= 1f) Respawn(meal, false);
    }
    void Interact(B n, float d)
    {
        float touch = SpermvilleEcologyPlan.ContactRadius(player.size, n.size);
        if (d > touch) return;
        if (player.size > n.size * EatRatio(true))
        {
            Grow(player, SpermvilleEcologyPlan.PreyArea(n.size, gen, Lv("metab"))); eaten++;
            if (seededEcology == null)
            {
                BGRun.Add("blobs_eaten"); BGRun.Score += Mathf.RoundToInt(100 * n.size * Mathf.Sqrt(lineageScale));
                if (eaten % 3 == 0) BGRun.Coins++;
            }
            if (n.species == 1) shoalMeals++;
            if (n.formidable) evadedLunges++;
            BGAudio.Synth("squish", 0.6f, 1.2f / Mathf.Sqrt(n.size)); BGHaptics.Medium(); BGJuice.Shake(0.1f);
            Swallow(player, n);
        }
        else if (n.size > player.size * EatRatio(false))
        {
            if (graceT > 0 || LearningFirstGeneration && genAge < 30f)
            {
                // A new player gets one brief learning window to perform the real escape
                // and mutation actions. Completed onboarding never receives this grace.
                var away = (n.t.position - player.t.position).normalized;
                n.vel = away * 4f; n.wander = n.desired = away;
                n.huntState = 3; n.stateT = 1.5f; return;
            }
            if (spikesLeft > 0) { spikesLeft--; n.size *= 0.7f; graceT = 1.3f; BGAudio.Synth("bonk", 0.8f); BGHaptics.Heavy(); BGJuice.Shake(0.3f); player.vel = -(n.t.position - player.t.position).normalized * 8f; BGOverlay.I.Float(player.t.position, BGLoc.T("spiked", "SPIKED!"), BGUI.Accent2, 70, cam); return; }
            // The predator visibly engulfs the player before the continue screen appears.
            n.visual.Swallow(); Die("eaten");
        }
        else { var away = (player.t.position - n.t.position).normalized; player.vel += away * 3f; n.vel -= away * 3f; }
    }
    void NpcVsNpc()
    {
        for (int i = 0; i < npcs.Count; i++)
            for (int j = i + 1; j < npcs.Count; j++)
            {
                var a = npcs[i]; var b = npcs[j]; if (!a.alive || !b.alive) continue;
                float touch = (a.size + b.size) * .4f;
                if ((a.t.position - b.t.position).sqrMagnitude > touch * touch) continue;
                // Keep the near-player food chain available long enough to chase it. A
                // distant hunter may still feed, but cannot erase the opening shoal.
                if (gen <= 1 && ((a.t.position - player.t.position).sqrMagnitude < 25f * player.size * player.size || (b.t.position - player.t.position).sqrMagnitude < 25f * player.size * player.size)) continue;
                if (a.size > b.size * 1.2f) { Grow(a, b.size * b.size * .4f); Swallow(a, b); }
                else if (b.size > a.size * 1.2f) { Grow(b, a.size * a.size * .4f); Swallow(b, a); }
            }
    }
    void Die(string why)
    {
        // Log gen1 eaten count for difficulty tracking
        if (gen == 1) { gen1EatenAtEnd = eaten; Debug.Log("BG_RESULT darwin_gen1_eaten=" + gen1EatenAtEnd); }
        playing = false; player.alive = false;
        BGAudio.Synth(why == "eaten" ? "squish" : "fail", 1f, 0.7f); BGAudio.Synth("gameover", 0.6f); BGHaptics.Fail(); BGJuice.Shake(0.5f); BGJuice.HitStop(0.12f);
        BGOverlay.Flash(new Color(1, 0.2f, 0.2f, 0.4f));
        BGOverlay.I.Float(player.t.position, why == "eaten" ? BGLoc.T("eaten", "EATEN!") : BGLoc.T("starved", "STARVED!"), BGUI.Danger, 100, cam);
        if (why == "eaten")
        {
            var pt = player.t; int deathEpoch = worldEpoch; float deathSize = player.size;
            BGTween.Run(.3f, k => { if (pt && worldEpoch == deathEpoch && !player.alive) pt.localScale = Vector3.one * deathSize * (1 - k); }, Ease.InBack,
                () => { if (pt && worldEpoch == deathEpoch && !player.alive) pt.gameObject.SetActive(false); });
        }
        if (flow != null) flow.HideHand();
        if (seededEcology != null) EndSeededEcology(why == "eaten" ? SeededEcologyResult.Eaten : SeededEcologyResult.Starved);
        else GameOver(why);
    }

    // ============================================================ EVOLUTION
    void Evolve()
    {
        // One commitment per generation, even with several simultaneous meals or a stale
        // callback. Earned biomass remains on the organism while it completes adaptation.
        if (!EvolutionReady) return;
        evolutionCommitted = choosing = true;
        // Log gen1 eaten count for difficulty tracking
        if (gen == 1) { gen1EatenAtEnd = eaten; Debug.Log("BG_RESULT darwin_gen1_eaten=" + gen1EatenAtEnd); }
        if (seededEcology == null) { BGRun.Score += 200 * gen; BGRun.Coins += 3 + gen; BGRun.Add("evolutions"); }
        BGAudio.Synth("success", 0.9f); BGHaptics.Success(); BGOverlay.Flash(new Color(0.6f, 1f, 0.6f, 0.4f)); BGJuice.Shake(0.2f);
        Time.timeScale = 0;
        var pool = muts.FindAll(m => m.lv < m.max); var pick = new List<Mut>();
        if (pool.Count == 0) { choosing = false; Time.timeScale = 1; AdvanceGeneration(); return; }
        var pickRng = seededEcology?.Stream(SeededVisitIndex, 4, 0) ?? default;
        while (pick.Count < 3 && pool.Count > 0)
        {
            int index = seededEcology == null ? URandom.Range(0, pool.Count) : pickRng.Next(pool.Count);
            var m = pool[index]; pool.RemoveAt(index); pick.Add(m);
        }
        cardLayer = BGUI.Rect(BGShell.I.Root, "Mutations"); BGUI.Stretch(cardLayer);
        var dim = cardLayer.gameObject.AddComponent<Image>(); dim.color = new Color(0, 0.05f, 0.03f, 0.72f);
        var t = BGUI.Label(cardLayer, BGLoc.T("evolve", "EVOLUTION!"), 110, BGUI.Accent, TextAlignmentOptions.Center, true); BGUI.Place(t.rectTransform, new Vector2(.5f, .5f), new Vector2(1000, 150), new Vector2(0, 520));
        var st = BGUI.Label(cardLayer, BGLoc.T("pick_mutation", "Choose a mutation"), 44, Color.white); BGUI.Place(st.rectTransform, new Vector2(.5f, .5f), new Vector2(900, 70), new Vector2(0, 420));
        if (seededEcology == null || gen < SpermvilleEcologyPlan.Visits)
        {
            int next = seededEcology == null ? gen % 6 : (int)seededEcology[gen].Habitat;
            var forecast = BGUI.Label(cardLayer, BGLoc.T("eco_next", "NEXT") + ": " + HabitatName(next) + "\n" + HabitatHint(next), 30, BGUI.Accent2);
            BGUI.Place(forecast.rectTransform, new Vector2(.5f, .5f), new Vector2(980, 130), new Vector2(0, -410));
        }
        RectTransform firstCard = null;
        for (int i = 0; i < pick.Count; i++)
        {
            var m = pick[i]; float x = (i - (pick.Count - 1) * 0.5f) * 340f;
            var b = BGUI.Button(cardLayer, "", BGUI.PanelCol, () => Choose(m), new Vector2(310, 560)); var r = (RectTransform)b.transform;
            BGUI.Place(r, new Vector2(.5f, .5f), new Vector2(310, 560), new Vector2(x, -20)); var body = r.Find("Body");
            var ic = BGUI.Img(body, m.icon, BGUI.Accent2); BGUI.Place(ic.rectTransform, new Vector2(.5f, 1), new Vector2(140, 140), new Vector2(0, -50), new Vector2(.5f, 1));
            var n = BGUI.Label(body, BGLoc.T("mut_" + m.id, m.name), 44, Color.white); BGUI.Place(n.rectTransform, new Vector2(.5f, 1), new Vector2(280, 120), new Vector2(0, -210), new Vector2(.5f, 1));
            var d = BGUI.Label(body, BGLoc.T("mutd_" + m.id, m.desc), 34, BGUI.TextDim); BGUI.Place(d.rectTransform, new Vector2(.5f, 1), new Vector2(270, 170), new Vector2(0, -330), new Vector2(.5f, 1));
            var lv = BGUI.Label(body, "Lv " + (m.lv + 1) + " / " + m.max, 32, BGUI.Accent); BGUI.Place(lv.rectTransform, new Vector2(.5f, 0), new Vector2(280, 60), new Vector2(0, 30), new Vector2(.5f, 0));
            r.localScale = Vector3.zero; var rr = r; BGTween.Run(0.35f, k => { if (rr) rr.localScale = Vector3.one * k; }, Ease.OutBack, null, 0.1f + i * 0.08f);
            if (i == 0) firstCard = r;
        }
        if (firstCard && flow != null && flow.Is(3))
        {
            flow.HideHand();
            // Add the hand after every card, so later cards cannot cover its caption.
            flow.Show(BGHand.Tap(cardLayer, () => RectTransformUtility.WorldToScreenPoint(null, firstCard.position), BGLoc.T("tut_dar_mutate", "Choose your next mutation!")));
        }
        int choiceEpoch = worldEpoch; var choiceLayer = cardLayer;
        if (botActive && seededEcology == null) BGTween.Delay(1.5f, () => { if (worldEpoch == choiceEpoch && cardLayer == choiceLayer && choosing && pick.Count > 0) Choose(pick[0]); });
    }
    void Choose(Mut m)
    {
        if (!choosing) return;
        if (flow != null && flow.Is(3)) { flow.Complete(); BGSave.Flush(); }
        m.lv++;
        if (seededEcology == null)
        {
            BGRun.Add("mutations"); BGAnalytics.Log("mutation_pick", "id", m.id, "gen", gen);
        }
        BGAudio.Synth("unlock", 0.8f);
        if (cardLayer) Destroy(cardLayer.gameObject);
        choosing = false; Time.timeScale = 1;
        AdvanceGeneration();
    }
    void AdvanceGeneration()
    {
        int completed = gen;
        if (seededEcology != null && ++seededVisitsCompleted == SpermvilleEcologyPlan.Visits)
        {
            EndSeededEcology(SeededEcologyResult.Complete);
            return;
        }
        StartGen(completed + 1);
        // Three meaningful adaptations precede the hunter habitat in the first cycle.
        // Ordinary seeded runs reached this boundary in roughly 82–108 seconds.
        if (completed % 3 == 0) lineageMilestonePending = true;
    }
    void Dash() { if (dashCd > 0 || Lv("dash") == 0 || !playing) return; dashT = 0.35f; dashCd = 3.5f - 0.8f * Lv("dash"); BGAudio.Synth("whoosh", 0.8f); BGHaptics.Light(); }

    // ============================================================ INPUT + HUD
    void ReadInput(float dt)
    {
        if (botActive) { inputDir = botDir; return; }
        var k = new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical"));
        if (Input.GetKeyDown(KeyCode.Space)) Dash();
        if (k.sqrMagnitude > 0.01f) { inputDir = k.normalized; return; }
        Vector2 p; bool down, began;
        if (Input.touchCount > 0) { var t = Input.GetTouch(0); p = t.position; began = t.phase == TouchPhase.Began; down = t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled; if (Input.touchCount > 1 && Input.GetTouch(1).phase == TouchPhase.Began) Dash(); }
        else { p = Input.mousePosition; began = Input.GetMouseButtonDown(0); down = Input.GetMouseButton(0); }
        if (BGShell.I.AnyModal) { drag = false; inputDir = Vector3.zero; return; }
        if (began)
        {
            bool overUi = EventSystem.current && (Input.touchCount > 0 ? EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId) : EventSystem.current.IsPointerOverGameObject());
            if (overUi) { drag = false; inputDir = Vector3.zero; return; }
            origin = p; drag = true;
        }
        if (!down) { drag = false; inputDir = Vector3.Lerp(inputDir, Vector3.zero, dt * 2f); return; }
        if (!drag) return;
        var v = p - origin; float max = Screen.height * 0.07f; if (v.magnitude > max) origin = p - v.normalized * max;
        if (v.magnitude > Screen.height * 0.01f) inputDir = new Vector3(v.x, 0, v.y).normalized * Mathf.Clamp01(v.magnitude / max * 1.4f);
    }
    public override void BuildHud(RectTransform hud)
    {
        genLabel = BGUI.Label(hud, "", 52, BGUI.Accent, TextAlignmentOptions.Center, true, "Gen"); BGUI.Place(genLabel.rectTransform, new Vector2(.5f, 1), new Vector2(620, 90), new Vector2(0, -50), new Vector2(.5f, 1));
        genLabel.textWrappingMode = TextWrappingModes.NoWrap; genLabel.enableAutoSizing = true; genLabel.fontSizeMin = 32; genLabel.fontSizeMax = 52;
        growBar = BGUI.Bar(hud, new Color(0, 0, 0, 0.4f), BGUI.Good, new Vector2(560, 40)); BGUI.Place((RectTransform)growBar.transform.parent, new Vector2(.5f, 1), new Vector2(560, 40), new Vector2(0, -150), new Vector2(.5f, 1));
        sizeLabel = BGUI.Label(growBar.transform.parent, "", 28, Color.white); BGUI.Stretch(sizeLabel.rectTransform);
        timeBar = BGUI.Bar(hud, new Color(0, 0, 0, 0.4f), BGUI.Accent2, new Vector2(560, 18)); BGUI.Place((RectTransform)timeBar.transform.parent, new Vector2(.5f, 1), new Vector2(560, 18), new Vector2(0, -200), new Vector2(.5f, 1));
        habitatLabel = BGUI.Label(hud, "", 32, BGUI.Accent2); BGUI.Place(habitatLabel.rectTransform, new Vector2(.5f, 1), new Vector2(920, 54), new Vector2(0, -235), new Vector2(.5f, 1));
        habitatLabel.enableAutoSizing = true; habitatLabel.fontSizeMin = 23; habitatLabel.fontSizeMax = 32; habitatLabel.raycastTarget = false;
        ecologyLabel = BGUI.Label(hud, "", 26, BGUI.TextDim); BGUI.Place(ecologyLabel.rectTransform, new Vector2(.5f, 1), new Vector2(950, 78), new Vector2(0, -285), new Vector2(.5f, 1));
        ecologyLabel.enableAutoSizing = true; ecologyLabel.fontSizeMin = 20; ecologyLabel.fontSizeMax = 26; ecologyLabel.raycastTarget = false;
        scoreT = BGUI.Label(hud, "0", 64, Color.white, TextAlignmentOptions.Center, true, "Score"); BGUI.Place(scoreT.rectTransform, new Vector2(.5f, 0), new Vector2(600, 100), new Vector2(0, 60), new Vector2(.5f, 0));
        var cp = BGUI.Panel(hud, new Color(0, 0, 0, 0.3f), false, "Coins"); BGUI.Place(cp.rectTransform, new Vector2(1, 1), new Vector2(200, 86), new Vector2(-40, -56), new Vector2(1, 1));
        var ci = BGUI.Img(cp.transform, "star", BGUI.Accent); BGUI.Place(ci.rectTransform, new Vector2(0, .5f), new Vector2(52, 52), new Vector2(16, 0), new Vector2(0, .5f));
        coinsT = BGUI.Label(cp.transform, "0", 42, Color.white, TextAlignmentOptions.Right); BGUI.Stretch(coinsT.rectTransform, 74, 0, 20, 0);
        dashBtn = BGUI.IconButton(hud, "bolt", BGUI.Accent2, () => Dash(), 180); BGUI.Place((RectTransform)dashBtn.transform, new Vector2(1, 0), new Vector2(180, 180), new Vector2(-60, 160), new Vector2(1, 0));
        dashBtn.gameObject.SetActive(false);
        var dashText = BGUI.Label(dashBtn.transform, BGLoc.T("eco_dash", "DASH"), 27, Color.white);
        BGUI.Place(dashText.rectTransform, new Vector2(.5f, 0), new Vector2(170, 45), new Vector2(0, -15)); dashText.raycastTarget = false;
    }
    void UpdateHud()
    {
        if (!genLabel) return;
        string gt = BGLoc.F("gen_n", "GENERATION {0}", gen); if (cachedGenText != gt) { cachedGenText = gt; genLabel.text = gt; }
        growBar.fillAmount = Mathf.Clamp01((player.size - startSize) / Mathf.Max(0.01f, targetSize - startSize));
        sizeLabel.text = player.size >= targetSize && (!ObjectiveReady || genAge < MinimumStageSeconds)
            ? BGLoc.T("eco_adapt", "ADAPT") : BGLoc.T("evolve_bar", "EVOLVE");
        timeBar.fillAmount = genT / genLen; timeBar.color = genT < 10 ? BGUI.Danger : BGUI.Accent2;
        if (cachedScore != BGRun.Score) { cachedScore = BGRun.Score; scoreT.text = BGUI.Num(cachedScore); }
        if (cachedCoins != BGRun.Coins) { cachedCoins = BGRun.Coins; coinsT.text = cachedCoins.ToString(); }
        if (habitatLabel) habitatLabel.text = HabitatName(habitat);
        if (ecologyLabel) ecologyLabel.text = genAge < 4f ? HabitatHint(habitat) : ObjectiveText();
        if (dashBtn) dashBtn.interactable = dashCd <= 0 && !choosing;
    }

    // ============================================================ BOT
    // Bot drives tutorial steps correctly, waits for hand.Age > 1.2f before acting
    bool botActive; Vector3 botDir; string motionMode;
    public override void BotTick()
    {
        botActive = true;
        if (motionMode == "swallow" || motionMode == "swim") { botDir = Vector3.forward; return; }
        Vector3 pp = player.t.position, best = Vector3.zero; float bd = 1e9f; Vector3 flee = Vector3.zero;
        bool tutWaiting = flow != null && flow.Showing && flow.Hand != null && flow.Hand.Age < 1.2f;
        // Don't act until the hand has been visible long enough for the autotest screenshot
        if (!tutWaiting)
        {
            foreach (var n in npcs)
            {
                if (!n.alive) continue; var to = n.t.position - pp; float d = to.magnitude;
                float dangerRange = flow != null && flow.Is(2) && flow.Showing ? 10f : 5.5f * Mathf.Sqrt(player.size);
                if (n.size > player.size * EatRatio(false) && d < dangerRange) flee -= to.normalized / Mathf.Max(.5f, d);
                else if (player.size > n.size * EatRatio(true) && d < bd && d < ViewRadius * 1.1f) { bd = d; best = to + n.vel * .16f; }
            }
            // Chase the readable green targets. Nutrients supplement the hunt instead of
            // distracting the bot into grazing through a generation without eating blobs.
            if (best == Vector3.zero)
                foreach (var f in food) { var to = f.position - pp; if (to.magnitude < bd) { bd = to.magnitude; best = to; } }
        }
        var want = flee.sqrMagnitude > 0.01f ? flee.normalized : best.normalized; want.y = 0; botDir = want.normalized;
        if (!tutWaiting && !ObjectiveReady)
        {
            if ((habitat == 1 || habitat == 5) && DiagnosticBloomTarget)
                best = DiagnosticBloomTarget.position - pp;
            else if (habitat == 1)
            {
                var f = NearestFood(); if (f) best = f.position - pp;
            }
            else if (habitat == 2) best = currentDir + Vector3.Cross(Vector3.up, currentDir) * .65f;
            else if (habitat == 3)
            {
                B hunter = null; float distance = float.MaxValue;
                foreach (var n in npcs)
                    if (n.alive && n.size > player.size * 1.15f && (n.species == 3 || n.species == 4))
                    {
                        float d = (n.t.position - pp).sqrMagnitude;
                        if (d < distance) { distance = d; hunter = n; }
                    }
                if (hunter != null)
                {
                    if (hunter.huntState == 1 || hunter.huntState == 2)
                        botDir = Vector3.Cross(Vector3.up, hunter.strikeDir).normalized;
                    else botDir = distance > 12f ? (hunter.t.position - pp).normalized : Vector3.zero;
                    return;
                }
            }
            else if (habitat == 4)
            {
                float distance = float.MaxValue;
                foreach (var n in npcs) if (n.alive && n.species == 1 && player.size > n.size * EatRatio(true))
                {
                    float d = (n.t.position - pp).sqrMagnitude;
                    if (d < distance) { distance = d; best = n.t.position - pp; }
                }
            }
            botDir = (best.normalized + flee * 2f).normalized;
        }
    }
    public override void BotForceEnd() { if (playing) Die("eaten"); }

    // ============================================================ PREVIEW SEED (for winrun -bgseeds)
    public override void PreviewSeed(string tag, int seed)
    {
        if (tag == "gen" || tag == "")
        {
            // Show background for generation seed
            worldSeed = 7341;
            if (microcosm) { microcosm.SetHabitat(worldSeed, seed + 1, seed % 6, true); microcosm.Tick(0); }
        }
    }

    public override float StageMotion(string tag)
    {
        if (tag == "ecology")
        {
            int seed; if (!int.TryParse(BG.ArgValue("-darwinseed", "731"), out seed)) seed = 731;
            URandom.InitState(seed); StartRun();
            Debug.Log("BG_RESULT darwin_ecology_seed=" + seed);
            return 70f;
        }
        if (tag == "swallow" || tag == "swim")
        {
            motionMode = tag; if (flow != null) flow.HideHand();
            player.t.position = new Vector3(0, player.t.position.y, 0); player.t.rotation = Quaternion.identity;
            player.vel = Vector3.zero; player.visual.ResetMotion(); botActive = true; botDir = Vector3.forward;
            foreach (var n in npcs) { n.t.position += Vector3.right * 100f; n.alive = false; }
            foreach (var f in food) f.position += Vector3.right * 100f;
            if (tag == "swallow" && npcs.Count > 0)
            {
                var n = npcs[0]; n.alive = true; n.size = .57f; n.t.localScale = Vector3.one * n.size;
                n.t.position = player.t.position + Vector3.forward * 1.25f; n.vel = n.wander = Vector3.forward;
                n.visual.ResetMotion();
            }
            return 0;
        }
        return 0;
    }
}
