using System.Linq;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TexasHoldem;

/// <summary>Turns the casino's empty, closed-off office upstairs into a poker room.</summary>
internal static class Room
{
    // the inside of the office
    private const float West = 8.7f, East = 14.3f, South = 85.2f, North = 90.9f, Floor = 4.2f, Ceiling = 7.1f;
    private const float DoorWest = 12.93f, DoorEast = 14.02f, DoorTop = 6.31f;
    private const float PanelTop = 4.98f, WindowSouth = 86.4f, WindowNorth = 89.6f, WindowTop = 6.36f;

    public static void Build(Transform parent, Sprite[] faces)
    {
        var room = new GameObject("Poker room").transform;
        room.SetParent(parent, true);
        room.position = Vector3.zero;
        room.rotation = Quaternion.identity;
        Open(room);

        Material carpet = Shapes.Named("retro carpet mat"), wood = Shapes.Named("mansion_brownwood_mat"), gold = Shapes.Named("dullgold_mat");
        var wall = Shapes.Paint(new Color(0.09f, 0.16f, 0.13f), 0.05f);
        Shapes.Box(room, "Carpet", new Vector3(West, Floor, South), new Vector3(East + 0.05f, Floor + 0.012f, North + 0.05f), carpet, 0.08f);

        void Wall(string name, Vector3 low, Vector3 high, Vector3 into)
        {
            // wood up to the window sill, a gold rail, and paint above it
            var deep = into * 0.03f;
            Vector3 a = low, b = high + deep;
            Shapes.Box(room, name + " panel", a, new Vector3(b.x, PanelTop, b.z), wood, 0.7f);
            Shapes.Box(room, name + " rail", new Vector3(a.x, PanelTop, a.z), new Vector3(b.x, PanelTop + 0.035f, b.z) + into * 0.015f, gold);
            Shapes.Box(room, name + " skirting", a, new Vector3(b.x, Floor + 0.1f, b.z) + into * 0.012f, wood, 0.7f);
        }
        void Painted(string name, Vector3 low, Vector3 high) => Shapes.Box(room, name + " paint", low, high, wall);

        Wall("West", new(West, Floor, South), new(West, Ceiling, North), Vector3.right);
        Painted("West", new(West, PanelTop, South), new(West + 0.015f, Ceiling, North));
        Wall("South", new(West, Floor, South), new(East, Ceiling, South), Vector3.forward);
        Painted("South", new(West, PanelTop, South), new(East, Ceiling, South + 0.015f));
        Wall("North", new(West, Floor, North), new(DoorWest - 0.03f, Ceiling, North), Vector3.back);
        Painted("North", new(West, PanelTop, North), new(DoorWest - 0.03f, Ceiling, North - 0.015f));
        Painted("Over the door", new(DoorWest - 0.03f, DoorTop + 0.03f, North), new(East, Ceiling, North - 0.015f));
        Wall("East", new(East, Floor, South), new(East, Ceiling, North), Vector3.left);
        Painted("East 1", new(East, PanelTop, South), new(East - 0.015f, Ceiling, WindowSouth));
        Painted("East 2", new(East, PanelTop, WindowNorth), new(East - 0.015f, Ceiling, North));
        Painted("East 3", new(East, WindowTop, WindowSouth), new(East - 0.015f, Ceiling, WindowNorth));

        Lamp(room, new Vector3(TableScene.Place.x, Floor + 2.12f, TableScene.Place.z), gold);
        Sofa(room);
        Bar(room, wood, gold);
        for (int i = 0; i < 4; i++) Picture(room, new Vector3(10.1f + i * 0.75f, 5.75f, South + 0.02f), faces[48 + i], gold);

        var bright = new Color(1, 0.8f, 0.35f);
        Sign(room, "POKER ROOM", new Vector3(13.35f, 6.54f, 91.03f), Vector3.back, 1.5f, bright);
        Shine(room, "Over the door", LightType.Point, new Vector3(13.48f, 6.75f, 91.6f), 0.8f, 3.5f);
        Sign(room, "POKER ROOM UPSTAIRS", new Vector3(14.76f, 4.03f, 94), Vector3.left, 2.1f, new Color(0.12f, 0.05f, 0.03f));
    }

