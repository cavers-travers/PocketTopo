using System;
using System.Collections.Generic;
using System.Drawing;

namespace PocketTopo;

/// <summary>
/// Position of all survey legs at one moment, relative to the sketch origin (reference point).
/// Each line remembers the frame it was drawn in, and after data changes it is recalculated to the new one.
/// The object is not changed after it is created.
/// </summary>
internal class SketchFrame
{
	internal struct Leg
	{
		/// <summary>Shot from the table; null when the leg from the file matches no row.</summary>
		internal Station station;

		internal ID from;

		internal ID to;

		internal int x1;

		internal int y1;

		internal int x2;

		internal int y2;

		/// <summary>Declination [rad]; always 0 on the side view.</summary>
		internal double decl;

		/// <summary>Whether lines can be pinned to it (visible and of non-zero length).</summary>
		internal bool usable;

		internal bool SamePlace(Leg b)
		{
			return x1 == b.x1 && y1 == b.y1 && x2 == b.x2 && y2 == b.y2 && decl == b.decl;
		}

		internal double Distance(double x, double y)
		{
			return SketchFrame.Distance(x, y, x1, y1, x2, y2);
		}
	}

	/// <summary>Distance of point (x, y) from the segment between two points.</summary>
	internal static double Distance(double x, double y, int x1, int y1, int x2, int y2)
	{
		double dx = (double)x2 - x1;
		double dy = (double)y2 - y1;
		double len = dx * dx + dy * dy;
		double t = (len > 0.0) ? (((x - x1) * dx + (y - y1) * dy) / len) : 0.0;
		t = Math.Max(0.0, Math.Min(1.0, t));
		dx = x1 + t * dx - x;
		dy = y1 + t * dy - y;
		return Math.Sqrt(dx * dx + dy * dy);
	}

	internal readonly Leg[] legs;

	private Dictionary<Station, int> byStation;

	private Dictionary<long, int> byIds;

	private Dictionary<ID, List<int>> byPoint;

	private int[][] near;

	internal SketchFrame(Leg[] legs)
	{
		this.legs = legs;
	}

	internal bool Same(SketchFrame f)
	{
		if (f.legs.Length != legs.Length)
		{
			return false;
		}
		for (int i = 0; i < legs.Length; i++)
		{
			Leg a = legs[i];
			Leg b = f.legs[i];
			if (a.station != b.station || a.from != b.from || a.to != b.to || a.usable != b.usable || !a.SamePlace(b))
			{
				return false;
			}
		}
		return true;
	}

	private static long Key(Leg leg)
	{
		int a = leg.from.GetHashCode();
		int b = leg.to.GetHashCode();
		return ((long)Math.Min(a, b) << 32) | (uint)Math.Max(a, b);
	}

	internal int Find(Station s)
	{
		if (s == null)
		{
			return -1;
		}
		if (byStation == null)
		{
			byStation = new Dictionary<Station, int>();
			for (int i = 0; i < legs.Length; i++)
			{
				if (legs[i].station != null)
				{
					byStation[legs[i].station] = i;
				}
			}
		}
		return byStation.TryGetValue(s, out var num) ? num : (-1);
	}

	/// <summary>The same leg from another frame: first the same table row, then the same station names.</summary>
	internal int Find(Leg leg)
	{
		int num = Find(leg.station);
		if (num >= 0)
		{
			return num;
		}
		if (byIds == null)
		{
			byIds = new Dictionary<long, int>();
			for (int i = 0; i < legs.Length; i++)
			{
				long key = Key(legs[i]);
				if (!byIds.ContainsKey(key))
				{
					byIds.Add(key, i);
				}
			}
		}
		return byIds.TryGetValue(Key(leg), out num) ? num : (-1);
	}

	/// <summary>Nearest leg, or -1 when there is no survey.</summary>
	internal int Nearest(double x, double y, out double dist)
	{
		int result = -1;
		dist = double.MaxValue;
		for (int i = 0; i < legs.Length; i++)
		{
			if (legs[i].usable)
			{
				double num = legs[i].Distance(x, y);
				if (num < dist)
				{
					dist = num;
					result = i;
				}
			}
		}
		return result;
	}

