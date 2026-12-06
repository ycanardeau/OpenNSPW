// Comments from: Intel® 64 and IA-32 Architectures Software Developer Manual: Vol 2

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;
using Aigamo.Extensions.Primitives;

namespace Aigamo.Enzan;

public sealed class Cpu(Memory<byte> memory, Register32 offset, Action<Register32>? callback = null)
{
	public Memory<byte> Memory { get; } = memory;
	public Register32 Offset { get; } = offset;
	public Action<Register32>? Callback { get; } = callback;

	public Register32 Eax { get; set; }
	public Register32 Ecx { get; set; }
	public Register32 Edx { get; set; }
	public Register32 Ebx { get; set; }
	public Register32 Esp { get; set; }
	public Register32 Ebp { get; set; }
	public Register32 Esi { get; set; }
	public Register32 Edi { get; set; }

	public EflagsRegister Eflags { get; } = new();
	public Fpu Fpu { get; } = new();

	public Register16 Ax
	{
		get => Eax.Low;
		set => Eax = Eax.WithLow(value);
	}

	public Register16 Cx
	{
		get => Ecx.Low;
		set => Ecx = Ecx.WithLow(value);
	}

	public Register16 Dx
	{
		get => Edx.Low;
		set => Edx = Edx.WithLow(value);
	}

	public Register16 Bx
	{
		get => Ebx.Low;
		set => Ebx = Ebx.WithLow(value);
	}

	public Register16 Sp
	{
		get => Esp.Low;
		set => Esp = Esp.WithLow(value);
	}

	public Register16 Bp
	{
		get => Ebp.Low;
		set => Ebp = Ebp.WithLow(value);
	}

	public Register16 Si
	{
		get => Esi.Low;
		set => Esi = Esi.WithLow(value);
	}

	public Register16 Di
	{
		get => Edi.Low;
		set => Edi = Edi.WithLow(value);
	}

	public Register8 Al
	{
		get => Ax.Low;
		set => Ax = Ax.WithLow(value);
	}

	public Register8 Cl
	{
		get => Cx.Low;
		set => Cx = Cx.WithLow(value);
	}

	public Register8 Dl
	{
		get => Dx.Low;
		set => Dx = Dx.WithLow(value);
	}

	public Register8 Bl
	{
		get => Bx.Low;
		set => Bx = Bx.WithLow(value);
	}

	public Register8 Ah
	{
		get => Ax.High;
		set => Ax = Ax.WithHigh(value);
	}

	public Register8 Ch
	{
		get => Cx.High;
		set => Cx = Cx.WithHigh(value);
	}

	public Register8 Dh
	{
		get => Dx.High;
		set => Dx = Dx.WithHigh(value);
	}

	public Register8 Bh
	{
		get => Bx.High;
		set => Bx = Bx.WithHigh(value);
	}

	/// <summary>
	/// Add.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Add(Register32 left, Register32 right)
	{
		var tmp = new Register64((ulong)left.Value + (ulong)right.Value);
		var result = tmp.Low;
		Eflags.Update(
			carry: !tmp.High.IsEmpty,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: left.Sign == right.Sign && left.Sign != result.Sign
		);
		return result;
	}

	/// <summary>
	/// Add.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Add(Register32 left, Register8 right) =>
		Add(left, right.SignExtend().SignExtend());

	/// <summary>
	/// Logical AND.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register8 And(Register8 left, Register8 right)
	{
		var tmp = new Register16((ushort)((ushort)left.Value & (ushort)right.Value));
		var result = tmp.Low;
		Eflags.Update(carry: false, zero: result.IsEmpty, sign: result.Sign, overflow: false);
		return result;
	}

	/// <summary>
	/// Logical AND.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register16 And(Register16 left, Register16 right)
	{
		var tmp = new Register32((uint)left.Value & (uint)right.Value);
		var result = tmp.Low;
		Eflags.Update(carry: false, zero: result.IsEmpty, sign: result.Sign, overflow: false);
		return result;
	}

	/// <summary>
	/// Logical AND.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 And(Register32 left, Register32 right)
	{
		var tmp = new Register64((ulong)left.Value & (ulong)right.Value);
		var result = tmp.Low;
		Eflags.Update(carry: false, zero: result.IsEmpty, sign: result.Sign, overflow: false);
		return result;
	}