    /// <summary>The office is one solid block behind a dummy door. This takes both away and puts real walls back.</summary>
    private static void Open(Transform room)
    {
        var block = Resources.FindObjectsOfTypeAll<BoxCollider>().FirstOrDefault(c => c.name == "OfficeWalls" && c.bounds.Contains(new Vector3(11.6f, 5.3f, 88)));
        var door = Resources.FindObjectsOfTypeAll<BoxCollider>().FirstOrDefault(c => c.name == "mansion door" && Vector3.Distance(c.transform.position, new Vector3(13.48f, 5.25f, North)) < 1);
        if (block == null || door == null) MelonLogger.Warning("The office upstairs in the casino isn't what it used to be, so the poker room may be hard to get into.");
        int layer = block != null ? block.gameObject.layer : 0;
        if (block != null) block.enabled = false;
        if (door != null) door.gameObject.SetActive(false);

        void Solid(string name, Vector3 low, Vector3 high)
        {
            var wall = new GameObject(name) { layer = layer };
            wall.transform.SetParent(room, false);
            var box = wall.AddComponent<BoxCollider>();
            box.center = (low + high) / 2;
            box.size = high - low;
        }
        Solid("North wall", new(8.6f, 3.9f, North), new(DoorWest, Ceiling, 91));
        Solid("North wall by the window", new(DoorEast, 3.9f, North), new(14.5f, Ceiling, 91));
        Solid("Over the door", new(DoorWest, DoorTop, North), new(DoorEast, Ceiling, 91));
        Solid("East wall", new(East, 3.9f, 85), new(14.5f, Ceiling, 91));
        Solid("Sofa", new(West, Floor, 86.9f), new(9.5f, Floor + 0.75f, 89.1f));
        Solid("Bar", new(12.6f, Floor, South), new(14.1f, Floor + 0.95f, 85.65f));
        Physics.SyncTransforms();
    }

    private static void Lamp(Transform room, Vector3 at, Material gold)
    {
        var lamp = new GameObject("Lamp").transform;
        lamp.SetParent(room, false);
        lamp.localPosition = at;
        Shapes.Round(lamp, "Shade", gold, (0.3f, 0), (0.29f, 0.03f), (0.2f, 0.13f), (0.05f, 0.18f), (0.035f, 0.24f), (0.006f, 0.25f), (0.006f, Ceiling - at.y));
        Shapes.Round(lamp, "Inside", Shapes.Paint(new Color(1, 0.9f, 0.7f), 0.1f), (0.045f, 0.165f), (0.19f, 0.12f), (0.285f, 0.025f), (0.298f, 0.002f));
        Shapes.Round(lamp, "Bulb", Shapes.Named("warmbulb_on_mat"), (0.001f, 0.03f), (0.035f, 0.045f), (0.05f, 0.08f), (0.035f, 0.115f), (0.015f, 0.15f));

        var spot = Shine(lamp, "Over the table", LightType.Spot, new Vector3(0, 0.05f, 0), 2.6f, 5);
        spot.spotAngle = 140;
        spot.innerSpotAngle = 70;
        _around = Shine(lamp, "Around the room", LightType.Point, new Vector3(0, -0.15f, 0), 1.7f, 9);
    }

    private static Light? _around;

    /// <summary>On a poker night there's only light on the table.</summary>
    public static void Dim(bool night)
    {
        if (_around != null) _around.intensity = night ? 0.45f : 1.7f;
    }

