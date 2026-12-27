using Godot;

namespace TankTrouble;

/// <summary>到点删除自身，用于爆炸特效等临时物件。</summary>
public partial class SelfDestroy : Node
{
    public float DestroyTime = 5f;

    private float _elapsed;

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;
        if (_elapsed >= DestroyTime) QueueFree();
    }
}
