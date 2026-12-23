using System;
using System.Collections.Generic;
using System.Linq;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Widget;
using static PocketTopo.Dialogs;

namespace PocketTopo;

/// <summary>Commands for tables, map, sketches, options and the instrument.</summary>
public partial class MainActivity
{
	private void DataClick(int row, int col)
	{
		if (row >= main.database.Count)
		{
			return;
		}
		main.survey.selectedRow = Survey.First(main.database, row, rev: false);
		dataTable.Refresh();
		EditCell(main.database, row, col);
	}

	private void EditCell(System.Windows.Forms.BindingSource data, int row, int col)
	{
		if (row >= data.Count)
		{
			return;
		}
		if (!Survey.Writable(data, row))
		{
			Toast.MakeText(this, L.T("Ten wiersz pochodzi z innego pliku (tylko do odczytu)", "This row belongs to another file (read only)"), ToastLength.Short).Show();
			return;
		}
		Station station = (Station)data[row];
		bool shots = data == main.database;
		string[] names = shots
			? new string[] { L.T("Od", "From"), L.T("Do", "To"), L.T("Długość", "Distance") + " [" + Config.unitCh + "]", L.T("Azymut", "Azimuth"), L.T("Nachylenie", "Inclination"), L.T("Komentarz", "Comment"), L.T("Deklinacja", "Declination"), L.T("Data (RRRR.MM.DD)", "Date (YYYY.MM.DD)") }
			: new string[] { L.T("Punkt", "Station"), L.T("Wschód [m]", "East [m]"), L.T("Północ [m]", "North [m]"), L.T("Wysokość [m]", "Altitude [m]"), "", L.T("Komentarz", "Comment") };
		string hint = (shots && col >= Station.DeclCol) ? L.T("Zmiana dotyczy całej tury. Aby zmienić tylko od tego wiersza w dół, przytrzymaj wiersz.", "Applies to the whole trip. To change it only from this row down, long-press the row.") : null;
		int last = shots ? 4 : 3;
		Action next = null;
		if (col <= last)
		{
			next = delegate
			{
				NextCell(data, row, col, last);
			};
		}
		string old = station.Get(col);
		Edit(this, station.Get(0) + (shots ? (" " + station.Get(1)) : "") + "   " + names[col], hint, old, col != TableAdapter.CommentCol, delegate(string text)
		{
			// Without a change we save nothing: rounded text would spoil the exact value.
			bool ok = text == old || main.Change(data, row, col, text);
			RefreshAll();
			return ok;
		}, next);
	}

	/// <summary>Moves to the next cell, and after the last one - to a new row.</summary>
	private void NextCell(System.Windows.Forms.BindingSource data, int row, int col, int last)
	{
		if (col < last)
		{
			EditCell(data, row, col + 1);
			return;
		}
		bool shots = data == main.database;
		if (row + 1 >= data.Count)
		{
			if (shots)
			{
				main.InsertRow(-1);
			}
			else
			{
				main.InsertReference(-1);
			}
		}
		if (shots)
		{
			main.survey.selectedRow = row + 1;
		}
		EditCell(data, row + 1, 0);
	}

