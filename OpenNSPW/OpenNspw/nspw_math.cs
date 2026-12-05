// Portable sin, cos and atan2.
//
// The MSVC CRT's sin, cos and atan2 can differ in the last bit from the math library .NET runs on, so both the
// reference and the port use this implementation, which is built only from basic double arithmetic and gives the same
// result everywhere. It is a port of OpenNspw.Reference/nspw_math.cpp, and must stay identical to it.
//
// Derived from fdlibm 5.3 (k_sin.c, k_cos.c, e_rem_pio2.c, k_rem_pio2.c, s_sin.c, s_cos.c, s_atan.c, e_atan2.c,
// s_scalbn.c):
//
// ====================================================
// Copyright (C) 1993 by Sun Microsystems, Inc. All rights reserved.
//
// Developed at SunSoft, a Sun Microsystems, Inc. business.
// Permission to use, copy, modify, and distribute this
// software is freely granted, provided that this notice
// is preserved.
// ====================================================

namespace OpenNspw;

public static class nspw_math
{
	// Whether the sines, cosines and arc tangents that 1.22's x87 keeps in a register are kept so (X87), rather than
	// rounded to NSPW NET's doubles, on this thread:
	// during the frames of a single-player game (Nspw.UpdateFrame, BattleRules.TranscendentalsKeepX87Precision). The reference
	// (nspw_math.cpp) has only NSPW NET's.
	[ThreadStatic]
	private static bool _keepsX87Precision;

	// Whether they are kept so on this thread now.
	internal static bool KeepsX87Precision => _keepsX87Precision;

	// Gives _keepsX87Precision back when disposed.
	public readonly struct X87PrecisionScope(bool previous) : IDisposable
	{
		private readonly bool _previous = previous;

		public void Dispose()
		{
			_keepsX87Precision = _previous;
		}
	}

	// Sets whether the sines, cosines and arc tangents compute as 1.22's x87 does on this thread, until the scope is
	// disposed.
	public static X87PrecisionScope KeepX87Precision(bool keeps)
	{
		var scope = new X87PrecisionScope(_keepsX87Precision);
		_keepsX87Precision = keeps;
		return scope;
	}

	private static int hi_word(double x)
	{
		return (int)(BitConverter.DoubleToInt64Bits(x) >> 32);
	}

	private static uint lo_word(double x)
	{
		return (uint)BitConverter.DoubleToInt64Bits(x);
	}

	private static double from_words(int hi, uint lo)
	{
		return BitConverter.Int64BitsToDouble((long)(((ulong)(uint)hi << 32) | lo));
	}

	private static double copysign_(double x, double y)
	{
		return from_words(
			(hi_word(x) & 0x7fffffff) | (hi_word(y) & unchecked((int)0x80000000)),
			lo_word(x)
		);
	}

	private static double scalbn_(double x, int n)
	{
		const double two54 = 1.80143985094819840000e+16;
		const double twom54 = 5.55111512312578270212e-17;
		const double huge = 1.0e+300;
		const double tiny = 1.0e-300;

		int k,
			hx,
			lx;
		hx = hi_word(x);
		lx = (int)lo_word(x);
		k = (hx & 0x7ff00000) >> 20;
		if (k == 0)
		{
			if ((lx | (hx & 0x7fffffff)) == 0)
				return x;
			x *= two54;
			hx = hi_word(x);
			k = ((hx & 0x7ff00000) >> 20) - 54;
			if (n < -50000)
				return tiny * x;
		}
		if (k == 0x7ff)
			return x + x;
		k = k + n;
		if (k > 0x7fe)
			return huge * copysign_(huge, x);
		if (k > 0)
			return from_words((hx & unchecked((int)0x800fffff)) | (k << 20), lo_word(x));
		if (k <= -54)
		{
			if (n > 50000)
				return huge * copysign_(huge, x);
			else
				return tiny * copysign_(tiny, x);
		}
		k += 54;
		return from_words((hx & unchecked((int)0x800fffff)) | (k << 20), lo_word(x)) * twom54;
	}

