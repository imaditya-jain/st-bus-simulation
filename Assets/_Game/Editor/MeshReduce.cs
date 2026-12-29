using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Fewer triangles for a downloaded model made for still pictures (a free car can carry 75k triangles in one tyre): Unity's own
/// mesh LOD generator (MeshLodUtility, the meshoptimizer simplifier) builds the detail levels inside a copy of the mesh, and
/// the first level at or under the wanted share of triangles is copied out as a new mesh with only the vertices it uses.
/// Normals, tangents, UVs and colours are kept; every sub-mesh keeps its material slot.
/// </summary>
public static class MeshReduce
{
    /// <summary>A copy of src with about keep (0..1) of its triangles (never more than src has); src itself is untouched.</summary>
    public static Mesh Reduce(Mesh src, float keep)
    {
        if (src == null || keep >= 0.999f) return src;
        // a mesh with several materials: each material's triangles reduced on their own and put back as its own sub-mesh
        // (reading the levels of a many-sub-mesh mesh drew a building's walls with other materials' triangles); a part of
        // under 64 triangles (a pane of glass, a lamp) is kept as it is
        if (src.subMeshCount > 1)
        {
            var parts = new List<CombineInstance>();
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var one = SubMeshAsMesh(src, s);
                int tris = (int)(one.GetIndexCount(0) / 3);
                var r = tris < 64 ? one : Reduce(one, keep);
                parts.Add(new CombineInstance { mesh = r, subMeshIndex = 0, transform = Matrix4x4.identity });
            }
            var joined = new Mesh { name = src.name + "_reduced", indexFormat = IndexFormat.UInt32 };
            joined.CombineMeshes(parts.ToArray(), false, false);
            joined.RecalculateBounds();
            return joined;
        }
        var work = Object.Instantiate(src);
        work.name = src.name;
        MeshLodUtility.GenerateMeshLods(work, 8);
        int total = 0;
        for (int s = 0; s < work.subMeshCount; s++) total += (int)work.GetIndexCount(s) / 3;
        int lods = Mathf.Max(1, work.lodCount);
        // the first level with at most `keep` of the triangles (the last one if none gets there)
        int pick = lods - 1;
        for (int l = 0; l < lods; l++)
        {
            int tris = 0;
            for (int s = 0; s < work.subMeshCount; s++) tris += (int)work.GetLod(s, l).indexCount / 3;
            if (tris <= total * keep) { pick = l; break; }
        }
        var verts = work.vertices; var normals = work.normals; var tangents = work.tangents;
        var uv0 = work.uv; var uv1 = work.uv2; var colours = work.colors32;
        var remap = new Dictionary<int, int>();
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nt = new List<Vector4>();
        var nu0 = new List<Vector2>(); var nu1 = new List<Vector2>(); var nc = new List<Color32>();
        var subs = new List<int[]>();
        var buffer = GetIndexBuffer(work);
        for (int s = 0; s < work.subMeshCount; s++)
        {
            var range = work.GetLod(s, pick);
            var desc = work.GetSubMesh(s);
            // a level's index range may count from the start of the buffer or from its sub-mesh's own start: take the one
            // whose indices all fall inside the sub-mesh's vertices (reading the wrong one drew a building's walls with the
            // triangles of its other materials)
            int offset = PickOffset(buffer, range, desc, verts.Length);
            var list = new int[range.indexCount];
            for (int i = 0; i < range.indexCount; i++)
            {
                int old = buffer[offset + range.indexStart + i] + desc.baseVertex;
                if (!remap.TryGetValue(old, out int ni))
                {
                    ni = nv.Count; remap[old] = ni;
                    nv.Add(verts[old]);
                    if (normals.Length > old) nn.Add(normals[old]);
                    if (tangents.Length > old) nt.Add(tangents[old]);
                    if (uv0.Length > old) nu0.Add(uv0[old]);
                    if (uv1.Length > old) nu1.Add(uv1[old]);
                    if (colours.Length > old) nc.Add(colours[old]);
                }
                list[i] = ni;
            }
            subs.Add(list);
        }
        var m = new Mesh { name = src.name + "_reduced", indexFormat = nv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        m.SetVertices(nv);
        if (nn.Count == nv.Count) m.SetNormals(nn);
        if (nt.Count == nv.Count) m.SetTangents(nt);
        if (nu0.Count == nv.Count) m.SetUVs(0, nu0);
        if (nu1.Count == nv.Count) m.SetUVs(1, nu1);
        if (nc.Count == nv.Count) m.SetColors(nc);
        m.subMeshCount = subs.Count;
        for (int s = 0; s < subs.Count; s++) m.SetTriangles(subs[s], s, false);
        m.RecalculateBounds();
        if (nn.Count != nv.Count) m.RecalculateNormals();
        Object.DestroyImmediate(work);
        return m;
    }

