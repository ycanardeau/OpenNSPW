using Aigamo.Otsuki.Bluetooth;
using Aigamo.Saruhashi;
using DrawingColor = System.Drawing.Color;
using DrawingRectangle = System.Drawing.Rectangle;
using DrawingSize = System.Drawing.Size;

namespace OpenNspw.App.Controls;

// Hosting or joining a game: the player's name, whether to host, and the address and the port, as the original's
// connection dialog (IDD_ADDRESS_OVERRIDE) asks for them. Where the app may use Bluetooth, tabs above the panel also
// choose between the Internet and Bluetooth, the dialog's service providers; over Bluetooth, a guest gives the host's
// device instead of the address and the port, typed or chosen from the paired devices. The form shows what the dialog has (Fill), and
// reports what the user does. Tab moves between the fields, Enter connects and Escape goes back.
internal sealed class ConnectionForm : Form
{
	// How many paired devices the form shows at a time, on pages that ‹ and › turn.
	private const int DevicesPerPage = 4;

	private readonly UIFonts _fonts;
	private readonly IAppHost _appHost;
	private readonly DrawingRectangle _panelBounds;
	private readonly ActionButton _host;
	private readonly ActionButton _join;
	private readonly TabButton? _internet;
	private readonly TabButton? _bluetooth;
	private readonly TextField _name;
	private readonly TextField _address;
	private readonly TextField _port;
	private readonly TextField _device;

	// The computer's own Bluetooth address, which a host shows its guest.
	private readonly TextField _localDevice;
	private readonly DeviceButton[] _deviceButtons;
	private readonly PageButton _previousDevices;
	private readonly PageButton _nextDevices;
	private readonly ActionButton _connect;
	private bool _isHost;
	private bool _overBluetooth;
	private bool _canConnect;
	private IReadOnlyList<BluetoothDevice> _pairedDevices = [];

	// The page of paired devices shown.
	private int _devicePage;

	// Whether Bluetooth is on, once the devices have been read (ShowBluetoothDevices): null until then.
	private bool? _isBluetoothOn;

	// Whether the form shows the device's own name rather than its address, which the system hides.
	private bool _showsLocalName;

	// Until the dialog's fields come (Fill), first and after switching hosting or the service provider, which set them
	// again. The form shows the choice at once, and takes no other until then.
	private bool _awaitsFill = true;

	// Whether the dialog's fields have come once: until then, the form is dimmed.
	private bool _hasFilled;

	// Whether the user connected while the form awaited the fields, so that it connects once they come.
	private bool _connectsOnFill;

	// The address the dialog gave last for joining over the Internet, which the form shows as soon as that is chosen, as
	// the dialog gives it again.
	private string _joinAddress = "";

	public event EventHandler? HostClicked;

	public event EventHandler? BluetoothClicked;

	public event EventHandler? Connecting;

	public event EventHandler? EditingScenario;

	public event EventHandler? Canceled;

	public string PlayerName => _name.Text;

	public bool IsHost => _isHost;

	public bool OverBluetooth => _overBluetooth;

	public string Address => _address.Text;

	public string Port => _port.Text;

	// The last message the game showed, such as a failure to connect.
	public string Status { get; set; } = "";

	private bool ShowsPairedDevices => _overBluetooth && !_isHost && _pairedDevices.Count > 0;

	private int DevicePages => Math.Max(1, (_pairedDevices.Count + DevicesPerPage - 1) / DevicesPerPage);

	// Whether `device` is the one whose address is in the host's field.
	private bool IsChosen(BluetoothDevice device)
	{
		return BluetoothEndPoint.TryParse(_device.Text.Trim(), out var chosen)
			&& chosen!.Equals(device.EndPoint);
	}

