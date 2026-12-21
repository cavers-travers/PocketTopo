using System;
using System.IO;
using System.Windows.Forms;

namespace PocketTopo;

internal class DataSet
{
	private const string backDir = "backup";

	internal Survey survey;

	internal Mapping mapMap;

	internal Drawing outline;

	internal Drawing sideview;

	private static int dirty;

	private static int timeout;

	private static string back = "~back1.top";

	private static string back2 = "~back2.top";

	private static string hiddenBack = Path.Combine("backup", back);

	private static string hiddenBack2 = Path.Combine("backup", back2);

	/// <summary>"PIN1" - tag of the sketch pins after the end of the data read by PocketTopo 1.372.</summary>
	private const int PinMark = 0x314E4950;

	/// <summary>
	/// "EXT1" - extension with sketch text labels, markers and photos. It is at the very end of the file,
	/// surrounded by a tag and the length on both sides, so it is found from the end of the file.
	/// </summary>
	private const int ExtraMark = 0x31545845;

	internal static bool Dirty => dirty > 0;

	internal DataSet(Survey survey, Mapping mapMap, Drawing outline, Drawing sideview)
	{
		this.survey = survey;
		this.mapMap = mapMap;
		this.outline = outline;
		this.sideview = sideview;
	}

	internal static void Reset()
	{
		dirty = 0;
		timeout = 0;
		if (File.Exists(back))
		{
			try
			{
				if (!Directory.Exists("backup"))
				{
					Directory.CreateDirectory("backup");
				}
				if (File.Exists(hiddenBack))
				{
					File.Delete(hiddenBack);
				}
				File.Move(back, hiddenBack);
			}
			catch
			{
			}
		}
		if (!File.Exists(back2))
		{
			return;
		}
		try
		{
			if (!Directory.Exists("backup"))
			{
				Directory.CreateDirectory("backup");
			}
			if (File.Exists(hiddenBack2))
			{
				File.Delete(hiddenBack2);
			}
			File.Move(back2, hiddenBack2);
		}
		catch
		{
		}
	}

	internal static void MakeDirty()
	{
		dirty = 7;
	}

	internal static string ActualDirectory()
	{
		if (Config.actualFile == "")
		{
			return "";
		}
		return Path.GetDirectoryName(Config.actualFile);
	}

	internal void Write(string name)
	{
		// Everything in memory first: an error on the way must not destroy the existing file.
		using MemoryStream output = new MemoryStream();
		using BinaryWriter binaryWriter = new BinaryWriter(output);
		binaryWriter.Write((byte)84);
		binaryWriter.Write((byte)111);
		binaryWriter.Write((byte)112);
		binaryWriter.Write((byte)3);
		FileWriter w = new FileWriter(binaryWriter);
		outline.Sync();
		sideview.Sync();
		survey.Write(w);
		mapMap.Write(w);
		outline.Write(w);
		sideview.Write(w);
		binaryWriter.Write(0);
		if (outline.HasPins() || sideview.HasPins())
		{
			binaryWriter.Write(PinMark);
			outline.WritePins(w, survey.dataBoundary);
			sideview.WritePins(w, survey.dataBoundary);
		}
		byte[] extra = WriteExtras();
		if (extra != null)
		{
			binaryWriter.Write(ExtraMark);
			binaryWriter.Write(extra.Length);
			binaryWriter.Write(extra);
			binaryWriter.Write(extra.Length);
			binaryWriter.Write(ExtraMark);
		}
		binaryWriter.Flush();
		using FileStream file = File.Open(name, FileMode.Create);
		file.Write(output.GetBuffer(), 0, (int)output.Length);
	}

	/// <summary>Extension, or null when there is nothing to save (the file then looks exactly as before).</summary>
	private byte[] WriteExtras()
	{
		System.Collections.Generic.List<TextLabel> labels = outline.Labels();
		System.Collections.Generic.List<TextLabel> labels2 = sideview.Labels();
		if (labels.Count == 0 && labels2.Count == 0 && survey.notes.list.Count == 0)
		{
			return null;
		}
		using MemoryStream stream = new MemoryStream();
		using BinaryWriter w = new BinaryWriter(stream);
		w.Write(1);
		foreach (System.Collections.Generic.List<TextLabel> list in new System.Collections.Generic.List<TextLabel>[2] { labels, labels2 })
		{
			w.Write(list.Count);
			foreach (TextLabel label in list)
			{
				label.WriteExtra(w);
			}
		}
		survey.notes.Write(w);
		w.Flush();
		return stream.ToArray();
	}

