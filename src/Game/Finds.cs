using System;
using System.Collections.Generic;
using CommonAssets.Scripts.Game;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using Overseer.Config;
using UnityEngine;

namespace Overseer.Game;

public sealed class Find
{
    public Vector3 Position;
    public string Title, Detail;
    public int Price;
    public bool Match, IsCorpse, IsContainer;
    internal int Seen;

    public uint Color => IsCorpse && !Match && Price < Settings.LootMinPrice ? Settings.ColCorpse.Rgba
        : Match ? Settings.ColLootMatch.Rgba
        : Price >= Math.Max(100000, Settings.LootMinPrice * 3) ? Settings.ColLootHigh.Rgba : Settings.ColLoot.Rgba;

    public bool Wanted => Match || Price >= Settings.LootMinPrice;
}

public sealed class Exit { public Vector3 Position; public string Name, State; public bool Open; }

/// <summary>Loot and extraction points, scanned a few objects per frame so there is never a spike.</summary>
public sealed class Finds
{
    private const int LootPerFrame = 24, ContainersPerFrame = 2;

    public readonly List<Find> Items = new();
    public readonly List<Exit> Exits = new();

    private readonly Dictionary<nint, Find> _loose = new();
    private readonly Dictionary<nint, Find> _boxes = new();
    private readonly List<LootableContainer> _containers = new();
    private readonly Dictionary<string, (string Name, int Price)> _templates = new();
    private int _cursor, _boxCursor, _stamp;
    private float _pause, _nextContainers, _nextExits, _nextPublish;
    private string _search = ""; private string[] _terms = Array.Empty<string>();

    public void Reset()
    {
        Items.Clear(); Exits.Clear(); _loose.Clear(); _boxes.Clear(); _containers.Clear();
        _cursor = _boxCursor = 0; _pause = _nextContainers = _nextExits = _nextPublish = 0;
    }

    public void Update(Raid raid, float now)
    {
        if (_search != Settings.LootSearch.Value)
        {
            _search = Settings.LootSearch.Value;
            _terms = _search.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            _cursor = _boxCursor = 0; _pause = 0;
        }
        if (Settings.Loot || Settings.Corpses) ScanLoose(raid, now);
        if (Settings.Containers) ScanContainers(now);
        if ((Settings.Exfils || Settings.Radar) && now >= _nextExits) { _nextExits = now + 1.5f; ScanExits(raid); }
        if (now < _nextPublish) return;
        _nextPublish = now + .5f;
        Items.Clear();
        foreach (var f in _loose.Values)
            if (f.IsCorpse ? Settings.Corpses : Settings.Loot && f.Wanted) Items.Add(f);
        if (Settings.Containers) foreach (var f in _boxes.Values) if (f.Wanted) Items.Add(f);
    }

    private void ScanLoose(Raid raid, float now)
    {
        if (now < _pause) return;
        var loot = raid.World.LootItems;
        var n = loot == null ? 0 : loot.Count;
        if (_cursor == 0) _stamp++;
        for (var k = 0; k < LootPerFrame && _cursor < n; k++, _cursor++)
        {
            var l = loot.GetByIndex(_cursor);
            if (l == null) continue;
            if (!_loose.TryGetValue(l.Pointer, out var f))
            {
                f = new Find { IsCorpse = l.TryCast<Corpse>() != null };
                _loose[l.Pointer] = f;
            }
            Describe(f, l);
            f.Seen = _stamp;
        }
        if (_cursor < n) return;
        _cursor = 0;
        _pause = now + 1.5f;
        foreach (var kv in _loose) if (kv.Value.Seen != _stamp) _gone.Add(kv.Key);
        foreach (var p in _gone) _loose.Remove(p);
        _gone.Clear();
    }

    private readonly List<nint> _gone = new();

    private void Describe(Find f, LootItem l)
    {
        if (f.IsCorpse)
        {
            var corpse = l.TryCast<Corpse>();
            var body = corpse?.TrackableTransform;
            f.Position = body != null ? body.position : l.transform.position;
            Contents(f, l.Item, "Corpse");
            return;
        }
        f.Position = l.transform.position;
        var item = l.Item;
        if (item == null) return;
        var (name, price) = Lookup(item);
        price *= Math.Max(1, item.StackObjectsCount);
        f.Match = Matches(name);
        if (f.Title == name && f.Price == price) return;
        f.Title = name; f.Price = price;
        f.Detail = price > 0 ? $"{price:N0} ₽" : null;
    }

