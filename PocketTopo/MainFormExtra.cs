using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace PocketTopo;

/// <summary>Menus and tools of the new functions (PC).</summary>
internal partial class MainForm
{
	private PictureBox pictText;

	private PictureBox pictSelText;

	private PictureBox pictEdit;

	private PictureBox pictSelEdit;

	private MenuItem[] editItems;

	/// <summary>Commands of the selected pin ("Edit" tool).</summary>
	private MenuItem[] noteItems;

	private static string L(string pl, string en)
	{
		return Note.L(pl, en);
	}

	private void AddNewFeatures()
	{
		SketchView.AskDeleteNote = delegate(Note note, Action yes)
		{
			if (MessageBox.Show(this, L("Usunąć znacznik ", "Delete marker ") + note.Where + L("? Zdjęcia zostaną w folderze Pictures.", "? Photos stay in the Pictures folder."), "PocketTopo", MessageBoxButtons.YesNo) == DialogResult.Yes)
			{
				yes();
				mapView.Invalidate();
			}
			else
			{
				sketchView.ResetFocus();
			}
		};
		SketchView.AskText = delegate(string initial, Action<string> ok)
		{
			string text = Dialogs.InputText(this, L("Napis na szkicu", "Sketch text"), L("Tekst (pusty usuwa napis):", "Text (empty removes it):"), initial);
			if (text != null)
			{
				ok(text);
			}
		};
		AddSketchTools();
		Application.AddMessageFilter(new MouseBack(this));
		// Bluetooth LE instruments (apart from Cavway experimental), right after Cavway in the "Port" menu.
		for (int i = Cavway.PortNames.Length - 1; i >= 1; i--)
		{
			string portName = Cavway.PortNames[i];
			MenuItem item = new MenuItem(portName);
			item.Click += delegate
			{
				Link.Close();
				Config.portName = portName;
				Link.Open();
				ShowCavway();
			};
			menuPort.MenuItems.Add(menuPort.MenuItems.IndexOf(menuCavway) + 1, item);
		}
		view3D.StationMenu = Station3DMenu;
		// Export.
		AddItem(menuExport, "Survex (.svx)...", delegate
		{
			Export("Survex|*.svx", ".svx", delegate(string f)
			{
				SurveyExport.WriteSurvex(f, survey);
			});
		});
		AddItem(menuExport, "Walls (.srv)...", delegate
		{
			Export("Walls|*.srv", ".srv", delegate(string f)
			{
				SurveyExport.WriteWalls(f, survey);
			});
		});
		AddItem(menuExport, "Google Earth (.kml)...", ExportKml);
		AddItem(menuExport, L("Rysunek SVG (plan i przekrój)...", "SVG drawing (plan and section)..."), ExportSvg);
		// Options.
		Menu options = menuTitle.Parent;
		options.MenuItems.Add(new MenuItem("-"));
		AddItem(options, L("Zgodność pomiarów...", "Shot agreement..."), delegate
		{
			Dialogs.Tolerance(this);
			survey.Invalidate();
			dataGrid.Invalidate();
		});
		MenuItem language = new MenuItem(L("Język", "Language") + " / Language");
		string[] codes = new string[Lang.Languages.Length + 1];
		string[] languages = new string[codes.Length];
		codes[0] = "";
		languages[0] = L("Jak w systemie", "System default");
		for (int i = 0; i < Lang.Languages.Length; i++)
		{
			codes[i + 1] = Lang.Languages[i][0];
			languages[i + 1] = Lang.Languages[i][1];
		}
		for (int i = 0; i < codes.Length; i++)
		{
			string code = codes[i];
			MenuItem item = new MenuItem(languages[i]);
			item.RadioCheck = true;
			item.Click += delegate
			{
				if (code != Config.language)
				{
					Config.language = code;
					MessageBox.Show(this, Local("Język zmieni się po ponownym uruchomieniu programu.", "The language will change after restarting PocketTopo.", "Die Sprache ändert sich nach einem Neustart von PocketTopo.", "La langue changera au prochain démarrage de PocketTopo.", "Jezik se bo spremenil po ponovnem zagonu programa."), "PocketTopo");
				}
			};
			language.MenuItems.Add(item);
		}
		language.Popup += delegate
		{
			for (int i = 0; i < codes.Length; i++)
			{
				language.MenuItems[i].Checked = codes[i] == Config.language;
			}
		};
		options.MenuItems.Add(language);
		AddItem(options, L("Układ współrzędnych...", "Coordinate system..."), delegate
		{
			bool known = Crs.StartPosition(survey, out var lat, out var lon);
			Dialogs.ChooseCrs(this, lat, lon, known);
		});
		// List of markers in the main menu, after "Loops".
		MenuItem list = new MenuItem(L("Znaczniki i zdjęcia...", "Markers and photos..."));
		list.Click += delegate
		{
			using NotesListForm form = new NotesListForm(survey);
			if (form.ShowDialog(this) == DialogResult.OK && form.chosen != null)
			{
				SwitchToData(form.chosen);
			}
		};
		menuMenu.MenuItems.Add(menuMenu.MenuItems.IndexOf(menuLoops) + 1, list);
		// Table.
		dataContextMenu.MenuItems.Add(new MenuItem("-"));
		AddItem(dataContextMenu, L("Następne ostrzeżenie", "Next warning"), delegate
		{
			int row = Checks.Next(database, DataRow(dataGrid.CurrentCell.RowNumber));
			if (row < 0)
			{
				MessageBox.Show(this, L("Nie ma niezgodnych pomiarów.", "No disagreeing shots."), "PocketTopo");
			}
			else
			{
				dataGrid.CurrentCell = new DataGridCell(GridRow(row), 3);
			}
		});
		AddItem(dataContextMenu, L("Znacznik i zdjęcia punktu...", "Station marker and photos..."), delegate
		{
			int row = DataRow(dataGrid.CurrentCell.RowNumber);
			if (row >= 0 && row < database.Count)
			{
				Station s = (Station)database[row];
				EditNote(survey.SearchById((dataGrid.CurrentCell.ColumnNumber == 1 && s.to != ID.UNDEF) ? s.to : s.from));
			}
		});
		AddTableModes();
		// Map, plan and side view.
		mapContextMenu.MenuItems.Add(new MenuItem("-"));
		AddItem(mapContextMenu, L("Znacznik i zdjęcia punktu...", "Station marker and photos..."), delegate
		{
			EditNote(mapView.tapped);
		});
		foreach (ContextMenu menu in new ContextMenu[2] { planContextMenu, sideContextMenu })
		{
			MenuItem note = AddItem(menu, L("Znacznik i zdjęcia punktu...", "Station marker and photos..."), delegate
			{
				EditNote(sketchView.tapped);
			});
			menu.MenuItems.Add(menu.MenuItems.Count - 1, new MenuItem("-"));
			AddItem(menu, L("Znacznik i zdjęcia tutaj...", "Marker and photos here..."), delegate
			{
				EditPlacedNote(null, survey.notes.NewAt(sketchView.Map, sketchView.Side, sketchView.menuX, sketchView.menuY));
			});
			// Leg lock: new lines are pinned to it (the text is set by SketchMenu_Popup).
			MenuItem lockItem = AddItem(menu, "", delegate
			{
				if (sketchView.LockChoice(sketchView.menuX, sketchView.menuY, out Station target, out _))
				{
					sketchView.Lock(target);
				}
			});
			lockItem.Tag = "lock";
			MenuItem splays = new MenuItem(L("Domiary", "Splays"));
			string[] names = new string[4]
			{
				L("Wszystkie", "All"),
				L("Bieżącego punktu", "Current station"),
				L("Ostatnie " + Survey.LastSplays, "Last " + Survey.LastSplays),
				L("Ukryj", "Hide")
			};
			for (int i = 0; i < names.Length; i++)
			{
				int mode = i;
				MenuItem item = new MenuItem(names[i]);
				item.RadioCheck = true;
				item.Click += delegate
				{
					Config.splayMode = mode;
					sketchView.Invalidate();
				};
				splays.MenuItems.Add(item);
			}
			splays.Popup += delegate
			{
				for (int i = 0; i < splays.MenuItems.Count; i++)
				{
					splays.MenuItems[i].Checked = i == Config.splayMode;
				}
			};
			menu.MenuItems.Add(splays);
			menu.Popup += SketchMenu_Popup;
		}
		// A comma typed in the table (numbers, station names, date) becomes a point.
		foreach (DataGrid grid in new DataGrid[2] { dataGrid, dataGridRef })
		{
			foreach (DataGridTableStyle style in grid.TableStyles)
			{
				foreach (DataGridColumnStyle column in style.GridColumnStyles)
				{
					if (column is DataGridTextBoxColumn box)
					{
						Dialogs.DecimalPoint(box.TextBox);
					}
				}
			}
		}
	}

