using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Collapsible shot table (Android). Only neighbouring rows are grouped and rows are never moved:
/// repeated shots of one leg (also backsights) become one averaged row, and in the second mode
/// splays from the same station become one row too. A group stays expanded when one of its shots
/// disagrees with the others (warning), when it holds the last row of the table (the shots being
/// measured now) or when the user expanded it. Used by both the Android and the PC table.
/// </summary>
internal class TableRows
{
	internal enum Mode
	{
		All,
		Repeats,
		Splays
	}

	internal struct Row
	{
		/// <summary>First and last table row shown by this line.</summary>
		internal int First;

		internal int Last;

		internal bool Collapsed => Last > First;
	}

	private readonly List<Row> rows = new List<Row>();

	internal Mode mode;

	/// <summary>Groups expanded by the user (first station of the group).</summary>
	internal readonly HashSet<Station> expanded = new HashSet<Station>();

	/// <summary>Number of table rows at the last build.</summary>
	internal int builtCount = -1;

	internal int Count => rows.Count;

	/// <summary>Mark of a collapsed row (on Windows 7 fonts have no small triangle).</summary>
	internal static string Mark = "▸ ";

	/// <summary>PC: the grouping the shot table shows now; null - every row (columns paint from it).</summary>
	internal static TableRows Shown;

	/// <summary>Table rows of the last build.</summary>
	internal BindingSource data;

	/// <summary>Table row shown in line "line" (past the end: the following rows of the table).</summary>
	internal int DataRowOf(int line)
	{
		if (line < 0)
		{
			return line;
		}
		return (line < rows.Count) ? rows[line].First : (builtCount + line - rows.Count);
	}

	/// <summary>Line "line" shows a collapsed group.</summary>
	internal bool IsCollapsed(int line)
	{
		return line >= 0 && line < rows.Count && rows[line].Collapsed;
	}

	internal Row this[int index] => rows[index];

	internal void Build(BindingSource data)
	{
		rows.Clear();
		this.data = data;
		int n = data.Count;
		int i = 0;
		while (i < n)
		{
			int last = (mode == Mode.All) ? i : GroupEnd(data, i);
			if (last > i && last < n - 1 && !expanded.Contains((Station)data[i]) && !HasWarning(data, i, last))
			{
				rows.Add(new Row { First = i, Last = last });
			}
			else
			{
				for (int k = i; k <= last; k++)
				{
					rows.Add(new Row { First = k, Last = k });
				}
			}
			i = last + 1;
		}
		builtCount = n;
	}

	/// <summary>Line of the list that shows table row "row" (0 for an empty table).</summary>
	internal int PositionOf(int row)
	{
		int lo = 0;
		int hi = rows.Count - 1;
		while (lo < hi)
		{
			int mid = (lo + hi + 1) / 2;
			if (rows[mid].First <= row)
			{
				lo = mid;
			}
			else
			{
				hi = mid - 1;
			}
		}
		return Math.Max(0, lo);
	}

	private static bool Measured(Station s)
	{
		return s.from != ID.UNDEF && s.dist != int.MinValue;
	}

	private static bool SameLeg(Station a, Station b)
	{
		return a.readOnly == b.readOnly && ((b.from == a.from && b.to == a.to) || (b.from == a.to && b.to == a.from));
	}

	private bool SameGroup(Station a, Station b)
	{
		if (!Measured(a) || !Measured(b))
		{
			return false;
		}
		if (a.to != ID.UNDEF)
		{
			return SameLeg(a, b);
		}
		return mode == Mode.Splays && b.to == ID.UNDEF && b.from == a.from && a.readOnly == b.readOnly;
	}

	/// <summary>Last row of the group that starts at row i.</summary>
	internal int GroupEnd(BindingSource data, int i)
	{
		Station s = (Station)data[i];
		int j = i;
		while (j + 1 < data.Count && SameGroup(s, (Station)data[j + 1]))
		{
			j++;
		}
		return j;
	}

	/// <summary>First row of the group that contains row i.</summary>
	internal int GroupStart(BindingSource data, int i)
	{
		Station s = (Station)data[i];
		while (i > 0 && SameGroup(s, (Station)data[i - 1]))
		{
			i--;
		}
		return i;
	}

	private static bool HasWarning(BindingSource data, int first, int last)
	{
		for (int k = first; k <= last; k++)
		{
			if (Checks.Get(data, k) != Checks.Wrong.None)
			{
				return true;
			}
		}
		return false;
	}

	/// <summary>Text of a cell of a collapsed line (table column col).</summary>
	internal static string Text(BindingSource data, Row r, int col)
	{
		Station s = (Station)data[r.First];
		bool leg = s.to != ID.UNDEF;
		switch (col)
		{
		case 0:
			return Mark + s.From;
		case 2:
		case 3:
		case 4:
		{
			if (!leg)
			{
				return "";
			}
			// The same averaging as when the shots are combined into a leg (and in the Therion export).
			s.GetAvDirection(out var dist, out var azimuth, out var incl, s.num == s.from);
			Station mean = new Station(s.from, s.to, (int)Math.Round(dist), new Angle((double)azimuth), new Angle((double)incl), 0, s.trip);
			return mean.Get(col);
		}
		default:
			return s.Get(col);
		}
	}

	/// <summary>Number of shots of a collapsed group: "3 pomiary, średnia" or "8 domiarów" (only splays show it).</summary>
	internal static string Number(BindingSource data, Row r)
	{
		Station s = (Station)data[r.First];
		int n = r.Last - r.First + 1;
		bool few = n % 10 >= 2 && n % 10 <= 4 && (n % 100 < 12 || n % 100 > 14);
		return (s.to != ID.UNDEF)
			? Lang.T(n + (few ? " pomiary" : " pomiarów") + ", średnia", n + " shots, averaged")
			: Lang.T(n + (few ? " domiary" : " domiarów"), n + " splays");
	}

	/// <summary>
	/// Second line of a collapsed row: only the comments (the triangle already says that the row
	/// is collapsed, and the number of splays is in the row itself); "" - no second line.
	/// </summary>
	internal static string Info(BindingSource data, Row r)
	{
		string comment = null;
		bool more = false;
		for (int k = r.First; k <= r.Last; k++)
		{
			string c = ((Station)data[k]).Get(TableAdapterCommentCol);
			if (c != "")
			{
				if (comment == null)
				{
					comment = c;
				}
				else
				{
					more = true;
				}
			}
		}
		return (comment == null) ? "" : (comment + (more ? " …" : ""));
	}

	/// <summary>Comment column (the same as TableAdapter.CommentCol).</summary>
	internal const int TableAdapterCommentCol = 5;
}
