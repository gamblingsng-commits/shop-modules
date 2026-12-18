using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using ShopAPI;

namespace Shop_Particles;

public class ParticleItemConfig
{
    public string UniqueName { get; set; } = "";
    public string Name { get; set; } = "";
    public string ParticlePath { get; set; } = "";
    public float HeightOffset { get; set; } = 32.0f; // 5 = под ногами, 32 = центр тела
    public int BuyPrice { get; set; } = 1200;
    public int SellPrice { get; set; } = 600;
    public int Duration { get; set; } = 0;
}

public class ShopParticlesConfig
{
    public string CategoryName { get; set; } = "particles";
    public string CategoryDisplay { get; set; } = "Партиклы и Ауры";
    public List<ParticleItemConfig> Particles { get; set; } = new()
    {
        new ParticleItemConfig
        {
            UniqueName = "aura_sparks",
            Name = "Электрические искры",
            ParticlePath = "particles/ambient_fx/ambient_sparks_core.vpcf",
            HeightOffset = 35.0f,
            BuyPrice = 1000,
            SellPrice = 500,
            Duration = 0
        },
        new ParticleItemConfig
        {
            UniqueName = "aura_fire",
            Name = "Огненная аура",
            ParticlePath = "particles/burning_fx/env_fire_tiny.vpcf",
            HeightOffset = 8.0f,
            BuyPrice = 1500,
            SellPrice = 750,
            Duration = 0
        },
        new ParticleItemConfig
        {
            UniqueName = "aura_confetti",
            Name = "Праздничное конфетти",
            ParticlePath = "particles/ui/confetti_burst.vpcf",
            HeightOffset = 45.0f,
            BuyPrice = 1800,
            SellPrice = 900,
            Duration = 0
        }
    };
}

public class ShopParticles : BasePlugin
{
    public override string ModuleName => "[SHOP] Particles";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "NX Project";

    private IShopApi? _api;
    private ShopParticlesConfig _config = new();
    private readonly ParticleItemConfig?[] _activeParticle = new ParticleItemConfig?[65];
    private readonly CParticleSystem?[] _particleEnt = new CParticleSystem?[65];

    public override void Load(bool hotReload)
    {
        LoadConfig();

        RegisterListener<Listeners.OnServerPrecacheResources>(manifest =>
        {
            foreach (var p in _config.Particles)
            {
                if (!string.IsNullOrWhiteSpace(p.ParticlePath))
                    manifest.AddResource(p.ParticlePath);
            }
        });

        RegisterListener<Listeners.OnClientDisconnect>(slot =>
        {
            _activeParticle[slot] = null;
            RemoveParticle(slot);
        });

        RegisterEventHandler<EventPlayerSpawn>((ev, _) =>
        {
            var player = ev.Userid;
            if (player != null && player.IsValid && !player.IsBot)
            {
                Server.NextFrame(() =>
                {
                    if (player.IsValid && _activeParticle[player.Slot] != null)
                        AttachParticle(player, _activeParticle[player.Slot]!);
                });
            }
            return HookResult.Continue;
        });

        RegisterEventHandler<EventPlayerDeath>((ev, _) =>
        {
            var player = ev.Userid;
            if (player != null && player.IsValid)
                RemoveParticle(player.Slot);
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
            foreach (var item in _config.Particles)
            {
                int id = await _api.AddItem(item.UniqueName, item.Name, _config.CategoryName, item.BuyPrice, item.SellPrice, item.Duration, -1);
                if (id > 0)
                {
                    Server.NextFrame(() =>
                    {
                        _api.SetItemCallbacks(id,
                            onBuyItem: (player, itemId, cat, uName, buy, sell, dur, cnt) =>
                            {
                                _activeParticle[player.Slot] = item;
                                AttachParticle(player, item);
                                return HookResult.Continue;
                            },
                            onSellItem: (player, itemId, uName, sell) =>
                            {
                                if (_activeParticle[player.Slot]?.UniqueName == item.UniqueName)
                                {
                                    _activeParticle[player.Slot] = null;
                                    RemoveParticle(player.Slot);
                                }
                                return HookResult.Continue;
                            },
                            onToggleItem: (player, itemId, uName, state) =>
                            {
                                if (state == 1)
                                {
                                    _activeParticle[player.Slot] = item;
                                    AttachParticle(player, item);
                                }
                                else if (_activeParticle[player.Slot]?.UniqueName == item.UniqueName)
                                {
                                    _activeParticle[player.Slot] = null;
                                    RemoveParticle(player.Slot);
                                }
                                return HookResult.Continue;
                            });
                    });
                }
            }
        });
    }

    private void AttachParticle(CCSPlayerController player, ParticleItemConfig cfg)
    {
        RemoveParticle(player.Slot);
        if (!player.IsValid || !player.PawnIsAlive || player.PlayerPawn.Value == null) return;

        var pawn = player.PlayerPawn.Value;
        var origin = pawn.AbsOrigin;
        if (origin == null) return;

        var ent = Utilities.CreateEntityByName<CParticleSystem>("info_particle_system");
        if (ent == null) return;

        ent.EffectName = cfg.ParticlePath;
        ent.StartActive = true;
        ent.Teleport(new Vector(origin.X, origin.Y, origin.Z + cfg.HeightOffset), new QAngle(0, 0, 0), new Vector(0, 0, 0));
        ent.DispatchSpawn();
        ent.AcceptInput("SetParent", pawn, ent, "!activator");

        _particleEnt[player.Slot] = ent;
    }

    private void RemoveParticle(int slot)
    {
        var ent = _particleEnt[slot];
        if (ent != null && ent.IsValid)
            ent.Remove();
        _particleEnt[slot] = null;
    }

    private void LoadConfig()
    {
        string cfgDir = Path.Combine(Server.GameDirectory, "csgo/addons/counterstrikesharp/configs/plugins/Shop_Particles");
        Directory.CreateDirectory(cfgDir);
        string cfgPath = Path.Combine(cfgDir, "Shop_Particles.json");

        if (!File.Exists(cfgPath))
        {
            var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(cfgPath, json);
        }
        else
        {
            var json = File.ReadAllText(cfgPath);
            _config = JsonSerializer.Deserialize<ShopParticlesConfig>(json) ?? new ShopParticlesConfig();
        }
    }
}
