using BatGizmo;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Shared opaque geometry. Attention is independent of steering; a fixed 30 Hz rear-anchor
/// history bends the flagella through water the creature actually crossed. Frame storage is reused.
/// </summary>
public sealed class DarwinBlobVisual : MonoBehaviour
{
    const int HistoryCount = 24;
    const float HistoryStep = 1f / 30f;
    static Material jelly, faceMaterial, flagellaMaterial, wake;
    static Mesh faceMesh, flagellaMesh;
    static int users;
    static readonly int ColorId = Shader.PropertyToID("_Color"), PhaseId = Shader.PropertyToID("_Phase"), SpeedId = Shader.PropertyToID("_Speed"), GulpId = Shader.PropertyToID("_Gulp");
    static readonly int GazeId = Shader.PropertyToID("_Gaze"), BlinkId = Shader.PropertyToID("_Blink"), StyleId = Shader.PropertyToID("_Style");
    static readonly int Tail1Id = Shader.PropertyToID("_Tail1"), Tail2Id = Shader.PropertyToID("_Tail2"), Tail3Id = Shader.PropertyToID("_Tail3");
    Renderer body, face, flagella;
    Transform bodyT;
    TrailRenderer trail;
    MaterialPropertyBlock block;
    readonly Vector3[] rearHistory = new Vector3[HistoryCount], headingHistory = new Vector3[HistoryCount];
    readonly Gradient wakeGradient = new Gradient();
    readonly GradientColorKey[] wakeColors = new GradientColorKey[2];
    readonly GradientAlphaKey[] wakeAlpha = { new GradientAlphaKey(.12f, 0), new GradientAlphaKey(.055f, .28f), new GradientAlphaKey(0, 1) };
    int historyHead, historySamples, blinkCount, style;
    uint randomState;
    float phase, clock, swallowAge = 10f, swallowStrength = 1f, speed, size = 1f, mood;
    float historyAge, attentionAge = 100f, attentionImportance, idleAge, nextBlink, blinkAge = 1f, blinkDuration = .17f, blink = 1f;
    float nextSaccade, saccade, tailStretch;
    bool registered, historyInitialized;
    Vector3 velocity, gazeWorld = Vector3.forward, gazeWanted = Vector3.forward, attentionTarget, idleGaze, tailTip;
    Vector3 tailWorld1, tailWorld2, tailWorld3;
    Vector2 eyeGaze;
    Color color = Color.white;
    readonly Vector3 bodyScale = new Vector3(1.55f, .94f, 1.62f);

    public Vector3 DiagnosticGazeDirection => gazeWorld;
    public int DiagnosticBlinkCount => blinkCount;
    public float DiagnosticBlink => blink;
    public Vector3 DiagnosticTailTip => tailTip;
    public bool DiagnosticHistoryReady => historyInitialized && historySamples >= 8;
    public int DiagnosticHistorySamples => historySamples;
    public float DiagnosticTailStretch => tailStretch;

    static void Materials()
    {
        if (jelly) return;
        jelly = MakeMaterial("DarwinJelly", "Darwin jelly membrane");
        faceMaterial = MakeMaterial("DarwinFace", "Darwin shared expressive faces");
        flagellaMaterial = MakeMaterial("DarwinFlagella", "Darwin history-driven flagella");
        wake = BGShaders.Unlit(null, Color.white); wake.name = "Sparse microscopic slipstream"; wake.renderQueue = 1985;
        faceMesh = BuildFace(); flagellaMesh = BuildFlagella();
    }

    static Material MakeMaterial(string resource, string materialName)
    {
        // Serialized instanced materials retain the mobile/desktop INSTANCING_ON variants.
        var template = Resources.Load<Material>(resource);
        if (template) return new Material(template) { name = materialName, enableInstancing = true };
        var shader = Resources.Load<Shader>(resource);
        return new Material(shader ? shader : Shader.Find("Universal Render Pipeline/Lit")) { name = materialName, enableInstancing = true };
    }