	private void DataMenu(int row, int col)
	{
		if (row >= main.database.Count)
		{
			return;
		}
		Survey survey = main.survey;
		survey.Update();
		Station station = (Station)main.database[row];
		Station shot = (Station)main.database[Survey.First(main.database, row, rev: true)];
		Trip trip = Trip.ByIndex(station.trip);
		bool writable = Survey.Writable(main.database, row);
		survey.selectedRow = Survey.First(main.database, row, rev: false);
		dataTable.Refresh();
		TableRows rows = dataTable.rows;
		int start = rows.GroupStart(main.database, row);
		bool expanded = rows.mode != TableRows.Mode.All && rows.expanded.Contains((Station)main.database[start]);
		string id = ((col == 0 && station.from != ID.UNDEF) ? station.from : ((col == 1 && station.to != ID.UNDEF) ? station.to : station.num)).ToString();
		Menu(this, station.From + "  " + station.To + "  " + station.Dist,
			new Command(L.T("Zwiń tę grupę", "Collapse this group"), delegate
			{
				rows.expanded.Remove((Station)main.database[start]);
				dataTable.Refresh();
			}, expanded),
			new Command(TableModeText(TableRows.Mode.All, L.T("Tabela: pokaż wszystko", "Table: show all")), () => SetTableMode(TableRows.Mode.All)),
			new Command(TableModeText(TableRows.Mode.Repeats, L.T("Tabela: zwiń powtórzone pomiary", "Table: collapse repeated shots")), () => SetTableMode(TableRows.Mode.Repeats)),
			new Command(TableModeText(TableRows.Mode.Splays, L.T("Tabela: zwiń pomiary i domiary", "Table: collapse shots and splays")), () => SetTableMode(TableRows.Mode.Splays)),
			new Command(L.T("Komentarz…", "Comment…"), () => EditCell(main.database, row, TableAdapter.CommentCol), writable),
			new Command(survey.ToBack(row) ? L.T("Zmień kierunek ( <- )", "Turn direction ( <- )") : L.T("Zrób ciąg ( -> )", "Turn to leg ( -> )"), () => survey.TurnToBranch(row), writable),
			new Command(L.T("Numeruj stąd w dół", "Renumber from here"), () => survey.Renumber(row), writable && row > 0),
			new Command(L.T("Nowy ciąg od ", "Start here: ") + id, () => main.StartHere(row, col), id != ""),
			new Command(L.T("Kontynuuj od ", "Continue here: ") + id, () => main.ContinueHere(row, col), id != ""),
			new Command(L.T("Zakończ na ", "End here: ") + id, () => main.EndHere(row, col), id != ""),
			new Command(L.T("Tura tego pomiaru…", "Trip of this shot…"), () => TripData(this, main, trip, -1, writable, RefreshAll), trip != null),
			new Command(L.T("Tura od tego wiersza w dół…", "Trip from this row down…"), () => TripData(this, main, trip ?? Trip.FromConfig(), row, true, RefreshAll), writable),
			new Command(L.T("Wstaw wiersz powyżej", "Insert row above"), () => main.InsertRow(row), writable),
			new Command(L.T("Usuń wiersz", "Delete row"), () => survey.Delete(main.database, row), writable),
			new Command(L.T("Kopiuj: ", "Copy: ") + station.Get(col), () => main.clipboard = station.Get(col), station.Get(col) != ""),
			new Command(L.T("Wklej: ", "Paste: ") + main.clipboard, () => main.Change(main.database, row, col, main.clipboard), writable && main.clipboard != null),
			new Command(L.T("Pokaż na mapie", "Show on map"), () => GoTo(shot, Map)),
			new Command(L.T("Pokaż na planie", "Show on plan"), () => GoTo(shot, Plan), Config.paintAll || !shot.readOnly),
			new Command(L.T("Pokaż na przekroju", "Show on side view"), () => GoTo(shot, Side), !shot.readOnly),
			new Command(L.T("Znacznik i zdjęcia punktu ", "Marker and photos of ") + id + "…", () => EditNote(main.survey.SearchById(new ID(id))), id != "" && writable),
			new Command(L.T("Następne ostrzeżenie", "Next warning"), () => NextWarning(row)));
	}

	/// <summary>Menu text of a table mode; the current one is ticked.</summary>
	private string TableModeText(TableRows.Mode mode, string text)
	{
		return ((dataTable.rows.mode == mode) ? "✓ " : "    ") + text;
	}

	/// <summary>Shows all rows or collapses repeated shots (and splays); remembered in the settings.</summary>
	private void SetTableMode(TableRows.Mode mode)
	{
		dataTable.rows.mode = mode;
		dataTable.rows.expanded.Clear();
		ISharedPreferencesEditor editor = GetSharedPreferences("PocketTopoTable", FileCreationMode.Private).Edit();
		editor.PutInt("Mode", (int)mode);
		editor.Apply();
		dataTable.Refresh();
		int selected = Math.Max(0, main.survey.selectedRow);
		dataList.SetSelection(Math.Max(0, dataTable.PositionOf(selected) - 2));
	}

