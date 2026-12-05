// What 1.22's x87 computes where it keeps an arc tangent or a cosine in a register (docs/X87Emulation.md).
//
// fpatan and fcos leave a 64-bit mantissa, whatever the precision control, and the next instruction rounds only its own
// result, to 53 bits under 1.22's control word, 0x27F. The port computes in doubles, rounding twice. Intel's fpatan and
// fcos are not correctly rounded: they compute with about 67 bits from tables and short series, then round. This
// reproduces their schedules, from softfpu (src/x86/transcendental, 0.2.3, bec381a), whose author reconstructed them
// from Intel's documents, a reading of the Pentium's constant ROM and measurements, and compared them with Intel
// processors over 13.9 billion executions. X87Tests compares them with this computer's x87.
//
// softfpu:
//
// MIT License
//
// Copyright (c) 2026 Roberto Thais
//
// Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
// documentation files (the "Software"), to deal in the Software without restriction, including without limitation
// the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to
// permit persons to whom the Software is furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all copies or substantial portions of the
// Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
// WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
// COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
// OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

using System.Numerics;

namespace OpenNspw;

// A number of the x87's registers as 1.22 leaves it: a 64-bit mantissa with its leading bit set, so that the value is
// Mantissa * 2^Exponent, and a sign; 0 has a mantissa of 0.
internal readonly struct Extended(ulong mantissa, int exponent, bool isNegative)
{
	public ulong Mantissa { get; } = mantissa;
	public int Exponent { get; } = exponent;
	public bool IsNegative { get; } = isNegative;
}

// An exact value of the kernels, (-1)^IsNegative * Significand * 2^(Exponent - 127), with the significand's leading one
// at bit 127; 0 has a significand and an exponent of 0 and is positive.
internal readonly struct Dyadic(bool isNegative, int exponent, UInt128 significand)
{
	public bool IsNegative { get; } = isNegative;
	public int Exponent { get; } = exponent;
	public UInt128 Significand { get; } = significand;

	public static readonly Dyadic Zero = new(false, 0, UInt128.Zero);

	public bool IsZero => Significand == UInt128.Zero;

	// (-1)^negative * integer * 2^exponent.
	public static Dyadic Of(bool negative, UInt128 integer, int exponent)
	{
		if (integer == UInt128.Zero)
			return Zero;
		var shift = (int)UInt128.LeadingZeroCount(integer);
		return new Dyadic(negative, exponent + 127 - shift, integer << shift);
	}

	public static readonly Dyadic One = Of(false, 1, 0);

	// A double, exactly.
	public static Dyadic Of(double value)
	{
		var bits = BitConverter.DoubleToInt64Bits(value);
		var field = (int)((bits >> 52) & 0x7FF);
		var mantissa = (ulong)bits & 0xFFFFFFFFFFFFFUL;
		return field == 0
			? Of(value < 0, mantissa, -1074)
			: Of(value < 0, mantissa | (1UL << 52), field - 1075);
	}

	// The value with the given sign; 0 stays positive.
	public Dyadic Signed(bool negative)
	{
		return new Dyadic(negative && !IsZero, Exponent, Significand);
	}

	public Dyadic Magnitude => Signed(false);

	public Dyadic Negated => Signed(!IsNegative);

	// floor(|value| * 2^power), which must fit in 64 bits.
	public ulong Floor(int power)
	{
		var leading = Exponent + power;
		if (IsZero || leading < 0)
			return 0;
		return (ulong)(Significand >> (127 - leading));
	}

	// Whether |value| > |other|; neither is 0.
	public bool Exceeds(Dyadic other)
	{
		return Exponent != other.Exponent
			? Exponent > other.Exponent
			: Significand > other.Significand;
	}
}