	private static double kernel_sin(double x, double y, int iy)
	{
		const double half = 5.00000000000000000000e-01;
		const double S1 = -1.66666666666666324348e-01;
		const double S2 = 8.33333333332248946124e-03;
		const double S3 = -1.98412698298579493134e-04;
		const double S4 = 2.75573137070700676789e-06;
		const double S5 = -2.50507602534068634195e-08;
		const double S6 = 1.58969099521155010221e-10;

		double z,
			r,
			v;
		int ix;
		ix = hi_word(x) & 0x7fffffff;
		if (ix < 0x3e400000)
		{
			if ((int)x == 0)
				return x;
		}
		z = x * x;
		v = z * x;
		r = S2 + z * (S3 + z * (S4 + z * (S5 + z * S6)));
		if (iy == 0)
			return x + v * (S1 + z * r);
		else
			return x - ((z * (half * y - v * r) - y) - v * S1);
	}

	private static double kernel_cos(double x, double y)
	{
		const double one = 1.00000000000000000000e+00;
		const double C1 = 4.16666666666666019037e-02;
		const double C2 = -1.38888888888741095749e-03;
		const double C3 = 2.48015872894767294178e-05;
		const double C4 = -2.75573143513906633035e-07;
		const double C5 = 2.08757232129817482790e-09;
		const double C6 = -1.13596475577881948265e-11;

		double a,
			hz,
			z,
			r,
			qx;
		int ix;
		ix = hi_word(x) & 0x7fffffff;
		if (ix < 0x3e400000)
		{
			if ((int)x == 0)
				return one;
		}
		z = x * x;
		r = z * (C1 + z * (C2 + z * (C3 + z * (C4 + z * (C5 + z * C6)))));
		if (ix < 0x3FD33333)
			return one - (0.5 * z - (z * r - x * y));
		else
		{
			if (ix > 0x3fe90000)
			{
				qx = 0.28125;
			}
			else
			{
				qx = from_words(ix - 0x00200000, 0);
			}
			hz = 0.5 * z - qx;
			a = one - qx;
			return a - (hz - (z * r - x * y));
		}
	}

	private static readonly int[] two_over_pi =
	[
		0xA2F983,
		0x6E4E44,
		0x1529FC,
		0x2757D1,
		0xF534DD,
		0xC0DB62,
		0x95993C,
		0x439041,
		0xFE5163,
		0xABDEBB,
		0xC561B7,
		0x246E3A,
		0x424DD2,
		0xE00649,
		0x2EEA09,
		0xD1921C,
		0xFE1DEB,
		0x1CB129,
		0xA73EE8,
		0x8235F5,
		0x2EBB44,
		0x84E99C,
		0x7026B4,
		0x5F7E41,
		0x3991D6,
		0x398353,
		0x39F49C,
		0x845F8B,
		0xBDF928,
		0x3B1FF8,
		0x97FFDE,
		0x05980F,
		0xEF2F11,
		0x8B5A0A,
		0x6D1F6D,
		0x367ECF,
		0x27CB09,
		0xB74F46,
		0x3F669E,
		0x5FEA2D,
		0x7527BA,
		0xC7EBE5,
		0xF17B3D,
		0x0739F7,
		0x8A5292,
		0xEA6BFB,
		0x5FB11F,
		0x8D5D08,
		0x560330,
		0x46FC7B,
		0x6BABF0,
		0xCFBC20,
		0x9AF436,
		0x1DA9E3,
		0x91615E,
		0xE61B08,
		0x659985,
		0x5F14A0,
		0x68408D,
		0xFFD880,
		0x4D7327,
		0x310606,
		0x1556CA,
		0x73A8C9,
		0x60E27B,
		0xC08C6B,
	];

	private static readonly int[] init_jk = [2, 3, 4, 6];

	private static readonly double[] PIo2 =
	[
		1.57079625129699707031e+00,
		7.54978941586159635335e-08,
		5.39030252995776476554e-15,
		3.28200341580791294123e-22,
		1.27065575308067607349e-29,
		1.22933308981111328932e-36,
		2.73370053816464559624e-44,
		2.16741683877804819444e-51,
	];

