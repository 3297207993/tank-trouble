using Godot;

namespace TankTrouble;

/// <summary>
/// 普通子弹：沿用基类的通用逻辑，只在这里给出自己的参数。
/// 以后新增子弹类型时，从基类派生并重写需要的钩子即可。
/// </summary>
public partial class CommonBulletController : BulletController
{
    private const float DefaultBulletSpeed = 6f;
    private const float DefaultBulletLifeTime = 30f;

    public override float BulletSpeed => DefaultBulletSpeed;

    public override float BulletLifeTime => DefaultBulletLifeTime;

    /// <summary>沿朝向旋转后的本地正前方（-Y）方向得到初速度，供测试和生成子弹时使用。</summary>
    public static Vector2 LaunchVelocityForRotation(float rotationRadians, float speed = DefaultBulletSpeed)
    {
        return Vector2.Up.Rotated(rotationRadians) * speed;
    }
}