// The leading bits of a result and whether nonzero bits follow (Sticky). A quotient can leave up to 8 low bits of the
// significand undetermined.
internal readonly struct Jammed(Dyadic leading, bool sticky)
{
	public Dyadic Leading { get; } = leading;
	public bool Sticky { get; } = sticky;

	public static implicit operator Jammed(Dyadic value)
	{
		return new Jammed(value, false);
	}

	public bool IsZero => Leading.IsZero;

	// The exact value; the result must have no bits after its leading ones.
	public Dyadic Exact()
	{
		if (Sticky)
			throw new InvalidOperationException("An exact value has bits after its leading ones.");
		return Leading;
	}

	public Jammed Signed(bool negative)
	{
		return new Jammed(Leading.Signed(negative), Sticky);
	}

	public Jammed Negated => Signed(!Leading.IsNegative);

	// The magnitude cut to `bits` significant bits.
	public Dyadic Truncated(int bits)
	{
		var cut = 128 - bits;
		return new Dyadic(Leading.IsNegative, Leading.Exponent, Leading.Significand >> cut << cut);
	}

	// Rounded to `bits` significant bits, to nearest, ties to even.
	public Dyadic Nearest(int bits)
	{
		if (IsZero)
			return Leading;
		var unit = UInt128.One << (128 - bits);
		// Half a unit rounds a midpoint up; one less rounds it down and gives the same result everywhere else.
		var odd = (Leading.Significand & unit) != UInt128.Zero;
		var bias = (unit >> 1) - 1 + (Sticky || odd ? UInt128.One : UInt128.Zero);
		var rounded = Leading.Significand + bias;
		var carry = rounded < Leading.Significand;
		return new Dyadic(
			Leading.IsNegative,
			Leading.Exponent + (carry ? 1 : 0),
			// A carry rounds the significand to the next power of two.
			(rounded & ~(unit - 1)) | (carry ? UInt128.One << 127 : UInt128.Zero)
		);
	}
}

// The x87's fpatan and fcos to 64 bits, by Intel's schedules, and the instructions that take their results.
internal static class X87
{
	// The arithmetic of the kernels (softfpu's dyadic.rs).

	// A kernel constant with a 67-bit significand, high * 2^64 + low, whose leading bit weighs 2^exponent.
	private static Dyadic Constant(bool negative, ulong high, ulong low, int exponent)
	{
		return Dyadic.Of(negative, new UInt128(high, low), exponent - 66);
	}

	private static Dyadic Truncate67(Jammed value)
	{
		return value.Truncated(67);
	}

	private static Dyadic Truncate64(Jammed value)
	{
		return value.Truncated(64);
	}

	private static Dyadic Nearest64(Jammed value)
	{
		return value.Nearest(64);
	}

	// The 256-bit product of a and b, as its high and low halves.
	private static (UInt128 High, UInt128 Low) WideningMultiply(UInt128 a, UInt128 b)
	{
		var word = (UInt128)ulong.MaxValue;
		UInt128 a1 = a >> 64,
			a0 = a & word;
		UInt128 b1 = b >> 64,
			b0 = b & word;
		var high = a1 * b1;
		if (a0 == UInt128.Zero && b0 == UInt128.Zero)
			return (high, UInt128.Zero);
		UInt128 low = a0 * b0,
			crossA = a0 * b1,
			crossB = a1 * b0;
		var middle = (low >> 64) + (crossA & word) + (crossB & word);
		return (
			high + (crossA >> 64) + (crossB >> 64) + (middle >> 64),
			(middle << 64) | (low & word)
		);
	}

	// a * b: the leading 128 bits.
	private static Jammed Multiply(Dyadic a, Dyadic b)
	{
		if (a.IsZero || b.IsZero)
			return Dyadic.Zero;
		var (high, low) = WideningMultiply(a.Significand, b.Significand);
		var exponent = a.Exponent + b.Exponent;
		var (e, significand, rest) =
			high >> 127 == UInt128.One
				? (exponent + 1, high, low)
				: (exponent, (high << 1) | (low >> 127), low << 1);
		return new Jammed(
			new Dyadic(a.IsNegative != b.IsNegative, e, significand),
			rest != UInt128.Zero
		);
	}

	// a / b, for a divisor of at most 68 significant bits, not 0: 120 or 121 bits.
	private static Jammed Divide(Dyadic a, Dyadic b)
	{
		if (b.IsZero || b.Significand << 68 != UInt128.Zero)
			throw new ArgumentOutOfRangeException(nameof(b));
		if (a.IsZero)
			return Dyadic.Zero;
		// Each remainder fits in 68 bits before the 60-bit shift.
		var divisor = b.Significand >> 60;
		var (first, remainder) = UInt128.DivRem(a.Significand, divisor);
		var (second, last) = UInt128.DivRem(remainder << 60, divisor);
		var quotient = (first << 60) + second;
		var shift = (int)UInt128.LeadingZeroCount(quotient);
		return new Jammed(
			new Dyadic(
				a.IsNegative != b.IsNegative,
				a.Exponent - b.Exponent + 7 - shift,
				quotient << shift
			),
			last != UInt128.Zero
		);
	}