	private static int kernel_rem_pio2(
		ReadOnlySpan<double> x,
		Span<double> y,
		int e0,
		int nx,
		int prec,
		int[] ipio2
	)
	{
		const double zero = 0.0;
		const double one = 1.0;
		const double two24 = 1.67772160000000000000e+07;
		const double twon24 = 5.96046447753906250000e-08;

		int jz,
			jx,
			jv,
			jp,
			jk,
			carry,
			n,
			i,
			j,
			k,
			m,
			q0,
			ih;
		Span<int> iq = stackalloc int[20];
		double z,
			fw;
		Span<double> f = stackalloc double[20];
		Span<double> fq = stackalloc double[20];
		Span<double> q = stackalloc double[20];

		jk = init_jk[prec];
		jp = jk;

		jx = nx - 1;
		jv = (e0 - 3) / 24;
		if (jv < 0)
			jv = 0;
		q0 = e0 - 24 * (jv + 1);

		j = jv - jx;
		m = jx + jk;
		for (i = 0; i <= m; i++, j++)
			f[i] = (j < 0) ? zero : (double)ipio2[j];

		for (i = 0; i <= jk; i++)
		{
			for (j = 0, fw = 0.0; j <= jx; j++)
				fw += x[j] * f[jx + i - j];
			q[i] = fw;
		}

		jz = jk;
		recompute:
		for (i = 0, j = jz, z = q[jz]; j > 0; i++, j--)
		{
			fw = (double)((int)(twon24 * z));
			iq[i] = (int)(z - two24 * fw);
			z = q[j - 1] + fw;
		}

		z = scalbn_(z, q0);
		z -= 8.0 * Math.Floor(z * 0.125);
		n = (int)z;
		z -= (double)n;
		ih = 0;
		if (q0 > 0)
		{
			i = (iq[jz - 1] >> (24 - q0));
			n += i;
			iq[jz - 1] -= i << (24 - q0);
			ih = iq[jz - 1] >> (23 - q0);
		}
		else if (q0 == 0)
			ih = iq[jz - 1] >> 23;
		else if (z >= 0.5)
			ih = 2;

		if (ih > 0)
		{
			n += 1;
			carry = 0;
			for (i = 0; i < jz; i++)
			{
				j = iq[i];
				if (carry == 0)
				{
					if (j != 0)
					{
						carry = 1;
						iq[i] = 0x1000000 - j;
					}
				}
				else
					iq[i] = 0xffffff - j;
			}
			if (q0 > 0)
			{
				switch (q0)
				{
					case 1:
						iq[jz - 1] &= 0x7fffff;
						break;
					case 2:
						iq[jz - 1] &= 0x3fffff;
						break;
				}
			}
			if (ih == 2)
			{
				z = one - z;
				if (carry != 0)
					z -= scalbn_(one, q0);
			}
		}

		if (z == zero)
		{
			j = 0;
			for (i = jz - 1; i >= jk; i--)
				j |= iq[i];
			if (j == 0)
			{
				for (k = 1; iq[jk - k] == 0; k++) { }

				for (i = jz + 1; i <= jz + k; i++)
				{
					f[jx + i] = (double)ipio2[jv + i];
					for (j = 0, fw = 0.0; j <= jx; j++)
						fw += x[j] * f[jx + i - j];
					q[i] = fw;
				}
				jz += k;
				goto recompute;
			}
		}

		if (z == 0.0)
		{
			jz -= 1;
			q0 -= 24;
			while (iq[jz] == 0)
			{
				jz--;
				q0 -= 24;
			}
		}
		else
		{
			z = scalbn_(z, -q0);
			if (z >= two24)
			{
				fw = (double)((int)(twon24 * z));
				iq[jz] = (int)(z - two24 * fw);
				jz += 1;
				q0 += 24;
				iq[jz] = (int)fw;
			}
			else
				iq[jz] = (int)z;
		}

		fw = scalbn_(one, q0);
		for (i = jz; i >= 0; i--)
		{
			q[i] = fw * (double)iq[i];
			fw *= twon24;
		}

		for (i = jz; i >= 0; i--)
		{
			for (fw = 0.0, k = 0; k <= jp && k <= jz - i; k++)
				fw += PIo2[k] * q[i + k];
			fq[jz - i] = fw;
		}

		// Only prec == 2 is used, by rem_pio2.
		fw = 0.0;
		for (i = jz; i >= 0; i--)
			fw += fq[i];
		y[0] = (ih == 0) ? fw : -fw;
		fw = fq[0] - fw;
		for (i = 1; i <= jz; i++)
			fw += fq[i];
		y[1] = (ih == 0) ? fw : -fw;
		return n & 7;
	}

