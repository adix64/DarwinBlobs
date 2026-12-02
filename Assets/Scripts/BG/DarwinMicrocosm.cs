using System;
using BatGizmo;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A microscope field assembled in one opaque draw. Static masks carry expensive shape detail;
/// independent, continuously warped sampling domains make the tissue and tiny swimmers live.
/// All texture generation happens once, never on a generation change. Owns every generated asset.
/// </summary>
public sealed class DarwinMicrocosm : MonoBehaviour
{
    static readonly int AtlasId = Shader.PropertyToID("_CellAtlas");
    static readonly int NoiseId = Shader.PropertyToID("_FlowNoise");
    static readonly int SpanId = Shader.PropertyToID("_Span");
    static readonly int FarId = Shader.PropertyToID("_FarOrigin");
    static readonly int NearId = Shader.PropertyToID("_NearOrigin");
    static readonly int LifeId = Shader.PropertyToID("_LifeOrigin");
    static readonly int MotionId = Shader.PropertyToID("_Motion");
    static readonly int CurrentId = Shader.PropertyToID("_Current");
    static readonly int CurrentAdvectionId = Shader.PropertyToID("_CurrentAdvection");
    static readonly int CurrentPhaseId = Shader.PropertyToID("_CurrentPhase");
    static readonly int WorldFrameId = Shader.PropertyToID("_WorldFrame");
    static readonly int DeepId = Shader.PropertyToID("_DeepColor");
    static readonly int MembraneId = Shader.PropertyToID("_MembraneColor");
    static readonly int OrganismId = Shader.PropertyToID("_OrganismColor");

    static readonly Color[] Membranes = {
        new Color(.12f,.59f,.48f), new Color(.16f,.39f,.70f),
        new Color(.63f,.43f,.17f), new Color(.39f,.27f,.66f),
        new Color(.58f,.25f,.30f), new Color(.21f,.58f,.57f),
        new Color(.25f,.43f,.29f), new Color(.31f,.39f,.61f)
    };
    static readonly Color[] Organisms = {
        new Color(.56f,.74f,.38f), new Color(.38f,.72f,.72f),
        new Color(.72f,.56f,.26f), new Color(.57f,.55f,.75f),
        new Color(.68f,.44f,.24f), new Color(.50f,.71f,.62f),
        new Color(.64f,.68f,.32f), new Color(.31f,.62f,.70f)
    };

    Camera cameraRef;
    Transform playerRef, field;
    Material material;
    Mesh quad;
    Texture2D atlas, noise;
    Color deep, membrane, organism, targetDeep, targetMembrane, targetOrganism;
    Vector4 origins, targetOrigins;
    Vector4 current;
    Vector4 currentAdvection, currentPhase;
    float clock, seedPhase, activity, targetActivity;
    bool initialized;
    int habitatSeed, generation, encounter;

    public bool DiagnosticSupported => material && material.shader && material.shader.isSupported;
    public bool DiagnosticFinite => float.IsFinite(clock) && field && float.IsFinite(field.position.x);
    public float DiagnosticClock => clock;
    public int DiagnosticDraws => material ? 1 : 0;
    public int DiagnosticLayerCount => 4;
    public int DiagnosticShaderSamples => 6;
    public int DiagnosticTextureBytes => 512 * 512 * 4 * 4 / 3 + 64 * 64 * 4 * 4 / 3;
    public int DiagnosticAtlasSize => atlas ? atlas.width : 0;
    public bool DiagnosticFiltered => atlas && atlas.mipmapCount > 1 && atlas.filterMode == FilterMode.Trilinear;
    public int DiagnosticSeed => habitatSeed;
    public int DiagnosticGeneration => generation;
    public int DiagnosticEncounter => encounter;
    public bool DiagnosticCurrentActive => current.w > .5f;

    public static DarwinMicrocosm Attach(Camera camera, Transform player)
    {
        var root = new GameObject("Living microscope field");
        var result = root.AddComponent<DarwinMicrocosm>();
        result.Initialize(camera, player);
        return result;
    }