	// a + b, aligned on the larger, which must be exact in at most 127 bits.
	private static Jammed Add(Jammed a, Jammed b)
	{
		if (a.IsZero)
			return b;
		if (b.IsZero)
			return a;
		var (large, small) = b.Leading.Exceeds(a.Leading) ? (b, a) : (a, b);
		if (large.Sticky || (large.Leading.Significand & 1) != UInt128.Zero)
			throw new InvalidOperationException("The larger addend is not exact in 127 bits.");
		// The window holds the larger operand's leading bit at bit 126; bit 127 stays free for a carry.
		var distance = (int)
			Math.Min((long)large.Leading.Exponent - small.Leading.Exponent + 1, 128);
		var (shifted, discarded) =
			distance == 128
				? (UInt128.Zero, true)
				: (
					small.Leading.Significand >> distance,
					small.Leading.Significand << (128 - distance) != UInt128.Zero
				);
		var sticky = discarded || small.Sticky;
		var window = large.Leading.Significand >> 1;
		var sum =
			large.Leading.IsNegative == small.Leading.IsNegative
				? window + shifted
				// The extra unit, for the fraction discarded.
				: window - shifted - (sticky ? UInt128.One : UInt128.Zero);
		return new Jammed(
			Dyadic.Of(large.Leading.IsNegative, sum, large.Leading.Exponent - 126),
			sticky
		);
	}

	private static Jammed Subtract(Dyadic a, Dyadic b)
	{
		return Add(a, b.Negated);
	}

	// Polynomials (softfpu's polynomial.rs): from the highest coefficient to the lowest, each step cuts the product to 67
	// bits and rounds the sum to 64.
	private static Dyadic Horner(ReadOnlySpan<Dyadic> ascending, Dyadic q)
	{
		var p = ascending[^1];
		for (var i = ascending.Length - 2; i >= 0; i--)
			p = Nearest64(Add(Truncate67(Multiply(p, q)), ascending[i]));
		return p;
	}

	// Every other coefficient, from the first given.
	private static Dyadic[] Every2(Dyadic[] coefficients, int first)
	{
		var picked = new Dyadic[(coefficients.Length - first + 1) / 2];
		for (var i = 0; i < picked.Length; i++)
			picked[i] = coefficients[first + 2 * i];
		return picked;
	}

	// The chains of the even and odd coefficients in q2, the even one times q, the odd one times q2, summed; the caller
	// rounds.
	private static Jammed Split(Dyadic[] even, Dyadic[] odd, Dyadic q, Dyadic q2)
	{
		return Add(
			Truncate67(Multiply(Horner(even, q2), q)),
			Truncate67(Multiply(Horner(odd, q2), q2))
		);
	}

	// fcos (softfpu's trigonometric.rs).

	// π/2 in units of 2^-66, to 67 bits.
	private static readonly UInt128 HalfPiUnits = new(0x6, 0x487ED511_0B4611A6);

	// Coefficients of (sin(r) - r) / r and (cos(r) - 1) / r² in r², lowest degree first.
	private static readonly Dyadic[] Sine =
	[
		Constant(true, 0x5, 0x55555555_55555555, -3),
		Constant(false, 0x4, 0x44444444_44443E35, -7),
		Constant(true, 0x6, 0x80680680_6773C774, -13),
		Constant(false, 0x5, 0xC778E94F_50956D70, -19),
		Constant(true, 0x6, 0xB991122E_FA0532F0, -26),
		Constant(false, 0x5, 0x8303F026_14D5E4D8, -33),
	];

	private static readonly Dyadic[] Cosine =
	[
		Constant(true, 0x7, 0xFFFFFFFF_FFFFFFFE, -2),
		Constant(false, 0x5, 0x55555555_55554277, -5),
		Constant(true, 0x5, 0xB05B05B0_5A18A1BA, -10),
		Constant(false, 0x6, 0x80680675_B559F2CF, -16),
		Constant(true, 0x4, 0x9F93AF61_F5349300, -22),
		Constant(false, 0x4, 0x7A4F2483_514C1AF8, -29),
	];

	private static readonly Dyadic[] SineEven = Every2(Sine, 0);
	private static readonly Dyadic[] SineOdd = Every2(Sine, 1);
	private static readonly Dyadic[] CosineEven = Every2(Cosine, 0);
	private static readonly Dyadic[] CosineOdd = Every2(Cosine, 1);

	// The same two series for the distance d to a table point.
	private static readonly Dyadic[] SineNear =
	[
		Constant(true, 0x5, 0x55555555_55555445, -3),
		Constant(false, 0x4, 0x44444444_43A3FDB6, -7),
		Constant(true, 0x6, 0x8068060B_2044E9AE, -13),
		Constant(false, 0x5, 0xC75716E6_0F321240, -19),
	];

