using Godot;

namespace TankTrouble;

/// <summary>
/// 坦克爆炸特效（对应原项目 Explore.prefab）：6 层粒子、爆炸音效和 SelfDestroy
/// 都配置在 scenes/gameplay/Explosion.tscn 中，脚本只负责实例化并开始播放。
/// </summary>
public partial class ExplosionEffect : Node2D
{
    public const float Lifetime = 1.6f;
    private const string ExplosionScenePath = "res://scenes/gameplay/Explosion.tscn";
    private static readonly string[] ParticleNames = { "Shockwave", "Smoke", "Fireball", "Debris", "Sparks", "Flash" };
    private static PackedScene _explosionScene;

    public AudioStreamPlayer Audio { get; private set; }

    /// <summary>在指定世界坐标播放一次爆炸，并挂到 parent 下。</summary>
    public static ExplosionEffect Spawn(Node parent, Vector2 worldPosition)
    {
        if (parent == null) return null;
        _explosionScene ??= GD.Load<PackedScene>(ExplosionScenePath);
        if (_explosionScene == null) return null;

        ExplosionEffect effect = _explosionScene.Instantiate<ExplosionEffect>();
        effect.Position = worldPosition;
        parent.AddChild(effect);
        return effect;
    }

    public override void _Ready()
    {
        Audio = GetNodeOrNull<AudioStreamPlayer>("ExplosionAudio");
        foreach (string particleName in ParticleNames)
        {
            CpuParticles2D particles = GetNodeOrNull<CpuParticles2D>(particleName);
            if (particles != null) particles.Emitting = true;
        }

        SelfDestroy selfDestroy = GetNodeOrNull<SelfDestroy>("SelfDestroy");
        if (selfDestroy != null) selfDestroy.DestroyTime = Lifetime;

        Audio?.Play();
    }
}