	/// <summary>
	/// Logical AND.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 And(Register32 left, Register8 right) =>
		And(left, right.SignExtend().SignExtend());

	/// <summary>
	/// Call procedure.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Call(Register32 value) => Callback?.Invoke(value);

	/// <summary>
	/// Convert doubleword to quadword.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Cdq()
	{
		var result = Eax.SignExtend();
		Edx = result.High;
		Eax = result.Low;
	}

	/// <summary>
	/// Compare two operands.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Cmp(Register16 left, Register16 right) => Sub(left, right);

	/// <summary>
	/// Compare two operands.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Cmp(Register16 left, Register8 right) => Cmp(left, right.SignExtend());

	/// <summary>
	/// Compare two operands.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Cmp(Register32 left, Register32 right) => Sub(left, right);

	/// <summary>
	/// Compare two operands.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Cmp(Register32 left, Register8 right) => Cmp(left, right.SignExtend().SignExtend());

	/// <summary>
	/// Decrement by 1.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Dec(Register32 value)
	{
		var tmp = new Register64((ulong)value.Value - 1);
		var result = tmp.Low;
		Eflags.Update(
			carry: Eflags.Carry,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: value.Sign && value.Sign != result.Sign
		);
		return result;
	}

	// The Fpu's IExtendedArithmetic, which a register that keeps 64 bits comes from.
	private IExtendedArithmetic ExtendedArithmetic =>
		Fpu.Extended
		?? throw new InvalidOperationException(
			"A register keeps 64 bits without an IExtendedArithmetic."
		);

	// The operand of fsin, fcos or fpatan, a double: 1.22's take the result of an instruction that rounds to 53 bits.
	private static double Operand(FpuRegister value) =>
		value.IsExtended
			? throw new NotSupportedException(
				"fsin, fcos and fpatan of a register that keeps 64 bits are not emulated."
			)
			: value.ToDouble();

	// left + right, rounded once to 53 bits.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private FpuRegister Add(FpuRegister left, FpuRegister right) =>
		Register64.FromDouble(
			left.IsExtended || right.IsExtended
				? ExtendedArithmetic.Add(left, right)
				: left.ToDouble() + right.ToDouble()
		);

	// left * right, rounded once to 53 bits.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private FpuRegister Multiply(FpuRegister left, FpuRegister right) =>
		Register64.FromDouble(
			left.IsExtended || right.IsExtended
				? ExtendedArithmetic.Multiply(left, right)
				: left.ToDouble() * right.ToDouble()
		);

	// dividend / divisor, rounded once to 53 bits.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private FpuRegister Divide(FpuRegister dividend, FpuRegister divisor) =>
		Register64.FromDouble(
			dividend.IsExtended || divisor.IsExtended
				? ExtendedArithmetic.Divide(dividend, divisor)
				: dividend.ToDouble() / divisor.ToDouble()
		);

	/// <summary>
	/// Add.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fadd(FpuRegister left, FpuRegister right) => Add(left, right);

	/// <summary>
	/// Change sign.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fchs(FpuRegister value) => value.Negate();

	/// <summary>
	/// Compare floating point values.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Fcom(FpuRegister value)
	{
		var top = Fpu.Stack[0];
		if (
			(top.IsExtended || value.IsExtended)
			&& !double.IsNaN(top.ToDouble())
			&& !double.IsNaN(value.ToDouble())
		)
		{
			var order = ExtendedArithmetic.Compare(top, value);
			Fpu.Status.Update(c3: order == 0, c2: false, c0: order < 0);
		}
		else if (top.ToDouble() > value.ToDouble())
			Fpu.Status.Update(c3: false, c2: false, c0: false);
		else if (top.ToDouble() < value.ToDouble())
			Fpu.Status.Update(c3: false, c2: false, c0: true);
		else if (top.ToDouble() == value.ToDouble())
			Fpu.Status.Update(c3: true, c2: false, c0: false);
		else
			Fpu.Status.Update(c3: true, c2: true, c0: true);
	}

	/// <summary>
	/// Cosine.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fcos(FpuRegister value) =>
		Fpu.Extended is { } extended
			? extended.Cos(Operand(value))
			: Register64.FromDouble(Fpu.Cos(value.ToDouble()));

