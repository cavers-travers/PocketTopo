#if !POCKETPC
using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace PocketTopo;

/// <summary>
/// Polaczenie Bluetooth Low Energy z Cavway X1 (Windows 10 i 11).
/// Tej klasy wolno uzywac tylko przez klase Cavway: na Windows 7 typy WinRT nie istnieja.
/// Przyrzad jest wyszukiwany po nazwie "Cavway...", bez parowania w Windows.
/// </summary>
internal static class CavwayRadio
{
	private static readonly Guid ServiceId = new Guid("6e400001-b5a3-f393-e0a9-e50e24dcca9e");

	private static readonly Guid WriteId = new Guid("6e400002-b5a3-f393-e0a9-e50e24dcca9e");

	private static readonly Guid ReadId = new Guid("6e400003-b5a3-f393-e0a9-e50e24dcca9e");

	private static readonly object sync = new object();

	private static BluetoothLEAdvertisementWatcher watcher;

	private static BluetoothLEDevice device;

	private static GattDeviceService service;

	private static GattCharacteristic reader;

	private static GattCharacteristic writer;

	/// <summary>Numer proby polaczenia; zmiana uniewaznia watki poprzednich prob.</summary>
	private static int session;

	internal static void Start()
	{
		Stop();
		lock (sync)
		{
			watcher = new BluetoothLEAdvertisementWatcher();
			watcher.ScanningMode = BluetoothLEScanningMode.Active;
			watcher.Received += Found;
			watcher.Stopped += ScanStopped;
			watcher.Start();
		}
	}

	internal static void Stop()
	{
		BluetoothLEAdvertisementWatcher w;
		BluetoothLEDevice d;
		GattDeviceService s;
		GattCharacteristic r;
		lock (sync)
		{
			session++;
			w = watcher;
			d = device;
			s = service;
			r = reader;
			watcher = null;
			device = null;
			service = null;
			reader = null;
			writer = null;
			Cavway.sender = null;
		}
		StopWatcher(w);
		if (r != null)
		{
			r.ValueChanged -= Received;
		}
		if (d != null)
		{
			d.ConnectionStatusChanged -= ConnectionChanged;
		}
		s?.Dispose();
		d?.Dispose();
	}

	private static void StopWatcher(BluetoothLEAdvertisementWatcher w)
	{
		if (w == null)
		{
			return;
		}
		w.Received -= Found;
		w.Stopped -= ScanStopped;
		try
		{
			w.Stop();
		}
		catch
		{
		}
	}

	private static void ScanStopped(BluetoothLEAdvertisementWatcher w, BluetoothLEAdvertisementWatcherStoppedEventArgs args)
	{
		lock (sync)
		{
			if (w != watcher)
			{
				return;
			}
			watcher = null;
		}
		Cavway.state = Cavway.State.NoBluetooth;
	}

