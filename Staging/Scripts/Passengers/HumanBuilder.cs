using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds people from code (no downloaded models): a low-poly body with 9 bones (hips, spine, thighs, shins, arms) as one
/// skinned mesh, so each person is a single draw call and can walk, stand, climb a step and sit with bent knees.
/// Kinds: men in shirt and trousers (some with a moustache), women in sarees (pallu over the shoulder, bun, bindi),
/// elders in white kurta, dhoti and Gandhi topi, school children in uniform, students with a backpack.
/// Colours come from a small palette texture; 24 body variants are made once and shared.
/// </summary>
public static class HumanBuilder
{
    public enum Kind { Man, Woman, Elder, Child, Student }

    // palette: 8 x 8 swatches of 8 x 8 pixels
    static Texture2D palette;
    static Material material;
    static readonly Dictionary<int, Mesh> meshes = new Dictionary<int, Mesh>();

    static readonly Color[] Skins = { C(0.55f, 0.38f, 0.26f), C(0.45f, 0.30f, 0.20f), C(0.65f, 0.47f, 0.33f), C(0.36f, 0.24f, 0.16f) };
    static readonly Color[] Shirts = { C(0.85f, 0.85f, 0.82f), C(0.15f, 0.35f, 0.70f), C(0.80f, 0.20f, 0.18f), C(0.20f, 0.55f, 0.30f), C(0.90f, 0.75f, 0.30f), C(0.45f, 0.30f, 0.55f), C(0.55f, 0.75f, 0.90f), C(0.30f, 0.30f, 0.34f), C(0.95f, 0.55f, 0.20f), C(0.70f, 0.85f, 0.70f) };
    static readonly Color[] Trousers = { C(0.12f, 0.13f, 0.18f), C(0.20f, 0.25f, 0.40f), C(0.45f, 0.40f, 0.30f), C(0.30f, 0.30f, 0.30f), C(0.15f, 0.20f, 0.35f), C(0.55f, 0.50f, 0.40f) };
    static readonly Color[] Sarees = { C(0.80f, 0.10f, 0.15f), C(0.10f, 0.50f, 0.25f), C(0.95f, 0.70f, 0.10f), C(0.55f, 0.15f, 0.55f), C(0.95f, 0.45f, 0.10f), C(0.15f, 0.30f, 0.70f), C(0.85f, 0.30f, 0.50f), C(0.20f, 0.60f, 0.60f), C(0.60f, 0.10f, 0.10f), C(0.40f, 0.65f, 0.20f) };
    static Color C(float r, float g, float b) => new Color(r, g, b);

