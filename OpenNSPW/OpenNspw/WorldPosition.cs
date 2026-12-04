namespace OpenNspw;

// A position in the world, the simulation's coordinate space (docs/RefactoringCatalog.md, Terms), in which Y grows
// upward. Two doubles, X then Y, like the pairs of fields it replaces (UNIT.x and UNIT.y, and the others), so that the
// layout of the structs and globals that hold it is unchanged.
public readonly struct WorldPosition(double x, double y)
{
	public readonly double X = x;
	public readonly double Y = y;

	// Each component plus the vector's, as `position.X += vector.X; position.Y += vector.Y;` computes them.
	public static WorldPosition operator +(WorldPosition position, WorldVector vector)
	{
		return new WorldPosition(position.X + vector.X, position.Y + vector.Y);
	}

	// Each component minus the vector's.
	public static WorldPosition operator -(WorldPosition position, WorldVector vector)
	{
		return new WorldPosition(position.X - vector.X, position.Y - vector.Y);
	}

	// The vector from `from` to `to`: `to.X-from.X` and `to.Y-from.Y`, as the original computes them.
	public static WorldVector operator -(WorldPosition to, WorldPosition from)
	{
		return new WorldVector(to.X - from.X, to.Y - from.Y);
	}

	// The position one step of 1 ahead in a direction, `x+CosDegrees(direction)` and `y+SinDegrees(direction)`, as 1.22
	// adds the registers fcos and fsin leave (nspw_math.CosDegreesPlus and SinDegreesPlus).
	public WorldPosition Ahead(Angle direction)
	{
		return new WorldPosition(
			nspw_math.CosDegreesPlus(direction.Degrees, X),
			nspw_math.SinDegreesPlus(direction.Degrees, Y)
		);
	}

	// The position truncated to whole pixels, as `(int)x` and `(int)y` do.
	public PixelPoint ToPixelPoint()
	{
		return new PixelPoint((int)X, (int)Y);
	}
}
