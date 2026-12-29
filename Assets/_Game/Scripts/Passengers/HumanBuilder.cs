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
    public enum Kind { Man, Woman, Elder, Child, Student, Staff, Police }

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
        all.Add(C(0.56f, 0.48f, 0.30f)); all.Add(C(0.47f, 0.40f, 0.25f)); all.Add(C(0.15f, 0.12f, 0.10f));   // 37 khaki shirt, 38 khaki trousers, 39 belt / bag
        all.Add(C(0.72f, 0.08f, 0.07f)); all.Add(C(0.90f, 0.90f, 0.87f)); all.Add(C(0.10f, 0.20f, 0.52f)); all.Add(C(0.03f, 0.03f, 0.04f));   // 40-42 helmets (red, white, blue), 43 visor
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
        material = template != null ? new Material(template) : new Material(Gfx.LitShader);
        material.name = "Humans";
        if (material.HasProperty("_BaseMap")) material.SetTexture("_BaseMap", palette);
        if (material.HasProperty("_MainTex")) material.SetTexture("_MainTex", palette);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.22f);
        if (material.HasProperty("_Coat")) { material.SetFloat("_Coat", 0f); material.SetFloat("_Dust", 0f); material.SetFloat("_Metallic", 0f); }
        return Gfx.Made(material, "cloth");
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

        /// <summary>A tapered tube with an oval section (limbs, torso), capped at both ends.</summary>
        public void Tube(int bone, int swatch, float x, float z, float y0, float rx0, float rz0, float y1, float rx1, float rz1, int n = 8)
        {
            var uvv = Swatch(swatch);
            int s = v.Count;
            for (int i = 0; i <= n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f, c = Mathf.Cos(a), sn = Mathf.Sin(a);
                v.Add(new Vector3(x + c * rx0, y0, z + sn * rz0)); v.Add(new Vector3(x + c * rx1, y1, z + sn * rz1));
                uv.Add(uvv); uv.Add(uvv);
                w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f }); w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
            }
            bool up = y1 > y0;
            for (int i = 0; i < n; i++)
            {
                int a0 = s + 2 * i, b0 = a0 + 1, a1 = a0 + 2, b1 = a0 + 3;
                if (up) t.AddRange(new[] { a0, b0, a1, b0, b1, a1 }); else t.AddRange(new[] { a0, a1, b0, b0, a1, b1 });
            }
            int top = v.Count, bot = top + 1;
            v.Add(new Vector3(x, y1, z)); v.Add(new Vector3(x, y0, z)); uv.Add(uvv); uv.Add(uvv);
            w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f }); w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
            for (int i = 0; i < n; i++)
            {
                int a1 = s + 2 * i + 1, b1 = s + 2 * (i + 1) + 1, a0 = s + 2 * i, b0 = s + 2 * (i + 1);
                if (up) { t.AddRange(new[] { top, b1, a1 }); t.AddRange(new[] { bot, a0, b0 }); }
                else { t.AddRange(new[] { top, a1, b1 }); t.AddRange(new[] { bot, b0, a0 }); }
            }
        }

        /// <summary>A low-poly ellipsoid (head, hands, feet, bun).</summary>
        public void Ball(int bone, int swatch, Vector3 c, float rx, float ry, float rz, int seg = 8, int rings = 6)
        {
            var uvv = Swatch(swatch);
            int s = v.Count;
            for (int r = 0; r <= rings; r++)
            {
                float phi = Mathf.PI * r / rings;
                for (int k = 0; k <= seg; k++)
                {
                    float th = 2f * Mathf.PI * k / seg;
                    v.Add(c + new Vector3(Mathf.Sin(phi) * Mathf.Cos(th) * rx, Mathf.Cos(phi) * ry, Mathf.Sin(phi) * Mathf.Sin(th) * rz));
                    uv.Add(uvv); w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f });
                }
            }
            for (int r = 0; r < rings; r++)
                for (int k = 0; k < seg; k++)
                {
                    int a = s + r * (seg + 1) + k, b = a + seg + 1;
                    t.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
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
        bool police = kind == Kind.Police;
        bool staff = kind == Kind.Staff || police;                                   // the police wear khaki too
        const int KhakiShirt = 37, KhakiTrousers = 38, Belt = 39;
        int legCol = staff ? KhakiTrousers : kind == Kind.Elder ? White : kind == Kind.Child ? (r.Next(2) == 0 ? Navy : Khaki) : kind == Kind.Student ? 15 : trouser;
        int topCol = staff ? KhakiShirt : kind == Kind.Elder ? White : kind == Kind.Child ? White : shirt;
        bool salwar = woman && r.Next(3) == 0;                                       // some women in salwar kameez instead of a saree

        // feet and legs (inside the saree they still walk)
        foreach (var (thigh, shin, x) in new[] { (ThighL, ShinL, -0.09f), (ThighR, ShinR, 0.09f) })
        {
            b.Ball(shin, Shoes, new Vector3(x, 0.045f, 0.045f), 0.055f, 0.045f, 0.12f, 6, 4);
            int shinCol = woman && !salwar ? skin : kind == Kind.Child ? skin : salwar ? saree : legCol;
            b.Tube(shin, shinCol, x, 0f, 0.07f, 0.05f, 0.055f, 0.48f, 0.06f, 0.065f, 7);
            b.Tube(thigh, woman && !salwar ? skin : salwar ? saree : legCol, x, 0f, 0.46f, 0.068f, 0.075f, 0.94f, 0.088f, 0.095f, 7);
        }
        if (kind == Kind.Child) b.Tube(Hips, legCol, 0f, 0f, 0.62f, 0.17f, 0.11f, 0.98f, 0.17f, 0.11f);          // school shorts
        b.Tube(Hips, woman && !salwar ? saree : legCol, 0f, 0f, 0.84f, 0.165f, 0.105f, 1.03f, 0.175f, 0.11f);

        if (woman && !salwar)
        {
            b.Tube(Hips, saree, 0f, 0f, 0.03f, 0.27f, 0.22f, 1.0f, 0.18f, 0.125f, 10);                         // saree skirt with a wider hem
            b.Tube(Spine, saree, 0f, 0f, 1.0f, 0.17f, 0.115f, 1.12f, 0.165f, 0.11f);                           // waist wrap
            b.Tube(Spine, shirt, 0f, 0f, 1.12f, 0.165f, 0.11f, 1.43f, 0.19f, 0.115f);                         // blouse
            b.Box(Spine, saree, -0.04f, 1.0f, 1.47f, 0.004f, 0.2f, 0.245f, 0.85f, 0f);                         // pallu across the chest
            b.Box(Spine, saree, -0.15f, 1.05f, 1.47f, -0.02f, 0.1f, 0.25f);
        }
        else if (salwar)
        {
            b.Tube(Spine, shirt, 0f, 0f, 0.7f, 0.2f, 0.14f, 1.43f, 0.19f, 0.115f);                            // long kurti
            b.Box(Spine, saree, 0f, 1.32f, 1.46f, 0f, 0.42f, 0.25f, 0.9f);                                    // dupatta over the shoulders
        }
        else
        {
            float hem = kind == Kind.Elder ? 0.72f : 1.0f;                                                       // the kurta is long
            b.Tube(Spine, topCol, 0f, 0f, hem, 0.175f, 0.115f, 1.42f, 0.2f, 0.12f, 10);
            b.Ball(Spine, topCol, new Vector3(0f, 1.4f, 0f), 0.22f, 0.06f, 0.12f, 8, 4);                     // shoulders
            if (staff)
            {
                b.Tube(Spine, Belt, 0f, 0f, 1.0f, 0.18f, 0.12f, 1.05f, 0.18f, 0.12f);                         // belt
                if (!police)
                {
                    b.Box(Spine, Belt, 0.12f, 1.0f, 1.4f, 0.01f, 0.03f, 0.25f, 1f);                            // bag strap / ticket machine
                    b.Box(Spine, Shoes, 0.19f, 0.94f, 1.1f, 0.06f, 0.06f, 0.14f);
                }
                else
                {
                    b.Box(Spine, Navy, -0.17f, 1.3f, 1.42f, 0.0f, 0.05f, 0.2f);                                // shoulder badge
                    b.Box(Spine, Belt, 0.19f, 0.93f, 1.04f, 0.02f, 0.07f, 0.1f);                               // holster pouch
                }
            }
            if (kind == Kind.Student) b.Box(Spine, Bag, 0f, 1.05f, 1.4f, -0.17f, 0.3f, 0.14f);                 // backpack
        }

        // arms: sleeve, forearm, hand
        foreach (var (arm, x) in new[] { (ArmL, -0.22f), (ArmR, 0.22f) })
        {
            float sx = x * (woman ? 0.93f : 1f);
            float sleeveTo = woman && !salwar ? 1.28f : staff || kind == Kind.Elder ? 0.96f : 1.12f;
            b.Tube(arm, woman ? shirt : topCol, sx, 0f, 1.44f, 0.05f, 0.055f, sleeveTo, 0.044f, 0.048f, 6);
            b.Tube(arm, skin, sx, 0f, sleeveTo + 0.01f, 0.038f, 0.042f, 0.82f, 0.033f, 0.036f, 6);
            b.Ball(arm, skin, new Vector3(sx, 0.78f, 0.01f), 0.04f, 0.055f, 0.03f, 6, 4);
            if (woman && r.Next(2) == 0) b.Tube(arm, Red, sx, 0f, 0.95f, 0.044f, 0.044f, 0.99f, 0.044f, 0.044f, 6);   // bangles
        }

        // neck, head, hair
        b.Tube(Head, skin, 0f, 0f, 1.42f, 0.05f, 0.05f, 1.53f, 0.048f, 0.05f, 6);
        b.Ball(Head, skin, new Vector3(0f, 1.635f, 0.012f), 0.088f, 0.112f, 0.1f);
        b.Ball(Head, skin, new Vector3(0f, 1.62f, 0.105f), 0.016f, 0.022f, 0.02f, 5, 3);                           // nose
        if (kind == Kind.Elder) b.Cone(Head, White, 1.70f, 0.1f, 1.80f, 0.06f);                                     // Gandhi topi
        else if (police)
        {
            b.Ball(Head, Hair, new Vector3(0f, 1.66f, -0.008f), 0.094f, 0.08f, 0.105f);                              // hair under the cap
            b.Cone(Head, Navy, 1.69f, 0.108f, 1.79f, 0.118f, -0.005f);                                                // peaked cap
            b.Box(Head, Navy, 0f, 1.69f, 1.705f, 0.12f, 0.17f, 0.09f);                                               // its peak
            b.Box(Head, Red, 0f, 1.715f, 1.745f, 0.11f, 0.05f, 0.01f);                                               // the badge
            b.Box(Head, Hair, 0f, 1.585f, 1.6f, 0.1f, 0.07f, 0.012f);                                                // moustache
        }
        else
        {
            b.Ball(Head, Hair, new Vector3(0f, 1.67f, -0.008f), 0.094f, 0.085f, 0.105f);                             // hair
            if (woman)
            {
                if (r.Next(2) == 0) b.Ball(Head, Hair, new Vector3(0f, 1.6f, -0.12f), 0.055f, 0.05f, 0.045f, 6, 4);  // bun
                else b.Tube(Head, Hair, 0f, -0.1f, 1.62f, 0.03f, 0.025f, 1.2f, 0.02f, 0.018f, 6);                     // long plait
                b.Ball(Head, Red, new Vector3(0f, 1.672f, 0.108f), 0.009f, 0.009f, 0.004f, 4, 3);                     // bindi
            }
            else if (kind != Kind.Child && r.Next(3) > 0) b.Box(Head, Hair, 0f, 1.585f, 1.6f, 0.1f, 0.07f, 0.012f);  // moustache
        }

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
        return r < 0.36f ? Kind.Man : r < 0.70f ? Kind.Woman : r < 0.84f ? Kind.Elder : r < 0.95f ? Kind.Student : Kind.Staff;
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

    // ------------------------------------------------------------------ people baked in a pose (vehicle occupants)

    /// <summary>
    /// Poses for people who ride rather than walk: Stand; Sit (a passenger, hands on the lap); Drive (seated, hands forward
    /// on a steering wheel); Handlebar (seated upright, hands forward and up: the auto-rickshaw driver); Ride (astride a
    /// commuter motorbike, upright); RideSport (astride a sports bike, leaning well forward); Pillion (astride behind the
    /// rider, hands on the thighs). Same bone angles and conventions as HumanAnimator (negative x swings a limb forward).
    /// </summary>
    public enum Pose { Stand, Sit, Drive, Handlebar, Ride, RideSport, Pillion, CarSit, CarDrive }

    struct PoseDef
    {
        public float hipsDrop, spine, head, thigh, thighSpread, knee, arm, armIn;
    }

    static PoseDef Def(Pose p)
    {
        switch (p)
        {
            case Pose.Sit: return new PoseDef { hipsDrop = 0.45f, spine = -6f, thigh = -86f, knee = 86f, arm = -40f, armIn = 8f };
            case Pose.Drive: return new PoseDef { hipsDrop = 0.45f, spine = -4f, thigh = -80f, knee = 74f, arm = -62f, armIn = 14f };
            case Pose.Handlebar: return new PoseDef { hipsDrop = 0.45f, spine = 2f, thigh = -84f, knee = 80f, arm = -58f, armIn = 6f };
            // a car seat is low: the legs go forward into the footwell, knees only slightly bent
            case Pose.CarSit: return new PoseDef { hipsDrop = 0.45f, spine = -10f, thigh = -80f, knee = 22f, arm = -38f, armIn = 8f };
            case Pose.CarDrive: return new PoseDef { hipsDrop = 0.45f, spine = -8f, thigh = -78f, knee = 24f, arm = -60f, armIn = 14f };
            // hands on the grips: from the shoulder (seated, leaning) down and forward to the handlebar of each bike
            case Pose.Ride: return new PoseDef { hipsDrop = 0.40f, spine = 10f, head = -4f, thigh = -60f, thighSpread = 14f, knee = 95f, arm = -60f, armIn = -3f };
            case Pose.RideSport: return new PoseDef { hipsDrop = 0.40f, spine = 34f, head = -22f, thigh = -52f, thighSpread = 12f, knee = 112f, arm = -54f, armIn = 4f };
            case Pose.Pillion: return new PoseDef { hipsDrop = 0.40f, spine = 2f, thigh = -66f, thighSpread = 17f, knee = 92f, arm = -34f, armIn = 10f };
            default: return new PoseDef();
        }
    }

    /// <summary>Height of the hip joint above the feet origin in a pose (the seat's H-point is placed there).</summary>
    public static float HipHeight(Pose p) => BonePos[Hips].y - Def(p).hipsDrop;

    /// <summary>Model-space skinning matrices (bone pose times bind pose) for a pose.</summary>
    static Matrix4x4[] PoseMatrices(Pose pose)
    {
        var d = Def(pose);
        var rot = new Quaternion[BonePos.Length];
        for (int i = 0; i < rot.Length; i++) rot[i] = Quaternion.identity;
        rot[Spine] = Quaternion.Euler(d.spine, 0f, 0f);
        rot[Head] = Quaternion.Euler(d.head - d.spine * 0.5f, 0f, 0f);
        rot[ThighL] = Quaternion.Euler(d.thigh, 0f, -d.thighSpread); rot[ThighR] = Quaternion.Euler(d.thigh, 0f, d.thighSpread);
        rot[ShinL] = Quaternion.Euler(d.knee, 0f, d.thighSpread * 0.8f); rot[ShinR] = Quaternion.Euler(d.knee, 0f, -d.thighSpread * 0.8f);
        rot[ArmL] = Quaternion.Euler(d.arm - d.spine * 0.6f, 0f, d.armIn); rot[ArmR] = Quaternion.Euler(d.arm - d.spine * 0.6f, 0f, -d.armIn);
        var world = new Matrix4x4[BonePos.Length];
        for (int i = 0; i < BonePos.Length; i++)
        {
            int p = BoneParent[i];
            var local = p < 0 ? BonePos[i] - new Vector3(0f, d.hipsDrop, 0f) : BonePos[i] - BonePos[p];
            var m = Matrix4x4.TRS(local, rot[i], Vector3.one);
            world[i] = p < 0 ? m : world[p] * m;
        }
        for (int i = 0; i < world.Length; i++) world[i] = world[i] * Matrix4x4.Translate(-BonePos[i]);
        return world;
    }

    static readonly Dictionary<long, Mesh> bakedCache = new Dictionary<long, Mesh>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetBaked() { bakedCache.Clear(); }

    /// <summary>
    /// A person frozen in a pose as an ordinary static mesh (feet origin, facing +z; children already scaled down), for
    /// people who sit in vehicles: no bones, no animation, so many can be merged into one mesh. helmet: 0 none, 1-3 a full
    /// helmet (red, white, blue) with a dark visor. Cached per kind, variant, pose and helmet.
    /// </summary>
    public static Mesh Baked(Kind kind, int variant, Pose pose, int helmet = 0)
    {
        long key = ((((long)kind * 100 + variant) * 16 + (int)pose) * 4) + helmet;
        if (bakedCache.TryGetValue(key, out var cached) && cached != null) return cached;
        if (palette == null) BuildPalette();
        var src = BodyMesh(kind, variant);
        var M = PoseMatrices(pose);
        var v = new List<Vector3>(src.vertices);
        var n = new List<Vector3>(src.normals);
        var uv = new List<Vector2>(src.uv);
        var bw = src.boneWeights;
        for (int i = 0; i < v.Count; i++) { var m = M[bw[i].boneIndex0]; v[i] = m.MultiplyPoint3x4(v[i]); n[i] = m.MultiplyVector(n[i]).normalized; }
        var tris = new List<int>(src.triangles);
        if (helmet > 0)
        {
            var hb = new Builder();
            hb.Ball(Head, 39 + helmet, new Vector3(0f, 1.665f, -0.005f), 0.128f, 0.13f, 0.142f, 10, 7);
            hb.Box(Head, 43, 0f, 1.6f, 1.69f, 0.125f, 0.19f, 0.04f);                                             // visor
            hb.Box(Head, 39 + helmet, 0f, 1.53f, 1.6f, 0.118f, 0.17f, 0.05f);                                     // chin bar
            var hm = M[Head];
            int off = v.Count;
            foreach (var p in hb.v) v.Add(hm.MultiplyPoint3x4(p));
            uv.AddRange(hb.uv);
            var tmp = new Mesh(); tmp.SetVertices(hb.v); tmp.SetTriangles(hb.t, 0); tmp.RecalculateNormals();
            foreach (var nn in tmp.normals) n.Add(hm.MultiplyVector(nn).normalized);
            if (Application.isPlaying) Object.Destroy(tmp); else Object.DestroyImmediate(tmp);
            foreach (var t in hb.t) tris.Add(t + off);
        }
        if (kind == Kind.Child) for (int i = 0; i < v.Count; i++) v[i] *= 0.72f;
        var mesh = new Mesh { name = $"Seated_{kind}_{variant}_{pose}" };
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        bakedCache[key] = mesh;
        return mesh;
    }
}