	private void ReadExtras(Stream stream)
	{
		try
		{
			if (stream.Length < 16)
			{
				return;
			}
			BinaryReader r = new BinaryReader(stream);
			stream.Seek(-8, SeekOrigin.End);
			int length = r.ReadInt32();
			if (r.ReadInt32() != ExtraMark || length < 4 || length > stream.Length - 16)
			{
				return;
			}
			stream.Seek(-16 - length, SeekOrigin.End);
			if (r.ReadInt32() != ExtraMark || r.ReadInt32() != length)
			{
				return;
			}
			r.ReadInt32();
			Drawing[] lists = new Drawing[2] { outline, sideview };
			foreach (Drawing list in lists)
			{
				int count = r.ReadInt32();
				if (count < 0 || count > 100000)
				{
					return;
				}
				for (int i = 0; i < count; i++)
				{
					list.AddLoaded(TextLabel.ReadExtra(r));
				}
			}
			survey.notes.Read(r, stream.Length - 8);
		}
		catch
		{
		}
	}

	/// <summary>A file from another program version has no pins; the sketch then pins itself to the nearest legs.</summary>
	private void ReadPins(FileReader r)
	{
		try
		{
			Stream stream = r.r.BaseStream;
			if (stream.Length - stream.Position < 8 || r.r.ReadInt32() != 0 || r.r.ReadInt32() != PinMark)
			{
				return;
			}
			SketchPin[] pins = outline.ReadPins(r, survey);
			SketchPin[] pins2 = sideview.ReadPins(r, survey);
			outline.SetPins(pins);
			sideview.SetPins(pins2);
		}
		catch
		{
		}
	}

	internal bool Read(string name, bool template)
	{
		bool result = false;
		try
		{
			using FileStream input = File.OpenRead(name);
			using BinaryReader binaryReader = new BinaryReader(input);
			int num = binaryReader.ReadInt32();
			int num2 = num >> 24;
			FileReader r = new FileReader(binaryReader, num2);
			if ((num & 0xFFFFFF) == 7368532 && num2 <= 3)
			{
				survey.Read(r, template);
				if (!template)
				{
					if (num2 >= 3)
					{
						mapMap.Read(r);
					}
					else
					{
						mapMap.Reset();
					}
					outline.Read(r);
					sideview.Read(r);
				}
				result = true;
				if (!template)
				{
					ReadPins(r);
					ReadExtras(binaryReader.BaseStream);
					// Before the user changes the data, we must remember how the sketch lay.
					outline.Sync();
					sideview.Sync();
				}
			}
			binaryReader.Close();
		}
		catch
		{
		}
		return result;
	}

	internal bool Load(string name)
	{
		Cursor.Current = Cursors.WaitCursor;
		survey.Reset();
		Trip.Reset();
		string[] array = null;
		try
		{
			array = Directory.GetFiles(ActualDirectory(), "*.top");
		}
		catch
		{
		}
		if (array != null)
		{
			Array.Sort(array);
			for (int i = 0; i < array.Length; i++)
			{
				if (Path.GetFileName(array[i]) != Path.GetFileName(Config.actualFile))
				{
					Read(array[i], template: true);
				}
			}
		}
		survey.SetBoundary();
		bool result = true;
		if (name != "")
		{
			result = Read(name, template: false);
		}
		Cursor.Current = null;
		return result;
	}

	/// <summary>Saves a backup without waiting for the timer (Android may close a background program at any time).</summary>
	internal void BackupNow()
	{
		if (dirty > 1)
		{
			Write(back);
		}
	}

	internal void CheckBackup()
	{
		if (dirty <= 1)
		{
			return;
		}
		timeout++;
		if (timeout == 30 && (dirty & 2) != 0)
		{
			try
			{
				Write(back);
			}
			catch
			{
			}
			dirty -= 2;
		}
		if (timeout != 60)
		{
			return;
		}
		if ((dirty & 4) != 0)
		{
			if (Directory.Exists("\\Storage Card"))
			{
				try
				{
					Write(Path.Combine("\\Storage Card", back));
				}
				catch
				{
				}
			}
			else if (Directory.Exists("\\SD-Karte"))
			{
				try
				{
					Write(Path.Combine("\\SD-Karte", back));
				}
				catch
				{
				}
			}
			dirty -= 4;
		}
		string text = back;
		back = back2;
		back2 = text;
		timeout = 0;
	}

	internal void LoadBackup()
	{
		Load(Config.actualFile);
		if (!File.Exists(back) || (File.Exists(back2) && File.GetLastWriteTime(back2) > File.GetLastWriteTime(back)))
		{
			string text = back;
			back = back2;
			back2 = text;
		}
		if (File.Exists(back))
		{
			if (!Load(back) && File.Exists(back2))
			{
				Load(back2);
			}
			dirty = 1;
			timeout = 0;
		}
	}
}
