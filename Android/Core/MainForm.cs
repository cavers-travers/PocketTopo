using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>
/// Counterpart of the main window of the PC version, but without a window: holds the data, sketches and pens
/// and runs the commands. The appearance is in the App folder.
/// </summary>
internal class MainForm
{
	internal static Pen black = new Pen(Color.Black);

	internal static Pen gray = new Pen(Color.FromArgb(176, 176, 176));

	internal static Pen brown = new Pen(Color.Brown);

	internal static Pen blue = new Pen(Color.Blue);

	internal static Pen green = new Pen(Color.FromArgb(0, 192, 0));

	internal static Pen red = new Pen(Color.Red);

	internal static Pen orange = new Pen(Color.Orange);

	internal static Pen lgray = new Pen(Color.FromArgb(224, 224, 224));

	internal static Pen shotRd = new Pen(Color.Red);

	internal static Pen shotOr = new Pen(Color.Orange);

	internal static Pen shotDa = new Pen(Color.Red) { DashStyle = DashStyle.Dash };

	internal static Pen shotXs = new Pen(Color.Red);

	internal static Pen shotXOr = new Pen(Color.Orange);

	internal static Pen dashed = new Pen(Color.LightGray) { DashStyle = DashStyle.Dash };

	internal static Pen selected = new Pen(Color.FromArgb(224, 0, 255));

	internal static Pen selectedDa = new Pen(Color.FromArgb(224, 0, 255)) { DashStyle = DashStyle.Dash };

	internal static Brush blackBrush = new SolidBrush(Color.Black);

	internal static Brush grayBrush = new SolidBrush(Color.Gray);

	internal static Font textFont = new Font("", 8f, FontStyle.Regular);

	internal static Font labelFont = new Font("", 7f, FontStyle.Regular);

	internal readonly BindingSource database = new BindingSource();

	internal readonly BindingSource references = new BindingSource();

	internal readonly Survey survey;

	internal readonly DataSet dataSet;

	internal readonly Drawing outline;

	internal readonly Drawing sideview;

	internal readonly Mapping mapMap;

	internal readonly Mapping outlineMap;

	internal readonly Mapping sideviewMap;

	internal readonly MapView mapView = new MapView();

	internal readonly SketchView sketchView = new SketchView();

	internal readonly View3D view3D = new View3D();

	internal readonly MenuItem menuExport = new MenuItem();

	internal readonly MenuItem menuImport = new MenuItem();

	internal string clipboard;

	/// <summary>The undo state or the data changed.</summary>
	internal event EventHandler StateChanged;

	/// <summary>The table must be scrolled to the end.</summary>
	internal event EventHandler LastSelected;

	/// <summary>A cross section was placed on the sketch.</summary>
	internal event EventHandler SectionPlaced;

	internal MainForm()
	{
		Config.Open();
		Trip.Reset();
		Mapping.SetTouch();
		survey = new Survey(database, references, Changed);
		mapMap = new Mapping(mapView);
		outlineMap = new Mapping(sketchView);
		sideviewMap = new Mapping(sketchView);
		outline = new Drawing(outlineMap, side: false);
		outline.UndoChanged += Changed;
		sideview = new Drawing(sideviewMap, side: true);
		sideview.UndoChanged += Changed;
		dataSet = new DataSet(survey, mapMap, outline, sideview);
		Exporter.main = this;
		Exporter.menu = menuExport;
		Importer.main = this;
		Importer.menu = menuImport;
		new VisualTopoExp().Install();
		new VisualTopoImp().Install();
		mapView.survey = survey;
		mapView.map = mapMap;
		view3D.survey = survey;
		mapView.Setup();
		sketchView.survey = survey;
		sketchView.form = this;
		XSection.survey = survey;
		database.Add(new Station(ID.DEFAULT, ID.UNDEF, -1));
		references.Add(new Reference(ID.DEFAULT, default));
		survey.Invalidate();
	}

	/// <summary>Loads the last file, or the emergency backup when the program was interrupted.</summary>
	internal void LoadLast()
	{
		dataSet.LoadBackup();
		if (database.Count == 0)
		{
			database.Add(new Station(ID.DEFAULT, ID.UNDEF, -1));
		}
		survey.Invalidate();
		SelectLast(both: true);
	}

	private void Changed(object sender, EventArgs e)
	{
		if (sender != null)
		{
			DataSet.MakeDirty();
		}
		StateChanged?.Invoke(sender, EventArgs.Empty);
	}

