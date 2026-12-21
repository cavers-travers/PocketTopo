using System;
using System.Collections;

namespace PocketTopo;

/// <summary>Shot received from the Cavway X1, converted to PocketTopo units.</summary>
internal class CavwayShot
{
	internal byte[] packet;

	/// <summary>Distance in mm.</summary>
	internal int dist;

	internal short azimuth;

	internal short incl;

	internal byte roll;

	/// <summary>Date and time of the shot by the instrument clock.</summary>
	internal DateTime time;

	/// <summary>Calibration shot - we acknowledge it, but it does not go to the table.</summary>
	internal bool calibration;

	/// <summary>The instrument reported exceeded accuracy ("ACC ERR").</summary>
	internal bool error;

	/// <summary>Mark set in the instrument: 0 none, 1 Generic, 2 Backsight, 3 Ridge, 4 Feature.</summary>
	internal int mark;

	/// <summary>Shot date; when the instrument clock is not set - today's date.</summary>
	internal DateTime Day(DateTime today)
	{
		return (time.Year >= 2024 && time.Date <= today.Date.AddDays(1.0)) ? time.Date : today.Date;
	}

	internal string Comment()
	{
		string text = mark switch
		{
			1 => "Generic", 
			2 => "Backsight", 
			3 => "Ridge", 
			4 => "Feature", 
			_ => "", 
		};
		if (error)
		{
			text = ((text == "") ? "" : (text + ", ")) + "ACC ERR";
		}
		return (text == "") ? null : text;
	}
}

/// <summary>
/// Cavway X1 support according to the manufacturer's document "Cavway X1 Communication Protocol" 1.0.
/// The instrument sends final values after the calibration correction. Each packet has 64 bytes
/// and must be acknowledged, otherwise the instrument sends it again.
/// The radio communication itself is in the CavwayRadio class.
/// </summary>
internal static class Cavway
{
	internal enum State
	{
		Off,
		Searching,
		Connecting,
		Connected,
		NotFound,
		Lost,
		Failed,
		NoBluetooth,
		Denied,
		Unsupported
	}

	internal delegate void Sender(byte[] data);

	/// <summary>Name in the "Port" menu and in the settings.</summary>
	internal const string PortName = "Cavway X1 (BLE)";

	internal const int PacketSize = 64;

	private const int SearchSeconds = 30;

	internal static volatile State state;

	/// <summary>Name of the connected instrument, e.g. CavwayX1-1234.</summary>
	internal static volatile string deviceName = "";

	/// <summary>Sending to the instrument; null when not connected.</summary>
	internal static volatile Sender sender;

	private static Queue queue = new Queue();

	private static byte[] last;

	private static bool lastStored;

	private static int seconds;

	/// <summary>A new shot arrived (called from the communication thread).</summary>
	internal static event EventHandler DataReady;

	/// <summary>Bluetooth LE instruments. Apart from Cavway the support is experimental (based on TopoDroid code, GPL).</summary>
	internal enum Model
	{
		Cavway,
		DistoXBle,
		Bric,
		Sap
	}

	/// <summary>Names in the "Port" menu, in Model order.</summary>
	internal static readonly string[] PortNames = new string[4]
	{
		PortName,
		"DistoX-BLE (BLE, experimental)",
		"BRIC4/BRIC5 (BLE, experimental)",
		"SAP5/SAP6 (BLE, experimental)"
	};

	/// <summary>"Nordic UART" service: Cavway, DistoX-BLE and SAP5.</summary>
	internal const string UartService = "6e400001-b5a3-f393-e0a9-e50e24dcca9e";

	internal const string UartWrite = "6e400002-b5a3-f393-e0a9-e50e24dcca9e";

	internal const string Sap6Service = "137c4435-8a64-4bcb-93f1-3792c6bdc965";

	internal const string Sap6Write = "137c4435-8a64-4bcb-93f1-3792c6bdc967";

	internal const string BricService = "000058d0-0000-1000-8000-00805f9b34fb";

	/// <summary>BRIC: main measurement (time, distance, azimuth, inclination).</summary>
	internal const string BricPrimary = "000058d1-0000-1000-8000-00805f9b34fb";

	internal const string BricControlService = "000058e0-0000-1000-8000-00805f9b34fb";

	internal const string BricControl = "000058e1-0000-1000-8000-00805f9b34fb";

	internal static Model model
	{
		get
		{
			int i = Array.IndexOf(PortNames, Config.portName);
			return (i < 0) ? Model.Cavway : ((Model)i);
		}
	}

	internal static bool Selected => Array.IndexOf(PortNames, Config.portName) >= 0;

