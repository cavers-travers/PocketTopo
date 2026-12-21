using System;
using System.Collections;
using System.Globalization;
using System.IO;

namespace PocketTopo;

internal class Trip
{
	private DateTime date;

	private string comment;

	private Angle declCorr;

	private Angle decl;

	private bool automatic;

	private static ArrayList list;

	private static int boundary;

	public DateTime Date
	{
		get
		{
			return date;
		}
		set
		{
			date = value;
		}
	}

	public string Comment
	{
		get
		{
			return (comment != null) ? comment : "";
		}
		set
		{
			comment = ((value != "") ? value : null);
		}
	}

	public Angle DeclCorr
	{
		get
		{
			return declCorr;
		}
		set
		{
			declCorr = value;
		}
	}

	public bool AutoDecl
	{
		get
		{
			return automatic;
		}
		set
		{
			automatic = value;
		}
	}

	public Angle Declination => decl;

	internal static Angle GetDeclination(bool auto, Angle decl, DateTime date, Reference rf)
	{
		return decl;
	}

	internal bool Change(DateTime date, bool auto, Angle decl, string comment)
	{
		if (!Equals(date, auto, decl, comment))
		{
			this.date = date;
			declCorr = decl;
			automatic = auto;
			this.comment = comment;
			return true;
		}
		return false;
	}

	internal bool Equals(Trip t)
	{
		return date == t.date && automatic == t.automatic && (int)declCorr == (int)t.declCorr && Comment == t.Comment;
	}

	internal bool Equals(DateTime date, bool auto, Angle decl, string comment)
	{
		return this.date == date && automatic == auto && (int)declCorr == (int)decl && Comment == comment;
	}

	internal static void Reset()
	{
		list = new ArrayList();
		boundary = 0;
	}

	private void SetDecl(Reference rf)
	{
		decl = GetDeclination(automatic, declCorr, date, rf);
	}

	internal static void Evaluate(Reference rf)
	{
		for (int i = 0; i < list.Count; i++)
		{
			((Trip)list[i]).SetDecl(rf);
		}
	}

	internal static void SetBoundary()
	{
		boundary = list.Count;
	}

	internal short Idx()
	{
		return (short)list.IndexOf(this);
	}

	internal static Trip ByIndex(int i)
	{
		if (i >= 0 && i < list.Count)
		{
			return (Trip)list[i];
		}
		return null;
	}

	/// <summary>Whether the loaded data contain any non-zero declination.</summary>
	internal static bool AnyDeclination()
	{
		foreach (Trip trip in list)
		{
			if ((int)trip.Declination != 0)
			{
				return true;
			}
		}
		return false;
	}

	internal static Angle DeclCorrByIndex(int i)
	{
		if (i >= 0 && i < list.Count)
		{
			return ((Trip)list[i]).Declination;
		}
		return 0;
	}

	/// <summary>New trip (outside the list) with the "Current trip" data.</summary>
	internal static Trip FromConfig()
	{
		Trip trip = new Trip();
		trip.date = Config.tripDate;
		if ((int)Config.declCorr == -32768)
		{
			trip.declCorr = 0;
			trip.automatic = true;
		}
		else
		{
			trip.declCorr = Config.declCorr;
			trip.automatic = false;
		}
		trip.Comment = Config.tripComment;
		return trip;
	}

	internal static short NewIdx()
	{
		Trip trip = FromConfig();
		// We search all trips of the file, because after a split the current one need not be the last.
		for (int num = list.Count - 1; num >= boundary; num--)
		{
			if (trip.Equals((Trip)list[num]))
			{
				return (short)num;
			}
		}
		return (short)list.Add(trip);
	}

	internal static int GetDefault()
	{
		Trip trip = new Trip();
		trip.date = new DateTime(2008, 1, 1);
		return list.Add(trip);
	}

	internal static int WriteList(FileWriter w)
	{
		w.w.Write(list.Count - boundary);
		for (int i = boundary; i < list.Count; i++)
		{
			((Trip)list[i]).Write(w);
		}
		return boundary;
	}

	internal static int ReadList(FileReader r)
	{
		int count = list.Count;
		int num = r.r.ReadInt32();
		for (int i = 0; i < num; i++)
		{
			Trip trip = new Trip();
			trip.Read(r);
			list.Add(trip);
		}
		return count;
	}

	internal static int WriteText(TextWriter w)
	{
		for (int i = boundary; i < list.Count; i++)
		{
			((Trip)list[i]).WriteTxt(w, i - boundary);
		}
		return boundary;
	}

	internal static int WriteTherion(TextWriter w, int i)
	{
		i += boundary;
		if (i < list.Count)
		{
			((Trip)list[i]).WriteThe(w);
			return i;
		}
		return -1;
	}