	private static MenuItem AddItem(Menu menu, string text, EventHandler click)
	{
		MenuItem item = new MenuItem(text);
		item.Click += click;
		menu.MenuItems.Add(item);
		return item;
	}

	/// <summary>"Text" and "Edit" tools next to "Pin", editing commands in the sketch menu.</summary>
	private void AddSketchTools()
	{
		int step = pictPin.Left - pictDelete.Left;
		string[] text = new string[10] { "...##.....", "...##.....", ".######...", "...##.....", "...##.....", "...##.....", "...##.....", "...##..#..", "....###...", ".........." };
		// Delete (eraser): trash can.
		string[] trash = new string[10] { "...####...", "##########", ".#......#.", ".#.#..#.#.", ".#.#..#.#.", ".#.#..#.#.", ".#.#..#.#.", ".#.#..#.#.", ".#......#.", "..######.." };
		pictDelete.Image = ToolIcon(trash, Color.FromArgb(70, 70, 70), pictDelete.Width, pictDelete.Height, selected: false);
		pictSelDelete.Image = ToolIcon(trash, Color.FromArgb(70, 70, 70), pictSelDelete.Width, pictSelDelete.Height, selected: true);
		// Editing and moving elements: four-way arrow.
		string[] edit = new string[10] { "....##....", "...####...", "....##....", ".#..##..#.", "##########", "##########", ".#..##..#.", "....##....", "...####...", "....##...." };
		// View panning: hand.
		string[] hand = new string[10] { "....#.#...", "..#.#.#...", "..#.#.#.#.", "..#.#.#.#.", "#.#######.", "##.######.", ".########.", "..#######.", "..######..", "...####..." };
		pictMove.Image = ToolIcon(hand, Color.FromArgb(38, 50, 56), pictMove.Width, pictMove.Height, selected: false);
		pictSelMove.Image = ToolIcon(hand, Color.FromArgb(38, 50, 56), pictSelMove.Width, pictSelMove.Height, selected: true);
		string tip = L("Napis: dotknij miejsca albo istniejącego napisu (klawisz T)", "Text: tap a place or an existing text (key T)");
		pictText = ToolBox(pictPin, step, text, Color.FromArgb(0, 0, 0), selected: false, tip);
		pictSelText = ToolBox(pictSelPin, step, text, Color.FromArgb(0, 0, 0), selected: true, tip);
		tip = L("Popraw kreskę: dotknij, aby wybrać, przeciągnij, aby wygiąć; prawy przycisk - kolor, łączenie (klawisz E)", "Edit line: tap to select, drag to bend; right click - colour, join (key E)");
		pictEdit = ToolBox(pictPin, step * 2, edit, Color.FromArgb(38, 50, 56), selected: false, tip);
		pictSelEdit = ToolBox(pictSelPin, step * 2, edit, Color.FromArgb(38, 50, 56), selected: true, tip);
		pictSelText.Visible = false;
		pictSelEdit.Visible = false;
		pictText.Click += symbol_Click;
		pictEdit.Click += symbol_Click;
		MenuItem color = new MenuItem(L("Kolor", "Colour"));
		string[] names = new string[7]
		{
			L("Czarny", "Black"),
			L("Szary", "Grey"),
			L("Brązowy", "Brown"),
			L("Niebieski", "Blue"),
			L("Czerwony", "Red"),
			L("Pomarańczowy", "Orange"),
			L("Zielony", "Green")
		};
		for (int i = 0; i < names.Length; i++)
		{
			int index = i;
			AddItem(color, names[i], delegate
			{
				sketchView.SetChosenColor(Polygon.Pens[index]);
			});
		}
		editItems = new MenuItem[7]
		{
			new MenuItem("-"),
			color,
			new MenuItem(L("Zmień tekst...", "Change text..."), delegate
			{
				sketchView.EditChosenText();
			}),
			new MenuItem(L("Przesuń całą kreskę", "Move the whole line"), delegate
			{
				sketchView.moveWhole = true;
				sketchView.Invalidate();
			}),
			new MenuItem(L("Połącz z inną kreską", "Join with another line"), delegate
			{
				sketchView.StartJoin();
			}),
			new MenuItem(L("Usuń", "Delete"), delegate
			{
				sketchView.DeleteChosen();
			}),
			new MenuItem(L("Uprość (pętle i zawijasy)", "Simplify (loops and wiggles)"), delegate
			{
				if (!sketchView.SimplifyChosen())
				{
					MessageBox.Show(this, L("Kreska jest już prosta.", "The line is already simple."), "PocketTopo");
				}
			})
		};
		noteItems = new MenuItem[3]
		{
			new MenuItem("-"),
			new MenuItem(L("Edytuj znacznik i zdjęcia...", "Edit marker and photos..."), delegate
			{
				Note chosen = sketchView.ChosenNote;
				if (chosen != null)
				{
					EditPlacedNote(chosen, chosen.Copy());
				}
			}),
			new MenuItem(L("Usuń znacznik", "Delete marker"), delegate
			{
				Note chosen = sketchView.ChosenNote;
				if (chosen != null && MessageBox.Show(this, L("Usunąć znacznik ", "Delete marker ") + chosen.Where + L("? Zdjęcia zostaną w folderze Pictures.", "? Photos stay in the Pictures folder."), "PocketTopo", MessageBoxButtons.YesNo) == DialogResult.Yes)
				{
					survey.notes.Replace(chosen, null);
					sketchView.Invalidate();
					mapView.Invalidate();
				}
			})
		};
	}

