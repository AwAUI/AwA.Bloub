using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using AwAUI.Platform;
using AwAUI.UI;

namespace AwA.Bloub;

/// <summary>
/// Shared 60fps animation tick scheduler per <see cref="UIRoot"/> (matching <c>bloub/player/scheduler.ts</c>).
/// Advances every active <see cref="BloubBot"/> in lockstep inside a single UI frame, preventing N avatars
/// from scheduling N staggered timers and triggering redundant full-window repaints.
/// </summary>
internal sealed class BloubScheduler
{
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(16);
    private static readonly ConditionalWeakTable<UIRoot, BloubScheduler> s_byRoot = new();

    private readonly UIRoot _root;
    private readonly List<BloubBot> _subscribers = [];
    private readonly List<BloubBot> _snapshot = [];
    private readonly Action _onTick;
    private IDisposable? _timer;
    private TimeSpan _lastStamp;
    private bool _hasStamp;

    private BloubScheduler(UIRoot root)
    {
        _root = root;
        _onTick = OnTick;
    }

    public static BloubScheduler For(UIRoot root)
        => s_byRoot.GetValue(root, static r => new BloubScheduler(r));

    public void Subscribe(BloubBot bot)
    {
        if (!_subscribers.Contains(bot))
        {
            _subscribers.Add(bot);
        }
        EnsureTimer();
    }

    public void Unsubscribe(BloubBot bot)
    {
        _subscribers.Remove(bot);
        if (_subscribers.Count == 0)
        {
            StopTimer();
        }
    }

    private void EnsureTimer()
    {
        if (_timer is not null || _subscribers.Count == 0 || _root.Clock is not { } clock) return;
        _lastStamp = clock.Now;
        _hasStamp = true;
        _timer = clock.Schedule(FrameInterval, _onTick);
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
        _hasStamp = false;
    }

    private void OnTick()
    {
        _timer = null;
        if (_subscribers.Count == 0 || _root.Clock is not { } clock)
        {
            _hasStamp = false;
            return;
        }

        var now = clock.Now;
        double dt = _hasStamp ? (now - _lastStamp).TotalSeconds : 1.0 / 60.0;
        _lastStamp = now;
        _hasStamp = true;
        if (dt < 0.0 || dt > 0.25) dt = 1.0 / 60.0;

        _snapshot.Clear();
        _snapshot.AddRange(_subscribers);
        for (int i = 0; i < _snapshot.Count; i++)
        {
            _snapshot[i].OnScheduledTick(dt);
        }
        _snapshot.Clear();

        // A status callback may have already restarted playback during this tick.
        if (_subscribers.Count > 0 && _timer is null)
        {
            _timer = clock.Schedule(FrameInterval, _onTick);
        }
    }
}