	private void Write(FileWriter w)
	{
		w.w.Write(date.Ticks);
		w.w.Write(Comment);
		w.w.Write(automatic ? short.MinValue : ((short)(int)declCorr));
	}

	private void Read(FileReader r)
	{
		date = new DateTime(r.r.ReadInt64());
		Comment = r.r.ReadString();
		declCorr = r.r.ReadInt16();
		if ((int)declCorr == -32768)
		{
			automatic = true;
			declCorr = 0;
		}
		else
		{
			automatic = false;
		}
	}

	private void WriteTxt(TextWriter w, int idx)
	{
		w.Write("[{0:d}]: ", idx + 1);
		w.Write("{0:d4}/{1:d2}/{2:d2} ", new object[3] { date.Year, date.Month, date.Day });
		if (automatic)
		{
			w.Write("    Auto:");
		}
		Station.WriteAngle(w, declCorr, 0);
		w.Write("  ");
		if (comment != null)
		{
			Station.WriteComment(w, comment);
		}
		w.WriteLine();
	}

	private void WriteThe(TextWriter w)
	{
		w.WriteLine("TRIP");
		w.Write("DATE ");
		w.WriteLine("{0:d4}-{1:d2}-{2:d2} ", new object[3] { date.Year, date.Month, date.Day });
		w.Write("DECLINATION ");
		Station.WriteAngle(w, Declination, 360);
		w.WriteLine();
	}

	/// <summary>Trip numbers of the current file (without trips from other files in the folder).</summary>
	internal static int First => boundary;

	internal static int Count => list.Count;

	internal static int AddTrip(Trip t)
	{
		return list.Add(t);
	}

	/// <summary>Removes the trip if it is the last one (the numbers of the other trips must not change).</summary>
	internal static void RemoveLast(Trip t)
	{
		int num = list.Count - 1;
		if (num >= boundary && list[num] == t)
		{
			list.RemoveAt(num);
		}
	}

	/// <summary>Text for the declination column: value, "auto", or empty when the shot has no trip.</summary>
	internal static string DeclText(int idx)
	{
		Trip trip = ByIndex(idx);
		if (trip == null)
		{
			return "";
		}
		return trip.automatic ? "auto" : GetAng(trip.declCorr);
	}

	/// <summary>Text for the date column (YYYY.MM.DD), or empty when the shot has no trip.</summary>
	internal static string DateText(int idx)
	{
		Trip trip = ByIndex(idx);
		return (trip == null) ? "" : trip.date.ToString("yyyy'.'MM'.'dd", CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// Converts text YYYY.MM.DD (also with "-" or "/") to a date.
	/// When the text is not a valid date, returns false.
	/// </summary>
	internal static bool ParseDate(string s, out DateTime val)
	{
		val = DateTime.MinValue;
		string[] array = s.Trim().Split('.', '-', '/');
		if (array.Length != 3 || array[0].Length != 4)
		{
			return false;
		}
		try
		{
			val = new DateTime(int.Parse(array[0]), int.Parse(array[1]), int.Parse(array[2]));
			return val.Year >= 1900 && val.Year < 2100;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>
	/// Before saving a shot from the instrument: when a new day has started, the current trip
	/// gets today's date. Declination and comment stay, and NewIdx creates a new trip.
	/// </summary>
	internal static void CheckDay(DateTime today)
	{
		if (Config.autoDate && Config.tripDate.Date != today.Date)
		{
			Config.tripDate = today.Date;
		}
	}

	/// <summary>Whether the trip has the same data as the "Current trip" settings for new shots.</summary>
	internal bool IsCurrent()
	{
		Angle angle = Config.declCorr;
		bool flag = (int)angle == -32768;
		return Equals(Config.tripDate, flag, flag ? ((Angle)0) : angle, Config.tripComment);
	}

	internal void MakeCurrent()
	{
		Config.tripDate = date;
		Config.declCorr = (automatic ? ((Angle)(-32768)) : declCorr);
		Config.tripComment = Comment;
	}

	internal static string GetAng(Angle val)
	{
		double num = val.ToUnit(Config.fullCircle);
		string text = num.ToString("f2");
		Angle val2 = val;
		SetAng(ref val2, text);
		if ((int)val2 != (int)val)
		{
			text = num.ToString("f3");
		}
		return text;
	}

	/// <summary>
	/// Converts text to an angle. Accepts a decimal comma and point.
	/// When the text is not a number, returns false and leaves the value unchanged.
	/// </summary>
	internal static bool SetAng(ref Angle val, string s)
	{
		try
		{
			string sep = NumberFormatInfo.CurrentInfo.NumberDecimalSeparator;
			float num = float.Parse(s.Trim().Replace(",", sep).Replace(".", sep));
			if (!(Math.Abs(num) < (float)Config.fullCircle))
			{
				return false;
			}
			val = new Angle(num, Config.fullCircle);
			return true;
		}
		catch
		{
			return false;
		}
	}
}