	/// <summary>
	/// Divide.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fdiv(FpuRegister dividend, FpuRegister divisor) => Divide(dividend, divisor);

	/// <summary>
	/// Reverse divide.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fdivr(FpuRegister divisor, FpuRegister dividend) =>
		Divide(dividend, divisor);

	/// <summary>
	/// Divide.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fidiv(FpuRegister dividend, Register32 divisor) =>
		Divide(dividend, Register64.FromDouble((int)divisor.Value));

	/// <summary>
	/// Load integer.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Fild(Register32 value) => Fpu.Stack.Push(Register64.FromDouble((int)value.Value));

	/// <summary>
	/// Multiply.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fimul(FpuRegister left, Register32 right) =>
		Multiply(left, Register64.FromDouble((int)right.Value));

	/// <summary>
	/// Load floating point value.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Fld(FpuRegister value) => Fpu.Stack.Push(value);

	/// <summary>
	/// Store x87 FPU status word.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register16 Fnstsw() => new Register16((ushort)Fpu.Status.Flags);

	/// <summary>
	/// Partial arctangent.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fpatan(FpuRegister y, FpuRegister x) =>
		Fpu.Extended is { } extended
			? extended.Atan2(Operand(y), Operand(x))
			: Register64.FromDouble(Fpu.Atan2(y.ToDouble(), x.ToDouble()));

	/// <summary>
	/// Multiply.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fmul(FpuRegister left, FpuRegister right) => Multiply(left, right);

	/// <summary>
	/// Multiply.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fmul(FpuRegister left, Register32 right) =>
		Multiply(left, Register64.FromDouble(right.ToSingle()));

	/// <summary>
	/// Sine.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fsin(FpuRegister value) =>
		Fpu.Extended is { } extended
			? extended.Sin(Operand(value))
			: Register64.FromDouble(Fpu.Sin(value.ToDouble()));

	/// <summary>
	/// Store floating point value: the register rounded to 53 bits.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register64 Fst(FpuRegister value) => value.Rounded;

	/// <summary>
	/// Subtract.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fsub(FpuRegister left, FpuRegister right) => Add(left, right.Negate());

	/// <summary>
	/// Reverse subtract.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Fsubr(FpuRegister left, FpuRegister right) => Add(right, left.Negate());

	/// <summary>
	/// Exchange register contents.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public (FpuRegister, FpuRegister) Fxch(FpuRegister left, FpuRegister right) => (right, left);

	/// <summary>
	/// Signed divide.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Idiv(Register32 value)
	{
		if (value == Register32.Empty)
			throw new DivideByZeroException();

		var dividend = (Eax.Value, Edx.Value).ToInt64();
		var tmp = new Register64((ulong)(dividend / (int)value.Value));
		if ((long)tmp.Value > int.MaxValue || (long)tmp.Value < int.MinValue)
			throw new ArithmeticException();
		Eax = tmp.Low;
		Edx = new Register64((ulong)(dividend % (int)value.Value)).Low;
	}

	/// <summary>
	/// Signed multiply.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Imul(Register32 value)
	{
		var tmp = new Register64((ulong)((long)(int)Eax.Value * (long)(int)value.Value));
		Edx = tmp.High;
		Eax = tmp.Low;
		Eflags.Update(
			carry: tmp.Low.SignExtend() != tmp,
			zero: Eflags.Zero,
			sign: Eflags.Sign,
			overflow: tmp.Low.SignExtend() != tmp
		);
	}

	/// <summary>
	/// Signed multiply.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Imul(Register32 left, Register32 right)
	{
		var tmp = new Register64((ulong)((long)(int)left.Value * (long)(int)right.Value));
		Eflags.Update(
			carry: tmp.Low.SignExtend() != tmp,
			zero: Eflags.Zero,
			sign: Eflags.Sign,
			overflow: tmp.Low.SignExtend() != tmp
		);
		return tmp.Low;
	}

	/// <summary>
	/// Increment by 1.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Inc(Register32 value)
	{
		var tmp = new Register64((ulong)value.Value + 1);
		var result = tmp.Low;
		Eflags.Update(
			carry: Eflags.Carry,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: !value.Sign && value.Sign != result.Sign
		);
		return result;
	}

