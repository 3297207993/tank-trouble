using Godot;

namespace TankTrouble;

/// <summary>
/// 坦克爆炸特效：由 6 层粒子（闪光、冲击波、烟雾、火球、碎片、火花）+ 爆炸音效组成，
/// 对应原项目 Explore.prefab。根节点 1.6 秒后自动销毁。
/// </summary>
public partial class ExplosionEffect : Node2D
{
    public const float Lifetime = 1.6f;
    private const string AudioPath = "res://assets/audio/explosion.mp3";

    private static Texture2D _glow;
    private static Texture2D _puff;
    private static Texture2D _ring;
    private static Texture2D _shard;
    private static AudioStream _explosionSound;
    private static CanvasItemMaterial _additiveMaterial;

    public AudioStreamPlayer Audio { get; private set; }

    /// <summary>在指定世界坐标播放一次爆炸，并挂到 parent 下。</summary>
    public static ExplosionEffect Spawn(Node parent, Vector2 worldPosition)
    {
        LoadResources();
        var effect = new ExplosionEffect { Name = "Explosion", Position = worldPosition, ZIndex = 50 };
        effect.BuildLayers();
        parent.AddChild(effect);
        effect.Audio?.Play();
        return effect;
    }

    private static void LoadResources()
    {
        if (_glow == null && ResourceLoader.Exists("res://assets/art/explosion/explosion_glow.png"))
            _glow = GD.Load<Texture2D>("res://assets/art/explosion/explosion_glow.png");
        if (_puff == null && ResourceLoader.Exists("res://assets/art/explosion/explosion_puff.png"))
            _puff = GD.Load<Texture2D>("res://assets/art/explosion/explosion_puff.png");
        if (_ring == null && ResourceLoader.Exists("res://assets/art/explosion/explosion_ring.png"))
            _ring = GD.Load<Texture2D>("res://assets/art/explosion/explosion_ring.png");
        if (_shard == null && ResourceLoader.Exists("res://assets/art/explosion/explosion_shard.png"))
            _shard = GD.Load<Texture2D>("res://assets/art/explosion/explosion_shard.png");
        if (_explosionSound == null && ResourceLoader.Exists(AudioPath))
            _explosionSound = GD.Load<AudioStream>(AudioPath);
        _additiveMaterial ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    private void BuildLayers()
    {
        // 图标尺寸：glow 128 / puff 256 / ring 256 / shard 64。
        // 粒子的 startSize 是“世界单位”，Godot 的 CpuParticles2D 按贴图像素 1:1 缩放，所以这里的 scale 要除以贴图边长。
        AddParticle("Shockwave", _ring, 256f, amount: 1, lifetimeMin: 0.35f, lifetimeMax: 0.35f, explosiveness: 1f,
            speedMin: 0f, speedMax: 0f, scaleMin: 1.2f, scaleMax: 3.4f, z: 8, additive: false,
            gradient: FadeGradient(new Color(1f, 0.72f, 0.28f, 0.85f), new Color(1f, 0.55f, 0.2f, 0f)),
            scaleCurveFrom: 0.35f, scaleCurveTo: 1f, damping: 0f, angularVelocity: 0f);

        AddParticle("Smoke", _puff, 256f, amount: 12, lifetimeMin: 0.65f, lifetimeMax: 1.05f, explosiveness: 0.92f,
            speedMin: 0.6f, speedMax: 1.9f, scaleMin: 0.78f, scaleMax: 1.25f, z: 9, additive: false,
            gradient: FadeGradient(new Color(0.16f, 0.19f, 0.25f, 0.72f), new Color(0.105f, 0.133f, 0.188f, 0f)),
            scaleCurveFrom: 0.7f, scaleCurveTo: 1.35f, damping: 1.2f, angularVelocity: 45f);

        AddParticle("Fireball", _puff, 256f, amount: 10, lifetimeMin: 0.32f, lifetimeMax: 0.58f, explosiveness: 0.95f,
            speedMin: 1.3f, speedMax: 3.5f, scaleMin: 0.55f, scaleMax: 0.98f, z: 10, additive: false,
            gradient: ThreeStopGradient(
                new Color(1f, 0.9f, 0.6f, 1f),
                new Color(0.949f, 0.71f, 0.27f, 0.95f),
                new Color(0.86f, 0.27f, 0.1f, 0f)),
            scaleCurveFrom: 1f, scaleCurveTo: 0.45f, damping: 1.5f, angularVelocity: 30f);

        AddParticle("Debris", _shard, 64f, amount: 10, lifetimeMin: 0.45f, lifetimeMax: 0.8f, explosiveness: 1f,
            speedMin: 2.3f, speedMax: 5f, scaleMin: 0.15f, scaleMax: 0.3f, z: 11, additive: false,
            gradient: FadeGradient(new Color(0.16f, 0.2f, 0.27f, 1f), new Color(0.105f, 0.133f, 0.188f, 0.15f)),
            scaleCurveFrom: 1f, scaleCurveTo: 0.7f, damping: 2.2f, angularVelocity: 540f);

        AddParticle("Sparks", _glow, 128f, amount: 22, lifetimeMin: 0.22f, lifetimeMax: 0.55f, explosiveness: 1f,
            speedMin: 3.4f, speedMax: 7.2f, scaleMin: 0.07f, scaleMax: 0.15f, z: 13, additive: true,
            gradient: ThreeStopGradient(
                new Color(1f, 0.95f, 0.75f, 1f),
                new Color(0.988f, 0.76f, 0.33f, 1f),
                new Color(0.95f, 0.45f, 0.15f, 0f)),
            scaleCurveFrom: 1f, scaleCurveTo: 0.3f, damping: 1.8f, angularVelocity: 0f);

        AddParticle("Flash", _glow, 128f, amount: 1, lifetimeMin: 0.18f, lifetimeMax: 0.18f, explosiveness: 1f,
            speedMin: 0f, speedMax: 0f, scaleMin: 2.6f, scaleMax: 2.6f, z: 14, additive: true,
            gradient: FadeGradient(new Color(1f, 0.96f, 0.82f, 0.95f), new Color(1f, 0.72f, 0.3f, 0f)),
            scaleCurveFrom: 1f, scaleCurveTo: 1.25f, damping: 0f, angularVelocity: 0f);

        Audio = new AudioStreamPlayer
        {
            Name = "ExplosionAudio",
            Stream = _explosionSound,
            VolumeDb = 0f,
        };
        AddChild(Audio);

        var selfDestroy = new SelfDestroy { Name = "SelfDestroy", DestroyTime = Lifetime };
        AddChild(selfDestroy);
    }

    private void AddParticle(
        string name,
        Texture2D texture,
        float textureSize,
        int amount,
        float lifetimeMin,
        float lifetimeMax,
        float explosiveness,
        float speedMin,
        float speedMax,
        float scaleMin,
        float scaleMax,
        int z,
        bool additive,
        Gradient gradient,
        float scaleCurveFrom,
        float scaleCurveTo,
        float damping,
        float angularVelocity)
    {
        if (texture == null) return;

        var particles = new CpuParticles2D
        {
            Name = name,
            Texture = texture,
            Amount = amount,
            Lifetime = lifetimeMax,
            OneShot = true,
            Explosiveness = explosiveness,
            Randomness = 0.45f,
            LocalCoords = false,
            Direction = Vector2.Up,
            Spread = 180f,
            Gravity = Vector2.Zero,
            InitialVelocityMin = speedMin,
            InitialVelocityMax = speedMax,
            ScaleAmountMin = scaleMin / textureSize,
            ScaleAmountMax = scaleMax / textureSize,
            AngleMin = 0f,
            AngleMax = 360f,
            AngularVelocityMin = -angularVelocity,
            AngularVelocityMax = angularVelocity,
            LinearAccelMin = 0f,
            LinearAccelMax = 0f,
            DampingMin = damping * 0.6f,
            DampingMax = damping,
            Color = Colors.White,
            ColorRamp = gradient,
            ZIndex = z,
            ScaleAmountCurve = CreateCurve(scaleCurveFrom, scaleCurveTo),
        };
        if (additive) particles.Material = _additiveMaterial;
        AddChild(particles);
        particles.Emitting = true;
    }


    private static Curve CreateCurve(float from, float to)
    {
        var curve = new Curve { MinValue = 0f, MaxValue = 2f };
        curve.AddPoint(new Vector2(0f, from));
        curve.AddPoint(new Vector2(1f, to));
        return curve;
    }

    private static Gradient FadeGradient(Color start, Color end)
    {
        var gradient = new Gradient();
        gradient.SetOffset(0, 0f);
        gradient.SetColor(0, start);
        gradient.SetOffset(1, 1f);
        gradient.SetColor(1, end);
        return gradient;
    }

    private static Gradient ThreeStopGradient(Color start, Color middle, Color end)
    {
        var gradient = new Gradient();
        gradient.SetOffset(0, 0f);
        gradient.SetColor(0, start);
        gradient.AddPoint(0.35f, middle);
        gradient.SetOffset(2, 1f);
        gradient.SetColor(2, end);
        return gradient;
    }
}
