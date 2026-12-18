using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Capabilities;
using CounterStrikeSharp.API.Modules.Utils;
using ShopAPI;

namespace Shop_Pets;

public class PetItem
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Model { get; set; } = "";
    public int Price { get; set; } = 1500;
    public int SellPrice { get; set; } = 750;
    public int Duration { get; set; } = 2592000;
}

public class PetsConfig
{
    public string CategoryName { get; set; } = "Питомцы";
    public List<PetItem> Items { get; set; } = new()
    {
        new PetItem { Key = "pet_c4", Name = "Летающая C4", Model = "models/weapons/w_ied.vmdl", Price = 1500, SellPrice = 750, Duration = 2592000 },
        new PetItem { Key = "pet_flash", Name = "Световая граната", Model = "models/weapons/w_eq_flashbang_dropped.vmdl", Price = 1200, SellPrice = 600, Duration = 2592000 },
        new PetItem { Key = "pet_smoke", Name = "Дымовая граната", Model = "models/weapons/w_eq_smokegrenade_dropped.vmdl", Price = 1200, SellPrice = 600, Duration = 2592000 },
        new PetItem { Key = "pet_he", Name = "Осколочная граната", Model = "models/weapons/w_eq_fraggrenade_dropped.vmdl", Price = 1300, SellPrice = 650, Duration = 2592000 }
    };
}

public class ShopPets : BasePlugin
{
    public override string ModuleName => "[SHOP] Pets";
    public override string ModuleVersion => "1.0.4";
    public override string ModuleAuthor => "NXProject";

    private IShopApi? _shopApi;
    private readonly PluginCapability<IShopApi> _shopCapability = new("shop:core");
    private PetsConfig _config = new();
    private readonly Dictionary<int, string> _equippedPet = new();
    private readonly Dictionary<int, CDynamicProp> _petEntities = new();

    public override void Load(bool hotReload)
    {
        LoadConfig();
        RegisterListener<Listeners.OnServerPrecacheResources>(manifest =>
        {
            foreach (var item in _config.Items)
                if (!string.IsNullOrWhiteSpace(item.Model)) manifest.AddResource(item.Model);
        });

        RegisterEventHandler<EventPlayerSpawn>((@event, info) =>
        {
            var player = @event.Userid;
            if (player != null && player.IsValid && !player.IsBot)
                Server.NextFrame(() => SpawnPet(player));
            return HookResult.Continue;
        });

        RegisterEventHandler<EventPlayerDeath>((@event, info) =>
        {
            var player = @event.Userid;
            if (player != null && player.IsValid) RemovePetEntity(player.Slot);
            return HookResult.Continue;
        });

        RegisterListener<Listeners.OnTick>(OnTick);
        RegisterListener<Listeners.OnClientDisconnect>(slot => { _equippedPet.Remove(slot); RemovePetEntity(slot); });
    }

    public override async void OnAllPluginsLoaded(bool hotReload)
    {
        try
        {
            _shopApi = _shopCapability.Get();
            if (_shopApi == null) return;
            _shopApi.CreateCategory("pets", _config.CategoryName);
            foreach (var item in _config.Items)
            {
                int id = await _shopApi.AddItem(item.Key, item.Name, "pets", item.Price, item.SellPrice, item.Duration);
                _shopApi.SetItemCallbacks(id,
                    (p, iid, cat, un, bp, sp, dur, cnt) => HookResult.Continue,
                    (p, iid, un, sp) => { if (_equippedPet.TryGetValue(p.Slot, out var eq) && eq == un) { _equippedPet.Remove(p.Slot); RemovePetEntity(p.Slot); } return HookResult.Continue; },
                    (p, iid, un, st) => { if (st == 1) { _equippedPet[p.Slot] = un; SpawnPet(p); } else { _equippedPet.Remove(p.Slot); RemovePetEntity(p.Slot); } return HookResult.Continue; }
                );
            }
        }
        catch (Exception ex) { Console.WriteLine($"[Shop_Pets] {ex.Message}"); }
    }

    private void SpawnPet(CCSPlayerController player)
    {
        RemovePetEntity(player.Slot);
        if (!player.IsValid || !player.PawnIsAlive) return;
        if (!_equippedPet.TryGetValue(player.Slot, out var key)) return;
        var item = _config.Items.Find(x => x.Key == key);
        var pawn = player.PlayerPawn.Value;
        if (item == null || pawn == null || !pawn.IsValid || pawn.AbsOrigin == null) return;

        var prop = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic_override");
        if (prop == null) return;
        prop.DispatchSpawn();
        prop.SetModel(item.Model);
        prop.Teleport(new Vector(pawn.AbsOrigin.X, pawn.AbsOrigin.Y, pawn.AbsOrigin.Z + 55f), pawn.AbsRotation ?? new QAngle(0, 0, 0), new Vector(0, 0, 0));
        _petEntities[player.Slot] = prop;
    }

    private void OnTick()
    {
        foreach (var kv in _petEntities)
        {
            var player = Utilities.GetPlayerFromSlot(kv.Key);
            var prop = kv.Value;
            if (player == null || !player.IsValid || !player.PawnIsAlive || prop == null || !prop.IsValid) continue;
            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.AbsOrigin == null) continue;

            var rot = pawn.AbsRotation ?? new QAngle(0, 0, 0);
            float rad = rot.Y * (float)(Math.PI / 180.0);
            float fx = (float)Math.Cos(rad), fy = (float)Math.Sin(rad);
            float bob = (float)Math.Sin(Server.CurrentTime * 3.5f) * 4.0f;
            var target = new Vector(pawn.AbsOrigin.X - fx * 32f + fy * 28f, pawn.AbsOrigin.Y - fy * 32f - fx * 28f, pawn.AbsOrigin.Z + 52f + bob);
            var cur = prop.AbsOrigin;
            if (cur != null)
            {
                float dx = target.X - cur.X, dy = target.Y - cur.Y, dz = target.Z - cur.Z;
                var next = (dx * dx + dy * dy + dz * dz > 40000f) ? target : new Vector(cur.X + dx * 0.18f, cur.Y + dy * 0.18f, cur.Z + dz * 0.18f);
                prop.Teleport(next, new QAngle(0, rot.Y, 0), new Vector(0, 0, 0));
            }
        }
    }

    private void RemovePetEntity(int slot)
    {
        if (_petEntities.TryGetValue(slot, out var prop))
        {
            if (prop != null && prop.IsValid) prop.Remove();
            _petEntities.Remove(slot);
        }
    }

    private void LoadConfig()
    {
        string dir = Path.Combine(Server.GameDirectory, "csgo", "addons", "counterstrikesharp", "configs", "plugins", "Shop_Pets");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "Shop_Pets.json");
        if (File.Exists(path)) { try { var l = JsonSerializer.Deserialize<PetsConfig>(File.ReadAllText(path)); if (l != null) _config = l; } catch { } }
        else File.WriteAllText(path, JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true }));
    }
}
