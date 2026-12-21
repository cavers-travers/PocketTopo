using System;

namespace PocketTopo;

/// <summary>
/// Magnetic declination from the IGRF-14 Earth field model (IAGA, NOAA data). The model here covers 1980-2030
/// and degrees 1-10; between the given years the coefficients are interpolated. Local disturbances are unknown to it.
/// </summary>
internal static class Geomag
{
	internal const int FirstYear = 1980;

	internal const int LastYear = 2030;

	private const int N = 10;

	private static readonly int[] years = new int[6] { 1980, 1990, 2000, 2010, 2020, 2025 };

	/// <summary>Gauss coefficients times 10, in order g10, g11, h11, g20, g21, h21...</summary>
	private static readonly string[] table = new string[7]
	{
		// year 1980
			"-299920 -19560 56040 -19970 30270 -21290 16630 -2000 12810 -21800 -3360 12510 2710 8330 -2520 9380 7820 2120 " +
			"3980 -2570 -4190 530 1990 -2970 -2180 3570 460 2610 1500 -740 -1510 -1620 -780 -480 920 480 660 -150 420 930 " +
			"-1920 710 40 -430 140 -20 -1080 170 720 -590 -820 20 -270 210 -50 -120 160 10 180 110 -230 -20 -100 180 60 70 " +
			"0 -180 -110 40 -70 -220 40 90 30 160 60 -130 -10 -150 50 100 -210 10 160 -120 90 90 -50 -30 -60 -10 90 70 100 " +
			"20 -60 -50 20 -40 -40 10 20 0 -50 30 -20 60 50 -40 30 0 10 -10 20 40 30 0 0 -60 ",
		// year 1990
			"-297750 -18480 54060 -21310 30590 -22790 16860 -3730 13140 -22390 -2840 12480 2930 8020 -3520 9390 7800 2470 " +
			"3250 -2400 -4230 840 1410 -2990 -2140 3530 460 2450 1540 -1090 -1530 -1650 -690 -360 970 610 650 -160 590 820 " +
			"-1780 690 30 -520 180 10 -960 240 770 -640 -800 20 -260 260 0 -10 210 50 170 90 -230 0 -40 230 50 100 -10 " +
			"-190 -100 60 -120 -220 30 120 40 120 20 -160 -60 -100 40 90 -200 10 150 -120 110 90 -70 -40 -70 -20 90 70 80 " +
			"10 -70 -60 20 -30 -40 20 20 10 -50 30 -20 60 40 -40 30 0 10 -20 30 30 30 -10 0 -60 ",
		// year 2000
			"-296194 -17282 51861 -22677 30684 -24816 16709 -4580 13396 -22880 -2276 12521 2934 7145 -4911 9323 7868 2726 " +
			"2500 -2319 -4030 1198 1113 -3038 -2188 3514 438 2223 1719 -1304 -1331 -1686 -393 -129 1063 723 682 -174 742 " +
			"637 -1609 651 -59 -612 169 7 -904 438 790 -740 -646 0 -242 333 62 91 240 69 148 73 -254 -12 -58 244 66 119 " +
			"-92 -215 -79 85 -166 -215 91 155 70 89 -79 -149 -70 -21 50 94 -197 30 134 -84 125 63 -62 -89 -84 -15 84 93 38 " +
			"-43 -82 -82 48 -26 -60 17 17 0 -31 40 -5 49 37 -59 10 -12 20 -29 42 2 3 -22 -11 -74 ",
		// year 2010
			"-294966 -15864 49443 -23961 30263 -27085 16682 -5757 13399 -23265 -1604 12321 2518 6337 -5370 9127 8090 2865 " +
			"1666 -2110 -3568 1645 894 -3097 -2309 3573 446 2003 1890 -1410 -1181 -1632 0 -80 1010 728 687 -209 759 442 " +
			"-1414 615 -228 -663 131 30 -781 554 804 -750 -578 -45 -212 452 65 140 250 105 70 16 -276 49 -33 244 82 108 " +
			"-145 -200 -56 118 -193 -174 116 167 109 70 -140 -107 -35 16 55 95 -205 35 115 -53 128 31 -71 -124 -74 -8 80 " +
			"84 21 -84 -61 -101 70 -19 -62 27 9 -1 -11 47 -2 44 25 -72 -3 -10 21 -39 31 -20 -10 -20 -28 -83 ",
		// year 2020
			"-294034 -14514 46534 -24998 29820 -29917 16769 -7346 13630 -23808 -820 12361 2418 5256 -5425 9028 8095 2821 " +
			"862 -1585 -3095 1998 474 -3503 -2344 3633 475 1879 2084 -1407 -1214 -1512 321 140 991 660 656 -192 730 250 " +
			"-1216 528 -361 -644 136 90 -648 680 805 -766 -515 -82 -168 565 24 158 236 63 -22 -72 -272 98 -19 237 97 84 " +
			"-175 -152 -5 128 -211 -118 153 149 137 36 -166 -69 -3 29 50 84 -234 28 110 -15 99 -11 -51 -132 -62 11 78 88 4 " +
			"-92 -14 -119 96 -18 -62 34 -1 -2 17 35 -9 49 7 -86 -9 -1 19 -43 14 -34 -24 -1 -38 -88 ",
		// year 2025
			"-293500 -14103 45455 -25562 29509 -31336 16487 -8142 13609 -24042 -569 12438 2376 4534 -5496 8947 7996 2786 " +
			"558 -1340 -2811 2120 120 -3754 -2329 3690 453 1872 2200 -1387 -1229 -1419 429 209 1062 643 638 -184 767 168 " +
			"-1157 489 -409 -598 149 109 -608 728 796 -769 -489 -88 -144 593 -10 158 235 25 -74 -112 -251 143 -22 231 109 " +
			"72 -175 -126 20 115 -218 -97 169 127 149 7 -168 -52 10 39 47 80 -248 30 121 -2 83 -25 -34 -131 -53 24 72 86 " +
			"-6 -87 8 -128 98 -13 -64 33 2 1 20 25 -10 54 -5 -90 -9 4 15 -42 9 -38 -26 9 -39 -90 ",
		// change per year in 2025-2030
			"126 100 -215 -112 -53 -273 -83 -111 -15 -44 38 4 -2 -156 -39 -17 -23 -13 -58 41 54 16 -68 -41 6 13 -5 0 21 7 " +
			"5 23 17 10 19 -2 -3 3 8 -16 12 -4 -8 8 4 7 9 9 -1 -1 6 -1 5 5 -7 -1 0 -8 -9 -8 5 9 -3 -1 2 -3 0 4 4 -3 -1 4 3 " +
			"-5 1 -6 0 3 3 2 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 "
	};

