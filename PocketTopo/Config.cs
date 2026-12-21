using System;
using System.Globalization;
using System.Threading;
using Microsoft.Win32;

namespace PocketTopo;

public class Config
{
	public const double METER = 1000.0;

	public const double FEET = 304.79999999999995;

	private static string actual;

	private static string port;

	private static bool title;

	private static bool raster;

	private static bool auto;

	private static bool smart;

	private static bool all;

	private static bool idP;

	private static bool idS;

	private static bool rev;

	private static bool metric;

	private static bool thick;

	private static int loop = 0;

	private static int angle = 360;

	private static short decl = 0;

	private static string tComment;

	private static DateTime tDate;

	private static bool aDate = true;

	private static ID next = ID.UNDEF;

	private static int tolD = 50;

	private static int tolA = 17;

	private static int tolP;

	private static string lang = "";

	/// <summary>Jezyk systemu, zapamietany przy uruchomieniu.</summary>
	private static readonly CultureInfo system = CultureInfo.CurrentUICulture;

	private static bool warn = true;

	private static int splay;

	private static int epsg;

	private static string geo = "";

	private static bool stylus;

	private static bool pinch = true;

	public static string actualFile
	{
		get
		{
			return actual;
		}
		set
		{
			Set("Actual", actual = value);
		}
	}

	public static string portName
	{
		get
		{
			return port;
		}
		set
		{
			Set("Port", port = value);
		}
	}

	public static bool titleVisible
	{
		get
		{
			return title;
		}
		set
		{
			SetBool("Title", title = value);
		}
	}

	public static bool rasterVisible
	{
		get
		{
			return raster;
		}
		set
		{
			SetBool("Raster", raster = value);
		}
	}

	public static bool autoConnect
	{
		get
		{
			return auto;
		}
		set
		{
			SetBool("AutoBT", auto = value);
		}
	}

	/// <summary>Nowa tura, gdy pomiar z przyrzadu przychodzi innego dnia niz data biezacej tury.</summary>
	public static bool autoDate
	{
		get
		{
			return aDate;
		}
		set
		{
			SetBool("AutoDate", aDate = value);
		}
	}

	public static bool smartMode
	{
		get
		{
			return smart;
		}
		set
		{
			SetBool("Smart", smart = value);
		}
	}

	public static bool paintAll
	{
		get
		{
			return all;
		}
		set
		{
			SetBool("PaintAll", all = value);
		}
	}

	public static bool showMapId
	{
		get
		{
			return idP;
		}
		set
		{
			SetBool("ShowMapId", idP = value);
		}
	}

	public static bool showSketchId
	{
		get
		{
			return idS;
		}
		set
		{
			SetBool("ShowSketchId", idS = value);
		}
	}

	public static bool reverse
	{
		get
		{
			return rev;
		}
		set
		{
			SetBool("Reverse", rev = value);
		}
	}

	public static bool thickLines
	{
		get
		{
			return thick;
		}
		set
		{
			SetBool("ThickLines", thick = value);
		}
	}

	/// <summary>Metoda zamykania petli (LoopSolver.Twist, Disturbed, Classic).</summary>
	public static int loopMethod
	{
		get
		{
			return loop;
		}
		set
		{
			int num = (loop = value);
			Set("LoopMethod", num.ToString());
		}
	}

	public static int LineWidth => (!thick) ? 1 : 2;

	/// <summary>Grubosc ciagu tam, gdzie widac go razem z domiarami.</summary>
	public static int LegWidth => 2 * LineWidth;

	public static bool metricUnits
	{
		get
		{
			return metric;
		}
		set
		{
			Set("Unit", (metric = value) ? "m" : "feet");
		}
	}

	public static int fullCircle
	{
		get
		{
			return angle;
		}
		set
		{
			int num = (angle = value);
			Set("Angle", num.ToString());
		}
	}

	public static Angle declCorr
	{
		get
		{
			return decl;
		}
		set
		{
			short num = (decl = (short)(int)value);
			Set("DeclCorr", num.ToString());
		}
	}

