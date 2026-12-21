using System;
using System.Collections.Generic;
using Android.App;
using Android.Bluetooth;
using Android.Bluetooth.LE;
using Android.Content;
using Android.OS;
using Android.Runtime;
using Java.Util;

namespace PocketTopo;

/// <summary>Polaczenie Bluetooth Low Energy z Cavway X1 na Androidzie (na PC: PocketTopo/CavwayRadio.cs).</summary>
internal static class CavwayRadio
{
	private static readonly UUID NotifyId = UUID.FromString("00002902-0000-1000-8000-00805f9b34fb");

	private static readonly object sync = new object();

	private static readonly Handler handler = new Handler(Looper.MainLooper);

	private static BluetoothLeScanner scanner;

	private static Scan scan;

	private static Connection connection;

	internal static void Start()
	{
		Stop();
		BluetoothManager manager = (BluetoothManager)Application.Context.GetSystemService(Context.BluetoothService);
		BluetoothAdapter adapter = manager?.Adapter;
		if (adapter == null || !adapter.IsEnabled || adapter.BluetoothLeScanner == null)
		{
			throw new InvalidOperationException();
		}
		ScanSettings settings = new ScanSettings.Builder().SetScanMode(Android.Bluetooth.LE.ScanMode.LowLatency).Build();
		lock (sync)
		{
			scanner = adapter.BluetoothLeScanner;
			scan = new Scan();
			scanner.StartScan(null, settings, scan);
		}
	}

	internal static void Stop()
	{
		Connection c;
		lock (sync)
		{
			StopScan();
			c = connection;
			connection = null;
			Cavway.sender = null;
		}
		c?.Close();
	}

	private static void StopScan()
	{
		if (scan != null)
		{
			try
			{
				scanner.StopScan(scan);
			}
			catch
			{
			}
			scan = null;
		}
	}

	private class Scan : ScanCallback
	{
		public override void OnScanResult([GeneratedEnum] ScanCallbackType type, ScanResult result)
		{
			string name = result.ScanRecord?.DeviceName ?? result.Device.Name;
			if (!Cavway.Matches(name))
			{
				return;
			}
			lock (sync)
			{
				if (scan != this)
				{
					return;
				}
				StopScan();
				Cavway.deviceName = name;
				Cavway.state = Cavway.State.Connecting;
				connection = new Connection();
				connection.Open(result.Device);
			}
		}

		public override void OnScanFailed([GeneratedEnum] ScanFailure errorCode)
		{
			lock (sync)
			{
				if (scan == this)
				{
					scan = null;
					Cavway.state = Cavway.State.NoBluetooth;
				}
			}
		}
	}

	private class Connection : BluetoothGattCallback
	{
		private BluetoothGatt gatt;

		private BluetoothGattCharacteristic writer;

		private readonly Queue<byte[]> output = new Queue<byte[]>();

		/// <summary>Android wykonuje naraz tylko jedna operacje BLE, pozostale czekaja w kolejce.</summary>
		private bool busy = true;

		private bool discovering;

		private byte[] part = new byte[0];

		/// <summary>Charakterystyki, dla ktorych trzeba jeszcze wlaczyc powiadomienia (po kolei).</summary>
		private readonly Queue<BluetoothGattCharacteristic> pending = new Queue<BluetoothGattCharacteristic>();

		private long partTime;

		internal void Open(BluetoothDevice device)
		{
			gatt = device.ConnectGatt(Application.Context, false, this, BluetoothTransports.Le);
			handler.PostDelayed(delegate
			{
				if (Current && Cavway.state == Cavway.State.Connecting)
				{
					Fail(Cavway.State.Failed);
				}
			}, 25000);
		}

		private bool Current
		{
			get
			{
				lock (sync)
				{
					return connection == this;
				}
			}
		}

		internal void Close()
		{
			try
			{
				gatt?.Disconnect();
				gatt?.Close();
			}
			catch
			{
			}
		}

		private void Fail(Cavway.State state)
		{
			lock (sync)
			{
				if (connection != this)
				{
					return;
				}
				connection = null;
				Cavway.sender = null;
				Cavway.state = state;
			}
			Close();
		}

		public override void OnConnectionStateChange(BluetoothGatt g, [GeneratedEnum] GattStatus status, [GeneratedEnum] ProfileState newState)
		{
			if (!Current)
			{
				return;
			}
			if (newState == ProfileState.Connected)
			{
				// Pakiet ma 64 bajty, a domyslnie miesci sie tylko 20.
				if (!g.RequestMtu(247))
				{
					Discover(g);
				}
				else
				{
					handler.PostDelayed(delegate
					{
						if (Current)
						{
							Discover(g);
						}
					}, 2500);
				}
			}
			else if (newState == ProfileState.Disconnected)
			{
				Fail((Cavway.state == Cavway.State.Connected) ? Cavway.State.Lost : Cavway.State.Failed);
			}
		}

		public override void OnMtuChanged(BluetoothGatt g, int mtu, [GeneratedEnum] GattStatus status)
		{
			Discover(g);
		}

		private void Discover(BluetoothGatt g)
		{
			lock (sync)
			{
				if (discovering)
				{
					return;
				}
				discovering = true;
			}
			if (!g.DiscoverServices())
			{
				Fail(Cavway.State.Failed);
			}
		}