	private static readonly Dyadic[] CosineNear =
	[
		Constant(true, 0x7, 0xFFFFFFFF_FFFFFA28, -2),
		Constant(false, 0x5, 0x55555555_539CFAE6, -5),
		Constant(true, 0x5, 0xB05B050F_31B2E713, -10),
		Constant(false, 0x6, 0x803988D5_6E3BFF10, -16),
	];

	// Sines and cosines at the midpoints, in units of 1/64; the upper binade first.
	private static readonly Dyadic[] SinePoints =
	[
		Constant(false, 0x4, 0x4434312D_A70EDD92, -1),
		Constant(false, 0x5, 0x13ACE073_CE1AAC13, -1),
		Constant(false, 0x5, 0xCEDDA037_A95DF6EE, -1),
		Constant(false, 0x6, 0x72DAA6EF_3992B586, -1),
		Constant(false, 0x4, 0x70DF5931_AE1D9460, -2),
		Constant(false, 0x5, 0x646F27E8_BD65CBE4, -2),
		Constant(false, 0x6, 0x529AFA7D_51B12963, -2),
		Constant(false, 0x7, 0x3A74B8F5_2947B682, -2),
	];

	private static readonly Dyadic[] CosinePoints =
	[
		Constant(false, 0x6, 0xC4741058_A93188EF, -1),
		Constant(false, 0x6, 0x2EC41697_72401864, -1),
		Constant(false, 0x5, 0x806149BD_58F7D46D, -1),
		Constant(false, 0x4, 0xBC044C99_08390C72, -1),
		Constant(false, 0x7, 0xAF8853DD_BBE9EFD0, -1),
		Constant(false, 0x7, 0x882FD26B_35B03D34, -1),
		Constant(false, 0x7, 0x594FC1CF_900FE89E, -1),
		Constant(false, 0x7, 0x2316FE33_86A10D5A, -1),
	];

	// N mod 4 and the exact signed remainder after subtracting N times the stored π/2, for the nearest integer N.
	private static (int Quadrant, Dyadic Remainder) Reduce(Dyadic x)
	{
		if (x.Exponent < -1)
			return (0, x);
		var remainder = x.Significand >> 64;
		var quotient = 0UL;
		var shift = x.Exponent + 3;
		while (shift > 0)
		{
			var step = Math.Min(shift, 60);
			remainder <<= step;
			quotient = (quotient << step) + (ulong)(remainder / HalfPiUnits);
			remainder %= HalfPiUnits;
			shift -= step;
		}

		var quadrant = (int)(quotient & 3);
		return remainder << 1 < HalfPiUnits
			? (quadrant, Dyadic.Of(false, remainder, -66))
			: ((quadrant + 1) & 3, Dyadic.Of(true, HalfPiUnits - remainder, -66));
	}

	// q = a² to 67 bits, and q² from q and q to 64 bits, to 67.
	private static (Dyadic Q, Dyadic Q2) Squares(Dyadic a)
	{
		var q = Truncate67(Multiply(a, a));
		return (q, Truncate67(Multiply(q, Truncate64(q))));
	}

	// sin(a) and cos(a) for 0 < a < 1/4.
	private static Jammed SplitSine(Dyadic a)
	{
		var (q, q2) = Squares(a);
		return Add(a, Truncate67(Multiply(Nearest64(Split(SineEven, SineOdd, q, q2)), a)));
	}

	private static Jammed SplitCosine(Dyadic a)
	{
		var (q, q2) = Squares(a);
		return Add(Dyadic.One, Truncate67(Split(CosineEven, CosineOdd, q, q2)));
	}

	// p + p·(cos(d) - 1) + q·s, each product and their sum cut to 67 bits.
	private static Jammed SumNear(Dyadic p, Dyadic q, Dyadic cosineDeltaMinusOne, Dyadic s)
	{
		return Add(
			p,
			Truncate67(
				Add(Truncate67(Multiply(p, cosineDeltaMinusOne)), Truncate67(Multiply(q, s)))
			)
		);
	}

	// sin(a) or cos(a) from the table's midpoint b and d = a - b, for 1/4 <= a < 1: sin(b + d) = sin(b) + sin(b)·(cos(d)
	// - 1) + cos(b)·sin(d), cos(b + d) = cos(b) + cos(b)·(cos(d) - 1) - sin(b)·sin(d).
	private static Jammed Near(Dyadic a, bool cosine)
	{
		// The interval's width doubles at 1/2.
		int index;
		ulong point;
		if (a.Exponent < -1)
		{
			var interval = a.Floor(4);
			(index, point) = ((int)interval, 4 * interval + 2);
		}
		else
		{
			var interval = a.Floor(3);
			(index, point) = ((int)interval - 4, 8 * interval + 4);
		}

		// a and the point share a binade, so the difference is exact.
		var d = Subtract(a, Dyadic.Of(false, point, -6)).Exact();
		var distance = d.Magnitude;
		var q = Truncate67(Multiply(distance, distance));
		var cosineDeltaMinusOne = Nearest64(Multiply(Horner(CosineNear, q), q));
		var tail = Truncate67(Multiply(Truncate67(Multiply(Horner(SineNear, q), q)), distance));
		var sineDelta = Nearest64(Add(distance, tail)).Signed(d.IsNegative);
		return cosine
			? SumNear(
				CosinePoints[index],
				SinePoints[index],
				cosineDeltaMinusOne,
				sineDelta.Negated
			)
			: SumNear(SinePoints[index], CosinePoints[index], cosineDeltaMinusOne, sineDelta);
	}

