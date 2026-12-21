using System;
using System.Collections.Generic;
using System.Drawing;

namespace PocketTopo;

/// <summary>Obliczenia do poprawiania kresek: wyginanie fragmentu i laczenie.</summary>
internal static class Strokes
{
	/// <summary>Polozenie wzdluz kreski [mm od poczatku] miejsca najblizszego punktowi (x, y).</summary>
	internal static double ArcAt(Point[] points, int x, int y)
	{
		double best = double.MaxValue;
		double result = 0.0;
		double s = 0.0;
		for (int i = 1; i < points.Length; i++)
		{
			Point a = points[i - 1];
			Point b = points[i];
			double dx = b.X - a.X;
			double dy = b.Y - a.Y;
			double len = Math.Sqrt(dx * dx + dy * dy);
			double t = (len > 0.0) ? Math.Max(0.0, Math.Min(1.0, ((x - a.X) * dx + (y - a.Y) * dy) / (len * len))) : 0.0;
			double ex = a.X + t * dx - x;
			double ey = a.Y + t * dy - y;
			double d = ex * ex + ey * ey;
			if (d < best)
			{
				best = d;
				result = s + t * len;
			}
			s += len;
		}
		return result;
	}

	/// <summary>Dodaje punkty na odcinkach w poblizu miejsca s0, zeby prosta kreske dalo sie wygiac.</summary>
	internal static Point[] Densify(Point[] points, double s0, double radius, double step)
	{
		if (step < 1.0 || points.Length < 2)
		{
			return points;
		}
		List<Point> list = new List<Point> { points[0] };
		double s = 0.0;
		for (int i = 1; i < points.Length; i++)
		{
			Point a = points[i - 1];
			Point b = points[i];
			double len = Math.Sqrt((double)(b.X - a.X) * (b.X - a.X) + (double)(b.Y - a.Y) * (b.Y - a.Y));
			if (len > step && s + len > s0 - radius && s < s0 + radius)
			{
				int n = Math.Min(500, (int)Math.Ceiling(len / step));
				for (int k = 1; k < n; k++)
				{
					list.Add(new Point(a.X + (int)Math.Round((double)(b.X - a.X) * k / n), a.Y + (int)Math.Round((double)(b.Y - a.Y) * k / n)));
				}
			}
			list.Add(b);
			s += len;
		}
		return list.ToArray();
	}

	/// <summary>Przesuwa miejsce s0 o (dx, dy); dalsze punkty coraz mniej, poza promieniem wcale.</summary>
	internal static Point[] Bend(Point[] points, double s0, double radius, int dx, int dy)
	{
		Point[] result = new Point[points.Length];
		double s = 0.0;
		for (int i = 0; i < points.Length; i++)
		{
			if (i > 0)
			{
				s += Math.Sqrt((double)(points[i].X - points[i - 1].X) * (points[i].X - points[i - 1].X) + (double)(points[i].Y - points[i - 1].Y) * (points[i].Y - points[i - 1].Y));
			}
			double d = Math.Abs(s - s0);
			double w = (d >= radius) ? 0.0 : (0.5 * (1.0 + Math.Cos(Math.PI * d / radius)));
			result[i] = new Point(points[i].X + (int)Math.Round(w * dx), points[i].Y + (int)Math.Round(w * dy));
		}
		return result;
	}

	private static double Dist2(Point a, Point b)
	{
		return (double)(a.X - b.X) * (a.X - b.X) + (double)(a.Y - b.Y) * (a.Y - b.Y);
	}

	/// <summary>Jedna kreska z dwoch, polaczonych najblizszymi koncami.</summary>
	internal static Point[] Join(Point[] a, Point[] b)
	{
		Point a0 = a[0];
		Point a1 = a[a.Length - 1];
		Point b0 = b[0];
		Point b1 = b[b.Length - 1];
		double[] d = new double[4] { Dist2(a1, b0), Dist2(a1, b1), Dist2(a0, b0), Dist2(a0, b1) };
		int best = Array.IndexOf(d, Math.Min(Math.Min(d[0], d[1]), Math.Min(d[2], d[3])));
		List<Point> first = new List<Point>(a);
		List<Point> second = new List<Point>(b);
		if (best >= 2)
		{
			first.Reverse();
		}
		if (best == 1 || best == 3)
		{
			second.Reverse();
		}
		if (first[first.Count - 1] == second[0])
		{
			second.RemoveAt(0);
		}
		first.AddRange(second);
		return first.ToArray();
	}