	public static string tripComment
	{
		get
		{
			return tComment;
		}
		set
		{
			Set("TripComment", tComment = value);
		}
	}

	public static DateTime tripDate
	{
		get
		{
			return tDate;
		}
		set
		{
			DateTime dateTime = (tDate = value);
			Set("TripDate", dateTime.Ticks.ToString());
		}
	}

	public static ID nextId
	{
		get
		{
			return next;
		}
		set
		{
			ID iD = (next = value);
			Set("NextId", iD.ToString());
		}
	}

	/// <summary>Najwieksza roznica dlugosci [mm] pomiarow tego samego ciagu.</summary>
	public static int tolDist
	{
		get
		{
			return tolD;
		}
		set
		{
			tolD = value;
			Set("TolDist", value.ToString());
		}
	}

	/// <summary>Najwiekszy kat [0,1 stopnia] miedzy pomiarami tego samego ciagu.</summary>
	public static int tolAngle
	{
		get
		{
			return tolA;
		}
		set
		{
			tolA = value;
			Set("TolAngle", value.ToString());
		}
	}

	/// <summary>Dodatkowa granica roznicy dlugosci w 0,1% dlugosci pomiaru (duze jaskinie); 0 = wylaczona.</summary>
	public static int tolPercent
	{
		get
		{
			return tolP;
		}
		set
		{
			tolP = value;
			Set("TolPercent", value.ToString());
		}
	}

	/// <summary>Jezyk programu: "" = jak w systemie, inaczej kod, np. "pl". Dziala po ponownym uruchomieniu.</summary>
	public static string language
	{
		get
		{
			return lang;
		}
		set
		{
			lang = value ?? "";
			Set("Language", lang);
			ApplyCulture();
		}
	}

	/// <summary>Odczyt jezyka zaraz po uruchomieniu, zanim powstana okna.</summary>
	internal static void ApplyLanguage()
	{
		try
		{
			RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("PocketTopo", writable: false);
			if (registryKey != null)
			{
				lang = (string)registryKey.GetValue("Language", "");
				registryKey.Close();
			}
		}
		catch
		{
		}
		ApplyCulture();
	}

	private static void ApplyCulture()
	{
		CultureInfo culture = system;
		try
		{
			if (lang != "")
			{
				culture = new CultureInfo(lang);
			}
		}
		catch
		{
		}
		Thread.CurrentThread.CurrentUICulture = culture;
		CultureInfo.DefaultThreadCurrentUICulture = culture;
	}

	/// <summary>Dopuszczalna roznica dlugosci [mm] dla pomiaru o dlugosci dist [mm]: wieksza z dwoch granic.</summary>
	internal static int DistLimit(int dist)
	{
		return Math.Max(tolD, (int)Math.Min(int.MaxValue, (long)Math.Abs(dist) * tolP / 1000));
	}

	/// <summary>To samo co tolAngle: odleglosc koncow dwoch kierunkow o dlugosci 1000.</summary>
	internal static int AngleChord => (int)Math.Round(2000.0 * Math.Sin(tolA * Math.PI / 3600.0));

	/// <summary>Czerwone komorki przy pomiarach niezgodnych z pozostalymi.</summary>
	public static bool warnings
	{
		get
		{
			return warn;
		}
		set
		{
			SetBool("Warnings", warn = value);
		}
	}

	/// <summary>Domiary na szkicach: 0 wszystkie, 1 biezacego punktu, 2 ostatnie, 3 zadne.</summary>
	public static int splayMode
	{
		get
		{
			return splay;
		}
		set
		{
			splay = value;
			Set("Splays", value.ToString());
		}
	}

	/// <summary>Uklad wspolrzednych punktow odniesienia (numer EPSG); 0 = nie wybrano.</summary>
	public static int crs
	{
		get
		{
			return epsg;
		}
		set
		{
			epsg = value;
			Set("Crs", value.ToString());
		}
	}