	private void UpdateControls()
	{
		_host.IsPrimary = _isHost;
		_join.IsPrimary = !_isHost;
		_host.Enabled = _join.Enabled = _canConnect && _hasFilled;
		if (_internet is not null && _bluetooth is not null)
		{
			_internet.IsSelected = !_overBluetooth;
			_bluetooth.IsSelected = _overBluetooth;
			_internet.Enabled = _bluetooth.Enabled = _canConnect && _hasFilled;
		}

		_name.Enabled = _port.Enabled = _hasFilled;
		_address.Enabled = !_isHost && _hasFilled;
		_address.PlaceholderText = _isHost
			? Texts.HostAddressPlaceholder
			: Texts.JoinAddressPlaceholder;
		_address.Visible = _port.Visible = !_overBluetooth;

		_device.Visible = _overBluetooth && !_isHost;
		_device.Enabled = _hasFilled;
		_localDevice.Visible = _overBluetooth && _isHost;
		for (var i = 0; i < _deviceButtons.Length; i++)
		{
			var button = _deviceButtons[i];
			var index = _devicePage * DevicesPerPage + i;
			button.Device = index < _pairedDevices.Count ? _pairedDevices[index] : null;
			button.Visible = ShowsPairedDevices && button.Device is not null;
			button.Enabled = _hasFilled;
			button.IsChosen = button.Device is { } device && IsChosen(device);
		}

		_previousDevices.Visible = _nextDevices.Visible = ShowsPairedDevices && DevicePages > 1;
		_previousDevices.Enabled = _nextDevices.Enabled = _hasFilled;

		_connect.Enabled = _canConnect && _hasFilled;
		_connect.Text =
			!_hasFilled ? "…"
			: !_canConnect ? Texts.Connecting
			: _isHost ? Texts.HostGame
			: Texts.JoinGame;
	}

	// Turns the pages of paired devices by `pages`, from the last to the first and back.
	private void TurnDevicePages(int pages)
	{
		_devicePage = ((_devicePage + pages) % DevicePages + DevicePages) % DevicePages;
		UpdateControls();
	}

	// The host's Bluetooth address, as typed or chosen.
	public string Device
	{
		get => _device.Text;
		set
		{
			_device.Text = value;
			UpdateControls();
		}
	}

	// Whether the game can connect now: not while it is connecting.
	public bool CanConnect
	{
		get => _canConnect;
		set
		{
			_canConnect = value;
			UpdateControls();
		}
	}

	private void Connect()
	{
		if (!_canConnect)
			return;

		if (_awaitsFill)
			_connectsOnFill = true;
		else
			Connecting?.Invoke(this, EventArgs.Empty);
	}

	// One of two choices, each switching something through the dialog, which sets the fields again once Filled. The form
	// shows the choice (choose) at once, so as not to flicker.
	private T AddChoice<T>(T button, Func<bool> isChosen, Action choose, Action click)
		where T : FlatButton
	{
		button.Click += (_, _) =>
		{
			if (!isChosen() && !_awaitsFill)
			{
				_awaitsFill = true;
				choose();
				_address.Text = _isHost ? "" : _joinAddress;
				UpdateControls();
				click();
			}
		};
		Controls.Add(button);
		return button;
	}

	// A segment of the choice between hosting and joining.
	private ActionButton CreateSegment(DrawingRectangle bounds, string text, bool isHost)
	{
		return AddChoice(
			new ActionButton(_fonts) { Bounds = bounds, Text = text },
			() => _isHost == isHost,
			() => _isHost = isHost,
			() => HostClicked?.Invoke(this, EventArgs.Empty)
		);
	}

	// A tab of the choice between the Internet and Bluetooth, which switches the panel's fields.
	private TabButton CreateTab(DrawingRectangle bounds, string text, bool overBluetooth)
	{
		return AddChoice(
			new TabButton(_fonts) { Bounds = bounds, Text = text },
			() => _overBluetooth == overBluetooth,
			() => _overBluetooth = overBluetooth,
			() => BluetoothClicked?.Invoke(this, EventArgs.Empty)
		);
	}

	private TextField CreateField(DrawingRectangle bounds, string title)
	{
		var field = new TextField(_fonts, _appHost) { Bounds = bounds, Title = title };
		Controls.Add(field);
		return field;
	}

	// A paired device, which fills the host's address when clicked.
	private DeviceButton CreateDeviceButton(DrawingRectangle bounds)
	{
		var button = new DeviceButton(_fonts) { Bounds = bounds, Visible = false };
		button.Click += (_, _) =>
		{
			if (button.Device is { } device)
				Device = device.EndPoint.ToString();
		};
		Controls.Add(button);
		return button;
	}

	// A button that turns the pages of paired devices.
	private PageButton CreatePageButton(DrawingRectangle bounds, int pages)
	{
		var button = new PageButton(pages) { Bounds = bounds, Visible = false };
		button.Click += (_, _) => TurnDevicePages(button.Pages);
		Controls.Add(button);
		return button;
	}