    // swatch slots: 0-3 skins, 4-13 shirts, 14-19 trousers, 20-29 sarees, 30 hair, 31 white, 32 shoes, 33 red (bindi), 34 navy, 35 khaki, 36 bag
    static void BuildPalette()
    {
        var all = new List<Color>();
        all.AddRange(Skins); all.AddRange(Shirts); all.AddRange(Trousers); all.AddRange(Sarees);
        all.Add(C(0.05f, 0.05f, 0.06f)); all.Add(C(0.93f, 0.92f, 0.88f)); all.Add(C(0.18f, 0.12f, 0.08f));
        all.Add(C(0.85f, 0.05f, 0.05f)); all.Add(C(0.10f, 0.14f, 0.30f)); all.Add(C(0.62f, 0.55f, 0.38f)); all.Add(C(0.25f, 0.22f, 0.40f));
        palette = new Texture2D(64, 64, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "HumanPalette" };
        var px = new Color[64 * 64];
        for (int i = 0; i < px.Length; i++) px[i] = Color.magenta;
        for (int k = 0; k < all.Count && k < 64; k++)
        {
            int sx = (k % 8) * 8, sy = (k / 8) * 8;
            for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) px[(sy + y) * 64 + sx + x] = all[k];
        }
        palette.SetPixels(px);
        palette.Apply();
    }

    static Vector2 Swatch(int k) => new Vector2(((k % 8) * 8 + 4) / 64f, ((k / 8) * 8 + 4) / 64f);

    public static Material Material(Material template)
    {
        if (material != null) return material;
        if (palette == null) BuildPalette();
        material = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.name = "Humans";
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", palette);
        if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", palette);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.15f);
        return material;
    }

    // bones
    public const int Hips = 0, Spine = 1, ThighL = 2, ShinL = 3, ThighR = 4, ShinR = 5, ArmL = 6, ArmR = 7, Head = 8;
    static readonly Vector3[] BonePos =
    {
        new Vector3(0f, 0.95f, 0f), new Vector3(0f, 1.0f, 0f), new Vector3(-0.09f, 0.92f, 0f), new Vector3(-0.09f, 0.48f, 0f),
        new Vector3(0.09f, 0.92f, 0f), new Vector3(0.09f, 0.48f, 0f), new Vector3(-0.21f, 1.42f, 0f), new Vector3(0.21f, 1.42f, 0f),
        new Vector3(0f, 1.5f, 0f),
    };
    static readonly int[] BoneParent = { -1, Hips, Hips, ThighL, Hips, ThighR, Spine, Spine, Spine };

    class Builder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();
        public readonly List<BoneWeight> w = new List<BoneWeight>();

        /// <summary>A box from y0 to y1 centred on (x, z), tapering from width/depth at the bottom to topScale at the top.</summary>
        public void Box(int bone, int swatch, float x, float y0, float y1, float z, float wid, float dep, float topScale = 1f, float lean = 0f)
        {
            var uvv = Swatch(swatch);
            float hw0 = wid * 0.5f, hd0 = dep * 0.5f, hw1 = hw0 * topScale, hd1 = hd0 * topScale;
            var c = new[]
            {
                new Vector3(x - hw0, y0, z - hd0), new Vector3(x + hw0, y0, z - hd0), new Vector3(x + hw1, y1, z - hd1 + lean), new Vector3(x - hw1, y1, z - hd1 + lean),
                new Vector3(x - hw0, y0, z + hd0), new Vector3(x + hw0, y0, z + hd0), new Vector3(x + hw1, y1, z + hd1 + lean), new Vector3(x - hw1, y1, z + hd1 + lean),
            };
            int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 5, 6, 7, 4 }, new[] { 4, 7, 3, 0 }, new[] { 1, 2, 6, 5 }, new[] { 3, 7, 6, 2 }, new[] { 4, 0, 1, 5 } };
            foreach (var f in faces)
            {
                int s = v.Count;
                for (int k = 0; k < 4; k++) { v.Add(c[f[k]]); uv.Add(uvv); w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f }); }
                t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
        }

        /// <summary>An 8-sided frustum (saree skirt, topi) between two heights.</summary>
        public void Cone(int bone, int swatch, float y0, float r0, float y1, float r1, float z = 0f)
        {
            var uvv = Swatch(swatch);
            const int n = 8;
            int s = v.Count;
            for (int i = 0; i <= n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(d * r0 + new Vector3(0f, y0, z)); v.Add(d * r1 + new Vector3(0f, y1, z));
                uv.Add(uvv); uv.Add(uvv);
                w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f }); w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
            }
            for (int i = 0; i < n; i++)
            {
                int a0 = s + 2 * i, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                t.AddRange(new[] { a0, b0, a1, b0, b1, a1 });
            }
            int top = v.Count;                     // cap on top
            v.Add(new Vector3(0f, y1, z)); uv.Add(uvv); w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
            for (int i = 0; i < n; i++) t.AddRange(new[] { top, s + 2 * (i + 1) + 1, s + 2 * i + 1 });
        }
    }

    /// <summary>The shared body mesh for a kind and a colour variant.</summary>
    static Mesh BodyMesh(Kind kind, int variant)
    {
        int key = (int)kind * 100 + variant;
        if (meshes.TryGetValue(key, out var cached)) return cached;
        var r = new System.Random(key * 7919 + 13);
        int skin = r.Next(4), shirt = 4 + r.Next(10), trouser = 14 + r.Next(6), saree = 20 + r.Next(10);
        const int Hair = 30, White = 31, Shoes = 32, Red = 33, Navy = 34, Khaki = 35, Bag = 36;
        var b = new Builder();

        bool woman = kind == Kind.Woman;
        int legCol = kind == Kind.Elder ? White : kind == Kind.Child ? (r.Next(2) == 0 ? Navy : Khaki) : kind == Kind.Student ? 15 : trouser;
        int topCol = kind == Kind.Elder ? White : kind == Kind.Child ? White : shirt;

        // feet and legs (hidden under the saree for women, but they still walk)
        foreach (var (thigh, shin, x) in new[] { (ThighL, ShinL, -0.09f), (ThighR, ShinR, 0.09f) })
        {
            b.Box(shin, Shoes, x, 0f, 0.08f, 0.04f, 0.11f, 0.24f);
            b.Box(shin, woman ? skin : kind == Kind.Child ? skin : legCol, x, 0.07f, 0.48f, 0f, 0.11f, 0.12f, 1.1f);
            b.Box(thigh, woman ? skin : legCol, x, 0.46f, 0.93f, 0f, 0.14f, 0.16f, 1.12f);
        }
        if (kind == Kind.Child) b.Box(Hips, legCol, 0f, 0.62f, 0.98f, 0f, 0.34f, 0.2f);        // school shorts
        b.Box(Hips, woman ? saree : legCol, 0f, 0.86f, 1.02f, 0f, 0.34f, 0.2f);

        if (woman)
        {
            b.Cone(Hips, saree, 0.04f, 0.27f, 1.0f, 0.18f);                                        // saree skirt, stays put while the legs walk inside
            b.Box(Spine, saree, 0f, 1.0f, 1.12f, 0f, 0.32f, 0.19f);                               // waist wrap
            b.Box(Spine, shirt, 0f, 1.12f, 1.44f, 0f, 0.34f, 0.2f, 1.04f);                        // blouse
            b.Box(Spine, saree, -0.05f, 1.0f, 1.46f, -0.005f, 0.2f, 0.215f, 0.9f, 0f);            // pallu across the chest to the left shoulder
            b.Box(Spine, saree, -0.15f, 1.1f, 1.46f, 0.02f, 0.1f, 0.22f);
        }
        else
        {
            float hem = kind == Kind.Elder ? 0.72f : 1.0f;                                          // the kurta is long
            b.Box(Spine, topCol, 0f, hem, 1.45f, 0f, 0.38f, 0.22f, 1.03f);
            if (kind == Kind.Student) b.Box(Spine, Bag, 0f, 1.05f, 1.4f, -0.17f, 0.3f, 0.14f);   // backpack
        }

        // arms: sleeve, forearm and hand
        foreach (var (arm, x) in new[] { (ArmL, -0.22f), (ArmR, 0.22f) })
        {
            float sx = x * (woman ? 0.95f : 1f);
            b.Box(arm, woman ? shirt : topCol, sx, woman ? 1.27f : 1.12f, 1.45f, 0f, 0.11f, 0.12f);
            b.Box(arm, skin, sx, 0.80f, woman ? 1.28f : 1.13f, 0f, 0.085f, 0.09f);
            if (woman && r.Next(2) == 0) b.Box(arm, Red, sx, 0.95f, 0.99f, 0f, 0.1f, 0.1f);       // bangles
        }

        // neck, head, hair
        b.Box(Head, skin, 0f, 1.44f, 1.53f, 0f, 0.1f, 0.1f);
        b.Box(Head, skin, 0f, 1.52f, 1.74f, 0.01f, 0.18f, 0.21f, 0.95f);
        if (kind == Kind.Elder) b.Cone(Head, White, 1.70f, 0.1f, 1.80f, 0.06f);                   // Gandhi topi
        else b.Box(Head, Hair, 0f, 1.66f, 1.77f, -0.015f, 0.19f, 0.22f, 0.92f);
        b.Box(Head, Hair, 0f, 1.56f, 1.72f, -0.095f, 0.18f, 0.05f);                                 // back of the head
        if (woman)
        {
            b.Box(Head, Hair, 0f, 1.55f, 1.65f, -0.15f, 0.1f, 0.08f);                              // bun
            b.Box(Head, Red, 0f, 1.665f, 1.685f, 0.117f, 0.02f, 0.006f);                           // bindi
        }
        else if (kind != Kind.Child && r.Next(3) > 0) b.Box(Head, Hair, 0f, 1.585f, 1.6f, 0.117f, 0.08f, 0.01f);   // moustache

        var mesh = new Mesh { name = "Human_" + kind + "_" + variant };
        mesh.SetVertices(b.v);
        mesh.SetUVs(0, b.uv);
        mesh.SetTriangles(b.t, 0);
        mesh.boneWeights = b.w.ToArray();
        var bind = new Matrix4x4[BonePos.Length];
        for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.Translate(-BonePos[i]);
        mesh.bindposes = bind;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        meshes[key] = mesh;
        return mesh;
    }

    public static Kind RandomKind(bool child)
    {
        if (child) return Kind.Child;
        float r = Random.value;
        return r < 0.38f ? Kind.Man : r < 0.72f ? Kind.Woman : r < 0.86f ? Kind.Elder : Kind.Student;
    }

    /// <summary>A new person (root at the feet). Comes with a HumanAnimator.</summary>
    public static GameObject Create(Kind kind, Material template, int variant = -1)
    {
        var mat = Material(template);
        if (variant < 0) variant = Random.Range(0, 24);
        var root = new GameObject("Human_" + kind);
        var bones = new Transform[BonePos.Length];
        for (int i = 0; i < bones.Length; i++)
        {
            bones[i] = new GameObject(((Bone)i).ToString()).transform;
            bones[i].SetParent(BoneParent[i] < 0 ? root.transform : bones[BoneParent[i]], false);
            var parentPos = BoneParent[i] < 0 ? Vector3.zero : BonePos[BoneParent[i]];
            bones[i].localPosition = BonePos[i] - parentPos;
        }
        var smr = new GameObject("Body").AddComponent<SkinnedMeshRenderer>();
        smr.transform.SetParent(root.transform, false);
        smr.sharedMesh = BodyMesh(kind, variant);
        smr.bones = bones;
        smr.rootBone = bones[Hips];
        smr.sharedMaterial = mat;
        smr.localBounds = new Bounds(new Vector3(0f, -0.1f, 0.2f), new Vector3(1.2f, 2.2f, 1.4f));
        smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        smr.quality = SkinQuality.Bone1;
        if (kind == Kind.Child) root.transform.localScale = Vector3.one * 0.72f;
        else root.transform.localScale = Vector3.one * Random.Range(0.94f, 1.05f);
        var anim = root.AddComponent<HumanAnimator>();
        anim.Init(bones);
        return root;
    }

    enum Bone { Hips, Spine, ThighL, ShinL, ThighR, ShinR, ArmL, ArmR, Head }
}

