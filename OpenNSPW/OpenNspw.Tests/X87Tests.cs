using System.Runtime.InteropServices;
using Xunit;

namespace OpenNspw.Tests;

// The x87's own fpatan, fcos and fsin, run natively, on Windows x64, which keeps the x87 and sets its control word to 0x27F,
// as 1.22's runtime does: the instructions of 1.22's directions and distances (set_frmtn_of_ships: fpatan at 0x417203,
// fcos at 0x417265).
internal static unsafe class NativeX87
{
	[DllImport("kernel32")]
	private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protection);

	public static bool IsAvailable =>
		OperatingSystem.IsWindows() && RuntimeInformation.ProcessArchitecture == Architecture.X64;

	private static readonly byte* Code = IsAvailable
		? (byte*)VirtualAlloc(0, 4096, 0x3000, 0x40)
		: null;

	private static nint Emit(int at, params byte[] bytes)
	{
		for (var i = 0; i < bytes.Length; i++)
			Code[at + i] = bytes[i];
		return (nint)(Code + at);
	}

	// fld qword [rcx+8] (y); fld qword [rcx] (x); fpatan; fstp tbyte [rdx]
	private static readonly delegate* unmanaged<double*, byte*, void> FpatanCode = IsAvailable
		? (delegate* unmanaged<double*, byte*, void>)Emit(
			0,
			0xDD,
			0x41,
			0x08,
			0xDD,
			0x01,
			0xD9,
			0xF3,
			0xDB,
			0x3A,
			0xC3
		)
		: null;

	// fld qword [rcx]; fcos; fstp tbyte [rdx]
	private static readonly delegate* unmanaged<double*, byte*, void> FcosCode = IsAvailable
		? (delegate* unmanaged<double*, byte*, void>)Emit(
			16,
			0xDD,
			0x01,
			0xD9,
			0xFF,
			0xDB,
			0x3A,
			0xC3
		)
		: null;

	// fld qword [rcx]; fsin; fstp tbyte [rdx]
	private static readonly delegate* unmanaged<double*, byte*, void> FsinCode = IsAvailable
		? (delegate* unmanaged<double*, byte*, void>)Emit(
			64,
			0xDD,
			0x01,
			0xD9,
			0xFE,
			0xDB,
			0x3A,
			0xC3
		)
		: null;

	// fld qword [rcx+8] (x); fsin or fcos; fmul or fadd qword [rcx]; fstp qword [rdx]: a move's step and the position
	// that takes the register itself.
	private static delegate* unmanaged<double*, double*, void> Take(
		int at,
		byte function,
		byte operation
	)
	{
		return IsAvailable
			? (delegate* unmanaged<double*, double*, void>)Emit(
				at,
				0xDD,
				0x41,
				0x08,
				0xD9,
				function,
				0xDC,
				operation,
				0xDD,
				0x1A,
				0xC3
			)
			: null;
	}

	private static readonly delegate* unmanaged<double*, double*, void> SineTimesCode = Take(
		80,
		0xFE,
		0x09
	);
	private static readonly delegate* unmanaged<double*, double*, void> CosineTimesCode = Take(
		96,
		0xFF,
		0x09
	);
	private static readonly delegate* unmanaged<double*, double*, void> SinePlusCode = Take(
		112,
		0xFE,
		0x01
	);
	private static readonly delegate* unmanaged<double*, double*, void> CosinePlusCode = Take(
		128,
		0xFF,
		0x01
	);

	// fld qword [rcx+8] (dy); fld qword [rcx] (dx); fpatan; fmul qword [rcx+16]; fstp qword [rdx]
	private static readonly delegate* unmanaged<double*, double*, void> DegreesCode = IsAvailable
		? (delegate* unmanaged<double*, double*, void>)Emit(
			32,
			0xDD,
			0x41,
			0x08,
			0xDD,
			0x01,
			0xD9,
			0xF3,
			0xDC,
			0x49,
			0x10,
			0xDD,
			0x1A,
			0xC3
		)
		: null;

	// fld qword [rcx] (dx); fld qword [rcx+8] (radians); fcos; fdivp st1, st0; fstp qword [rdx]
	private static readonly delegate* unmanaged<double*, double*, void> DivideCode = IsAvailable
		? (delegate* unmanaged<double*, double*, void>)Emit(
			48,
			0xDD,
			0x01,
			0xDD,
			0x41,
			0x08,
			0xD9,
			0xFF,
			0xDE,
			0xF9,
			0xDD,
			0x1A,
			0xC3
		)
		: null;

	// fld qword [rcx] (x); fsin; fld qword [rcx+8] (y); fcos; fmulp, faddp or fdivp st1, st0; fstp qword [rdx]: two
	// registers that keep 64 bits, as the emulator's arithmetic takes them.
	private static delegate* unmanaged<double*, double*, void> Pair(int at, byte operation)
	{
		return IsAvailable
			? (delegate* unmanaged<double*, double*, void>)Emit(
				at,
				0xDD,
				0x01,
				0xD9,
				0xFE,
				0xDD,
				0x41,
				0x08,
				0xD9,
				0xFF,
				0xDE,
				operation,
				0xDD,
				0x1A,
				0xC3
			)
			: null;
	}

	private static readonly delegate* unmanaged<double*, double*, void> SineTimesCosineCode = Pair(
		160,
		0xC9
	);
	private static readonly delegate* unmanaged<double*, double*, void> SinePlusCosineCode = Pair(
		176,
		0xC1
	);
	private static readonly delegate* unmanaged<double*, double*, void> SineOverCosineCode = Pair(
		192,
		0xF9
	);

	// fld qword [rcx] (x); fsin; fdiv qword [rcx+8]; fstp qword [rdx]
	private static readonly delegate* unmanaged<double*, double*, void> SineOverCode = IsAvailable
		? (delegate* unmanaged<double*, double*, void>)Emit(
			208,
			0xDD,
			0x01,
			0xD9,
			0xFE,
			0xDC,
			0x71,
			0x08,
			0xDD,
			0x1A,
			0xC3
		)
		: null;

	// fld qword [rcx+8] (y); fld qword [rcx] (x); fsin; fcom st1; fnstsw ax; fstp st0; fstp st0; mov [rdx], ax
	private static readonly delegate* unmanaged<double*, ushort*, void> CompareSineCode =
		IsAvailable
			? (delegate* unmanaged<double*, ushort*, void>)Emit(
				224,
				0xDD,
				0x41,
				0x08,
				0xDD,
				0x01,
				0xD9,
				0xFE,
				0xD8,
				0xD1,
				0xDF,
				0xE0,
				0xDD,
				0xD8,
				0xDD,
				0xD8,
				0x66,
				0x89,
				0x02,
				0xC3
			)
			: null;

	// The register as X87 gives it: 0 with a mantissa and an exponent of 0.
	private static (ulong Mantissa, int Exponent, bool IsNegative) Register(byte* tenBytes)
	{
		var mantissa = *(ulong*)tenBytes;
		var signExponent = *(ushort*)(tenBytes + 8);
		return (
			mantissa,
			mantissa == 0 ? 0 : (signExponent & 0x7FFF) - 16383 - 63,
			(signExponent & 0x8000) != 0
		);
	}

	public static (ulong Mantissa, int Exponent, bool IsNegative) Fpatan(double y, double x)
	{
		var input = stackalloc double[2] { x, y };
		var output = stackalloc byte[10];
		FpatanCode(input, output);
		return Register(output);
	}

	public static (ulong Mantissa, int Exponent, bool IsNegative) Fcos(double x)
	{
		var output = stackalloc byte[10];
		FcosCode(&x, output);
		return Register(output);
	}

	public static (ulong Mantissa, int Exponent, bool IsNegative) Fsin(double x)
	{
		var output = stackalloc byte[10];
		FsinCode(&x, output);
		return Register(output);
	}

	// fsin(x) or fcos(x) times a double, or plus one, rounded once.
	public static double Times(double x, double factor, bool cosine)
	{
		var input = stackalloc double[2] { factor, x };
		double result;
		(cosine ? CosineTimesCode : SineTimesCode)(input, &result);
		return result;
	}

	public static double Plus(double x, double addend, bool cosine)
	{
		var input = stackalloc double[2] { addend, x };
		double result;
		(cosine ? CosinePlusCode : SinePlusCode)(input, &result);
		return result;
	}

	// fsin(x) times, plus or over fcos(y), each kept to 64 bits, rounded once.
	public static double SineCosine(double x, double y, char operation)
	{
		var input = stackalloc double[2] { x, y };
		double result;
		var code = operation switch
		{
			'*' => SineTimesCosineCode,
			'+' => SinePlusCosineCode,
			_ => SineOverCosineCode,
		};
		code(input, &result);
		return result;
	}

	// fsin(x) over a double, rounded once.
	public static double SineOver(double x, double divisor)
	{
		var input = stackalloc double[2] { x, divisor };
		double result;
		SineOverCode(input, &result);
		return result;
	}

	// fcom of fsin(x) with a double: -1, 0 or 1 as the register is below, equal to or above it.
	public static int CompareSine(double x, double other)
	{
		var input = stackalloc double[2] { x, other };
		ushort status;
		CompareSineCode(input, &status);
		return (status & 0x4000) != 0 ? 0
			: (status & 0x0100) != 0 ? -1
			: 1;
	}

	// nspw_math.Direction as 1.22 computes it.
	public static double Direction(double dx, double dy)
	{
		var input = stackalloc double[3] { dx, dy, all_head.RadiansToDegrees };
		double degrees;
		DegreesCode(input, &degrees);
		return degrees < 0 ? 360 + degrees : degrees;
	}

	// nspw_math.Distance as 1.22 computes it.
	public static double Distance(double dx, double dy)
	{
		if (dx == 0)
			dx = 1;
		if (dy == 0)
			dy = 1;
		var degrees = Direction(dx, dy);
		if (dx < 0)
			dx = 0 - dx;
		if (degrees >= 180)
			degrees = degrees - 180;
		if (degrees >= 90)
			degrees = 90 - (degrees - 90);
		var input = stackalloc double[2] { dx, degrees * all_head.DegreesToRadians };
		double distance;
		DivideCode(input, &distance);
		return distance;
	}
}

