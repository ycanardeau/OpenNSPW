namespace OpenNspw;

// X87's doubles, fpatan times a double and a double over fcos, mostly without X87, which takes some 400 to 500 ns a call
// (docs/X87Emulation.md). The exact arc tangent or cosine is estimated as the sum of two doubles, to about 2^-62 of it,
// and the register is as close to it: where the estimate lies farther than 2^-59 of it from every midpoint between two
// doubles, both round to the same double, and the estimate gives it; elsewhere, in about one call in 50, X87 does. The
// operations and FusedMultiplyAdd round correctly, so the estimates are the same everywhere.
internal static class X87Shortcut
{
	// The estimate's error and the register's, relative to the value, with a margin: X87ShortcutTests checks 2^-61.
	private static readonly double Margin = Math.ScaleB(1, -59);

	// The sum of two doubles, exactly, as the nearest double and the error.
	private static (double Hi, double Lo) TwoSum(double a, double b)
	{
		var sum = a + b;
		var other = sum - a;
		return (sum, (a - (sum - other)) + (b - other));
	}

	// The same for |a| >= |b|.
	private static (double Hi, double Lo) FastTwoSum(double a, double b)
	{
		var sum = a + b;
		return (sum, b - (sum - a));
	}

	// The product of two doubles, exactly, as the nearest double and the error.
	private static (double Hi, double Lo) TwoProduct(double a, double b)
	{
		var product = a * b;
		return (product, Math.FusedMultiplyAdd(a, b, -product));
	}

	// c + a, each the sum of two doubles, for |c| > |a|.
	private static (double Hi, double Lo) Add(double cHi, double cLo, double aHi, double aLo)
	{
		var (sum, error) = TwoSum(cHi, aHi);
		return FastTwoSum(sum, error + cLo + aLo);
	}

	// Whether every value within the margin of hi + lo rounds to hi: hi + lo lies that far inside hi's interval, whose
	// half-width is half the gap to the next double on lo's side.
	private static bool Decides(double hi, double lo)
	{
		var magnitude = Math.Abs(hi);
		var gap =
			(hi < 0 ? -lo : lo) >= 0
				? Math.BitIncrement(magnitude) - magnitude
				: magnitude - Math.BitDecrement(magnitude);
		return Math.Abs(lo) + magnitude * Margin < gap / 2;
	}

	// Away from 0, infinities, NaNs and the subnormals that the estimates' small terms would reach.
	private static bool IsOrdinary(double value)
	{
		return Math.Abs(value) is >= 1e-75 and <= 1e75;
	}

	// atan(k/16) for k = 0 to 16, each as the sum of two doubles.
	private static readonly (double Hi, double Lo)[] ArcTangents =
	[
		(0.0, 0.0),
		(0.06241880999595735, -1.5490756308295046e-18),
		(0.12435499454676144, -3.1253241424539383e-18),
		(0.18534794999569476, 4.180692268843079e-18),
		(0.24497866312686414, 1.0698755618734451e-17),
		(0.3028848683749714, -1.1010827903001369e-17),
		(0.35877067027057225, -2.4623815582638635e-17),
		(0.4124104415973873, -1.587652227770689e-17),
		(0.4636476090008061, 2.2698777452961687e-17),
		(0.5123894603107377, -2.5462781472855804e-17),
		(0.5585993153435624, -5.4556305485916264e-18),
		(0.6022873461349642, 2.950430737228402e-17),
		(0.6435011087932844, 1.5834785051444286e-17),
		(0.6823165548747481, 6.943223671560008e-18),
		(0.7188299996216245, -2.1478388444456983e-17),
		(0.7531512809621944, -2.4256934659182068e-17),
		(0.7853981633974483, 3.061616997868383e-17),
	];

	// atan(u) - u for |u| <= 1/32: u³ times a series in u², whose next term is below 2^-74 of u.
	private static double ArcTangentTail(double u)
	{
		var t = u * u;
		return u
			* t
			* (
				-1.0 / 3
				+ t * (1.0 / 5 + t * (-1.0 / 7 + t * (1.0 / 9 + t * (-1.0 / 11 + t * (1.0 / 13)))))
			);
	}

