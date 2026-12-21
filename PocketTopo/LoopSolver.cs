using System;
using System.Collections.Generic;

namespace PocketTopo;

/// <summary>
/// Loop closure by correcting only the readings: the azimuth may change most easily (magnetic
/// disturbances), the inclination less, and the length hardly at all. All loops are computed together (least
/// squares with conditions), so a shared leg gets one correction. Measured values are not changed.
/// </summary>
internal class LoopSolver
{
	internal const int Twist = 0;

	internal const int Disturbed = 1;

	internal const int Classic = 2;

	private const double Deg = Math.PI / 180.0;

	// Typical reading errors; only the ratios between them matter.
	private const double SigmaAzimuth = 1.0 * Deg;

	private const double SigmaIncl = 0.3 * Deg;

	/// <summary>Together with an inexact hit on a survey station [mm].</summary>
	private const double SigmaDist = 20.0;

	/// <summary>A leg marked as disturbed may twist almost freely.</summary>
	private const double SigmaDisturbed = 60.0 * Deg;

	private const double Limit = 1.0;

	internal class Leg
	{
		internal Station station;

		/// <summary>Azimuth, inclination and length: measured and corrected.</summary>
		internal readonly double[] old = new double[3];

		internal readonly double[] now = new double[3];

		internal readonly double[] sigma = new double[3];

		internal readonly List<int> loops = new List<int>();

		internal readonly List<int> signs = new List<int>();

		internal readonly double[] v = new double[3];

		/// <summary>Change of the vector (rows E, N, Z) when a reading (column) changes.</summary>
		internal readonly double[,] j = new double[3, 3];

		internal readonly double[,] m = new double[3, 3];

		internal double TwistDegrees => (now[0] - old[0]) / Deg;

		internal double Stretch => now[2] - old[2];

		internal double Horizontal => old[2] * Math.Cos(old[1]);

		internal void Evaluate()
		{
			double sa = Math.Sin(now[0]);
			double ca = Math.Cos(now[0]);
			double si = Math.Sin(now[1]);
			double ci = Math.Cos(now[1]);
			double len = now[2];
			v[0] = len * ci * sa;
			v[1] = len * ci * ca;
			v[2] = len * si;
			j[0, 0] = v[1];
			j[1, 0] = -v[0];
			j[2, 0] = 0.0;
			j[0, 1] = -len * si * sa;
			j[1, 1] = -len * si * ca;
			j[2, 1] = len * ci;
			j[0, 2] = ci * sa;
			j[1, 2] = ci * ca;
			j[2, 2] = si;
			for (int r = 0; r < 3; r++)
			{
				for (int c = 0; c < 3; c++)
				{
					double sum = 0.0;
					for (int k = 0; k < 3; k++)
					{
						sum += j[r, k] * sigma[k] * sigma[k] * j[c, k];
					}
					m[r, c] = sum;
				}
			}
		}
	}

	internal class Suspect
	{
		internal Station station;

		/// <summary>Required twist [degrees].</summary>
		internal double twist;

		/// <summary>Part of the error that disappears after twisting only this leg (0..1).</summary>
		internal double explained;

		internal bool Likely => explained >= 0.7;

		/// <summary>How much correction is left for the other readings; the less, the more likely the culprit.</summary>
		internal double cost;
	}

	internal readonly List<Leg> legs = new List<Leg>();

	private readonly List<Loop> loops;

	private readonly double[][] fixedPart;

	/// <summary>Misclosure left after the corrections [mm].</summary>
	internal double Residual { get; private set; }