	// appHost: what writes the fields' text where the system has its own text box (IAppHost.EditText). offersBluetooth:
	// whether the app may use Bluetooth, so that the form offers it beside the Internet.
	public ConnectionForm(UIFonts fonts, IAppHost appHost, bool offersBluetooth)
	{
		_fonts = fonts;
		_appHost = appHost;
		_panelBounds = new DrawingRectangle(262, offersBluetooth ? 188 : 176, 500, 440);
		Size = new DrawingSize(all_head.SCRN_WIDTH, all_head.SCRN_HEIGHT);
		BackColor = DrawingColor.Transparent;
		KeyPreview = true;

		var (x, width, y) = (_panelBounds.X + 32, _panelBounds.Width - 64, _panelBounds.Y);
		_host = CreateSegment(new DrawingRectangle(x, y + 32, width / 2, 40), Texts.Host, true);
		_join = CreateSegment(
			new DrawingRectangle(x + width / 2, y + 32, width / 2, 40),
			Texts.Join,
			false
		);
		if (offersBluetooth)
		{
			_internet = CreateTab(
				new DrawingRectangle(x, y - 44, 144, 32),
				Texts.Internet,
				false
			);
			_bluetooth = CreateTab(
				new DrawingRectangle(x + 160, y - 44, 144, 32),
				Texts.Bluetooth,
				true
			);
		}

		_name = CreateField(new DrawingRectangle(x, y + 124, width, 40), Texts.PlayerName);
		_address = CreateField(new DrawingRectangle(x, y + 206, width, 40), Texts.Address);
		_device = CreateField(new DrawingRectangle(x, y + 206, width, 40), Texts.HostDevice);
		_device.PlaceholderText = Texts.HostDevicePlaceholder;
		_device.Edited += (_, _) => UpdateControls();
		_localDevice = CreateField(new DrawingRectangle(x, y + 206, width, 40), Texts.ThisDevice);
		_localDevice.Enabled = false;
		_localDevice.PlaceholderText = Texts.BluetoothOff;
		_port = CreateField(new DrawingRectangle(x, y + 288, 160, 40), Texts.Port);
		_deviceButtons =
		[
			.. Enumerable
				.Range(0, DevicesPerPage)
				.Select(i =>
					CreateDeviceButton(
						new DrawingRectangle(
							x + i % 2 * (width / 2 + 4),
							y + 282 + i / 2 * 38,
							width / 2 - 4,
							34
						)
					)
				),
		];
		_previousDevices = CreatePageButton(new DrawingRectangle(x + width - 64, y + 256, 30, 24), -1);
		_nextDevices = CreatePageButton(new DrawingRectangle(x + width - 30, y + 256, 30, 24), 1);

		_connect = new ActionButton(fonts)
		{
			Bounds = new DrawingRectangle(x, y + 360, width, 48),
			IsPrimary = true,
		};
		_connect.Click += (_, _) => Connect();
		Controls.Add(_connect);

		var back = new ActionButton(fonts)
		{
			Bounds = new DrawingRectangle(48, 688, 150, 44),
			Text = Texts.Back,
		};
		back.Click += (_, _) => Canceled?.Invoke(this, EventArgs.Empty);
		Controls.Add(back);

		var editor = new ActionButton(fonts)
		{
			Bounds = new DrawingRectangle(756, 688, 220, 44),
			Text = Texts.ScenarioEditor,
		};
		editor.Click += (_, _) => EditingScenario?.Invoke(this, EventArgs.Empty);
		Controls.Add(editor);

		UpdateControls();
	}

	// Fills the fields with what the game's dialog has: the saved name and address, its default port, which it sets
	// again whenever hosting is switched, and whether its service provider is Bluetooth. Over Bluetooth, the dialog
	// empties the address and the port, which the form keeps for the Internet.
	public void Fill(
		string playerName,
		bool isHost,
		bool overBluetooth,
		string address,
		string port
	)
	{
		_name.Text = playerName;
		_isHost = isHost;
		_overBluetooth = overBluetooth;
		if (!overBluetooth)
		{
			_address.Text = address;
			_port.Text = port;
			if (!isHost)
				_joinAddress = address;
		}

		_awaitsFill = false;
		_hasFilled = true;
		UpdateControls();
		if (_connectsOnFill)
		{
			_connectsOnFill = false;
			Connect();
		}
	}

	// Shows the computer's own Bluetooth address, which a guest joins, or null if Bluetooth is off, and the paired
	// devices, which a guest can choose from, the chosen one first, on the first page.
	// localAddress: the device's own address; or where the system hides it, localName, its name, which guests see among
	// their paired devices.
	public void ShowBluetoothDevices(
		string? localAddress,
		string? localName,
		IReadOnlyList<BluetoothDevice> pairedDevices
	)
	{
		_showsLocalName = localAddress is null && localName is not null;
		_localDevice.Text = localAddress ?? localName ?? "";
		_isBluetoothOn = localAddress is not null || localName is not null;
		_pairedDevices = [.. pairedDevices.OrderByDescending(IsChosen)];
		_devicePage = 0;
		UpdateControls();
	}

