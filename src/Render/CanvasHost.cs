using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using ColorList = Il2CppSystem.Collections.Generic.List<UnityEngine.Color32>;
using UvList = Il2CppSystem.Collections.Generic.List<UnityEngine.Vector2>;
using VertexList = Il2CppSystem.Collections.Generic.List<UnityEngine.Vector3>;

namespace Overseer.Render;

/// <summary>
/// Owns the canvas, the mesh and the atlas texture. The draw list writes directly into the memory
/// behind the lists handed to Unity, so a frame costs four copies and one draw call.
/// </summary>
public sealed unsafe class CanvasHost
{
    private const int Vertices = DrawList.MaxQuads * 4;

    public readonly DrawList List;
    private readonly GlyphAtlas _atlas;
    private readonly GameObject _root, _blocker;
    private readonly CanvasRenderer _renderer;
    private readonly Mesh _mesh;
    private readonly Texture2D _texture;
    private readonly VertexList _pos;
    private readonly ColorList _col;
    private readonly UvList _uv;
    private readonly Il2CppStructArray<int> _tri;
    private readonly Il2CppStructArray<Color32> _pixels;
    private int _lastQuads;

    public bool Alive => _root != null && _renderer != null;

    public CanvasHost()
    {
        _pixels = new Il2CppStructArray<Color32>(GlyphAtlas.Size * GlyphAtlas.Size);
        _atlas = new GlyphAtlas((uint*)Data(_pixels.Pointer));
        _texture = new Texture2D(GlyphAtlas.Size, GlyphAtlas.Size, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
        };

        _pos = new VertexList(Vertices); _col = new ColorList(Vertices); _uv = new UvList(Vertices);
        _pos._size = _col._size = _uv._size = Vertices;
        List = new DrawList((P3*)Data(_pos._items.Pointer), (uint*)Data(_col._items.Pointer), (P2*)Data(_uv._items.Pointer), _atlas);

        _tri = new Il2CppStructArray<int>(DrawList.MaxQuads * 6);
        var t = (int*)Data(_tri.Pointer);
        for (var q = 0; q < DrawList.MaxQuads; q++)
        {
            int v = q * 4, i = q * 6;
            t[i] = v; t[i + 1] = v + 1; t[i + 2] = v + 2; t[i + 3] = v; t[i + 4] = v + 2; t[i + 5] = v + 3;
        }

        _mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
        _mesh.MarkDynamic();

        _root = new GameObject("Overseer.Canvas") { hideFlags = HideFlags.HideAndDontSave };
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;

        // Invisible full-screen image that swallows clicks meant for our menu
        _blocker = Child("Blocker");
        var image = _blocker.AddComponent<Image>();
        image.color = new Color(0, 0, 0, 0);
        var rect = _blocker.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.sizeDelta = Vector2.zero;
        _root.AddComponent<GraphicRaycaster>();
        _blocker.SetActive(false);

        _renderer = Child("Mesh").AddComponent<CanvasRenderer>();
        _renderer.materialCount = 1;
        _renderer.SetMaterial(Canvas.GetDefaultCanvasMaterial(), 0);
        _renderer.SetTexture(_texture);
    }

    /// <summary>First element of an il2cpp array: object header, bounds and length come first. The il2cpp GC does not move objects.</summary>
    private static nint Data(nint array) => array + 4 * sizeof(nint);

    private GameObject Child(string name)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        var rect = go.AddComponent<RectTransform>();
        rect.SetParent(_root.transform, false);
        // Local origin at the bottom left of the screen, one unit per pixel
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        rect.anchoredPosition = Vector2.zero;
        return go;
    }

    public void BlockClicks(bool on) { if (_blocker.activeSelf != on) _blocker.SetActive(on); }

    public DrawList Begin()
    {
        _atlas.RebuildIfFull();
        List.Begin(Screen.width, Screen.height);
        return List;
    }

    public void Submit()
    {
        var q = List.Quads;
        if (q == 0)
        {
            if (_lastQuads != 0) _renderer.Clear();
            _lastQuads = 0;
            return;
        }
        if (_atlas.Dirty)
        {
            _atlas.Dirty = false;
            _texture.SetPixels32(_pixels);
            _texture.Apply(false, false);
        }
        if (_lastQuads == 0)
        {
            _renderer.materialCount = 1;
            _renderer.SetMaterial(Canvas.GetDefaultCanvasMaterial(), 0);
            _renderer.SetTexture(_texture);
        }
        _mesh.Clear(true);
        _mesh.SetVertices(_pos, 0, q * 4);
        _mesh.SetColors(_col, 0, q * 4);
        _mesh.SetUVs(0, _uv, 0, q * 4);
        _mesh.SetTriangles(_tri, 0, q * 6, 0, false, 0);
        _renderer.SetMesh(_mesh);
        _lastQuads = q;
    }
}