// X87, Intel's schedules of fpatan and fcos, against the x87 itself (NativeX87), on the battle's directions and
// distances and beyond.
public class X87Tests
{
	// Differences between two positions, as the battle's: up to 20000 in each direction, with a fraction, a quarter
	// of them shorter.
	private static IEnumerable<(double Dx, double Dy)> Vectors(int count)
	{
		var random = new Random(122);
		for (var i = 0; i < count; i++)
		{
			var dx =
				(random.Next(-20000, 20001) + random.NextDouble())
				* (random.Next(4) == 0 ? random.NextDouble() : 1);
			var dy =
				(random.Next(-20000, 20001) + random.NextDouble())
				* (random.Next(4) == 0 ? random.NextDouble() : 1);
			yield return (dx, dy);
		}
	}

	// Doubles of either sign from 2^-40 to 2^40, whose ratios reach the table, the direct path and the tiny ratios.
	private static double Wide(Random random)
	{
		var value = Math.ScaleB(1 + random.NextDouble(), random.Next(-40, 41));
		return random.Next(2) == 0 ? value : -value;
	}

	// Angles from 0 to π/2, as the distances' (0 to 90 times 0.01745329251994), near both ends, and up to 10^6.
	private static double CosineArgument(Random random)
	{
		return random.Next(5) switch
		{
			0 => random.NextDouble() * 90 * all_head.DegreesToRadians,
			1 => random.NextDouble() * 1e-3,
			2 => 90 * all_head.DegreesToRadians - random.NextDouble() * 1e-3,
			3 => Math.ScaleB(1 + random.NextDouble(), random.Next(-70, 0)),
			_ => (random.NextDouble() - 0.5) * 2e6,
		};
	}

