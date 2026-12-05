using Aigamo.Enzan;

namespace OpenNspw;

// The emulator's x87 as 1.22's (X87): fsin, fcos and fpatan to 64 bits, Intel's results, and the instructions that take
// them, rounded once to 53 bits, for the emulated code to compute as single-player battles do (docs/X87Emulation.md).
internal sealed class X87Arithmetic : IExtendedArithmetic
{
	public static readonly X87Arithmetic Instance = new();

	private static Extended ToExtended(FpuRegister register)
	{
		return register.IsExtended
			? new Extended(
				register.Mantissa,
				register.Exponent,
				double.IsNegative(register.ToDouble())
			)
			: X87.Load(register.ToDouble());
	}

	// The register, which keeps its 64 bits only where a double does not hold them.
	private static FpuRegister ToRegister(Extended value)
	{
		var rounded = Register64.FromDouble(X87.Round(value));
		return (value.Mantissa & 0x7FF) == 0
			? new FpuRegister(rounded)
			: new FpuRegister(rounded, value.Mantissa, value.Exponent);
	}

	public FpuRegister Sin(double x)
	{
		return ToRegister(X87.Fsin(x));
	}

	public FpuRegister Cos(double x)
	{
		return ToRegister(X87.Fcos(x));
	}

	public FpuRegister Atan2(double y, double x)
	{
		return ToRegister(X87.Fpatan(y, x));
	}

	public double Multiply(FpuRegister left, FpuRegister right)
	{
		return X87.Multiply(ToExtended(left), ToExtended(right));
	}

	public double Divide(FpuRegister dividend, FpuRegister divisor)
	{
		return X87.Divide(ToExtended(dividend), ToExtended(divisor));
	}

	public double Add(FpuRegister left, FpuRegister right)
	{
		return X87.Add(ToExtended(left), ToExtended(right));
	}

	public int Compare(FpuRegister left, FpuRegister right)
	{
		return X87.Compare(ToExtended(left), ToExtended(right));
	}
}
