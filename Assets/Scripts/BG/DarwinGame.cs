// Darwin's Blobs — eat, evolve, survive. Built on the original squishy blob visuals.
// Each generation: grow to the target size before time runs out (or starve). Bigger blobs eat you.
// Evolving lets you pick 1 of 3 mutations. The AI ecosystem hunts, flees and eats each other.
using System.Collections.Generic;
using BatGizmo;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class DarwinGame : BGGame
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Hook() { SceneManager.sceneLoaded += (s, m) => { if (s.name == "MainScene" && FindAnyObjectByType<DarwinGame>() == null) new GameObject("DarwinGame").AddComponent<DarwinGame>(); }; }

    class B { public Transform t; public float size; public Vector3 vel, wander; public float wanderT; public Renderer body; public TrailRenderer trail; public bool alive; public Color col; }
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
    bool playing, choosing, tutorial; int gen, eaten, foodEaten, spikesLeft; float genT, genLen, targetSize, startSize, dashCd, dashT, tutT, camH;
    TextMeshProUGUI genLabel, sizeLabel, scoreT, coinsT; Image growBar, timeBar; Button dashBtn; RectTransform cardLayer; BGHint hint;
    Vector2 origin; bool drag; Vector3 inputDir;
    const int FoodCount = 90;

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
        foreach (var o in others) npcs.Add(MakeB(o.transform, Random.Range(0.6f, 1.6f)));
        for (int i = npcs.Count; i < 26 && npcTemplate; i++) npcs.Add(MakeB(Instantiate(npcTemplate).transform, 1f));
        RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.55f);
        var eye = pc.transform.Find("EyeL"); foodMat = eye ? new Material(eye.GetComponent<MeshRenderer>().sharedMaterial) : null;
        for (int i = 0; i < FoodCount; i++)
        {
            var f = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(f.GetComponent<Collider>());
            if (foodMat) f.GetComponent<MeshRenderer>().sharedMaterial = foodMat;
            f.transform.localScale = Vector3.one * 0.22f; food.Add(f.transform); foodCol.Add(Color.HSVToRGB(Random.Range(0.1f, 0.55f), 0.6f, 1f));
        }
        var halo = new GameObject("Halo"); halo.transform.SetParent(player.t, false); halo.transform.localPosition = new Vector3(0, -0.2f, 0); halo.transform.localRotation = Quaternion.Euler(90, 0, 0);
        haloSr = halo.AddComponent<SpriteRenderer>(); haloSr.sprite = BGUI.Sprite("ring"); haloSr.color = new Color(1, 1, 1, 0.5f); halo.transform.localScale = Vector3.one * 1.9f;
        ApplyCosmetics();
        ResetWorld(1f);
        BGShell.Create(this);
    }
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

    // ============================================================ WORLD
    void ResetWorld(float pSize)
    {
        player.size = pSize; player.t.position = new Vector3(0, player.t.position.y, 0); player.vel = Vector3.zero;
        foreach (var n in npcs) Respawn(n, true);
        for (int i = 0; i < food.Count; i++) RespawnFood(i, true);
    }
    float ViewRadius => cam.orthographic ? cam.orthographicSize * 1.2f : cam.transform.position.y * 0.75f;
    void Respawn(B n, bool anywhere)
    {
        float r = ViewRadius; float ang = Random.value * Mathf.PI * 2;
        float dist = anywhere ? Random.Range(r * 0.5f, r * 2.2f) : Random.Range(r * 1.25f, r * 1.8f);
        var p = player.t.position + new Vector3(Mathf.Cos(ang), 0, Mathf.Sin(ang)) * dist; p.y = player.t.position.y;
        n.t.position = p; n.alive = true; n.t.gameObject.SetActive(true);
        // size distribution keeps prey abundant and a few dangerous predators around
        float ps = player.size; float roll = Random.value;
        n.size = roll < 0.62f ? Random.Range(0.35f, 0.8f) * ps : roll < 0.85f ? Random.Range(0.85f, 1.15f) * ps : Random.Range(1.3f, 2.1f) * ps;
        n.col = Color.HSVToRGB(Random.Range(0f, 1f), 0.55f, 0.95f); n.wander = Random.insideUnitSphere; n.wander.y = 0;
        if (n.trail) n.trail.Clear();
    }
    void RespawnFood(int i, bool anywhere)
    {
        float r = ViewRadius; float ang = Random.value * Mathf.PI * 2; float d = anywhere ? Random.Range(1f, r * 1.6f) : Random.Range(r * 1.1f, r * 1.6f);
        food[i].position = player.t.position + new Vector3(Mathf.Cos(ang) * d, 0, Mathf.Sin(ang) * d);
        food[i].gameObject.SetActive(true);
        var mr = food[i].GetComponent<MeshRenderer>(); mr.GetPropertyBlock(mpb); mpb.SetColor("_BaseColor", foodCol[i]); mpb.SetColor("_EmissionColor", foodCol[i]); mr.SetPropertyBlock(mpb);
    }

    // ============================================================ FLOW
    public override void OnMenu() { playing = false; if (hint) hint.Hide(); if (cardLayer) Destroy(cardLayer.gameObject); choosing = false; Time.timeScale = 1; }
    public override void StartRun()
    {
        foreach (var m in muts) m.lv = 0;
        eaten = foodEaten = 0; dashCd = 0; ResetWorld(1f); player.t.gameObject.SetActive(true); player.alive = true;
        tutorial = !BGTutorial.Done("darwin_swim"); tutT = 0;
        if (tutorial) hint = BGHint.Show(BGShell.I.Hud, BGHint.Gesture.DragHorizontal, BGLoc.T("tut_dar1", "Drag to swim. Eat food and GREEN blobs. Flee RED ones!"), new Vector2(.5f, .22f));
        playing = true; StartGen(1);
    }
    void StartGen(int g)
    {
        gen = g; startSize = player.size; targetSize = player.size * BGRemote.F("darwin_growth_per_gen", 1.6f);
        genLen = BGRemote.F("darwin_gen_seconds", 70f); genT = genLen; spikesLeft = Lv("spikes");
        BGRun.Max("generation", g);
        BGOverlay.I.Float(player.t.position, BGLoc.F("gen_n", "GENERATION {0}", g), BGUI.Accent, 110, cam);
        UpdateHud();
    }
    public override void ContinueRun() { playing = true; player.alive = true; player.t.gameObject.SetActive(true); genT = Mathf.Max(genT, 25f); ClearNear(6f); BGAudio.Synth("powerup"); }
    void ClearNear(float r) { foreach (var n in npcs) if (n.size > player.size && (n.t.position - player.t.position).magnitude < r * player.size) Respawn(n, false); }
    public override void CleanupRun() { playing = false; choosing = false; Time.timeScale = 1; if (cardLayer) Destroy(cardLayer.gameObject); if (hint) hint.Hide(); }
    public override string GameOverTitle => BGLoc.T("extinct", "EXTINCT!");
    public override string ResultsExtra() => BGLoc.F("dar_results", "Generation {0}  •  Blobs eaten {1}  •  Size {2}", gen, eaten, player.size.ToString("0.0"));
    public override void SetPaused(bool p) { Time.timeScale = p || choosing ? 0 : 1; }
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
        // npcs
        float sense = 7f * Mathf.Sqrt(player.size) * (1 - 0.25f * Lv("camo"));
        foreach (var n in npcs)
        {
            if (!n.alive) continue;
            var to = player.t.position - n.t.position; float d = to.magnitude;
            Vector3 want;
            if (live && n.size > player.size * EatRatio(false) && d < sense) want = to.normalized; // hunt the player
            else if (live && player.size > n.size * EatRatio(true) && d < sense * 0.8f) want = -to.normalized; // flee
            else { n.wanderT -= dt; if (n.wanderT <= 0) { n.wanderT = Random.Range(1f, 3.5f); n.wander = Quaternion.Euler(0, Random.Range(-90f, 90f), 0) * (n.wander.sqrMagnitude > 0 ? n.wander.normalized : Vector3.forward); } want = n.wander.normalized; }
            n.vel = Vector3.Lerp(n.vel, want * BaseSpeed(n.size) * 0.82f, dt * 3f);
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
            if (df < player.size * 0.5f + 0.1f && live) { Grow(player, 0.035f * (1 + 0.3f * Lv("metab"))); foodEaten++; BGRun.Add("food"); BGRun.Score += 1; BGAudio.Synth("pop", 0.25f, 1.4f + Random.value * 0.4f); RespawnFood(i, false); }
            else if (df > ViewRadius * 2f) RespawnFood(i, false);
            f.position = new Vector3(f.position.x, player.t.position.y, f.position.z);
        }
        if (haloSr) { haloSr.color = new Color(1, 1, 1, live ? 0.35f + 0.25f * Mathf.Sin(Time.time * 4f) : 0f); }
        // camera
        float h = camH * Mathf.Lerp(1f, 1f + (player.size - 1f) * 0.75f, 1f);
        var cp = cam.transform.position; cam.transform.position = Vector3.Lerp(cp, new Vector3(player.t.position.x, h, player.t.position.z), dt * 4f);
        if (!live) return;
        genT -= dt;
        if (tutorial) { tutT += dt; if (tutT > 8f) { tutorial = false; BGTutorial.Mark("darwin_swim"); if (hint) hint.Hide(); BGToast.Show(BGLoc.T("tut_dar2", "Fill the growth bar before time runs out to EVOLVE!"), "star"); } }
        if (player.size >= targetSize) Evolve();
        else if (genT <= 0) Die("starved");
        UpdateHud();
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
        playing = false; player.alive = false;
        BGAudio.Synth(why == "eaten" ? "squish" : "fail", 1f, 0.7f); BGAudio.Synth("gameover", 0.6f); BGHaptics.Fail(); BGJuice.Shake(0.5f); BGJuice.HitStop(0.12f);
        BGOverlay.Flash(new Color(1, 0.2f, 0.2f, 0.4f));
        BGOverlay.I.Float(player.t.position, why == "eaten" ? BGLoc.T("eaten", "EATEN!") : BGLoc.T("starved", "STARVED!"), BGUI.Danger, 100, cam);
        if (why == "eaten") { var pt = player.t; BGTween.Run(0.3f, k => { if (pt) pt.localScale = Vector3.one * player.size * (1 - k); }, Ease.InBack, () => { if (pt) pt.gameObject.SetActive(false); }); }
        if (hint) hint.Hide();
        GameOver(why);
    }

    // ============================================================ EVOLUTION
    void Evolve()
    {
        BGRun.Score += 200 * gen; BGRun.Coins += 3 + gen; BGRun.Add("evolutions");
        BGAudio.Synth("success", 0.9f); BGHaptics.Success(); BGOverlay.Flash(new Color(0.6f, 1f, 0.6f, 0.4f)); BGJuice.Shake(0.2f);
        choosing = true; Time.timeScale = 0;
        var pool = muts.FindAll(m => m.lv < m.max); var pick = new List<Mut>();
        while (pick.Count < 3 && pool.Count > 0) { var m = pool[Random.Range(0, pool.Count)]; pool.Remove(m); pick.Add(m); }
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
    bool botActive; Vector3 botDir;
    public override void BotTick()
    {
        botActive = true;
        Vector3 pp = player.t.position, best = Vector3.zero; float bd = 1e9f; Vector3 flee = Vector3.zero;
        foreach (var n in npcs)
        {
            if (!n.alive) continue; var to = n.t.position - pp; float d = to.magnitude;
            if (n.size > player.size * EatRatio(false) && d < 6f * Mathf.Sqrt(player.size)) flee -= to.normalized / Mathf.Max(0.5f, d);
            else if (player.size > n.size * EatRatio(true) && d < bd) { bd = d; best = to; }
        }
        foreach (var f in food) { var to = f.position - pp; if (to.magnitude * 1.5f < bd) { bd = to.magnitude * 1.5f; best = to; } }
        var want = flee.sqrMagnitude > 0.01f ? flee.normalized : best.normalized; want.y = 0; botDir = want.normalized;
    }
    public override void BotForceEnd() { if (playing) Die("eaten"); }
}
