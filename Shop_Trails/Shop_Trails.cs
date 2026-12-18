using System.Drawing;
using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using ShopAPI;

namespace Shop_Trails;

public class TrailItemConfig
{
    public string UniqueName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Type { get; set; } = "beam"; // "beam" или "particle"
    public string Color { get; set; } = "255,0,0"; // R,G,B для beam
    public float Width { get; set; } = 3.0f;
    public float LifeTime { get; set; } = 1.2f;
    public string ParticlePath { get; set; } = ""; // путь к .vpcf для particle
    public int BuyPrice { get; set; } = 500;
    public int SellPrice { get; set; } = 250;
    public int Duration { get; set; } = 86400; // 0 = навсегда
}

public class ShopTrailsConfig
{
    public string CategoryName { get; set; } = "trails";
    public string CategoryDisplay { get; set; } = "Трейлы";
    public List<TrailItemConfig> Trails { get; set; } = new()
    {
        new TrailItemConfig { UniqueName = "trail_red", Name = "Красный неон", Type = "beam", Color = "255,40,40", Width = 3.5f, LifeTime = 1.2f, BuyPrice = 500, SellPrice = 250, Duration = 0 },
        new TrailItemConfig { UniqueName = "trail_cyan", Name = "Голубой неон", Type = "beam", Color = "0,220,255", Width = 3.5f, LifeTime = 1.2f, BuyPrice = 500, SellPrice = 250, Duration = 0 },
        new TrailItemConfig { UniqueName = "trail_lime", Name = "Кислотно-зелёный", Type = "beam", Color = "50,255,50", Width = 3.5f, LifeTime = 1.2f, BuyPrice = 600, SellPrice = 300, Duration = 0 },
        new TrailItemConfig { UniqueName = "trail_purple", Name = "Фиолетовый неон", Type = "beam", Color = "180,0,255", Width = 3.5f, LifeTime = 1.2f, BuyPrice = 750, SellPrice = 350, Duration = 0 },
        new TrailItemConfig { UniqueName = "trail_gold", Name = "Золотой шлейф", Type = "beam", Color = "255,200,0", Width = 4.0f, LifeTime = 1.4f, BuyPrice = 1000, SellPrice = 500, Duration = 0 },
        new TrailItemConfig { UniqueName = "trail_white", Name = "Белый след", Type = "beam", Color = "255,255,255", Width = 3.0f, LifeTime = 1.1f, BuyPrice = 400, SellPrice = 200, Duration = 0 }
    };
}

public class ShopTrails : BasePlugin
{
    public override string ModuleName => "[SHOP] Trails";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "NX Project";

    private IShopApi? _api;
    private ShopTrailsConfig _config = new();
    private readonly Dictionary<int, TrailItemConfig> _itemsById = new();
    private readonly TrailItemConfig?[] _activeTrail = new TrailItemConfig?[65];
    private readonly Vector?[] _lastPos = new Vector?[65];
    private readonly CParticleSystem?[] _particleEnt = new CParticleSystem?[65];
    private int _tickCounter = 0;

    public override void Load(bool hotReload)
    {
        LoadConfig();

        RegisterListener<Listeners.OnServerPrecacheResources>(manifest =>
        {
            foreach (var t in _config.Trails)
            {
                if (t.Type == "particle" && !string.IsNullOrWhiteSpace(t.ParticlePath))
                    manifest.AddResource(t.ParticlePath);
            }
        });

        RegisterListener<Listeners.OnTick>(OnTick);
        RegisterListener<Listeners.OnClientDisconnect>(slot =>
        {
            _activeTrail[slot] = null;
            _lastPos[slot] = null;
            RemoveParticle(slot);
        });

        RegisterEventHandler<EventPlayerSpawn>((ev, _) =>
        {
            var player = ev.Userid;
            if (player != null && player.IsValid && !player.IsBot)
            {
                _lastPos[player.Slot] = null;
                Server.NextFrame(() =>
                {
                    if (player.IsValid && _activeTrail[player.Slot] != null)
                        ApplyTrail(player, _activeTrail[player.Slot]!);
                });
            }
            return HookResult.Continue;
        });

        RegisterEventHandler<EventPlayerDeath>((ev, _) =>
        {
            var player = ev.Userid;
            if (player != null && player.IsValid)
            {
                _lastPos[player.Slot] = null;
                RemoveParticle(player.Slot);
            }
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
            foreach (var item in _config.Trails)
            {
                int id = await _api.AddItem(item.UniqueName, item.Name, _config.CategoryName, item.BuyPrice, item.SellPrice, item.Duration, -1);
                if (id > 0)
                {
                    _itemsById[id] = item;
                    Server.NextFrame(() =>
                    {
                        _api.SetItemCallbacks(id,
                            onBuyItem: (player, itemId, cat, uName, buy, sell, dur, cnt) =>
                            {
                                _activeTrail[player.Slot] = item;
                                ApplyTrail(player, item);
                                return HookResult.Continue;
                            },
                            onSellItem: (player, itemId, uName, sell) =>
                            {
                                if (_activeTrail[player.Slot]?.UniqueName == item.UniqueName)
                                {
                                    _activeTrail[player.Slot] = null;
                                    RemoveParticle(player.Slot);
                                }
                                return HookResult.Continue;
                            },
                            onToggleItem: (player, itemId, uName, state) =>
                            {
                                if (state == 1)
                                {
                                    _activeTrail[player.Slot] = item;
                                    ApplyTrail(player, item);
                                }
                                else
                                {
                                    if (_activeTrail[player.Slot]?.UniqueName == item.UniqueName)
                                    {
                                        _activeTrail[player.Slot] = null;
                                        RemoveParticle(player.Slot);
                                    }
                                }
                                return HookResult.Continue;
                            });
                    });
                }
            }
        });
    }

