using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>Loop closure and pinned sketches on real files (copies). Arguments: loops folder work_folder</summary>
internal static class LoopTest
{
	private static int bad;

	private static Survey survey;

	private static BindingSource database;

	private static Drawing outline, side;

	private static DataSet data;

	private static void Check(string name, bool ok)
	{
		if (!ok)
		{
			bad++;
			Console.WriteLine("FAIL " + name);
		}
	}

	private static bool Open(string file)
	{
		Trip.Reset();
		EventHandler none = delegate { };
		database = new BindingSource();
		survey = new Survey(database, new BindingSource(), none);
		Control control = new Control();
		control.Width = 400;
		control.Height = 600;
		Mapping map = new Mapping(control);
		outline = new Drawing(new Mapping(control), false);
		side = new Drawing(new Mapping(control), true);
		outline.UndoChanged += none;
		side.UndoChanged += none;
		XSection.survey = survey;
		data = new DataSet(survey, map, outline, side);
		return data.Read(file, false);
	}

	private static List<Point> Stations()
	{
		survey.Update();
		List<Point> list = new List<Point>();
		foreach (Station s in database)
		{
			list.Add(new Point(s.x, s.y));
		}
		return list;
	}

	private static List<Point> Sketch(Drawing d)
	{
		d.Sync();
		List<Point> list = new List<Point>();
		foreach (Element e in d.Visible())
		{
			if (e is Polygon p)
			{
				list.AddRange(p.Points);
			}
		}
		return list;
	}

	private static double Shift(List<Point> a, List<Point> b)
	{
		double max = 0;
		for (int i = 0; i < a.Count; i++)
		{
			max = Math.Max(max, Math.Sqrt(Math.Pow((double)a[i].X - b[i].X, 2) + Math.Pow((double)a[i].Y - b[i].Y, 2)));
		}
		return max;
	}

	private static string M(double mm) => (mm / 1000.0).ToString("f2", CultureInfo.InvariantCulture);

	internal static int Run(string folder, string work)
	{
		Directory.CreateDirectory(work);
		Console.WriteLine("file     loops  max.error  %     rest   | twist    length   points  sketch | old: length points sketch | ms");
		foreach (string file in Directory.GetFiles(folder, "*.top"))
		{
			string name = Path.GetFileNameWithoutExtension(file);
			if (!Open(file))
			{
				continue;
			}
			List<Loop> loops = survey.GetLoops(false);
			if (loops.Count == 0)
			{
				continue;
			}
			List<Point> st0 = Stations(), sk0 = Sketch(outline), si0 = Sketch(side);
			double worst = 0, percent = 0;
			foreach (Loop loop in loops)
			{
				worst = Math.Max(worst, loop.Misclosure);
				percent = Math.Max(percent, 100.0 * loop.Misclosure / loop.Length);
			}
			LoopSolver solver = new LoopSolver(loops, null);
			var watch = System.Diagnostics.Stopwatch.StartNew();
			solver.Solve();
			long ms = watch.ElapsedMilliseconds;
			LoopSolver.Leg leg = solver.LargestTwist();

			Config_(LoopSolver.Twist);
			survey.CloseLoops(true, false);
			List<Point> st1 = Stations(), sk1 = Sketch(outline);
			double left = 0;
			foreach (Loop loop in survey.GetLoops(false))
			{
				left = Math.Max(left, Math.Sqrt(Left(loop)));
			}
			Check(name + " left " + left + " mm", left < 12);
			survey.CloseLoops(false, false);
			Check(name + " stations return", Shift(st0, Stations()) == 0);
			Check(name + " sketch returns", Shift(sk0, Sketch(outline)) == 0 && Shift(si0, Sketch(side)) == 0);

			Config_(LoopSolver.Classic);
			survey.CloseLoops(true, false);
			double stretch = 0;
			HashSet<Station> inLoop = new HashSet<Station>();
			foreach (Loop loop in survey.GetLoops(false))
			{
				loop.Legs().ForEach(item => inLoop.Add(item.Key));
			}
			foreach (Station s in database)
			{
				if (inLoop.Contains(s))
				{
					double x = s.dx + (double)(s.ex >> 30), y = s.dy - (double)(s.ey >> 30), h = s.dh - (double)(s.eh >> 30);
					stretch = Math.Max(stretch, Math.Abs(Math.Sqrt(x * x + y * y + h * h) - s.dist));
				}
			}
			List<Point> st2 = Stations(), sk2 = Sketch(outline);
			Console.WriteLine(name + loops.Count.ToString().PadLeft(6) + M(worst).PadLeft(10) + percent.ToString("f1", CultureInfo.InvariantCulture).PadLeft(7) + M(solver.Residual).PadLeft(8) + " |" + ((leg == null) ? "-" : leg.TwistDegrees.ToString("f1", CultureInfo.InvariantCulture)).PadLeft(7) + M(solver.LargestStretch()).PadLeft(9) + M(Shift(st0, st1)).PadLeft(8) + M(Shift(sk0, sk1)).PadLeft(8) + " |" + M(stretch).PadLeft(14) + M(Shift(st0, st2)).PadLeft(8) + M(Shift(sk0, sk2)).PadLeft(8) + " |" + ms);

			// Saving with an adjusted loop and reading again: the sketch must return to the same place.
			string copy = Path.Combine(work, name + ".top");
			data.Write(copy);
			bool pins = outline.HasPins() || side.HasPins();
			long more = new FileInfo(copy).Length - new FileInfo(file).Length;
			Check(name + " file tail " + more, pins ? more > 0 : more == 0);
			survey.CloseLoops(false, false);
			List<Point> raw = Sketch(outline);
			Check(name + " after saving and undo", Shift(raw, sk0) == 0);
			Check(name + " read", Open(copy));
			double d = Shift(sk0, Sketch(outline));
			Check(name + " after reading " + M(d), d < 3);
			string copy2 = copy + "2";
			data.Write(copy2);
			Check(name + " second read", Open(copy2) && Shift(sk0, Sketch(outline)) < 3);
			data.Write(copy);
			Check(name + " third save identical", Convert.ToBase64String(File.ReadAllBytes(copy)) == Convert.ToBase64String(File.ReadAllBytes(copy2)));
		}
		Disturb(Path.Combine(folder, "p104.top"));
		Disturb(Path.Combine(folder, "p019.top"));
		Disturb(Path.Combine(folder, "p110.top"));
		Console.WriteLine("Errors: " + bad);
		return bad;
	}

