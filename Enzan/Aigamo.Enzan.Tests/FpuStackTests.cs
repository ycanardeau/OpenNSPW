namespace Aigamo.Enzan.Tests;

public class FpuStackTests
{
	[Fact]
	public void PopTest()
	{
		var stack = new FpuStack();

		stack.Push(Register64.FromDouble(1));
		stack[0].ToDouble().Should().Be(1);

		stack.Push(Register64.FromDouble(2));
		stack[0].ToDouble().Should().Be(2);
		stack[1].ToDouble().Should().Be(1);

		stack.Push(Register64.FromDouble(3));
		stack[0].ToDouble().Should().Be(3);
		stack[1].ToDouble().Should().Be(2);
		stack[2].ToDouble().Should().Be(1);

		stack.Push(Register64.FromDouble(4));
		stack[0].ToDouble().Should().Be(4);
		stack[1].ToDouble().Should().Be(3);
		stack[2].ToDouble().Should().Be(2);
		stack[3].ToDouble().Should().Be(1);

		stack.Push(Register64.FromDouble(5));
		stack[0].ToDouble().Should().Be(5);
		stack[1].ToDouble().Should().Be(4);
		stack[2].ToDouble().Should().Be(3);
		stack[3].ToDouble().Should().Be(2);
		stack[4].ToDouble().Should().Be(1);

		stack.Push(Register64.FromDouble(6));
		stack[0].ToDouble().Should().Be(6);
		stack[1].ToDouble().Should().Be(5);
		stack[2].ToDouble().Should().Be(4);
		stack[3].ToDouble().Should().Be(3);
		stack[4].ToDouble().Should().Be(2);
		stack[5].ToDouble().Should().Be(1);

		stack.Push(Register64.FromDouble(7));
		stack[0].ToDouble().Should().Be(7);
		stack[1].ToDouble().Should().Be(6);
		stack[2].ToDouble().Should().Be(5);
		stack[3].ToDouble().Should().Be(4);
		stack[4].ToDouble().Should().Be(3);
		stack[5].ToDouble().Should().Be(2);
		stack[6].ToDouble().Should().Be(1);

		stack.Push(Register64.FromDouble(8));
		stack[0].ToDouble().Should().Be(8);
		stack[1].ToDouble().Should().Be(7);
		stack[2].ToDouble().Should().Be(6);
		stack[3].ToDouble().Should().Be(5);
		stack[4].ToDouble().Should().Be(4);
		stack[5].ToDouble().Should().Be(3);
		stack[6].ToDouble().Should().Be(2);
		stack[7].ToDouble().Should().Be(1);

		stack.Pop().ToDouble().Should().Be(8);
		stack.Pop().ToDouble().Should().Be(7);
		stack.Pop().ToDouble().Should().Be(6);
		stack.Pop().ToDouble().Should().Be(5);
		stack.Pop().ToDouble().Should().Be(4);
		stack.Pop().ToDouble().Should().Be(3);
		stack.Pop().ToDouble().Should().Be(2);
		stack.Pop().ToDouble().Should().Be(1);
	}
}