	// cos(x) for 2^-68 <= |x| < 2^63: with S = sin(r) and C = cos(r), cos|x| is C, -S, -C or S by quadrant.
	private static Jammed CosineOf(Dyadic x)
	{
		var (quadrant, r) = Reduce(x.Magnitude);
		var a = r.Magnitude;
		var selected = (quadrant + 1) & 3;
		var (value, negative) = ((selected & 1) == 0, a.Exponent >= -2) switch
		{
			(true, true) => (Near(a, false), r.IsNegative),
			(false, true) => (Near(a, true), false),
			(true, false) => (SplitSine(a), r.IsNegative),
			(false, false) => (SplitCosine(a), false),
		};
		return value.Signed(negative ^ ((selected & 2) != 0));
	}

	// sin(x) for 2^-68 <= |x| < 2^63: sin|x| is S, C, -S or -C by quadrant, with the sign of x.
	private static Jammed SineOf(Dyadic x)
	{
		var (quadrant, r) = Reduce(x.Magnitude);
		var a = r.Magnitude;
		var (value, negative) = ((quadrant & 1) == 0, a.Exponent >= -2) switch
		{
			(true, true) => (Near(a, false), r.IsNegative),
			(false, true) => (Near(a, true), false),
			(true, false) => (SplitSine(a), r.IsNegative),
			(false, false) => (SplitCosine(a), false),
		};
		return value.Signed(negative ^ ((quadrant & 2) != 0) ^ x.IsNegative);
	}

	// fpatan (softfpu's arctangent.rs).

	// The stored π in units of 2^-66, and its quarter multiples from the same integer.
	private static readonly UInt128 PiUnits = new(0xC, 0x90FDAA22_168C234C);
	private static readonly Dyadic Pi = Dyadic.Of(false, PiUnits, -66);
	private static readonly Dyadic HalfPi = Dyadic.Of(false, PiUnits, -67);

	// Coefficients of (atan(u) - u) / u³ in u², lowest degree first, for the table, and with six for the direct path.
	private static readonly Dyadic[] AtanNear =
	[
		Constant(true, 0x5, 0x55555555_555535F0, -2),
		Constant(false, 0x6, 0x66666666_4208B016, -3),
		Constant(true, 0x4, 0x92491E06_53AC37B8, -3),
		Constant(false, 0x7, 0x1B83F413_3889B2F0, -4),
	];

	private static readonly Dyadic[] AtanDirect =
	[
		Constant(true, 0x5, 0x55555555_55555543, -2),
		Constant(false, 0x6, 0x66666666_66616B73, -3),
		Constant(true, 0x4, 0x92492492_0FCA4493, -3),
		Constant(false, 0x7, 0x1C71C4BE_6F662C91, -4),
		Constant(true, 0x5, 0xD16E0BDE_0B12EEE8, -4),
		Constant(false, 0x4, 0xE403BE3E_3C725AA0, -4),
	];

	private static readonly Dyadic[] AtanNearEvenHigher = Every2(AtanNear, 2);
	private static readonly Dyadic[] AtanNearOddHigher = Every2(AtanNear, 3);
	private static readonly Dyadic[] AtanDirectEvenHigher = Every2(AtanDirect, 2);
	private static readonly Dyadic[] AtanDirectOddHigher = Every2(AtanDirect, 3);