	/// <summary>Ostatnio podane polozenie geograficzne do obliczania deklinacji.</summary>
	public static string geoPosition
	{
		get
		{
			return geo;
		}
		set
		{
			Set("GeoPosition", geo = value);
		}
	}

	/// <summary>Rysuje tylko rysik, palec przesuwa szkic (Android).</summary>
	public static bool stylusOnly
	{
		get
		{
			return stylus;
		}
		set
		{
			SetBool("StylusOnly", stylus = value);
		}
	}

	/// <summary>Zmiana skali dwoma palcami (Android).</summary>
	public static bool pinchZoom
	{
		get
		{
			return pinch;
		}
		set
		{
			SetBool("PinchZoom", pinch = value);
		}
	}

	public static double unit => metric ? 1000.0 : 304.79999999999995;

	public static char unitCh => metric ? 'm' : '\'';

	private static void Set(string name, string value)
	{
		RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("PocketTopo", writable: true);
		registryKey.SetValue(name, value);
		registryKey.Close();
	}

	private static int GetInt(RegistryKey key, string name, int def, int min, int max)
	{
		return int.TryParse((string)key.GetValue(name, ""), out var num) ? Math.Max(min, Math.Min(max, num)) : def;
	}

	private static void SetBool(string name, bool value)
	{
		Set(name, value ? "on" : "off");
	}

	internal static void Open()
	{
		RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("PocketTopo", writable: true);
		if (registryKey == null)
		{
			Registry.CurrentUser.CreateSubKey("PocketTopo");
			registryKey = Registry.CurrentUser.OpenSubKey("PocketTopo", writable: true);
		}
		port = (string)registryKey.GetValue("Port", "");
		metric = (string)registryKey.GetValue("Unit", "m") == "m";
		angle = int.Parse((string)registryKey.GetValue("Angle", "360"));
		actual = (string)registryKey.GetValue("Actual", "");
		title = (string)registryKey.GetValue("Title", "on") == "on";
		raster = (string)registryKey.GetValue("Raster", "on") == "on";
		auto = (string)registryKey.GetValue("AutoBT", "off") == "on";
		aDate = (string)registryKey.GetValue("AutoDate", "on") == "on";
		smart = (string)registryKey.GetValue("Smart", "on") == "on";
		all = (string)registryKey.GetValue("PaintAll", "on") == "on";
		idS = (string)registryKey.GetValue("ShowSketchId", "on") == "on";
		idP = (string)registryKey.GetValue("ShowMapId", "on") == "on";
		rev = (string)registryKey.GetValue("Reverse", "off") == "on";
		thick = (string)registryKey.GetValue("ThickLines", "off") == "on";
		loop = int.TryParse((string)registryKey.GetValue("LoopMethod", "0"), out var num2) ? Math.Max(0, Math.Min(2, num2)) : 0;
		next = new ID((string)registryKey.GetValue("NextId", "1.0"));
		tolD = GetInt(registryKey, "TolDist", 50, 5, 1000);
		tolA = GetInt(registryKey, "TolAngle", 17, 2, 200);
		tolP = GetInt(registryKey, "TolPercent", 0, 0, 100);
		warn = (string)registryKey.GetValue("Warnings", "on") == "on";
		splay = GetInt(registryKey, "Splays", 0, 0, 3);
		epsg = GetInt(registryKey, "Crs", 0, 0, 99999);
		geo = (string)registryKey.GetValue("GeoPosition", "");
		stylus = (string)registryKey.GetValue("StylusOnly", "off") == "on";
		pinch = (string)registryKey.GetValue("PinchZoom", "on") == "on";
		string s = (string)registryKey.GetValue("DeclCorr", "0");
		try
		{
			decl = short.Parse(s);
		}
		catch
		{
			decl = (short)(int)new Angle(float.Parse(s), fullCircle);
		}
		tComment = (string)registryKey.GetValue("TripComment", "");
		long num = long.Parse((string)registryKey.GetValue("TripDate", "0"));
		if (num == 0)
		{
			tDate = DateTime.Today;
		}
		else
		{
			tDate = new DateTime(num);
		}
		registryKey.Close();
	}
}