/// <summary>Moves the bones of a HumanBuilder person: walking, standing (breathing, shifting weight), climbing a step, sitting.</summary>
public class HumanAnimator : MonoBehaviour
{
    Transform[] b;
    float phase, speed, sit, climb, seed;
    /// <summary>Hands on the steering wheel (the driver).</summary>
    public bool driving;
    /// <summary>A constable's hand signal: 0 none, 1 STOP (right palm raised to the traffic), 2 wave on (the arm sweeps),
    /// 3 checking papers (both hands in front, head bowed).</summary>
    public int gesture;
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

    /// <summary>Pose at once without waiting for frames (editor pictures): walking 0..1, sitting or not.</summary>
    public void PoseNow(float walking, bool sitting)
    {
        speed = walking * 1.2f; sit = sitting ? 1f : 0f; climb = 0f;
        ApplyPose();
    }

    Renderer seen;
    bool seenLooked;

    void LateUpdate()
    {
        if (b == null) return;
        // not drawn by any camera (behind the bus, round a corner, culled): no pose to work out
        if (!seenLooked) { seenLooked = true; seen = GetComponentInChildren<SkinnedMeshRenderer>(); }
        if (seen != null && !seen.isVisible) return;
        ApplyPose();
    }

    void ApplyPose()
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
        b[HumanBuilder.ArmL].localRotation = driving ? Quaternion.Euler(-62f + Mathf.Sin(t * 0.7f) * 3f, 0f, 14f) : Quaternion.Euler(arm - 20f * sit, 0f, -armRest);
        b[HumanBuilder.ArmR].localRotation = driving ? Quaternion.Euler(-62f - Mathf.Sin(t * 0.7f) * 3f, 0f, -14f) : Quaternion.Euler(-arm - 20f * sit, 0f, armRest);
        if (gesture == 1) b[HumanBuilder.ArmR].localRotation = Quaternion.Euler(-158f, 0f, -12f);
        else if (gesture == 2) b[HumanBuilder.ArmR].localRotation = Quaternion.Euler(-95f, 0f, -30f + Mathf.Sin(t * 5.5f) * 38f);
        else if (gesture == 3)
        {
            b[HumanBuilder.ArmL].localRotation = Quaternion.Euler(-58f, 0f, 20f);
            b[HumanBuilder.ArmR].localRotation = Quaternion.Euler(-58f, 0f, -20f);
        }

        // body: bob while walking, sway and breathe while standing, lean back a little when seated
        var hp = b[HumanBuilder.Hips].localPosition;
        hp.y = Mathf.Lerp(hipsY + Mathf.Abs(s) * 0.035f * walk, hipsY - 0.45f, sit);
        b[HumanBuilder.Hips].localPosition = hp;
        b[HumanBuilder.Spine].localRotation = Quaternion.Euler(4f * walk - 6f * sit + Mathf.Sin(t * 1.7f) * 0.8f * idle, Mathf.Sin(phase) * 5f * walk, Mathf.Sin(t * 0.5f) * 2.5f * idle * (1f - sit));
        b[HumanBuilder.Head].localRotation = gesture == 3 ? Quaternion.Euler(16f, 0f, 0f) : Quaternion.Euler(Mathf.Sin(t * 0.37f) * 4f * idle, Mathf.Sin(t * 0.23f) * 25f * idle, 0f);
    }
}