	private PictureBox ToolBox(PictureBox model, int offset, string[] pattern, Color color, bool selected, string tip)
	{
		PictureBox box = new PictureBox();
		box.Location = new Point(model.Left + offset, model.Top);
		box.Size = model.Size;
		box.SizeMode = PictureBoxSizeMode.StretchImage;
		box.Image = ToolIcon(pattern, color, model.Width, model.Height, selected);
		panelPaint.Controls.Add(box);
		box.BringToFront();
		toolTip.SetToolTip(box, tip);
		return box;
	}

	private static Bitmap ToolIcon(string[] pattern, Color color, int width, int height, bool selected)
	{
		Bitmap bitmap = new Bitmap(12, 12);
		for (int i = 0; i < 12; i++)
		{
			for (int j = 0; j < 12; j++)
			{
				bool frame = i == 0 || j == 0 || i == 11 || j == 11;
				bool mark = !frame && pattern[i - 1][j - 1] == '#';
				bitmap.SetPixel(j, i, (frame && selected) ? Color.Black : (mark ? color : Color.White));
			}
		}
		Bitmap result = new Bitmap(width, height);
		using (Graphics g = Graphics.FromImage(result))
		{
			g.InterpolationMode = InterpolationMode.NearestNeighbor;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			g.DrawImage(bitmap, 0, 0, width, height);
		}
		return result;
	}

