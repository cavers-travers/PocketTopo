using System;
using System.Collections.Generic;
using System.Drawing;

namespace PocketTopo;

/// <summary>
/// Converts the plan to the position without declination (magnetic north) for export.
/// Changes nothing in the data. Stations with known coordinates stay in place, and each leg
/// is rotated by the declination of its trip. The sketch is rotated together with the nearest legs.
/// </summary>
internal class NoDeclination
{
	private struct Pos
	{
		internal double x;

		internal double y;
	}

	/// <summary>Sketch transformation around one survey station.</summary>
	private struct Anchor
	{
		internal double x;

		internal double y;

		internal double dx;

		internal double dy;

		internal double sin;

		internal double cos;
	}

	private readonly Dictionary<Station, Pos> positions = new Dictionary<Station, Pos>();

	private readonly Anchor[] anchors;

	internal NoDeclination(Survey survey)
	{
		List<Anchor> list = new List<Anchor>();
		bool same = true;
		foreach (Station s in survey.GetStations(inclTemplate: false))
		{
			// The reference point belongs to no trip, so it does not tell how much to rotate the sketch.
			if (s is Reference || s.start == null)
			{
				continue;
			}
			Anchor a = default(Anchor);
			GetRotation(s, out a.sin, out a.cos);
			Pos p = GetPos(s);
			a.x = s.x;
			a.y = s.y;
			a.dx = p.x - (s.x * a.cos + s.y * a.sin);
			a.dy = p.y - (s.y * a.cos - s.x * a.sin);
			if (list.Count > 0)
			{
				Anchor b = list[0];
				same &= a.sin == b.sin && a.cos == b.cos && Math.Abs(a.dx - b.dx) < 0.1 && Math.Abs(a.dy - b.dy) < 0.1;
			}
			list.Add(a);
		}
		// One declination in the whole survey: one exact rotation is enough.
		if (same && list.Count > 1)
		{
			list.RemoveRange(1, list.Count - 1);
		}
		anchors = list.ToArray();
	}

	private static void GetRotation(Station s, out double sin, out double cos)
	{
		double angle = Trip.DeclCorrByIndex(s.trip).ToRad();
		sin = Math.Sin(angle);
		cos = Math.Cos(angle);
	}

	private Pos GetPos(Station s)
	{
		Pos p;
		Stack<Station> path = new Stack<Station>();
		while (!positions.TryGetValue(s, out p))
		{
			if (s.start == null)
			{
				p.x = s.x;
				p.y = s.y;
				positions[s] = p;
				break;
			}
			path.Push(s);
			s = s.start;
		}
		while (path.Count > 0)
		{
			s = path.Pop();
			GetRotation(s, out var sin, out var cos);
			double dx = (double)s.x - s.start.x;
			double dy = (double)s.y - s.start.y;
			p.x += dx * cos + dy * sin;
			p.y += dy * cos - dx * sin;
			positions[s] = p;
		}
		return p;
	}

	/// <summary>Position of a survey station or of a splay end.</summary>
	internal Point GetStation(Station s)
	{
		Pos p = GetPos(s);
		return new Point((int)Math.Round(p.x), (int)Math.Round(p.y));
	}

	/// <summary>
	/// Position of a sketch point. When trips have different declinations, the result is a weighted average
	/// of the transformations of all survey stations (closer ones count more), so lines do not tear.
	/// </summary>
	internal Point GetSketch(int x, int y)
	{
		if (anchors.Length == 0)
		{
			return new Point(x, y);
		}
		double sum = 0.0;
		double sx = 0.0;
		double sy = 0.0;
		foreach (Anchor a in anchors)
		{
			double ex = x - a.x;
			double ey = y - a.y;
			double w = 1.0 / (ex * ex + ey * ey + 1.0);
			w *= w;
			sum += w;
			sx += w * (x * a.cos + y * a.sin + a.dx);
			sy += w * (y * a.cos - x * a.sin + a.dy);
		}
		return new Point((int)Math.Round(sx / sum), (int)Math.Round(sy / sum));
	}
}