	private static readonly int[] npio2_hw =
	[
		0x3FF921FB,
		0x400921FB,
		0x4012D97C,
		0x401921FB,
		0x401F6A7A,
		0x4022D97C,
		0x4025FDBB,
		0x402921FB,
		0x402C463A,
		0x402F6A7A,
		0x4031475C,
		0x4032D97C,
		0x40346B9C,
		0x4035FDBB,
		0x40378FDB,
		0x403921FB,
		0x403AB41B,
		0x403C463A,
		0x403DD85A,
		0x403F6A7A,
		0x40407E4C,
		0x4041475C,
		0x4042106C,
		0x4042D97C,
		0x4043A28C,
		0x40446B9C,
		0x404534AC,
		0x4045FDBB,
		0x4046C6CB,
		0x40478FDB,
		0x404858EB,
		0x404921FB,
	];

	private static int rem_pio2(double x, Span<double> y)
	{
		const double zero = 0.00000000000000000000e+00;
		const double half = 5.00000000000000000000e-01;
		const double two24 = 1.67772160000000000000e+07;
		const double invpio2 = 6.36619772367581382433e-01;
		const double pio2_1 = 1.57079632673412561417e+00;
		const double pio2_1t = 6.07710050650619224932e-11;
		const double pio2_2 = 6.07710050630396597660e-11;
		const double pio2_2t = 2.02226624879595063154e-21;
		const double pio2_3 = 2.02226624871116645580e-21;
		const double pio2_3t = 8.47842766036889956997e-32;

		double z,
			w,
			t,
			r,
			fn;
		Span<double> tx = stackalloc double[3];
		int e0,
			i,
			j,
			nx,
			n,
			ix,
			hx;

		hx = hi_word(x);
		ix = hx & 0x7fffffff;
		if (ix <= 0x3fe921fb)
		{
			y[0] = x;
			y[1] = 0;
			return 0;
		}
		if (ix < 0x4002d97c)
		{
			if (hx > 0)
			{
				z = x - pio2_1;
				if (ix != 0x3ff921fb)
				{
					y[0] = z - pio2_1t;
					y[1] = (z - y[0]) - pio2_1t;
				}
				else
				{
					z -= pio2_2;
					y[0] = z - pio2_2t;
					y[1] = (z - y[0]) - pio2_2t;
				}
				return 1;
			}
			else
			{
				z = x + pio2_1;
				if (ix != 0x3ff921fb)
				{
					y[0] = z + pio2_1t;
					y[1] = (z - y[0]) + pio2_1t;
				}
				else
				{
					z += pio2_2;
					y[0] = z + pio2_2t;
					y[1] = (z - y[0]) + pio2_2t;
				}
				return -1;
			}
		}
		if (ix <= 0x413921fb)
		{
			t = Math.Abs(x);
			n = (int)(t * invpio2 + half);
			fn = (double)n;
			r = t - fn * pio2_1;
			w = fn * pio2_1t;
			if (n < 32 && ix != npio2_hw[n - 1])
			{
				y[0] = r - w;
			}
			else
			{
				j = ix >> 20;
				y[0] = r - w;
				i = j - (((hi_word(y[0])) >> 20) & 0x7ff);
				if (i > 16)
				{
					t = r;
					w = fn * pio2_2;
					r = t - w;
					w = fn * pio2_2t - ((t - r) - w);
					y[0] = r - w;
					i = j - (((hi_word(y[0])) >> 20) & 0x7ff);
					if (i > 49)
					{
						t = r;
						w = fn * pio2_3;
						r = t - w;
						w = fn * pio2_3t - ((t - r) - w);
						y[0] = r - w;
					}
				}
			}
			y[1] = (r - y[0]) - w;
			if (hx < 0)
			{
				y[0] = -y[0];
				y[1] = -y[1];
				return -n;
			}
			else
				return n;
		}
		if (ix >= 0x7ff00000)
		{
			y[0] = y[1] = x - x;
			return 0;
		}
		e0 = (ix >> 20) - 1046;
		z = from_words(ix - (e0 << 20), lo_word(x));
		for (i = 0; i < 2; i++)
		{
			tx[i] = (double)((int)(z));
			z = (z - tx[i]) * two24;
		}
		tx[2] = z;
		nx = 3;
		while (tx[nx - 1] == zero)
			nx--;
		n = kernel_rem_pio2(tx, y, e0, nx, 2, two_over_pi);
		if (hx < 0)
		{
			y[0] = -y[0];
			y[1] = -y[1];
			return -n;
		}
		return n;
	}

