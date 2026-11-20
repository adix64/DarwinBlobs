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

public class DarwinGame : BGGame
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook() { SceneManager.sceneLoaded += (s, m) => { if (s.name == "MainScene" && FindAnyObjectByType<DarwinGame>() == null) new GameObject("DarwinGame").AddComponent<DarwinGame>(); }; }

    class B { public Transform t; public float size; public Vector3 vel, wander; public float wanderT; public Renderer body; public TrailRenderer trail; public bool alive; public Color col; public float fleeDur; }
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
    TextMeshProUGUI genLabel, sizeLabel, scoreT, coinsT; Image growBar, timeBar; Button dashBtn; RectTransform cardLayer;
    Vector2 origin; bool drag; Vector3 inputDir;
    const int FoodCount = 90;

    // ---- background ----
    VoronoiBg[] bgLayers;
    class VoronoiBg { public Transform quad; public Material mat; public float parallax; public float scrollX; }
    static readonly Color[][] GenPalettes = {
        new[]{ new Color(0.0f,0.55f,0.45f), new Color(0.0f,0.35f,0.3f) },   // gen 1: teal
        new[]{ new Color(0.1f,0.2f,0.6f),   new Color(0.05f,0.1f,0.4f) },   // gen 2: blue
        new[]{ new Color(0.5f,0.1f,0.6f),   new Color(0.3f,0.05f,0.4f) },   // gen 3: purple
        new[]{ new Color(0.6f,0.4f,0.0f),   new Color(0.4f,0.2f,0.0f) },    // gen 4: amber
        new[]{ new Color(0.6f,0.0f,0.1f),   new Color(0.4f,0.0f,0.1f) },    // gen 5: crimson
        new[]{ new Color(0.0f,0.4f,0.6f),   new Color(0.0f,0.2f,0.4f) },    // gen 6: cyan
        new[]{ new Color(0.0f,0.6f,0.1f),   new Color(0.0f,0.4f,0.05f) },   // gen 7: green
        new[]{ new Color(0.5f,0.5f,0.0f),   new Color(0.3f,0.3f,0.0f) },    // gen 8: chartreuse
        new[]{ new Color(0.1f,0.1f,0.6f),   new Color(0.05f,0.05f,0.3f) },  // gen 9+: deep blue
    };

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
        mpb = new MaterialPropertyBlock();
        var others = FindObjectsByType<OtherBlob>(FindObjectsSortMode.None);
        foreach (var o in others) { o.enabled = false; foreach (var r in o.GetComponentsInChildren<Rigidbody>()) r.isKinematic = true; foreach (var c in o.GetComponentsInChildren<Collider>()) c.enabled = false; }
        npcTemplate = others.Length > 0 ? others[0].gameObject : null;
        foreach (var o in others) npcs.Add(MakeB(o.transform, URandom.Range(0.6f, 1.6f)));
        for (int i = npcs.Count; i < 26 && npcTemplate; i++) npcs.Add(MakeB(Instantiate(npcTemplate).transform, 1f));
        RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.55f);
        var eye = pc.transform.Find("EyeL"); foodMat = eye ? new Material(eye.GetComponent<MeshRenderer>().sharedMaterial) : null;
        for (int i = 0; i < FoodCount; i++)
        {
            var f = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(f.GetComponent<Collider>());
            if (foodMat) f.GetComponent<MeshRenderer>().sharedMaterial = foodMat;
            f.transform.localScale = Vector3.one * 0.22f; food.Add(f.transform); foodCol.Add(Color.HSVToRGB(URandom.Range(0.1f, 0.55f), 0.6f, 1f));
        }
        var halo = new GameObject("Halo"); halo.transform.SetParent(player.t, false); halo.transform.localPosition = new Vector3(0, -0.2f, 0); halo.transform.localRotation = Quaternion.Euler(90, 0, 0);
        haloSr = halo.AddComponent<SpriteRenderer>(); haloSr.sprite = BGUI.Sprite("ring"); haloSr.color = new Color(1, 1, 1, 0.5f); halo.transform.localScale = Vector3.one * 1.9f;
        BuildVoronoiBg();
        ApplyCosmetics();
        ResetWorld(1f);
        BGShell.Create(this);
    }

    // ============================================================ VORONOI BACKGROUND
    void BuildVoronoiBg()
    {
        bgLayers = new VoronoiBg[3];
        float[] parallaxRates = { 0.08f, 0.18f, 0.32f };
        float[] scales = { 14f, 9f, 6f };
        float[] brightness = { 0.18f, 0.22f, 0.28f };
        int[] texSizes = { 256, 192, 128 };
        for (int i = 0; i < 3; i++)
        {
            var l = new VoronoiBg();
            l.parallax = parallaxRates[i];
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(go.GetComponent<Collider>());
            go.name = "VoronoiBg_" + i;
            l.quad = go.transform;
            var mr = go.GetComponent<MeshRenderer>();
            var tex = MakeVoronoiTex(texSizes[i], scales[i], i * 100, brightness[i], GenPalettes[0]);
            var mat = BGShaders.Unlit(tex, Color.white);
            // renderQueue < 2000 (Geometry) so it draws behind blobs
            mat.renderQueue = 1500 + i * 10;
            mr.sharedMaterial = mat;
            l.mat = mat;
            // Top-down game: camera is above (high y), quads lie flat on the xz plane below the blobs
            // Quad faces up by default, rotate to lie flat
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            float yDepth = player.t.position.y - 1f - i * 0.5f; // slightly below the blobs
            go.transform.position = new Vector3(0, yDepth, 0);
            // Scale to cover a large area of the world (blobs range ~30 units)
            float worldSize = 80f + i * 20f;
            go.transform.localScale = new Vector3(worldSize, worldSize, 1f);
            bgLayers[i] = l;
        }
    }

    Texture2D MakeVoronoiTex(int size, float scale, int seed, float brightness, Color[] palette)
    {
        int w = size, h = size;
        var px = new Color32[w * h];
        Color darkBase = palette[1];
        Color edgeGlow = palette[0];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)w * scale;
                float v = y / (float)h * scale;
                var worley = BGNoise.Worley(u, v, seed);
                float f1 = worley.x, f2 = worley.y, cellId = worley.z;
                // Edge factor: small when near a cell boundary (f2-f1 small)
                float edge = 1f - Mathf.Clamp01((f2 - f1) * 6f);
                // Centre glow: strong near cell centre (f1 small)
                float centre = Mathf.Exp(-f1 * f1 * 8f);
                // Soft noise variation per cell using cellId for subtle hue shift
                float cellNoise = BGNoise.Fbm(u * 0.4f, v * 0.4f, seed + (int)(cellId * 999), 2);
                // Base dark cell colour, slightly varied by cell
                Color cellColor = Color.Lerp(darkBase * 0.6f, darkBase, cellNoise);
                // Bioluminescent edge glow
                Color glowColor = Color.Lerp(edgeGlow * 0.4f, edgeGlow, edge) * edge;
                // Centre light
                Color centreColor = edgeGlow * centre * 0.5f;
                Color final = cellColor + glowColor + centreColor;
                final *= brightness * 2.0f;
                // Ensure darker than blobs (clamp luminance)
                float maxComp = Mathf.Max(final.r, Mathf.Max(final.g, final.b));
                if (maxComp > 0.4f) { float s = 0.4f / maxComp; final.r *= s; final.g *= s; final.b *= s; }
                final.a = 1f;
                px[y * w + x] = final;
            }
        }
        var t = new Texture2D(w, h, TextureFormat.RGB24, false);
        t.wrapMode = TextureWrapMode.Repeat;
        t.filterMode = FilterMode.Bilinear;
        t.SetPixels32(px);
        t.Apply(false, false);
        return t;
    }

    void UpdateBgForGen(int g)
    {
        if (bgLayers == null) return;
        int pi = Mathf.Clamp(g - 1, 0, GenPalettes.Length - 1);
        var pal = GenPalettes[pi];
        float[] brightness = { 0.18f, 0.22f, 0.28f };
        float[] scales = { 14f, 9f, 6f };
        int[] texSizes = { 256, 192, 128 };
        for (int i = 0; i < bgLayers.Length; i++)
        {
            var l = bgLayers[i];
            var tex = MakeVoronoiTex(texSizes[i], scales[i], i * 100 + g * 7, brightness[i], pal);
            l.mat.mainTexture = tex;
        }
    }

    void UpdateBgPositions(float dt)
    {
        if (bgLayers == null) return;
        Vector3 pp = player.t.position;
        for (int i = 0; i < bgLayers.Length; i++)
        {
            var l = bgLayers[i];
            if (!l.quad) continue;
            l.scrollX += dt * 0.015f * (i + 1);
            // Parallax: layer follows player position at a reduced rate (creates depth illusion)
            float px = pp.x * (1f - l.parallax);
            float pz = pp.z * (1f - l.parallax);
            float yDepth = pp.y - 1f - i * 0.5f;
            l.quad.position = new Vector3(px, yDepth, pz);
            // Scroll the UV texture for subtle animation
            float worldSize = 80f + i * 20f;
            l.mat.mainTextureOffset = new Vector2(l.scrollX, pp.z / worldSize * 0.3f);
            l.mat.mainTextureScale = new Vector2(1f, 1f);
        }
    }

    // ============================================================ WORLD
    B MakeB(Transform t, float size)
    {
        var b = new B { t = t, size = size, alive = true, body = t.Find("PlayerMesh") ? t.Find("PlayerMesh").GetComponent<Renderer>() : t.GetComponentInChildren<Renderer>(), trail = t.GetComponent<TrailRenderer>() };
        foreach (var bl in t.GetComponents<Blob>()) bl.enabled = false;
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
        if (b.body == null) return;
        b.body.GetPropertyBlock(mpb); mpb.SetColor("_Color", c); mpb.SetColor("_BaseColor", c); b.body.SetPropertyBlock(mpb);
        if (b.trail) { var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(c, 0) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.8f, .5f), new GradientAlphaKey(0, 1) }); b.trail.colorGradient = g; }
    }

    void ResetWorld(float pSize)
    {
        player.size = pSize; player.t.position = new Vector3(0, player.t.position.y, 0); player.vel = Vector3.zero;
        foreach (var n in npcs) Respawn(n, true);
        for (int i = 0; i < food.Count; i++) RespawnFood(i, true);
    }
    float ViewRadius => cam.orthographic ? cam.orthographicSize * 1.2f : cam.transform.position.y * 0.75f;
    void Respawn(B n, bool anywhere)
    {
        float r = ViewRadius; float ang = URandom.value * Mathf.PI * 2;
        float dist = anywhere ? URandom.Range(r * 0.5f, r * 2.2f) : URandom.Range(r * 1.25f, r * 1.8f);
        var p = player.t.position + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * dist; p.y = player.t.position.y;
        n.t.position = p; n.alive = true; n.t.gameObject.SetActive(true);
        float ps = player.size; float roll = URandom.value;
        n.size = roll < 0.62f ? URandom.Range(0.35f, 0.8f) * ps : roll < 0.85f ? URandom.Range(0.85f, 1.15f) * ps : URandom.Range(1.3f, 2.1f) * ps;
        n.col = Color.HSVToRGB(URandom.Range(0f, 1f), 0.55f, 0.95f); n.wander = URandom.insideUnitSphere; n.wander.y = 0;
        n.fleeDur = 0f;
        if (n.trail) n.trail.Clear();
    }
    void RespawnFood(int i, bool anywhere)
    {
        float r = ViewRadius; float ang = URandom.value * Mathf.PI * 2; float d = anywhere ? URandom.Range(1f, r * 1.6f) : URandom.Range(r * 1.1f, r * 1.6f);
        food[i].position = player.t.position + new Vector3(Mathf.Cos(ang) * d, 0, Mathf.Sin(ang) * d);
        food[i].gameObject.SetActive(true);
        var mr = food[i].GetComponent<MeshRenderer>(); mr.GetPropertyBlock(mpb); mpb.SetColor("_BaseColor", foodCol[i]); mpb.SetColor("_EmissionColor", foodCol[i]); mr.SetPropertyBlock(mpb);
    }

    // ============================================================ FLOW
    public override void OnMenu() { playing = false; if (flow != null) flow.HideHand(); if (cardLayer) Destroy(cardLayer.gameObject); choosing = false; Time.timeScale = 1; }
    public override void StartRun()
    {
        foreach (var m in muts) m.lv = 0;
        eaten = foodEaten = 0; dashCd = 0; gen1EatenAtEnd = 0; ResetWorld(1f); player.t.gameObject.SetActive(true); player.alive = true;
        tutAvoidShown = false; tutGrowShown = false;
        // Set up 4-step tutorial flow
        flow = BGTutorialFlow.Begin("darwin", 4);
        playing = true; StartGen(1);
    }
    void StartGen(int g)
    {
        gen = g; startSize = player.size; targetSize = player.size * BGRemote.F("darwin_growth_per_gen", 1.6f);
        genLen = BGRemote.F("darwin_gen_seconds", 70f); genT = genLen; spikesLeft = Lv("spikes");
        BGRun.Max("generation", g);
        BGOverlay.I.Float(player.t.position, BGLoc.F("gen_n", "GENERATION {0}", g), BGUI.Accent, 110, cam);
        UpdateBgForGen(g);
        UpdateHud();
    }
    public override void ContinueRun() { playing = true; player.alive = true; player.t.gameObject.SetActive(true); genT = Mathf.Max(genT, 25f); ClearNear(6f); BGAudio.Synth("powerup"); }
    void ClearNear(float r) { foreach (var n in npcs) if (n.size > player.size && (n.t.position - player.t.position).magnitude < r * player.size) Respawn(n, false); }
    public override void CleanupRun() { playing = false; choosing = false; Time.timeScale = 1; if (cardLayer) Destroy(cardLayer.gameObject); if (flow != null) flow.HideHand(); BGSave.Flush(); }
    public override string GameOverTitle => BGLoc.T("extinct", "EXTINCT!");
    public override string ResultsExtra() => BGLoc.F("dar_results", "Generation {0}  •  Blobs eaten {1}  •  Size {2}", gen, eaten, player.size.ToString("0.0"));
    public override void SetPaused(bool p)
    {
        // If the mutation panel is open when pausing, auto-pick and dismiss it so pause works cleanly
        if (p && choosing && cardLayer)
        {
            var pool2 = muts.FindAll(m2 => m2.lv < m2.max);
            if (pool2.Count > 0) Choose(pool2[0]);
        }
        Time.timeScale = p || choosing ? 0 : 1;
        if (flow != null) { if (p) flow.HideHand(); }
    }
    int Lv(string id) { foreach (var m in muts) if (m.id == id) return m.lv; return 0; }

    // ============================================================ UPDATE
    void Update()
    {
        float dt = Time.deltaTime;
        bool live = playing && !choosing && BGShell.I.Current == BGShell.State.Playing;
        if (BGShell.I.Current == BGShell.State.Paused || choosing) return;
        if (live) ReadInput(); else inputDir = new Vector3(Mathf.Sin(Time.time * 0.4f), 0, Mathf.Cos(Time.time * 0.3f));
        // player motion
        float spd = BaseSpeed(player.size) * (1 + 0.15f * Lv("flagella")) * (dashT > 0 ? 2.6f : 1f) * (live ? 1f : 0.5f);
        player.vel = Vector3.Lerp(player.vel, inputDir * spd, dt * 6f);
        Move(player, dt);
        if (dashT > 0) dashT -= dt; if (dashCd > 0) dashCd -= dt;
        if (dashBtn) dashBtn.gameObject.SetActive(live && Lv("dash") > 0);
        // npcs - with improved prey AI (slower, notice later, flee briefly)
        float preySpeedMult = BGRemote.F("darwin_prey_speed_mult", 0.72f);
        float preyDetect   = BGRemote.F("darwin_prey_detect",    0.55f);   // multiplier on sense radius for prey fleeing
        float preyFleeDur  = BGRemote.F("darwin_prey_flee_time", 2.2f);    // seconds of active flee before resuming wander
        float sense = 7f * Mathf.Sqrt(player.size) * (1 - 0.25f * Lv("camo"));
        foreach (var n in npcs)
        {
            if (!n.alive) continue;
            var to = player.t.position - n.t.position; float d = to.magnitude;
            Vector3 want;
            bool isHunter = n.size > player.size * EatRatio(false);
            bool isPrey   = player.size > n.size * EatRatio(true);
            if (live && isHunter && d < sense)
            {
                want = to.normalized; // hunt the player
            }
            else if (live && isPrey && d < sense * preyDetect)
            {
                // Start/reset flee timer when first detected
                if (n.fleeDur <= 0) n.fleeDur = preyFleeDur;
                n.fleeDur -= dt;
                if (n.fleeDur > 0) want = -to.normalized; // flee
                else want = n.wander.normalized;           // stamina exhausted → wander
            }
            else
            {
                n.fleeDur = 0f; // not being chased, reset stamina
                n.wanderT -= dt; if (n.wanderT <= 0) { n.wanderT = URandom.Range(1f, 3.5f); n.wander = Quaternion.Euler(0, URandom.Range(-90f, 90f), 0) * (n.wander.sqrMagnitude > 0 ? n.wander.normalized : Vector3.forward); }
                want = n.wander.normalized;
            }
            // Prey are slower than the player; predators move at their original speed
            float npcSpd = isPrey && !isHunter ? BaseSpeed(n.size) * preySpeedMult : BaseSpeed(n.size) * 0.82f;
            n.vel = Vector3.Lerp(n.vel, want * npcSpd, dt * 3f);
            Move(n, dt);
            if (d > ViewRadius * 2.6f) Respawn(n, false);
            bool edible = player.size > n.size * EatRatio(true), danger = n.size > player.size * EatRatio(false);
            Color c = !live ? n.col : edible ? Color.Lerp(n.col, new Color(0.35f, 1f, 0.5f), 0.6f) : danger ? Color.Lerp(n.col, new Color(1f, 0.2f, 0.25f), 0.75f) : Color.Lerp(n.col, Color.white, 0.4f);
            Tint(n, c);
            if (live) Interact(n, d);
        }
        NpcVsNpc();
        // food
        float mag = Lv("magnet");
        for (int i = 0; i < food.Count; i++)
        {
            var f = food[i]; var tf = f.position - player.t.position; tf.y = 0; float df = tf.magnitude;
            if (mag > 0 && df < 3f + 1.5f * mag) f.position -= tf.normalized * dt * (2f + mag);
            if (df < player.size * 0.5f + 0.1f && live) { Grow(player, 0.035f * (1 + 0.3f * Lv("metab"))); foodEaten++; BGRun.Add("food"); BGRun.Score += 1; BGAudio.Synth("pop", 0.25f, 1.4f + URandom.value * 0.4f); RespawnFood(i, false); }
            else if (df > ViewRadius * 2f) RespawnFood(i, false);
            f.position = new Vector3(f.position.x, player.t.position.y, f.position.z);
        }
        if (haloSr) { haloSr.color = new Color(1, 1, 1, live ? 0.35f + 0.25f * Mathf.Sin(Time.time * 4f) : 0f); }
        // camera
        float h = camH * Mathf.Lerp(1f, 1f + (player.size - 1f) * 0.75f, 1f);
        var cp = cam.transform.position; cam.transform.position = Vector3.Lerp(cp, new Vector3(player.t.position.x, h, player.t.position.z), dt * 4f);
        UpdateBgPositions(dt);
        if (!live) return;
        genT -= dt;
        // tutorial steps
        UpdateTutorial(dt);
        if (player.size >= targetSize) Evolve();
        else if (genT <= 0) Die("starved");
        UpdateHud();
    }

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
                flow.Show(BGHand.Tap(BGShell.I.Hud,
                    BGHand.AtWorld(predator.t, cam),
                    BGLoc.T("tut_dar_avoid", "Flee red blobs!")));
            }
        }
        else if (flow.Is(2) && flow.Hand != null && flow.Hand.Age > 2.0f)
        {
            // Complete after the player has seen the warning (time-based for reliability)
            flow.Complete(); BGSave.Flush();
        }

        // Step 3: fill the growth bar – shown at ~25% progress, completed on evolve
        float growPct = Mathf.Clamp01((player.size - startSize) / Mathf.Max(0.01f, targetSize - startSize));
        if (flow.NeedsShow(3) && growPct > 0.2f && !tutGrowShown)
        {
            tutGrowShown = true;
            if (growBar != null)
                flow.Show(BGHand.Tap(BGShell.I.Hud,
                    BGHand.AtWorld(() =>
                    {
                        if (!growBar) return Vector3.zero;
                        return cam.ScreenToWorldPoint(new Vector3(Screen.width * 0.5f, Screen.height * 0.75f, 1f));
                    }, cam),
                    BGLoc.T("tut_dar_grow", "Fill bar to evolve!")));
        }
        else if (flow.Is(3) && flow.Hand != null && flow.Hand.Age > 1.2f && player.size >= targetSize)
        {
            flow.Complete(); BGSave.Flush();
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
            float d = (n.t.position - player.t.position).magnitude;
            if (d < 8f && d < bd) { bd = d; best = n; }
        }
        return best;
    }

    float EatRatio(bool playerEats) => playerEats ? 1.15f - 0.06f * Lv("mouth") : 1.15f;
    static float BaseSpeed(float s) => 4.2f / Mathf.Pow(s, 0.35f) + 0.6f;
    void Move(B b, float dt)
    {
        b.t.position += b.vel * dt;
        if (b.vel.sqrMagnitude > 0.01f) b.t.rotation = Quaternion.Slerp(b.t.rotation, Quaternion.LookRotation(b.vel.normalized), dt * 8f);
        b.t.localScale = Vector3.Lerp(b.t.localScale, Vector3.one * b.size, dt * 6f);
        if (b.trail) b.trail.widthMultiplier = b.t.localScale.x * 2f;
    }
    void Grow(B b, float area) { b.size = Mathf.Sqrt(b.size * b.size + area); }
    void Interact(B n, float d)
    {
        float touch = (player.size + n.size) * 0.5f * 0.8f;
        if (d > touch) return;
        if (player.size > n.size * EatRatio(true))
        {
            Grow(player, n.size * n.size * 0.55f * (1 + 0.15f * Lv("metab"))); eaten++; BGRun.Add("blobs_eaten"); BGRun.Score += Mathf.RoundToInt(10 * n.size * 10);
            if (eaten % 3 == 0) BGRun.Coins++;
            BGAudio.Synth("squish", 0.6f, 1.2f / Mathf.Sqrt(n.size)); BGHaptics.Medium(); BGJuice.Shake(0.1f);
            BGTween.Punch(player.t, 0.18f, 0.25f);
            Respawn(n, false);
        }
        else if (n.size > player.size * EatRatio(false))
        {
            if (spikesLeft > 0) { spikesLeft--; n.size *= 0.7f; BGAudio.Synth("bonk", 0.8f); BGHaptics.Heavy(); BGJuice.Shake(0.3f); player.vel = -(n.t.position - player.t.position).normalized * 8f; BGOverlay.I.Float(player.t.position, BGLoc.T("spiked", "SPIKED!"), BGUI.Accent2, 70, cam); return; }
            Die("eaten");
        }
        else { var away = (player.t.position - n.t.position).normalized; player.vel += away * 3f; n.vel -= away * 3f; }
    }
    void NpcVsNpc()
    {
        for (int i = 0; i < npcs.Count; i++)
            for (int j = i + 1; j < npcs.Count; j++)
            {
                var a = npcs[i]; var b = npcs[j]; if (!a.alive || !b.alive) continue;
                var d = (a.t.position - b.t.position).magnitude; if (d > (a.size + b.size) * 0.4f) continue;
                if (a.size > b.size * 1.2f) { Grow(a, b.size * b.size * 0.4f); Respawn(b, false); }
                else if (b.size > a.size * 1.2f) { Grow(b, a.size * a.size * 0.4f); Respawn(a, false); }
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
        if (why == "eaten") { var pt = player.t; BGTween.Run(0.3f, k => { if (pt) pt.localScale = Vector3.one * player.size * (1 - k); }, Ease.InBack, () => { if (pt) pt.gameObject.SetActive(false); }); }
        if (flow != null) flow.HideHand();
        GameOver(why);
    }

    // ============================================================ EVOLUTION
    void Evolve()
    {
        // Complete tutorial step 3 (fill growth bar) on first evolution
        if (flow != null && flow.Is(3) && flow.Hand != null && flow.Hand.Age > 1.2f) { flow.Complete(); BGSave.Flush(); }
        // Also finish remaining tutorial steps if we get here without them completing naturally
        if (flow != null && !flow.Done && gen == 1) { flow.Finish(); BGSave.Flush(); }
        // Log gen1 eaten count for difficulty tracking
        if (gen == 1) { gen1EatenAtEnd = eaten; Debug.Log("BG_RESULT darwin_gen1_eaten=" + gen1EatenAtEnd); }
        BGRun.Score += 200 * gen; BGRun.Coins += 3 + gen; BGRun.Add("evolutions");
        BGAudio.Synth("success", 0.9f); BGHaptics.Success(); BGOverlay.Flash(new Color(0.6f, 1f, 0.6f, 0.4f)); BGJuice.Shake(0.2f);
        choosing = true; Time.timeScale = 0;
        var pool = muts.FindAll(m => m.lv < m.max); var pick = new List<Mut>();
        while (pick.Count < 3 && pool.Count > 0) { var m = pool[URandom.Range(0, pool.Count)]; pool.Remove(m); pick.Add(m); }
        cardLayer = BGUI.Rect(BGShell.I.Root, "Mutations"); BGUI.Stretch(cardLayer);
        var dim = cardLayer.gameObject.AddComponent<Image>(); dim.color = new Color(0, 0.05f, 0.03f, 0.72f);
        var t = BGUI.Label(cardLayer, BGLoc.T("evolve", "EVOLUTION!"), 110, BGUI.Accent, TextAlignmentOptions.Center, true); BGUI.Place(t.rectTransform, new Vector2(.5f, .5f), new Vector2(1000, 150), new Vector2(0, 520));
        var st = BGUI.Label(cardLayer, BGLoc.T("pick_mutation", "Choose a mutation"), 44, Color.white); BGUI.Place(st.rectTransform, new Vector2(.5f, .5f), new Vector2(900, 70), new Vector2(0, 420));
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
        }
        if (botActive) BGTween.Delay(0.8f, () => { if (choosing) Choose(pick[0]); });
    }
    void Choose(Mut m)
    {
        if (!choosing) return;
        m.lv++; BGRun.Add("mutations"); BGAnalytics.Log("mutation_pick", "id", m.id, "gen", gen);
        BGAudio.Synth("unlock", 0.8f);
        if (cardLayer) Destroy(cardLayer.gameObject);
        choosing = false; Time.timeScale = 1;
        StartGen(gen + 1);
    }
    void Dash() { if (dashCd > 0 || Lv("dash") == 0 || !playing) return; dashT = 0.35f; dashCd = 3.5f - 0.8f * Lv("dash"); BGAudio.Synth("whoosh", 0.8f); BGHaptics.Light(); }

    // ============================================================ INPUT + HUD
    void ReadInput()
    {
        if (botActive) { inputDir = botDir; return; }
        var k = new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical"));
        if (Input.GetKeyDown(KeyCode.Space)) Dash();
        if (k.sqrMagnitude > 0.01f) { inputDir = k.normalized; return; }
        Vector2 p; bool down, began;
        if (Input.touchCount > 0) { var t = Input.GetTouch(0); p = t.position; began = t.phase == TouchPhase.Began; down = t.phase != TouchPhase.Ended && t.phase != TouchPhase.Canceled; if (Input.touchCount > 1 && Input.GetTouch(1).phase == TouchPhase.Began) Dash(); }
        else { p = Input.mousePosition; began = Input.GetMouseButtonDown(0); down = Input.GetMouseButton(0); }
        if (BGShell.I.AnyModal) return;
        if (began) { origin = p; drag = true; }
        if (!down) { drag = false; inputDir = Vector3.Lerp(inputDir, Vector3.zero, Time.deltaTime * 2f); return; }
        if (!drag) return;
        var v = p - origin; float max = Screen.height * 0.07f; if (v.magnitude > max) origin = p - v.normalized * max;
        if (v.magnitude > Screen.height * 0.01f) inputDir = new Vector3(v.x, 0, v.y).normalized * Mathf.Clamp01(v.magnitude / max * 1.4f);
    }
    public override void BuildHud(RectTransform hud)
    {
        genLabel = BGUI.Label(hud, "", 60, BGUI.Accent, TextAlignmentOptions.Center, true, "Gen"); BGUI.Place(genLabel.rectTransform, new Vector2(.5f, 1), new Vector2(700, 90), new Vector2(0, -50), new Vector2(.5f, 1));
        growBar = BGUI.Bar(hud, new Color(0, 0, 0, 0.4f), BGUI.Good, new Vector2(560, 40)); BGUI.Place((RectTransform)growBar.transform.parent, new Vector2(.5f, 1), new Vector2(560, 40), new Vector2(0, -150), new Vector2(.5f, 1));
        sizeLabel = BGUI.Label(growBar.transform.parent, "", 28, Color.white); BGUI.Stretch(sizeLabel.rectTransform);
        timeBar = BGUI.Bar(hud, new Color(0, 0, 0, 0.4f), BGUI.Accent2, new Vector2(560, 18)); BGUI.Place((RectTransform)timeBar.transform.parent, new Vector2(.5f, 1), new Vector2(560, 18), new Vector2(0, -200), new Vector2(.5f, 1));
        scoreT = BGUI.Label(hud, "0", 64, Color.white, TextAlignmentOptions.Center, true, "Score"); BGUI.Place(scoreT.rectTransform, new Vector2(.5f, 0), new Vector2(600, 100), new Vector2(0, 60), new Vector2(.5f, 0));
        var cp = BGUI.Panel(hud, new Color(0, 0, 0, 0.3f), false, "Coins"); BGUI.Place(cp.rectTransform, new Vector2(1, 1), new Vector2(200, 86), new Vector2(-40, -56), new Vector2(1, 1));
        var ci = BGUI.Img(cp.transform, "star", BGUI.Accent); BGUI.Place(ci.rectTransform, new Vector2(0, .5f), new Vector2(52, 52), new Vector2(16, 0), new Vector2(0, .5f));
        coinsT = BGUI.Label(cp.transform, "0", 42, Color.white, TextAlignmentOptions.Right); BGUI.Stretch(coinsT.rectTransform, 74, 0, 20, 0);
        dashBtn = BGUI.IconButton(hud, "bolt", BGUI.Accent2, () => Dash(), 180); BGUI.Place((RectTransform)dashBtn.transform, new Vector2(1, 0), new Vector2(180, 180), new Vector2(-60, 160), new Vector2(1, 0));
        dashBtn.gameObject.SetActive(false);
    }
    void UpdateHud()
    {
        if (!genLabel) return;
        genLabel.text = BGLoc.F("gen_n", "GENERATION {0}", gen);
        growBar.fillAmount = Mathf.Clamp01((player.size - startSize) / Mathf.Max(0.01f, targetSize - startSize));
        sizeLabel.text = BGLoc.T("evolve_bar", "EVOLVE");
        timeBar.fillAmount = genT / genLen; timeBar.color = genT < 10 ? BGUI.Danger : BGUI.Accent2;
        scoreT.text = BGUI.Num(BGRun.Score); coinsT.text = BGRun.Coins.ToString();
    }

    // ============================================================ BOT
    // Bot drives tutorial steps correctly, waits for hand.Age > 1.2f before acting
    bool botActive; Vector3 botDir;
    public override void BotTick()
    {
        botActive = true;
        Vector3 pp = player.t.position, best = Vector3.zero; float bd = 1e9f; Vector3 flee = Vector3.zero;
        bool tutWaiting = flow != null && flow.Showing && flow.Hand != null && flow.Hand.Age < 1.2f;
        // Don't act until the hand has been visible long enough for the autotest screenshot
        if (!tutWaiting)
        {
            foreach (var n in npcs)
            {
                if (!n.alive) continue; var to = n.t.position - pp; float d = to.magnitude;
                if (n.size > player.size * EatRatio(false) && d < 6f * Mathf.Sqrt(player.size)) flee -= to.normalized / Mathf.Max(0.5f, d);
                else if (player.size > n.size * EatRatio(true) && d < bd) { bd = d; best = to; }
            }
            foreach (var f in food) { var to = f.position - pp; if (to.magnitude * 1.5f < bd) { bd = to.magnitude * 1.5f; best = to; } }
        }
        var want = flee.sqrMagnitude > 0.01f ? flee.normalized : best.normalized; want.y = 0; botDir = want.normalized;
    }
    public override void BotForceEnd() { if (playing) Die("eaten"); }

    // ============================================================ PREVIEW SEED (for winrun -bgseeds)
    public override void PreviewSeed(string tag, int seed)
    {
        if (tag == "gen" || tag == "")
        {
            // Show background for generation seed
            UpdateBgForGen(seed + 1);
        }
    }
}