	/// <summary>
	/// Leg for drawing at (x, y): distance weighted by survey order. The newest leg
	/// (last in the table) gets no penalty, the oldest gets a penalty equal to tolerance, so among several
	/// similarly close legs the most recently measured one wins, while a clearly closer old one still wins.
	/// </summary>
	internal int Preferred(double x, double y, double tolerance)
	{
		List<int> order = new List<int>();
		for (int i = 0; i < legs.Length; i++)
		{
			if (legs[i].usable)
			{
				order.Add(i);
			}
		}
		if (order.Count == 0)
		{
			return -1;
		}
		order.Sort((a, b) => Row(a).CompareTo(Row(b)));
		int result = -1;
		double best = double.MaxValue;
		for (int k = 0; k < order.Count; k++)
		{
			double recency = (order.Count > 1) ? ((double)k / (order.Count - 1)) : 1.0;
			double score = legs[order[k]].Distance(x, y) + tolerance * (1.0 - recency);
			if (score < best)
			{
				best = score;
				result = order[k];
			}
		}
		return result;
	}

	/// <summary>Table row of the shot (survey order); a leg without a row is the oldest.</summary>
	private int Row(int leg)
	{
		return (legs[leg].station != null) ? legs[leg].station.idx : (-1);
	}

	/// <summary>Leg nearest to the whole line (several points, so that its start alone does not decide).</summary>
	internal int Nearest(Point[] points)
	{
		const int samples = 8;
		int result = -1;
		double best = double.MaxValue;
		int count = Math.Min(samples, points.Length);
		for (int i = 0; i < legs.Length; i++)
		{
			if (!legs[i].usable)
			{
				continue;
			}
			double sum = 0.0;
			for (int j = 0; j < count && sum < best; j++)
			{
				Point p = points[(count > 1) ? (int)((long)j * (points.Length - 1) / (count - 1)) : 0];
				sum += legs[i].Distance(p.X, p.Y);
			}
			if (sum < best)
			{
				best = sum;
				result = i;
			}
		}
		return result;
	}

	/// <summary>The leg and its neighbours up to two connections away.</summary>
	internal int[] Near(int leg)
	{
		if (near == null)
		{
			near = new int[legs.Length][];
			byPoint = new Dictionary<ID, List<int>>();
			for (int i = 0; i < legs.Length; i++)
			{
				AddPoint(legs[i].from, i);
				AddPoint(legs[i].to, i);
			}
		}
		if (near[leg] == null)
		{
			List<int> list = new List<int> { leg };
			int start = 0;
			for (int hop = 0; hop < 2; hop++)
			{
				int end = list.Count;
				for (; start < end; start++)
				{
					Leg l = legs[list[start]];
					AddNew(list, byPoint[l.from]);
					AddNew(list, byPoint[l.to]);
				}
			}
			near[leg] = list.ToArray();
		}
		return near[leg];
	}

	internal static void AddNew(List<int> list, IEnumerable<int> items)
	{
		foreach (int i in items)
		{
			if (!list.Contains(i))
			{
				list.Add(i);
			}
		}
	}

	private void AddPoint(ID id, int leg)
	{
		if (!byPoint.TryGetValue(id, out var list))
		{
			list = new List<int>();
			byPoint.Add(id, list);
		}
		list.Add(leg);
	}

	internal void Write(FileWriter w, int boundary)
	{
		w.w.Write(legs.Length);
		foreach (Leg leg in legs)
		{
			w.w.Write((leg.station != null) ? (leg.station.idx - boundary) : (-1));
			leg.from.Write(w);
			leg.to.Write(w);
			w.w.Write(leg.x1);
			w.w.Write(leg.y1);
			w.w.Write(leg.x2);
			w.w.Write(leg.y2);
			w.w.Write(leg.decl);
		}
	}

	internal static SketchFrame Read(FileReader r, Survey survey)
	{
		int num = r.r.ReadInt32();
		if (num < 0 || num > 1000000)
		{
			throw new FormatException();
		}
		Leg[] legs = new Leg[num];
		for (int i = 0; i < num; i++)
		{
			Leg leg = default(Leg);
			int row = r.r.ReadInt32();
			leg.from = ID.Read(r);
			leg.to = ID.Read(r);
			leg.x1 = r.r.ReadInt32();
			leg.y1 = r.r.ReadInt32();
			leg.x2 = r.r.ReadInt32();
			leg.y2 = r.r.ReadInt32();
			leg.decl = r.r.ReadDouble();
			leg.usable = true;
			if (row >= 0 && row < survey.database.Count - survey.dataBoundary)
			{
				Station s = (Station)survey.database[survey.dataBoundary + row];
				if (s.from == leg.from && s.to == leg.to)
				{
					leg.station = s;
				}
			}
			legs[i] = leg;
		}
		return new SketchFrame(legs);
	}
}

