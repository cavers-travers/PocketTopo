using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security;
using System.Text;

namespace PocketTopo;

/// <summary>
/// Export to Survex (.svx), Walls (.srv) and Google Earth (.kml). Numbers always with a point, dates YYYY-MM-DD,
/// distances in metres, angles in degrees. Legs measured several times (also backsights) are averaged,
/// and the azimuths are magnetic - the declination is given separately for each trip.
/// </summary>
internal static class SurveyExport
{
	private struct Shot
	{
		internal ID from;

		internal ID to;

		internal double dist;

		internal double azimuth;

		internal double incl;

		internal string comment;
	}

	private static string F(double v, string format)
	{
		return v.ToString(format, Exporter.inv);
	}

	/// <summary>Shots of the current file from trip number "trip" (-1 = no trip), averaged as in Therion.</summary>
	private static List<Shot> Shots(Survey survey, int trip)
	{
		List<Shot> list = new List<Shot>();
		for (int j = survey.dataBoundary; j < survey.database.Count; j++)
		{
			Station s = (Station)survey.database[j];
			if (Survey.First(survey.database, j, rev: true) != j || s.trip != trip || s.from == ID.UNDEF || s.dist == int.MinValue || (s.to == ID.UNDEF && s.dist <= 0))
			{
				continue;
			}
			s.GetAvDirection(out var dist, out var azimuth, out var incl, s.to != ID.UNDEF && s.num == s.from);
			Shot shot = default(Shot);
			shot.from = s.from;
			shot.to = s.to;
			shot.dist = dist / 1000.0;
			shot.azimuth = azimuth * 180.0 / Math.PI;
			shot.incl = incl * 180.0 / Math.PI;
			if (shot.azimuth >= 359.995)
			{
				shot.azimuth = 0.0;
			}
			shot.comment = (s.comment == null) ? null : s.comment.Replace('\r', ' ').Replace('\n', ' ').Trim();
			list.Add(shot);
		}
		return list;
	}

	/// <summary>Trips of the current file; at the end -1 for shots without a trip.</summary>
	private static IEnumerable<int> Trips()
	{
		for (int i = Trip.First; i < Trip.Count; i++)
		{
			yield return i;
		}
		yield return -1;
	}

	private static string Title()
	{
		return (Config.actualFile == "") ? "PocketTopo" : Path.GetFileNameWithoutExtension(Config.actualFile);
	}

	/// <summary>Name without spaces and special characters (Survex: *begin).</summary>
	private static string Plain(string s)
	{
		StringBuilder b = new StringBuilder();
		foreach (char c in s.Normalize(NormalizationForm.FormD))
		{
			if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
			{
				b.Append(c);
			}
			else if (c == ' ' || c == '.' || c == '\u0142' || c == '\u0141')
			{
				b.Append((c == '\u0142') ? 'l' : ((c == '\u0141') ? 'L' : '_'));
			}
		}
		return (b.Length == 0) ? "jaskinia" : b.ToString();
	}

	private static List<Reference> References(Survey survey)
	{
		List<Reference> list = new List<Reference>();
		for (int i = survey.refBoundary; i < survey.references.Count; i++)
		{
			Reference r = (Reference)survey.references[i];
			if (r.num != ID.UNDEF && r.loc.e != long.MinValue && r.loc.n != long.MinValue)
			{
				list.Add(r);
			}
		}
		return list;
	}

	/// <summary>In Survex a dot separates name parts, so station 1.0 is written as 1_0.</summary>
	private static string Sx(ID id)
	{
		return id.ToString().Replace('.', '_');
	}

