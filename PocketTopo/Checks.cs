using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Finds shots that disagree with other shots of the same leg (repeated or backsights).
/// The limits are the same as when combining three shots into a leg: Config.DistLimit and Config.tolAngle.
/// </summary>
internal static class Checks
{
	[Flags]
	internal enum Wrong
	{
		None = 0,
		Dist = 1,
		Azimuth = 2,
		Incl = 4
	}

	/// <summary>Further repeats no longer matter, and the table must draw quickly.</summary>
	private const int MaxGroup = 20;

	private static bool SameLeg(Station a, Station b)
	{
		return (a.from == b.from && a.to == b.to) || (a.from == b.to && a.to == b.from);
	}

	private static bool Usable(Station s)
	{
		return s.from != ID.UNDEF && s.to != ID.UNDEF && s.dist > 0;
	}

	private static Wrong Compare(Station a, Station b)
	{
		bool back = a.from != b.from;
		double az = ((Angle)((short)(a.azimuth - b.azimuth + (back ? 32768 : 0)))).ToRad();
		double incl1 = ((Angle)a.incl).ToRad();
		double incl2 = ((Angle)b.incl).ToRad() * (back ? (-1.0) : 1.0);
		// For steep shots the azimuth means less and less.
		double h = 2.0 * Math.Sin(az / 2.0) * Math.Sqrt(Math.Max(0.0, Math.Cos(incl1) * Math.Cos(incl2)));
		double v = 2.0 * Math.Sin((incl1 - incl2) / 2.0);
		double limit = Config.AngleChord / 1000.0;
		Wrong wrong = Wrong.None;
		if (Math.Abs(a.dist - b.dist) > Config.DistLimit(Math.Max(a.dist, b.dist)))
		{
			wrong |= Wrong.Dist;
		}
		if (h * h + v * v > limit * limit)
		{
			if (Math.Abs(h) >= Math.Abs(v) / 2.0)
			{
				wrong |= Wrong.Azimuth;
			}
			if (Math.Abs(v) >= Math.Abs(h) / 2.0)
			{
				wrong |= Wrong.Incl;
			}
		}
		return wrong;
	}

	/// <summary>Which values in a table row disagree with the other shots of this leg.</summary>
	internal static Wrong Get(BindingSource data, int row)
	{
		if (!Config.warnings || row < 0 || row >= data.Count)
		{
			return Wrong.None;
		}
		Station station = data[row] as Station;
		if (station == null || station is Reference || !Usable(station))
		{
			return Wrong.None;
		}
		List<Station> group = new List<Station>();
		int first = row;
		while (first > 0 && row - first < MaxGroup && SameLeg((Station)data[first - 1], station))
		{
			first--;
		}
		for (int i = first; i < data.Count && i <= row + MaxGroup && SameLeg((Station)data[i], station); i++)
		{
			if (Usable((Station)data[i]))
			{
				group.Add((Station)data[i]);
			}
		}
		int count = group.Count;
		if (count < 2)
		{
			return Wrong.None;
		}
		// The wrong shot is the one that agrees with fewer of the others. When it is unclear which - all of them.
		int[] good = new int[count];
		int best = 0;
		int worst = count;
		for (int i = 0; i < count; i++)
		{
			for (int j = 0; j < count; j++)
			{
				if (i != j && Compare(group[i], group[j]) == Wrong.None)
				{
					good[i]++;
				}
			}
			best = Math.Max(best, good[i]);
			worst = Math.Min(worst, good[i]);
		}
		int own = group.IndexOf(station);
		if (good[own] == count - 1 || (good[own] == best && best != worst))
		{
			return Wrong.None;
		}
		Wrong wrong = Wrong.None;
		for (int i = 0; i < count; i++)
		{
			if (i != own && (good[i] == best || best == worst))
			{
				wrong |= Compare(station, group[i]);
			}
		}
		return wrong;
	}

	/// <summary>Next suspicious row after the given one (wraps from the end to the start), or -1.</summary>
	internal static int Next(BindingSource data, int row)
	{
		for (int i = 1; i <= data.Count; i++)
		{
			int num = (Math.Max(row, -1) + i) % data.Count;
			if (Get(data, num) != Wrong.None)
			{
				return num;
			}
		}
		return -1;
	}
}