	private void RefsMenu(int row, int col)
	{
		if (row >= main.references.Count)
		{
			return;
		}
		main.survey.Update();
		Reference reference = (Reference)main.references[row];
		bool writable = Survey.Writable(main.references, row);
		bool named = reference.num != ID.UNDEF;
		Menu(this, reference.Id,
			new Command(L.T("Komentarz…", "Comment…"), () => EditCell(main.references, row, TableAdapter.CommentCol), writable),
			new Command(L.T("Nowy ciąg od tego punktu", "Start here"), delegate
			{
				main.StartHere(reference.num);
				Show(Data);
			}, named),
			new Command(L.T("Wstaw wiersz powyżej", "Insert row above"), () => main.InsertReference(row), writable),
			new Command(L.T("Usuń wiersz", "Delete row"), () => main.survey.Delete(main.references, row), writable),
			new Command(L.T("Pokaż na mapie", "Show on map"), () => GoTo(reference, Map), named),
			new Command(L.T("Pokaż na planie", "Show on plan"), () => GoTo(reference, Plan), named),
			new Command(L.T("Pokaż na przekroju", "Show on side view"), () => GoTo(reference, Side), named),
			new Command(L.T("Współrzędne z GPS…", "Coordinates from GPS…"), () => GpsReference(row), writable));
	}

	private void GoTo(Station station, int num)
	{
		main.survey.Update();
		if (num == Map)
		{
			main.mapMap.SetOrigin(station.x, station.y);
		}
		else
		{
			main.outlineMap.SetOrigin(station.x, station.y);
			main.sideviewMap.SetOrigin(station.d, station.h);
		}
		Show(num);
	}

	private void GoToTable(Station station)
	{
		if (station is Reference)
		{
			Show(Refs);
			refsList.SetSelection(Math.Max(0, station.idx));
		}
		else
		{
			main.survey.selectedRow = station.idx;
			Show(Data);
			dataTable.Refresh();
			dataList.SetSelection(Math.Max(0, dataTable.PositionOf(station.idx) - 2));
		}
	}

	private void MapMenu(int x, int y)
	{
		main.mapMap.Screen2World(x, y, out var wx, out var wy);
		Station s = main.survey.Nearest(wx, wy, main.mapMap.Delta, all: true, null, main.mapView.tapped);
		Menu(this, (s != null) ? s.num.ToString() : L.T("Mapa", "Map"),
			new Command(L.T("Pokaż w danych", "Show in data"), () => GoToTable(s), s != null && s.idx >= 0),
			new Command(L.T("Pokaż na planie", "Show on plan"), () => GoTo(s, Plan), s != null && (Config.paintAll || !s.readOnly)),
			new Command(L.T("Pokaż na przekroju", "Show on side view"), () => GoTo(s, Side), s != null && !s.readOnly),
			new Command(L.T("Znacznik i zdjęcia punktu…", "Marker and photos…"), () => EditNote(s), s != null && !s.readOnly),
			new Command(L.T("Zamykanie pętli…", "Loop closure…"), LoopMenu),
			new Command(L.T("Opcje…", "Options…"), Options));
	}

	private void LoopMenu()
	{
		Survey survey = main.survey;
		List<Loop> loops = survey.GetLoops(all: true);
		if (loops.Count == 0)
		{
			Message(this, L.T("W pomiarach nie ma zamkniętych pętli.", "There are no closed loops in the data."));
			return;
		}
		Menu(this, L.T("Zamykanie pętli", "Loop closure") + " (" + loops.Count + ")",
			new Command(L.T("Skręć odcinki (długości bez zmian)", "Twist the legs (keep lengths)"), () => LoopPreview(loops, LoopSolver.Twist)),
			new Command(L.T("Wskaż zakłócony odcinek…", "Choose a disturbed leg…"), () => ChooseLoop(loops)),
			new Command(L.T("Dotychczasowa metoda (zmienia długości)", "Original method (changes lengths)"), () => CloseLoops(LoopSolver.Classic)),
			new Command(L.T("Cofnij wyrównanie", "Reset"), delegate
			{
				survey.CloseLoops(close: false, all: true);
				main.Refresh();
			}));
	}

	private static string Meters(double mm)
	{
		return (mm / Config.unit).ToString("f2") + " " + Config.unitCh;
	}