	internal static void WriteSurvex(string name, Survey survey)
	{
		survey.Update();
		using StreamWriter w = new StreamWriter(name, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		string block = Plain(Title());
		w.WriteLine("; " + Title() + " - PocketTopo");
		w.WriteLine("*begin " + block);
		Crs crs = Crs.Current;
		List<Reference> refs = References(survey);
		if (refs.Count > 0)
		{
			if (crs != null)
			{
				w.WriteLine("*cs EPSG:" + crs.epsg);
				w.WriteLine("*cs out EPSG:" + crs.epsg);
			}
			foreach (Reference r in refs)
			{
				w.Write("*fix " + Sx(r.num) + " " + F(r.loc.e / 1000.0, "f3") + " " + F(r.loc.n / 1000.0, "f3") + " " + F((r.loc.alt == int.MinValue) ? 0.0 : (r.loc.alt / 1000.0), "f3"));
				w.WriteLine((r.comment != null) ? ("  ; " + r.comment.Replace('\n', ' ').Replace('\r', ' ')) : "");
			}
		}
		foreach (int i in Trips())
		{
			List<Shot> shots = Shots(survey, i);
			if (shots.Count == 0)
			{
				continue;
			}
			Trip trip = Trip.ByIndex(i);
			w.WriteLine();
			w.WriteLine("*begin");
			if (trip != null)
			{
				if (trip.Comment != "")
				{
					w.WriteLine("; " + trip.Comment.Replace('\n', ' ').Replace('\r', ' '));
				}
				w.WriteLine("*date " + trip.Date.ToString("yyyy'.'MM'.'dd", Exporter.inv));
				w.WriteLine("*declination " + F(trip.Declination.ToUnit(360), "f2") + " degrees");
			}
			w.WriteLine("*data normal from to tape compass clino");
			foreach (Shot s in shots)
			{
				if (s.to != ID.UNDEF && s.dist < 0.0005)
				{
					w.Write("*equate " + Sx(s.from) + " " + Sx(s.to));
				}
				else
				{
					w.Write(Sx(s.from) + "\t" + ((s.to == ID.UNDEF) ? ".." : Sx(s.to)) + "\t" + F(s.dist, "f3") + "\t" + F(s.azimuth, "f2") + "\t" + F(s.incl, "f2"));
				}
				w.WriteLine((s.comment != null) ? ("\t; " + s.comment) : "");
			}
			w.WriteLine("*end");
		}
		w.WriteLine("*end " + block);
	}

	internal static void WriteWalls(string name, Survey survey)
	{
		survey.Update();
		using StreamWriter w = new StreamWriter(name, append: false, Exporter.Ansi);
		w.WriteLine("; " + Title() + " - PocketTopo");
		w.WriteLine("#units meters order=DAV");
		foreach (Reference r in References(survey))
		{
			w.Write("#fix " + r.num + " " + F(r.loc.e / 1000.0, "f3") + " " + F(r.loc.n / 1000.0, "f3") + " " + F((r.loc.alt == int.MinValue) ? 0.0 : (r.loc.alt / 1000.0), "f3"));
			w.WriteLine((r.comment != null) ? (" ;" + r.comment.Replace('\n', ' ').Replace('\r', ' ')) : "");
		}
		foreach (int i in Trips())
		{
			List<Shot> shots = Shots(survey, i);
			if (shots.Count == 0)
			{
				continue;
			}
			Trip trip = Trip.ByIndex(i);
			w.WriteLine();
			if (trip != null)
			{
				if (trip.Comment != "")
				{
					w.WriteLine(";" + trip.Comment.Replace('\n', ' ').Replace('\r', ' '));
				}
				w.WriteLine("#date " + trip.Date.ToString("yyyy'-'MM'-'dd", Exporter.inv));
				w.WriteLine("#units decl=" + F(trip.Declination.ToUnit(360), "f2"));
			}
			else
			{
				w.WriteLine("#units decl=0");
			}
			foreach (Shot s in shots)
			{
				// Splay: "-" instead of the target station.
				w.Write(s.from + "\t" + ((s.to == ID.UNDEF) ? "-" : s.to.ToString()) + "\t" + F(s.dist, "f3") + "\t" + F(s.azimuth, "f2") + "\t" + F(s.incl, "f2"));
				w.WriteLine((s.comment != null) ? ("\t;" + s.comment) : "");
			}
		}
	}

	/// <summary>Whether geographic coordinates can be computed (needs a reference point and a coordinate system).</summary>
	internal static bool CanWriteKml(Survey survey)
	{
		survey.Update();
		return Crs.Current != null && Crs.IsReal(survey.refBase);
	}

	private static string Color(Pen pen, int alpha)
	{
		Color c = pen.Color;
		return alpha.ToString("x2") + c.B.ToString("x2") + c.G.ToString("x2") + c.R.ToString("x2");
	}

	internal static void WriteKml(string name, Survey survey, Drawing outline)
	{
		survey.Update();
		Crs crs = Crs.Current;
		Reference rb = survey.refBase;
		string Coord(double x, double y, double h)
		{
			crs.ToGeo((rb.loc.e + x) / 1000.0, (rb.loc.n - y) / 1000.0, out var lat, out var lon);
			return F(lon, "f7") + "," + F(lat, "f7") + "," + F((rb.loc.alt - h) / 1000.0, "f1");
		}
		using StreamWriter w = new StreamWriter(name, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		w.WriteLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
		w.WriteLine("<kml xmlns=\"http://www.opengis.net/kml/2.2\"><Document>");
		w.WriteLine("<name>" + SecurityElement.Escape(Title()) + "</name>");
		w.WriteLine("<Style id=\"leg\"><LineStyle><color>ff0000ff</color><width>3</width></LineStyle></Style>");
		w.WriteLine("<Style id=\"other\"><LineStyle><color>ff00a5ff</color><width>2</width></LineStyle></Style>");
		w.WriteLine("<Style id=\"splay\"><LineStyle><color>ff8080ff</color><width>1</width></LineStyle></Style>");
		foreach (Pen pen in Polygon.Pens)
		{
			w.WriteLine("<Style id=\"p" + Polygon.PenCode(pen) + "\"><LineStyle><color>" + Color(pen, 255) + "</color><width>1.5</width></LineStyle></Style>");
		}
		Station[] stations = survey.GetStations(inclTemplate: true);
		w.WriteLine("<Folder><name>" + Note.L("Punkty odniesienia", "Fixed points") + "</name>");
		for (int i = 0; i < survey.references.Count; i++)
		{
			Reference r = (Reference)survey.references[i];
			if (Crs.IsReal(r) && r.num != ID.UNDEF)
			{
				w.WriteLine("<Placemark><name>" + SecurityElement.Escape(r.num.ToString()) + "</name>" + ((r.comment != null) ? ("<description>" + SecurityElement.Escape(r.comment) + "</description>") : "") + "<Point><coordinates>" + Coord(r.x, r.y, r.h) + "</coordinates></Point></Placemark>");
			}
		}
		w.WriteLine("</Folder>");
		for (int k = 0; k < 3; k++)
		{
			string[] names = new string[3] { Note.L("Ciąg", "Legs"), Note.L("Ciąg z innych plików", "Legs of other files"), Note.L("Domiary", "Splays") };
			w.WriteLine("<Folder><name>" + names[k] + "</name>" + ((k == 2) ? "<visibility>0</visibility>" : "") + "<Placemark>" + ((k == 2) ? "<visibility>0</visibility>" : "") + "<styleUrl>#" + new string[3] { "leg", "other", "splay" }[k] + "</styleUrl><MultiGeometry>");
			foreach (Station s in stations)
			{
				if (k < 2 && (s.start == null || s.invisible || s.readOnly != (k == 1)))
				{
					continue;
				}
				if (k < 2)
				{
					w.WriteLine("<LineString><tessellate>1</tessellate><coordinates>" + Coord(s.start.x, s.start.y, s.start.h) + " " + Coord(s.x, s.y, s.h) + "</coordinates></LineString>");
					continue;
				}
				for (Station c = s.cross; c != null; c = c.next)
				{
					if (!c.readOnly)
					{
						w.WriteLine("<LineString><tessellate>1</tessellate><coordinates>" + Coord(s.x, s.y, s.h) + " " + Coord(c.x, c.y, c.h) + "</coordinates></LineString>");
					}
				}
			}
			w.WriteLine("</MultiGeometry></Placemark></Folder>");
		}
		outline.Sync();
		survey.GetRef(out var x0, out var y0, out var h0, out var _);
		w.WriteLine("<Folder><name>" + Note.L("Szkic planu", "Plan sketch") + "</name>");
		foreach (Element e in outline.Visible())
		{
			if (e is Polygon line && !(e is TextLabel) && line.Points.Length > 1)
			{
				StringBuilder b = new StringBuilder();
				foreach (Point p in line.Points)
				{
					b.Append(Coord(p.X + x0, p.Y + y0, h0)).Append(' ');
				}
				w.WriteLine("<Placemark><styleUrl>#p" + Polygon.PenCode(line.pen) + "</styleUrl><LineString><tessellate>1</tessellate><coordinates>" + b.ToString().Trim() + "</coordinates></LineString></Placemark>");
			}
		}
		w.WriteLine("</Folder>");
		w.WriteLine("<Folder><name>" + Note.L("Znaczniki", "Markers") + "</name>");
		foreach (Note note in survey.notes.list)
		{
			Station s = survey.notes.Locate(note);
			if (s != null && survey.notes.Position(note, side: false, out var nx, out var ny))
			{
				w.WriteLine("<Placemark><name>" + SecurityElement.Escape(note.Where + " " + Note.Sign(note.kind)) + "</name><description>" + SecurityElement.Escape(Note.Name(note.kind) + ": " + note.Describe()) + "</description><Point><coordinates>" + Coord(nx, ny, survey.notes.Height(note)) + "</coordinates></Point></Placemark>");
			}
		}
		w.WriteLine("</Folder>");
		w.WriteLine("</Document></kml>");
	}
}