	private static readonly double[] atanhi =
	[
		4.63647609000806093515e-01,
		7.85398163397448278999e-01,
		9.82793723247329054082e-01,
		1.57079632679489655800e+00,
	];

	private static readonly double[] atanlo =
	[
		2.26987774529616870924e-17,
		3.06161699786838301793e-17,
		1.39033110312309984516e-17,
		6.12323399573676603587e-17,
	];

	private static readonly double[] aT =
	[
		3.33333333333329318027e-01,
		-1.99999999998764832476e-01,
		1.42857142725034663711e-01,
		-1.11111104054623557880e-01,
		9.09088713343650656196e-02,
		-7.69187620504482999495e-02,
		6.66107313738753120669e-02,
		-5.83357013379057348645e-02,
		4.97687799461593236017e-02,
		-3.65315727442169155270e-02,
		1.62858201153657823623e-02,
	];

	private static double atan_(double x)
	{
		const double one = 1.0;
		const double huge = 1.0e300;

		double w,
			s1,
			s2,
			z;
		int ix,
			hx,
			id;

		hx = hi_word(x);
		ix = hx & 0x7fffffff;
		if (ix >= 0x44100000)
		{
			if (ix > 0x7ff00000 || (ix == 0x7ff00000 && (lo_word(x) != 0)))
				return x + x;
			if (hx > 0)
				return atanhi[3] + atanlo[3];
			else
				return -atanhi[3] - atanlo[3];
		}
		if (ix < 0x3fdc0000)
		{
			if (ix < 0x3e200000)
			{
				if (huge + x > one)
					return x;
			}
			id = -1;
		}
		else
		{
			x = Math.Abs(x);
			if (ix < 0x3ff30000)
			{
				if (ix < 0x3fe60000)
				{
					id = 0;
					x = (2.0 * x - one) / (2.0 + x);
				}
				else
				{
					id = 1;
					x = (x - one) / (x + one);
				}
			}
			else
			{
				if (ix < 0x40038000)
				{
					id = 2;
					x = (x - 1.5) / (one + 1.5 * x);
				}
				else
				{
					id = 3;
					x = -1.0 / x;
				}
			}
		}
		z = x * x;
		w = z * z;
		s1 = z * (aT[0] + w * (aT[2] + w * (aT[4] + w * (aT[6] + w * (aT[8] + w * aT[10])))));
		s2 = w * (aT[1] + w * (aT[3] + w * (aT[5] + w * (aT[7] + w * aT[9]))));
		if (id < 0)
			return x - x * (s1 + s2);
		else
		{
			z = atanhi[id] - ((x * (s1 + s2) - atanlo[id]) - x);
			return (hx < 0) ? -z : z;
		}
	}

