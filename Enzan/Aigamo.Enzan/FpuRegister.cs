namespace Aigamo.Enzan;

// A register of the x87's stack, which holds 80 bits: a 64-bit mantissa. Enzan computes with doubles, rounding every
// result to 53 bits as a precision control of 0x27F does, so that a register holds a double, Rounded; it keeps more only
// where the Fpu's IExtendedArithmetic gives more, as fsin, fcos and fpatan do: then the register holds
// Mantissa * 2^Exponent, with the sign of Rounded, its value rounded to 53 bits.
public readonly record struct FpuRegister(Register64 Rounded, ulong Mantissa, int Exponent)
{
	// A double, exactly.
	public FpuRegister(Register64 rounded)
		: this(rounded, 0, 0) { }

	public static implicit operator FpuRegister(Register64 value) => new(value);

	// Whether the register holds more than Rounded: a 64-bit mantissa that a double does not hold.
	public bool IsExtended => Mantissa != 0;

	// The value with the other sign: fchs, which is exact.
	public FpuRegister Negate() =>
		new(Register64.FromDouble(-Rounded.ToDouble()), Mantissa, Exponent);

	public double ToDouble() => Rounded.ToDouble();
}