	// atan(n/d) for 0 < n <= d, from the nearest b = k/16: atan(b) + atan(u), u = (n/d - b) / (1 + b·n/d).
	private static (double Hi, double Lo) OctantArcTangent(double n, double d)
	{
		// n/d as two doubles, with the remainder that the fused multiply-add leaves exact.
		var z = n / d;
		var zLo = Math.FusedMultiplyAdd(-z, d, n) / d;
		var k = (int)Math.Round(z * 16);
		var b = k / 16.0;
		// z is within a factor of 2 of b, or b is 0, so z - b is exact.
		var (numerator, numeratorLo) = TwoSum(z - b, zLo);
		var (product, productLo) = TwoProduct(b, z);
		var (denominator, denominatorLo) = TwoSum(1, product);
		denominatorLo += productLo + b * zLo;
		// u as a quotient and the quotient of its remainder, which is exact to the first's product.
		var u = numerator / denominator;
		var (back, backLo) = TwoProduct(u, denominator);
		var uLo = ((numerator - back) - backLo + numeratorLo - u * denominatorLo) / denominator;
		var (angle, angleLo) = ArcTangents[k];
		var (sum, error) = TwoSum(angle, u);
		return FastTwoSum(sum, error + angleLo + uLo + ArcTangentTail(u));
	}

	// The x87's π and π/2, to 68 and 67 bits (X87.PiUnits), exactly, each as the sum of two doubles.
	private const double PiHi = 3.141592653589793;
	private const double PiLo = 1.2246063538223773e-16;
	private const double HalfPiHi = 1.5707963267948966;
	private const double HalfPiLo = 6.123031769111886e-17;

	// fpatan(y, x) for ordinary x and y, as two doubles: the octant's arc tangent, put back with the x87's π and π/2, as
	// fpatan does.
	internal static (double Hi, double Lo) ArcTangent(double y, double x)
	{
		var (ax, ay) = (Math.Abs(x), Math.Abs(y));
		var steep = ay > ax;
		var (a, aLo) = steep ? OctantArcTangent(ax, ay) : OctantArcTangent(ay, ax);
		var (hi, lo) = (steep, x < 0) switch
		{
			(false, false) => (a, aLo),
			(false, true) => Add(PiHi, PiLo, -a, -aLo),
			(true, false) => Add(HalfPiHi, HalfPiLo, -a, -aLo),
			(true, true) => Add(HalfPiHi, HalfPiLo, a, aLo),
		};
		return y < 0 ? (-hi, -lo) : (hi, lo);
	}

	// X87.Multiply(X87.Fpatan(y, x), factor).
	public static double MultiplyArcTangent(double y, double x, double factor)
	{
		if (IsOrdinary(y) && IsOrdinary(x) && IsOrdinary(factor))
		{
			var (angle, angleLo) = ArcTangent(y, x);
			var (product, productLo) = TwoProduct(angle, factor);
			var (hi, lo) = FastTwoSum(product, productLo + angleLo * factor);
			if (Decides(hi, lo))
				return hi;
		}
		return X87.Multiply(X87.Fpatan(y, x), factor);
	}