	private static void Found(BluetoothLEAdvertisementWatcher w, BluetoothLEAdvertisementReceivedEventArgs args)
	{
		string name = args.Advertisement.LocalName;
		if (name == null || !name.StartsWith("Cavway", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		int id;
		lock (sync)
		{
			if (w != watcher)
			{
				return;
			}
			watcher = null;
			id = session;
			Cavway.deviceName = name;
			Cavway.state = Cavway.State.Connecting;
		}
		StopWatcher(w);
		ulong address = args.BluetoothAddress;
		ThreadPool.QueueUserWorkItem(delegate
		{
			Connect(address, id);
		});
	}

	private static T Wait<T>(IAsyncOperation<T> op)
	{
		System.Threading.Tasks.Task<T> task = op.AsTask();
		if (!task.Wait(20000))
		{
			op.Cancel();
			throw new TimeoutException();
		}
		return task.Result;
	}

	private static void Check(GattCommunicationStatus status)
	{
		if (status == GattCommunicationStatus.AccessDenied)
		{
			throw new UnauthorizedAccessException();
		}
		if (status != GattCommunicationStatus.Success)
		{
			throw new InvalidOperationException(status.ToString());
		}
	}

	private static GattCharacteristic Characteristic(GattDeviceService s, Guid id)
	{
		GattCharacteristicsResult result = Wait(s.GetCharacteristicsForUuidAsync(id, BluetoothCacheMode.Uncached));
		Check(result.Status);
		if (result.Characteristics.Count == 0)
		{
			throw new InvalidOperationException();
		}
		return result.Characteristics[0];
	}

	private static void Connect(ulong address, int id)
	{
		BluetoothLEDevice d = null;
		GattDeviceService s = null;
		GattCharacteristic r = null;
		Cavway.State failure = Cavway.State.Failed;
		try
		{
			d = Wait(BluetoothLEDevice.FromBluetoothAddressAsync(address));
			if (d == null)
			{
				throw new InvalidOperationException();
			}
			GattDeviceServicesResult services = Wait(d.GetGattServicesForUuidAsync(ServiceId, BluetoothCacheMode.Uncached));
			Check(services.Status);
			if (services.Services.Count == 0)
			{
				throw new InvalidOperationException();
			}
			s = services.Services[0];
			GattCharacteristic wr = Characteristic(s, WriteId);
			r = Characteristic(s, ReadId);
			lock (sync)
			{
				if (id != session)
				{
					throw new OperationCanceledException();
				}
				device = d;
				service = s;
				reader = r;
				writer = wr;
				Cavway.sender = Write;
			}
			// Najpierw odbiornik, potem zgoda na wysylanie: przyrzad od razu oddaje zalegle pomiary.
			r.ValueChanged += Received;
			d.ConnectionStatusChanged += ConnectionChanged;
			Check(Wait(r.WriteClientCharacteristicConfigurationDescriptorAsync(GattClientCharacteristicConfigurationDescriptorValue.Notify)));
			lock (sync)
			{
				if (id == session)
				{
					Cavway.state = Cavway.State.Connected;
				}
			}
			return;
		}
		catch (Exception ex)
		{
			Exception inner = (ex is AggregateException) ? ex.GetBaseException() : ex;
			if (inner is UnauthorizedAccessException)
			{
				failure = Cavway.State.Denied;
			}
		}
		bool current;
		bool owned;
		lock (sync)
		{
			current = id == session;
			owned = device == d && d != null;
		}
		if (owned)
		{
			Stop();
		}
		else if (current || device != d)
		{
			s?.Dispose();
			d?.Dispose();
		}
		if (current)
		{
			Cavway.state = failure;
		}
	}

	private static void ConnectionChanged(BluetoothLEDevice d, object args)
	{
		if (d.ConnectionStatus != BluetoothConnectionStatus.Disconnected)
		{
			return;
		}
		lock (sync)
		{
			if (d != device || Cavway.state != Cavway.State.Connected)
			{
				return;
			}
			Cavway.state = Cavway.State.Lost;
		}
		ThreadPool.QueueUserWorkItem(delegate
		{
			lock (sync)
			{
				if (d != device)
				{
					return;
				}
			}
			Stop();
		});
	}

	private static void Received(GattCharacteristic c, GattValueChangedEventArgs args)
	{
		byte[] data = new byte[args.CharacteristicValue.Length];
		DataReader.FromBuffer(args.CharacteristicValue).ReadBytes(data);
		Cavway.Receive(data);
	}

	private static void Write(byte[] data)
	{
		GattCharacteristic c = writer;
		if (c == null)
		{
			return;
		}
		try
		{
			bool response = (c.CharacteristicProperties & GattCharacteristicProperties.Write) != 0;
			// Nie czekamy: gdy potwierdzenie nie dotrze, przyrzad powtorzy pomiar.
			IAsyncOperation<GattCommunicationStatus> op = c.WriteValueAsync(data.AsBuffer(), response ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse);
			op.AsTask().ContinueWith(t => t.Exception);
		}
		catch
		{
		}
	}
}
#endif