	// atan(k/32) for k = 2, 3, ..., 32.
	private static readonly Dyadic[] Angles =
	[
		Constant(false, 0x7, 0xFD56EDCB_3F7A71B6, -5),
		Constant(false, 0x5, 0xFB860980_BC43A305, -4),
		Constant(false, 0x7, 0xF56EA6AB_0BDB7196, -4),
		Constant(false, 0x4, 0xF5BBBA31_989B161A, -3),
		Constant(false, 0x5, 0xEE5ED2F3_96C089A4, -3),
		Constant(false, 0x6, 0xE435D4A4_98288118, -3),
		Constant(false, 0x7, 0xD6DD7E4B_203758AB, -3),
		Constant(false, 0x4, 0x62FD68C2_FC5E0986, -2),
		Constant(false, 0x4, 0xD89DCDC1_FAF2F34E, -2),
		Constant(false, 0x5, 0x4C2B6654_735276D5, -2),
		Constant(false, 0x5, 0xBD865079_37BC239C, -2),
		Constant(false, 0x6, 0x2C934E52_86C95B6D, -2),
		Constant(false, 0x6, 0x993BB0F3_08FF2DB2, -2),
		Constant(false, 0x7, 0x036D3253_B27BE33E, -2),
		Constant(false, 0x7, 0x6B19C158_6ED3DA2B, -2),
		Constant(false, 0x7, 0xD03742D5_0505F2E3, -2),
		Constant(false, 0x4, 0x195FA536_CC33F152, -1),
		Constant(false, 0x4, 0x495766FE_F4AA3DA8, -1),
		Constant(false, 0x4, 0x7802EAF7_BFACFCDB, -1),
		Constant(false, 0x4, 0xA563964C_238C37B1, -1),
		Constant(false, 0x4, 0xD17C0733_8DEED102, -1),
		Constant(false, 0x4, 0xFC4FEE27_A5BD0F68, -1),
		Constant(false, 0x5, 0x25E3E8C9_A7B84921, -1),
		Constant(false, 0x5, 0x4E3D5EE2_4187AE45, -1),
		Constant(false, 0x5, 0x756261C5_A6C60401, -1),
		Constant(false, 0x5, 0x9B598E48_F821B48B, -1),
		Constant(false, 0x5, 0xC029F15E_118CF39E, -1),
		Constant(false, 0x5, 0xE3DAEF57_4C579407, -1),
		Constant(false, 0x6, 0x06742DC5_62933204, -1),
		Constant(false, 0x6, 0x27FD7FD5_FC7DEAA4, -1),
		Constant(false, 0x6, 0x487ED511_0B4611A6, -1),
	];

	// The direct path (1) for a ratio up to 3/64, or the nearest table point k, ties to the lower.
	private static int NearestPoint(Dyadic numerator, Dyadic denominator)
	{
		// Below 2^-7 the ratio is under 3/64.
		var gap = denominator.Exponent - numerator.Exponent;
		if (gap > 7)
			return 1;
		// 64n/d rounded up to an integer, then its integer half.
		var scaled = numerator.Significand >> 58;
		var divisor = denominator.Significand >> 64 << gap;
		var (quotient, remainder) = UInt128.DivRem(scaled, divisor);
		var k = (int)((quotient + (remainder != UInt128.Zero ? UInt128.One : UInt128.Zero)) / 2);
		return Math.Clamp(k, 1, 32);
	}

	// One parity's coefficients as a polynomial in q2, its lowest one and the chain of the others, but its last sum, which
	// the caller rounds.
	private static Jammed Half(Dyadic lowest, Dyadic[] higher, Dyadic q2)
	{
		return Add(Truncate67(Multiply(Horner(higher, q2), q2)), lowest);
	}

	// atan(a) - a for a positive 67-bit a, from four coefficients or six (isDirect).
	private static Dyadic Tail(
		Dyadic a,
		Dyadic[] coefficients,
		Dyadic[] evenHigher,
		Dyadic[] oddHigher,
		bool isDirect
	)
	{
		var q = Nearest64(Multiply(a, Truncate64(a)));
		var w = Truncate67(Multiply(q, a));
		var q2 = Truncate67(Multiply(q, q));
		var even = Truncate67(Half(coefficients[0], evenHigher, q2));
		// The odd half keeps 67 bits with six coefficients and 64 with four.
		var oddSum = Half(coefficients[1], oddHigher, q2);
		var odd = isDirect ? Truncate67(oddSum) : Nearest64(oddSum);
		return Truncate67(Multiply(Nearest64(Add(even, Truncate67(Multiply(odd, q)))), w));
	}

	// atan(n/d) for a ratio up to 3/64.
	private static Jammed Direct(Dyadic numerator, Dyadic denominator)
	{
		var t = Truncate67(Divide(numerator, denominator));
		// No series for a ratio below 2^-40.
		if (t.Exponent <= -41)
			return t;
		return Add(t, Tail(t, AtanDirect, AtanDirectEvenHigher, AtanDirectOddHigher, true));
	}

