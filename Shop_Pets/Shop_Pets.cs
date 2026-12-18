using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities.Constants;
using CounterStrikeSharp.API.Modules.Utils;
using ShopAPI;

namespace Shop_Pets;

public class PetItemConfig
{
    public string UniqueName { get; set; } = "";
    public string Name { get; set; } = "";
    public string ModelPath { get; set; } = "";
    public float Scale { get; set; } = 1.0f;
    public float HeightOffset { get; set; } = 15.0f;
    public string IdleAnimation { get; set; } = "";
    public int BuyPrice { get; set; } = 1500;
    public int SellPrice { get; set; } = 750;
    public int Duration { get; set; } = 0;
}

public class ShopPetsConfig
{
    public string CategoryName { get; set; } = "pets";
    public string CategoryDisplay { get; set; } = "Питомцы";
    public List<PetItemConfig> Pets { get; set; } = new()
    {
        new PetItemConfig
        {
            UniqueName = "pet_chicken",
            Name = "Боевая курица",
            ModelPath = "models/chicken/chicken.vmdl",
            Scale = 1.15f,
            HeightOffset = 2.0f,
            IdleAnimation = "idle01",
            BuyPrice = 1000,
            SellPrice = 500,
            Duration = 0
        },
        new PetItemConfig
        {
            UniqueName = "pet_drone",
            Name = "Мини-дрон",
            ModelPath = "models/props_survival/drone/br_drone.vmdl",
            Scale = 0.55f,
            HeightOffset = 58.0f,
            IdleAnimation = "",
            BuyPrice = 2000,
            SellPrice = 1000,
            Duration = 0
        },
        new PetItemConfig
        {
            UniqueName = "pet_c4",
            Name = "Летающая C4",
            ModelPath = "models/weapons/w_ied.vmdl",
            Scale = 1.3f,
            HeightOffset = 55.0f,
            IdleAnimation = "",
            BuyPrice = 1500,
            SellPrice = 750,
            Duration = 0
        }
    };
}

public class ShopPets : BasePlugin
{
    public override string ModuleName => "[SHOP] Pets";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "NX Project";

    private IShopApi? _api;
    private ShopPetsConfig _config = new();
    private readonly PetItemConfig?[] _activePet = new PetItemConfig?[65];
    private readonly CDynamicProp?[] _petEnt = new CDynamicProp?[65];

    public override void Load(bool hotReload)
    {
        LoadConfig();

        RegisterListener<Listeners.OnServerPrecacheResources>(manifest =>
        {
            foreach (var p in _config.Pets)
            {
                if (!string.IsNullOrWhiteSpace(p.ModelPath))
                    manifest.AddResource(p.ModelPath);
            }
        });

        RegisterListener<Listeners.OnTick>(OnTick);
        RegisterListener<Listeners.OnClientDisconnect>(slot =>
        {
            _activePet[slot] = null;
            RemovePet(slot);
        });

        RegisterEventHandler<EventPlayerSpawn>((ev, _) =>
        {
            var player = ev.Userid;
            if (player != null && player.IsValid && !player.IsBot)
            {
                Server.NextFrame(() =>
                {
                    if (player.IsValid && _activePet[player.Slot] != null)
                        SpawnPet(player, _activePet[player.Slot]!);
                });
            }
            return HookResult.Continue;
        });

        RegisterEventHandler<EventPlayerDeath>((ev, _) =>
        {
            var player = ev.Userid;
            if (player != null && player.IsValid)
                RemovePet(player.Slot);
            return HookResult.Continue;
        });
    }

    public override void OnAllPluginsLoaded(bool hotReload)
    {
        _api = IShopApi.Capability.Get();
        if (_api == null) return;

        _api.CreateCategory(_config.CategoryName, _config.CategoryDisplay);

        Task.Run(async () =>
        {
            foreach (var item in _config.Pets)
            {
                int id = await _api.AddItem(item.UniqueName, item.Name, _config.CategoryName, item.BuyPrice, item.SellPrice, item.Duration, -1);
                if (id > 0)
                {
                    Server.NextFrame(() =>
                    {
                        _api.SetItemCallbacks(id,
                            onBuyItem: (player, itemId, cat, uName, buy, sell, dur, cnt) =>
                            {
                                _activePet[player.Slot] = item;
                                SpawnPet(player, item);
                                return HookResult.Continue;
                            },
                            onSellItem: (player, itemId, uName, sell) =>
                            {
                                if (_activePet[player.Slot]?.UniqueName == item.UniqueName)
                                {
                                    _activePet[player.Slot] = null;
                                    RemovePet(player.Slot);
                                }
                                return HookResult.Continue;
                            },
                            onToggleItem: (player, itemId, uName, state) =>
                            {
                                if (state == 1)
                                {
                                    _activePet[player.Slot] = item;
                                    SpawnPet(player, item);
                                }
                                else if (_activePet[player.Slot]?.UniqueName == item.UniqueName)
                                {
                                    _activePet[player.Slot] = null;
                                    RemovePet(player.Slot);
                                }
                                return HookResult.Continue;
                            });
                    });
                }
            }
        });
    }