	internal void SelectLast(bool both)
	{
		survey.selectedRow = Math.Max(database.Count - 1, 0);
		LastSelected?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>The user interface asks about saving beforehand.</summary>
	internal bool SaveDialog()
	{
		return true;
	}

	internal void ReenableMove()
	{
		SectionPlaced?.Invoke(this, EventArgs.Empty);
	}

	internal void Refresh()
	{
		mapView.Invalidate();
		sketchView.Invalidate();
		view3D.Invalidate();
	}

	internal void AddMeasurement(int dist, short azimuth, short incl, byte roll, DateTime today, string comment)
	{
		bool last = survey.selectedRow >= database.Count - 1;
		Trip.CheckDay(today);
		Station act = new Station(ID.UNDEF, ID.UNDEF, dist, azimuth, incl, roll, Trip.NewIdx());
		act.comment = comment;
		survey.AppendNew(act);
		Refresh();
		if (last)
		{
			SelectLast(both: false);
		}
	}

	/// <summary>Shots received from the Cavway.</summary>
	internal void StoreCavway()
	{
		for (CavwayShot shot = Cavway.Next(); shot != null; shot = Cavway.Next())
		{
			AddMeasurement(shot.dist, shot.azimuth, shot.incl, shot.roll, shot.Day(DateTime.Today), shot.Comment());
			Cavway.Stored(shot);
		}
	}

	/// <summary>Called every second.</summary>
	internal void Tick()
	{
		if (Config.portName != "" && Link.Poll(out var dist, out var azimuth, out var incl, out var roll))
		{
			AddMeasurement(dist, azimuth, incl, roll, DateTime.Today, null);
		}
		StoreCavway();
		dataSet.CheckBackup();
	}

	/// <summary>New, empty project (new cave).</summary>
	internal void NewCave()
	{
		survey.Reset();
		survey.SetBoundary();
		Trip.Reset();
		DataSet.Reset();
		database.Add(new Station(ID.DEFAULT, ID.UNDEF, -1));
		survey.Invalidate();
		outline.Reset(resetMapping: true);
		sideview.Reset(resetMapping: true);
		mapMap.Reset();
		Config.actualFile = "";
		SelectLast(both: true);
		Refresh();
	}

	/// <summary>New file in the same folder; the other files are shown as background.</summary>
	internal void NewFile()
	{
		if (Config.actualFile == "")
		{
			NewCave();
			return;
		}
		Config.actualFile = Path.Combine(DataSet.ActualDirectory(), "new");
		dataSet.Load("");
		DataSet.Reset();
		outline.Reset(resetMapping: false);
		sideview.Reset(resetMapping: false);
		SelectLast(both: true);
		Refresh();
	}

	internal bool OpenFile(string name)
	{
		Config.actualFile = name;
		bool ok = dataSet.Load(name);
		if (ok)
		{
			DataSet.Reset();
		}
		SelectLast(both: true);
		Refresh();
		return ok;
	}

	/// <summary>Saving; an exception means the file was not saved.</summary>
	internal void SaveFile(string name)
	{
		dataSet.Write(name);
		Config.actualFile = name;
		DataSet.Reset();
	}

	/// <summary>The phone keyboard may give a point or a comma - both must work.</summary>
	internal static string Number(string s)
	{
		string sep = NumberFormatInfo.CurrentInfo.NumberDecimalSeparator;
		return s.Trim().Replace(",", sep).Replace(".", sep);
	}

	/// <summary>Enters a value into a cell. False when the text is invalid.</summary>
	internal bool Change(BindingSource data, int row, int col, string text)
	{
		bool number = (data == database) ? (col >= 2 && col <= 4) : (col >= 1 && col <= 3);
		if (number)
		{
			text = Number(text);
			if (text != "" && !double.TryParse(text, out _))
			{
				return false;
			}
		}
		Station.error = false;
		survey.Change(data, row, col, text);
		return !Station.error;
	}

	/// <summary>Station picked in the column (From/To) of the row.</summary>
	private ID CellId(int row, int col)
	{
		Station station = (Station)database[row];
		if (col == 0 && station.from != ID.UNDEF)
		{
			return station.from;
		}
		if (col == 1 && station.to != ID.UNDEF)
		{
			return station.to;
		}
		return station.num;
	}

	internal void StartHere(ID id)
	{
		survey.Append(database, new Station(id, ID.NewStart(survey, id), Trip.NewIdx()));
		SelectLast(both: false);
	}

	internal void StartHere(int row, int col)
	{
		survey.Update();
		StartHere(CellId(row, col));
	}

	internal void ContinueHere(int row, int col)
	{
		survey.Update();
		survey.Append(database, new Station(CellId(row, col), ID.UNDEF, Trip.NewIdx()));
		SelectLast(both: false);
	}

	internal void EndHere(int row, int col)
	{
		survey.Update();
		Station last = (Station)database[database.Count - 1];
		survey.Append(database, new Station(last.ActualId(), CellId(row, col), Trip.NewIdx()));
		SelectLast(both: false);
	}

	/// <summary>Empty row before the given one or at the end (row = -1).</summary>
	internal void InsertRow(int row)
	{
		if (row >= 0)
		{
			Station old = (Station)database[row];
			Station station = new Station(ID.UNDEF, ID.UNDEF, old.trip);
			station.flipped = old.flipped;
			station.projected = old.projected;
			survey.Insert(database, station, row);
		}
		else
		{
			survey.Append(database, new Station(ID.UNDEF, ID.UNDEF, Trip.NewIdx()));
			SelectLast(both: false);
		}
	}

	internal void InsertReference(int row)
	{
		Reference reference = new Reference(ID.UNDEF, default);
		if (row >= 0)
		{
			survey.Insert(references, reference, row);
		}
		else
		{
			survey.Append(references, reference);
		}
	}
}