	public static double sin(double x)
	{
		Span<double> y = stackalloc double[2];
		double z = 0.0;
		int n,
			ix;

		ix = hi_word(x);

		ix &= 0x7fffffff;
		if (ix <= 0x3fe921fb)
			return kernel_sin(x, z, 0);
		else if (ix >= 0x7ff00000)
			return x - x;
		else
		{
			n = rem_pio2(x, y);
			switch (n & 3)
			{
				case 0:
					return kernel_sin(y[0], y[1], 1);
				case 1:
					return kernel_cos(y[0], y[1]);
				case 2:
					return -kernel_sin(y[0], y[1], 1);
				default:
					return -kernel_cos(y[0], y[1]);
			}
		}
	}

	public static double cos(double x)
	{
		Span<double> y = stackalloc double[2];
		double z = 0.0;
		int n,
			ix;

		ix = hi_word(x);

		ix &= 0x7fffffff;
		if (ix <= 0x3fe921fb)
			return kernel_cos(x, z);
		else if (ix >= 0x7ff00000)
			return x - x;
		else
		{
			n = rem_pio2(x, y);
			switch (n & 3)
			{
				case 0:
					return kernel_cos(y[0], y[1]);
				case 1:
					return -kernel_sin(y[0], y[1], 1);
				case 2:
					return -kernel_cos(y[0], y[1]);
				default:
					return kernel_sin(y[0], y[1], 1);
			}
		}
	}

	// The sine of an angle in degrees, as the original computes it: sin(degrees*a_PI).
	public static double SinDegrees(double degrees)
	{
		return sin(degrees * all_head.DegreesToRadians);
	}

	// The cosine of an angle in degrees, as the original computes it: cos(degrees*a_PI).
	public static double CosDegrees(double degrees)
	{
		return cos(degrees * all_head.DegreesToRadians);
	}

	// sin(radians)*factor and cos(radians)*factor, as the original computes them: in single-player as 1.22 does, which
	// multiplies fsin's or fcos's result as it leaves it, to 64 bits, and rounds only the product.
	public static double SinTimes(double radians, double factor)
	{
		return _keepsX87Precision
			? X87Shortcut.MultiplySineOrCosine(radians, factor, false)
			: sin(radians) * factor;
	}

	public static double CosTimes(double radians, double factor)
	{
		return _keepsX87Precision
			? X87Shortcut.MultiplySineOrCosine(radians, factor, true)
			: cos(radians) * factor;
	}

	// sin(degrees*a_PI)*factor and cos(degrees*a_PI)*factor, the same way.
	public static double SinDegreesTimes(double degrees, double factor)
	{
		return SinTimes(degrees * all_head.DegreesToRadians, factor);
	}

	public static double CosDegreesTimes(double degrees, double factor)
	{
		return CosTimes(degrees * all_head.DegreesToRadians, factor);
	}

	// addend+sin(degrees*a_PI) and addend+cos(degrees*a_PI), the same way: 1.22 adds fsin's or fcos's result as it
	// leaves it.
	public static double SinDegreesPlus(double degrees, double addend)
	{
		return _keepsX87Precision
			? X87Shortcut.AddSineOrCosine(degrees * all_head.DegreesToRadians, addend, false)
			: addend + SinDegrees(degrees);
	}

	public static double CosDegreesPlus(double degrees, double addend)
	{
		return _keepsX87Precision
			? X87Shortcut.AddSineOrCosine(degrees * all_head.DegreesToRadians, addend, true)
			: addend + CosDegrees(degrees);
	}

	// dividend/cos(degrees*a_PI), the same way: 1.22 divides by fcos's result as it leaves it.
	public static double DivideByCosDegrees(double dividend, double degrees)
	{
		return _keepsX87Precision
			? X87Shortcut.DivideByCosine(dividend, degrees * all_head.DegreesToRadians)
			: dividend / CosDegrees(degrees);
	}