	private static string Describe(ulong mantissa, int exponent, bool isNegative)
	{
		return $"{(isNegative ? "-" : "")}{mantissa:X16}e{exponent}";
	}

	private static void AssertRegister(
		Extended actual,
		(ulong Mantissa, int Exponent, bool IsNegative) expected,
		string what
	)
	{
		Assert.True(
			(actual.Mantissa, actual.Exponent, actual.IsNegative) == expected,
			$"{what}: {Describe(actual.Mantissa, actual.Exponent, actual.IsNegative)}, x87 {Describe(expected.Mantissa, expected.Exponent, expected.IsNegative)}"
		);
	}

	// s6/303's ship 29 at cc_count 6930: 1.22's distance to its leader, from the trace, against NSPW NET's.
	[Fact]
	public void DistanceIs122sWhereS6Of303Parted()
	{
		using (nspw_math.KeepX87Precision(true))
			Assert.Equal(6439.518615550071, nspw_math.Distance(3430, 5450));
		using (nspw_math.KeepX87Precision(false))
			Assert.Equal(6439.518615550072, nspw_math.Distance(3430, 5450));
	}

	[Fact]
	public void FpatanIsTheX87s()
	{
		if (!NativeX87.IsAvailable)
			return;

		foreach (
			var (y, x) in new[]
			{
				(0.0, 1.0),
				(0.0, -1.0),
				(-0.0, -1.0),
				(1.0, 0.0),
				(-1.0, 0.0),
				(1.0, 1.0),
				(-1.0, -1.0),
				(3.0, 64.0),
				(1e-300, 1.0),
			}
		)
			AssertRegister(X87.Fpatan(y, x), NativeX87.Fpatan(y, x), $"fpatan({y:R}, {x:R})");
		foreach (var (dx, dy) in Vectors(500_000))
			AssertRegister(X87.Fpatan(dy, dx), NativeX87.Fpatan(dy, dx), $"fpatan({dy:R}, {dx:R})");
		var random = new Random(1);
		for (var i = 0; i < 500_000; i++)
		{
			var (y, x) = (Wide(random), Wide(random));
			AssertRegister(X87.Fpatan(y, x), NativeX87.Fpatan(y, x), $"fpatan({y:R}, {x:R})");
		}
	}

