namespace Rawr.Core.Editing;

public sealed record EditPart(double Start, double End, bool Removed = false, double Speed = 1)
{
    public double Length => End - Start;
}

public sealed record EditSegment(double Start, double End, double Speed = 1)
{
    public double OutputLength => (End - Start) / Speed;
}

public sealed class EditList
{
    public const double MinPartLength = 0.05;
    public const double MinSpeed = 0.25;
    public const double MaxSpeed = 64;

    public static readonly double[] Speeds = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4, 8, 16, 32];

    private readonly Stack<IReadOnlyList<EditPart>> _undo = new();
    private readonly Stack<IReadOnlyList<EditPart>> _redo = new();
    private IReadOnlyList<EditPart> _parts = [];

    public event Action? Changed;

    public double Duration { get; private set; }

    public IReadOnlyList<EditPart> Parts => _parts;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public bool HasEdits => _parts.Any(p => p.Removed || Math.Abs(p.Speed - 1) > 1e-9);

    public void Reset(double duration)
    {
        Duration = Math.Max(0, duration);
        _parts = Duration > 0 ? [new EditPart(0, Duration)] : [];
        _undo.Clear();
        _redo.Clear();
        Changed?.Invoke();
    }

    public int IndexAt(double time)
    {
        for (var i = 0; i < _parts.Count; i++)
        {
            if (time < _parts[i].End) return i;
        }

        return _parts.Count - 1;
    }

    public bool Split(double time)
    {
        var i = IndexAt(time);
        if (i < 0) return false;
        var part = _parts[i];
        if (time - part.Start < MinPartLength || part.End - time < MinPartLength) return false;

        Apply(list =>
        {
            list[i] = part with { End = time };
            list.Insert(i + 1, part with { Start = time });
        });
        return true;
    }

    public bool JoinAt(double time, double tolerance)
    {
        var best = -1;
        var bestDistance = tolerance;
        for (var i = 0; i < _parts.Count - 1; i++)
        {
            var distance = Math.Abs(_parts[i].End - time);
            if (distance <= bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        if (best < 0) return false;
        Apply(list =>
        {
            list[best] = list[best] with { End = list[best + 1].End };
            list.RemoveAt(best + 1);
        });
        return true;
    }

    public void ToggleRemoved(int index)
    {
        if (index < 0 || index >= _parts.Count) return;
        Apply(list => list[index] = list[index] with { Removed = !list[index].Removed });
    }

    public void SetSpeed(int index, double speed)
    {
        if (index < 0 || index >= _parts.Count) return;
        speed = Math.Clamp(speed, MinSpeed, MaxSpeed);
        if (Math.Abs(_parts[index].Speed - speed) < 1e-9) return;
        Apply(list => list[index] = list[index] with { Speed = speed });
    }

    public void SetSpeedForAll(double speed)
    {
        speed = Math.Clamp(speed, MinSpeed, MaxSpeed);
        if (_parts.All(p => Math.Abs(p.Speed - speed) < 1e-9)) return;
        Apply(list =>
        {
            for (var i = 0; i < list.Count; i++) list[i] = list[i] with { Speed = speed };
        });
    }

    public bool Undo() => Swap(_undo, _redo);

    public bool Redo() => Swap(_redo, _undo);

    public IReadOnlyList<EditSegment> Segments(double inPoint, double outPoint)
    {
        var result = new List<EditSegment>();
        foreach (var part in _parts)
        {
            if (part.Removed) continue;
            var start = Math.Max(part.Start, inPoint);
            var end = Math.Min(part.End, outPoint);
            if (end - start < 0.01) continue;

            if (result.Count > 0 && Math.Abs(result[^1].End - start) < 1e-9 && Math.Abs(result[^1].Speed - part.Speed) < 1e-9)
            {
                result[^1] = result[^1] with { End = end };
            }
            else
            {
                result.Add(new EditSegment(start, end, part.Speed));
            }
        }

        return result;
    }

    public double OutputDuration(double inPoint, double outPoint) => Segments(inPoint, outPoint).Sum(s => s.OutputLength);

    public double? NextPlayable(double time, double inPoint, double outPoint)
    {
        foreach (var segment in Segments(inPoint, outPoint))
        {
            if (time < segment.Start) return segment.Start;
            if (time < segment.End) return time;
        }

        return null;
    }

    public double SpeedAt(double time)
    {
        var i = IndexAt(time);
        return i >= 0 ? _parts[i].Speed : 1;
    }

    private void Apply(Action<List<EditPart>> change)
    {
        _undo.Push(_parts);
        _redo.Clear();
        var list = _parts.ToList();
        change(list);
        _parts = list;
        Changed?.Invoke();
    }

    private bool Swap(Stack<IReadOnlyList<EditPart>> from, Stack<IReadOnlyList<EditPart>> to)
    {
        if (from.Count == 0) return false;
        to.Push(_parts);
        _parts = from.Pop();
        Changed?.Invoke();
        return true;
    }
}