	// sin(k/16) and cos(k/16) for k = 0 to 13, each as the sum of two doubles.
	private static readonly (double SinHi, double SinLo, double CosHi, double CosLo)[] Points =
	[
		(0.0, 0.0, 1.0, 0.0),
		(0.0624593178423802, -2.040259504585711e-18, 0.9980475107000991, 3.3232291674141346e-17),
		(0.12467473338522769, -2.925947496057858e-18, 0.992197667229329, 4.754870575189364e-17),
		(0.18640329676226988, 2.3493796901281573e-18, 0.9824733131012553, -3.919920375420088e-17),
		(0.24740395925452294, -7.53102495590706e-18, 0.9689124217106447, 5.071436662403936e-17),
		(0.30743851458038085, 1.1004366442765296e-19, 0.9515679480481722, -3.8614834675674123e-17),
		(0.36627252908604757, -9.938814562106524e-18, 0.9305076219123143, 4.488760003328074e-18),
		(0.42367625720393803, -2.331800700068871e-17, 0.9058136834259364, 4.2864666490805214e-17),
		(0.479425538604203, -5.103969860556013e-18, 0.8775825618903728, -4.2623149864279997e-17),
		(0.5333026735360201, 5.129318115032044e-17, 0.8459244992310679, 1.549506647350329e-17),
		(0.5850972729404622, -5.4883972461161805e-17, 0.8109631195052179, -3.091333486122179e-17),
		(0.6346070800152693, -3.4568582392624965e-17, 0.7728349461524715, 4.231014921891023e-17),
		(0.6816387600233341, 4.410467313197903e-17, 0.7316888688738209, -1.0475824306512768e-17),
		(0.7260086552607126, -1.573621815339587e-17, 0.6876855622205048, 3.5430696752823923e-17),
	];

	// sin(a) or cos(a) for 0 <= a <= 0.8, a as two doubles, from the nearest b = k/16 and d = a - b: sin(b + d) = sin b +
	// sin b·(cos d - 1) + cos b·sin d, cos(b + d) = cos b + cos b·(cos d - 1) - sin b·sin d.
	private static (double Hi, double Lo) SineOrCosine(double a, double aLo, bool cosine)
	{
		var k = (int)Math.Round(a * 16);
		// a is within a factor of 2 of k/16, or k is 0, so a - k/16 is exact.
		var (d, dLo) = TwoSum(a - k / 16.0, aLo);
		var t = d * d;
		// sin d - d and cos d - 1 + d²/2, series in d² whose next terms are below 2^-80 and 2^-89.
		var sineLo =
			dLo + d * t * (-1.0 / 6 + t * (1.0 / 120 + t * (-1.0 / 5040 + t * (1.0 / 362880))));
		var (square, squareLo) = TwoProduct(d, d);
		var cosineMinusOne = -square / 2;
		var cosineMinusOneLo =
			-(squareLo + 2 * d * dLo) / 2
			+ t * t * (1.0 / 24 + t * (-1.0 / 720 + t * (1.0 / 40320 + t * (-1.0 / 3628800))));
		var (s, sLo, c, cLo) = Points[k];
		if (cosine)
		{
			var (product, productLo) = TwoProduct(s, d);
			var rest =
				-productLo
				- s * sineLo
				- sLo * d
				+ c * cosineMinusOne
				+ c * cosineMinusOneLo
				+ cLo * cosineMinusOne;
			var (sum, error) = TwoSum(c, -product);
			return FastTwoSum(sum, error + cLo + rest);
		}
		else
		{
			var (product, productLo) = TwoProduct(c, d);
			var rest =
				productLo
				+ c * sineLo
				+ cLo * d
				+ s * cosineMinusOne
				+ s * cosineMinusOneLo
				+ sLo * cosineMinusOne;
			var (sum, error) = TwoSum(s, product);
			return FastTwoSum(sum, error + sLo + rest);
		}
	}

	// fcos(x) for 0 <= x < π/2, as two doubles: cos x up to π/4, and above, sin(π/2 - x) with the x87's π/2, by which
	// fcos reduces its argument.
	internal static (double Hi, double Lo) Cosine(double x)
	{
		if (x <= Math.PI / 4)
			return SineOrCosine(x, 0, true);
		// x is within a factor of 2 of π/2, so the difference is exact.
		var (a, aLo) = TwoSum(HalfPiHi - x, HalfPiLo);
		return SineOrCosine(a, aLo, false);
	}