	[Fact]
	public void FcosIsTheX87s()
	{
		if (!NativeX87.IsAvailable)
			return;

		foreach (
			var x in new[]
			{
				0.0,
				1e-30,
				Math.PI / 4,
				Math.PI / 2,
				90 * all_head.DegreesToRadians,
				0.25,
				0.5,
				1.0,
			}
		)
			AssertRegister(X87.Fcos(x), NativeX87.Fcos(x), $"fcos({x:R})");
		var random = new Random(2);
		for (var i = 0; i < 1_000_000; i++)
		{
			var x = CosineArgument(random);
			AssertRegister(X87.Fcos(x), NativeX87.Fcos(x), $"fcos({x:R})");
		}
	}

	// The moves' angles, a heading in degrees times 0.01745329251994: anywhere from -2π to 4π, near the multiples of
	// π/2 and of π/4, and some far beyond.
	private static double MoveArgument(Random random)
	{
		return random.Next(5) switch
		{
			0 => (random.NextDouble() * 1080 - 360) * all_head.DegreesToRadians,
			1 => random.Next(-8, 17) * 45 * all_head.DegreesToRadians,
			2 => (random.Next(-4, 9) * 90 + (random.NextDouble() - 0.5) * 1e-3)
				* all_head.DegreesToRadians,
			3 => (random.Next(-4, 9) * 90 + random.Next(-1000, 1001) * 0.001)
				* all_head.DegreesToRadians,
			_ => (random.NextDouble() - 0.5) * 2e6,
		};
	}

	[Fact]
	public void FsinIsTheX87s()
	{
		if (!NativeX87.IsAvailable)
			return;

		foreach (
			var x in new[]
			{
				0.0,
				-0.0,
				1e-30,
				-1e-30,
				Math.ScaleB(1, -68),
				Math.PI / 4,
				Math.PI / 2,
				Math.PI,
				-Math.PI,
				2 * Math.PI,
				90 * all_head.DegreesToRadians,
				180 * all_head.DegreesToRadians,
				270 * all_head.DegreesToRadians,
				360 * all_head.DegreesToRadians,
				0.25,
				0.5,
				1.0,
			}
		)
			AssertRegister(X87.Fsin(x), NativeX87.Fsin(x), $"fsin({x:R})");
		var random = new Random(5);
		for (var i = 0; i < 1_000_000; i++)
		{
			var x = random.Next(2) == 0 ? MoveArgument(random) : CosineArgument(random);
			AssertRegister(X87.Fsin(x), NativeX87.Fsin(x), $"fsin({x:R})");
		}
	}