    /// <summary>One sub-mesh of a mesh as a mesh of its own, with only the vertices it uses (TreeFix).</summary>
    public static Mesh Part(Mesh src, int sub) => SubMeshAsMesh(src, sub);

    /// <summary>One sub-mesh of a mesh as a mesh of its own, with only the vertices it uses.</summary>
    static Mesh SubMeshAsMesh(Mesh src, int sub)
    {
        var idx = src.GetIndices(sub, true);
        var verts = src.vertices; var normals = src.normals; var tangents = src.tangents; var uv0 = src.uv; var uv1 = src.uv2; var col = src.colors32;
        var remap = new Dictionary<int, int>();
        var nv = new List<Vector3>(); var nn = new List<Vector3>(); var nt = new List<Vector4>(); var n0 = new List<Vector2>(); var n1 = new List<Vector2>(); var nc = new List<Color32>();
        var tri = new int[idx.Length];
        for (int i = 0; i < idx.Length; i++)
        {
            int o = idx[i];
            if (!remap.TryGetValue(o, out int ni))
            {
                ni = nv.Count; remap[o] = ni; nv.Add(verts[o]);
                if (normals.Length > o) nn.Add(normals[o]);
                if (tangents.Length > o) nt.Add(tangents[o]);
                if (uv0.Length > o) n0.Add(uv0[o]);
                if (uv1.Length > o) n1.Add(uv1[o]);
                if (col.Length > o) nc.Add(col[o]);
            }
            tri[i] = ni;
        }
        var m = new Mesh { name = src.name + "_" + sub, indexFormat = nv.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
        m.SetVertices(nv);
        if (nn.Count == nv.Count) m.SetNormals(nn);
        if (nt.Count == nv.Count) m.SetTangents(nt);
        if (n0.Count == nv.Count) m.SetUVs(0, n0);
        if (n1.Count == nv.Count) m.SetUVs(1, n1);
        if (nc.Count == nv.Count) m.SetColors(nc);
        m.SetTriangles(tri, 0, true);
        if (nn.Count != nv.Count) m.RecalculateNormals();
        return m;
    }

    static int PickOffset(int[] buffer, MeshLodRange range, SubMeshDescriptor desc, int vertexCount)
    {
        foreach (int off in new[] { 0, desc.indexStart })
        {
            if (off + range.indexStart + range.indexCount > buffer.Length) continue;
            bool ok = true;
            for (int i = 0; i < range.indexCount && ok; i++)
            {
                int v = buffer[off + range.indexStart + i] + desc.baseVertex;
                if (v < desc.firstVertex || v >= desc.firstVertex + desc.vertexCount || v >= vertexCount) ok = false;
            }
            if (ok) return off;
        }
        return 0;
    }

    /// <summary>The whole index buffer (all levels) as ints, in the order GetLod's ranges index it.</summary>
    static int[] GetIndexBuffer(Mesh mesh)
    {
        using (var data = Mesh.AcquireReadOnlyMeshData(mesh))
        {
            var d = data[0];
            if (d.indexFormat == IndexFormat.UInt16)
            {
                var a = d.GetIndexData<ushort>();
                var r = new int[a.Length];
                for (int i = 0; i < a.Length; i++) r[i] = a[i];
                return r;
            }
            var b = d.GetIndexData<int>();
            return b.ToArray();
        }
    }
}
