// 通用计时工具：只记一个“未来时刻”，冷却、节流、状态有效期都由它表达。
// 按单调递增的秒数工作，调用方传同一个 now 即可。

using System;

namespace TankTrouble;

/// <summary>
/// 到点要自动重新排期的场合（冷却/限流）用 TryPass；
/// 只是“某状态有效到什么时候”用 Set + HasTimeLeft。
/// </summary>
public struct TimeGate
{
    private float _deadline;

    /// <summary>已到点：now 不早于 deadline。</summary>
    public bool IsDue(float now) => now >= _deadline;

    /// <summary>还没到点：距离 deadline 还有剩余时间。</summary>
    public bool HasTimeLeft(float now) => now < _deadline;

    /// <summary>把到点时刻设为 now + seconds（传 0 即立即失效）。</summary>
    public void Set(float now, float seconds = 0f) => _deadline = now + seconds;

    /// <summary>到点则放行，并顺延 interval 秒；未到点返回 false 且不改变状态。</summary>
    public bool TryPass(float now, float interval)
    {
        if (now < _deadline) return false;
        _deadline = now + interval;
        return true;
    }
}

/// <summary>
/// 在限定时间内保持一个值：值与到期时间绑在一起，避免分开写导致的不同步。
/// </summary>
public struct Timed<T>
{
    private TimeGate _gate;
    private T _value;

    /// <summary>还在有效期内就取出保持的值，否则返回 false 并给出 default。</summary>
    public bool TryGet(float now, out T current)
    {
        if (_gate.HasTimeLeft(now))
        {
            current = _value;
            return true;
        }
        current = default;
        return false;
    }

    public void Set(float now, float seconds, T newValue)
    {
        _value = newValue;
        _gate.Set(now, seconds);
    }

    /// <summary>到点才写入；返回这次是否真的写入，方便调用方据此做后续处理。</summary>
    public bool SetIfDue(float now, float seconds, T newValue)
    {
        if (!_gate.IsDue(now)) return false;
        _value = newValue;
        _gate.Set(now, seconds);
        return true;
    }

    /// <summary>回调版：只有真的需要写入时才调用取值回调，未到点不会产生计算开销。</summary>
    public bool SetIfDue(float now, float seconds, Func<T> createValue)
    {
        if (!_gate.IsDue(now)) return false;
        _value = createValue();
        _gate.Set(now, seconds);
        return true;
    }

    public void Set(float now, float seconds, Func<T> createValue)
    {
        _value = createValue();
        _gate.Set(now, seconds);
    }
}