	/// <summary>Line editing commands are in the menu only with the "Edit" tool and a selected line.</summary>
	private void SketchMenu_Popup(object sender, EventArgs e)
	{
		ContextMenu menu = (ContextMenu)sender;
		foreach (MenuItem item in menu.MenuItems)
		{
			if ((item.Tag as string) == "lock")
			{
				item.Visible = sketchView.LockChoice(sketchView.menuX, sketchView.menuY, out _, out string text);
				item.Text = text;
			}
		}
		foreach (MenuItem item in editItems)
		{
			if (item.Parent != null)
			{
				item.Parent.MenuItems.Remove(item);
			}
		}
		foreach (MenuItem item in noteItems)
		{
			if (item.Parent != null)
			{
				item.Parent.MenuItems.Remove(item);
			}
		}
		if (sketchView.editTool && sketchView.ChosenNote != null)
		{
			foreach (MenuItem item in noteItems)
			{
				menu.MenuItems.Add(item);
			}
			return;
		}
		Polygon chosen = sketchView.editTool ? sketchView.Chosen : null;
		if (chosen == null)
		{
			return;
		}
		foreach (MenuItem item in editItems)
		{
			menu.MenuItems.Add(item);
		}
		editItems[2].Visible = chosen is TextLabel;
		editItems[3].Visible = !(chosen is TextLabel);
		editItems[4].Visible = !(chosen is TextLabel);
		editItems[6].Visible = !(chosen is TextLabel);
	}