    public static DarwinBlobVisual Attach(Transform root, float seed)
    {
        var old = root.GetComponent<DarwinBlobVisual>(); if (old) return old;
        Materials();
        // Retire the old single detached-point deformation. The supplied sphere remains intact.
        foreach (var legacy in root.GetComponentsInChildren<SquishyTrail>(true)) legacy.enabled = false;
        foreach (var legacy in root.GetComponents<TrailRenderer>()) { legacy.emitting = false; legacy.Clear(); legacy.enabled = false; }
        foreach (string eyeName in new[] { "EyeL", "EyeR" })
        {
            var eye = root.Find(eyeName);
            if (eye) foreach (var renderer in eye.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
        }
        var v = root.gameObject.AddComponent<DarwinBlobVisual>();
        users++; v.registered = true; v.block = new MaterialPropertyBlock();
        v.randomState = unchecked((uint)(seed * 6151 + 7919)); if (v.randomState == 0) v.randomState = 1;
        v.phase = v.Random01() * 6.283185f; v.clock = v.Random01() * 20f;
        v.nextBlink = v.clock + 1.2f + v.Random01() * 4.2f;
        v.nextSaccade = v.clock + .2f + v.Random01(); v.idleAge = .3f + v.Random01();
        v.gazeWorld = root.forward; v.idleGaze = root.forward;
        v.bodyT = root.Find("PlayerMesh");
        if (v.bodyT)
        {
            v.body = v.bodyT.GetComponent<Renderer>(); v.body.sharedMaterial = jelly;
            v.bodyT.localRotation = Quaternion.identity; v.bodyT.localPosition = new Vector3(0, .04f, 0); v.bodyT.localScale = v.bodyScale;
            v.body.shadowCastingMode = ShadowCastingMode.Off; v.body.receiveShadows = false;
        }
        v.face = v.AddMesh("Living eyes and mouth", faceMesh, faceMaterial);
        v.flagella = v.AddMesh("Three swimming flagella", flagellaMesh, flagellaMaterial);
        var wt = new GameObject("Rear wake").transform; wt.SetParent(root, false); wt.localPosition = new Vector3(0, -.27f, -.8f);
        v.trail = wt.gameObject.AddComponent<TrailRenderer>(); v.trail.sharedMaterial = wake;
        v.trail.time = .42f; v.trail.minVertexDistance = .13f; v.trail.widthCurve = AnimationCurve.EaseInOut(0, .19f, 1, 0);
        v.trail.numCapVertices = 0; v.trail.numCornerVertices = 0; v.trail.shadowCastingMode = ShadowCastingMode.Off; v.trail.receiveShadows = false; v.trail.emitting = false;
        v.SetWakeColor(); v.ResetMotion(); return v;
    }

    Renderer AddMesh(string meshName, Mesh mesh, Material material)
    {
        var g = new GameObject(meshName); g.transform.SetParent(transform, false);
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return r;
    }

    float Random01()
    {
        randomState ^= randomState << 13; randomState ^= randomState >> 17; randomState ^= randomState << 5;
        return (randomState & 0x00ffffff) * (1f / 16777216f);
    }

    public void State(Vector3 movement, float bodySize, Color tint, float danger = 0)
    {
        velocity = movement; speed = Mathf.Clamp01(movement.magnitude / Mathf.Max(2f, 4.5f * Mathf.Sqrt(bodySize))); size = bodySize; mood = danger;
        if (color != tint) { color = tint; SetWakeColor(); }
        if (!trail) return;
        trail.widthMultiplier = bodySize;
        trail.emitting = movement.sqrMagnitude > 1.6f && gameObject.activeInHierarchy;
    }

    void SetWakeColor()
    {
        if (!trail) return;
        wakeColors[0] = new GradientColorKey(color, 0); wakeColors[1] = new GradientColorKey(color * .6f, 1);
        wakeGradient.SetKeys(wakeColors, wakeAlpha); trail.colorGradient = wakeGradient;
    }

    /// <summary>Refresh at perception rate (about 6 Hz). Persistent targets expire naturally.</summary>
    public void LookAt(Vector3 worldTarget, float importance = 1f)
    {
        if (!float.IsFinite(worldTarget.x) || !float.IsFinite(worldTarget.z)) return;
        // Salient threats interrupt a fixation. Ordinary targets must survive a short dwell.
        if (attentionAge < .22f && importance + .1f < attentionImportance && (worldTarget - attentionTarget).sqrMagnitude > size * size) return;
        attentionTarget = worldTarget; attentionImportance = Mathf.Clamp(importance, .1f, 3f); attentionAge = 0;
    }

    public void ClearAttention() { attentionAge = 100f; attentionImportance = 0; }
    public void SetEcologyStyle(int speciesStyle) { style = Mathf.Clamp(speciesStyle, 0, 5); }

    public void Swallow(float strength = 1f)
    {
        strength = Mathf.Clamp(strength, .3f, 1f);
        if (swallowAge < .3f && strength <= swallowStrength) return;
        swallowAge = 0; swallowStrength = strength;
    }

    public void ResetMotion()
    {
        swallowAge = 10; historyAge = 0; historyHead = 0; historySamples = 0; historyInitialized = true;
        Vector3 anchor = transform.TransformPoint(new Vector3(0, .015f, -.65f));
        for (int i = 0; i < HistoryCount; i++) { rearHistory[i] = anchor; headingHistory[i] = transform.forward; }
        tailWorld1 = transform.TransformPoint(new Vector3(0, .015f, -1.02f));
        tailWorld2 = transform.TransformPoint(new Vector3(0, .015f, -1.52f));
        tailWorld3 = transform.TransformPoint(new Vector3(0, .015f, -2.17f));
        tailTip = tailWorld3;
        gazeWorld = transform.forward; eyeGaze = Vector2.zero; ClearAttention();
        if (trail) { trail.Clear(); trail.emitting = false; }
    }

    void LateUpdate()
    {
        if (!bodyT || !body || Mathf.Abs(transform.lossyScale.x) < .01f) return;
        float dt = Mathf.Min(Time.deltaTime, .1f); if (dt <= 0) return;
        clock += dt; swallowAge += dt; attentionAge += dt;
        float gulp = swallowAge < .66f ? Mathf.Sin(swallowAge / .66f * Mathf.PI) * swallowStrength : 0;
        float recoil = swallowAge < .66f ? Mathf.Sin(swallowAge / .66f * Mathf.PI * 3f) * (1f - swallowAge / .66f) * swallowStrength : 0;
        float breathe = Mathf.Sin(clock * 2.1f + phase) * .018f;
        float elongate = style == 2 ? .09f : style == 3 ? .055f : 0;
        bodyT.localScale = Vector3.Scale(bodyScale, new Vector3(1f + gulp * .15f + recoil * .07f + breathe - elongate, 1f + gulp * .27f, 1f - gulp * .09f - recoil * .045f - breathe + elongate));
        UpdateAttention(dt); UpdateBlink(); UpdateHistory(dt);
        block.Clear(); block.SetColor(ColorId, color); block.SetFloat(PhaseId, phase); block.SetFloat(SpeedId, speed); block.SetFloat(GulpId, gulp);
        body.SetPropertyBlock(block);
        block.Clear(); block.SetFloat(PhaseId, phase); block.SetFloat(GulpId, gulp);
        block.SetVector(GazeId, new Vector4(eyeGaze.x, eyeGaze.y, saccade, mood)); block.SetFloat(BlinkId, blink);
        face.SetPropertyBlock(block);
        // History targets alone retain old headings, but clipping those targets in the current
        // body frame can jump when the root turns abruptly. Carry the actual curve controls
        // through world space with progressively softer response toward the tip instead.
        Vector3 p1 = SmoothTailControl(ref tailWorld1, HistoryControl(.10f, .37f, .95f), .95f, 23f, dt);
        Vector3 p2 = SmoothTailControl(ref tailWorld2, HistoryControl(.24f, .87f, 1.95f), 1.95f, 17f, dt);
        Vector3 p3 = SmoothTailControl(ref tailWorld3, HistoryControl(.43f, 1.52f, 3.4f), 3.4f, 12f, dt);
        block.Clear(); block.SetColor(ColorId, color); block.SetFloat(PhaseId, phase); block.SetFloat(SpeedId, speed); block.SetFloat(StyleId, style);
        block.SetVector(Tail1Id, p1); block.SetVector(Tail2Id, p2); block.SetVector(Tail3Id, p3);
        flagella.SetPropertyBlock(block); tailTip = transform.TransformPoint(p3); tailStretch = (p3 - new Vector3(0, .015f, -.65f)).magnitude;
        if (trail) trail.transform.localPosition = new Vector3(0, -.27f, -.84f - speed * .12f);
    }

    void UpdateAttention(float dt)
    {
        idleAge -= dt;
        if (idleAge <= 0)
        {
            idleAge = .8f + Random01() * 2.1f;
            Vector3 forward = velocity.sqrMagnitude > .08f ? velocity.normalized : transform.forward;
            idleGaze = Quaternion.AngleAxis((Random01() - .5f) * 106f, Vector3.up) * forward;
        }
        bool attentive = attentionAge < .65f;
        gazeWanted = attentive ? attentionTarget - transform.position : idleGaze; gazeWanted.y = 0;
        if (gazeWanted.sqrMagnitude < .002f) gazeWanted = transform.forward;
        gazeWanted.Normalize();
        float responsiveness = attentive ? 5.5f + attentionImportance * 2f : 3.3f;
        gazeWorld = Vector3.Slerp(gazeWorld, gazeWanted, 1f - Mathf.Exp(-dt * responsiveness)); gazeWorld.y = 0; gazeWorld.Normalize();
        Vector3 local = transform.InverseTransformDirection(gazeWorld);
        // The iris stays on the visible upper hemisphere even while looking behind.
        var desired = new Vector2(local.x * .088f, local.z * .092f);
        eyeGaze = Vector2.Lerp(eyeGaze, desired, 1f - Mathf.Exp(-dt * 12f));
        if (clock >= nextSaccade)
        {
            nextSaccade = clock + .35f + Random01() * 1.1f;
            saccade = (Random01() - .5f) * .012f;
        }
    }

    void UpdateBlink()
    {
        if (clock >= nextBlink && blinkAge > blinkDuration)
        {
            blinkAge = 0; blinkDuration = .13f + Random01() * .065f; blinkCount++;
            nextBlink = clock + (Random01() < .13f ? .24f : 2.2f + Random01() * 4.8f);
        }
        blinkAge += Time.deltaTime;
        float u = Mathf.Clamp01(blinkAge / blinkDuration);
        // The lid closes quickly and opens more slowly.
        blink = u >= 1 ? 1 : Mathf.Max(.045f, u < .38f ? 1f - u / .38f : (u - .38f) / .62f);
    }

    void UpdateHistory(float dt)
    {
        if (!historyInitialized) ResetMotion();
        Vector3 anchor = transform.TransformPoint(new Vector3(0, .015f, -.65f));
        // Respawn/revive/debug teleports must not send a tail across the screen.
        float teleportDistance = Mathf.Max(12f, size * 7f);
        if ((anchor - rearHistory[historyHead]).sqrMagnitude > teleportDistance * teleportDistance) ResetMotion();
        historyAge += dt;
        while (historyAge >= HistoryStep)
        {
            historyAge -= HistoryStep; historyHead = (historyHead + 1) % HistoryCount;
            rearHistory[historyHead] = anchor; headingHistory[historyHead] = transform.forward; historySamples = Mathf.Min(HistoryCount, historySamples + 1);
        }
    }

    Vector3 HistoryControl(float seconds, float extension, float maxLength)
    {
        float sample = Mathf.Max(0, (seconds - historyAge) / HistoryStep);
        int whole = Mathf.Min(HistoryCount - 2, Mathf.FloorToInt(sample)); float f = sample - whole;
        int a = (historyHead - whole + HistoryCount) % HistoryCount, b = (a - 1 + HistoryCount) % HistoryCount;
        Vector3 anchor = Vector3.Lerp(rearHistory[a], rearHistory[b], f);
        Vector3 heading = Vector3.Lerp(headingHistory[a], headingHistory[b], f).normalized;
        Vector3 point = transform.InverseTransformPoint(anchor) - transform.InverseTransformDirection(heading) * extension * (1f + speed * .4f);
        Vector3 start = new Vector3(0, .015f, -.65f);
        point = start + Vector3.ClampMagnitude(point - start, maxLength); point.y = .015f; return point;
    }

    Vector3 SmoothTailControl(ref Vector3 worldControl, Vector3 targetLocal, float maxLength, float response, float dt)
    {
        worldControl = Vector3.Lerp(worldControl, transform.TransformPoint(targetLocal), 1f - Mathf.Exp(-dt * response));
        Vector3 local = transform.InverseTransformPoint(worldControl);
        Vector3 start = new Vector3(0, .015f, -.65f);
        // Small elastic allowance prevents the safety bound from fighting an ordinary sharp
        // turn. The bound still contains curves while an eaten creature rapidly shrinks.
        local = start + Vector3.ClampMagnitude(local - start, maxLength + .28f);
        local.y = .015f; worldControl = transform.TransformPoint(local); return local;
    }

    void OnDestroy()
    {
        if (!registered) return; registered = false;
        users = Mathf.Max(0, users - 1); if (users != 0) return;
        Destroy(jelly); Destroy(faceMaterial); Destroy(flagellaMaterial); Destroy(wake); Destroy(faceMesh); Destroy(flagellaMesh);
        jelly = faceMaterial = flagellaMaterial = wake = null; faceMesh = flagellaMesh = null;
    }

    static Mesh BuildFlagella()
    {
        const int rings = 14, sides = 4, strands = 3;
        var vertices = new Vector3[rings * (sides + 1) * strands]; var normals = new Vector3[vertices.Length]; var uv = new Vector2[vertices.Length];
        var triangles = new int[(rings - 1) * sides * strands * 6]; int ti = 0;
        for (int strand = 0; strand < strands; strand++)
        for (int ring = 0; ring < rings; ring++)
        for (int side = 0; side <= sides; side++)
        {
            int k = strand * rings * (sides + 1) + ring * (sides + 1) + side;
            float u = ring / (float)(rings - 1), angle = side * Mathf.PI * 2 / sides;
            float radius = .048f * Mathf.Pow(1f - u, .75f) + .004f;
            normals[k] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0); vertices[k] = normals[k] * radius; uv[k] = new Vector2(u, strand - 1);
            if (ring == rings - 1 || side == sides) continue;
            int next = k + sides + 1;
            triangles[ti++] = k; triangles[ti++] = next; triangles[ti++] = k + 1;
            triangles[ti++] = k + 1; triangles[ti++] = next; triangles[ti++] = next + 1;
        }
        var mesh = new Mesh { name = "Shared three tapered flagella (210 vertices)" };
        mesh.vertices = vertices; mesh.normals = normals; mesh.uv = uv; mesh.triangles = triangles;
        mesh.bounds = new Bounds(new Vector3(0, 0, -1.3f), new Vector3(9, 2, 9)); mesh.UploadMeshData(true); return mesh;
    }