	// fcos beyond the distances' 0 to π/2, as the moves take it.
	[Fact]
	public void FcosOfTheMovesIsTheX87s()
	{
		if (!NativeX87.IsAvailable)
			return;

		foreach (
			var degrees in new[]
			{
				-360.0,
				-270,
				-180,
				-90,
				-45,
				135,
				180,
				225,
				270,
				315,
				360,
				450,
				720,
			}
		)
		{
			var x = degrees * all_head.DegreesToRadians;
			AssertRegister(X87.Fcos(x), NativeX87.Fcos(x), $"fcos({x:R})");
		}
		var random = new Random(6);
		for (var i = 0; i < 1_000_000; i++)
		{
			var x = MoveArgument(random);
			AssertRegister(X87.Fcos(x), NativeX87.Fcos(x), $"fcos({x:R})");
		}
	}

	// What reaches the battle, a double, is the x87's; NSPW NET's doubles differ in a fifth of the directions and a
	// third of the distances.
	[Fact]
	public void DirectionAndDistanceAreTheX87s()
	{
		if (!NativeX87.IsAvailable)
			return;

		using var precision = nspw_math.KeepX87Precision(true);
		foreach (var (dx, dy) in Vectors(1_000_000))
		{
			Assert.Equal(NativeX87.Direction(dx, dy), nspw_math.Direction(dx, dy));
			Assert.Equal(NativeX87.Distance(dx, dy), nspw_math.Distance(dx, dy));
		}
	}

	// The register as the sum of two doubles, exactly: its 53 leading bits and the 11 others.
	private static (double Hi, double Lo) Split(Extended register)
	{
		var sign = register.IsNegative ? -1.0 : 1.0;
		return (
			sign * Math.ScaleB((double)(register.Mantissa >> 11 << 11), register.Exponent),
			sign * Math.ScaleB((double)(register.Mantissa & 0x7FF), register.Exponent)
		);
	}

	private static void AssertNear((double Hi, double Lo) estimate, Extended register, string what)
	{
		var (hi, lo) = Split(register);
		var error = Math.Abs((estimate.Hi - hi) + (estimate.Lo - lo)) / Math.Abs(hi);
		Assert.True(
			error <= Math.ScaleB(1, -61),
			$"{what}: off by 2^{Math.Log2(error):F1} of the register"
		);
	}

	// The arguments of fcos that X87Shortcut estimates, from 0 to π/2.
	private static IEnumerable<double> CosineArguments(int count)
	{
		var random = new Random(3);
		for (var i = 0; i < count; i++)
		{
			var x = Math.Abs(CosineArgument(random));
			if (x < Math.PI / 2)
				yield return x;
		}
	}

	// A move's length or a position: whole and fractional, up to 20000, of either sign, and small.
	private static double Operand(Random random)
	{
		var value = random.Next(4) switch
		{
			0 => random.Next(1, 600),
			1 => random.Next(0, 20000) + random.NextDouble(),
			2 => random.NextDouble() * 20,
			_ => Math.ScaleB(1 + random.NextDouble(), random.Next(-20, 20)),
		};
		return random.Next(3) == 0 ? -value : value;
	}

	// The angles of the moves, as X87Shortcut takes them.
	private static IEnumerable<double> MoveArguments(int count)
	{
		var random = new Random(7);
		for (var i = 0; i < count; i++)
		{
			var x = MoveArgument(random);
			if (Math.Abs(x) <= 64)
				yield return x;
		}
	}