	/// <summary>Czy odcinki a1-a2 i b1-b2 sie przecinaja; x - punkt przeciecia.</summary>
	private static bool Cross(Point a1, Point a2, Point b1, Point b2, out Point x)
	{
		x = a1;
		double rx = (double)a2.X - a1.X;
		double ry = (double)a2.Y - a1.Y;
		double sx = (double)b2.X - b1.X;
		double sy = (double)b2.Y - b1.Y;
		double den = rx * sy - ry * sx;
		if (Math.Abs(den) < 1e-9)
		{
			return false;
		}
		double qx = (double)b1.X - a1.X;
		double qy = (double)b1.Y - a1.Y;
		double t = (qx * sy - qy * sx) / den;
		double u = (qx * ry - qy * rx) / den;
		if (t < 0.0 || t > 1.0 || u < 0.0 || u > 1.0)
		{
			return false;
		}
		x = new Point((int)Math.Round(a1.X + t * rx), (int)Math.Round(a1.Y + t * ry));
		return true;
	}

	private static double Length(List<Point> p, int from, int to)
	{
		double len = 0.0;
		for (int i = from; i < to; i++)
		{
			double dx = p[i + 1].X - p[i].X;
			double dy = p[i + 1].Y - p[i].Y;
			len += Math.Sqrt(dx * dx + dy * dy);
		}
		return len;
	}

	/// <summary>
	/// Uproszczenie kreski: usuwa male petle (kreska przecina sama siebie, a petla ma mniej niz
	/// 1/3 dlugosci calej kreski), potem drobne zawijasy - punkty blizsze niz tolerance od uproszczonej linii.
	/// </summary>
	internal static Point[] Simplify(Point[] points, double tolerance)
	{
		List<Point> p = new List<Point>(points);
		if (p.Count < 3)
		{
			return points;
		}
		bool closed = p[0] == p[p.Count - 1];
		double total = Length(p, 0, p.Count - 1);
		bool again = true;
		for (int guard = 0; again && guard < 10000; guard++)
		{
			again = false;
			for (int i = 0; i + 1 < p.Count && !again; i++)
			{
				for (int j = i + 2; j + 1 < p.Count; j++)
				{
					if (closed && i == 0 && j == p.Count - 2)
					{
						continue;
					}
					if (Cross(p[i], p[i + 1], p[j], p[j + 1], out var x) && Length(p, i + 1, j) < total / 3.0)
					{
						p.RemoveRange(i + 1, j - i);
						p.Insert(i + 1, x);
						again = true;
						break;
					}
				}
			}
		}
		bool[] keep = new bool[p.Count];
		keep[0] = (keep[p.Count - 1] = true);
		Stack<int[]> todo = new Stack<int[]>();
		todo.Push(new int[2] { 0, p.Count - 1 });
		while (todo.Count > 0)
		{
			int[] r = todo.Pop();
			int a = r[0];
			int b = r[1];
			double best = -1.0;
			int index = -1;
			for (int k = a + 1; k < b; k++)
			{
				double d = SketchFrame.Distance(p[k].X, p[k].Y, p[a].X, p[a].Y, p[b].X, p[b].Y);
				if (d > best)
				{
					best = d;
					index = k;
				}
			}
			if (index >= 0 && best > tolerance)
			{
				keep[index] = true;
				todo.Push(new int[2] { a, index });
				todo.Push(new int[2] { index, b });
			}
		}
		List<Point> result = new List<Point>();
		for (int k = 0; k < p.Count; k++)
		{
			if (keep[k])
			{
				result.Add(p[k]);
			}
		}
		return result.ToArray();
	}
}
