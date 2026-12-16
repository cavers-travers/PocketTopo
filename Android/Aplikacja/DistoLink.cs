using System;
using System.Collections.Generic;
using System.IO.Ports;
using System.Threading;
using Android.App;
using Android.Bluetooth;
using Android.Content;
using Java.Util;

namespace PocketTopo;

/// <summary>DistoX przez klasyczny Bluetooth. Przyrzad musi byc wczesniej sparowany w ustawieniach telefonu.</summary>
internal class DistoLink : ISerialLink
{
	private static readonly UUID SerialPortId = UUID.FromString("00001101-0000-1000-8000-00805f9b34fb");

	private readonly Queue<byte> input = new Queue<byte>();

	private volatile BluetoothSocket socket;

	private volatile bool open = true;

	private volatile bool connected;

	public bool IsOpen => open;

	public bool Connected => open && connected;

	public int Available
	{
		get
		{
			lock (input)
			{
				return input.Count;
			}
		}
	}

	/// <summary>Nazwy sparowanych przyrzadow w postaci "DistoX-1234 AA:BB:CC:DD:EE:FF".</summary>
	internal static List<string> Paired()
	{
		List<string> list = new List<string>();
		BluetoothManager manager = (BluetoothManager)Application.Context.GetSystemService(Context.BluetoothService);
		if (manager?.Adapter?.BondedDevices != null)
		{
			foreach (BluetoothDevice device in manager.Adapter.BondedDevices)
			{
				if (device.Name != null && device.Name.StartsWith("DistoX", StringComparison.OrdinalIgnoreCase))
				{
					list.Add(device.Name + " " + device.Address);
				}
			}
		}
		return list;
	}

	internal DistoLink(string name)
	{
		string address = name.Substring(name.LastIndexOf(' ') + 1);
		BluetoothManager manager = (BluetoothManager)Application.Context.GetSystemService(Context.BluetoothService);
		BluetoothDevice device = manager.Adapter.GetRemoteDevice(address);
		Thread thread = new Thread((ThreadStart)delegate
		{
			Run(device);
		});
		thread.IsBackground = true;
		thread.Start();
	}

	private void Run(BluetoothDevice device)
	{
		try
		{
			for (int i = 0; i < 2 && !connected && open; i++)
			{
				try
				{
					socket = (i == 0) ? device.CreateRfcommSocketToServiceRecord(SerialPortId) : device.CreateInsecureRfcommSocketToServiceRecord(SerialPortId);
					socket.Connect();
					connected = true;
				}
				catch (Java.IO.IOException)
				{
					socket?.Close();
				}
			}
			byte[] buffer = new byte[256];
			while (connected && open)
			{
				int num = socket.InputStream.Read(buffer, 0, buffer.Length);
				if (num <= 0)
				{
					break;
				}
				lock (input)
				{
					for (int i = 0; i < num; i++)
					{
						input.Enqueue(buffer[i]);
					}
				}
			}
		}
		catch
		{
		}
		Close();
	}

	public int Read(byte[] data, int start, int count)
	{
		lock (input)
		{
			int num = 0;
			while (num < count && input.Count > 0)
			{
				data[start + num++] = input.Dequeue();
			}
			return num;
		}
	}

	public void Write(byte[] data, int start, int count)
	{
		socket.OutputStream.Write(data, start, count);
	}

	public void Close()
	{
		open = false;
		connected = false;
		try
		{
			socket?.Close();
		}
		catch
		{
		}
	}
}