	private void ChooseLoop(List<Loop> loops)
	{
		Menu(this, L.T("Wybierz pętlę (od największego błędu)", "Choose a loop (worst first)"), loops.Select(loop => (Loop: loop, Ratio: LoopSolver.Ratio(loop))).OrderByDescending(p => p.Ratio).Select(p => new Command(
			(LoopSolver.IsGross(p.Loop) ? L.T("⚠ sprawdź numery! ", "⚠ check IDs! ") : (p.Ratio > 2.0) ? "⚠ " : "") + p.Loop.Name + ":  " + L.T("błąd ", "error ") + Meters(p.Loop.Misclosure) + L.T(" na ", " in ") + Meters(p.Loop.Length) + " (" + (100.0 * p.Loop.Misclosure / p.Loop.Length).ToString("f1") + "%)",
			() => ChooseLegs(p.Loop, loops))).ToArray());
	}

	private void ChooseLegs(Loop loop, List<Loop> loops)
	{
		HashSet<Station> disturbed = main.survey.disturbed;
		List<LoopSolver.Suspect> suspects = LoopSolver.FindSuspects(loop, loops, disturbed);
		string[] names = suspects.Select(s => LoopSolver.LegName(s.station) + ":  " + L.T("skręcić o ", "twist by ") + LoopSolver.TwistText(s.twist) + L.T(" – wyjaśnia ", " – explains ") + (100.0 * s.explained).ToString("f0") + "%").ToArray();
		new AlertDialog.Builder(this).SetTitle(L.T("Zakłócony odcinek (od najbardziej podejrzanego)", "Disturbed leg (most suspicious first)")).SetMultiChoiceItems(names, suspects.Select(s => disturbed.Contains(s.station)).ToArray(), (object o, DialogMultiChoiceClickEventArgs e) =>
		{
			if (e.IsChecked)
			{
				disturbed.Add(suspects[e.Which].station);
			}
			else
			{
				disturbed.Remove(suspects[e.Which].station);
			}
		}).SetPositiveButton(L.T("Dalej", "Next"), delegate
		{
			if (disturbed.Count > 0)
			{
				LoopPreview(loops, LoopSolver.Disturbed);
			}
		}).SetNegativeButton(L.T("Anuluj", "Cancel"), (EventHandler<DialogClickEventArgs>)null).Show();
	}

	private void LoopPreview(List<Loop> loops, int method)
	{
		LoopSolver solver = new LoopSolver(loops, (method == LoopSolver.Disturbed) ? main.survey.disturbed : null);
		solver.Solve();
		LoopSolver.Leg leg = solver.LargestTwist();
		string text = loops.Exists(LoopSolver.IsGross) ? L.T("Uwaga: w niektórych pętlach błąd jest ogromny. Najpierw sprawdź tam numery punktów.\n\n", "Warning: some loops have a huge error. Check the station IDs there first.\n\n") : "";
		text += (leg == null) ? "" : (L.T("Największe skręcenie: ", "Largest twist: ") + LoopSolver.LegName(leg.station) + L.T(" o ", " by ") + LoopSolver.TwistText(leg.TwistDegrees) + "\n");
		text += L.T("Największa zmiana długości: ", "Largest length change: ") + Meters(solver.LargestStretch());
		if (solver.Residual > 10.0)
		{
			text += "\n" + L.T("Samo skręcanie nie domyka wszystkich pętli; reszta będzie rozłożona dotychczasową metodą: ", "Twisting alone does not close all loops; the rest will be distributed the original way: ") + Meters(solver.Residual);
		}
		Ask(this, text + "\n\n" + L.T("Wartości w tabeli pozostaną bez zmian.", "The table values will not change."), L.T("Wyrównaj", "Close loops"), () => CloseLoops(method));
	}

	private void CloseLoops(int method)
	{
		Config.loopMethod = method;
		main.survey.CloseLoops(close: true, all: true);
		main.Refresh();
	}

