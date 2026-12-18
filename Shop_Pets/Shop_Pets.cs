using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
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
    public float Scale { get; set; } = 1.0f;
}

public class PetsConfig
{
    public string CategoryName { get; set; } = "Питомцы";
    public List<PetItem> Items { get; set; } = new()
    {
        new PetItem { Key = "pet_c4", Name = "Летающая C4", Model = "models/weapons/w_ied.vmdl", Price = 1500, SellPrice = 750, Duration = 2592000, Scale = 1.2f },
        new PetItem { Key = "pet_flash", Name = "Световая граната", Model = "models/weapons/w_eq_flashbang_dropped.vmdl", Price = 1200, SellPrice = 600, Duration = 2592000, Scale = 1.4f },
        new PetItem { Key = "pet_smoke", Name = "Дымовая граната", Model = "models/weapons/w_eq_smokegrenade_dropped.vmdl", Price = 1200, SellPrice = 600, Duration = 2592000, Scale = 1.4f },
        new PetItem { Key = "pet_he", Name = "Осколочная граната", Model = "models/weapons/w_eq_fraggrenade_dropped.vmdl", Price = 1300, SellPrice = 650, Duration = 2592000, Scale = 1.4f }
    };
}

public class ShopPets : BasePlugin
{
    public override string ModuleName => "[SHOP] Pets";
    public override string ModuleVersion => "1.0.2";
    public override string ModuleAuthor => "NXProject";

    private IShopApi? _shopApi;
    private readonly PluginCapability<IShopApi> _shopCapability = new("shop:core");
    private PetsConfig _config = new();
    private readonly Dictionary<int, string> _equippedPet = new();
    private readonly Dictionary<int, CDynamicProp> _petEntities = new();
    private readonly Dictionary<int, PetItem> _itemById = new();

    public override void Load(bool hotReload)
    {
        LoadConfig();
        RegisterListener<Listeners.OnServerPrecacheResources>(manifest =>
        {
            foreach (var item in _config.Items)
            {
                if (!string.IsNullOrWhiteSpace(item.Model))
                    manifest.AddResource(item.Model);
            }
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
            if (player != null && player.IsValid)
                RemovePetEntity(player.Slot);
            return HookResult.Continue;
        });

        RegisterListener<Listeners.OnTick>(OnTick);
        RegisterListener<Listeners.OnClientDisconnect>(slot =>
        {
            _equippedPet.Remove(slot);
            RemovePetEntity(slot);
        });
    }

    public override void OnAllPluginsLoaded(bool hotReload)
    {
        try
        {
            _shopApi = _shopCapability.Get();
            if (_shopApi == null) return;

            _shopApi.CreateCategory("pets", _config.CategoryName);
            foreach (var item in _config.Items)
            {
                int id = _shopApi.AddItem(item.Key, item.Name, "pets", item.Price, item.SellPrice, item.Duration);
                _itemById[id] = item;
                _shopApi.SetItemCallbacks(id, OnClientBuy, OnClientSell, OnClientToggle);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Shop_Pets] API Error: {ex.Message}");
        }
    }

    private HookResult OnClientBuy(CCSPlayerController player, int itemId, string categoryName, string uniqueName, int buyPrice, int sellPrice, int duration, int count)
        => HookResult.Continue;

    private HookResult OnClientSell(CCSPlayerController player, int itemId, string categoryName, string uniqueName, int sellPrice)
    {
        if (_equippedPet.TryGetValue(player.Slot, out var eq) && eq == uniqueName)
        {
            _equippedPet.Remove(player.Slot);
            RemovePetEntity(player.Slot);
        }
        return HookResult.Continue;
    }

    private HookResult OnClientToggle(CCSPlayerController player, int itemId, string uniqueName, int state)
    {
        if (state == 1)
        {
            _equippedPet[player.Slot] = uniqueName;
            SpawnPet(player);
        }
        else
        {
            _equippedPet.Remove(player.Slot);
            RemovePetEntity(player.Slot);
        }
        return HookResult.Continue;
    }

    private void SpawnPet(CCSPlayerController player)
    {
        RemovePetEntity(player.Slot);
        if (!player.IsValid || !player.PawnIsAlive) return;
        if (!_equippedPet.TryGetValue(player.Slot, out var key)) return;

        var item = _config.Items.Find(x => x.Key == key);
        if (item == null || string.IsNullOrWhiteSpace(item.Model)) return;

        var pawn = player.PlayerPawn.Value;
        if (pawn == null || !pawn.IsValid || pawn.AbsOrigin == null) return;

        var prop = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic_override");
        if (prop == null) return;

        prop.DispatchSpawn();
        prop.SetModel(item.Model);
        prop.Collision.CollisionGroup = 0;

        var pos = new Vector(pawn.AbsOrigin.X, pawn.AbsOrigin.Y, pawn.AbsOrigin.Z + 55f);
        prop.Teleport(pos, pawn.AbsRotation ?? new QAngle(0, 0, 0), new Vector(0, 0, 0));
        _petEntities[player.Slot] = prop;
    }

    private void OnTick()
    {
        foreach (var kv in _petEntities)
        {
            var player = Utilities.GetPlayerFromSlot(kv.Key);
            var prop = kv.Value;
            if (player == null || !player.IsValid || !player.PawnIsAlive || prop == null || !prop.IsValid)
                continue;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null || !pawn.IsValid || pawn.AbsOrigin == null) continue;

            var rot = pawn.AbsRotation ?? new QAngle(0, 0, 0);
            float yawRad = rot.Y * (float)(Math.PI / 180.0);
            float forwardX = (float)Math.Cos(yawRad);
            float forwardY = (float)Math.Sin(yawRad);
            float rightX = forwardY;
            float rightY = -forwardX;

            float bobbing = (float)Math.Sin(Server.CurrentTime * 3.5f) * 4.0f;
            var targetPos = new Vector(
                pawn.AbsOrigin.X - forwardX * 32f + rightX * 28f,
                pawn.AbsOrigin.Y - forwardY * 32f + rightY * 28f,
                pawn.AbsOrigin.Z + 52f + bobbing
            );

            var currentPos = prop.AbsOrigin;
            if (currentPos != null)
            {
                float dx = targetPos.X - currentPos.X;
                float dy = targetPos.Y - currentPos.Y;
                float dz = targetPos.Z - currentPos.Z;
                if (dx * dx + dy * dy + dz * dz > 40000f)
                {
                    prop.Teleport(targetPos, new QAngle(0, rot.Y, 0), new Vector(0, 0, 0));
                }
                else
                {
                    var smoothPos = new Vector(
                        currentPos.X + dx * 0.18f,
                        currentPos.Y + dy * 0.18f,
                        currentPos.Z + dz * 0.18f
                    );
                    prop.Teleport(smoothPos, new QAngle(0, rot.Y, 0), new Vector(0, 0, 0));
                }
            }
        }
    }

    private void RemovePetEntity(int slot)
    {
        if (_petEntities.TryGetValue(slot, out var prop))
        {
            if (prop != null && prop.IsValid)
                prop.Remove();
            _petEntities.Remove(slot);
        }
    }

    private void LoadConfig()
    {
        string dir = Path.Combine(Server.GameDirectory, "csgo", "addons", "counterstrikesharp", "configs", "plugins", "Shop_Pets");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "Shop_Pets.json");
        if (File.Exists(path))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<PetsConfig>(File.ReadAllText(path));
                if (loaded != null) _config = loaded;
            }
            catch { }
        }
        else
        {
            File.WriteAllText(path, JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
    }
}