    static Mesh BuildFace()
    {
        // Seven ellipsoids use one shared mesh/material/draw, with part IDs in UVs.
        const int lon = 10, lat = 6, parts = 7, verticesPerPart = (lon + 1) * (lat + 1);
        var vertices = new Vector3[verticesPerPart * parts]; var normals = new Vector3[vertices.Length]; var uv = new Vector2[vertices.Length];
        var triangles = new int[lon * lat * 6 * parts]; int ti = 0;
        for (int part = 0; part < parts; part++)
        {
            int type = part == 6 ? 3 : part % 3; float side = part < 3 ? -1 : 1;
            for (int row = 0; row <= lat; row++)
            for (int col = 0; col <= lon; col++)
            {
                int k = part * verticesPerPart + row * (lon + 1) + col;
                float a = col * Mathf.PI * 2 / lon, b = row * Mathf.PI / lat;
                var n = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a));
                vertices[k] = n * .5f; normals[k] = n; uv[k] = new Vector2(type, side);
                if (row == lat || col == lon) continue;
                int next = k + lon + 1;
                triangles[ti++] = k; triangles[ti++] = k + 1; triangles[ti++] = next;
                triangles[ti++] = k + 1; triangles[ti++] = next + 1; triangles[ti++] = next;
            }
        }
        var mesh = new Mesh { name = "Shared eyes, pupils, glints and mouth (539 vertices)" };
        mesh.vertices = vertices; mesh.normals = normals; mesh.uv = uv; mesh.triangles = triangles;
        mesh.bounds = new Bounds(new Vector3(0, .45f, .25f), new Vector3(1.2f, .5f, 1)); mesh.UploadMeshData(true); return mesh;
    }
}