    private void ApplyTrail(CCSPlayerController player, TrailItemConfig trail)
    {
        RemoveParticle(player.Slot);
        _lastPos[player.Slot] = null;

        if (!player.IsValid || !player.PawnIsAlive || player.PlayerPawn.Value == null) return;

        if (trail.Type == "particle" && !string.IsNullOrWhiteSpace(trail.ParticlePath))
        {
            var pawn = player.PlayerPawn.Value;
            var origin = pawn.AbsOrigin;
            if (origin == null) return;

            var particle = Utilities.CreateEntityByName<CParticleSystem>("info_particle_system");
            if (particle != null)
            {
                particle.EffectName = trail.ParticlePath;
                particle.StartActive = true;
                particle.Teleport(new Vector(origin.X, origin.Y, origin.Z + 10f), new QAngle(0, 0, 0), new Vector(0, 0, 0));
                particle.DispatchSpawn();
                particle.AcceptInput("SetParent", pawn, particle, "!activator");
                _particleEnt[player.Slot] = particle;
            }
        }
    }

    private void RemoveParticle(int slot)
    {
        var ent = _particleEnt[slot];
        if (ent != null && ent.IsValid)
            ent.Remove();
        _particleEnt[slot] = null;
    }

    private void OnTick()
    {
        _tickCounter++;
        if (_tickCounter % 3 != 0) return; // каждые 3 тика для плавности и низкой нагрузки

        foreach (var player in Utilities.GetPlayers())
        {
            if (player == null || !player.IsValid || player.IsBot || !player.PawnIsAlive) continue;
            var trail = _activeTrail[player.Slot];
            if (trail == null || trail.Type != "beam") continue;

            var origin = player.PlayerPawn.Value?.AbsOrigin;
            if (origin == null) continue;

            var currentPos = new Vector(origin.X, origin.Y, origin.Z + 8f);
            var prev = _lastPos[player.Slot];

            if (prev != null)
            {
                float dist = (currentPos - prev).Length();
                if (dist > 4.0f && dist < 250.0f)
                {
                    SpawnBeam(prev, currentPos, ParseColor(trail.Color), trail.Width, trail.LifeTime);
                }
            }
            _lastPos[player.Slot] = currentPos;
        }
    }

    private void SpawnBeam(Vector start, Vector end, Color color, float width, float lifeTime)
    {
        var beam = Utilities.CreateEntityByName<CBeam>("beam");
        if (beam == null) return;

        beam.Render = color;
        beam.Width = width;
        beam.EndWidth = 0.5f;
        beam.Teleport(start, new QAngle(0, 0, 0), new Vector(0, 0, 0));
        beam.EndPos.X = end.X;
        beam.EndPos.Y = end.Y;
        beam.EndPos.Z = end.Z;
        beam.DispatchSpawn();

        AddTimer(lifeTime, () =>
        {
            if (beam != null && beam.IsValid)
                beam.Remove();
        });
    }

    private Color ParseColor(string rgb)
    {
        var parts = rgb.Split(',');
        if (parts.Length >= 3 &&
            int.TryParse(parts[0].Trim(), out int r) &&
            int.TryParse(parts[1].Trim(), out int g) &&
            int.TryParse(parts[2].Trim(), out int b))
        {
            return Color.FromArgb(255, Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
        }
        return Color.Red;
    }

    private void LoadConfig()
    {
        string cfgDir = Path.Combine(Server.GameDirectory, "csgo/addons/counterstrikesharp/configs/plugins/Shop_Trails");
        Directory.CreateDirectory(cfgDir);
        string cfgPath = Path.Combine(cfgDir, "Shop_Trails.json");

        if (!File.Exists(cfgPath))
        {
            var json = JsonSerializer.Serialize(_config, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(cfgPath, json);
        }
        else
        {
            var json = File.ReadAllText(cfgPath);
            _config = JsonSerializer.Deserialize<ShopTrailsConfig>(json) ?? new ShopTrailsConfig();
        }
    }
}
