using System;
using System.Collections.Generic;

namespace PocketTopo;

/// <summary>
/// Uklad wspolrzednych tabeli punktow odniesienia: PL-1992, PL-2000 albo UTM (odwzorowania Gaussa-Krugera
/// na elipsoidzie GRS80, od WGS84 rozni sie o ulamek milimetra). Wzory Krugera, blad ponizej 1 mm.
/// </summary>
internal class Crs
{
	/// <summary>Numer EPSG; pod nim uklad jest zapisany w ustawieniach.</summary>
	internal readonly int epsg;

	internal readonly string name;

	private readonly double lon0;

	private readonly double scale;

	private readonly double east;

	private readonly double north;

	private const double F = 1.0 / 298.257222101;

	private const double N = F / (2.0 - F);

	private const double R = 6378137.0 / (1.0 + N) * (1.0 + N * N / 4.0 + N * N * N * N / 64.0);

	private static readonly double[] alpha = new double[3] { N / 2.0 - 2.0 * N * N / 3.0 + 5.0 * N * N * N / 16.0, 13.0 * N * N / 48.0 - 3.0 * N * N * N / 5.0, 61.0 * N * N * N / 240.0 };

	private static readonly double[] beta = new double[3] { N / 2.0 - 2.0 * N * N / 3.0 + 37.0 * N * N * N / 96.0, N * N / 48.0 + N * N * N / 15.0, 17.0 * N * N * N / 480.0 };

	private static readonly double[] delta = new double[3] { 2.0 * N - 2.0 * N * N / 3.0 - 2.0 * N * N * N, 7.0 * N * N / 3.0 - 8.0 * N * N * N / 5.0, 56.0 * N * N * N / 15.0 };

	private Crs(int epsg, string name, double lon0, double scale, double east, double north)
	{
		this.epsg = epsg;
		this.name = name;
		this.lon0 = lon0;
		this.scale = scale;
		this.east = east;
		this.north = north;
	}

	public override string ToString()
	{
		return name;
	}

	/// <summary>Uklad wybrany w ustawieniach albo null.</summary>
	internal static Crs Current => ByEpsg(Config.crs);

	internal static Crs Utm(int zone, bool south)
	{
		return new Crs((south ? 32700 : 32600) + zone, "UTM " + zone + (south ? "S" : "N") + " (WGS84)", zone * 6 - 183, 0.9996, 500000.0, south ? 10000000.0 : 0.0);
	}

	private static Crs Pl2000(int zone)
	{
		return new Crs(2171 + zone, "PL-2000/" + zone + " (" + zone * 3 + "\u00b0)", zone * 3, 0.999923, zone * 1000000.0 + 500000.0, 0.0);
	}

	internal static Crs ByEpsg(int epsg)
	{
		if (epsg == 2180)
		{
			return new Crs(2180, "PL-1992", 19.0, 0.9993, 500000.0, -5300000.0);
		}
		if (epsg >= 2176 && epsg <= 2179)
		{
			return Pl2000(epsg - 2171);
		}
		if (epsg > 32600 && epsg <= 32660)
		{
			return Utm(epsg - 32600, south: false);
		}
		if (epsg > 32700 && epsg <= 32760)
		{
			return Utm(epsg - 32700, south: true);
		}
		return null;
	}

	/// <summary>Wszystkie uklady do wyboru; polskie na poczatku.</summary>
	internal static List<Crs> All()
	{
		List<Crs> list = new List<Crs>();
		for (int i = 2180; i >= 2176; i--)
		{
			list.Add(ByEpsg(i));
		}
		list.Sort(1, 4, Comparer<Crs>.Create((Crs a, Crs b) => a.epsg - b.epsg));
		for (int i = 1; i <= 60; i++)
		{
			list.Add(Utm(i, south: false));
		}
		for (int i = 1; i <= 60; i++)
		{
			list.Add(Utm(i, south: true));
		}
		return list;
	}

	/// <summary>Uklady pasujace do miejsca na Ziemi, najpierw lokalne.</summary>
	internal static List<Crs> For(double lat, double lon)
	{
		List<Crs> list = new List<Crs>();
		if (lat > 48.9 && lat < 55.0 && lon > 14.0 && lon < 24.3)
		{
			list.Add(ByEpsg(2180));
			list.Add(Pl2000(Math.Max(5, Math.Min(8, (int)Math.Round(lon / 3.0)))));
		}
		list.Add(Utm(Math.Max(1, Math.Min(60, (int)Math.Floor(lon / 6.0) + 31)), lat < 0.0));
		return list;
	}

	/// <summary>Uklad rozpoznany po samych liczbach [m] albo null; UTM nie da sie rozpoznac, bo nie widac strefy.</summary>
	internal static Crs Guess(double e, double n)
	{
		int zone = (int)(e / 1000000.0);
		if (zone >= 5 && zone <= 8 && n > 5400000.0 && n < 6150000.0)
		{
			return Pl2000(zone);
		}
		if (e > 140000.0 && e < 900000.0 && n > 100000.0 && n < 850000.0)
		{
			return ByEpsg(2180);
		}
		return null;
	}