	internal LoopSolver(List<Loop> loops, ICollection<Station> disturbed)
	{
		this.loops = loops;
		fixedPart = new double[loops.Count][];
		Dictionary<Station, Leg> index = new Dictionary<Station, Leg>();
		for (int i = 0; i < loops.Count; i++)
		{
			fixedPart[i] = loops[i].FixedPart();
			foreach (KeyValuePair<Station, int> item in loops[i].Legs())
			{
				Station s = item.Key;
				if (!index.TryGetValue(s, out var leg))
				{
					leg = new Leg();
					leg.station = s;
					double flat = Math.Sqrt((double)s.dx * s.dx + (double)s.dy * s.dy);
					leg.old[0] = Math.Atan2(s.dx, s.dy);
					leg.old[1] = Math.Atan2(s.dh, flat);
					leg.old[2] = Math.Sqrt(flat * flat + (double)s.dh * s.dh);
					leg.old.CopyTo(leg.now, 0);
					leg.sigma[0] = (disturbed != null && disturbed.Contains(s)) ? SigmaDisturbed : SigmaAzimuth;
					leg.sigma[1] = SigmaIncl;
					leg.sigma[2] = SigmaDist;
					index.Add(s, leg);
					legs.Add(leg);
				}
				leg.loops.Add(i);
				leg.signs.Add(item.Value);
			}
		}
	}

	private double[] GetResidual()
	{
		double[] res = new double[3 * loops.Count];
		for (int i = 0; i < loops.Count; i++)
		{
			for (int k = 0; k < 3; k++)
			{
				res[3 * i + k] = fixedPart[i][k];
			}
		}
		foreach (Leg leg in legs)
		{
			leg.Evaluate();
			for (int i = 0; i < leg.loops.Count; i++)
			{
				for (int k = 0; k < 3; k++)
				{
					res[3 * leg.loops[i] + k] += leg.signs[i] * leg.v[k];
				}
			}
		}
		return res;
	}

	/// <summary>Sum of the forces of all loops acting on the leg.</summary>
	private static void Gather(Leg leg, double[] q, double[] t)
	{
		t[0] = (t[1] = (t[2] = 0.0));
		for (int i = 0; i < leg.loops.Count; i++)
		{
			for (int k = 0; k < 3; k++)
			{
				t[k] += leg.signs[i] * q[3 * leg.loops[i] + k];
			}
		}
	}

	private void Multiply(double[] q, double[] result)
	{
		double[] t = new double[3];
		Array.Clear(result, 0, result.Length);
		foreach (Leg leg in legs)
		{
			Gather(leg, q, t);
			for (int k = 0; k < 3; k++)
			{
				double sum = leg.m[k, 0] * t[0] + leg.m[k, 1] * t[1] + leg.m[k, 2] * t[2];
				for (int i = 0; i < leg.loops.Count; i++)
				{
					result[3 * leg.loops[i] + k] += leg.signs[i] * sum;
				}
			}
		}
		for (int i = 0; i < q.Length; i++)
		{
			// A loop without freedom (e.g. a repeated one) must not spoil the calculation.
			result[i] += 1E-06 * q[i];
		}
	}

	private static double Dot(double[] a, double[] b)
	{
		double sum = 0.0;
		for (int i = 0; i < a.Length; i++)
		{
			sum += a[i] * b[i];
		}
		return sum;
	}

	/// <summary>Conjugate gradient method: no large matrix is needed even with hundreds of loops.</summary>
	private double[] SolveLinear(double[] b)
	{
		int n = b.Length;
		double[] diag = new double[n];
		foreach (Leg leg in legs)
		{
			foreach (int i in leg.loops)
			{
				for (int k = 0; k < 3; k++)
				{
					diag[3 * i + k] += leg.m[k, k];
				}
			}
		}
		double[] x = new double[n];
		double[] r = (double[])b.Clone();
		double[] z = new double[n];
		double[] ap = new double[n];
		for (int i = 0; i < n; i++)
		{
			z[i] = r[i] / (diag[i] + 1E-06);
		}
		double[] p = (double[])z.Clone();
		double rz = Dot(r, z);
		double goal = 1E-20 * rz;
		for (int it = 0; it < 10 * n + 20 && rz > goal && rz > 0.0; it++)
		{
			Multiply(p, ap);
			double alpha = rz / Dot(p, ap);
			for (int i = 0; i < n; i++)
			{
				x[i] += alpha * p[i];
				r[i] -= alpha * ap[i];
				z[i] = r[i] / (diag[i] + 1E-06);
			}
			double old = rz;
			rz = Dot(r, z);
			for (int i = 0; i < n; i++)
			{
				p[i] = z[i] + rz / old * p[i];
			}
		}
		return x;
	}