	// The estimates are within 2^-61 of X87's registers, a quarter of X87Shortcut's margin.
	[Fact]
	public void TheShortcutsEstimatesAreNearTheRegisters()
	{
		foreach (var (dx, dy) in Vectors(500_000))
			AssertNear(
				X87Shortcut.ArcTangent(dy, dx),
				X87.Fpatan(dy, dx),
				$"fpatan({dy:R}, {dx:R})"
			);
		var random = new Random(4);
		for (var i = 0; i < 500_000; i++)
		{
			var (y, x) = (Wide(random), Wide(random));
			AssertNear(X87Shortcut.ArcTangent(y, x), X87.Fpatan(y, x), $"fpatan({y:R}, {x:R})");
		}
		foreach (var x in CosineArguments(1_000_000))
			AssertNear(X87Shortcut.Cosine(x), X87.Fcos(x), $"fcos({x:R})");
		foreach (var x in MoveArguments(1_000_000))
		{
			if (X87Shortcut.SineOrCosineOf(x, true) is { } cosine)
				AssertNear(cosine, X87.Fcos(x), $"fcos({x:R})");
			if (X87Shortcut.SineOrCosineOf(x, false) is { } sine)
				AssertNear(sine, X87.Fsin(x), $"fsin({x:R})");
		}
	}

	// fmul and fadd of the register fsin or fcos leaves, as X87 computes them, are the x87's.
	[Fact]
	public void MultiplyAndAddAreTheX87s()
	{
		if (!NativeX87.IsAvailable)
			return;

		var random = new Random(8);
		for (var i = 0; i < 1_000_000; i++)
		{
			var x = MoveArgument(random);
			var operand = Operand(random);
			var cosine = random.Next(2) == 0;
			var register = cosine ? X87.Fcos(x) : X87.Fsin(x);
			Assert.Equal(NativeX87.Times(x, operand, cosine), X87.Multiply(register, operand));
			Assert.Equal(NativeX87.Plus(x, operand, cosine), X87.Add(register, operand));
		}
	}

	// The emulator's arithmetic (X87Arithmetic): two registers that keep 64 bits multiplied, added or divided, one
	// divided by a double, and compared with one, are the x87's.
	[Fact]
	public void TheEmulatorsArithmeticIsTheX87s()
	{
		if (!NativeX87.IsAvailable)
			return;

		var random = new Random(10);
		for (var i = 0; i < 1_000_000; i++)
		{
			var (x, y) = (MoveArgument(random), MoveArgument(random));
			var (sine, cosine) = (X87.Fsin(x), X87.Fcos(y));
			Assert.Equal(NativeX87.SineCosine(x, y, '*'), X87.Multiply(sine, cosine));
			Assert.Equal(NativeX87.SineCosine(x, y, '+'), X87.Add(sine, cosine));
			if (cosine.Mantissa != 0)
				Assert.Equal(NativeX87.SineCosine(x, y, '/'), X87.Divide(sine, cosine));
			var divisor = Operand(random);
			if (divisor != 0)
				Assert.Equal(NativeX87.SineOver(x, divisor), X87.Divide(sine, X87.Load(divisor)));
			// The register against its own rounding and the doubles next to it.
			var rounded = X87.Round(sine);
			foreach (
				var other in new[]
				{
					rounded,
					Math.BitDecrement(rounded),
					Math.BitIncrement(rounded),
					divisor,
				}
			)
				Assert.Equal(NativeX87.CompareSine(x, other), X87.Compare(sine, X87.Load(other)));
		}
	}

	// The shortcut's doubles are X87's.
	[Fact]
	public void TheShortcutGivesX87sDoubles()
	{
		foreach (var (dx, dy) in Vectors(1_000_000))
			Assert.Equal(
				X87.Multiply(X87.Fpatan(dy, dx), all_head.RadiansToDegrees),
				X87Shortcut.MultiplyArcTangent(dy, dx, all_head.RadiansToDegrees)
			);
		foreach (var x in CosineArguments(1_000_000))
			Assert.Equal(X87.Divide(5450, X87.Fcos(x)), X87Shortcut.DivideByCosine(5450, x));
		var random = new Random(9);
		foreach (var x in MoveArguments(1_000_000))
		{
			var operand = Operand(random);
			var cosine = random.Next(2) == 0;
			var register = cosine ? X87.Fcos(x) : X87.Fsin(x);
			Assert.Equal(
				X87.Multiply(register, operand),
				X87Shortcut.MultiplySineOrCosine(x, operand, cosine)
			);
			Assert.Equal(
				X87.Add(register, operand),
				X87Shortcut.AddSineOrCosine(x, operand, cosine)
			);
		}
	}
}