	/// <summary>Station menu in the 3D view (right button).</summary>
	private void Station3DMenu(Station s, int x, int y)
	{
		ContextMenu menu = new ContextMenu();
		menu.MenuItems.Add(new MenuItem(s.num.ToString())
		{
			Enabled = false
		});
		menu.MenuItems.Add(new MenuItem("-"));
		MenuItem note = AddItem(menu, L("Znacznik i zdjęcia punktu...", "Station marker and photos..."), delegate
		{
			EditNote(s);
			view3D.Invalidate();
		});
		note.Enabled = !s.readOnly;
		AddItem(menu, L("Pokaż w danych", "Show in data"), delegate
		{
			SwitchToData(s);
		}).Enabled = s.idx >= 0 && !s.readOnly;
		AddItem(menu, L("Pokaż na mapie", "Show on map"), delegate
		{
			SwitchToMap(s);
		});
		AddItem(menu, L("Pokaż na planie", "Show on plan"), delegate
		{
			SwitchToSketch(s, 1);
		});
		AddItem(menu, L("Pokaż na przekroju", "Show on side view"), delegate
		{
			SwitchToSketch(s, 2);
		}).Enabled = !s.readOnly;
		menu.Show(view3D, new Point(x, y));
	}

	/// <summary>Side mouse buttons: "back" undoes a change, "forward" redoes it.</summary>
	private class MouseBack : IMessageFilter
	{
		private readonly MainForm form;

		internal MouseBack(MainForm form)
		{
			this.form = form;
		}

		public bool PreFilterMessage(ref Message m)
		{
			// WM_XBUTTONUP; the button number is in the high word of wParam.
			if (m.Msg != 0x020C || Form.ActiveForm != form)
			{
				return false;
			}
			int button = (int)(((long)m.WParam >> 16) & 0xFFFF);
			if (button == 1)
			{
				form.BeginInvoke((Action)delegate
				{
					form.menuUndo_Click(null, EventArgs.Empty);
				});
				return true;
			}
			if (button == 2)
			{
				form.BeginInvoke((Action)delegate
				{
					form.menuRedo_Click(null, EventArgs.Empty);
				});
				return true;
			}
			return false;
		}
	}

