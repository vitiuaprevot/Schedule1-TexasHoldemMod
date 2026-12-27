using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace TexasHoldem;

/// <summary>The table and the chips, made from scratch: the game has no poker table and no chips.</summary>
internal static class Shapes
{
    public const float FeltX = 1f, FeltZ = 0.65f, Rim = 0.11f, Height = 0.76f;

    private static readonly Dictionary<int, Mesh[]> Stacks = new();
    private static readonly Dictionary<Color, Material> Paints = new();
    private static Material? _lit;

    public static void Forget()
    {
        Stacks.Clear();
        Paints.Clear();
        _lit = null;
    }

    /// <summary>
    /// The rendering layer the casino is on since game version 0.4.9. Its lamps only light what is on it, and the sun leaves it alone.
    /// </summary>
    public const uint Indoors = 2;

    /// <summary>Puts it and everything in it indoors. Not for people: the game has those on both layers.</summary>
    public static void BringIndoors(GameObject what)
    {
        foreach (var renderer in what.GetComponentsInChildren<Renderer>(true)) renderer.renderingLayerMask = Indoors;
    }

    public static Material Paint(Color color, float shine = 0.2f)
    {
        color.a = 1;
        if (Paints.TryGetValue(color, out var known) && known != null) return known;
        if (_lit == null) _lit = Resources.FindObjectsOfTypeAll<Material>().First(m => m.name == "gaming table mat");
        var paint = new Material(_lit) { name = "Poker paint" };
        foreach (var map in new[] { "_BaseMap", "_MainTex", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap", "_EmissionMap" })
            if (paint.HasProperty(map)) paint.SetTexture(map, null);
        if (paint.HasProperty("_BaseColor")) paint.SetColor("_BaseColor", color);
        if (paint.HasProperty("_Color")) paint.SetColor("_Color", color);
        if (paint.HasProperty("_Smoothness")) paint.SetFloat("_Smoothness", shine);
        if (paint.HasProperty("_Metallic")) paint.SetFloat("_Metallic", 0);
        return Paints[color] = paint;
    }

    /// <summary>One of the game's own materials.</summary>
    public static Material Named(string name)
    {
        var found = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m => m.name == name);
        return found != null ? found : Paint(new Color(0.2f, 0.12f, 0.08f));
    }

    /// <summary>A block between two corners. The pattern repeats this many times a metre.</summary>
    public static void Box(Transform parent, string name, Vector3 a, Vector3 b, Material material, float repeat = 1)
    {
        Vector3 low = Vector3.Min(a, b), high = Vector3.Max(a, b);
        var points = new List<Vector3>();
        var corners = new List<int>();
        var uv = new List<Vector2>();
        for (int axis = 0; axis < 3; axis++)
            for (int end = 0; end < 2; end++)
            {
                int u = (axis + 1) % 3, v = (axis + 2) % 3, n = points.Count;
                for (int i = 0; i < 4; i++)
                {
                    var p = low;
                    p[axis] = end == 0 ? low[axis] : high[axis];
                    p[u] = i is 1 or 2 ? high[u] : low[u];
                    p[v] = i is 2 or 3 ? high[v] : low[v];
                    points.Add(p);
                    uv.Add((axis switch { 0 => new Vector2(p.z, p.y), 1 => new Vector2(p.x, p.z), _ => new Vector2(p.x, p.y) }) * repeat);
                }
                corners.AddRange(end == 1 ? new[] { n, n + 1, n + 2, n, n + 2, n + 3 } : new[] { n, n + 2, n + 1, n, n + 3, n + 2 });
            }
        var mesh = Make(points, corners);
        mesh.uv = uv.ToArray();
        mesh.RecalculateTangents();
        Show(parent, name, mesh, material);
    }

    /// <summary>Something round; each point of the outline is (distance from the middle, height), from the bottom up.</summary>
    public static void Round(Transform parent, string name, Material material, params (float Out, float Y)[] outline) => Show(parent, name, Ring(0, 0, outline), material);

    private static MeshRenderer Show(Transform parent, string name, Mesh mesh, Material material)
    {
        var part = new GameObject(name);
        part.transform.SetParent(parent, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderingLayerMask = Indoors;
        return renderer;
    }

    public static GameObject Table(Transform parent)
    {
        var table = new GameObject("Table");
        table.transform.SetParent(parent, false);
        Color felt = new(0.05f, 0.27f, 0.16f), line = new(0.75f, 0.62f, 0.3f), leather = new(0.09f, 0.05f, 0.045f), wood = new(0.2f, 0.095f, 0.05f);
        Part(table.transform, "Felt", Ring(FeltX, FeltZ, (0.01f, Height), (-FeltZ, Height)), felt, 0.05f);
        Part(table.transform, "Middle", Disc(FeltX - FeltZ + 0.01f, 0.01f, Height), felt, 0.05f);
        Part(table.transform, "Line", Ring(FeltX, FeltZ, (-0.285f, Height + 0.0015f), (-0.293f, Height + 0.0015f)), line, 0.1f);
        var pad = new List<(float, float)>();
        for (int i = 0; i <= 10; i++)
        {
            float a = Mathf.PI * i / 10;
            pad.Add((Rim / 2 + Mathf.Cos(a) * Rim / 2, Height - 0.012f + Mathf.Sin(a) * 0.045f));
        }
        pad.Insert(0, (Rim * 0.85f, Height - 0.07f));
        Part(table.transform, "Rim", Ring(FeltX, FeltZ, pad.ToArray()), leather, 0.45f);
        Part(table.transform, "Side", Ring(FeltX, FeltZ, (-0.12f, Height - 0.15f), (0.02f, Height - 0.13f), (Rim * 0.8f, Height - 0.065f)), wood, 0.35f);
        Part(table.transform, "Under", Ring(FeltX, FeltZ, (-FeltZ, Height - 0.15f), (-0.12f, Height - 0.15f)), wood, 0.1f);
        Part(table.transform, "Leg", Ring(0.42f, 0.27f, (0.12f, 0), (0.12f, 0.05f), (0.05f, 0.09f), (-0.03f, 0.2f), (-0.03f, 0.5f), (0.05f, Height - 0.14f)), wood, 0.35f);
        return table;
    }

    /// <summary>A stack of chips standing on y = 0.</summary>
    public static GameObject Chips(Transform parent, int count, Color color)
    {
        count = Math.Clamp(count, 1, 20);
        if (!Stacks.TryGetValue(count, out var meshes) || meshes[0] == null) Stacks[count] = meshes = Stack(count);
        var stack = new GameObject("Chips");
        stack.transform.SetParent(parent, false);
        Part(stack.transform, "Colour", meshes[0], color, 0.4f);
        Part(stack.transform, "Marks", meshes[1], new Color(0.92f, 0.9f, 0.85f), 0.4f);
        return stack;
    }

    public static GameObject Button(Transform parent)
    {
        var button = new GameObject("Dealer button");
        button.transform.SetParent(parent, false);
        Part(button.transform, "Disc", Ring(0.03f, 0.03f, (0, 0), (0, 0.006f), (-0.002f, 0.008f)), Color.white, 0.4f);
        Part(button.transform, "Top", Disc(0.0285f, 0.0285f, 0.008f), Color.white, 0.4f);
        return button;
    }

    private static void Part(Transform parent, string name, Mesh mesh, Color color, float shine) => Show(parent, name, mesh, Paint(color, shine));

    /// <summary>Goes around an oval; each point of the outline is (distance out from the oval, height).</summary>
    private static Mesh Ring(float x, float z, params (float Out, float Y)[] outline)
    {
        const int Around = 72;
        var points = new List<Vector3>();
        var corners = new List<int>();
        for (int i = 0; i <= Around; i++)
        {
            float a = Mathf.PI * 2 * i / Around;
            foreach (var (o, y) in outline) points.Add(new Vector3(Mathf.Cos(a) * Mathf.Max(0, x + o), y, Mathf.Sin(a) * Mathf.Max(0, z + o)));
        }
        int n = outline.Length;
        for (int i = 0; i < Around; i++)
            for (int j = 0; j < n - 1; j++)
            {
                int p = i * n + j, q = p + n;
                corners.AddRange(new[] { p, p + 1, q, q, p + 1, q + 1 });
            }
        return Make(points, corners);
    }

    private static Mesh Disc(float x, float z, float y)
    {
        var points = new List<Vector3> { new(0, y, 0) };
        var corners = new List<int>();
        for (int i = 0; i <= 48; i++)
        {
            float a = Mathf.PI * 2 * i / 48;
            points.Add(new Vector3(Mathf.Cos(a) * x, y, Mathf.Sin(a) * z));
            if (i > 0) corners.AddRange(new[] { 0, i + 1, i });
        }
        return Make(points, corners);
    }

    private static Mesh[] Stack(int count)
    {
        const float R = 0.033f, H = 0.0085f;
        const int Around = 24;
        var made = new Mesh[2];
        for (int part = 0; part < 2; part++)
        {
            var points = new List<Vector3>();
            var corners = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int n = points.Count;
                points.AddRange(new[] { a, b, c, d });
                corners.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
            }
            for (int chip = 0; chip < count; chip++)
            {
                float y = chip * H, turn = chip * 0.7f;
                for (int i = 0; i < Around; i++)
                {
                    if (i % 4 == 0 != (part == 1)) continue;
                    float a = Mathf.PI * 2 * i / Around + turn, b = Mathf.PI * 2 * (i + 1) / Around + turn;
                    Vector3 At(float angle, float r, float h) => new(Mathf.Cos(angle) * r, y + h, Mathf.Sin(angle) * r);
                    float edge = H * 0.18f;
                    Quad(At(a, R, edge), At(a, R, H - edge), At(b, R, H - edge), At(b, R, edge));
                    Quad(At(a, R, H - edge), At(a, R * 0.95f, H), At(b, R * 0.95f, H), At(b, R, H - edge));
                    if (chip < count - 1) continue;
                    // the top: an edge with marks, a light ring, and the middle
                    Quad(At(a, R * 0.95f, H), At(a, R * 0.68f, H), At(b, R * 0.68f, H), At(b, R * 0.95f, H));
                }
                if (chip < count - 1) continue;
                for (int i = 0; i < Around; i++)
                {
                    float a = Mathf.PI * 2 * i / Around, b = Mathf.PI * 2 * (i + 1) / Around;
                    Vector3 At(float r, float angle) => new(Mathf.Cos(angle) * r, y + H, Mathf.Sin(angle) * r);
                    if (part == 1) Quad(At(R * 0.68f, a), At(R * 0.6f, a), At(R * 0.6f, b), At(R * 0.68f, b));
                    else Quad(At(R * 0.6f, a), At(0, a), At(0, b), At(R * 0.6f, b));
                }
            }
            made[part] = Make(points, corners);
        }
        return made;
    }

    private static Mesh Make(List<Vector3> points, List<int> corners)
    {
        var mesh = new Mesh { name = "Poker mesh", vertices = points.ToArray(), triangles = corners.ToArray() };
        mesh.uv = points.Select(p => new Vector2(p.x, p.z)).ToArray();
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }
}
