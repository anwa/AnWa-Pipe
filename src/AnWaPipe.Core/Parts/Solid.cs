using AnWaPipe.Core.Geometry;

namespace AnWaPipe.Core.Parts;

/// <summary>A simple body that is added to the model of a part or cut from it, in the given order.</summary>
public abstract record Solid(bool Cut);

/// <summary>A cylinder, or a cone when the diameters differ.</summary>
public sealed record Round(bool Cut, Vec3 Start, Vec3 Axis, double Length, double Diameter, double EndDiameter) : Solid(Cut);

public sealed record Ball(bool Cut, Vec3 Centre, double Diameter) : Solid(Cut);

/// <summary>A box parallel to the axes of the part.</summary>
public sealed record Block(bool Cut, Vec3 Centre, Vec3 Size) : Solid(Cut);
