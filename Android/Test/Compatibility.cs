using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Reads every .top file in the folder, saves it again and exports it. Run on both
/// program versions it gives folders that should be identical.
/// Usage: Compatibility copies_folder results_folder
/// </summary>
internal static class Compatibility
{
	private static void Field(Type t, string name, object value)
	{
		t.GetField(name, BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, value);
	}

	private static int Main(string[] args)
	{
#if !NETFRAMEWORK
		if (args[0] == "core")
		{
			return CoreTest.Run(args[1], args[2]);
		}
#endif
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		// Without Config.Open and without saving: the test does not touch the user's registry.
		Field(typeof(Config), "metric", true);
		Field(typeof(Config), "smart", true);
		Field(typeof(Config), "actual", "");
		Field(typeof(Config), "tComment", "");
		Field(typeof(Config), "port", "");
		// Comparison with old results requires the old loop closure method.
		Field(typeof(Config), "loop", LoopSolver.Classic);
		if (args[0] == "loops")
		{
			return LoopTest.Run(args[1], args[2]);
		}
		int same = 0, mapOnly = 0, other = 0, bad = 0, old = 0;
		foreach (string file in Directory.GetFiles(args[0], "*.top"))
		{
			string name = Path.GetFileNameWithoutExtension(file);
			Trip.Reset();
			EventHandler none = delegate { };
			Survey survey = new Survey(new BindingSource(), new BindingSource(), none);
			Control control = new Control();
			control.Width = 400;
			control.Height = 600;
			Mapping map = new Mapping(control), m1 = new Mapping(control), m2 = new Mapping(control);
			Drawing outline = new Drawing(m1, false), side = new Drawing(m2, true);
			outline.UndoChanged += none;
			side.UndoChanged += none;
			XSection.survey = survey;
			DataSet data = new DataSet(survey, map, outline, side);
			bool ok = data.Read(file, false);
			string target = Path.Combine(args[1], name);
			if (!ok)
			{
				bad++;
				File.WriteAllText(target + ".error", "");
				continue;
			}
			data.Write(target + ".top");
			byte[] a = File.ReadAllBytes(file), b = File.ReadAllBytes(target + ".top");
			if (a[3] < 3)
			{
				old++;
			}
			else if (Equal(a, b))
			{
				same++;
			}
			else if (a.Length == b.Length)
			{
				mapOnly++;
			}
			else
			{
				other++;
				Console.WriteLine("different length: " + name + " " + a.Length + " -> " + b.Length);
			}
			Exporter.WriteText(target + ".txt", survey);
			survey.CloseLoops(true, false);
			Therion.WriteExport(target + ".th.txt", survey, outline, side);
			const DXFWriter.Options o = DXFWriter.Options.ENS | DXFWriter.Options.SEPS | DXFWriter.Options.ENX | DXFWriter.Options.SEPX | DXFWriter.Options.ENL | DXFWriter.Options.SEPC;
			DXFWriter.WriteDXF(target + ".plan.dxf", survey, outline, 500, o);
			DXFWriter.WriteDXF(target + ".bok.dxf", survey, side, 500, o | DXFWriter.Options.SIDE);
			ThreeD.WriteDXF(target + ".3d.dxf", survey, false);
		}
		Console.WriteLine("identical " + same + ", same length " + mapOnly + ", other " + other + ", older format " + old + ", unreadable " + bad);
		return 0;
	}

	private static bool Equal(byte[] a, byte[] b)
	{
		if (a.Length != b.Length)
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
}