	/// <summary>Finds the smallest reading corrections that close the loops.</summary>
	internal void Solve()
	{
		double[] t = new double[3];
		double[] res = GetResidual();
		Residual = Largest(res);
		double[] best = Save();
		double bestResidual = Residual;
		for (int it = 0; it < 40; it++)
		{
			double[] b = (double[])res.Clone();
			foreach (Leg leg in legs)
			{
				for (int k = 0; k < 3; k++)
				{
					double sum = 0.0;
					for (int c = 0; c < 3; c++)
					{
						sum += leg.j[k, c] * (leg.now[c] - leg.old[c]);
					}
					for (int i = 0; i < leg.loops.Count; i++)
					{
						b[3 * leg.loops[i] + k] -= leg.signs[i] * sum;
					}
				}
			}
			double[] q = SolveLinear(b);
			double step = 0.0;
			double[][] change = new double[legs.Count][];
			for (int i = 0; i < legs.Count; i++)
			{
				Leg leg = legs[i];
				Gather(leg, q, t);
				change[i] = new double[3];
				for (int c = 0; c < 3; c++)
				{
					double d = -leg.sigma[c] * leg.sigma[c] * (leg.j[0, c] * t[0] + leg.j[1, c] * t[1] + leg.j[2, c] * t[2]);
					change[i][c] = leg.old[c] + d - leg.now[c];
				}
				step = Math.Max(step, Math.Max(Math.Max(Math.Abs(change[i][0]), Math.Abs(change[i][1])), Math.Abs(change[i][2]) / Math.Max(leg.old[2], 100.0)));
			}
			if (double.IsNaN(step) || double.IsInfinity(step))
			{
				break;
			}
			// At large angles a full step could jump over the solution.
			double part = (step > 0.3) ? (0.3 / step) : 1.0;
			for (int i = 0; i < legs.Count; i++)
			{
				for (int c = 0; c < 3; c++)
				{
					legs[i].now[c] += part * change[i][c];
				}
			}
			res = GetResidual();
			Residual = Largest(res);
			if (Residual <= bestResidual || Residual < Limit)
			{
				bestResidual = Residual;
				best = Save();
			}
			if (step < 1E-07 && Residual < Limit)
			{
				break;
			}
		}
		for (int i = 0; i < legs.Count; i++)
		{
			Array.Copy(best, 3 * i, legs[i].now, 0, 3);
		}
		Residual = Largest(GetResidual());
	}

	private double[] Save()
	{
		double[] result = new double[3 * legs.Count];
		for (int i = 0; i < legs.Count; i++)
		{
			legs[i].now.CopyTo(result, 3 * i);
		}
		return result;
	}

	private double Largest(double[] res)
	{
		double max = 0.0;
		for (int i = 0; i < res.Length; i += 3)
		{
			max = Math.Max(max, Math.Sqrt(res[i] * res[i] + res[i + 1] * res[i + 1] + res[i + 2] * res[i + 2]));
		}
		return max;
	}

	/// <summary>Writes position corrections; the stations move at the next recalculation.</summary>
	internal void Apply()
	{
		const double unit = 1073741824.0;
		foreach (Leg leg in legs)
		{
			Station s = leg.station;
			s.ex = (long)((leg.v[0] - s.dx + 0.5) * unit);
			s.ey = (long)((s.dy - leg.v[1] + 0.5) * unit);
			s.eh = (long)((s.dh - leg.v[2] + 0.5) * unit);
		}
	}

