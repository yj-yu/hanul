namespace Hanul.Sim.Numerics;

/// <summary>Two-component fixed-point vector used for every position and velocity in the simulation.</summary>
public readonly record struct FixVec2(Fix64 X, Fix64 Y)
{
    public static readonly FixVec2 Zero = new(Fix64.Zero, Fix64.Zero);
    public static readonly FixVec2 UnitX = new(Fix64.One, Fix64.Zero);
    public static readonly FixVec2 UnitY = new(Fix64.Zero, Fix64.One);

    public static FixVec2 FromInts(int x, int y) => new(Fix64.FromInt(x), Fix64.FromInt(y));

    public static FixVec2 FromAngle(Fix64 radians) => new(Fix64.Cos(radians), Fix64.Sin(radians));

    public Fix64 LengthSquared => X * X + Y * Y;

    public Fix64 Length => Fix64.Sqrt(LengthSquared);

    public bool IsZero => X.IsZero && Y.IsZero;

    public Fix64 Angle() => Fix64.Atan2(Y, X);

    public FixVec2 Normalized()
    {
        Fix64 length = Length;
        return length.IsZero ? Zero : this / length;
    }

    /// <summary>Clamps the vector's length to <paramref name="maxLength"/> without changing its direction.</summary>
    public FixVec2 ClampLength(Fix64 maxLength)
    {
        Fix64 lengthSquared = LengthSquared;
        if (lengthSquared <= maxLength * maxLength)
        {
            return this;
        }

        return Normalized() * maxLength;
    }

    public static Fix64 Dot(FixVec2 a, FixVec2 b) => a.X * b.X + a.Y * b.Y;

    public static Fix64 Cross(FixVec2 a, FixVec2 b) => a.X * b.Y - a.Y * b.X;

    public static Fix64 Distance(FixVec2 a, FixVec2 b) => (a - b).Length;

    public static Fix64 DistanceSquared(FixVec2 a, FixVec2 b) => (a - b).LengthSquared;

    public static Fix64 DistanceToSegmentSquared(FixVec2 point, FixVec2 from, FixVec2 to)
    {
        FixVec2 segment = to - from;
        Fix64 lengthSquared = segment.LengthSquared;
        if (lengthSquared <= Fix64.Zero)
            return DistanceSquared(point, from);

        Fix64 along = Fix64.Clamp(Dot(point - from, segment) / lengthSquared, Fix64.Zero, Fix64.One);
        return DistanceSquared(point, from + segment * along);
    }

    public static FixVec2 Lerp(FixVec2 a, FixVec2 b, Fix64 t) => a + (b - a) * t;

    public static FixVec2 operator +(FixVec2 a, FixVec2 b) => new(a.X + b.X, a.Y + b.Y);

    public static FixVec2 operator -(FixVec2 a, FixVec2 b) => new(a.X - b.X, a.Y - b.Y);

    public static FixVec2 operator -(FixVec2 a) => new(-a.X, -a.Y);

    public static FixVec2 operator *(FixVec2 a, Fix64 s) => new(a.X * s, a.Y * s);

    public static FixVec2 operator *(Fix64 s, FixVec2 a) => new(a.X * s, a.Y * s);

    public static FixVec2 operator *(FixVec2 a, int s) => new(a.X * s, a.Y * s);

    public static FixVec2 operator /(FixVec2 a, Fix64 s) => new(a.X / s, a.Y / s);

    public static FixVec2 operator /(FixVec2 a, int s) => new(a.X / s, a.Y / s);

    public override string ToString() => $"({X}, {Y})";
}