	/// <summary>Spoils the azimuth of legs in good loops one by one and checks whether the program finds the culprit.</summary>
	private static void Disturb(string file)
	{
		if (!File.Exists(file) || !Open(file))
		{
			return;
		}
		List<Loop> loops = survey.GetLoops(false);
		List<Point> good = Stations();
		List<double> ratios = loops.ConvertAll(LoopSolver.Ratio);
		ratios.Sort();
		Console.WriteLine("loop ratings without spoiling: " + string.Join(" ", ratios.ConvertAll(r => r.ToString("f1", CultureInfo.InvariantCulture))));
		HashSet<Station> inLoop = new HashSet<Station>();
		loops.ForEach(loop => loop.Legs().ForEach(item => inLoop.Add(item.Key)));
		int top = 0, count = 0, first = 0, three = 0, number = 0;
		double before = 0, twist = 0, classic = 0, known = 0;
		foreach (Station s in inLoop)
		{
			if (number++ % Math.Max(1, inLoop.Count / 25) != 0 || s.dist * Math.Cos(Math.Atan2(s.dh, Math.Sqrt((double)s.dx * s.dx + (double)s.dy * s.dy))) < 1500)
			{
				continue;
			}
			string old = s.Azimuth;
			double az = double.Parse(old, CultureInfo.CurrentCulture) + 15.0;
			survey.Change(database, s.idx, 3, (az % 360.0).ToString("f1", CultureInfo.CurrentCulture));
			loops = survey.GetLoops(false);
			Loop worst = null;
			Loop any = null;
			double max = 0;
			double ratio = 0;
			foreach (Loop loop in loops)
			{
				double r = LoopSolver.Ratio(loop);
				if (r > max)
				{
					max = r;
					any = loop;
				}
				if (r > ratio && loop.Legs().Exists(item => item.Key == s))
				{
					ratio = r;
					worst = loop;
				}
			}
			survey.disturbed.Clear();
			List<LoopSolver.Suspect> list = LoopSolver.FindSuspects(worst, loops, survey.disturbed);
			int place = list.FindIndex(q => q.station == s);
			count++;
			top += (any == worst) ? 1 : 0;
			first += (place == 0) ? 1 : 0;
			three += (place >= 0 && place < 3) ? 1 : 0;
			before += Shift(good, Stations());
			Config_(LoopSolver.Classic);
			survey.CloseLoops(true, false);
			classic += Shift(good, Stations());
			Config_(LoopSolver.Twist);
			survey.CloseLoops(true, false);
			twist += Shift(good, Stations());
			survey.disturbed.Add(s);
			Config_(LoopSolver.Disturbed);
			survey.CloseLoops(true, false);
			known += Shift(good, Stations());
			survey.disturbed.Clear();
			survey.CloseLoops(false, false);
			survey.Change(database, s.idx, 3, old);
		}
		Console.WriteLine(Path.GetFileName(file) + ": azimuth +15 deg., trials " + count + ", found " + first + ", in top three " + three + ", its loop worst " + top + "; largest station error [m]: unadjusted " + M(before / count) + ", old " + M(classic / count) + ", twisting " + M(twist / count) + ", marked " + M(known / count));
	}

	private static double Left(Loop loop)
	{
		double[] sum = loop.FixedPart();
		foreach (KeyValuePair<Station, int> item in loop.Legs())
		{
			Station s = item.Key;
			sum[0] += item.Value * (s.dx + (double)(s.ex >> 30));
			sum[1] += item.Value * (s.dy - (double)(s.ey >> 30));
			sum[2] += item.Value * (s.dh - (double)(s.eh >> 30));
		}
		return sum[0] * sum[0] + sum[1] * sum[1] + sum[2] * sum[2];
	}

	private static void Config_(int method)
	{
		typeof(Config).GetField("loop", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, method);
	}
}
