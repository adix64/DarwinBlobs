using BatGizmo;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Bounded, local-space jelly motion. The wake starts behind the membrane, below it.</summary>
public sealed class DarwinBlobVisual : MonoBehaviour
{
    static Material jelly, white, ink, shine, wake;
    Renderer body;
    Transform bodyT, eyeL, eyeR, mouth, pupilL, pupilR;
    TrailRenderer trail;
    MaterialPropertyBlock block;
    float phase, swallowAge = 10f, speed, size = 1f, mood;
    Color color;
    Vector3 bodyScale = new Vector3(1.55f, .94f, 1.62f);

    static Material Solid(string name, Color c)
    {
        var m = BGShaders.Unlit(null, c); m.name = name; m.renderQueue = 2005;
        m.SetFloat("_SrcBlend", 1); m.SetFloat("_DstBlend", 0); m.SetFloat("_ZWrite", 1);
        return m;
    }

    static void Materials()
    {
        if (jelly) return;
        var shader = Resources.Load<Shader>("DarwinJelly");
        jelly = new Material(shader ? shader : Shader.Find("Universal Render Pipeline/Lit")) { name = "Darwin jelly membrane" };
        white = new Material(Resources.Load<Shader>("BGShaders/BGSculpted")) { name = "Pearl eyes", enableInstancing = true };
        white.SetColor("_BaseColor", new Color(.88f, 1f, .94f)); white.SetFloat("_Smoothness", .68f);
        ink = Solid("Deep teal pupils", new Color(.012f, .055f, .07f));
        shine = Solid("Eye glints", Color.white);
        wake = BGShaders.Unlit(null, Color.white); wake.name = "Thin translucent wake"; wake.renderQueue = 1985;
    }

    public static DarwinBlobVisual Attach(Transform root, float seed)
    {
        var old = root.GetComponent<DarwinBlobVisual>();
        if (old) return old;
        Materials();
        // The old component detaches TrailPivot and stretches the membrane toward an old world
        // position. Disable it before its Start runs, including on newly cloned NPCs.
        foreach (var legacy in root.GetComponentsInChildren<SquishyTrail>(true)) legacy.enabled = false;
        foreach (var legacy in root.GetComponents<TrailRenderer>()) { legacy.emitting = false; legacy.Clear(); legacy.enabled = false; }
        var v = root.gameObject.AddComponent<DarwinBlobVisual>();
        v.phase = seed * 1.618f; v.block = new MaterialPropertyBlock();
        v.bodyT = root.Find("PlayerMesh");
        if (v.bodyT) { v.body = v.bodyT.GetComponent<Renderer>(); v.body.sharedMaterial = jelly; v.bodyT.localRotation = Quaternion.identity; v.bodyT.localPosition = new Vector3(0, .04f, 0); v.bodyT.localScale = v.bodyScale; v.body.shadowCastingMode = ShadowCastingMode.Off; }
        v.eyeL = root.Find("EyeL"); v.eyeR = root.Find("EyeR");
        v.SetupEye(v.eyeL, -.28f, out v.pupilL); v.SetupEye(v.eyeR, .28f, out v.pupilR);
        v.mouth = v.Sphere("Mouth", root, new Vector3(0, .46f, .47f), new Vector3(.24f, .03f, .11f), ink);
        var wt = new GameObject("Rear wake").transform; wt.SetParent(root, false); wt.localPosition = new Vector3(0, -.27f, -.78f);
        v.trail = wt.gameObject.AddComponent<TrailRenderer>(); v.trail.sharedMaterial = wake;
        v.trail.time = .72f; v.trail.minVertexDistance = .06f; v.trail.widthCurve = AnimationCurve.EaseInOut(0, .32f, 1, 0);
        v.trail.numCapVertices = 3; v.trail.numCornerVertices = 3; v.trail.shadowCastingMode = ShadowCastingMode.Off; v.trail.receiveShadows = false; v.trail.emitting = false;
        return v;
    }

