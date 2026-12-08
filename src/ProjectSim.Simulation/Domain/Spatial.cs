namespace ProjectSim.Domain;

public readonly record struct Position(double X, double Y)
{
    public double DistanceTo(Position other) => Math.Sqrt(Math.Pow(X - other.X, 2) + Math.Pow(Y - other.Y, 2));
    public Position MoveTowards(Position target, double distance)
    {
        var length = DistanceTo(target);
        if (length == 0 || distance >= length) return target;
        return new(X + (target.X - X) * distance / length, Y + (target.Y - Y) * distance / length);
    }
}
public readonly record struct WorldBounds(double Width, double Height)
{
    public bool Contains(Position p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && p.X >= 0 && p.Y >= 0 && p.X <= Width && p.Y <= Height;
    public Position Clamp(Position p) => new(Math.Clamp(p.X, 0, Width), Math.Clamp(p.Y, 0, Height));
}
public interface ISpatial { Position Position { get; } }
public interface INourishable { double Satiety { get; } double MaxSatiety { get; } }