	// The fields that take the focus in turn with Tab.
	private void FocusNextField()
	{
		TextField[] fields =
			_overBluetooth && _isHost ? [_name]
			: _overBluetooth ? [_name, _device]
			: _isHost ? [_name, _port]
			: [_name, _address, _port];
		var current = Array.FindIndex(fields, f => f.Focused);
		fields[(current + 1) % fields.Length].Focus();
	}

	protected override void OnKeyDown(KeyEventArgs e)
	{
		base.OnKeyDown(e);
		switch (e.KeyCode)
		{
			case Keys.Tab:
				FocusNextField();
				break;
			case Keys.Enter:
				Connect();
				break;
			case Keys.Escape:
				Canceled?.Invoke(this, EventArgs.Empty);
				break;
			case Keys.PageUp when ShowsPairedDevices:
				TurnDevicePages(-1);
				break;
			case Keys.PageDown when ShowsPairedDevices:
				TurnDevicePages(1);
				break;
		}
	}

	private void PaintLabel(Aigamo.Saruhashi.Graphics graphics, string text, int y)
	{
		Painter.SpacedText(
			graphics,
			text,
			_fonts.Bold(12),
			Theme.Brass,
			_panelBounds.X + 32,
			_panelBounds.Y + y,
			2
		);
	}

	// The label of the paired devices, and which page of them is shown, beside ‹ and ›.
	private void PaintPairedDevices(Aigamo.Saruhashi.Graphics graphics)
	{
		PaintLabel(graphics, Texts.PairedDevices, 262);
		if (DevicePages <= 1)
			return;

		var font = _fonts.Regular(12);
		var page = $"{_devicePage + 1} / {DevicePages}";
		Painter.Text(
			graphics,
			page,
			font,
			Theme.Muted,
			_previousDevices.Bounds.Left - 10 - Painter.Measure(graphics, page, font).Width,
			_panelBounds.Y + 261
		);
	}

	// Why a guest has no device to choose: none is paired, or Bluetooth is off.
	private void PaintNoPairedDevices(Aigamo.Saruhashi.Graphics graphics, bool isBluetoothOn)
	{
		PaintLabel(graphics, Texts.PairedDevices, 262);
		var font = _fonts.Regular(13);
		foreach (
			var (line, i) in Painter
				.Wrap(
					graphics,
					isBluetoothOn ? Texts.NoPairedDevices : Texts.BluetoothOff,
					font,
					_panelBounds.Width - 64
				)
				.Take(3)
				.Select((l, i) => (l, i))
		)
			Painter.Text(
				graphics,
				line,
				font,
				Theme.Muted,
				_panelBounds.X + 32,
				_panelBounds.Y + 284 + i * 20
			);
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		base.OnPaint(e);
		var g = e.Graphics;
		Painter.SpacedText(g, Texts.MultiplayerKicker, _fonts.Bold(12), Theme.Brass, 48, 34, 3);
		Painter.Text(g, Texts.Connect, _fonts.Bold(34), Theme.Text, 48, 52);
		Painter.Text(g, Texts.ConnectDescription, _fonts.Regular(14), Theme.Muted, 48, 104);

		Painter.Fill(g, _panelBounds, Theme.Alpha(Theme.Panel, 0.9f));
		Painter.Frame(g, _panelBounds, Theme.Alpha(Theme.Line, 0.9f));
		Painter.Brackets(g, _panelBounds, 16, Theme.Brass);
		PaintLabel(g, Texts.PlayerName, 100);
		if (_overBluetooth)
		{
			PaintLabel(
				g,
				!_isHost ? Texts.HostDevice
					: _showsLocalName ? Texts.ThisDeviceName
					: Texts.ThisDevice,
				182
			);
			if (ShowsPairedDevices)
				PaintPairedDevices(g);
			else if (!_isHost && _isBluetoothOn is { } isOn)
				PaintNoPairedDevices(g, isOn);
		}
		else
		{
			PaintLabel(g, Texts.Address, 182);
			PaintLabel(g, Texts.Port, 264);
		}

		if (Status.Length > 0)
		{
			var font = _fonts.Regular(15);
			foreach (
				var (line, i) in Painter
					.Wrap(g, Status, font, _panelBounds.Width)
					.Take(3)
					.Select((l, i) => (l, i))
			)
				Painter.Text(
					g,
					line,
					font,
					Theme.Alert,
					_panelBounds.X,
					_panelBounds.Bottom + 18 + i * 24
				);
		}
	}
}
