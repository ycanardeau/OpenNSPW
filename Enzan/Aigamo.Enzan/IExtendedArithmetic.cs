namespace Aigamo.Enzan;

// The x87's arithmetic on registers that keep a 64-bit mantissa (FpuRegister.IsExtended): fsin, fcos and fpatan, whose
// results keep 64 bits whatever the precision control, and the instructions that take them, which round their own
// result once, to 53 bits.
public interface IExtendedArithmetic
{
	FpuRegister Sin(double x);

	FpuRegister Cos(double x);

	FpuRegister Atan2(double y, double x);

	double Multiply(FpuRegister left, FpuRegister right);

	double Divide(FpuRegister dividend, FpuRegister divisor);

	double Add(FpuRegister left, FpuRegister right);

	// -1, 0 or 1 as left is below, equal to or above right; neither is a NaN.
	int Compare(FpuRegister left, FpuRegister right);
}