	// X87.Divide(dividend, X87.Fcos(x)).
	public static double DivideByCosine(double dividend, double x)
	{
		if (IsOrdinary(dividend) && x >= 0 && x < HalfPiHi)
		{
			var (cosine, cosineLo) = Cosine(x);
			var quotient = dividend / cosine;
			var quotientLo =
				(Math.FusedMultiplyAdd(-quotient, cosine, dividend) - quotient * cosineLo) / cosine;
			var (hi, lo) = FastTwoSum(quotient, quotientLo);
			if (Decides(hi, lo))
				return hi;
		}
		return X87.Divide(dividend, X87.Fcos(x));
	}

	// The angles the moves take, up to 2^6, and their remainders, down to 2^-60 (in 1.22, a heading of exactly 90° leaves
	// some 3e-13, as its 0.01745329251994 is not π/180).
	private static readonly double LargestAngle = Math.ScaleB(1, 6);
	private static readonly double SmallestRemainder = Math.ScaleB(1, -60);

	// fsin(x) or fcos(x) for |x| <= 2^6, as two doubles, or null where the estimate cannot vouch for itself: x less N
	// times the x87's π/2, exactly, for the nearest N, as fsin and fcos reduce it, then the sine or the cosine of the
	// remainder by N's quadrant.
	internal static (double Hi, double Lo)? SineOrCosineOf(double x, bool cosine)
	{
		if (!(Math.Abs(x) <= LargestAngle))
			return null;
		var n = Math.Round(x / HalfPiHi);
		double r,
			rLo;
		if (n == 0)
			(r, rLo) = (x, 0);
		else
		{
			// N·π/2 as p + pe + N·lo, each exact (lo has at most 14 bits, N at most 6); x - p is exact, as x lies within
			// π/4 of p.
			var (p, pe) = TwoProduct(n, HalfPiHi);
			var (u, v) = TwoSum(pe, n * HalfPiLo);
			var (s, t) = TwoSum(x - p, -u);
			(r, rLo) = FastTwoSum(s, t - v);
		}
		if (r == 0 || Math.Abs(r) < SmallestRemainder)
			return null;

		// cos x is C, -S, -C, S and sin x is S, C, -S, -C by quadrant, for S = sin r and C = cos r.
		var quadrant = (int)((long)n & 3);
		var takesCosine = (quadrant & 1) == 0 ? cosine : !cosine;
		var (hi, lo) = SineOrCosine(Math.Abs(r), r < 0 ? -rLo : rLo, takesCosine);
		var negative = cosine ? quadrant is 1 or 2 : quadrant is 2 or 3;
		if (!takesCosine && r < 0)
			negative = !negative;
		return negative ? (-hi, -lo) : (hi, lo);
	}

	// X87.Multiply(X87.Fsin(x), factor) or X87.Multiply(X87.Fcos(x), factor): fmul by a double of the register fsin or
	// fcos leaves.
	public static double MultiplySineOrCosine(double x, double factor, bool cosine)
	{
		if (
			IsOrdinary(factor)
			&& SineOrCosineOf(x, cosine) is var (value, valueLo)
			&& IsOrdinary(value)
		)
		{
			var (product, productLo) = TwoProduct(value, factor);
			var (hi, lo) = FastTwoSum(product, productLo + valueLo * factor);
			if (Decides(hi, lo))
				return hi;
		}
		return X87.Multiply(cosine ? X87.Fcos(x) : X87.Fsin(x), factor);
	}

	// X87.Add(X87.Fsin(x), addend) or X87.Add(X87.Fcos(x), addend): fadd of a double to the register. The estimate's
	// error is relative to the sine or cosine, so the sum must lie that far inside its double's interval.
	public static double AddSineOrCosine(double x, double addend, bool cosine)
	{
		if (
			IsOrdinary(addend)
			&& SineOrCosineOf(x, cosine) is var (value, valueLo)
			&& IsOrdinary(value)
		)
		{
			var (sum, error) = TwoSum(value, addend);
			var (hi, lo) = FastTwoSum(sum, error + valueLo);
			if (IsOrdinary(hi) && Math.Abs(value) <= Math.Abs(hi) && Decides(hi, lo))
				return hi;
		}
		return X87.Add(cosine ? X87.Fcos(x) : X87.Fsin(x), addend);
	}
}