    private void ScanContainers(float now)
    {
        if (_containers.Count == 0)
        {
            if (now < _nextContainers) return;
            _nextContainers = now + 10f;
            foreach (var c in UnityEngine.Object.FindObjectsOfType<LootableContainer>())
                if (c != null) _containers.Add(c);
            return;
        }
        for (var k = 0; k < ContainersPerFrame; k++)
        {
            if (_boxCursor >= _containers.Count) _boxCursor = 0;
            var c = _containers[_boxCursor++];
            if (c == null) continue;
            if (!_boxes.TryGetValue(c.Pointer, out var f))
                _boxes[c.Pointer] = f = new Find { IsContainer = true, Position = c.transform.position };
            Contents(f, c.ItemOwner?.RootItem, "Container");
        }
    }

    /// <summary>Summarises a container or corpse by its most valuable (or searched-for) item.</summary>
    private void Contents(Find f, Item root, string fallback)
    {
        int total = 0, count = 0, best = -1;
        string bestName = null; var match = false;
        if (root != null)
        {
            var it = ItemExtensions.GetAllItems(root).GetEnumerator();
            var step = it.Cast<Il2CppSystem.Collections.IEnumerator>();
            while (step.MoveNext())
            {
                var item = it.Current;
                if (item == null || item.Pointer == root.Pointer) continue;
                var (name, price) = Lookup(item);
                price *= Math.Max(1, item.StackObjectsCount);
                var m = Matches(name);
                total += price; count++;
                if (m && !match || (m == match && price > best)) { best = price; bestName = name; }
                match |= m;
            }
        }
        f.Match = match;
        // A corpse counts everything on it; a container is judged on its best item
        var value = f.IsCorpse ? total : Math.Max(0, best);
        if (f.Title != null && f.Price == value && (f.IsCorpse || f.Title == bestName)) return;
        f.Price = value;
        f.Title = f.IsCorpse ? fallback : bestName ?? fallback;
        f.Detail = count == 0 ? null
            : f.IsCorpse ? $"{(match ? bestName + ", " : "")}{total:N0} ₽"
            : count > 1 ? $"in container, {count} items, {total:N0} ₽" : $"in container, {total:N0} ₽";
    }

    private (string Name, int Price) Lookup(Item item)
    {
        var id = item.StringTemplateId;
        if (_templates.TryGetValue(id, out var v)) return v;
        var name = LocalizationExtensions.LocalizedShortName(item);
        if (string.IsNullOrWhiteSpace(name)) name = item.ShortName ?? "?";
        return _templates[id] = (name, item.Template?.CreditsPrice ?? 0);
    }

    private bool Matches(string name)
    {
        foreach (var t in _terms) if (name.Contains(t, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private void ScanExits(Raid raid)
    {
        Exits.Clear();
        var c = raid.World.ExfiltrationController;
        if (c == null) return;
        if (raid.Me.Side == EPlayerSide.Savage)
        {
            var list = c.ScavExfiltrationPoints;
            for (var i = 0; list != null && i < list.Length; i++)
                if (list[i] != null && list[i].InfiltrationMatch(raid.Me)) Add(list[i]);
        }
        else
        {
            var list = c.EligiblePoints(raid.Me.Profile);
            for (var i = 0; list != null && i < list.Length; i++) if (list[i] != null) Add(list[i]);
        }
        var secret = c.SecretEligiblePoints();
        for (var i = 0; secret != null && i < secret.Length; i++) if (secret[i] != null) Add(secret[i]);
    }

    private void Add(ExfiltrationPoint p)
    {
        var s = p.Status;
        if (s == EExfiltrationStatus.Hidden) return;
        Exits.Add(new Exit
        {
            Position = p.transform.position,
            Name = LocalizationExtensions.Localized(p.Settings?.Name ?? p.name, (string)null),
            Open = s is EExfiltrationStatus.RegularMode or EExfiltrationStatus.Countdown,
            State = s switch
            {
                EExfiltrationStatus.RegularMode => "Open",
                EExfiltrationStatus.Countdown => "Leaving",
                EExfiltrationStatus.UncompleteRequirements => "Has requirements",
                EExfiltrationStatus.AwaitsManualActivation => "Needs activation",
                EExfiltrationStatus.Pending => "Pending",
                _ => "Closed",
            },
        });
    }
}
