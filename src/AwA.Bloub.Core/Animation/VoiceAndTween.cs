using System;

namespace AwA.Bloub;

internal readonly record struct VoiceSample(double? Level, double Input);

/// <summary>Exact 3-stage cascaded analytical filter for voice level handoff.</summary>
internal sealed class VoiceEnvelope
{
    private const double SpeakRate = 26.0;
    private const double DefaultRate = 11.0;
    private const double Handoff = 0.75;

    private readonly double _origin;
    private readonly double _rate;
    private double? _liveAt;
    private double? _level;
    private double _changedAt;
    private double _first;
    private double _second;
    private double _third;

    public VoiceEnvelope(double origin, bool speaking, double? initial = null)
    {
        _origin = origin;
        _rate = speaking ? SpeakRate : DefaultRate;
        _liveAt = initial.HasValue ? origin : null;
        _level = initial;
        _changedAt = origin;
    }

    private (double First, double Second, double Third) Integrate(double now)
    {
        double target = _level ?? 0.0;
        double t = _rate * Math.Max(0.0, now - _changedAt);
        if (t == 0.0) return (_first, _second, _third);

        double decay = Math.Exp(-t);
        if (decay == 0.0) return (target, target, target);

        double a = _first - target;
        double b = _second - target;
        return (
            target + a * decay,
            target + (b + a * t) * decay,
            target + (_third - target + (b + a * t * 0.5) * t) * decay);
    }

    public void Set(double? value, double now)
    {
        if (value == _level) return;
        if (value.HasValue && !_liveAt.HasValue)
        {
            _liveAt = now;
        }
        (_first, _second, _third) = Integrate(now);
        if (!value.HasValue)
        {
            _first = _third;
            _second = _third;
        }
        _level = value;
        _changedAt = now;
    }

    public VoiceSample At(double now)
    {
        if (!_liveAt.HasValue) return default;
        double liveAt = _liveAt.Value;
        double duration = Math.Min(Handoff, liveAt - _origin);
        double input = duration <= 0.0 ? 1.0 : BloubMath.Ease(now - liveAt, 0.0, duration);
        if (input == 0.0) return default;
        return new VoiceSample(Integrate(now).Third, input);
    }
}

internal sealed class AppearanceTween<T>
{
    private readonly Func<T, T, double, T> _blend;
    private T _from;
    private T _to;
    private double? _startedAt;
    private bool _redirected;

    public AppearanceTween(T initial, Func<T, T, double, T> blend)
    {
        _from = initial;
        _to = initial;
        _blend = blend;
    }

    public static double Weight(double now, double start, bool redirected)
    {
        double end = start + BloubConstants.AppearanceDuration;
        if (redirected)
        {
            double inv = 1.0 - BloubMath.Ramp(now, start, end);
            return 1.0 - inv * inv * inv;
        }
        return BloubMath.Ease(now, start, end);
    }

    private bool Moving(double now)
        => _startedAt.HasValue && now < _startedAt.Value + BloubConstants.AppearanceDuration;

    public T At(double now)
    {
        if (!_startedAt.HasValue || !Moving(now)) return _to;
        return _blend(_from, _to, Weight(now, _startedAt.Value, _redirected));
    }

    public void Redirect(T target, double? now)
    {
        if (Equals(target, _to)) return;
        _from = now.HasValue ? At(now.Value) : target;
        _redirected = now.HasValue && Moving(now.Value);
        _to = target;
        _startedAt = now;
    }
}