/// <summary>Moves the bones of a HumanBuilder person: walking, standing (breathing, shifting weight), climbing a step, sitting.</summary>
public class HumanAnimator : MonoBehaviour
{
    Transform[] b;
    float phase, speed, sit, climb, seed;
    float hipsY;

    public void Init(Transform[] bones)
    {
        b = bones;
        hipsY = b[HumanBuilder.Hips].localPosition.y;
        seed = Random.value * 10f;
        phase = Random.value * 6f;
    }

    /// <summary>Speed in m/s, sitting and climbing states; blends smoothly.</summary>
    public void Set(float metresPerSecond, bool sitting, bool climbing)
    {
        speed = Mathf.Lerp(speed, metresPerSecond, 0.3f);
        sit = Mathf.MoveTowards(sit, sitting ? 1f : 0f, Time.deltaTime * 2.5f);
        climb = Mathf.MoveTowards(climb, climbing ? 1f : 0f, Time.deltaTime * 4f);
    }

    void LateUpdate()
    {
        if (b == null) return;
        float walk = Mathf.Clamp01(speed / 1.2f) * (1f - sit);
        phase += Time.deltaTime * (2.2f + speed * 3.4f);
        float s = Mathf.Sin(phase), t = Time.time + seed;
        float stride = 30f * walk + 12f * climb;

        float thighL = -s * stride, thighR = s * stride;
        float kneeL = Mathf.Max(0f, Mathf.Sin(phase + 1.2f)) * (35f * walk + 40f * climb);
        float kneeR = Mathf.Max(0f, -Mathf.Sin(phase + 1.2f)) * (35f * walk + 40f * climb);
        // sitting: thighs forward, shins down
        thighL = Mathf.Lerp(thighL, -86f, sit); thighR = Mathf.Lerp(thighR, -86f, sit);
        kneeL = Mathf.Lerp(kneeL, 86f, sit); kneeR = Mathf.Lerp(kneeR, 86f, sit);

        b[HumanBuilder.ThighL].localRotation = Quaternion.Euler(thighL, 0f, 0f);
        b[HumanBuilder.ThighR].localRotation = Quaternion.Euler(thighR, 0f, 0f);
        b[HumanBuilder.ShinL].localRotation = Quaternion.Euler(kneeL, 0f, 0f);
        b[HumanBuilder.ShinR].localRotation = Quaternion.Euler(kneeR, 0f, 0f);

        float idle = 1f - walk;
        float arm = s * 24f * walk;
        float armRest = 4f + 2f * Mathf.Sin(t * 0.9f) * idle;
        b[HumanBuilder.ArmL].localRotation = Quaternion.Euler(arm - 20f * sit, 0f, -armRest);
        b[HumanBuilder.ArmR].localRotation = Quaternion.Euler(-arm - 20f * sit, 0f, armRest);

        // body: bob while walking, sway and breathe while standing, lean back a little when seated
        var hp = b[HumanBuilder.Hips].localPosition;
        hp.y = Mathf.Lerp(hipsY + Mathf.Abs(s) * 0.035f * walk, hipsY - 0.45f, sit);
        b[HumanBuilder.Hips].localPosition = hp;
        b[HumanBuilder.Spine].localRotation = Quaternion.Euler(4f * walk - 6f * sit + Mathf.Sin(t * 1.7f) * 0.8f * idle, Mathf.Sin(phase) * 5f * walk, Mathf.Sin(t * 0.5f) * 2.5f * idle * (1f - sit));
        b[HumanBuilder.Head].localRotation = Quaternion.Euler(Mathf.Sin(t * 0.37f) * 4f * idle, Mathf.Sin(t * 0.23f) * 25f * idle, 0f);
    }
}
