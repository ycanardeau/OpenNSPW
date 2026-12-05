using System.Runtime.CompilerServices;

namespace Aigamo.Enzan;

public sealed class FpuStack
{
	private readonly FpuRegister[] _registers = new FpuRegister[8];
	private int _top;

	public FpuRegister this[int index]
	{
		get => _registers[(_top + index) & 0b111];
		set => _registers[(_top + index) & 0b111] = value;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Push(FpuRegister value)
	{
		_top = (_top - 1) & 0b111;
		this[0] = value;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public FpuRegister Pop()
	{
		var ret = this[0];
		_top = (_top + 1) & 0b111;
		return ret;
	}
}