	private static double Atanh(double x)
	{
		return 0.5 * Math.Log((1.0 + x) / (1.0 - x));
	}

	internal void FromGeo(double lat, double lon, out double e, out double n)
	{
		double s = Math.Sin(lat * Math.PI / 180.0);
		double l = (lon - lon0) * Math.PI / 180.0;
		double q = 2.0 * Math.Sqrt(N) / (1.0 + N);
		double t = Math.Sinh(Atanh(s) - q * Atanh(q * s));
		double xi = Math.Atan2(t, Math.Cos(l));
		double eta = Atanh(Math.Sin(l) / Math.Sqrt(1.0 + t * t));
		double x = xi;
		double y = eta;
		for (int i = 0; i < 3; i++)
		{
			x += alpha[i] * Math.Sin(2 * (i + 1) * xi) * Math.Cosh(2 * (i + 1) * eta);
			y += alpha[i] * Math.Cos(2 * (i + 1) * xi) * Math.Sinh(2 * (i + 1) * eta);
		}
		e = east + scale * R * y;
		n = north + scale * R * x;
	}

	internal void ToGeo(double e, double n, out double lat, out double lon)
	{
		double x = (n - north) / (scale * R);
		double y = (e - east) / (scale * R);
		double xi = x;
		double eta = y;
		for (int i = 0; i < 3; i++)
		{
			xi -= beta[i] * Math.Sin(2 * (i + 1) * x) * Math.Cosh(2 * (i + 1) * y);
			eta -= beta[i] * Math.Cos(2 * (i + 1) * x) * Math.Sinh(2 * (i + 1) * y);
		}
		double c = Math.Asin(Math.Sin(xi) / Math.Cosh(eta));
		double p = c;
		for (int i = 0; i < 3; i++)
		{
			p += delta[i] * Math.Sin(2 * (i + 1) * c);
		}
		lat = p * 180.0 / Math.PI;
		lon = lon0 + Math.Atan2(Math.Sinh(eta), Math.Cos(xi)) * 180.0 / Math.PI;
	}

	/// <summary>Zbieznosc poludnikow [stopnie]: o tyle polnoc siatki mapy jest odchylona na wschod od geograficznej.</summary>
	internal double Convergence(double lat, double lon)
	{
		return Math.Atan(Math.Tan((lon - lon0) * Math.PI / 180.0) * Math.Sin(lat * Math.PI / 180.0)) * 180.0 / Math.PI;
	}

	/// <summary>Punkt odniesienia z wpisanymi wspolrzednymi; wiersz z samymi zerami to tylko poczatek ukladu.</summary>
	internal static bool IsReal(Reference r)
	{
		return r != null && r.loc.e != long.MinValue && r.loc.n != long.MinValue && (r.loc.e != 0L || r.loc.n != 0L);
	}

	/// <summary>Pierwszy punkt odniesienia z wpisanymi wspolrzednymi: najpierw z aktualnego pliku.</summary>
	internal static Reference FindReference(Survey survey)
	{
		Reference other = null;
		for (int i = survey.references.Count - 1; i >= 0; i--)
		{
			Reference r = (Reference)survey.references[i];
			if (IsReal(r))
			{
				other = r;
				if (i == survey.refBoundary)
				{
					break;
				}
			}
		}
		return other;
	}

	/// <summary>Polozenie do obliczen: z punktu odniesienia (gdy uklad jest znany lub rozpoznany) albo ostatnio podane.</summary>
	internal static bool StartPosition(Survey survey, out double lat, out double lon)
	{
		survey.Update();
		Reference r = FindReference(survey);
		Crs crs = Current;
		if (r != null && crs == null)
		{
			crs = Guess(r.loc.e / 1000.0, r.loc.n / 1000.0);
		}
		if (r != null && crs != null)
		{
			crs.ToGeo(r.loc.e / 1000.0, r.loc.n / 1000.0, out lat, out lon);
			return true;
		}
		return SavedPosition(out lat, out lon);
	}

	/// <summary>Szerokosc i dlugosc geograficzna z ustawien, np. "49.25 19.93".</summary>
	internal static bool SavedPosition(out double lat, out double lon)
	{
		lat = (lon = 0.0);
		string[] s = Config.geoPosition.Split(' ');
		return s.Length == 2 && ParseGeo(s[0], 90.0, out lat) && ParseGeo(s[1], 180.0, out lon);
	}

	internal static void SavePosition(double lat, double lon)
	{
		Config.geoPosition = lat.ToString("f5", Exporter.inv) + " " + lon.ToString("f5", Exporter.inv);
	}

	/// <summary>Stopnie dziesietne z kropka albo przecinkiem.</summary>
	internal static bool ParseGeo(string s, double limit, out double value)
	{
		return double.TryParse(s.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, Exporter.inv, out value) && Math.Abs(value) <= limit;
	}
}