	/// <summary>Marker at a leg: original - being changed (null - new), draft - its place and content.</summary>
	private void EditPlacedNote(Note original, Note draft)
	{
		if (draft == null)
		{
			MessageBox.Show(this, L("Nie ma ciągu, przy którym można postawić znacznik.", "There are no survey legs to put a marker on."), "PocketTopo");
			return;
		}
		Station s = survey.notes.Locate(draft);
		if (s == null)
		{
			return;
		}
		using NoteForm form = new NoteForm(s, draft, L("Znacznik ", "Marker ") + draft.Where);
		if (form.ShowDialog(this) == DialogResult.OK)
		{
			survey.notes.Replace(original, draft.WithContent(form.Result()));
			mapView.Invalidate();
			sketchView.Invalidate();
		}
	}

	private void EditNote(Station s)
	{
		if (s == null || s.num == ID.UNDEF)
		{
			MessageBox.Show(this, L("Najpierw wskaż punkt.", "Select a station first."), "PocketTopo");
			return;
		}
		if (s.readOnly)
		{
			MessageBox.Show(this, L("Ten punkt należy do innego pliku.", "This station belongs to another file."), "PocketTopo");
			return;
		}
		using NoteForm form = new NoteForm(s, survey.notes.For(s));
		if (form.ShowDialog(this) == DialogResult.OK)
		{
			survey.notes.Set(s, form.Result());
			mapView.Invalidate();
			sketchView.Invalidate();
		}
	}

	private string AskFile(string filter, string extension)
	{
		using SaveFileDialog dialog = new SaveFileDialog();
		dialog.Filter = filter;
		dialog.DefaultExt = extension;
		if (Config.actualFile != "")
		{
			dialog.InitialDirectory = Path.GetDirectoryName(Config.actualFile);
			dialog.FileName = Path.GetFileNameWithoutExtension(Config.actualFile) + extension;
		}
		return (dialog.ShowDialog(this) == DialogResult.OK) ? dialog.FileName : null;
	}

	private void Export(string filter, string extension, Action<string> write)
	{
		string file = AskFile(filter, extension);
		if (file == null)
		{
			return;
		}
		try
		{
			Cursor.Current = Cursors.WaitCursor;
			write(file);
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, ex.Message, "PocketTopo");
		}
		finally
		{
			Cursor.Current = Cursors.Default;
		}
	}

	private void ExportKml(object sender, EventArgs e)
	{
		survey.Update();
		if (!Crs.IsReal(survey.refBase))
		{
			MessageBox.Show(this, L("Do eksportu KML potrzebny jest punkt odniesienia ze współrzędnymi (tabela punktów odniesienia).", "KML export needs a fixed point with coordinates (fixed point table)."), "KML");
			return;
		}
		if (Crs.Current == null)
		{
			Crs guess = Crs.Guess(survey.refBase.loc.e / 1000.0, survey.refBase.loc.n / 1000.0);
			if (guess != null)
			{
				Config.crs = guess.epsg;
			}
			bool known = Crs.StartPosition(survey, out var lat, out var lon);
			if (!Dialogs.ChooseCrs(this, lat, lon, known))
			{
				return;
			}
		}
		Export("Google Earth|*.kml", ".kml", delegate(string f)
		{
			SurveyExport.WriteKml(f, survey, outline);
		});
	}

	private void ExportSvg(object sender, EventArgs e)
	{
		string text = Dialogs.InputText(this, "SVG", L("Skala rysunku 1:", "Drawing scale 1:"), "500");
		if (text == null)
		{
			return;
		}
		if (!int.TryParse(text.Trim(), out var scale) || scale < 1 || scale > 100000)
		{
			MessageBox.Show(this, L("Podaj liczbę, np. 500.", "Enter a number, e.g. 500."), "SVG");
			return;
		}
		Export("SVG|*.svg", ".svg", delegate(string f)
		{
			SvgWriter.WriteBoth(f, survey, outline, sideview, scale);
		});
	}
}