	private void SketchMenu(int x, int y)
	{
		Survey survey = main.survey;
		bool side = tab == Side;
		Mapping map = side ? main.sideviewMap : main.outlineMap;
		map.Screen2World(x, y, out var wx, out var wy);
		Station s = side ? survey.DefiningStation(survey.NearestSide(wx, wy, map.Delta, null, main.sketchView.tapped)) : survey.Nearest(wx, wy, map.Delta, Config.paintAll, null, main.sketchView.tapped);
		bool own = s != null && !s.readOnly;
		bool shot = side && s != null && !(s is Reference);
		if (main.sketchView.editTool && main.sketchView.ChosenNote != null)
		{
			NoteMenu(main.sketchView.ChosenNote);
			return;
		}
		if (main.sketchView.editTool && main.sketchView.Chosen != null)
		{
			EditLineMenu();
			return;
		}
		bool lockShown = main.sketchView.LockChoice(x, y, out Station lockLeg, out string lockText);
		Menu(this, (s != null) ? s.num.ToString() : (side ? L.T("Przekrój", "Side view") : L.T("Plan", "Plan")),
			new Command(L.T("Znacznik i zdjęcia punktu…", "Marker and photos…"), () => EditNote(s), own),
			new Command(L.T("Znacznik i zdjęcia tutaj…", "Marker and photos here…"), () => EditPlacedNote(null, survey.notes.NewAt(map, side, x, y))),
			new Command(lockText, () => main.sketchView.Lock(lockLeg), lockShown),
			new Command(L.T("Domiary…", "Splays…"), SplayMenu),
			new Command(side ? L.T("Przekrój poprzeczny pionowy", "Vertical cross section") : L.T("Przekrój poprzeczny", "Cross section"), () => Section(s, hor: false), own),
			new Command(L.T("Przekrój poziomy", "Horizontal cross section"), () => Section(s, hor: true), own && side),
			new Command(L.T("Odbij ciąg", "Flip shot"), delegate
			{
				survey.Flip(s, all: false);
				RefreshAll();
			}, shot),
			new Command(L.T("Odbij od tego miejsca", "Flip from here on"), delegate
			{
				survey.Flip(s, all: true);
				RefreshAll();
			}, shot),
			new Command(L.T("Rzutowanie (wł./wył.)", "Projected (on/off)"), delegate
			{
				survey.Project(s);
				RefreshAll();
			}, shot),
			new Command(L.T("Pokaż w danych", "Show in data"), () => GoToTable(s), s != null && s.idx >= 0),
			new Command(L.T("Pokaż na mapie", "Show on map"), () => GoTo(s, Map), s != null),
			new Command(L.T("Pokaż na planie", "Show on plan"), () => GoTo(s, Plan), s != null && side),
			new Command(L.T("Pokaż na przekroju", "Show on side view"), () => GoTo(s, Side), own && !side),
			new Command(L.T("Przypnij cały szkic od nowa", "Re-pin the whole sketch"), delegate
			{
				Repin.AddAll(ActualList);
				RefreshAll();
			}),
			new Command(L.T("Opcje…", "Options…"), Options));
	}

	private void Section(Station station, bool hor)
	{
		XSection.Create(main.survey, station, hor);
		Toast.MakeText(this, L.T("Dotknij miejsca na przekrój poprzeczny", "Tap where the cross section should be"), ToastLength.Long).Show();
	}

	private void Options()
	{
		(string Text, Func<bool> Get, Action<bool> Set)[] list = new (string, Func<bool>, Action<bool>)[]
		{
			(L.T("Trzy zgodne pomiary = ciąg", "Three equal shots make a leg"), () => Config.smartMode, v => Config.smartMode = v),
			(L.T("Pomiary wstecz", "Reverse (backward) shots"), () => Config.reverse, v => Config.reverse = v),
			(L.T("Nowa tura przy zmianie dnia", "New trip on a new day"), () => Config.autoDate, v => Config.autoDate = v),
			(L.T("Na planie także inne pliki", "Show other files on the plan"), () => Config.paintAll, v => Config.paintAll = v),
			(L.T("Siatka na szkicach", "Grid on sketches"), () => Config.rasterVisible, v => Config.rasterVisible = v),
			(L.T("Numery punktów na mapie", "Station IDs on the map"), () => Config.showMapId, v => Config.showMapId = v),
			(L.T("Numery punktów na szkicach", "Station IDs on sketches"), () => Config.showSketchId, v => Config.showSketchId = v),
			(L.T("Grube linie", "Thick lines"), () => Config.thickLines, v => Config.thickLines = v),
			(L.T("Grady (400) zamiast stopni", "Grads (400) instead of degrees"), () => Config.fullCircle == 400, v => Config.fullCircle = v ? 400 : 360),
			(L.T("Stopy zamiast metrów", "Feet instead of meters"), () => !Config.metricUnits, v => Config.metricUnits = !v),
			(L.T("Szkic rysuje tylko rysik (palec przesuwa)", "Only the stylus draws (finger moves)"), () => Config.stylusOnly, v => Config.stylusOnly = v),
			(L.T("Skala dwoma palcami (inaczej przyciski + −)", "Pinch to zoom (otherwise + − buttons)"), () => Config.pinchZoom, v => Config.pinchZoom = v)
		};
		new AlertDialog.Builder(this).SetTitle(L.T("Opcje", "Options")).SetMultiChoiceItems(list.Select(o => o.Text).ToArray(), list.Select(o => o.Get()).ToArray(), (object s, DialogMultiChoiceClickEventArgs e) =>
		{
			list[e.Which].Set(e.IsChecked);
			RefreshAll();
		}).SetNeutralButton(L.T("Zgodność pomiarów…", "Shot agreement…"), delegate
		{
			Tolerance();
		}).SetNegativeButton(L.T("Język", "Language"), delegate
		{
			ChooseLanguage();
		}).SetPositiveButton(L.T("Zamknij", "Close"), (EventHandler<DialogClickEventArgs>)null).Show();
	}