/// <summary>Transition from the old leg frame to the new one.</summary>
internal class FrameMap
{
	/// <summary>A shorter leg [mm] does not define a direction (e.g. a shaft seen from above).</summary>
	private const double MinLength = 200.0;

	private struct Move
	{
		internal bool changed;

		internal bool stretch;

		internal double x0;

		internal double y0;

		internal double ux0;

		internal double uy0;

		internal double len0;

		internal double x1;

		internal double y1;

		internal double ux1;

		internal double uy1;

		internal double len1;

		internal double side;

		internal double sin;

		internal double cos;
	}

	private readonly SketchFrame from;

	private readonly int[] target;

	private readonly Move[] moves;

	private readonly bool any;

	internal FrameMap(SketchFrame from, SketchFrame to, bool side)
	{
		this.from = from;
		target = new int[from.legs.Length];
		moves = new Move[from.legs.Length];
		for (int i = 0; i < target.Length; i++)
		{
			SketchFrame.Leg a = from.legs[i];
			int num = (from == to) ? i : to.Find(a);
			target[i] = num;
			if (num < 0)
			{
				continue;
			}
			SketchFrame.Leg b = to.legs[num];
			if (a.from == b.to && a.to == b.from)
			{
				int x = b.x1;
				int y = b.y1;
				b.x1 = b.x2;
				b.y1 = b.y2;
				b.x2 = x;
				b.y2 = y;
			}
			if (!a.SamePlace(b))
			{
				moves[i] = GetMove(a, b, side);
				any = true;
			}
		}
	}

	private static Move GetMove(SketchFrame.Leg a, SketchFrame.Leg b, bool side)
	{
		Move m = default(Move);
		m.changed = true;
		double dx0 = (double)a.x2 - a.x1;
		double dy0 = (double)a.y2 - a.y1;
		double dx1 = (double)b.x2 - b.x1;
		double dy1 = (double)b.y2 - b.y1;
		m.len0 = Math.Sqrt(dx0 * dx0 + dy0 * dy0);
		m.len1 = Math.Sqrt(dx1 * dx1 + dy1 * dy1);
		// On the side view a change of side means flipping the leg, i.e. a mirrored drawing.
		m.side = (side && dx0 * dx1 < 0.0) ? (-1.0) : 1.0;
		m.stretch = m.len0 >= MinLength && m.len1 >= MinLength;
		if (m.stretch)
		{
			m.x0 = a.x1;
			m.y0 = a.y1;
			m.x1 = b.x1;
			m.y1 = b.y1;
			m.ux0 = dx0 / m.len0;
			m.uy0 = dy0 / m.len0;
			m.ux1 = dx1 / m.len1;
			m.uy1 = dy1 / m.len1;
		}
		else
		{
			m.x0 = ((double)a.x1 + a.x2) / 2.0;
			m.y0 = ((double)a.y1 + a.y2) / 2.0;
			m.x1 = ((double)b.x1 + b.x2) / 2.0;
			m.y1 = ((double)b.y1 + b.y2) / 2.0;
			m.sin = Math.Sin(b.decl - a.decl);
			m.cos = Math.Cos(b.decl - a.decl);
		}
		return m;
	}

	/// <summary>All old legs are in their places (new ones may have been added).</summary>
	internal bool Same => !any && Array.IndexOf(target, -1) < 0;

	/// <summary>Leg number in the new frame, or -1 when it is not there.</summary>
	internal int Target(int leg)
	{
		return (leg >= 0) ? target[leg] : (-1);
	}