		public override void OnServicesDiscovered(BluetoothGatt g, [GeneratedEnum] GattStatus status)
		{
			// Przyrzad moze miec kilka uslug (BRIC: pomiary i sterowanie; SAP5 lub SAP6).
			foreach (string serviceId in Cavway.Services())
			{
				BluetoothGattService service = g.GetService(UUID.FromString(serviceId));
				if (service == null)
				{
					continue;
				}
				foreach (BluetoothGattCharacteristic c in service.Characteristics)
				{
					if (writer == null && Cavway.IsWriter(c.Uuid.ToString()))
					{
						writer = c;
					}
					else if ((c.Properties & (GattProperty.Notify | GattProperty.Indicate)) != 0 && c.GetDescriptor(NotifyId) != null)
					{
						pending.Enqueue(c);
					}
				}
				if (Cavway.model == Cavway.Model.Sap && pending.Count > 0)
				{
					break;
				}
			}
			if (pending.Count == 0 || (writer == null && Cavway.model != Cavway.Model.Bric))
			{
				Fail(Cavway.State.Failed);
				return;
			}
			lock (sync)
			{
				if (connection != this)
				{
					return;
				}
				Cavway.sender = Send;
			}
			EnableNext(g);
		}

		/// <summary>Wlacza powiadomienia nastepnej charakterystyki; false, gdy juz wszystkie.</summary>
		private bool EnableNext(BluetoothGatt g)
		{
			if (pending.Count == 0)
			{
				return false;
			}
			BluetoothGattCharacteristic reader = pending.Dequeue();
			BluetoothGattDescriptor descriptor = reader.GetDescriptor(NotifyId);
			byte[] enable = ((reader.Properties & GattProperty.Notify) != 0) ? new byte[2] { 1, 0 } : new byte[2] { 2, 0 };
			bool ok = g.SetCharacteristicNotification(reader, true);
			if (ok && OperatingSystem.IsAndroidVersionAtLeast(33))
			{
				ok = g.WriteDescriptor(descriptor, enable) == 0;
			}
			else if (ok)
			{
				descriptor.SetValue(enable);
				ok = g.WriteDescriptor(descriptor);
			}
			if (!ok)
			{
				Fail(Cavway.State.Failed);
			}
			return true;
		}

		public override void OnDescriptorWrite(BluetoothGatt g, BluetoothGattDescriptor descriptor, [GeneratedEnum] GattStatus status)
		{
			if (status != GattStatus.Success)
			{
				Fail((status == GattStatus.InsufficientAuthentication || status == GattStatus.InsufficientEncryption) ? Cavway.State.Denied : Cavway.State.Failed);
				return;
			}
			if (EnableNext(g))
			{
				return;
			}
			lock (sync)
			{
				if (connection != this)
				{
					return;
				}
				Cavway.state = Cavway.State.Connected;
				busy = false;
			}
			Next();
		}

		private void Send(byte[] data)
		{
			lock (sync)
			{
				output.Enqueue(data);
			}
			Next();
		}

		private void Next()
		{
			byte[] data;
			lock (sync)
			{
				if (busy || output.Count == 0 || connection != this)
				{
					return;
				}
				busy = true;
				data = output.Dequeue();
			}
			bool ok = false;
			try
			{
				if (writer == null)
				{
					Finished();
					return;
				}
				GattWriteType type = ((writer.Properties & GattProperty.Write) != 0) ? GattWriteType.Default : GattWriteType.NoResponse;
				if (OperatingSystem.IsAndroidVersionAtLeast(33))
				{
					ok = gatt.WriteCharacteristic(writer, data, (int)type) == 0;
				}
				else
				{
					writer.WriteType = type;
					writer.SetValue(data);
					ok = gatt.WriteCharacteristic(writer);
				}
			}
			catch
			{
			}
			if (!ok)
			{
				// Bez potwierdzenia przyrzad powtorzy pomiar.
				Finished();
			}
		}

		private void Finished()
		{
			lock (sync)
			{
				busy = false;
			}
			Next();
		}

		public override void OnCharacteristicWrite(BluetoothGatt g, BluetoothGattCharacteristic c, [GeneratedEnum] GattStatus status)
		{
			Finished();
		}

		// Do Androida 12.
		public override void OnCharacteristicChanged(BluetoothGatt g, BluetoothGattCharacteristic c)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(33))
			{
				Arrived(c.GetValue(), c.Uuid.ToString());
			}
		}

		// Od Androida 13.
		public override void OnCharacteristicChanged(BluetoothGatt g, BluetoothGattCharacteristic c, byte[] value)
		{
			Arrived(value, c.Uuid.ToString());
		}

		/// <summary>Sklada pakiet, gdyby przyszedl w kawalkach.</summary>
		private void Arrived(byte[] data, string source)
		{
			if (data == null || !Current)
			{
				return;
			}
			if (Cavway.model != Cavway.Model.Cavway)
			{
				// Pozostale przyrzady wysylaja krotkie pakiety w calosci.
				Cavway.Receive(data, source);
				return;
			}
			long now = SystemClock.ElapsedRealtime();
			if (now - partTime > 1000 || data.Length >= Cavway.PacketSize)
			{
				part = new byte[0];
			}
			partTime = now;
			byte[] all = new byte[part.Length + data.Length];
			part.CopyTo(all, 0);
			data.CopyTo(all, part.Length);
			part = all;
			if (all.Length >= Cavway.PacketSize)
			{
				part = new byte[0];
				Cavway.Receive(all);
			}
		}
	}
}