	private static double[][] values;

	private static double[] Coefficients(double year)
	{
		if (values == null)
		{
			values = Array.ConvertAll(table, (string s) => Array.ConvertAll(s.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries), (string v) => int.Parse(v, Exporter.inv) / 10.0));
		}
		int i = 0;
		while (i < years.Length - 1 && year >= years[i + 1])
		{
			i++;
		}
		double[] result = new double[values[0].Length];
		for (int j = 0; j < result.Length; j++)
		{
			double change = (i == years.Length - 1) ? values[i + 1][j] : ((values[i + 1][j] - values[i][j]) / (years[i + 1] - years[i]));
			result[j] = values[i][j] + change * (year - years[i]);
		}
		return result;
	}

	internal static bool Covers(DateTime date)
	{
		return date.Year >= FirstYear && date.Year < LastYear;
	}

	/// <summary>Declination in degrees, positive to the east. Altitude in metres.</summary>
	internal static double Declination(double lat, double lon, double alt, DateTime date)
	{
		double[] c = Coefficients(date.Year + (date.DayOfYear - 1) / 365.25);
		double la = lat * Math.PI / 180.0;
		double lo = lon * Math.PI / 180.0;
		// Geocentric coordinates on the WGS84 ellipsoid.
		const double e2 = 0.0066943799902;
		double n = 6378.137 / Math.Sqrt(1.0 - e2 * Math.Sin(la) * Math.Sin(la));
		double p = (n + alt / 1000.0) * Math.Cos(la);
		double z = (n * (1.0 - e2) + alt / 1000.0) * Math.Sin(la);
		double r = Math.Sqrt(p * p + z * z);
		double ct = z / r;
		double st = Math.Max(p / r, 1E-09);
		// Legendre functions (Schmidt semi-normalised) and their derivatives.
		double[,] f = new double[N + 1, N + 1];
		double[,] d = new double[N + 1, N + 1];
		f[0, 0] = 1.0;
		double br = 0.0;
		double bt = 0.0;
		double bp = 0.0;
		int j = 0;
		for (int i = 1; i <= N; i++)
		{
			double factor = Math.Pow(6371.2 / r, i + 2);
			for (int m = 0; m <= i; m++)
			{
				if (m == i)
				{
					double k = (i == 1) ? 1.0 : Math.Sqrt((2.0 * i - 1.0) / (2.0 * i));
					f[i, i] = k * st * f[i - 1, i - 1];
					d[i, i] = k * (st * d[i - 1, i - 1] + ct * f[i - 1, i - 1]);
				}
				else
				{
					double q = Math.Sqrt(i * i - m * m);
					double k = (i - 1 > m) ? Math.Sqrt((i - 1) * (i - 1) - m * m) : 0.0;
					double f2 = (i - 2 >= m) ? f[i - 2, m] : 0.0;
					double d2 = (i - 2 >= m) ? d[i - 2, m] : 0.0;
					f[i, m] = ((2 * i - 1) * ct * f[i - 1, m] - k * f2) / q;
					d[i, m] = ((2 * i - 1) * (ct * d[i - 1, m] - st * f[i - 1, m]) - k * d2) / q;
				}
				double g = c[j++];
				double h = (m > 0) ? c[j++] : 0.0;
				double cos = Math.Cos(m * lo);
				double sin = Math.Sin(m * lo);
				br += (i + 1) * factor * (g * cos + h * sin) * f[i, m];
				bt -= factor * (g * cos + h * sin) * d[i, m];
				bp -= factor * m * (h * cos - g * sin) * f[i, m] / st;
			}
		}
		// North direction on the ellipsoid instead of the sphere.
		double a = la - Math.Asin(ct);
		return Math.Atan2(bp, -bt * Math.Cos(a) - br * Math.Sin(a)) * 180.0 / Math.PI;
	}
}
