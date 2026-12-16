using System;
using System.Collections;

namespace PocketTopo;

/// <summary>Pomiar odebrany z Cavway X1, przeliczony na jednostki PocketTopo.</summary>
internal class CavwayShot
{
	internal byte[] packet;

	/// <summary>Odleglosc w mm.</summary>
	internal int dist;

	internal short azimuth;

	internal short incl;

	internal byte roll;

	/// <summary>Data i godzina pomiaru wedlug zegara przyrzadu.</summary>
	internal DateTime time;

	/// <summary>Pomiar kalibracyjny - potwierdzamy odbior, ale nie trafia do tabeli.</summary>
	internal bool calibration;

	/// <summary>Przyrzad zglosil przekroczenie dokladnosci ("ACC ERR").</summary>
	internal bool error;

	/// <summary>Znacznik nadany w przyrzadzie: 0 brak, 1 Generic, 2 Backsight, 3 Ridge, 4 Feature.</summary>
	internal int mark;

	/// <summary>Data pomiaru; gdy zegar przyrzadu nie jest ustawiony - podana data dzisiejsza.</summary>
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
/// Obsluga Cavway X1 wedlug dokumentu producenta "Cavway X1 Communication Protocol" 1.0.
/// Przyrzad wysyla gotowe wartosci po korekcie kalibracyjnej. Kazdy pakiet ma 64 bajty
/// i musi byc potwierdzony, inaczej przyrzad wysyla go ponownie.
/// Sama lacznosc radiowa jest w klasie CavwayRadio.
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

	/// <summary>Nazwa w menu "Port" i w ustawieniach.</summary>
	internal const string PortName = "Cavway X1 (BLE)";

	internal const int PacketSize = 64;

	private const int SearchSeconds = 30;

	internal static volatile State state;

	/// <summary>Nazwa polaczonego przyrzadu, np. CavwayX1-1234.</summary>
	internal static volatile string deviceName = "";

	/// <summary>Wysylanie do przyrzadu; null, gdy nie ma polaczenia.</summary>
	internal static volatile Sender sender;

	private static Queue queue = new Queue();

	private static byte[] last;

	private static bool lastStored;

	private static int seconds;

	/// <summary>Przyszedl nowy pomiar (wywolywane z watku lacznosci).</summary>
	internal static event EventHandler DataReady;

	internal static bool Selected => Config.portName == PortName;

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
		// Pelny obrot = 2^16, tak samo jak w PocketTopo.
		shot.azimuth = (short)(p[5] | (p[6] << 8));
		shot.incl = (short)Math.Max(-16384, Math.Min(16384, (int)(short)(p[7] | (p[8] << 8))));
		shot.roll = p[10];
		uint num = (uint)(p[17] | (p[18] << 8) | (p[19] << 16) | (p[20] << 24));
		// Zegar przyrzadu chodzi wedlug czasu lokalnego, wiec nie przeliczamy strefy.
		shot.time = new DateTime(1970, 1, 1).AddSeconds(num);
		shot.calibration = p[0] == 2 || (p[1] & 1) == 0;
		shot.error = p[45] != 255;
		// Bity 1-3: 7 = brak znacznika, 3 Generic, 2 Backsight, 1 Ridge, 0 Feature.
		int num2 = (p[1] >> 1) & 7;
		shot.mark = (num2 <= 3) ? (4 - num2) : 0;
		return shot;
	}

	/// <summary>Ramka wysylana przez BLE: "data:", dlugosc, tresc, CR LF.</summary>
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
		Send((byte)(packet[1] | 0x55));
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

	/// <summary>Dane z przyrzadu. Wywolywane z watku lacznosci.</summary>
	internal static void Receive(byte[] data)
	{
		CavwayShot shot = Parse(data);
		if (shot == null)
		{
			return;
		}
		bool ack = false;
		lock (queue)
		{
			if (Same(data, last))
			{
				// Powtorka, bo potwierdzenie nie dotarlo.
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

	/// <summary>Kolejny pomiar do zapisania albo null.</summary>
	internal static CavwayShot Next()
	{
		lock (queue)
		{
			return (queue.Count > 0) ? ((CavwayShot)queue.Dequeue()) : null;
		}
	}

	/// <summary>Pomiar jest juz w tabeli - dopiero teraz przyrzad moze go uznac za przeslany.</summary>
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
		Send(command);
		return true;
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
		// Windows 7 (6.1) nie ma obslugi BLE.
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
			// Przyrzad mogl zostac znaleziony tuz przed zatrzymaniem.
			state = State.Off;
		}
#endif
	}

	/// <summary>Wywolywane co sekunde z zegara programu.</summary>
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