	private void DeviceMenu()
	{
		bool any = Config.portName != "";
		Menu(this, L.T("Przyrząd pomiarowy", "Instrument"),
			new Command(L.T("Wybierz przyrząd…", "Choose instrument…"), () => WithBluetooth(ChooseDevice)),
			new Command(L.T("Połącz", "Connect"), () => WithBluetooth(Link.Reconnect), any && !Link.IsConnected()),
			new Command(L.T("Rozłącz", "Disconnect"), delegate
			{
				// Otherwise the program would reconnect after a few seconds.
				Config.autoConnect = false;
				Link.Close();
				ShowStatus();
			}, Link.IsOpen()),
			new Command(Config.autoConnect ? L.T("Wyłącz automatyczne łączenie", "Turn auto-connect off") : L.T("Włącz automatyczne łączenie", "Turn auto-connect on"), () => Config.autoConnect = !Config.autoConnect, any),
			new Command(L.T("Laser: włącz", "Laser on"), () => Link.LaserOn(), Link.IsConnected()),
			new Command(L.T("Laser: wyłącz", "Laser off"), () => Link.LaserOff(), Link.IsConnected()),
			new Command(L.T("Zmierz", "Measure"), () => Link.Measure(), Link.IsConnected()));
	}

	private void ChooseDevice()
	{
		List<Command> list = new List<Command>();
		list.Add(new Command("Cavway X1", () => UseDevice(Cavway.PortName)));
		list.Add(new Command(L.T("DistoX-BLE (eksperymentalnie)", "DistoX-BLE (experimental)"), () => UseDevice(Cavway.PortNames[1])));
		list.Add(new Command(L.T("BRIC4 / BRIC5 (eksperymentalnie)", "BRIC4 / BRIC5 (experimental)"), () => UseDevice(Cavway.PortNames[2])));
		list.Add(new Command(L.T("SAP5 / SAP6 (eksperymentalnie)", "SAP5 / SAP6 (experimental)"), () => UseDevice(Cavway.PortNames[3])));
		List<string> paired = DistoLink.Paired();
		foreach (string name in paired)
		{
			list.Add(new Command(name, () => UseDevice(name)));
		}
		if (paired.Count == 0)
		{
			list.Add(new Command(L.T("DistoX (najpierw sparuj go w ustawieniach Bluetooth)…", "DistoX (pair it in Bluetooth settings first)…"), () => StartActivity(new Intent(Android.Provider.Settings.ActionBluetoothSettings))));
		}
		list.Add(new Command(L.T("Brak", "None"), () => UseDevice("")));
		Menu(this, L.T("Wybierz przyrząd", "Choose instrument"), list.ToArray());
	}

	private void UseDevice(string name)
	{
		Link.Close();
		Config.portName = name;
		Config.autoConnect = name != "";
		Link.Open();
		ShowStatus();
	}

	private void About()
	{
		Message(this, "PocketTopo " + PackageManager.GetPackageInfo(PackageName, (PackageInfoFlags)0).VersionName + "\nAndroid" + "\n\n" + L.T("Na podstawie PocketTopo 1.372, autor: Beat Heeb.", "Based on PocketTopo 1.372 by Beat Heeb."));
	}
}