    void Initialize(Camera camera, Transform player)
    {
        cameraRef = camera; playerRef = player;
        var shader = Resources.Load<Shader>("DarwinMicrocosm");
        if (!shader) { Debug.LogError("Darwin microscope shader missing"); return; }
        atlas = MakeCellAtlas(); noise = MakeFlowNoise();
        material = new Material(shader) { name = "Living microscope (single opaque pass)", renderQueue = 1500 };
        material.SetTexture(AtlasId, atlas); material.SetTexture(NoiseId, noise);
        quad = new Mesh { name = "Microscope field quad" };
        quad.vertices = new[] { new Vector3(-.5f,0,-.5f), new Vector3(-.5f,0,.5f), new Vector3(.5f,0,.5f), new Vector3(.5f,0,-.5f) };
        quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        quad.triangles = new[] { 0,1,2,0,2,3 }; quad.RecalculateBounds();
        var surface = new GameObject("Three depths of living tissue");
        field = surface.transform; field.SetParent(transform, false);
        surface.AddComponent<MeshFilter>().sharedMesh = quad;
        var renderer = surface.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        SetHabitat(7341, 1, 0, true); Tick(0);
    }

    /// <param name="immediate">Use for deterministic contact sheets; normal play crossfades.</param>
    public void SetHabitat(int seed, int gen, int encounterKind, bool immediate = false)
    {
        habitatSeed = seed; generation = gen; encounter = encounterKind;
        var rng = new System.Random(unchecked(seed * 397 ^ gen * 7919));
        int index = Mathf.Abs((gen - 1) % Membranes.Length);
        targetMembrane = Membranes[index]; targetOrganism = Organisms[index];
        float hue, sat, value; Color.RGBToHSV(targetMembrane, out hue, out sat, out value);
        targetMembrane = Color.HSVToRGB(Mathf.Repeat(hue + ((float)rng.NextDouble() - .5f) * .036f, 1), sat, value);
        targetDeep = Color.Lerp(new Color(.008f,.018f,.026f), targetMembrane * .065f, .38f);
        targetOrigins = new Vector4((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble());
        targetActivity = encounterKind == 0 ? .25f : .4f + (Mathf.Abs(encounterKind) % 4) * .13f;
        if (!initialized || immediate)
        {
            origins = targetOrigins; deep = targetDeep; membrane = targetMembrane; organism = targetOrganism;
            activity = targetActivity; seedPhase = (float)rng.NextDouble() * 6.283185f;
        }
        initialized = true;
    }

    public void Tick(float dt)
    {
        if (!material || !cameraRef || !playerRef || !field) return;
        dt = Mathf.Clamp(dt, 0, .1f); clock += dt;
        float blend = 1 - Mathf.Exp(-dt * .55f);
        deep = Color.Lerp(deep, targetDeep, blend); membrane = Color.Lerp(membrane, targetMembrane, blend);
        organism = Color.Lerp(organism, targetOrganism, blend); origins = Vector4.Lerp(origins, targetOrigins, blend);
        activity = Mathf.Lerp(activity, targetActivity, blend);
        float depth = playerRef.position.y - 3.2f;
        float halfHeight = cameraRef.orthographic ? cameraRef.orthographicSize : Mathf.Max(2, cameraRef.transform.position.y - depth) * Mathf.Tan(cameraRef.fieldOfView * Mathf.Deg2Rad * .5f);
        float span = halfHeight * Mathf.Max(1, cameraRef.aspect) * 2.16f;
        field.position = new Vector3(cameraRef.transform.position.x, depth, cameraRef.transform.position.z);
        field.localScale = new Vector3(span, 1, span);
        // Keep spatial frequencies stable as the organism/camera grows. Modulo origins keep
        // mediump UVs well conditioned even after very long swims.
        float magnification = Mathf.Max(1, playerRef.localScale.x * .72f);
        float localSpan = span / magnification;
        Vector3 cp = cameraRef.transform.position / magnification;
        material.SetVector(SpanId, new Vector4(localSpan, localSpan, cameraRef.aspect, 0));
        material.SetVector(WorldFrameId, new Vector4(cameraRef.transform.position.x, cameraRef.transform.position.z, magnification, origins.w));
        material.SetVector(CurrentId, current);
        material.SetVector(CurrentAdvectionId, currentAdvection); material.SetVector(CurrentPhaseId, currentPhase);
        material.SetVector(FarId, new Vector4(Mathf.Repeat(cp.x * .008f + origins.x, 1), Mathf.Repeat(cp.z * .008f + origins.y, 1), 0, 0));
        material.SetVector(NearId, new Vector4(Mathf.Repeat(cp.x * .021f + origins.z, 1), Mathf.Repeat(cp.z * .021f + origins.w, 1), 0, 0));
        material.SetVector(LifeId, new Vector4(Mathf.Repeat(cp.x * .032f + origins.y, 1), Mathf.Repeat(cp.z * .032f + origins.z, 1), Mathf.Repeat(cp.x * .047f + origins.w, 1), Mathf.Repeat(cp.z * .047f + origins.x, 1)));
        material.SetVector(MotionId, new Vector4(clock, seedPhase, activity, .5f + Mathf.Sin(clock * .17f + seedPhase) * .5f));
        material.SetColor(DeepId, deep); material.SetColor(MembraneId, membrane); material.SetColor(OrganismId, organism);
    }

    /// <summary>Current lanes and optical advection match the gameplay drift exactly.</summary>
    public void SetCurrent(Vector3 direction, float generationAge, bool active)
    {
        direction.y = 0;
        direction = direction.sqrMagnitude > .0001f ? direction.normalized : Vector3.right;
        current = new Vector4(direction.x, direction.z, Mathf.Max(0,generationAge), active ? 1 : 0);
        if (!active) return;
        float t = current.z;
        // SmoothStep(.1,.9,.5+.5*sin(a)) = .5+.45*sin(a)+.05*sin(3*a).
        // Integrating these three harmonics against the tide exactly makes optical
        // particles advect forward even while the lanes themselves pulse sideways.
        float s1,c1,s3,c3;
        IntegratedHarmonic(.12f,.45f,t,out s1,out c1);
        IntegratedHarmonic(.36f,.05f,t,out s3,out c3);
        float zero=1.7f*(.35f*t+.15f*CosIntegral(.18f,t));
        currentAdvection=new Vector4(zero,s1,c1,s3);
        currentPhase=new Vector4(Mathf.Sin(t*.12f),Mathf.Cos(t*.12f),c3,0);
    }

    static float SinIntegral(float frequency,float t) => Mathf.Sin(frequency*t)/frequency;
    static float CosIntegral(float frequency,float t) => (1-Mathf.Cos(frequency*t))/frequency;
    static void IntegratedHarmonic(float frequency,float amplitude,float t,out float sinCoefficient,out float cosCoefficient)
    {
        sinCoefficient=1.7f*amplitude*(.7f*SinIntegral(frequency,t)+.15f*(CosIntegral(.18f+frequency,t)+CosIntegral(.18f-frequency,t)));
        cosCoefficient=1.7f*amplitude*(.7f*CosIntegral(frequency,t)+.15f*(SinIntegral(frequency-.18f,t)-SinIntegral(frequency+.18f,t)));
    }

    struct Cell { public float x, y, rx, ry, phase, angle; }
    static float RandomRange(System.Random r, float min, float max) => min + (max - min) * (float)r.NextDouble();

    static Texture2D MakeCellAtlas()
    {
        const int size = 512;
        var rng = new System.Random(19760418);
        var swimmers = new Cell[21]; var specks = new Cell[83];
        for (int i = 0; i < swimmers.Length; i++)
            swimmers[i] = new Cell { x = (float)rng.NextDouble(), y = (float)rng.NextDouble(), rx = RandomRange(rng,.014f,.031f), ry = RandomRange(rng,.009f,.018f), phase = RandomRange(rng,0,6.28f), angle = RandomRange(rng,0,6.28f) };
        for (int i = 0; i < specks.Length; i++)
            specks[i] = new Cell { x = (float)rng.NextDouble(), y = (float)rng.NextDouble(), rx = RandomRange(rng,.0018f,.006f), phase = RandomRange(rng,.18f,.9f) };
        var r = new float[size * size]; var g = new float[size * size]; var b = new float[size * size]; var a = new float[size * size];
        // Restore the connected cellular geometry from the successful 3dde0cc/37f13c8
        // revision, rather than the later stamped oval replacement. Two optical depths
        // reuse this periodic field, while the newer bacteria remain in the blue channel.
        const int cells = 8;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            var worley = BGNoise.Worley((x + .5f) / size * cells, (y + .5f) / size * cells, 19760418, .86f, cells);
            float gap = worley.y - worley.x;
            int at = y * size + x;
            r[at] = Mathf.Exp(-gap * 34f) * .82f + Mathf.Exp(-gap * 8f) * .18f;
            g[at] = Mathf.Exp(-worley.x * worley.x * 90f) * .75f + worley.z * .035f;
        }
        foreach (var c in swimmers) Stamp(c, size, b, null, true);
        foreach (var c in specks)
        {
            int radius = Mathf.CeilToInt(c.rx * size * 2.8f);
            int cx = Mathf.FloorToInt(c.x * size), cy = Mathf.FloorToInt(c.y * size);
            for (int y = cy-radius; y <= cy+radius; y++) for (int x = cx-radius; x <= cx+radius; x++)
            {
                float dx = (x+.5f)/size-c.x, dy=(y+.5f)/size-c.y;
                float mask = Mathf.Exp(-(dx*dx+dy*dy)/(c.rx*c.rx) * 1.8f) * c.phase;
                int at = ((y % size + size) % size) * size + (x % size + size) % size;
                a[at] = Mathf.Max(a[at], mask);
            }
        }
        var pixels = new Color32[size*size];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(r[i],g[i],b[i],a[i]);
        var texture = new Texture2D(size,size,TextureFormat.RGBA32,true,true) { name="Restored Worley membranes / nuclei / bacteria / motes", wrapMode=TextureWrapMode.Repeat, filterMode=FilterMode.Trilinear, anisoLevel=1 };
        texture.SetPixels32(pixels); texture.Apply(true,true); return texture;
    }