	/// <summary>A point moved together with one leg.</summary>
	private void Transform(int leg, double px, double py, out double x, out double y)
	{
		Move m = moves[leg];
		if (!m.changed)
		{
			x = px;
			y = py;
			return;
		}
		px -= m.x0;
		py -= m.y0;
		if (m.stretch)
		{
			double t = px * m.ux0 + py * m.uy0;
			double n = (py * m.ux0 - px * m.uy0) * m.side;
			// Only what lies along the leg is stretched; farther away the drawing keeps its size.
			if (t > m.len0)
			{
				t += m.len1 - m.len0;
			}
			else if (t > 0.0)
			{
				t *= m.len1 / m.len0;
			}
			x = m.x1 + t * m.ux1 - n * m.uy1;
			y = m.y1 + t * m.uy1 + n * m.ux1;
		}
		else
		{
			px *= m.side;
			x = m.x1 + px * m.cos - py * m.sin;
			y = m.y1 + px * m.sin + py * m.cos;
		}
	}

	private static double Length(SketchFrame.Leg leg)
	{
		double dx = (double)leg.x2 - leg.x1;
		double dy = (double)leg.y2 - leg.y1;
		return Math.Sqrt(dx * dx + dy * dy);
	}

	/// <summary>Walks along the line points and collects the legs it lies near, together with their neighbours.</summary>
	private void Walk(Point[] points, int first, int step, int leg, List<int> set)
	{
		for (int i = first; i >= 0 && i < points.Length; i += step)
		{
			int old = leg;
			double best = from.legs[leg].Distance(points[i].X, points[i].Y);
			foreach (int j in from.Near(old))
			{
				double num = from.legs[j].Distance(points[i].X, points[i].Y);
				if (num < best)
				{
					best = num;
					leg = j;
				}
			}
			if (leg != old)
			{
				SketchFrame.AddNew(set, from.Near(leg));
			}
		}
	}

	/// <summary>
	/// New position of the line. Each of its points moves with the leg it lies near, and at survey
	/// smoothly passes to the neighbouring one, so the walls do not tear. Only legs connected
	/// with the pinned one, so a passage running underneath does not interfere. Without changes returns the same array.
	/// </summary>
	internal Point[] Apply(Point[] points, int leg, bool manual)
	{
		if (!any)
		{
			return points;
		}
		// From the place nearest to the pinned leg we go in both directions along the line.
		int first = 0;
		double dist = double.MaxValue;
		for (int i = 0; i < points.Length; i++)
		{
			double num = from.legs[leg].Distance(points[i].X, points[i].Y);
			if (num < dist)
			{
				dist = num;
				first = i;
			}
		}
		List<int> set = new List<int>(from.Near(leg));
		Walk(points, first, 1, leg, set);
		Walk(points, first, -1, leg, set);
		set.RemoveAll((int i) => target[i] < 0);
		if (!set.Exists((int i) => moves[i].changed))
		{
			return points;
		}
		// A leg chosen by hand controls the line even when another one lies closer; only far
		// from it (more than half its length beyond its start) the neighbours take over.
		double reach = dist + Length(from.legs[leg]) / 2.0;
		Point[] result = new Point[points.Length];
		for (int i = 0; i < points.Length; i++)
		{
			double sum = 0.0;
			double sx = 0.0;
			double sy = 0.0;
			foreach (int j in set)
			{
				double num = from.legs[j].Distance(points[i].X, points[i].Y);
				if (manual)
				{
					num = (j == leg) ? Math.Max(0.0, num - reach) : (2.0 * num + 500.0);
				}
				double w = 1.0 / (num * num + 100.0);
				w *= w;
				Transform(j, points[i].X, points[i].Y, out var x, out var y);
				sum += w;
				sx += w * x;
				sy += w * y;
			}
			result[i] = new Point((int)Math.Round(sx / sum), (int)Math.Round(sy / sum));
		}
		return result;
	}
}

/// <summary>Pin of a sketch element: its shape and the leg frame at the time of pinning.</summary>
internal class SketchPin
{
	/// <summary>Points in the "frame" coordinates. This array must not be changed.</summary>
	internal readonly Point[] points;

	internal readonly SketchFrame frame;

	/// <summary>Leg number in "frame"; -1 when there was no survey yet.</summary>
	internal readonly int leg;

	/// <summary>The leg was chosen by the user.</summary>
	internal readonly bool manual;

	/// <summary>Cross section: position of its survey station.</summary>
	internal readonly Point anchor;

	internal SketchPin(Point[] points, SketchFrame frame, int leg, bool manual)
	{
		this.points = points;
		this.frame = frame;
		this.leg = leg;
		this.manual = manual;
	}

	internal SketchPin(Point center, Point anchor)
	{
		points = new Point[1] { center };
		leg = -1;
		this.anchor = anchor;
	}
}