    private static Light Shine(Transform parent, string name, LightType type, Vector3 place, float strength, float range)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = place;
        go.transform.localRotation = Quaternion.LookRotation(Vector3.down);
        var light = go.AddComponent<Light>();
        light.type = type;
        light.intensity = strength;
        light.range = range;
        light.color = new Color(1, 0.84f, 0.64f);
        light.shadows = LightShadows.None;
        light.renderingLayerMask = (int)Shapes.Indoors;
        light.GetUniversalAdditionalLightData().renderingLayers = Shapes.Indoors;
        return light;
    }

    private static void Sofa(Transform room)
    {
        Material red = Shapes.Named("carpet red mat"), wood = Shapes.Named("wood_mediumbrown");
        Vector3 at = new(West + 0.03f, Floor, 86.9f);
        void Block(string name, float x1, float y1, float z1, float x2, float y2, float z2, Material m) => Shapes.Box(room, name, at + new Vector3(x1, y1, z1), at + new Vector3(x2, y2, z2), m, 1.5f);
        Block("Sofa legs", 0.08f, 0, 0.1f, 0.7f, 0.12f, 2.1f, wood);
        Block("Sofa base", 0.02f, 0.12f, 0, 0.78f, 0.3f, 2.2f, red);
        Block("Sofa seat 1", 0.2f, 0.3f, 0.19f, 0.8f, 0.45f, 1.09f, red);
        Block("Sofa seat 2", 0.2f, 0.3f, 1.11f, 0.8f, 0.45f, 2.01f, red);
        Block("Sofa back", 0.02f, 0.3f, 0, 0.22f, 0.85f, 2.2f, red);
        Block("Sofa arm 1", 0.02f, 0.3f, 0, 0.78f, 0.6f, 0.18f, red);
        Block("Sofa arm 2", 0.02f, 0.3f, 2.02f, 0.78f, 0.6f, 2.2f, red);
    }

    public static readonly Vector3 BarPlace = new(13.3f, Floor + 1.1f, 85.4f), DoorPlace = new(13.5f, Floor + 1.3f, 91);

    private static void Bar(Transform room, Material wood, Material gold)
    {
        Shapes.Box(room, "Bar", new(12.65f, Floor, South + 0.03f), new(14.05f, Floor + 0.9f, 85.6f), wood, 0.7f);
        Shapes.Box(room, "Bar top", new(12.6f, Floor + 0.9f, South + 0.03f), new(14.1f, Floor + 0.94f, 85.65f), Shapes.Named("light grey marble mat"), 0.7f);
        Shapes.Box(room, "Bar line", new(12.65f, Floor + 0.82f, 85.6f), new(14.05f, Floor + 0.835f, 85.61f), gold);
        Color[] glass = { new(0.1f, 0.25f, 0.1f), new(0.35f, 0.16f, 0.04f), new(0.45f, 0.3f, 0.08f), new(0.12f, 0.2f, 0.3f), new(0.3f, 0.05f, 0.05f) };
        for (int i = 0; i < 9; i++)
        {
            float tall = 0.24f + i * 7 % 4 * 0.025f, wide = 0.034f + i * 5 % 3 * 0.005f;
            var bottle = new GameObject("Bottle").transform;
            bottle.SetParent(room, false);
            bottle.localPosition = new Vector3(12.85f + i * 0.105f, Floor + 0.94f, 85.36f + i % 2 * 0.07f);
            Shapes.Round(bottle, "Glass", Shapes.Paint(glass[i % glass.Length], 0.8f), (0, 0.001f), (wide, 0.001f), (wide, tall * 0.6f), (0.013f, tall * 0.75f), (0.013f, tall), (0, tall));
            Shapes.Round(bottle, "Label", Shapes.Paint(new Color(0.85f, 0.8f, 0.68f), 0.1f), (wide + 0.001f, tall * 0.18f), (wide + 0.001f, tall * 0.45f));
        }
    }

    private static void Picture(Transform room, Vector3 at, Sprite card, Material gold)
    {
        const float Tall = 0.62f;
        float wide = Tall * card.bounds.size.x / card.bounds.size.y;
        Vector3 half = new(wide / 2 + 0.05f, Tall / 2 + 0.05f, 0);
        Shapes.Box(room, "Frame", at - half, at + half + Vector3.forward * 0.02f, gold);
        Shapes.Box(room, "Mount", at - half + new Vector3(0.018f, 0.018f, 0.01f), at + half + new Vector3(-0.018f, -0.018f, 0.022f), Shapes.Paint(new Color(0.03f, 0.03f, 0.03f), 0.1f));
        var picture = new GameObject("Picture").AddComponent<SpriteRenderer>();
        picture.transform.SetParent(room, false);
        picture.transform.localPosition = at + Vector3.forward * 0.026f;
        picture.transform.localRotation = Quaternion.LookRotation(Vector3.back);
        picture.transform.localScale = Vector3.one * (Tall / card.bounds.size.y);
        picture.sprite = card;
        picture.sharedMaterial = TableScene.CardPaint;
        picture.renderingLayerMask = Shapes.Indoors;
    }

    private static void Sign(Transform room, string text, Vector3 at, Vector3 reading, float size, Color color)
    {
        var words = new GameObject(text).AddComponent<TextMeshPro>();
        words.transform.SetParent(room, false);
        words.transform.localPosition = at;
        words.transform.localRotation = Quaternion.LookRotation(reading);
        words.font = PokerScreen.Font;
        words.text = text;
        words.fontSize = size;
        words.color = color;
        words.fontStyle = FontStyles.Bold;
        words.characterSpacing = 6;
        words.alignment = TextAlignmentOptions.Center;
        words.rectTransform.sizeDelta = new Vector2(5, 0.4f);
    }
}
