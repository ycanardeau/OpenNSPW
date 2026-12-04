using Aigamo.Otsuki.Bluetooth;
using Aigamo.Saruhashi;

namespace OpenNspw.App.Controls;

// A paired Bluetooth device to join: its name, and its address under it, outlined, and lit in brass while it is the
// device chosen.
internal sealed class DeviceButton(UIFonts fonts) : FlatButton
{
	private readonly UIFonts _fonts = fonts;

	public BluetoothDevice? Device { get; set; }

	public bool IsChosen { get; set; }

	protected override void PaintButton(PaintEventArgs e)
	{
		if (Device is not { } device)
			return;

		var g = e.Graphics;
		var bounds = ClientRectangle;
		var lit = IsChosen && Enabled;
		Painter.Fill(
			g,
			bounds,
			Theme.Alpha(Theme.Brass, lit ? 0.18f + 0.06f * Hover : 0.06f + 0.12f * Hover)
		);
		Painter.Frame(
			g,
			bounds,
			lit ? Theme.Brass
				: Enabled ? Theme.Lerp(Theme.Line, Theme.Brass, 0.4f + 0.6f * Hover)
				: Theme.Line
		);

		var nameFont = _fonts.Bold(13);
		var name = Painter.Fit(g, device.Name, nameFont, Width - 20);
		Painter.Text(
			g,
			name,
			nameFont,
			lit ? Theme.BrassLight
				: Enabled ? Theme.Lerp(Theme.Text, Theme.BrassLight, Hover)
				: Theme.Muted,
			10,
			3
		);
		Painter.Text(
			g,
			device.EndPoint.ToString(),
			_fonts.Regular(10),
			lit ? Theme.Brass : Theme.Muted,
			10,
			19
		);
	}
}