	/// <summary>
	/// Jump if below.
	/// </summary>
	public bool Jb => Eflags.Jb;

	/// <summary>
	/// Jump if equal.
	/// </summary>
	public bool Je => Eflags.Je;

	/// <summary>
	/// Jump if not equal.
	/// </summary>
	public bool Jne => Eflags.Jne;

	/// <summary>
	/// Jump if above.
	/// </summary>
	public bool Ja => Eflags.Ja;

	/// <summary>
	/// Jump if not sign.
	/// </summary>
	public bool Jns => Eflags.Jns;

	/// <summary>
	/// Jump if less.
	/// </summary>
	public bool Jl => Eflags.Jl;

	/// <summary>
	/// Jump if greater or equal.
	/// </summary>
	public bool Jge => Eflags.Jge;

	/// <summary>
	/// Jump if less or equal.
	/// </summary>
	public bool Jle => Eflags.Jle;

	/// <summary>
	/// Jump if greater.
	/// </summary>
	public bool Jg => Eflags.Jg;

	/// <summary>
	/// Jump if above or equal.
	/// </summary>
	public bool Jae => Eflags.Jae;

	/// <summary>
	/// Load effective address.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Lea(Register32 value) => value;

	/// <summary>
	/// Move.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register8 Mov(Register8 value) => value;

	/// <summary>
	/// Move.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register16 Mov(Register16 value) => value;

	/// <summary>
	/// Move.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Mov(Register32 value) => value;

	/// <summary>
	/// Move with sign-extension.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Movsx(Register16 value) => value.SignExtend();

	/// <summary>
	/// Two's complement negation.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Neg(Register32 value)
	{
		var tmp = new Register64((uint)-value.Value);
		var result = tmp.Low;
		Eflags.Update(
			carry: !value.IsEmpty,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: value.Sign && result.Sign
		);
		return result;
	}

	/// <summary>
	/// Logical inclusive OR.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Or(Register32 left, Register32 right)
	{
		var tmp = new Register64((ulong)left.Value | (ulong)right.Value);
		var result = tmp.Low;
		Eflags.Update(carry: false, zero: result.IsEmpty, sign: result.Sign, overflow: false);
		return result;
	}

	/// <summary>
	/// Logical inclusive OR.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Or(Register32 left, Register8 right) =>
		Or(left, right.SignExtend().SignExtend());

	/// <summary>
	/// Pop a value from the stack.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Pop32()
	{
		var ret = new Register32(
			BitConverterExtensions.ToUInt32(Memory.Slice((int)(Esp - Offset).Value).Span)
		);
		Esp += new Register32(4);
		return ret;
	}

	/// <summary>
	/// Push an 8-bit immediate onto the stack, sign-extended to a doubleword.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Push(Register8 value) => Push(value.SignExtend().SignExtend());

	/// <summary>
	/// Push doubleword onto the stack.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Push(Register32 value)
	{
		Esp -= new Register32(4);
		BitConverter.GetBytes(value.Value).CopyTo(Memory.Slice((int)(Esp - Offset).Value));
	}

