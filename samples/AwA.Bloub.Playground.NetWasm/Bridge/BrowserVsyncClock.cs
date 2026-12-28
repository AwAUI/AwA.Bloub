using System;
using System.Collections.Generic;
using System.Diagnostics;
using AwAUI.Browser.Interop;
using AwAUI.UI;

namespace AwA.Bloub.Playground.NetWasm.Bridge;

/// <summary>
/// Browser vsync-aligned <see cref="UIClock"/>: batches animation-frame callbacks (&lt;= 20 ms) into
/// <c>requestAnimationFrame</c> and routes longer timers to lightweight JS <c>setTimeout</c>.
/// </summary>
internal sealed class BrowserVsyncClock : UIClock, IDisposable
{
    private static readonly TimeSpan AnimationFrameThreshold = TimeSpan.FromMilliseconds(20);
    private static BrowserVsyncClock? s_active;

    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private readonly List<RafEntry> _rafPending = new(16);
    private readonly List<RafEntry> _rafFiring = new(16);
    private readonly Dictionary<int, TimerEntry> _timers = new();
    private int _nextTimerId = 1;
    private bool _rafScheduled;
    private bool _disposed;

    public BrowserVsyncClock()
    {
        s_active = this;
    }

    public override TimeSpan Now => _watch.Elapsed;

    public override IDisposable Schedule(TimeSpan delay, Action callback)
    {
        if (callback is null) throw new ArgumentNullException(nameof(callback));
        if (_disposed) return EmptyDisposable.Instance;

        if (delay <= AnimationFrameThreshold)
        {
            var entry = new RafEntry(callback);
            _rafPending.Add(entry);
            if (!_rafScheduled)
            {
                _rafScheduled = true;
                BrowserInterop.ScheduleClockRaf();
            }
            return entry;
        }

        int id = _nextTimerId++;
        int ms = (int)Math.Ceiling(Math.Min(delay.TotalMilliseconds, int.MaxValue - 1));
        var timer = new TimerEntry(this, id, callback);
        _timers[id] = timer;
        BrowserInterop.ScheduleClockTimer(id, ms);
        return timer;
    }

    internal static void DispatchRaf() => s_active?.FlushRaf();

    internal static void DispatchTimer(int id) => s_active?.FireTimer(id);

    private void FlushRaf()
    {
        _rafScheduled = false;
        if (_disposed || _rafPending.Count == 0) return;

        _rafFiring.Clear();
        for (int i = 0; i < _rafPending.Count; i++)
            _rafFiring.Add(_rafPending[i]);
        _rafPending.Clear();

        for (int i = 0; i < _rafFiring.Count; i++)
        {
            if (_disposed) break;
            var entry = _rafFiring[i];
            if (entry.Cancelled) continue;
            entry.Callback();
        }
        _rafFiring.Clear();
    }

    private void FireTimer(int id)
    {
        if (_disposed) return;
        if (!_timers.Remove(id, out var entry) || entry.Cancelled) return;
        entry.Callback();
    }

    private void CancelTimer(int id)
    {
        if (_timers.Remove(id))
        {
            BrowserInterop.CancelClockTimer(id);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(s_active, this)) s_active = null;
        _rafPending.Clear();
        _rafFiring.Clear();
        foreach (int id in _timers.Keys)
            BrowserInterop.CancelClockTimer(id);
        _timers.Clear();
        BrowserInterop.CancelClockRaf();
    }

    private sealed class RafEntry : IDisposable
    {
        public readonly Action Callback;
        public bool Cancelled;
        public RafEntry(Action callback) => Callback = callback;
        public void Dispose() => Cancelled = true;
    }

    private sealed class TimerEntry : IDisposable
    {
        private readonly BrowserVsyncClock _owner;
        private readonly int _id;
        public readonly Action Callback;
        public bool Cancelled;

        public TimerEntry(BrowserVsyncClock owner, int id, Action callback)
        {
            _owner = owner;
            _id = id;
            Callback = callback;
        }

        public void Dispose()
        {
            if (Cancelled) return;
            Cancelled = true;
            _owner.CancelTimer(_id);
        }
    }

    private sealed class EmptyDisposable : IDisposable
    {
        public static readonly EmptyDisposable Instance = new();
        public void Dispose() { }
    }
}