	/// <summary>Whether the advertised name belongs to the selected instrument.</summary>
	internal static bool Matches(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string[] prefixes = model switch
		{
			Model.DistoXBle => new string[2] { "DistoX", "XBLE" },
			Model.Bric => new string[1] { "BRIC" },
			Model.Sap => new string[2] { "SAP", "Shetland" },
			_ => new string[1] { "Cavway" },
		};
		foreach (string prefix in prefixes)
		{
			if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Instrument services: data services and the characteristic for sending (may be missing).</summary>
	internal static string[] Services()
	{
		return model switch
		{
			Model.Bric => new string[2] { BricService, BricControlService },
			Model.Sap => new string[2] { Sap6Service, UartService },
			_ => new string[1] { UartService },
		};
	}

	internal static bool IsWriter(string id)
	{
		id = id.ToLowerInvariant();
		return id == UartWrite || id == Sap6Write || id == BricControl;
	}

	/// <summary>DistoX packet (8 bytes) at offset o: shot only (type 1).</summary>
	private static CavwayShot DistoXPacket(byte[] p, int o)
	{
		CavwayShot shot = new CavwayShot();
		int dist = p[o + 1] | (p[o + 2] << 8) | ((p[o] & 0x40) << 10);
		if (dist > 100000)
		{
			dist = (dist - 90000) * 10;
		}
		shot.dist = dist;
		shot.azimuth = (short)(p[o + 3] | (p[o + 4] << 8));
		shot.incl = (short)Math.Max(-16384, Math.Min(16384, (int)(short)(p[o + 5] | (p[o + 6] << 8))));
		shot.roll = p[o + 7];
		shot.calibration = (p[o] & 0x3F) != 1;
		return shot;
	}

	/// <summary>Shot in metres and degrees (BRIC, SAP6).</summary>
	internal static CavwayShot FromDegrees(double meters, double azimuth, double clino, double roll)
	{
		if (double.IsNaN(meters) || double.IsNaN(azimuth) || double.IsNaN(clino) || meters < 0.0 || meters > 2000.0)
		{
			return null;
		}
		CavwayShot shot = new CavwayShot();
		shot.dist = (int)Math.Round(meters * 1000.0);
		azimuth = (azimuth % 360.0 + 360.0) % 360.0;
		shot.azimuth = (short)((int)Math.Round(azimuth / 360.0 * 65536.0) & 0xFFFF);
		shot.incl = (short)Math.Max(-16384, Math.Min(16384, (int)Math.Round(clino / 360.0 * 65536.0)));
		shot.roll = double.IsNaN(roll) ? ((byte)0) : ((byte)((int)Math.Round(roll / 360.0 * 256.0) & 0xFF));
		return shot;
	}

	private static float Float(byte[] p, int o)
	{
		return BitConverter.ToSingle(BitConverter.IsLittleEndian ? p : new byte[4] { p[o + 3], p[o + 2], p[o + 1], p[o] }, BitConverter.IsLittleEndian ? o : 0);
	}

	/// <summary>Decodes a packet of the selected instrument; source = the characteristic it came from.</summary>
	internal static CavwayShot ParseAny(byte[] p, string source)
	{
		if (p == null)
		{
			return null;
		}
		CavwayShot shot = null;
		switch (model)
		{
		case Model.Cavway:
			return Parse(p);
		case Model.DistoXBle:
			// 17 bytes: kind, DistoX data packet, DistoX vector packet.
			if (p.Length == 17)
			{
				shot = DistoXPacket(p, 1);
			}
			break;
		case Model.Sap:
			if (p.Length == 8)
			{
				shot = DistoXPacket(p, 0);
			}
			else if (p.Length == 17)
			{
				// SAP6: packet number, then azimuth, inclination, roll [degrees], distance [m].
				shot = FromDegrees(Float(p, 13), Float(p, 1), Float(p, 5), Float(p, 9));
			}
			break;
		case Model.Bric:
			if (p.Length >= 20 && (source == null || source.ToLowerInvariant() == BricPrimary))
			{
				shot = FromDegrees(Float(p, 8), Float(p, 12), Float(p, 16), double.NaN);
				if (shot != null)
				{
					try
					{
						shot.time = new DateTime(p[0] | (p[1] << 8), p[2], p[3], p[4], p[5], p[6]);
					}
					catch
					{
					}
				}
			}
			break;
		}
		if (shot != null)
		{
			shot.packet = p;
		}
		return shot;
	}

	internal static bool IsOpen => state == State.Searching || state == State.Connecting || state == State.Connected;

	internal static CavwayShot Parse(byte[] p)
	{
		if (p == null || p.Length < PacketSize || (p[0] != 1 && p[0] != 2))
		{
			return null;
		}
		CavwayShot shot = new CavwayShot();
		shot.packet = p;
		shot.dist = (p[2] << 16) | (p[4] << 8) | p[3];
		// Full turn = 2^16, the same as in PocketTopo.
		shot.azimuth = (short)(p[5] | (p[6] << 8));
		shot.incl = (short)Math.Max(-16384, Math.Min(16384, (int)(short)(p[7] | (p[8] << 8))));
		shot.roll = p[10];
		uint num = (uint)(p[17] | (p[18] << 8) | (p[19] << 16) | (p[20] << 24));
		// The instrument clock runs on local time, so we do not convert the time zone.
		shot.time = new DateTime(1970, 1, 1).AddSeconds(num);
		shot.calibration = p[0] == 2 || (p[1] & 1) == 0;
		shot.error = p[45] != 255;
		// Bits 1-3: 7 = no mark, 3 Generic, 2 Backsight, 1 Ridge, 0 Feature.
		int num2 = (p[1] >> 1) & 7;
		shot.mark = (num2 <= 3) ? (4 - num2) : 0;
		return shot;
	}

	/// <summary>Frame sent over BLE: "data:", length, content, CR LF.</summary>
	internal static byte[] Frame(params byte[] payload)
	{
		byte[] array = new byte[payload.Length + 8];
		array[0] = 100;
		array[1] = 97;
		array[2] = 116;
		array[3] = 97;
		array[4] = 58;
		array[5] = (byte)payload.Length;
		payload.CopyTo(array, 6);
		array[array.Length - 2] = 13;
		array[array.Length - 1] = 10;
		return array;
	}

	private static void Send(params byte[] payload)
	{
		Sender s = sender;
		if (s != null)
		{
			s(Frame(payload));
		}
	}

	private static void Acknowledge(byte[] packet)
	{
		Sender s = sender;
		if (s == null || packet == null)
		{
			return;
		}
		switch (model)
		{
		case Model.Cavway:
			s(Frame((byte)(packet[1] | 0x55)));
			break;
		case Model.DistoXBle:
			s(Frame((byte)((packet[1] & 0x80) | 0x55)));
			break;
		case Model.Sap:
			if (packet.Length == 17)
			{
				s(new byte[1] { (byte)(packet[0] + 0x55) });
			}
			break;
		}
	}

	private static bool Same(byte[] a, byte[] b)
	{
		if (a == null || b == null || a.Length != b.Length)
		{
			return false;
		}
		for (int i = 0; i < a.Length; i++)
		{
			if (a[i] != b[i])
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>Data from the instrument. Called from the communication thread.</summary>
	internal static void Receive(byte[] data)
	{
		Receive(data, null);
	}

	internal static void Receive(byte[] data, string source)
	{
		CavwayShot shot = ParseAny(data, source);
		if (shot == null)
		{
			return;
		}
		bool ack = false;
		lock (queue)
		{
			if (Same(data, last))
			{
				// Repeat, because the acknowledgement did not arrive.
				ack = lastStored;
				shot = null;
			}
			else
			{
				last = data;
				lastStored = shot.calibration;
				ack = shot.calibration;
				if (!shot.calibration)
				{
					queue.Enqueue(shot);
				}
			}
		}
		if (ack)
		{
			Acknowledge(data);
		}
		else if (shot != null)
		{
			DataReady?.Invoke(null, EventArgs.Empty);
		}
	}

	/// <summary>Next shot to save, or null.</summary>
	internal static CavwayShot Next()
	{
		lock (queue)
		{
			return (queue.Count > 0) ? ((CavwayShot)queue.Dequeue()) : null;
		}
	}

	/// <summary>The shot is already in the table - only now may the instrument consider it delivered.</summary>
	internal static void Stored(CavwayShot shot)
	{
		lock (queue)
		{
			if (shot.packet == last)
			{
				lastStored = true;
			}
		}
		Acknowledge(shot.packet);
	}

	internal static bool SendCommand(byte command)
	{
		if (state != State.Connected)
		{
			Open();
			return false;
		}
		switch (model)
		{
		case Model.Bric:
		{
			// BRIC accepts text commands.
			string text = command switch
			{
				54 => "laser",
				56 => "shot",
				_ => null,
			};
			Sender s = sender;
			if (text != null && s != null)
			{
				s(System.Text.Encoding.ASCII.GetBytes(text));
			}
			return text != null;
		}
		case Model.Sap:
		{
			Sender s = sender;
			s?.Invoke(new byte[1] { command });
			return s != null;
		}
		default:
			Send(command);
			return true;
		}
	}

	internal static void Open()
	{
		if (IsOpen)
		{
			return;
		}
		seconds = 0;
#if POCKETPC
		state = State.Unsupported;
#else
#if !MOBILE
		// Windows 7 (6.1) has no BLE support.
		if (Environment.OSVersion.Version < new Version(6, 2))
		{
			state = State.Unsupported;
			return;
		}
#endif
		try
		{
			state = State.Searching;
			CavwayRadio.Start();
		}
		catch (TypeLoadException)
		{
			state = State.Unsupported;
		}
		catch
		{
			state = State.NoBluetooth;
		}
#endif
	}

	internal static void Close()
	{
		if (state == State.Off)
		{
			return;
		}
		bool open = IsOpen;
		state = State.Off;
		sender = null;
#if !POCKETPC
		if (open)
		{
			try
			{
				CavwayRadio.Stop();
			}
			catch
			{
			}
			// The instrument may have been found just before stopping.
			state = State.Off;
		}
#endif
	}

	/// <summary>Called every second by the program timer.</summary>
	internal static void Tick(bool autoConnect)
	{
		seconds++;
		if (state == State.Searching && !autoConnect && seconds >= SearchSeconds)
		{
			Close();
			state = State.NotFound;
		}
		else if (!IsOpen && state != State.Unsupported && autoConnect && seconds >= 12)
		{
			Open();
		}
	}
}