	/// <summary>
	/// Repeat store string: fill ECX doublewords at ES:EDI with EAX, upwards.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void RepStosd()
	{
		var destination = Memory.Span.Slice((int)(Edi - Offset).Value, (int)Ecx.Value * 4);
		for (var i = 0; i < destination.Length; i += 4)
			BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(i), Eax.Value);
		Edi += new Register32((uint)destination.Length);
		Ecx = Register32.Empty;
	}

	/// <summary>
	/// Arithmetic right shift.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Sar(Register32 value, Register8 count)
	{
		if ((count.Value & 0x1f) == 0)
			return value;

		var tmp = new Register32((uint)((int)value.Value >> (count.Value - 1)));
		var result = new Register32((uint)((int)tmp.Value >> 1));
		Eflags.Update(
			carry: (tmp.Value & 1) != 0,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: (count.Value & 0x1f) switch
			{
				1 => false,
				_ => Eflags.Overflow,
			}
		);
		return result;
	}

	/// <summary>
	/// Integer subtraction with borrow.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Sbb(Register32 left, Register32 right)
	{
		var tmp = new Register64(
			(ulong)left.Value - (ulong)right.Value - (Eflags.Carry ? 1UL : 0UL)
		);
		var result = tmp.Low;
		Eflags.Update(
			carry: !tmp.High.IsEmpty,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: left.Sign != right.Sign && left.Sign != result.Sign
		);
		return result;
	}

	/// <summary>
	/// Set byte if equal.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register8 Sete() => Eflags.Zero ? Register8.One : Register8.Empty;

	/// <summary>
	/// Set byte if greater.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register8 Setg() =>
		!Eflags.Zero && Eflags.Sign == Eflags.Overflow ? Register8.One : Register8.Empty;

	/// <summary>
	/// Left shift.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Shl(Register32 value, Register8 count)
	{
		if ((count.Value & 0x1f) == 0)
			return value;

		var tmp = new Register32(value.Value << (count.Value - 1));
		var result = new Register32(tmp.Value << 1);
		Eflags.Update(
			carry: tmp.Sign,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: (count.Value & 0x1f) switch
			{
				1 => result.Sign ^ tmp.Sign,
				_ => Eflags.Overflow,
			}
		);
		return result;
	}

	/// <summary>
	/// Logical right shift.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Shr(Register32 value, Register8 count)
	{
		if ((count.Value & 0x1f) == 0)
			return value;

		var tmp = new Register32(value.Value >> (count.Value - 1));
		var result = new Register32(tmp.Value >> 1);
		Eflags.Update(
			carry: (tmp.Value & 1) != 0,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: (count.Value & 0x1f) switch
			{
				1 => value.Sign,
				_ => Eflags.Overflow,
			}
		);
		return result;
	}

	/// <summary>
	/// Store string: store EAX at ES:EDI, then move EDI to the next doubleword.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Stosd()
	{
		BinaryPrimitives.WriteUInt32LittleEndian(
			Memory.Span.Slice((int)(Edi - Offset).Value),
			Eax.Value
		);
		Edi += new Register32(4);
	}

	/// <summary>
	/// Subtract.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register16 Sub(Register16 left, Register16 right)
	{
		var tmp = new Register32((uint)left.Value - (uint)right.Value);
		var result = tmp.Low;
		Eflags.Update(
			carry: !tmp.High.IsEmpty,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: left.Sign != right.Sign && left.Sign != result.Sign
		);
		return result;
	}

	/// <summary>
	/// Subtract.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Sub(Register32 left, Register32 right)
	{
		var tmp = new Register64((ulong)left.Value - (ulong)right.Value);
		var result = tmp.Low;
		Eflags.Update(
			carry: !tmp.High.IsEmpty,
			zero: result.IsEmpty,
			sign: result.Sign,
			overflow: left.Sign != right.Sign && left.Sign != result.Sign
		);
		return result;
	}

	/// <summary>
	/// Subtract.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Sub(Register32 left, Register8 right) =>
		Sub(left, right.SignExtend().SignExtend());

	/// <summary>
	/// Logical compare.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Test(Register8 left, Register8 right) => And(left, right);

	/// <summary>
	/// Logical compare.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Test(Register16 left, Register16 right) => And(left, right);

	/// <summary>
	/// Logical compare.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Test(Register32 left, Register32 right) => And(left, right);

	/// <summary>
	/// Logical exclusive OR.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public Register32 Xor(Register32 left, Register32 right)
	{
		var tmp = new Register64((ulong)left.Value ^ (ulong)right.Value);
		var result = tmp.Low;
		Eflags.Update(carry: false, zero: result.IsEmpty, sign: result.Sign, overflow: false);
		return result;
	}

	public override string ToString()
	{
		var builder = new StringBuilder();
		builder.AppendLine($"{nameof(Eax)}: {Eax:X8}");
		builder.AppendLine($"{nameof(Ecx)}: {Ecx:X8}");
		builder.AppendLine($"{nameof(Edx)}: {Edx:X8}");
		builder.AppendLine($"{nameof(Ebx)}: {Ebx:X8}");
		builder.AppendLine($"{nameof(Esp)}: {Esp:X8}");
		builder.AppendLine($"{nameof(Ebp)}: {Ebp:X8}");
		builder.AppendLine($"{nameof(Esi)}: {Esi:X8}");
		builder.AppendLine($"{nameof(Edi)}: {Edi:X8}");
		return builder.ToString();
	}
}
