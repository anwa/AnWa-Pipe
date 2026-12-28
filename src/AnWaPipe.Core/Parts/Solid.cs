using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Parts;

/// <summary>A simple body that is added to the model of a part or cut from it, in the given order.</summary>
public abstract record Solid(bool Cut);

/// <summary>A cylinder, or a cone when the diameters differ.</summary>
public sealed record Round(bool Cut, Vec3 Start, Vec3 Axis, double Length, double Diameter, double EndDiameter) : Solid(Cut);

public sealed record Ball(bool Cut, Vec3 Centre, double Diameter) : Solid(Cut);

/// <summary>A box parallel to the axes of the part.</summary>
public sealed record Block(bool Cut, Vec3 Centre, Vec3 Size) : Solid(Cut);

/// <summary>A bent cylinder: a piece of a torus.</summary>
/// <param name="Direction">Direction of its axis at the start.</param>
/// <param name="Centre">Centre of the bend.</param>
/// <param name="Angle">Angle of the bend in radians.</param>
public sealed record Bend(bool Cut, Vec3 Start, Vec3 Direction, Vec3 Centre, double Angle, double Diameter) : Solid(Cut);
