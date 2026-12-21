// Replacement for the COM port: Link.cs (DistoX) talks over classic Bluetooth.
using System;

namespace System.IO.Ports
{
	public interface ISerialLink
	{
		bool IsOpen { get; }

		bool Connected { get; }

		int Available { get; }

		int Read(byte[] data, int start, int count);

		void Write(byte[] data, int start, int count);

		void Close();
	}

	public class SerialPort : IDisposable
	{
		/// <summary>Opens a connection to the device with the given name (without waiting for the result).</summary>
		public static Func<string, ISerialLink> Connector;

		private ISerialLink link;

		public string PortName { get; }

		public SerialPort(string name)
		{
			PortName = name;
		}

		public bool IsOpen => link != null && link.IsOpen;

		public bool DsrHolding => link != null && link.Connected;

		public int BytesToRead => (link != null) ? link.Available : 0;

		public void Open()
		{
			link = Connector?.Invoke(PortName);
		}

		public int Read(byte[] data, int start, int count)
		{
			return link.Read(data, start, count);
		}

		public void Write(byte[] data, int start, int count)
		{
			link.Write(data, start, count);
		}

		public void Close()
		{
			link?.Close();
			link = null;
		}

		public void Dispose()
		{
			Close();
		}
	}
}