    void SetupEye(Transform e, float x, out Transform pupil)
    {
        pupil = null; if (!e) return;
        foreach (var r in e.GetComponentsInChildren<Renderer>()) r.enabled = r.transform == e;
        e.localPosition = new Vector3(x, .43f, .24f); e.localRotation = Quaternion.identity; e.localScale = new Vector3(.29f, .22f, .32f);
        e.GetComponent<Renderer>().sharedMaterial = white;
        pupil = Sphere("Pupil", e, new Vector3(0, .47f, .1f), new Vector3(.52f, .22f, .53f), ink);
        Sphere("Glint", pupil, new Vector3(-.16f, .51f, .12f), new Vector3(.26f, .25f, .26f), shine);
    }

    Transform Sphere(string n, Transform parent, Vector3 p, Vector3 s, Material mat)
    {
        var g = GameObject.CreatePrimitive(PrimitiveType.Sphere); g.name = n; Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false); g.transform.localPosition = p; g.transform.localScale = s;
        var r = g.GetComponent<Renderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        return g.transform;
    }

    public void State(Vector3 velocity, float bodySize, Color tint, float danger = 0)
    {
        speed = Mathf.Clamp01(velocity.magnitude / 6f); size = bodySize; mood = danger;
        if (color != tint)
        {
            color = tint;
            var grad = new Gradient(); grad.SetKeys(new[] { new GradientColorKey(tint, 0), new GradientColorKey(tint * .6f, 1) }, new[] { new GradientAlphaKey(.26f, 0), new GradientAlphaKey(.13f, .25f), new GradientAlphaKey(0, 1) });
            trail.colorGradient = grad;
        }
        trail.widthMultiplier = bodySize;
        trail.emitting = velocity.sqrMagnitude > .08f && gameObject.activeInHierarchy;
    }

    public void Swallow(float strength = 1f)
    {
        strength = Mathf.Clamp(strength, .3f, 1f);
        // A nutrient collected beside a blob must not replace its full gulp with a tiny one.
        if (swallowAge < .3f && strength <= swallowStrength) return;
        swallowAge = 0; swallowStrength = strength;
    }
    float swallowStrength = 1f;
    public void ResetMotion() { swallowAge = 10; if (trail) { trail.Clear(); trail.emitting = false; } }

    void LateUpdate()
    {
        if (!bodyT || !body) return;
        swallowAge += Time.deltaTime;
        float gulp = swallowAge < .66f ? Mathf.Sin(swallowAge / .66f * Mathf.PI) * swallowStrength : 0;
        float recoil = swallowAge < .66f ? Mathf.Sin(swallowAge / .66f * Mathf.PI * 3f) * (1f - swallowAge / .66f) * swallowStrength : 0;
        float breathe = Mathf.Sin(Time.time * 2.1f + phase) * .018f;
        bodyT.localScale = Vector3.Scale(bodyScale, new Vector3(1f + gulp * .15f + recoil * .07f + breathe, 1f + gulp * .27f, 1f - gulp * .09f - recoil * .045f - breathe));
        block.Clear(); block.SetColor("_Color", color); block.SetFloat("_Phase", phase); block.SetFloat("_Speed", speed); block.SetFloat("_Gulp", gulp); body.SetPropertyBlock(block);
        float blinkPhase = Mathf.Repeat(Time.time + phase, 4.7f);
        float blink = blinkPhase < .15f ? Mathf.Lerp(.12f, 1f, Mathf.Abs(blinkPhase - .075f) / .075f) : 1f;
        var eyeScale = new Vector3(.29f * (1 + gulp * .12f), .22f, .32f * blink * (1 - gulp * .22f));
        if (eyeL) eyeL.localScale = eyeScale; if (eyeR) eyeR.localScale = eyeScale;
        if (pupilL) pupilL.localPosition = new Vector3(mood * .08f, .47f, .1f + speed * .12f);
        if (pupilR) pupilR.localPosition = new Vector3(-mood * .08f, .47f, .1f + speed * .12f);
        if (mouth) mouth.localScale = new Vector3(.24f + gulp * .13f, .03f, .07f + gulp * .27f);
        if (trail) trail.transform.localPosition = new Vector3(0, -.27f, -.8f - speed * .12f);
    }
}