    private void SpawnPet(CCSPlayerController player, PetItemConfig pet)
    {
        RemovePet(player.Slot);
        if (!player.IsValid || !player.PawnIsAlive || player.PlayerPawn.Value == null) return;

        var pawn = player.PlayerPawn.Value;
        var origin = pawn.AbsOrigin;
        if (origin == null) return;

        var prop = Utilities.CreateEntityByName<CDynamicProp>("prop_dynamic_override");
        if (prop == null) return;

        prop.SetModel(pet.ModelPath);
        prop.Collision.CollisionGroup = (byte)CollisionGroup.COLLISION_GROUP_NONE;
        prop.Collision.SolidType = SolidType_t.SOLID_NONE;
        prop.CBodyComponent!.SceneNode!.GetSkeletonInstance().Scale = pet.Scale;

        prop.Teleport(new Vector(origin.X, origin.Y, origin.Z + pet.HeightOffset), pawn.EyeAngles, new Vector(0, 0, 0));
        prop.DispatchSpawn();

        if (!string.IsNullOrWhiteSpace(pet.IdleAnimation))
            prop.AcceptInput("SetAnimation", value: pet.IdleAnimation);

        _petEnt[player.Slot] = prop;
    }

    private void RemovePet(int slot)
    {
        var ent = _petEnt[slot];
        if (ent != null && ent.IsValid)
            ent.Remove();
        _petEnt[slot] = null;
    }

    private void OnTick()
    {
        foreach (var player in Utilities.GetPlayers())
        {
            if (player == null || !player.IsValid || player.IsBot || !player.PawnIsAlive) continue;
            var petCfg = _activePet[player.Slot];
            var prop = _petEnt[player.Slot];
            if (petCfg == null || prop == null || !prop.IsValid) continue;

            var pawn = player.PlayerPawn.Value;
            if (pawn == null || pawn.AbsOrigin == null || prop.AbsOrigin == null) continue;

            float yawRad = pawn.EyeAngles.Y * (MathF.PI / 180.0f);
            // Позиция сзади-справа от игрока (не мешает прицелу и не толкает при бхопе)
            float targetX = pawn.AbsOrigin.X - MathF.Cos(yawRad) * 32.0f + MathF.Sin(yawRad) * 26.0f;
            float targetY = pawn.AbsOrigin.Y - MathF.Sin(yawRad) * 32.0f - MathF.Cos(yawRad) * 26.0f;
            float targetZ = pawn.AbsOrigin.Z + petCfg.HeightOffset;

            var cur = prop.AbsOrigin;
            float distSq = (targetX - cur.X) * (targetX - cur.X) + (targetY - cur.Y) * (targetY - cur.Y) + (targetZ - cur.Z) * (targetZ - cur.Z);

            if (distSq > 90000f) // если игрок телепортировался (на MG картах) — мгновенно переносим питомца
            {
                prop.Teleport(new Vector(targetX, targetY, targetZ), new QAngle(0, pawn.EyeAngles.Y, 0), new Vector(0, 0, 0));
            }
            else
            {
                float lerp = 0.18f;
                float nx = cur.X + (targetX - cur.X) * lerp;
                float ny = cur.Y + (targetY - cur.Y) * lerp;
                float nz = cur.Z + (targetZ - cur.Z) * lerp;
                prop.Teleport(new Vector(nx, ny, nz), new QAngle(0, pawn.EyeAngles.Y, 0), new Vector(0, 0, 0));
            }
        }
    }

    private void LoadConfig()
    {
        string cfgDir = Path.Combine(Server.GameDirectory, "csgo/addons/counterstrikesharp/configs/plugins/Shop_Pets");
        Directory.CreateDirectory(cfgDir);
        string cfgPath = Path.Combine(cfgDir, "Shop_Pets.json");

        if (!File.Exists(cfgPath))
        {
            var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(cfgPath, json);
        }
        else
        {
            var json = File.ReadAllText(cfgPath);
            _config = JsonSerializer.Deserialize<ShopPetsConfig>(json) ?? new ShopPetsConfig();
        }
    }
}