	internal Leg LargestTwist()
	{
		Leg result = null;
		foreach (Leg leg in legs)
		{
			// On an almost vertical leg the azimuth means nothing.
			if (leg.Horizontal >= 200.0 && (result == null || Math.Abs(leg.TwistDegrees) > Math.Abs(result.TwistDegrees)))
			{
				result = leg;
			}
		}
		return result;
	}

	internal double LargestStretch()
	{
		double max = 0.0;
		foreach (Leg leg in legs)
		{
			max = Math.Max(max, Math.Abs(leg.Stretch));
		}
		return max;
	}

	/// <summary>Sum of squared corrections in units of their typical error, without the azimuths of disturbed legs.</summary>
	private double Cost()
	{
		double sum = 0.0;
		foreach (Leg leg in legs)
		{
			for (int c = 0; c < 3; c++)
			{
				if (c != 0 || leg.sigma[0] < SigmaDisturbed)
				{
					double num = (leg.now[c] - leg.old[c]) / leg.sigma[c];
					sum += num * num;
				}
			}
		}
		return sum + Residual * Residual;
	}

	/// <summary>
	/// Checks each leg of the loop in turn: whether its twist alone explains the error, also in neighbouring loops.
	/// Most suspicious first.
	/// </summary>
	internal static List<Suspect> FindSuspects(Loop loop, List<Loop> all, ICollection<Station> disturbed)
	{
		List<Loop> near = new List<Loop> { loop };
		HashSet<Station> own = new HashSet<Station>();
		foreach (KeyValuePair<Station, int> item in loop.Legs())
		{
			own.Add(item.Key);
		}
		foreach (Loop other in all)
		{
			if (other != loop && near.Count < 25 && other.Legs().Exists((KeyValuePair<Station, int> item) => own.Contains(item.Key)))
			{
				near.Add(other);
			}
		}
		// Reference point: no leg of this loop is disturbed.
		HashSet<Station> rest = new HashSet<Station>(disturbed);
		rest.ExceptWith(own);
		LoopSolver plain = new LoopSolver(near, rest);
		plain.Solve();
		double cost = Math.Max(plain.Cost(), 1E-09);
		List<Suspect> result = new List<Suspect>();
		foreach (Station s in own)
		{
			HashSet<Station> marked = new HashSet<Station>(rest);
			marked.Add(s);
			LoopSolver solver = new LoopSolver(near, marked);
			Leg leg = solver.legs.Find((Leg l) => l.station == s);
			if (leg.Horizontal < 200.0)
			{
				continue;
			}
			solver.Solve();
			Suspect suspect = new Suspect();
			suspect.station = s;
			suspect.twist = leg.TwistDegrees;
			suspect.cost = solver.Cost();
			suspect.explained = Math.Max(0.0, 1.0 - suspect.cost / cost);
			result.Add(suspect);
		}
		result.Sort((Suspect a, Suspect b) => a.cost.CompareTo(b.cost));
		return result;
	}

	/// <summary>
	/// How many times the loop error is larger than typical reading errors would explain.
	/// Over 2 means that some shot is probably wrong.
	/// </summary>
	internal static double Ratio(Loop loop)
	{
		LoopSolver solver = new LoopSolver(new List<Loop> { loop }, null);
		solver.Solve();
		return Math.Sqrt(solver.Cost() / 3.0);
	}

	/// <summary>The error is so large that wrong station names or a data mistake are more likely than a disturbance.</summary>
	internal static bool IsGross(Loop loop)
	{
		return loop.Misclosure > 0.25 * loop.Length;
	}

	internal static string LegName(Station s)
	{
		return s.from + " - " + s.to;
	}

	internal static string TwistText(double degrees)
	{
		double num = degrees * Config.fullCircle / 360.0;
		return num.ToString("+0.0;-0.0;0.0") + ((Config.fullCircle == 360) ? "°" : "g");
	}
}