	// atan(n/d) from the table point b = k/32: atan(b) + atan((n - bd)/(d + bn)).
	private static Jammed Table(Dyadic numerator, Dyadic denominator, int k)
	{
		var b = Dyadic.Of(false, (UInt128)k, -5);
		var n = Subtract(numerator, Multiply(b, denominator).Exact()).Exact();
		var u = Truncate67(
			Divide(n.Magnitude, Truncate67(Add(denominator, Multiply(b, numerator).Exact())))
		);
		var correction = Truncate67(
			Add(u, Tail(u, AtanNear, AtanNearEvenHigher, AtanNearOddHigher, false))
		);
		return Add(Angles[k - 2], correction.Signed(n.IsNegative));
	}

	// The magnitude of the angle of (x, y), from 0 to π, for x and y finite and not 0.
	private static Jammed AngleOf(Dyadic x, Dyadic y)
	{
		var (ax, ay) = (x.Magnitude, y.Magnitude);
		var steep = ay.Exceeds(ax);
		var (numerator, denominator) = steep ? (ax, ay) : (ay, ax);
		var k = NearestPoint(numerator, denominator);
		var a = k == 1 ? Direct(numerator, denominator) : Table(numerator, denominator, k);
		return (steep, x.IsNegative) switch
		{
			(false, false) => a,
			(false, true) => Subtract(Pi, Truncate67(a)),
			(true, false) => Subtract(HalfPi, Truncate67(a)),
			(true, true) => Add(HalfPi, Truncate67(a)),
		};
	}

	// A kernel's result rounded to 64 bits, to nearest, as the register gets it.
	private static Extended Deliver(Jammed value)
	{
		var rounded = value.Nearest(64);
		if (rounded.IsZero)
			return new Extended(0, 0, rounded.IsNegative);
		return new Extended(
			(ulong)(rounded.Significand >> 64),
			rounded.Exponent - 63,
			rounded.IsNegative
		);
	}

	// fpatan(y, x): the angle of (x, y) in radians, with the sign of y, for doubles.
	public static Extended Fpatan(double y, double x)
	{
		if (y == 0)
			return x < 0 || (x == 0 && double.IsNegative(x))
				? Deliver(Pi.Signed(double.IsNegative(y)))
				: new Extended(0, 0, double.IsNegative(y));
		if (x == 0)
			return Deliver(HalfPi.Signed(y < 0));
		return Deliver(AngleOf(Dyadic.Of(x), Dyadic.Of(y)).Signed(y < 0));
	}

	// fcos(x) for a double below 2^63.
	public static Extended Fcos(double x)
	{
		// 1 for 0 and for an angle below 2^-68.
		if (x == 0 || Math.Abs(x) < Math.ScaleB(1, -68))
			return new Extended(1UL << 63, -63, false);
		return Deliver(CosineOf(Dyadic.Of(x)));
	}

	// fsin(x) for a double below 2^63.
	public static Extended Fsin(double x)
	{
		// x itself for 0, with its sign, and for an angle below 2^-68.
		if (x == 0)
			return new Extended(0, 0, double.IsNegative(x));
		if (Math.Abs(x) < Math.ScaleB(1, -68))
			return Deliver(Dyadic.Of(x));
		return Deliver(SineOf(Dyadic.Of(x)));
	}

	// The instructions that take the register, which round their own result once, to 53 bits; the other operand is a
	// double or another such register.

	private static (ulong Mantissa, int Exponent) Decompose(double value)
	{
		var bits = BitConverter.DoubleToInt64Bits(Math.Abs(value));
		var exponent = (int)(bits >> 52);
		var mantissa = (ulong)bits & 0xFFFFFFFFFFFFFUL;
		return exponent == 0 ? (mantissa, -1074) : (mantissa | (1UL << 52), exponent - 1075);
	}

	// A double, exactly, as fld gives it to a register.
	public static Extended Load(double value)
	{
		if (value == 0)
			return new Extended(0, 0, double.IsNegative(value));
		var (mantissa, exponent) = Decompose(value);
		var shift = BitOperations.LeadingZeroCount(mantissa);
		return new Extended(mantissa << shift, exponent - shift, value < 0);
	}

	// value * 2^exponent rounded to 53 bits, ties to even, with the bits below value as a sticky bit. The results 1.22
	// rounds are far from a double's limits, which this does not handle.
	private static double RoundToDouble(UInt128 value, int exponent, bool sticky)
	{
		var length = 128 - (int)UInt128.LeadingZeroCount(value);
		var shift = length - 53;
		if (shift <= 0)
			return Math.ScaleB((double)(ulong)value, exponent);

		var mantissa = (ulong)(value >> shift);
		var rest = value & ((UInt128.One << shift) - 1);
		var half = UInt128.One << (shift - 1);
		if (rest > half || (rest == half && (sticky || (mantissa & 1) != 0)))
			mantissa++;
		return Math.ScaleB((double)mantissa, exponent + shift);
	}