	public static double atan2(double y, double x)
	{
		const double tiny = 1.0e-300;
		const double zero = 0.0;
		const double pi_o_4 = 7.8539816339744827900E-01;
		const double pi_o_2 = 1.5707963267948965580E+00;
		const double pi = 3.1415926535897931160E+00;
		const double pi_lo = 1.2246467991473531772E-16;

		double z;
		int k,
			m,
			hx,
			hy,
			ix,
			iy;
		uint lx,
			ly;

		hx = hi_word(x);
		ix = hx & 0x7fffffff;
		lx = lo_word(x);
		hy = hi_word(y);
		iy = hy & 0x7fffffff;
		ly = lo_word(y);
		if (
			(((uint)ix | ((lx | (0u - lx)) >> 31)) > 0x7ff00000)
			|| (((uint)iy | ((ly | (0u - ly)) >> 31)) > 0x7ff00000)
		)
			return x + y;
		if (((uint)(hx - 0x3ff00000) | lx) == 0)
			return atan_(y);
		m = ((hy >> 31) & 1) | ((hx >> 30) & 2);

		if (((uint)iy | ly) == 0)
		{
			switch (m)
			{
				case 0:
				case 1:
					return y;
				case 2:
					return pi + tiny;
				case 3:
					return -pi - tiny;
			}
		}
		if (((uint)ix | lx) == 0)
			return (hy < 0) ? -pi_o_2 - tiny : pi_o_2 + tiny;

		if (ix == 0x7ff00000)
		{
			if (iy == 0x7ff00000)
			{
				switch (m)
				{
					case 0:
						return pi_o_4 + tiny;
					case 1:
						return -pi_o_4 - tiny;
					case 2:
						return 3.0 * pi_o_4 + tiny;
					case 3:
						return -3.0 * pi_o_4 - tiny;
				}
			}
			else
			{
				switch (m)
				{
					case 0:
						return zero;
					case 1:
						return -zero;
					case 2:
						return pi + tiny;
					case 3:
						return -pi - tiny;
				}
			}
		}
		if (iy == 0x7ff00000)
			return (hy < 0) ? -pi_o_2 - tiny : pi_o_2 + tiny;

		k = (iy - ix) >> 20;
		if (k > 60)
			z = pi_o_2 + 0.5 * pi_lo;
		else if (hx < 0 && k < -60)
			z = 0.0;
		else
			z = atan_(Math.Abs(y / x));
		switch (m)
		{
			case 0:
				return z;
			case 1:
				return from_words(hi_word(z) ^ unchecked((int)0x80000000), lo_word(z));
			case 2:
				return pi - (z - pi_lo);
			default:
				return (z - pi_lo) - pi;
		}
	}

	// atan2(y, x)*(180/a_PI), the angle of (x, y) in degrees, from -180 to 180, as the original computes it: in
	// single-player as 1.22 does, which multiplies fpatan's result as it leaves it, to 64 bits.
	public static double ArcTangentDegrees(double y, double x)
	{
		return _keepsX87Precision
			? X87Shortcut.MultiplyArcTangent(y, x, all_head.RadiansToDegrees)
			: atan2(y, x) * all_head.RadiansToDegrees;
	}

	// The direction of the vector (dx, dy) in degrees, from 0 to 360, as the original computes it everywhere.
	public static double Direction(double dx, double dy)
	{
		double drctn;

		drctn = ArcTangentDegrees(dy, dx);
		if (drctn < 0)
			drctn = 360 + drctn;
		return drctn;
	}

	// The length of the vector (dx, dy), as the original computes it everywhere: the angle of the vector, folded into
	// 0 to 90 degrees, and |dx| divided by its cosine. A dx or dy of 0 counts as 1.
	public static double Distance(double dx, double dy)
	{
		double drctn;

		if (dx == 0)
			dx = 1;
		if (dy == 0)
			dy = 1;
		drctn = Direction(dx, dy);
		if (dx < 0)
			dx = 0 - dx;
		if (dy < 0)
			dy = 0 - dy;
		if (drctn >= 180)
			drctn = drctn - 180;
		if (drctn >= 90)
			drctn = 90 - (drctn - 90);
		return DivideByCosDegrees(dx, drctn);
	}
}
