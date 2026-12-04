using Aigamo.Saruhashi;

namespace OpenNspw.App.Controls;

// A small outlined button with a chevron that turns pages: back (‹) when `pages` is negative, forward (›) otherwise.
internal sealed class PageButton(int pages) : FlatButton
{
	public int Pages { get; } = pages;

	protected override void PaintButton(PaintEventArgs e)
	{
		var g = e.Graphics;
		var bounds = ClientRectangle;
		Painter.Fill(g, bounds, Theme.Alpha(Theme.Brass, 0.06f + 0.12f * Hover));
		Painter.Frame(g, bounds, Theme.Lerp(Theme.Line, Theme.Brass, 0.4f + 0.6f * Hover));

		var pen = Pen.Of(Theme.Lerp(Theme.Text, Theme.BrassLight, Hover), 2);
		var (x, y, size) = (Width / 2f, Height / 2f, 4f);
		var tip = Pages < 0 ? x - size / 2 : x + size / 2;
		var back = Pages < 0 ? x + size / 2 : x - size / 2;
		g.DrawLine(pen, back, y - size, tip, y);
		g.DrawLine(pen, tip, y, back, y + size);
	}
}
