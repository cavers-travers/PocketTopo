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
/// Bluetooth Low Energy connection to the Cavway X1 (Windows 10 and 11).
/// This class may be used only through the Cavway class: WinRT types do not exist on Windows 7.
/// The instrument is found by the name "Cavway...", without pairing in Windows.
/// </summary>
internal static class CavwayRadio
{

	private static readonly object sync = new object();

	private static BluetoothLEAdvertisementWatcher watcher;

	private static BluetoothLEDevice device;

	private static GattDeviceService service;

	private static System.Collections.Generic.List<GattCharacteristic> readers = new System.Collections.Generic.List<GattCharacteristic>();

	private static System.Collections.Generic.List<GattDeviceService> services = new System.Collections.Generic.List<GattDeviceService>();

	private static GattCharacteristic writer;

	/// <summary>Connection attempt number; a change invalidates the threads of previous attempts.</summary>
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
		GattCharacteristic[] r;
		GattDeviceService[] s;
		lock (sync)
		{
			session++;
			w = watcher;
			d = device;
			r = readers.ToArray();
			s = services.ToArray();
			watcher = null;
			device = null;
			readers.Clear();
			services.Clear();
			writer = null;
			Cavway.sender = null;
		}
		StopWatcher(w);
		foreach (GattCharacteristic c in r)
		{
			c.ValueChanged -= Received;
		}
		if (d != null)
		{
			d.ConnectionStatusChanged -= ConnectionChanged;
		}
		foreach (GattDeviceService one in s)
		{
			one.Dispose();
		}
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
		if (!Cavway.Matches(name))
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

	private static void Connect(ulong address, int id)
	{
		BluetoothLEDevice d = null;
		System.Collections.Generic.List<GattDeviceService> found = new System.Collections.Generic.List<GattDeviceService>();
		System.Collections.Generic.List<GattCharacteristic> notify = new System.Collections.Generic.List<GattCharacteristic>();
		GattCharacteristic wr = null;
		Cavway.State failure = Cavway.State.Failed;
		try
		{
			d = Wait(BluetoothLEDevice.FromBluetoothAddressAsync(address));
			if (d == null)
			{
				throw new InvalidOperationException();
			}
			// An instrument may have several services (BRIC: measurement and control; SAP5 or SAP6).
			foreach (string serviceId in Cavway.Services())
			{
				GattDeviceServicesResult result = Wait(d.GetGattServicesForUuidAsync(new Guid(serviceId), BluetoothCacheMode.Uncached));
				Check(result.Status);
				if (result.Services.Count == 0)
				{
					continue;
				}
				GattDeviceService s = result.Services[0];
				found.Add(s);
				GattCharacteristicsResult chars = Wait(s.GetCharacteristicsAsync(BluetoothCacheMode.Uncached));
				Check(chars.Status);
				foreach (GattCharacteristic c in chars.Characteristics)
				{
					if (wr == null && Cavway.IsWriter(c.Uuid.ToString()))
					{
						wr = c;
					}
					else if ((c.CharacteristicProperties & (GattCharacteristicProperties.Notify | GattCharacteristicProperties.Indicate)) != 0)
					{
						notify.Add(c);
					}
				}
				if (Cavway.model == Cavway.Model.Sap && notify.Count > 0)
				{
					break;
				}
			}
			if (notify.Count == 0 || (wr == null && Cavway.model != Cavway.Model.Bric))
			{
				throw new InvalidOperationException();
			}
			lock (sync)
			{
				if (id != session)
				{
					throw new OperationCanceledException();
				}
				device = d;
				services.AddRange(found);
				readers.AddRange(notify);
				writer = wr;
				Cavway.sender = Write;
			}
			// Receiver first, then permission to send: the instrument immediately delivers pending shots.
			d.ConnectionStatusChanged += ConnectionChanged;
			foreach (GattCharacteristic r in notify)
			{
				r.ValueChanged += Received;
				bool indicate = (r.CharacteristicProperties & GattCharacteristicProperties.Notify) == 0;
				Check(Wait(r.WriteClientCharacteristicConfigurationDescriptorAsync(indicate ? GattClientCharacteristicConfigurationDescriptorValue.Indicate : GattClientCharacteristicConfigurationDescriptorValue.Notify)));
			}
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
			foreach (GattDeviceService s in found)
			{
				s.Dispose();
			}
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
		Cavway.Receive(data, c.Uuid.ToString());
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
			// We do not wait: if the acknowledgement does not arrive, the instrument repeats the shot.
			IAsyncOperation<GattCommunicationStatus> op = c.WriteValueAsync(data.AsBuffer(), response ? GattWriteOption.WriteWithResponse : GattWriteOption.WriteWithoutResponse);
			op.AsTask().ContinueWith(t => t.Exception);
		}
		catch
		{
		}
	}
}
#endif