    static void Stamp(Cell c, int size, float[] mask, float[] nucleus, bool swimmer)
    {
        int radius = Mathf.CeilToInt(Mathf.Max(c.rx,c.ry)*size*1.4f);
        int cx=Mathf.FloorToInt(c.x*size), cy=Mathf.FloorToInt(c.y*size);
        float ca=Mathf.Cos(c.angle), sa=Mathf.Sin(c.angle);
        for (int y=cy-radius; y<=cy+radius; y++) for (int x=cx-radius; x<=cx+radius; x++)
        {
            float dx=(x+.5f)/size-c.x, dy=(y+.5f)/size-c.y;
            float px=(dx*ca-dy*sa)/c.rx, py=(dx*sa+dy*ca)/c.ry;
            float dist=Mathf.Sqrt(px*px+py*py), theta=Mathf.Atan2(py,px);
            float boundary=1+Mathf.Sin(theta*3+c.phase)*.09f+Mathf.Sin(theta*5-c.phase)*.04f;
            // Unity SmoothStep interpolates endpoints; unlike HLSL smoothstep its first
            // two arguments are not thresholds. Normalize the distance before easing.
            float edge=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.025f,swimmer?.18f:.10f,Mathf.Abs(dist-boundary)));
            float lumen=(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,1.05f,dist)))*(swimmer?.15f:.055f);
            float shape=edge*.85f+lumen;
            if (swimmer) shape+=Mathf.Exp(-((px+.13f)*(px+.13f)+py*py)*16)*.58f;
            int at=((y%size+size)%size)*size+(x%size+size)%size;
            mask[at]=Mathf.Max(mask[at],shape);
            if (nucleus != null)
            {
                float nx=px+.21f*Mathf.Cos(c.phase), ny=py+.28f*Mathf.Sin(c.phase);
                float core=Mathf.Exp(-(nx*nx+ny*ny)*24);
                float granules=(Mathf.Sin(px*22+c.phase)*Mathf.Sin(py*27-c.phase)>.83f && dist<.78f)?.13f:0;
                nucleus[at]=Mathf.Max(nucleus[at],core*.75f+granules);
            }
        }
    }

    static Texture2D MakeFlowNoise()
    {
        const int size=64; var pixels=new Color32[size*size];
        // Periodic precomputed Fourier fields: no per-pixel fractal-noise loops at runtime.
        for (int y=0; y<size; y++) for (int x=0; x<size; x++)
        {
            float u=x/(float)size*Mathf.PI*2, v=y/(float)size*Mathf.PI*2;
            float n=.5f+Mathf.Sin(u+Mathf.Sin(v)*1.4f)*.19f+Mathf.Sin(u*3-v*2+1.3f)*.10f+Mathf.Cos(u*5+v*3)*.05f;
            float m=.5f+Mathf.Cos(v+Mathf.Sin(u)*1.7f)*.18f+Mathf.Cos(v*3+u*2)*.11f+Mathf.Sin(v*5-u*4+.7f)*.05f;
            pixels[y*size+x]=new Color(n,m,.5f+Mathf.Sin(u*2+v)*.5f,1);
        }
        var texture=new Texture2D(size,size,TextureFormat.RGBA32,true,true) { name="Periodic microscope flow noise", wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear,anisoLevel=0 };
        texture.SetPixels32(pixels); texture.Apply(true,true); return texture;
    }

    void OnDestroy()
    {
        if (material) Destroy(material); if (quad) Destroy(quad); if (atlas) Destroy(atlas); if (noise) Destroy(noise);
    }
}