	// The register rounded to a double: fst.
	public static double Round(Extended value)
	{
		var rounded = RoundToDouble(value.Mantissa, value.Exponent, false);
		return value.IsNegative ? -rounded : rounded;
	}

	// value * factor: fmul.
	public static double Multiply(Extended value, Extended factor)
	{
		var negative = value.IsNegative != factor.IsNegative;
		if (value.Mantissa == 0 || factor.Mantissa == 0)
			return negative ? -0.0 : 0.0;
		var product = RoundToDouble(
			(UInt128)value.Mantissa * factor.Mantissa,
			value.Exponent + factor.Exponent,
			false
		);
		return negative ? -product : product;
	}

	// value * factor: fmul with a double in memory.
	public static double Multiply(Extended value, double factor)
	{
		return Multiply(value, Load(factor));
	}

	// value + addend: fadd.
	public static double Add(Extended value, Extended addend)
	{
		if (value.Mantissa == 0 && addend.Mantissa == 0)
			return value.IsNegative && addend.IsNegative ? -0.0 : 0.0;
		if (addend.Mantissa == 0)
			return Round(value);
		if (value.Mantissa == 0)
			return Round(addend);

		// The larger moved up by at most 62 bits, which keeps it in 128, and the smaller down by the rest, its bits shifted
		// out kept as a sticky bit: they lie far below the 53 bits the result keeps.
		var (large, small) = value.Exponent >= addend.Exponent ? (value, addend) : (addend, value);
		var distance = large.Exponent - small.Exponent;
		var up = Math.Min(distance, 62);
		var down = distance - up;
		var largeBits = (UInt128)large.Mantissa << up;
		var smallBits = (UInt128)small.Mantissa;
		var sticky = false;
		if (down > 0)
		{
			sticky = down >= 128 || (smallBits & ((UInt128.One << down) - 1)) != UInt128.Zero;
			smallBits = down >= 128 ? UInt128.Zero : smallBits >> down;
		}

		UInt128 sum;
		bool negative;
		if (large.IsNegative == small.IsNegative)
			(sum, negative) = (largeBits + smallBits, large.IsNegative);
		else if (sticky)
			// The fraction shifted out is taken from one more unit, and stays below it.
			(sum, negative) = (largeBits - smallBits - UInt128.One, large.IsNegative);
		else if (largeBits >= smallBits)
			(sum, negative) = (largeBits - smallBits, large.IsNegative);
		else
			(sum, negative) = (smallBits - largeBits, small.IsNegative);
		if (sum == UInt128.Zero)
			return 0.0;
		var result = RoundToDouble(sum, large.Exponent - up, sticky);
		return negative ? -result : result;
	}

	// value + addend: fadd with a double in memory.
	public static double Add(Extended value, double addend)
	{
		return Add(value, Load(addend));
	}

	// dividend / divisor: fdiv and fdivr; the divisor is not 0.
	public static double Divide(Extended dividend, Extended divisor)
	{
		var negative = dividend.IsNegative != divisor.IsNegative;
		if (dividend.Mantissa == 0)
			return negative ? -0.0 : 0.0;
		// Both mantissas have their leading bit set, so that the quotient keeps at least 63 bits, and the remainder is a
		// sticky bit.
		const int Shift = 63;
		var (quotient, remainder) = UInt128.DivRem(
			(UInt128)dividend.Mantissa << Shift,
			divisor.Mantissa
		);
		var result = RoundToDouble(
			quotient,
			dividend.Exponent - Shift - divisor.Exponent,
			remainder != UInt128.Zero
		);
		return negative ? -result : result;
	}

	// dividend / divisor: fdivr of a double by the register.
	public static double Divide(double dividend, Extended divisor)
	{
		return Divide(Load(dividend), divisor);
	}

	// -1, 0 or 1 as left is below, equal to or above right: fcom.
	public static int Compare(Extended left, Extended right)
	{
		if (left.Mantissa == 0 && right.Mantissa == 0)
			return 0;
		if (left.Mantissa == 0)
			return right.IsNegative ? 1 : -1;
		if (right.Mantissa == 0 || left.IsNegative != right.IsNegative)
			return left.IsNegative ? -1 : 1;
		var magnitude =
			left.Exponent != right.Exponent
				? left.Exponent.CompareTo(right.Exponent)
				: left.Mantissa.CompareTo(right.Mantissa);
		return left.IsNegative ? -magnitude : magnitude;
	}
}
